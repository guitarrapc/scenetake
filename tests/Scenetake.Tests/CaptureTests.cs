using static Scenetake.Core.ScenarioCast;
using Scenetake.TestSupport;

namespace Scenetake.Tests;

// What `capture --save-scenario` keeps of the output, and a capture whose command waits for keys
// (.github/docs/specs/spec_cli.md → Capture).

public sealed class CaptureTests
{
    // A folder for the files the tests write, removed after the last test of the class.
    private static readonly string Work = Directory.CreateTempSubdirectory("scenetake-capture-test-").FullName;

    [After(Class)]
    public static void RemoveWork() => Directory.Delete(Work, recursive: true);

    [Test]
    public async Task SavedScenarioKeepsTheOutput() => await Assert.That(CaptureCases.SavedScenarioKeepsTheOutput()).IsTrue();

    [Test]
    public async Task InteractiveStep() => await Assert.That(CaptureCases.InteractiveStep()).IsTrue();

    [Test]
    public async Task InteractiveStepTakesTheTypedKeys() => await Assert.That(CaptureCases.InteractiveStepTakesTheTypedKeys()).IsTrue();

    [Test]
    public async Task NoteSaysWhatToDo() => await Assert.That(CaptureCases.NoteSaysWhatToDo()).IsTrue();

    [Test]
    public async Task IntegrationSavedScenarioRecordsTheSame() => await Assert.That(CaptureCases.IntegrationSavedScenarioRecordsTheSame(TestEnv.Binary, Work)).IsTrue();

    [Test]
    public async Task IntegrationSavedScenarioKeepsFontPathAndNumericTime() => await Assert.That(Skipping.Run(() => CaptureCases.IntegrationSavedScenarioKeepsFontPathAndNumericTime(TestEnv.Binary, Work))).IsTrue();

    [Test]
    public async Task IntegrationWaitingCommandIsNoted() => await Assert.That(CaptureCases.IntegrationWaitingCommandIsNoted(TestEnv.Binary, Work)).IsTrue();
}

internal static class CaptureCases
{
    private static bool Expect(bool condition, string message)
    {
        if (!condition)
            Console.Error.WriteLine($"  {message}");
        return condition;
    }

    private static (string Yaml, string Error) Finish(CaptureRequest request, OutputFormat format, string? outputName = null, Mp4Options? mp4 = null, int? maxFps = null, StillTime? at = null)
    {
        var finished = request.TryFinish(null, null, null, null, new StyleOptions(), format, outputName, mp4 ?? new Mp4Options(), maxFps, at, out _, out var error);
        return finished ? (request.Yaml, "") : ("", error);
    }

    internal static bool SavedScenarioKeepsTheOutput()
    {
        // The format and the options that are no render keys, so 'scenetake demos/help.yaml' writes the same file.
        var demos = Path.GetFullPath("demos");
        string In(params string[] parts) => Path.GetFullPath(Path.Combine([demos, .. parts]));
        var ok = true;
        foreach (var (what, outputs, format, name, mp4, maxFps, at) in new (string, string, OutputFormat, string?, Mp4Options?, int?, StillTime?)[]
        {
            ("a cast", "", OutputFormat.Cast, null, null, null, null),
            ("an SVG", "outputs:\n  - format: svg\n", OutputFormat.Svg, null, null, null, null),
            ("its frame rate", "outputs:\n  - format: svg\n    max-fps: 10\n", OutputFormat.Svg, null, null, 10, null),
            ("a moment", "outputs:\n  - format: svg\n    at: 2.5\n", OutputFormat.Svg, null, null, null, new StillTime(2.5, null)),
            ("a moment that a double writes with an exponent", "outputs:\n  - format: png\n    at: 1E-05\n", OutputFormat.Png, null, null, null, new StillTime(0.00001, null)),
            ("the final screen", "outputs:\n  - format: png\n    at: end\n", OutputFormat.Png, null, null, null, new StillTime(double.PositiveInfinity, null)),
            ("a font", "outputs:\n  - format: png\n    font-file: \"../fonts/a b.ttf\"\n", OutputFormat.Png, null, new Mp4Options { FontFile = In("..", "fonts", "a b.ttf") }, null, null),
            ("an mp4's size", "outputs:\n  - format: mp4\n    fps: 12\n    crf: 30\n    size: 640x480\n", OutputFormat.Mp4, null, new Mp4Options { Fps = 12, Crf = 30, Size = (640, 480) }, null, null),
            ("a GIF's shape", "outputs:\n  - format: gif\n    max-size: 640x480\n    size: \"16:9\"\n", OutputFormat.Gif, null, new Mp4Options { MaxSize = (640, 480), Shape = (16, 9) }, null, null),
            // The image is where -o put it. A name next to the scenario, under the scenario's, needs no file.
            ("a name elsewhere", "outputs:\n  - format: svg\n    file: \"../img/a.b.svg\"\n", OutputFormat.Svg, In("..", "img", "a.b.svg"), null, null, null),
            ("a name without an extension", "outputs:\n  - format: gif\n    file: \"v1.5.gif\"\n", OutputFormat.Gif, In("v1.5"), null, null, null),
            ("the scenario's own name", "outputs:\n  - format: svg\n", OutputFormat.Svg, In("help.svg"), null, null, null),
        })
        {
            var (yaml, error) = Finish(new CaptureRequest { Command = "mycli --help", SavePath = In("help.yaml") }, format, name, mp4, maxFps, at);
            ok &= Expect(yaml == ScenarioSchema.ModeLine + "title: \"mycli --help\"\n" + outputs + "steps:\n  - run: \"mycli --help\"\n    pty: true\n", $"{what}: {error}{Environment.NewLine}{yaml}");
            var problems = ScenarioSchemaCases.Problems(ScenarioSchemaCases.ReadYaml(yaml));
            ok &= Expect(problems.Count == 0, $"{what}, schema: {string.Join(", ", problems)}");
        }

        return ok;
    }

