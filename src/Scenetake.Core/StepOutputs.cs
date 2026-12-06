using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Globalization;

namespace Scenetake.Core;

internal enum RecordedStepKind
{
    Pipe,
    Pty,
    Interactive,
}

/// <summary>
/// One step's output in an outputs file: for a pipe step its stdout and stderr chunks, for a PTY step its bytes
/// after <see cref="ScenarioCast.RemovePtyLeadingInit"/>, and for an interactive step its output as timed in the
/// cast. Times are exact, so a replay composes the cast the run wrote.
/// </summary>
internal sealed class RecordedStep
{
    internal required string Run { get; init; }
    internal required RecordedStepKind Kind { get; init; }
    internal int ExitCode { get; init; }

    /// <summary>A non-interactive PTY step on Windows: the 1-based cursor that ConPTY started at.</summary>
    internal (int Row, int Column)? Cursor { get; init; }

    internal IReadOnlyList<PipeStreamChunk> PipeChunks { get; init; } = [];
    internal IReadOnlyList<TimedBytes> PtyChunks { get; init; } = [];

    /// <summary>
    /// A PTY step with <c>keys</c>: when each compared key went out (<see cref="CommandExecution.ScreenKeyTimes"/>),
    /// on the clock of <see cref="PtyChunks"/>. A replay plays no key, so without these its cast would lack the
    /// screen times that the recording's cast has, and the two casts would differ.
    /// </summary>
    internal IReadOnlyList<TimeSpan>? ScreenKeyTimes { get; init; }
    internal ComposedPtyOutput? Composed { get; init; }

    /// <summary>
    /// The run text as the recording masked it, when masking changed it. A replay may not know the secret, such as one
    /// that <c>pre</c> exported, and the cast's step ids must not depend on that.
    /// </summary>
    internal string? MaskedRun { get; init; }

    /// <summary>
    /// The name of the folder the step started in, as the prompt's <c>{dir}</c> showed it. Kept only when the prompt
    /// shows the folder, so a replay draws the same prompt.
    /// </summary>
    internal string? Folder { get; init; }

    /// <summary>
    /// The prompt the shell drew before the step (settings.shell-prompt), as the cast shows it, masked. Kept only when
    /// the scenario had set a prompt of its own by then, so a replay draws the same prompt.
    /// </summary>
    internal string? Prompt { get; init; }

    private static string? ChangedText(string run, string? maskedRun) => maskedRun == run ? null : maskedRun;

    internal static RecordedStep Pipe(string run, int exitCode, IReadOnlyList<PipeStreamChunk> chunks, string? maskedRun = null, string? folder = null, string? prompt = null) =>
        new() { Run = run, Kind = RecordedStepKind.Pipe, ExitCode = exitCode, PipeChunks = chunks, MaskedRun = ChangedText(run, maskedRun), Folder = folder, Prompt = prompt };

    internal static RecordedStep Pty(string run, int exitCode, (int Row, int Column)? cursor, IReadOnlyList<TimedBytes> chunks, string? maskedRun = null, string? folder = null, string? prompt = null, IReadOnlyList<TimeSpan>? screenKeyTimes = null) =>
        new() { Run = run, Kind = RecordedStepKind.Pty, ExitCode = exitCode, Cursor = cursor, PtyChunks = chunks, MaskedRun = ChangedText(run, maskedRun), Folder = folder, Prompt = prompt, ScreenKeyTimes = screenKeyTimes };

    internal static RecordedStep Interactive(string run, int exitCode, ComposedPtyOutput output, string? maskedRun = null, string? folder = null, string? prompt = null) =>
        new() { Run = run, Kind = RecordedStepKind.Interactive, ExitCode = exitCode, Composed = output, MaskedRun = ChangedText(run, maskedRun), Folder = folder, Prompt = prompt };

    internal static string KindName(RecordedStepKind kind) => kind switch
    {
        RecordedStepKind.Pty => "pty",
        RecordedStepKind.Interactive => "interactive",
        _ => "pipe",
    };
}

/// <summary>
/// The outputs file (<c>samples/&lt;name&gt;.outputs.json</c>): what each step printed during the run that wrote the
/// cast. The CLI writes it when <c>SCENETAKE_OUTPUTS</c> names a file; the playground replays it. It is committed
/// and shared like the cast, so OSC text that the cast leaves out is masked (<see cref="OscMasker"/>), and an
/// interactive step keeps no typed keys.
/// </summary>
internal sealed class StepOutputs
{
    internal const int FormatVersion = 1;
    internal const string EnvironmentVariable = "SCENETAKE_OUTPUTS";

