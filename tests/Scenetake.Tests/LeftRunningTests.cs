using System.Diagnostics;
using Scenetake.TestSupport;

namespace Scenetake.Tests;

// A command that leaves a program running, as `npm run dev &` does (.github/docs/specs/spec_scenario.md → Background steps).

public sealed class LeftRunningTests
{
    // A folder for the files the tests write, removed after the last test of the class.
    private static readonly string Work = Directory.CreateTempSubdirectory("scenetake-left-running-test-").FullName;

    [After(Class)]
    public static void RemoveWork() => Directory.Delete(Work, recursive: true);

    [Test]
    public async Task EndsInAmpersand() => await Assert.That(LeftRunningCases.EndsInAmpersand()).IsTrue();

    [Test]
    public async Task WaitEndsWithTheOutput() => await Assert.That(await LeftRunningCases.WaitEndsWithTheOutputAsync()).IsTrue();

    [Test]
    public async Task IntegrationPipeStepWarns() => await Assert.That(LeftRunningCases.IntegrationPipeStepWarns(TestEnv.Binary, Work)).IsTrue();

    [Test]
    public async Task IntegrationTimeoutEndsTheWait() => await Assert.That(LeftRunningCases.IntegrationTimeoutEndsTheWait(TestEnv.Binary, Work)).IsTrue();

    [Test]
    public async Task IntegrationPtyStepWarns() => await Assert.That(LeftRunningCases.IntegrationPtyStepWarns(TestEnv.Binary, Work)).IsTrue();
}

internal static class LeftRunningCases
{
    private const string Settings = "shell: bash\nsettings:\n  typing-speed: 0.001\n  pre-delay: 0\n  post-delay: 0\n";

    private static bool Expect(bool condition, string message)
    {
        if (!condition)
            Console.Error.WriteLine($"  {message}");
        return condition;
    }

    internal static bool EndsInAmpersand()
    {
        var ok = true;
        foreach (var (cmd, shell, expected) in new (string, string, bool)[]
        {
            ("npm run dev &", "/bin/bash", true),
            ("server&", "zsh", true),
            ("cd app\nserver &\n", "bash", true),
            ("Start-Server &", "pwsh.exe", true),
            ("echo hi", "bash", false),
            ("a & b", "bash", false),
            ("a &&", "bash", false),
            ("echo \\&", "bash", false),
            ("echo `&", "pwsh", false),
            ("echo '&'", "bash", false),
            // In cmd it only separates commands.
            ("server &", "cmd.exe", false),
        })
        {
            ok &= Expect(LeftRunning.EndsInAmpersand(cmd, shell) == expected, $"{shell}: {cmd}");
        }

        return ok;
    }

    internal static async Task<bool> WaitEndsWithTheOutputAsync()
    {
        // Output that ended needs no wait. A wait that is canceled ends at once, and so does a failed read.
        await LeftRunning.WaitForEndAsync(Task.CompletedTask, "unused", CancellationToken.None);
        using var cancel = new CancellationTokenSource();
        var open = new TaskCompletionSource();
        var waiting = LeftRunning.WaitForEndAsync(open.Task, "unused", cancel.Token);
        var waited = !waiting.IsCompleted;
        await cancel.CancelAsync();
        var canceled = false;
        try
        {
            await waiting;
        }
        catch (OperationCanceledException)
        {
            canceled = true;
        }

        var failed = false;
        try
        {
            await LeftRunning.WaitForEndAsync(Task.FromException(new IOException("gone")), "unused", CancellationToken.None);
        }
        catch (IOException)
        {
            failed = true;
        }

        return Expect(waited && canceled, $"waited {waited}, canceled {canceled}") && Expect(failed, "a failed read was lost");
    }

    private static (int ExitCode, string Stderr, string Cast, TimeSpan Elapsed) Run(string scenetake, string work, string name, string body)
    {
        var scenario = Path.Combine(work, name + ".yaml");
        File.WriteAllText(scenario, Settings + body);
        var stopwatch = Stopwatch.StartNew();
        var (exit, stderr) = Mp4FfmpegCases.Exec(scenetake, work, [scenario]);
        var cast = Path.ChangeExtension(scenario, ".cast");
        return (exit, stderr, File.Exists(cast) ? File.ReadAllText(cast) : "", stopwatch.Elapsed);
    }

    internal static bool IntegrationPipeStepWarns(string scenetake, string work)
    {
        // The output ends with the program, 8 s later, so the recording waits, and says why after 5 s. A program whose
        // output goes elsewhere keeps nothing open.
        var run = Run(scenetake, work, "pipe", "pre:\n  - sleep 8 &\nsteps:\n  - sleep 8 &\n  - sleep 8 >/dev/null 2>&1 &\n  - echo after\n");
        return Expect(run.ExitCode == 0 && run.Cast.Contains("after", StringComparison.Ordinal), $"exit {run.ExitCode}: {run.Stderr}")
            && Expect(run.Stderr.Contains("Warning: a pre command ended, but a program it started still runs and keeps its output open, so scenetake waits for it: sleep 8 &", StringComparison.Ordinal), $"pre: {run.Stderr}")
            && Expect(run.Stderr.Contains("Warning: step 1 ended, but a program it started still runs and keeps its output open, so the recording waits for it: sleep 8 &", StringComparison.Ordinal), $"step 1: {run.Stderr}")
            && Expect(run.Stderr.Contains("'background: true'", StringComparison.Ordinal) && run.Stderr.Split("Warning:").Length == 3, $"warnings: {run.Stderr}");
    }

    internal static bool IntegrationTimeoutEndsTheWait(string scenetake, string work)
    {
        // A timeout ended a command that ran, and did not end the wait for a program that a command left running.
        var run = Run(scenetake, work, "timeout", "steps:\n  - run: echo started; sleep 60 &\n    timeout: 2\n  - echo after\n");
        return Expect(run.ExitCode == 0 && run.Cast.Contains("started", StringComparison.Ordinal) && run.Cast.Contains("after", StringComparison.Ordinal), $"exit {run.ExitCode}: {run.Stderr}{run.Cast}")
            && Expect(run.Stderr.Contains("stopped after 2 s (timeout)", StringComparison.Ordinal) && !run.Stderr.Contains("Warning", StringComparison.Ordinal), run.Stderr)
            && Expect(run.Elapsed < TimeSpan.FromSeconds(30), $"took {run.Elapsed.TotalSeconds:F1} s");
    }

    internal static bool IntegrationPtyStepWarns(string scenetake, string work)
    {
        var run = Run(scenetake, work, "pty", "steps:\n  - run: sleep 60 &\n    pty: true\n  - run: sleep 0.1 & wait\n    pty: true\n  - echo after\n");
        return Expect(run.ExitCode == 0 && run.Cast.Contains("after", StringComparison.Ordinal), $"exit {run.ExitCode}: {run.Stderr}")
            && Expect(run.Stderr.Contains("Warning: step 1 ends in '&', and a pty step's terminal closes when its shell ends, which ends the program it started.", StringComparison.Ordinal), run.Stderr)
            && Expect(run.Stderr.Contains("'background: true'", StringComparison.Ordinal) && !run.Stderr.Contains("step 2 ends", StringComparison.Ordinal), $"warnings: {run.Stderr}")
            && Expect(run.Elapsed < TimeSpan.FromSeconds(30), $"took {run.Elapsed.TotalSeconds:F1} s");
    }
}