    internal static bool InteractiveStep()
    {
        var (yaml, error) = Finish(new CaptureRequest { Command = "vim", Interactive = true }, OutputFormat.Svg);
        var ok = Expect(yaml.EndsWith("  - run: \"vim\"\n    pty: true\n    interactive: true\n", StringComparison.Ordinal), $"interactive: {error}{Environment.NewLine}{yaml}");
        ok &= Expect(Finish(new CaptureRequest { Command = "vim", Interactive = true, Pipe = true }, OutputFormat.Svg).Error.Contains("--interactive needs a PTY", StringComparison.Ordinal), "--pipe");
        ok &= Expect(Finish(new CaptureRequest { Command = "vim", Interactive = true, Timeout = 3 }, OutputFormat.Svg).Error.Contains("--interactive ends when the command does", StringComparison.Ordinal), "--timeout");
        return ok;
    }

    // capture --interactive --save-scenario: the keys typed take the place of interactive: true, and the scenario then
    // types them. Anything else in the file stays as it was.
    internal static bool InteractiveStepTakesTheTypedKeys()
    {
        var request = new CaptureRequest { Command = "git log --oneline | fzf", Interactive = true, SavePath = Path.GetFullPath("log.yaml") };
        var (yaml, error) = Finish(request, OutputFormat.Svg);
        var typed = new SavedStepKeys(1, request.Command, 0.05,
            [KeyRecordingCases.At(5.2, "f"), KeyRecordingCases.At(5.3, "i"), KeyRecordingCases.At(5.4, "x"), KeyRecordingCases.At(6.3, "\u001b[B"), KeyRecordingCases.At(6.7, "\u001b:"), KeyRecordingCases.At(7.0, "\r")], []);
        var keys = RecordedKeys.FormatKeys(typed, requireCompleteInput: true);
        var ok = Expect(keys is not null && error.Length == 0, $"no keys: {error}");
        if (!ok)
            return false;

        var saved = request.YamlWithKeys(keys!);
        ok &= Expect(saved == yaml[..^"    interactive: true\n".Length] + keys, $"keys in place of interactive: true:{Environment.NewLine}{saved}");
        ok &= Expect(!saved.Contains("interactive", StringComparison.Ordinal), $"still interactive:{Environment.NewLine}{saved}");
        var problems = ScenarioSchemaCases.Problems(ScenarioSchemaCases.ReadYaml(saved));
        ok &= Expect(problems.Count == 0, $"schema: {string.Join(", ", problems)}");
        var scenario = ParseScenario(saved);
        ok &= Expect(FindStepKeyError(scenario) is null, $"error: {FindStepKeyError(scenario)}{Environment.NewLine}{saved}");
        if (!ok)
            return false;

        var written = string.Concat(BuildKeyActions(ParseCommand(scenario.Steps![0]).Extra, 0.05, 0, new Random(1)).Select(static action => action.Text));
        ok &= Expect(written == "fix\u001b[B\u001b:\r", $"keys write {KeyRecordingCases.Show(written)}{Environment.NewLine}{saved}");

        // Nothing to type, nothing typed or only a click, and the step stays interactive. A step that is not interactive
        // has no line to replace.
        ok &= Expect(RecordedKeys.FormatKeys(typed with { Input = [] }, requireCompleteInput: true) is null, "keys without a key typed");
        var click = typed with { Input = [KeyRecordingCases.At(1.0, "\u001b[<0;3;4M")] };
        ok &= Expect(RecordedKeys.FormatKeys(click, requireCompleteInput: true) is null, "keys for a click");
        var mixed = click with { Input = [KeyRecordingCases.At(0.5, "x"), .. click.Input] };
        ok &= Expect(RecordedKeys.FormatKeys(mixed, requireCompleteInput: true) is null, "typing does not replace a session that also needs a click");
        var paste = typed with { Input = [KeyRecordingCases.At(1, "\u001b[200~pasted\ntext\u001b[201~")] };
        ok &= Expect(RecordedKeys.FormatKeys(paste, requireCompleteInput: true) is null, "bracketed paste keeps the session interactive");
        ok &= Expect(request.YamlWithKeys(keys!, warnAboutPasswords: true).Contains("# " + RecordedKeys.WindowsPasswordWarning, StringComparison.Ordinal), "Windows password note");
        ok &= Expect(RecordedKeys.FormatKeys(click) is { } notes && notes.Contains("not saved: mouse input", StringComparison.Ordinal), "the --save-keys file still notes the click");
        var plain = new CaptureRequest { Command = "git log", SavePath = Path.GetFullPath("plain.yaml") };
        var (plainYaml, _) = Finish(plain, OutputFormat.Svg);
        ok &= Expect(plain.YamlWithKeys(keys!) == plainYaml, $"keys in a step that is not interactive:{Environment.NewLine}{plain.YamlWithKeys(keys!)}");
        return ok;
    }