    internal required string Scenetake { get; init; }
    internal required string Os { get; init; }
    internal required string Shell { get; init; }
    internal int Width { get; init; }
    internal int Height { get; init; }
    internal required IReadOnlyList<RecordedStep> Steps { get; init; }

    /// <summary>The folder the closing prompt showed, when the prompt shows the folder (<see cref="RecordedStep.Folder"/>).</summary>
    internal string? EndFolder { get; init; }

    /// <summary>The prompt the shell drew for the closing prompt, when the scenario had set one (<see cref="RecordedStep.Prompt"/>).</summary>
    internal string? EndPrompt { get; init; }

    internal IReadOnlyList<string> MaskedTitles { get; init; } = [];

    // An outputs file stores the visible spelling only. Match all visible characters before reusing its redaction.
    internal string? ReplayTitle(string? title)
    {
        if (title is null)
            return null;
        foreach (var masked in MaskedTitles)
            if (MatchesMaskedTitle(title.AsSpan(), masked.AsSpan()))
                return masked;
        return title;
    }

    private static bool MatchesMaskedTitle(ReadOnlySpan<char> title, ReadOnlySpan<char> masked)
    {
        while (!masked.IsEmpty)
        {
            var stars = masked.IndexOf('*');
            if (stars < 0)
                return title.SequenceEqual(masked);
            if (!title.StartsWith(masked[..stars], StringComparison.Ordinal))
                return false;
            title = title[stars..];
            masked = masked[stars..];

            var columns = masked.IndexOfAnyExcept('*');
            if (columns < 0)
                columns = masked.Length;
            masked = masked[columns..];
            var nextStar = masked.IndexOf('*');
            var visibleSuffix = nextStar < 0 ? masked : masked[..nextStar];
            while (!title.IsEmpty && Rune.DecodeFromUtf16(title, out var rune, out var consumed) == System.Buffers.OperationStatus.Done)
            {
                // A visible combining mark can immediately follow a hidden value without adding a column.
                if (columns == 0 && !visibleSuffix.IsEmpty && title.StartsWith(visibleSuffix, StringComparison.Ordinal))
                    break;
                var category = Rune.GetUnicodeCategory(rune);
                var width = category is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.SpacingCombiningMark
                    ? 0 : ScreenBuffer.IsWideCodePoint(rune.Value) ? 2 : 1;
                if (columns < width)
                    break;
                columns -= width;
                title = title[consumed..];
            }
            if (columns != 0)
                return false;
        }
        return title.IsEmpty;
    }

    internal static string CurrentOs =>
        OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : "linux";

    internal void WriteFile(string path)
    {
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        Write(stream);
    }

