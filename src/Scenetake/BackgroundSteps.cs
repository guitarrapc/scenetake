using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Scenetake;

/// <summary>
/// The commands of <c>background: true</c> steps (spec_scenario.md → Background steps). Each starts with the shell
/// state so far, scenetake waits until its output shows the step's <c>wait</c> text, and it keeps running while the
/// next steps record, such as a server that a later step calls, until <see cref="StopAll"/> ends it before post.
/// Nothing of it is recorded.
/// </summary>
internal sealed class BackgroundSteps : IDisposable
{
    private readonly List<Running> _running = [];
    private readonly ConsoleCancelEventHandler _onCancel;

    internal BackgroundSteps()
    {
        // Ctrl+C ends scenetake. On Windows a background command has a console of its own, which gets no Ctrl+C, so it
        // would outlive scenetake.
        _onCancel = (_, _) => StopAll(quiet: true);
        Console.CancelKeyPress += _onCancel;
    }

    /// <summary>
    /// Starts <paramref name="psi"/>, and waits until its output shows <paramref name="waitFor"/>, for at most
    /// <paramref name="waitLimit"/> seconds. The result has <see cref="CommandExecution.BackgroundProblem"/> set when the
    /// command exits before the text, or the text does not come in time; the command keeps running in the latter case
    /// until <see cref="StopAll"/>.
    /// </summary>
    internal async Task<CommandExecution> StartAsync(int number, string cmd, bool continueOnError, ProcessStartInfo psi, string? waitFor, double waitLimit, SecretMasker? masker = null)
    {
        psi.RedirectStandardInput = true;
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        var process = new Process { StartInfo = psi };
        process.Start();
        // On Windows the job holds every process the command starts, so the stop ends them all (ProcessJob).
        var job = ProcessJob.TryCreate(process);
        // A background command reads no input: the terminal belongs to the steps.
        process.StandardInput.Close();

        var running = new Running(number, cmd, continueOnError, process, job, masker);
        lock (_running)
            _running.Add(running);

        if (waitFor is null)
        {
            running.StopWaiting();
            return CommandExecution.FromPipe("", "", 0);
        }

        var stopwatch = Stopwatch.StartNew();
        var found = running.WaitAsync(waitFor);
        var exited = process.WaitForExitAsync();
        var first = await Task.WhenAny(found, exited, Task.Delay(Delays.Of(waitLimit)));
        if (first == exited)
        {
            // The text may have come just before the exit: what the command printed is read to its end first.
            await running.DrainAsync(TimeSpan.FromSeconds(2));
            first = found.IsCompleted ? found : exited;
        }

        if (first == found)
        {
            running.StopWaiting();
            Console.Error.WriteLine($"  ready after {stopwatch.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s: \"{masker?.MaskUncounted(waitFor) ?? waitFor}\"");
            return CommandExecution.FromPipe("", "", 0);
        }

        var tail = running.Tail();
        running.StopWaiting();
        var problem = first == exited
            ? $"exited {process.ExitCode} before it printed \"{waitFor}\""
            : $"did not print \"{waitFor}\" within {waitLimit.ToString("0.###", CultureInfo.InvariantCulture)} s";
        return CommandExecution.FromPipe(tail, "", first == exited ? process.ExitCode : 1) with { BackgroundProblem = problem };
    }

    /// <summary>
    /// The first command that ended with a non-zero exit code by itself, after it was ready, or null. A step with
    /// <c>continue-on-error</c> may do so. --strict stops at it, so its warning is not printed too.
    /// </summary>
    internal FailedStep? FindFailure()
    {
        Running[] running;
        lock (_running)
            running = [.. _running];

        foreach (var item in running)
        {
            if (item.Failure() is { } failure)
                return failure;
        }

        return null;
    }

    /// <summary>
    /// Ends every background command that still runs, with its process tree, as a pipe step's <c>timeout</c> does. One
    /// that already ended with an unreported failure gets a warning in normal mode or is returned in strict mode.
    /// Quiet cleanup reports neither.
    /// </summary>
    internal FailedStep? StopAll(bool quiet = false, bool strict = false)
    {
        Running[] running;
        lock (_running)
        {
            running = [.. _running];
            _running.Clear();
        }

        FailedStep? failure = null;
        foreach (var item in running)
        {
            var stopped = item.Stop(quiet, strict && failure is null);
            failure ??= stopped;
        }

        return failure;
    }

    public void Dispose()
    {
        Console.CancelKeyPress -= _onCancel;
        StopAll();
    }

    /// <summary>One background command, with its output read as it comes, so a full pipe never stops it.</summary>
    private sealed class Running
    {
        // The most output kept for the error message of a step that did not get ready.
        private const int MaxTail = 16384;

        private readonly int _number;
        private readonly string _cmd;
        private readonly bool _continueOnError;
        private readonly Process _process;
        private readonly ProcessJob? _job;
        private readonly SecretMasker? _masker;
        // One watcher per stream: the bytes of a character never come half from stdout and half from stderr.
        private readonly PtyOutputWatcher _stdout = new();
        private readonly PtyOutputWatcher _stderr = new();
        private readonly StringBuilder _tail = new();
        // The end of what the command printed once nothing waits for it, as bytes: they are only decoded when it fails.
        private readonly LastBytes _lastStdout = new();
        private readonly LastBytes _lastStderr = new();
        private readonly Task _pumps;
        private volatile bool _ignoring;
        private bool _reported;

        internal Running(int number, string cmd, bool continueOnError, Process process, ProcessJob? job, SecretMasker? masker)
        {
            _number = number;
            _cmd = cmd;
            _continueOnError = continueOnError;
            _process = process;
            _job = job;
            _masker = masker;
            _pumps = Task.WhenAll(
                PumpAsync(process.StandardOutput.BaseStream, _stdout, _lastStdout),
                PumpAsync(process.StandardError.BaseStream, _stderr, _lastStderr));
        }