    internal static bool NoteSaysWhatToDo()
    {
        // With a saved scenario the same capture is refused, since the file is there. Without a terminal nobody types.
        var ok = true;
        foreach (var (what, note, expected, unexpected) in new (string, string, string[], string[])[]
        {
            ("at a terminal", CaptureWait.Note(null, terminal: true, finalScreen: false), ["Ctrl+C", "--interactive ", "--timeout 5 ", "'keys' in a scenario"], ["--at", "'interactive"]),
            ("without one", CaptureWait.Note(null, terminal: false, finalScreen: false), ["--timeout 5 ", "'keys' in a scenario"], ["Ctrl+C", "interactive"]),
            ("a PNG", CaptureWait.Note(null, terminal: true, finalScreen: true), ["--timeout 5 --at 4 "], []),
            ("saved", CaptureWait.Note("demos/v.yaml", terminal: true, finalScreen: false), ["give the step in demos/v.yaml", "'interactive: true'", "'timeout: 5'", "'keys'"], ["--interactive", "--timeout", "at: 4"]),
            ("a saved PNG", CaptureWait.Note("demos/v.yaml", terminal: false, finalScreen: true), ["'timeout: 5'", "'at: 4' in outputs"], ["interactive", "--"]),
        })
        {
            ok &= Expect(expected.All(text => note.Contains(text, StringComparison.Ordinal)) && !unexpected.Any(text => note.Contains(text, StringComparison.Ordinal)), $"{what}:{Environment.NewLine}{note}");
            ok &= Expect(note.All(c => c is '\r' or '\n' or (>= ' ' and <= '~')) && note.Split('\n').All(line => line.TrimEnd('\r').Length <= 110), $"{what}, ASCII and its width:{Environment.NewLine}{note}");
        }

        return ok;
    }