    internal void Write(Stream stream)
    {
        using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions
        {
            Indented = true,
            NewLine = "\n",
            // Command output is mostly ASCII, but a sample may print Japanese or emoji, which stay readable.
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        });
        writer.WriteStartObject();
        writer.WriteNumber("version", FormatVersion);
        writer.WriteString("scenetake", Scenetake);
        writer.WriteString("os", Os);
        writer.WriteString("shell", Shell);
        writer.WriteNumber("width", Width);
        writer.WriteNumber("height", Height);
        if (EndFolder is { } endFolder)
            writer.WriteString("endFolder", endFolder);
        if (EndPrompt is { } endPrompt)
            writer.WriteString("endPrompt", endPrompt);
        if (MaskedTitles.Count > 0)
        {
            writer.WriteStartArray("maskedTitles");
            foreach (var title in MaskedTitles)
                writer.WriteStringValue(title);
            writer.WriteEndArray();
        }
        writer.WriteStartArray("steps");
        foreach (var step in Steps)
            WriteStep(writer, step);
        writer.WriteEndArray();
        writer.WriteEndObject();
        writer.Flush();
        stream.WriteByte((byte)'\n');
    }

    private static void WriteStep(Utf8JsonWriter writer, RecordedStep step)
    {
        writer.WriteStartObject();
        writer.WriteString("run", step.Run);
        if (step.MaskedRun is { } maskedRun)
            writer.WriteString("maskedRun", maskedRun);
        writer.WriteString("kind", RecordedStep.KindName(step.Kind));
        writer.WriteNumber("exitCode", step.ExitCode);
        if (step.Folder is { } folder)
            writer.WriteString("folder", folder);
        if (step.Prompt is { } prompt)
            writer.WriteString("prompt", prompt);
        if (step.Cursor is { } cursor)
        {
            writer.WriteStartObject("cursor");
            writer.WriteNumber("row", cursor.Row);
            writer.WriteNumber("column", cursor.Column);
            writer.WriteEndObject();
        }

        switch (step.Kind)
        {
            case RecordedStepKind.Pipe:
            {
                // stdout and stderr are separate streams, so each has its own OSC state.
                var stdoutMask = new OscMasker();
                var stderrMask = new OscMasker();
                writer.WriteStartArray("chunks");
                foreach (var chunk in step.PipeChunks)
                {
                    writer.WriteStartObject();
                    writer.WriteNumber("ticks", chunk.Time.Ticks);
                    if (chunk.IsStderr)
                        writer.WriteString("err", stderrMask.Mask(chunk.Text));
                    else
                        writer.WriteString("out", stdoutMask.Mask(chunk.Text));
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
                break;
            }

            case RecordedStepKind.Pty:
            {
                var mask = new OscMasker();
                writer.WriteStartArray("chunks");
                foreach (var chunk in step.PtyChunks)
                {
                    writer.WriteStartObject();
                    writer.WriteNumber("ticks", chunk.Time.Ticks);
                    writer.WriteBase64String("data", mask.Mask(chunk.Data.Span));
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
                if (step.ScreenKeyTimes is { } keyTimes)
                {
                    writer.WriteStartArray("keyTicks");
                    foreach (var time in keyTimes)
                        writer.WriteNumberValue(time.Ticks);
                    writer.WriteEndArray();
                }

                break;
            }

            case RecordedStepKind.Interactive:
            {
                var mask = new OscMasker();
                var composed = step.Composed ?? new ComposedPtyOutput([], 0);
                writer.WriteNumber("end", composed.End);
                writer.WriteStartArray("chunks");
                foreach (var (time, data) in composed.Chunks)
                {
                    writer.WriteStartObject();
                    writer.WriteNumber("time", time);
                    writer.WriteBase64String("data", mask.Mask(data.Span));
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
                break;
            }
        }

        writer.WriteEndObject();
    }

    /// <summary>Reads an outputs file. Throws <see cref="FormatException"/> when it is not one.</summary>
    internal static StepOutputs Parse(string json)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            throw new FormatException($"outputs file is not JSON: {ex.Message}", ex);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new FormatException("outputs file must be a JSON object");
            var version = RequireInt(root, "version");
            if (version != FormatVersion)
                throw new FormatException($"outputs file version {version} is not supported (expected {FormatVersion})");

            var steps = new List<RecordedStep>();
            if (!root.TryGetProperty("steps", out var stepsElement) || stepsElement.ValueKind != JsonValueKind.Array)
                throw new FormatException("outputs file has no steps array");
            foreach (var element in stepsElement.EnumerateArray())
                steps.Add(ParseStep(element));

            var maskedTitles = new List<string>();
            if (root.TryGetProperty("maskedTitles", out var titles) && titles.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in titles.EnumerateArray())
                    if (item.ValueKind == JsonValueKind.String && item.GetString() is { } title && title.Contains('*'))
                        maskedTitles.Add(title);
            }

            return new StepOutputs
            {
                Scenetake = OptionalString(root, "scenetake") ?? "",
                Os = OptionalString(root, "os") ?? "",
                Shell = OptionalString(root, "shell") ?? "",
                Width = RequireInt(root, "width"),
                Height = RequireInt(root, "height"),
                Steps = steps,
                EndFolder = OptionalString(root, "endFolder"),
                EndPrompt = OptionalString(root, "endPrompt"),
                MaskedTitles = maskedTitles,
            };
        }
    }

    private static RecordedStep ParseStep(JsonElement element)
    {
        var run = OptionalString(element, "run") ?? throw new FormatException("an outputs file step has no run");
        var maskedRun = OptionalString(element, "maskedRun");
        var folder = OptionalString(element, "folder");
        var prompt = OptionalString(element, "prompt");
        var kind = OptionalString(element, "kind") switch
        {
            "pipe" => RecordedStepKind.Pipe,
            "pty" => RecordedStepKind.Pty,
            "interactive" => RecordedStepKind.Interactive,
            var other => throw new FormatException($"an outputs file step has an unknown kind '{other}'"),
        };
        var exitCode = element.TryGetProperty("exitCode", out var exitElement) ? exitElement.GetInt32() : 0;
        (int Row, int Column)? cursor = element.TryGetProperty("cursor", out var cursorElement)
            ? (RequireInt(cursorElement, "row"), RequireInt(cursorElement, "column"))
            : null;
        var chunks = element.TryGetProperty("chunks", out var chunksElement) && chunksElement.ValueKind == JsonValueKind.Array
            ? chunksElement
            : default;

        switch (kind)
        {
            case RecordedStepKind.Pipe:
            {
                var pipeChunks = new List<PipeStreamChunk>();
                if (chunks.ValueKind == JsonValueKind.Array)
                {
                    foreach (var chunk in chunks.EnumerateArray())
                    {
                        var time = TimeSpan.FromTicks(chunk.GetProperty("ticks").GetInt64());
                        if (chunk.TryGetProperty("err", out var err))
                            pipeChunks.Add(new PipeStreamChunk(time, true, err.GetString() ?? ""));
                        else
                            pipeChunks.Add(new PipeStreamChunk(time, false, OptionalString(chunk, "out") ?? ""));
                    }
                }

                return RecordedStep.Pipe(run, exitCode, pipeChunks, maskedRun, folder, prompt);
            }

            case RecordedStepKind.Pty:
            {
                var ptyChunks = new List<TimedBytes>();
                if (chunks.ValueKind == JsonValueKind.Array)
                {
                    foreach (var chunk in chunks.EnumerateArray())
                        ptyChunks.Add(new TimedBytes(TimeSpan.FromTicks(chunk.GetProperty("ticks").GetInt64()), chunk.GetProperty("data").GetBytesFromBase64()));
                }

                List<TimeSpan>? keyTimes = null;
                if (element.TryGetProperty("keyTicks", out var keyTicks))
                {
                    if (keyTicks.ValueKind != JsonValueKind.Array)
                        throw new FormatException("the outputs file step's 'keyTicks' must be an array");

                    keyTimes = [];
                    long previousTicks = 0;
                    foreach (var ticks in keyTicks.EnumerateArray())
                    {
                        if (ticks.ValueKind != JsonValueKind.Number || !ticks.TryGetInt64(out var value))
                            throw new FormatException("the outputs file step's 'keyTicks' must contain 64-bit integers");
                        if (value < previousTicks)
                            throw new FormatException("the outputs file step's 'keyTicks' must be nonnegative and in chronological order");
                        keyTimes.Add(TimeSpan.FromTicks(value));
                        previousTicks = value;
                    }
                }

                return RecordedStep.Pty(run, exitCode, cursor, ptyChunks, maskedRun, folder, prompt, keyTimes);
            }

            default:
            {
                var output = new List<(double Time, ReadOnlyMemory<byte> Data)>();
                if (chunks.ValueKind == JsonValueKind.Array)
                {
                    foreach (var chunk in chunks.EnumerateArray())
                        output.Add((chunk.GetProperty("time").GetDouble(), chunk.GetProperty("data").GetBytesFromBase64()));
                }

                var end = element.TryGetProperty("end", out var endElement) ? endElement.GetDouble() : 0;
                return RecordedStep.Interactive(run, exitCode, new ComposedPtyOutput(output, end), maskedRun, folder, prompt);
            }
        }
    }

    private static int RequireInt(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : throw new FormatException($"outputs file has no integer '{name}'");

    private static string? OptionalString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}