        /// <summary>Completes when either stream shows <paramref name="text"/>.</summary>
        internal Task WaitAsync(string text) => Task.WhenAny(_stdout.WaitAsync(text), _stderr.WaitAsync(text));

        /// <summary>
        /// Gives up the wait, and from then on reads the output only to keep the pipes from filling, and keeps its last
        /// bytes for the error of a command that fails later. Decoding it cost CPU for as long as a command that prints a
        /// lot, such as a server writing its log, ran.
        /// </summary>
        internal void StopWaiting()
        {
            _ignoring = true;
            _stdout.StopWaiting();
            _stderr.StopWaiting();
        }

        internal Task DrainAsync(TimeSpan limit) => Task.WhenAny(_pumps, Task.Delay(limit));

        /// <summary>The last output, both streams in the order it came, for <see cref="ScenarioCast.FailureOutputTail"/>.</summary>
        internal string Tail()
        {
            lock (_tail)
                return _tail.ToString();
        }

        /// <summary>The command's failure, when it ended by itself with a non-zero exit code and its step does not allow that.</summary>
        internal FailedStep? Failure()
        {
            if (_continueOnError || !_process.HasExited || _process.ExitCode == 0)
                return null;

            _reported = true;
            DrainAsync(TimeSpan.FromSeconds(2)).Wait();
            return DescribeFailure(_process.ExitCode);
        }

        private FailedStep DescribeFailure(int exitCode)
        {
            // What it printed up to the wait is in the tail, and what came after it in the last bytes.
            var execution = CommandExecution.FromPipe(Tail() + _lastStdout.Decode(CreateDecoder()), _lastStderr.Decode(CreateDecoder()), exitCode);
            return new FailedStep(_number, _cmd, exitCode, ScenarioCast.FailureOutputTail(execution, _masker))
            {
                Background = true,
                AfterReady = true,
                Problem = $"exited {exitCode} before the recording ended",
            };
        }

        internal FailedStep? Stop(bool quiet, bool strict)
        {
            var failureExitCode = 0;
            try
            {
                if (!_process.HasExited)
                {
                    if (_job is not null)
                        _job.Terminate();
                    else
                        _process.Kill(entireProcessTree: true);
                    _process.WaitForExit(5000);
                    if (!quiet)
                        Console.Error.WriteLine($"  stopped (background): {_cmd}");
                }
                else if (_process.ExitCode != 0 && !_continueOnError && !_reported && !quiet)
                {
                    if (strict)
                        failureExitCode = _process.ExitCode;
                    else
                        Console.Error.WriteLine($"Warning: background step {_number} exited {_process.ExitCode} before the recording ended: {_cmd}");
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // It exited while being stopped.
            }

            // Whatever the command left running ends with the job, even when the command itself had exited.
            _job?.Dispose();
            // The pipes close when the processes end. A descendant outside the tree, on Linux or macOS, may hold them open: it is not waited for.
            _pumps.Wait(TimeSpan.FromSeconds(2));
            _process.Dispose();
            return failureExitCode != 0 ? DescribeFailure(failureExitCode) : null;
        }

        // As a pipe step's output is read (PipeStreamCapture): on Windows a command such as cmd writes the code page of
        // its console unless it writes UTF-8, so a wait for non-ASCII text would never match as UTF-8.
        private static Decoder CreateDecoder() => OperatingSystem.IsWindows()
            ? new PipeOutputDecoder(new WindowsCodePageDecoder(WindowsCodePageDecoder.OemCodePage()))
            : Encoding.UTF8.GetDecoder();

        private async Task PumpAsync(Stream stream, PtyOutputWatcher watcher, LastBytes last)
        {
            // One decoder per stream serves both the wait and the tail.
            var decoder = CreateDecoder();
            var buffer = new byte[4096];
            // UTF-8 gives at most one char per byte plus one, and PipeOutputDecoder one per byte with its held-back bytes.
            var chars = new char[buffer.Length + PipeOutputDecoder.MaxPendingBytes];
            try
            {
                int read;
                while ((read = await stream.ReadAsync(buffer).ConfigureAwait(false)) > 0)
                {
                    if (_ignoring)
                    {
                        last.Add(buffer.AsSpan(0, read));
                        continue;
                    }

                    var count = decoder.GetChars(buffer, 0, read, chars, 0, flush: false);
                    watcher.Append(chars.AsSpan(0, count));
                    lock (_tail)
                    {
                        _tail.Append(chars, 0, count);
                        if (_tail.Length > MaxTail)
                            _tail.Remove(0, _tail.Length - MaxTail / 2);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException)
            {
                // The process was stopped while its output was read.
            }
        }
    }

    /// <summary>The last bytes of a stream, at most <see cref="Capacity"/> of them.</summary>
    private sealed class LastBytes
    {
        private const int Capacity = 8192;
        private readonly byte[] _bytes = new byte[Capacity];
        private int _count;

        internal void Add(ReadOnlySpan<byte> bytes)
        {
            lock (_bytes)
            {
                // A read is smaller than the capacity. The older bytes move up only as far as needed to make room.
                var kept = Math.Min(_count, Capacity - bytes.Length);
                _bytes.AsSpan(_count - kept, kept).CopyTo(_bytes);
                bytes.CopyTo(_bytes.AsSpan(kept));
                _count = kept + bytes.Length;
            }
        }

        internal string Decode(Decoder decoder)
        {
            lock (_bytes)
            {
                var chars = new char[_count + PipeOutputDecoder.MaxPendingBytes];
                return new string(chars, 0, decoder.GetChars(_bytes, 0, _count, chars, 0, flush: true));
            }
        }
    }
}