    internal static bool IntegrationSavedScenarioRecordsTheSame(string scenetake, string work)
    {
        TestEnv.RequireOnPath("bash");
        string In(params string[] parts) => Path.Combine([work, .. parts]);
        (int ExitCode, string Stderr) Run(params string[] args) => Mp4FfmpegCases.Exec(scenetake, work, args);

        // Rounding to 0.75 would include the first character typed. The space starts the path stored in YAML.
        var capture = Run("capture", "--shell", "bash", "--at", "0.74999", "--theme", "dracula", "-o", "demos/ help.svg", "--save-scenario", "demos/help.yaml", "--", "echo", "hello");
        var ok = Expect(capture.ExitCode == 0 && File.Exists(In("demos", " help.svg")) && File.Exists(In("demos", "help.cast")) && !File.Exists(In("demos", " help.cast")) && !File.Exists(In("demos", "help.svg"))
            && capture.Stderr.Contains("record it again with: scenetake demos/help.yaml)", StringComparison.Ordinal) && !capture.Stderr.Contains("Note:", StringComparison.Ordinal),
            $"capture: exit {capture.ExitCode}{Environment.NewLine}{capture.Stderr}");
        if (!ok)
            return false;

        var image = File.ReadAllText(In("demos", " help.svg"));
        var cast = File.ReadAllText(In("demos", "help.cast"));
        File.Delete(In("demos", " help.svg"));
        var again = Run("--strict", "demos/help.yaml");
        ok &= Expect(again.ExitCode == 0 && File.Exists(In("demos", " help.svg")) && File.ReadAllText(In("demos", " help.svg")) == image && File.ReadAllText(In("demos", "help.cast")) == cast
            && again.Stderr.Contains("Compared with the earlier cast: all 1 step printed the same", StringComparison.Ordinal) && !image.Contains("@keyframes", StringComparison.Ordinal),
            $"again: exit {again.ExitCode}{Environment.NewLine}{again.Stderr}");

        // The same capture again names the command that records the saved file, with its outputs. A scenario that lists
        // none needs the format.
        var exists = Run("capture", "--shell", "bash", "--at", "1", "--save-scenario", "demos/help.yaml", "--", "echo", "other");
        ok &= Expect(exists.ExitCode == 1 && exists.Stderr.Contains("demos/help.yaml already exists. Record it with: scenetake demos/help.yaml", StringComparison.Ordinal), $"exists: {exists.Stderr}");
        File.WriteAllText(In("plain.yaml"), "steps:\n  - echo hi\n");
        var plain = Run("capture", "--save-scenario", "plain.yaml", "--", "echo", "other");
        ok &= Expect(plain.ExitCode == 1 && plain.Stderr.Contains("Record it with: scenetake --format svg plain.yaml", StringComparison.Ordinal), $"plain: {plain.Stderr}");

        // A cast is all that a capture of a cast writes, and its name is the only one -o can give.
        var only = Run("capture", "--shell", "bash", "--pipe", "--format", "cast", "-o", "only", "--save-scenario", "cast.yaml", "--", "echo", "hello");
        ok &= Expect(only.ExitCode == 0 && File.Exists(In("only.cast")) && !File.Exists(In("cast.cast")) && !File.ReadAllText(In("cast.yaml")).Contains("outputs:", StringComparison.Ordinal), $"cast: exit {only.ExitCode}{Environment.NewLine}{only.Stderr}");
        return ok;
    }

    internal static bool IntegrationSavedScenarioKeepsFontPathAndNumericTime(string scenetake, string work)
    {
        TestEnv.RequireOnPath("bash");
        const string font = " face.ttf";
        const string scenario = "font-time.yaml";
        var image = Path.Combine(work, "font-time.png");
        File.Copy(Mp4RenderCases.InstalledSingleFaceTrueType(), Path.Combine(work, font));
        var capture = Mp4FfmpegCases.Exec(scenetake, work,
            ["capture", "--shell", "bash", "--pipe", "--format", "png", "--at", "1000000000000000000000", "--font-file", font, "--save-scenario", scenario, "--", "echo", "hello"]);
        if (!Expect(capture.ExitCode == 0 && File.Exists(image), capture.Stderr))
            return false;

        var before = File.ReadAllBytes(image);
        File.Delete(image);
        var again = Mp4FfmpegCases.Exec(scenetake, work, [scenario]);
        return Expect(again.ExitCode == 0 && File.Exists(image) && before.AsSpan().SequenceEqual(File.ReadAllBytes(image)), again.Stderr);
    }

    internal static bool IntegrationWaitingCommandIsNoted(string scenetake, string work)
    {
        TestEnv.RequireOnPath("bash");
        (int ExitCode, string Stderr) Run(params string[] args) => Mp4FfmpegCases.Exec(scenetake, work, args);

        // It waits for a key that does not come, as vim does, and ends by itself so the test does.
        var waiting = Run("capture", "--shell", "bash", "-o", "waiting", "read -t 7 -p 'Name? ' name || true");
        var ok = Expect(waiting.ExitCode == 0 && waiting.Stderr.Contains("Note: the command still runs after 5 s.", StringComparison.Ordinal)
            && File.ReadAllText(Path.Combine(work, "waiting.cast")).Contains("Name? ", StringComparison.Ordinal), $"waiting: exit {waiting.ExitCode}{Environment.NewLine}{waiting.Stderr}");
        // One that its timeout stops needs no note, and neither does one that ends.
        foreach (var args in new string[][] { ["--timeout", "6", "sleep 60"], ["echo hi"] })
        {
            var ended = Run(["capture", "--shell", "bash", "-o", "ended", .. args]);
            ok &= Expect(ended.ExitCode == 0 && !ended.Stderr.Contains("Note:", StringComparison.Ordinal), $"{args[^1]}: exit {ended.ExitCode}{Environment.NewLine}{ended.Stderr}");
        }

        // No terminal to type in: an error before anything runs, which says what to use instead.
        var interactive = Run("capture", "--interactive", "-o", "interactive", "vim");
        ok &= Expect(interactive.ExitCode == 1 && interactive.Stderr.Contains("Error: --interactive needs a real terminal to type in", StringComparison.Ordinal)
            && !File.Exists(Path.Combine(work, "interactive.cast")), $"interactive: exit {interactive.ExitCode}{Environment.NewLine}{interactive.Stderr}");
        return ok;
    }
}