/// <summary>
/// Masks the text of the OSC sequences that <see cref="CastOscFilter"/> leaves out of a cast: window titles,
/// working folders, hyperlink targets, and every other OSC that is not a color change. Each masked byte or char
/// becomes <c>x</c>, and the introducer, code, and terminator stay. Every chunk therefore keeps its length and
/// the bytes the filter decides on, and the filter drops the same text from a replay as from the run, where a
/// chunk that held only an OSC became an empty event and was removed.
/// </summary>
/// <remarks>The scan follows <see cref="CastOscFilter"/>'s states, and carries them from one chunk to the next.</remarks>
internal sealed class OscMasker
{
    private enum State
    {
        Ground,
        Escape,
        Code,
        Keep,
        KeepEscape,
        Drop,
        DropEscape,
    }

    private const char MaskChar = 'x';

    private State _state;
    private int _code;
    private int _digits;

    internal byte[] Mask(ReadOnlySpan<byte> input)
    {
        var output = input.ToArray();
        for (var i = 0; i < output.Length; i++)
        {
            if (IsMasked(output[i]))
                output[i] = (byte)MaskChar;
        }

        return output;
    }

    internal string Mask(string input)
    {
        if (_state == State.Ground && input.IndexOf('\u001b') < 0)
            return input;

        var output = input.ToCharArray();
        for (var i = 0; i < output.Length; i++)
        {
            if (IsMasked(output[i]))
                output[i] = MaskChar;
        }

        return new string(output);
    }

    /// <summary>Advances the scan over one byte or char; true when it is text of an OSC that the cast leaves out.</summary>
    private bool IsMasked(int c)
    {
        while (true)
        {
            switch (_state)
            {
                case State.Ground:
                    if (c == 0x1B)
                        _state = State.Escape;
                    return false;

                case State.Escape:
                    if (c == ']')
                    {
                        _state = State.Code;
                        _code = 0;
                        _digits = 0;
                        return false;
                    }

                    _state = State.Ground;
                    continue;

                case State.Code:
                    if (c is >= '0' and <= '9' && _digits < CastOscFilter.MaxCodeDigits)
                    {
                        _code = _code * 10 + (c - '0');
                        _digits++;
                        return false;
                    }

                    _state = _digits > 0 && CastOscFilter.IsColorCode(_code) ? State.Keep : State.Drop;
                    continue;

                case State.Keep:
                    if (c == 0x1B)
                        _state = State.KeepEscape;
                    else if (c is 0x07 or 0x18 or 0x1A)
                        _state = State.Ground;
                    return false;

                case State.KeepEscape:
                    if (c == '\\')
                    {
                        _state = State.Ground;
                        return false;
                    }

                    _state = State.Escape;
                    continue;

                case State.Drop:
                    if (c == 0x1B)
                    {
                        _state = State.DropEscape;
                        return false;
                    }

                    if (c is 0x07 or 0x18 or 0x1A)
                    {
                        _state = State.Ground;
                        return false;
                    }

                    return true;

                default: // DropEscape
                    if (c == '\\')
                    {
                        _state = State.Ground;
                        return false;
                    }

                    _state = State.Escape;
                    continue;
            }
        }
    }
}

/// <summary>A step of a replay: whether the outputs file had output for it, and what the reader should know.</summary>
internal sealed record ReplayedStep(int Index, string Run, string Kind, bool Recorded, IReadOnlyList<string> Notices);

/// <summary>
/// Gives each step the output that the outputs file recorded for it, for <see cref="ScenarioCast.GenerateAsync"/>.
/// A step matches a recorded step with the same run text and kind; the n-th such step takes the n-th recorded one,
/// and steps after the last take the last. A step without a match gets <see cref="NotRecordedLine"/>.
/// </summary>
internal sealed class StepOutputsReplay
{
    internal const string NotRecordedLine = "\u001b[2m# no recorded output in the playground\u001b[0m\n";

    private readonly StepOutputs _outputs;
    private readonly Dictionary<(string Run, RecordedStepKind Kind), List<RecordedStep>> _recorded = [];
    private readonly Dictionary<(string Run, RecordedStepKind Kind), int> _taken = [];

    internal StepOutputsReplay(StepOutputs outputs)
    {
        _outputs = outputs;
        foreach (var step in outputs.Steps)
        {
            var key = (step.Run, step.Kind);
            if (!_recorded.TryGetValue(key, out var list))
                _recorded[key] = list = [];
            list.Add(step);
        }
    }

    /// <summary>Whether a PTY step gets the recording's cursor, as ConPTY did when the outputs file was recorded.</summary>
    internal bool TrackPtyCursor => _outputs.Os == "windows";

    internal List<ReplayedStep> Steps { get; } = [];

    internal Task<CommandExecution> RunAsync(StepStart step) => Task.FromResult(Run(step));

    /// <summary>
    /// The run text as the recording masked it, for the step that <see cref="Run"/> takes next, or null when masking
    /// changed nothing or the step was not recorded. The command is typed before the step runs, and a secret that pre
    /// or an earlier step exported is known only to the recording.
    /// </summary>
    internal string? MaskedRun(string run, bool pty, bool interactive)
    {
        var key = (run, interactive ? RecordedStepKind.Interactive : pty ? RecordedStepKind.Pty : RecordedStepKind.Pipe);
        if (_recorded.TryGetValue(key, out var recorded))
            return recorded[Math.Min(_taken.GetValueOrDefault(key), recorded.Count - 1)].MaskedRun;

        // A step whose pty or interactive changed since the recording has no output here, but the same run text was
        // recorded under its other kind. Any masked copy of it shows what the recording hid.
        foreach (var step in _outputs.Steps)
        {
            if (step.Run == run && step.MaskedRun is { } masked)
                return masked;
        }

        return null;
    }

    /// <summary>
    /// The folder that the prompt showed for the step that <see cref="Run"/> takes next, as <see cref="MaskedRun"/>
    /// finds it. Null for a step that was not recorded, or a file recorded without a folder in the prompt.
    /// </summary>
    internal string? Folder(string run, bool pty, bool interactive) => Next(run, pty, interactive)?.Folder;

    /// <summary>The prompt the shell drew for the step that <see cref="Run"/> takes next, as <see cref="Folder"/> finds it, or null.</summary>
    internal string? Prompt(string run, bool pty, bool interactive) => Next(run, pty, interactive)?.Prompt;

    private RecordedStep? Next(string run, bool pty, bool interactive)
    {
        var key = (run, interactive ? RecordedStepKind.Interactive : pty ? RecordedStepKind.Pty : RecordedStepKind.Pipe);
        return _recorded.TryGetValue(key, out var recorded) ? recorded[Math.Min(_taken.GetValueOrDefault(key), recorded.Count - 1)] : null;
    }

    /// <summary>The folder the recording's closing prompt showed, or null.</summary>
    internal string? EndFolder => _outputs.EndFolder;

    /// <summary>The prompt the shell drew for the recording's closing prompt, or null.</summary>
    internal string? EndPrompt => _outputs.EndPrompt;

    internal CommandExecution Run(StepStart step)
    {
        // A step that shows nothing, a background step among them, was not recorded: it takes no recorded output, and
        // the steps list leaves it out.
        if (step.Show == StepShow.None || step.Background)
            return new CommandExecution(0, false, "", "", null, null, []);

        var kind = step.UseInteractive ? RecordedStepKind.Interactive : step.UsePty ? RecordedStepKind.Pty : RecordedStepKind.Pipe;
        var key = (step.Command.Cmd, kind);
        if (!_recorded.TryGetValue(key, out var recorded))
        {
            Steps.Add(new ReplayedStep(step.Index, step.Command.Cmd, RecordedStep.KindName(kind), false, []));
            return new CommandExecution(0, false, "", "", null, null, []) { Placeholder = NotRecordedLine };
        }

        var taken = _taken.GetValueOrDefault(key);
        _taken[key] = taken + 1;
        var source = recorded[Math.Min(taken, recorded.Count - 1)];

        var notices = new List<string>();
        if (kind != RecordedStepKind.Pipe && (step.Width != _outputs.Width || step.Height != _outputs.Height))
            notices.Add($"recorded in a {_outputs.Width}x{_outputs.Height} terminal, but this one is {step.Width}x{step.Height}, so the output may not fit");
        if (kind == RecordedStepKind.Pty && source.Cursor is { } recordedCursor && step.PtyStartCursor is { } cursor && cursor != recordedCursor)
            notices.Add($"recorded with the cursor at row {recordedCursor.Row}, column {recordedCursor.Column}, but here it starts at row {cursor.Row}, column {cursor.Column}, so the output may draw on other rows");
        Steps.Add(new ReplayedStep(step.Index, step.Command.Cmd, RecordedStep.KindName(kind), true, notices));

        return kind switch
        {
            RecordedStepKind.Pipe => new CommandExecution(source.ExitCode, false, "", "", null, null, source.PipeChunks) { MaskedRun = source.MaskedRun },
            RecordedStepKind.Pty => new CommandExecution(source.ExitCode, true, "", "", source.PtyChunks, null, null)
            {
                PtyLeadingInitRemoved = true,
                MaskedRun = source.MaskedRun,
                // Edited YAML can remove the keys while still matching the recorded output.
                ScreenKeyTimes = step.Keys.Count > 0 ? source.ScreenKeyTimes : null,
            },
            _ => new CommandExecution(source.ExitCode, true, "", "", null, null, null) { ComposedOutput = source.Composed, MaskedRun = source.MaskedRun },
        };
    }
}
