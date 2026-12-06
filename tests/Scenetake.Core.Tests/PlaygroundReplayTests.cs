using System.Diagnostics;
using System.Text;
using Scenetake.TestSupport;

namespace Scenetake.Core.Tests;

// The playground and the CLI's --replay replay outputs files instead of running commands
// (.github/docs/specs/spec_playground.md, spec_cli.md → Replay). These tests check that a replay gives the CLI's cast and
// SVG byte for byte, that steps match recorded output by run text, kind, and occurrence, and that an outputs file
// keeps no OSC text that the cast leaves out.

public sealed class PlaygroundReplayTests
{
    [Test]
    public async Task ReplayTitleMatchesVisibleTextAndRedactedWidth()
    {
        var outputs = new StepOutputs { Scenetake = "test", Os = "windows", Shell = "pwsh", Steps = [], MaskedTitles = ["Title ****", "Window ***", "Label ***\u0301"] };
        await Assert.That(outputs.ReplayTitle("Title 秘密")).IsEqualTo("Title ****");
        await Assert.That(outputs.ReplayTitle("Window abc")).IsEqualTo("Window ***");
        await Assert.That(outputs.ReplayTitle("Label abc\u0301")).IsEqualTo("Label ***\u0301");
        await Assert.That(outputs.ReplayTitle("A new title")).IsEqualTo("A new title");
        await Assert.That(outputs.ReplayTitle("")).IsEqualTo("");
        await Assert.That(outputs.ReplayTitle(null)).IsNull();
    }

    [Test]
    public async Task SamplesReplayToCommittedCasts() => await Assert.That(PlaygroundReplayCases.SamplesReplayToCommittedCasts(TestEnv.RepoRoot)).IsTrue();

    [Test]
    public async Task MaskedOscGivesSameFilteredEvents() => await Assert.That(PlaygroundReplayCases.MaskedOscGivesSameFilteredEvents()).IsTrue();

    [Test]
    public async Task MaskKeepsColorOscAndLength() => await Assert.That(PlaygroundReplayCases.MaskKeepsColorOscAndLength()).IsTrue();

    [Test]
    public async Task MaskCarriesStateAcrossChunks() => await Assert.That(PlaygroundReplayCases.MaskCarriesStateAcrossChunks()).IsTrue();

    [Test]
    public async Task OutputsFileRoundTripsExactly() => await Assert.That(PlaygroundReplayCases.OutputsFileRoundTripsExactly()).IsTrue();

    [Test]
    public async Task OutputsFileRejectsInvalidKeyTicks() => await Assert.That(PlaygroundReplayCases.OutputsFileRejectsInvalidKeyTicks()).IsTrue();

    [Test]
    public async Task OutputsFileMasksPrivateOsc() => await Assert.That(PlaygroundReplayCases.OutputsFileMasksPrivateOsc()).IsTrue();

    [Test]
    public async Task NthOccurrenceTakesNthRecording() => await Assert.That(PlaygroundReplayCases.NthOccurrenceTakesNthRecording()).IsTrue();

    [Test]
    public async Task ExtraOccurrenceTakesLastRecording() => await Assert.That(PlaygroundReplayCases.ExtraOccurrenceTakesLastRecording()).IsTrue();

    [Test]
    public async Task UnrecordedStepGetsPlaceholderLine() => await Assert.That(PlaygroundReplayCases.UnrecordedStepGetsPlaceholderLine()).IsTrue();

    [Test]
    public async Task KindMismatchGetsPlaceholderLine() => await Assert.That(PlaygroundReplayCases.KindMismatchGetsPlaceholderLine()).IsTrue();

    [Test]
    public async Task EditsBesidesRunKeepTheMatch() => await Assert.That(PlaygroundReplayCases.EditsBesidesRunKeepTheMatch()).IsTrue();

    [Test]
    public async Task PtySizeMismatchGivesNotice() => await Assert.That(PlaygroundReplayCases.PtySizeMismatchGivesNotice()).IsTrue();

    [Test]
    public async Task RecordedExitCodeWarns() => await Assert.That(PlaygroundReplayCases.RecordedExitCodeWarns()).IsTrue();

    [Test]
    public async Task ErrorsAreValuesNotExceptions() => await Assert.That(PlaygroundReplayCases.ErrorsAreValuesNotExceptions()).IsTrue();

    [Test]
    public async Task CropLeavingNothingStopsBeforeComposing() => await Assert.That(PlaygroundReplayCases.CropLeavingNothingStopsBeforeComposing()).IsTrue();

    [Test]
    public async Task NotAppliedKeysAreListed() => await Assert.That(PlaygroundReplayCases.NotAppliedKeysAreListed()).IsTrue();

    [Test]
    public async Task UnquotedColorsWarn() => await Assert.That(PlaygroundReplayCases.UnquotedColorsWarn()).IsTrue();

    [Test]
    public async Task CastTabAppliesOverrides() => await Assert.That(PlaygroundReplayCases.CastTabAppliesOverrides(TestEnv.RepoRoot)).IsTrue();

    [Test]
    public async Task FitAndCropApplyInThePlayground() => await Assert.That(PlaygroundReplayCases.FitAndCropApplyInThePlayground()).IsTrue();

    [Test]
    public async Task LengthAppliesInThePlayground() => await Assert.That(PlaygroundReplayCases.LengthAppliesInThePlayground()).IsTrue();

    [Test]
    public async Task PlayedLengthIsShown() => await Assert.That(PlaygroundReplayCases.PlayedLengthIsShown()).IsTrue();

    [Test]
    public async Task BackgroundImagesComeFromThePage() => await Assert.That(PlaygroundReplayCases.BackgroundImagesComeFromThePage()).IsTrue();

    [Test]
    public async Task RecordedScenarioReplaysToSameCast() => await Assert.That(PlaygroundReplayCases.RecordedScenarioReplaysToSameCast(TestEnv.Binary, TestEnv.RepoRoot)).IsTrue();

    [Test]
    public async Task CliReplayGivesSameCast() => await Assert.That(PlaygroundReplayCases.CliReplayGivesSameCast(TestEnv.Binary, TestEnv.RepoRoot)).IsTrue();

    [Test]
    public async Task CliReplayRefusesWhatItCannotReplay() => await Assert.That(PlaygroundReplayCases.CliReplayRefusesWhatItCannotReplay(TestEnv.Binary, TestEnv.RepoRoot)).IsTrue();
}

internal static class PlaygroundReplayCases
{
    // Every committed sample with an outputs file replays to its committed cast and SVG. The showcase samples are
    // recorded on Linux in a container (samples/showcase/record.sh), and the playground offers them too. The replay has
    // the images that the playground publishes (PlaygroundImage in its project), as the page loads them: a sample that
    // names another image fails here, as it would on the page.
    internal static bool SamplesReplayToCommittedCasts(string repoRoot)
    {
        var images = PublishedImages(repoRoot);
        var outputsFiles = new[] { "samples", "samples/showcase" }
            .Select(folder => Path.Combine(repoRoot, folder))
            .Where(Directory.Exists)
            .SelectMany(static folder => Directory.GetFiles(folder, "*.outputs.json"))
            .OrderBy(static path => path, StringComparer.Ordinal)
            .ToArray();
        if (outputsFiles.Length == 0)
        {
            Console.Error.WriteLine("  no samples/*.outputs.json yet");
            return true;
        }

        var ok = true;
        foreach (var outputsPath in outputsFiles)
        {
            var samples = Path.GetDirectoryName(outputsPath)!;
            var name = Path.GetFileName(outputsPath)[..^".outputs.json".Length];
            var yaml = File.ReadAllText(Path.Combine(samples, name + ".yaml"), Encoding.UTF8);
            var outputs = StepOutputs.Parse(File.ReadAllText(outputsPath, Encoding.UTF8));
            var result = PlaygroundRender.RenderScenario(yaml, outputs, new PlaygroundOptions(Images: images));
            if (result.Error is not null)
            {
                Console.Error.WriteLine($"  {name}: {result.Error}");
                ok = false;
                continue;
            }

            ok &= SameBytes($"{name}.cast", File.ReadAllBytes(Path.Combine(samples, name + ".cast")), result.Cast!);
            ok &= SameBytes($"{name}.svg", File.ReadAllBytes(Path.Combine(samples, name + ".svg")), result.Svg!);
            if (result.Steps.Any(static step => !step.Recorded))
            {
                Console.Error.WriteLine($"  {name}: a step has no recorded output");
                ok = false;
            }
        }

        return ok;
    }

    // The CLI records a scenario with SCENETAKE_OUTPUTS; the replay gives the cast and SVG it wrote.
    internal static bool RecordedScenarioReplaysToSameCast(string scenetake, string repoRoot)
    {
        var work = Directory.CreateTempSubdirectory("scenetake-playground-replay-").FullName;
        try
        {
            var yamlPath = Path.Combine(repoRoot, "tests", "fixtures", "playground-replay.yaml");
            var stem = Path.Combine(work, "replay");
            var outputsPath = Path.Combine(work, "replay.outputs.json");
            var psi = new ProcessStartInfo(scenetake) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true };
            foreach (var arg in new[] { "--format", "svg", yamlPath, stem })
                psi.ArgumentList.Add(arg);
            psi.Environment[StepOutputs.EnvironmentVariable] = outputsPath;
            using (var process = Process.Start(psi)!)
            {
                var stderr = process.StandardError.ReadToEnd();
                process.StandardOutput.ReadToEnd();
                process.WaitForExit();
                if (process.ExitCode != 0)
                {
                    Console.Error.WriteLine(stderr);
                    return false;
                }
            }

            var outputs = StepOutputs.Parse(File.ReadAllText(outputsPath, Encoding.UTF8));
            var ok = true;
            // The run text is typed into the cast, so only what the commands printed must lose the OSC text.
            var printed = string.Concat(outputs.Steps.Select(static step =>
                string.Concat(step.PipeChunks.Select(static chunk => chunk.Text))
                + string.Concat(step.PtyChunks.Select(static chunk => Encoding.UTF8.GetString(chunk.Data.Span)))));
            foreach (var secret in new[] { "secret-pipe-title", "secret-pty-title", "secret-folder" })
            {
                if (printed.Contains(secret, StringComparison.Ordinal))
                {
                    Console.Error.WriteLine($"  the outputs file holds '{secret}'");
                    ok = false;
                }
            }

            ok &= Expect(printed.Contains("visible", StringComparison.Ordinal) && printed.Contains("pty out", StringComparison.Ordinal), "visible output stays");

            var yaml = File.ReadAllText(yamlPath, Encoding.UTF8);
            var result = PlaygroundRender.RenderScenario(yaml, outputs, new PlaygroundOptions());
            if (result.Error is not null)
            {
                Console.Error.WriteLine($"  {result.Error}");
                return false;
            }

            ok &= SameBytes("cast", File.ReadAllBytes(stem + ".cast"), result.Cast!);
            ok &= SameBytes("svg", File.ReadAllBytes(stem + ".svg"), result.Svg!);
            ok &= Expect(result.Steps.All(static step => step.Recorded), "every step is recorded");
            return ok;
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    // The CLI's --save-outputs writes the outputs file, and --replay composes the cast from it without running a command:
    // with the YAML unchanged, the cast and SVG are the recording's byte for byte. A change to how the steps look applies.
    internal static bool CliReplayGivesSameCast(string scenetake, string repoRoot)
    {
        var work = Directory.CreateTempSubdirectory("scenetake-cli-replay-").FullName;
        try
        {
            var yamlPath = Path.Combine(repoRoot, "tests", "fixtures", "playground-replay.yaml");
            var outputsPath = Path.Combine(work, "demo.outputs.json");
            var recorded = RunCli(scenetake, "--format", "svg", "--save-outputs", outputsPath, yamlPath, Path.Combine(work, "recorded"));
            if (!Expect(recorded.ExitCode == 0 && File.Exists(outputsPath), $"record: exit {recorded.ExitCode}\n{recorded.Stderr}"))
                return false;

            var replayed = RunCli(scenetake, "--format", "svg", "--replay", outputsPath, yamlPath, Path.Combine(work, "replayed"));
            var ok = Expect(replayed.ExitCode == 0, $"replay: exit {replayed.ExitCode}\n{replayed.Stderr}");
            ok &= Expect(replayed.Stderr.Contains("Replaying: ", StringComparison.Ordinal) && !replayed.Stderr.Contains("running:", StringComparison.Ordinal), $"a command ran: {replayed.Stderr}");
            ok &= SameBytes("cast", File.ReadAllBytes(Path.Combine(work, "recorded.cast")), File.ReadAllBytes(Path.Combine(work, "replayed.cast")));
            ok &= SameBytes("svg", File.ReadAllBytes(Path.Combine(work, "recorded.svg")), File.ReadAllBytes(Path.Combine(work, "replayed.svg")));

            // Slower typing, another comment, and another theme: the same outputs, another look.
            var yaml = File.ReadAllText(yamlPath, Encoding.UTF8);
            var editedPath = Path.Combine(work, "edited.yaml");
            File.WriteAllText(editedPath, yaml.Replace("typing-speed: 0.01", "typing-speed: 0.05").Replace("name: streamed", "name: streamed slowly"), new UTF8Encoding(false));
            var edited = RunCli(scenetake, "--replay", outputsPath, "--theme", "dracula", editedPath, Path.Combine(work, "edited"));
            ok &= Expect(edited.ExitCode == 0, $"edited replay: exit {edited.ExitCode}\n{edited.Stderr}");
            var editedCast = File.ReadAllText(Path.Combine(work, "edited.cast"), Encoding.UTF8);
            ok &= Expect(editedCast.Contains("streamed slowly", StringComparison.Ordinal) && editedCast.Contains("line 3", StringComparison.Ordinal), "the edited comment and the recorded output");
            ok &= Expect(CastDuration(editedCast) > CastDuration(File.ReadAllText(Path.Combine(work, "recorded.cast"), Encoding.UTF8)), "slower typing made the cast longer");
            return ok;
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    // A step that the outputs file has no output for stops the replay before anything is written, and options that need a
    // command to run are refused.
    internal static bool CliReplayRefusesWhatItCannotReplay(string scenetake, string repoRoot)
    {
        var work = Directory.CreateTempSubdirectory("scenetake-cli-replay-").FullName;
        try
        {
            var yamlPath = Path.Combine(work, "demo.yaml");
            File.WriteAllText(yamlPath, "shell: bash\nsettings:\n  typing-speed: 0.001\n  typing-jitter: 0\nsteps:\n  - echo one\n  - echo two\n", new UTF8Encoding(false));
            var outputsPath = Path.Combine(work, "demo.outputs.json");
            var recorded = RunCli(scenetake, "--save-outputs", outputsPath, yamlPath);
            if (!Expect(recorded.ExitCode == 0, $"record: exit {recorded.ExitCode}\n{recorded.Stderr}"))
                return false;

            var editedPath = Path.Combine(work, "edited.yaml");
            File.WriteAllText(editedPath, "shell: bash\nsteps:\n  - echo one\n  - echo changed\n  - run: echo one\n    pty: true\n", new UTF8Encoding(false));
            var missing = RunCli(scenetake, "--replay", outputsPath, editedPath);
            var ok = Expect(missing.ExitCode == 1, $"exit {missing.ExitCode}");
            ok &= Expect(missing.Stderr.Contains("has no output for these steps:", StringComparison.Ordinal)
                && missing.Stderr.Contains("step 2 (pipe): echo changed", StringComparison.Ordinal)
                && missing.Stderr.Contains("step 3 (pty): echo one", StringComparison.Ordinal), missing.Stderr);
            ok &= Expect(!File.Exists(Path.Combine(work, "edited.cast")), "a cast was written");

            ok &= ExpectRefused(RunCli(scenetake, "--replay", outputsPath, "--save-outputs", Path.Combine(work, "again.json"), yamlPath), "--save-outputs saves what the commands print, and --replay runs none");
            ok &= ExpectRefused(RunCli(scenetake, "--replay", outputsPath, "--save-keys", Path.Combine(work, "keys.yaml"), yamlPath), "--save-keys saves the keys typed in interactive steps, and --replay runs none");
            ok &= ExpectRefused(RunCli(scenetake, "--replay", Path.Combine(work, "none.json"), yamlPath), "cannot read the outputs file");
            ok &= ExpectRefused(RunCli(scenetake, "--replay", yamlPath, yamlPath), "cannot read the outputs file");
            ok &= ExpectRefused(RunCli(scenetake, "--save-outputs", Path.Combine(work, "demo.cast"), yamlPath), "--save-outputs would write over another output");
            ok &= ExpectRefused(RunCli(scenetake, "capture", "--replay", outputsPath, "--", "echo", "hi"), "unknown option: --replay");
            return ok;
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }

        static bool ExpectRefused((int ExitCode, string Stderr) run, string message) =>
            Expect(run.ExitCode == 1 && run.Stderr.Contains(message, StringComparison.Ordinal), $"expected exit 1 with \"{message}\": exit {run.ExitCode}\n{run.Stderr}");
    }

    internal static (int ExitCode, string Stderr) RunCli(string scenetake, params string[] args)
    {
        var psi = new ProcessStartInfo(scenetake) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true, RedirectStandardInput = true };
        foreach (var arg in args)
            psi.ArgumentList.Add(arg);
        using var process = Process.Start(psi)!;
        process.StandardInput.Close();
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, stderr + stdout.Result);
    }

    // A cast's length: each event line after the header starts with the time since the event before it.
    internal static double CastDuration(string cast) =>
        cast.TrimEnd('\n').Split('\n').Skip(1)
            .Sum(static line => double.Parse(line[1..line.IndexOf(',')], System.Globalization.CultureInfo.InvariantCulture));

    // A chunk sequence and its masked copy give the same events after CastOscFilter, also when an OSC is split
    // between chunks or a chunk holds nothing but an OSC.
    internal static bool MaskedOscGivesSameFilteredEvents()
    {
        string[][] cases =
        [
            ["\u001b]0;C:\\Users\\name\\pwsh.exe\u0007", "hello\r\n"],
        ["before\u001b]0;ti", "tle\u0007after", "\r\n"],
        ["\u001b]", "7;file:///home/user", "\u001b\\", "done"],
        ["\u001b]8;;file:///home/x\u001b\\link\u001b]8;;\u001b\\ text"],
        ["\u001b]4;1;rgb:ff/00/00\u0007red", "\u001b]10;?\u001b\\"],
        ["\u001b]133;A\u0007$ ", "\u001b]633;P;Cwd=/home/user\u0007x"],
        ["a\u001b]0;open title never ended", "more", "end"],
        ["\u001b", "]2;split introducer\u0007", "ok"],
        ["\u001b[1mbold\u001b[0m", "\u001b]0;t\u001b[31mred"],
        ["\u001b]1234567;long code\u0007z"],
    ];

        var ok = true;
        foreach (var chunks in cases)
        {
            var original = new List<CastEvent>();
            var masked = new List<CastEvent>();
            var masker = new OscMasker();
            for (var i = 0; i < chunks.Length; i++)
            {
                var bytes = Encoding.UTF8.GetBytes(chunks[i]);
                original.Add(CastEvent.OutputUtf8(i, bytes));
                masked.Add(CastEvent.OutputUtf8(i, masker.Mask(bytes)));
            }

            var expected = Describe(CastOscFilter.RemovePrivateSequences(original));
            var actual = Describe(CastOscFilter.RemovePrivateSequences(masked));
            if (expected != actual)
            {
                Console.Error.WriteLine($"  {string.Join(" | ", chunks).Replace("\u001b", "ESC")}:\n    filtered: {expected}\n    masked:   {actual}");
                ok = false;
            }
        }

        return ok;

        static string Describe(List<CastEvent> events) =>
            string.Join(", ", events.Select(static ev => $"{ev.Time}:{(ev.HasUtf8Output ? Encoding.UTF8.GetString(ev.Utf8Output.Span) : ev.Data)}".Replace("\u001b", "ESC")));
    }

    internal static bool MaskKeepsColorOscAndLength()
    {
        var input = "\u001b]4;1;rgb:ff/00/00\u0007\u001b]0;private title\u0007text";
        var masked = new OscMasker().Mask(input);
        return Expect(masked.Length == input.Length, "length is kept")
            & Expect(masked.StartsWith("\u001b]4;1;rgb:ff/00/00\u0007", StringComparison.Ordinal), "a color OSC is kept")
            & Expect(!masked.Contains("private", StringComparison.Ordinal), "a title is masked")
            & Expect(masked.EndsWith("\u0007text", StringComparison.Ordinal), "the terminator and later text are kept");
    }

    internal static bool MaskCarriesStateAcrossChunks()
    {
        var masker = new OscMasker();
        var first = masker.Mask("ok \u001b]0;secr");
        var second = masker.Mask("et\u0007 visible");
        return Expect(first == "ok \u001b]0xxxxx", $"first chunk masked: {first.Replace("\u001b", "ESC")}")
            & Expect(second == "xx\u0007 visible", $"second chunk masked: {second.Replace("\u001b", "ESC")}");
    }

    internal static bool OutputsFileRoundTripsExactly()
    {
        var outputs = new StepOutputs
        {
            Scenetake = "1.5.0",
            Os = "windows",
            Shell = "pwsh",
            Width = 80,
            Height = 24,
            Steps =
            [
                RecordedStep.Pipe("echo 日本語", 0, [new(TimeSpan.FromTicks(1234567), false, "日本語 👍\n"), new(TimeSpan.FromTicks(1234568), true, "err\n")]),
            RecordedStep.Pty("matrix", 3, (5, 1), [new(TimeSpan.FromTicks(98765), new byte[] { 0x1B, (byte)'[', (byte)'H', 0xE3, 0x81 })]),
            RecordedStep.Interactive("vim", 0, new ComposedPtyOutput([(0.1 + 0.2, new byte[] { (byte)'a' }), (1.0 / 3, Array.Empty<byte>())], 2.0 / 3)),
        ],
        };

        using var stream = new MemoryStream();
        outputs.Write(stream);
        var json = Encoding.UTF8.GetString(stream.ToArray());
        var parsed = StepOutputs.Parse(json);
        var pipe = parsed.Steps[0];
        var pty = parsed.Steps[1];
        var interactive = parsed.Steps[2];
        return Expect(!json.Contains('\r'), "lines end with LF")
            & Expect(json.Contains("日本語", StringComparison.Ordinal), "text stays readable")
            & Expect(parsed.Os == "windows" && parsed.Shell == "pwsh" && parsed.Width == 80 && parsed.Height == 24, "header")
            & Expect(pipe.PipeChunks.SequenceEqual(outputs.Steps[0].PipeChunks), "pipe chunks")
            & Expect(pty.ExitCode == 3 && pty.Cursor == (5, 1) && pty.PtyChunks[0].Time.Ticks == 98765 && pty.PtyChunks[0].Data.Span.SequenceEqual(new byte[] { 0x1B, (byte)'[', (byte)'H', 0xE3, 0x81 }), "pty chunk")
            & Expect(interactive.Composed!.End == 2.0 / 3 && interactive.Composed.Chunks[0].Time == 0.1 + 0.2 && interactive.Composed.Chunks[1].Time == 1.0 / 3, "times are exact");
    }

    internal static bool OutputsFileMasksPrivateOsc()
    {
        var outputs = new StepOutputs
        {
            Scenetake = "1.5.0",
            Os = "linux",
            Shell = "bash",
            Width = 80,
            Height = 24,
            Steps =
            [
                RecordedStep.Pipe("a", 0, [new(TimeSpan.Zero, false, "\u001b]0;pipe-secret\u0007x")]),
            RecordedStep.Pty("b", 0, null, [new(TimeSpan.Zero, Encoding.UTF8.GetBytes("\u001b]7;file:///pty-secret\u001b\\y"))]),
            RecordedStep.Interactive("c", 0, new ComposedPtyOutput([(0.5, Encoding.UTF8.GetBytes("\u001b]2;interactive-secret\u0007z"))], 0.5)),
        ],
        };

        using var stream = new MemoryStream();
        outputs.Write(stream);
        var parsed = StepOutputs.Parse(Encoding.UTF8.GetString(stream.ToArray()));
        var all = parsed.Steps[0].PipeChunks[0].Text
            + Encoding.UTF8.GetString(parsed.Steps[1].PtyChunks[0].Data.Span)
            + Encoding.UTF8.GetString(parsed.Steps[2].Composed!.Chunks[0].Data.Span);
        return Expect(!all.Contains("secret", StringComparison.Ordinal), $"no OSC text remains: {all.Replace("\u001b", "ESC")}");
    }

    internal static bool NthOccurrenceTakesNthRecording()
    {
        var outputs = Outputs(RecordedStep.Pipe("git status", 0, [Out("before\n")]), RecordedStep.Pipe("git status", 0, [Out("after\n")]));
        var result = Render(Yaml("git status", "git status"), outputs);
        var cast = Encoding.UTF8.GetString(result.Cast!);
        return Expect(cast.IndexOf("before", StringComparison.Ordinal) is var before && before >= 0 && cast.IndexOf("after", StringComparison.Ordinal) > before, "before, then after");
    }

    internal static bool ExtraOccurrenceTakesLastRecording()
    {
        var outputs = Outputs(RecordedStep.Pipe("echo hi", 0, [Out("first\n")]), RecordedStep.Pipe("echo hi", 0, [Out("second\n")]));
        var result = Render(Yaml("echo hi", "echo hi", "echo hi"), outputs);
        var cast = Encoding.UTF8.GetString(result.Cast!);
        return Expect(Count(cast, "second") == 2 && Count(cast, "first") == 1, "the third step takes the last recording")
            & Expect(result.Steps.Count == 3 && result.Steps.All(static step => step.Recorded), "all recorded");
    }

    internal static bool UnrecordedStepGetsPlaceholderLine()
    {
        var outputs = Outputs(RecordedStep.Pipe("echo hi", 0, [Out("hi\n")]));
        var result = Render(Yaml("echo hi", "ls -la"), outputs);
        var cast = Encoding.UTF8.GetString(result.Cast!);
        return Expect(cast.Contains("# no recorded output in the playground", StringComparison.Ordinal), "placeholder line")
            & Expect(result.Steps.Count == 2 && result.Steps[0].Recorded && !result.Steps[1].Recorded, "steps list marks the step");
    }

    internal static bool KindMismatchGetsPlaceholderLine()
    {
        var outputs = Outputs(RecordedStep.Pipe("top", 0, [Out("pipe output\n")]));
        var yaml = "width: 80\nheight: 24\nsteps:\n  - run: top\n    pty: true\n";
        var result = Render(yaml, outputs);
        return Expect(result.Error is null, result.Error ?? "")
            && Expect(!result.Steps[0].Recorded && result.Steps[0].Kind == "pty", "a pty step does not take pipe output");
    }

    internal static bool EditsBesidesRunKeepTheMatch()
    {
        var outputs = Outputs(RecordedStep.Pipe("printf 'a\\nb\\n'", 0, [Out("a\nb\n")]));
        var yaml = """
        width: 80
        height: 24
        settings:
          prompt: "% "
          typing-speed: 0.2
        render:
          window: macos
        steps:
          - name: renamed
            run: printf 'a\nb\n'
            highlight:
              - color: green
                at: "2"
            post-delay: 2
        """;
        var result = Render(yaml, outputs);
        var cast = Encoding.UTF8.GetString(result.Cast!);
        return Expect(result.Steps[0].Recorded, "still recorded")
            & Expect(cast.Contains("\\u001b[32mb", StringComparison.Ordinal), "the highlight colors the recorded line");
    }

    internal static bool PtySizeMismatchGivesNotice()
    {
        var outputs = Outputs(RecordedStep.Pty("matrix", 0, null, [new(TimeSpan.FromMilliseconds(10), Encoding.UTF8.GetBytes("rain"))]));
        var yaml = "width: 40\nheight: 10\nsteps:\n  - run: matrix\n    pty: true\n";
        var result = Render(yaml, outputs);
        return Expect(result.Steps[0].Recorded, "recorded")
            & Expect(result.Steps[0].Notices.Any(static notice => notice.Contains("80x24", StringComparison.Ordinal)), "size notice");
    }

    internal static bool RecordedExitCodeWarns()
    {
        var outputs = Outputs(RecordedStep.Pipe("exit 1", 1, []), RecordedStep.Pipe("exit 2", 2, []));
        var yaml = "width: 80\nheight: 24\nsteps:\n  - exit 1\n  - run: exit 2\n    continue-on-error: true\n";
        var result = Render(yaml, outputs);
        return Expect(result.Warnings.Count(static warning => warning.StartsWith("step exited", StringComparison.Ordinal)) == 1, string.Join("; ", result.Warnings));
    }

    internal static bool CropLeavingNothingStopsBeforeComposing()
    {
        // The CLI checks the crop against the terminal before anything runs, and the svg command before it renders. The
        // playground composed the cast first and then failed inside the render, as "render failed: ...", with a cast.
        var outputs = Outputs(RecordedStep.Pipe("echo hi", 0, [Out("hi\n")]));
        var scenario = Render("width: 20\nheight: 5\nrender:\n  crop-left: 20\nsteps:\n  - echo hi\n", outputs);

        var valid = Render("width: 20\nheight: 5\nrender:\n  crop-left: 5\nsteps:\n  - echo hi\n", outputs);
        var castText = valid.Cast is null ? "" : Encoding.UTF8.GetString(valid.Cast);
        var narrowed = castText.Replace("\"cols\":20", "\"cols\":4", StringComparison.Ordinal);
        var cast = PlaygroundRender.RenderCast(narrowed, new PlaygroundOptions());

        return Expect(scenario.Error == "crop-left 20 and crop-right 0 leave no column of the 20-column terminal", $"scenario: {scenario.Error}")
            & Expect(scenario.Cast is null, "the scenario's cast was composed")
            & Expect(valid.Error is null && narrowed != castText, $"the cast to narrow: {valid.Error}")
            & Expect(cast.Error == "crop-left 5 and crop-right 0 leave no column of the 4-column terminal", $"cast: {cast.Error}")
            & Expect(cast.Svg is null, "the cast was rendered");
    }

    internal static bool ErrorsAreValuesNotExceptions()
    {
        var outputs = Outputs(RecordedStep.Pipe("echo hi", 0, [Out("hi\n")]));
        return Expect(Render("steps: [", outputs).Error is not null, "YAML syntax error")
            & Expect(Render("width: 0\nsteps:\n  - echo hi\n", outputs).Error?.Contains("width", StringComparison.Ordinal) == true, "terminal size")
            & Expect(Render("steps:\n  - run: echo hi\n    interactive: true\n", outputs).Error?.Contains("pty", StringComparison.Ordinal) == true, "step key error")
            & Expect(Render("step:\n  - echo hi\n", outputs).Error?.Contains("no steps", StringComparison.Ordinal) == true, "no steps")
            & Expect(PlaygroundRender.RenderScenario(Yaml("echo hi"), outputs, new PlaygroundOptions(Theme: "blue")).Error?.Contains("theme", StringComparison.Ordinal) == true, "bad theme option")
            & Expect(PlaygroundRender.RenderScenario(Yaml("echo hi"), outputs, new PlaygroundOptions(FontSize: 0)).Error is not null, "bad font size")
            & Expect(PlaygroundRender.RenderScenario(Yaml("echo hi"), outputs, new PlaygroundOptions(MaxFps: 500)).Error is not null, "bad max fps")
            & Expect(PlaygroundRender.RenderCast("not a cast", new PlaygroundOptions()).Error is not null, "bad cast")
            & Expect(Throws(static () => StepOutputs.Parse("{\"version\":9,\"width\":1,\"height\":1,\"steps\":[]}")), "unsupported outputs version");

        static bool Throws(Action action)
        {
            try
            {
                action();
                return false;
            }
            catch (FormatException)
            {
                return true;
            }
        }
    }

    internal static bool OutputsFileRejectsInvalidKeyTicks()
    {
        static string OutputsWithKeyTicks(string value) =>
            $$"""{"version":{{StepOutputs.FormatVersion}},"width":80,"height":24,"steps":[{"run":"pick","kind":"pty","chunks":[],"keyTicks":{{value}}}]}""";

        var ok = true;
        foreach (var value in new[] { "42", "[\"42\"]", "[0.5]", "[9223372036854775808]", "[-1]", "[20,10]" })
        {
            try
            {
                StepOutputs.Parse(OutputsWithKeyTicks(value));
                ok &= Expect(false, $"accepted keyTicks: {value}");
            }
            catch (FormatException ex)
            {
                ok &= Expect(ex.Message.Contains("keyTicks", StringComparison.Ordinal), ex.Message);
            }
        }

        var tied = StepOutputs.Parse(OutputsWithKeyTicks("[0,10,10]"));
        return ok & Expect(tied.Steps[0].ScreenKeyTimes is [{ Ticks: 0 }, { Ticks: 10 }, { Ticks: 10 }], "equal key times should be accepted");
    }

    internal static bool NotAppliedKeysAreListed()
    {
        var outputs = Outputs(RecordedStep.Pipe("echo hi", 0, [Out("hi\n")]));
        var yaml = "width: 80\nheight: 24\nshell: pwsh\ncwd: work\npre:\n  - mkdir work\nsteps:\n  - echo hi\n";
        var result = Render(yaml, outputs);
        var sameShell = Render("width: 80\nheight: 24\nshell: bash\nsteps:\n  - echo hi\n", outputs);
        // The browser has no earlier cast to keep the output of.
        var keep = Render("width: 80\nheight: 24\nshell: bash\nsteps:\n  - run: echo hi\n    keep-output: true\n", outputs);
        return Expect(result.NotApplied.Count == 3, string.Join("; ", result.NotApplied))
            & Expect(sameShell.NotApplied.Count == 0, "the recording's own shell is no note: " + string.Join("; ", sameShell.NotApplied))
            & Expect(keep.NotApplied is [{ } note] && note.StartsWith("keep-output:", StringComparison.Ordinal), "keep-output: " + string.Join("; ", keep.NotApplied));
    }

    // YAML reads `key: #1e3c72` as a key with no value and a comment, so the color was lost without a word. The CLI and
    // the playground warn the same way: a color key gets the quoted color, a style key the quoted fg: style. A real
    // comment, a quoted color, and a #fff inside a script block draw no warning.
    internal static bool UnquotedColorsWarn()
    {
        var yaml = """
        width: 80
        height: 24
        settings:
          stderr-color: #ff8800
        render:
          background: #1e3c72 #2a5298
          theme:
            bg: #222
            fg: "#eeeeee"
            palette: # 16 colors go here
        steps:
          - run: |
              echo "background: #fff"
          - run: echo hi
            highlight:
              - color: #00ff00
                at: "1"
        """;
        var expected = new[]
        {
        "line 4: 'stderr-color' has no value: YAML reads '#ff8800' as a comment. Quote the style: stderr-color: \"fg:#ff8800\"",
        "line 6: 'background' has no value: YAML reads '#1e3c72 #2a5298' as a comment. Quote the color: background: \"#1e3c72 #2a5298\"",
        "line 8: 'bg' has no value: YAML reads '#222' as a comment. Quote the color: bg: \"#222\"",
        "line 16: 'color' has no value: YAML reads '#00ff00' as a comment. Quote the style: color: \"fg:#00ff00\"",
    };
        var found = ScenarioCast.FindUnknownScenarioKeys(yaml);
        var ok = Expect(found.SequenceEqual(expected), "the four unquoted colors, in order; got:\n    " + string.Join("\n    ", found));

        // The playground lists them with its other warnings.
        var outputs = Outputs(RecordedStep.Pipe("echo hi", 0, [Out("hi\n")]));
        var result = Render("width: 80\nheight: 24\nrender:\n  background: #1e3c72\nsteps:\n  - echo hi\n", outputs);
        ok &= Expect(result.Warnings.Contains("line 4: 'background' has no value: YAML reads '#1e3c72' as a comment. Quote the color: background: \"#1e3c72\""),
            "the playground warning; got: " + string.Join("; ", result.Warnings));
        return ok;
    }

    internal static bool CastTabAppliesOverrides(string repoRoot)
    {
        var castText = File.ReadAllText(Path.Combine(repoRoot, "samples", "resize.cast"), Encoding.UTF8);
        var plain = PlaygroundRender.RenderCast(castText, new PlaygroundOptions());
        var light = PlaygroundRender.RenderCast(castText, new PlaygroundOptions(Theme: "light", Window: "macos"));
        var recording = CastReader.ReadText(castText);
        var expected = SvgRender.RenderToUtf8(recording.Events, recording.Width, recording.Height, recording.RenderSettings, recording.LoopDuration);
        // The ending options act as --no-loop, --end-hold, and --fade-out do on the svg command, with their ranges.
        var ending = PlaygroundRender.RenderCast(castText, new PlaygroundOptions(Loop: false, EndHold: 3, FadeOut: 1));
        var endingSettings = recording.RenderSettings with { Loop = false, EndHold = 3, FadeOut = 1 };
        var expectedEnding = SvgRender.RenderToUtf8(recording.Events, recording.Width, recording.Height, endingSettings, recording.LoopDuration);
        var tooLong = PlaygroundRender.RenderCast(castText, new PlaygroundOptions(EndHold: 61));
        return Expect(plain.Error is null && plain.Svg!.AsSpan().SequenceEqual(expected), "no option gives the svg command's output")
            & Expect(light.Error is null && !light.Svg!.AsSpan().SequenceEqual(expected), "options change the SVG")
            & Expect(ending.Error is null && ending.Svg!.AsSpan().SequenceEqual(expectedEnding)
                && ending.Warnings.Any(w => w.StartsWith("fade-out has no effect on an SVG that plays once", StringComparison.Ordinal)),
                $"the ending options act as the CLI's: {ending.Error} {string.Join("; ", ending.Warnings)}")
            & Expect(tooLong.Error == "end-hold must be between 0 and 60 seconds: 61", $"end-hold out of range: {tooLong.Error}");
    }

    // render.fit and crop in the YAML reach the playground's SVG through the cast's tags, as `scenetake svg` reads them.
    internal static bool FitAndCropApplyInThePlayground()
    {
        var outputs = Outputs(RecordedStep.Pipe("echo hi", 0, [Out("hi\n")]));
        var plain = PlaygroundRender.RenderScenario("width: 80\nheight: 24\nsteps:\n  - echo hi\n", outputs, new PlaygroundOptions());
        var fitted = PlaygroundRender.RenderScenario("width: 80\nheight: 24\nrender:\n  fit: both\n  crop-left: 1\nsteps:\n  - echo hi\n", outputs, new PlaygroundOptions());
        if (fitted.Error is not null || plain.Error is not null)
            return Expect(false, $"render errors: {fitted.Error} {plain.Error}");

        var recording = CastReader.ReadText(Encoding.UTF8.GetString(fitted.Cast!));
        var expected = SvgRender.RenderToUtf8(recording.Events, recording.Width, recording.Height, recording.RenderSettings, recording.LoopDuration);
        var castText = Encoding.UTF8.GetString(fitted.Cast!);

        // The --fit option of the render options panel acts as render.fit does: the cast keeps it, and the SVG is the svg
        // command's. (The YAML text seeds the typing, so a YAML with render.fit types differently and is no comparison.)
        var byOption = PlaygroundRender.RenderScenario("width: 80\nheight: 24\nsteps:\n  - echo hi\n", outputs, new PlaygroundOptions(Fit: "none"));
        var optionCast = CastReader.ReadText(Encoding.UTF8.GetString(byOption.Cast!));
        var optionExpected = SvgRender.RenderToUtf8(optionCast.Events, optionCast.Width, optionCast.Height, optionCast.RenderSettings, optionCast.LoopDuration);
        var wrong = PlaygroundRender.RenderScenario("width: 80\nheight: 24\nsteps:\n  - echo hi\n", outputs, new PlaygroundOptions(Fit: "wide"));
        return Expect(castText.Contains("\"st:fit=both\"", StringComparison.Ordinal) && castText.Contains("\"st:crop-left=1\"", StringComparison.Ordinal), "the cast keeps fit and crop")
            & Expect(fitted.Svg!.AsSpan().SequenceEqual(expected), "the playground draws what the svg command draws from its cast")
            & Expect(fitted.Svg!.Length < plain.Svg!.Length && recording.RenderSettings is { Fit: FitMode.Both, Crop.Left: 1 }, "fit and crop change the SVG")
            // fit height is the default, so the option that changes the plain render is none: the whole 24-row terminal.
            & Expect(byOption.Error is null && optionCast.RenderSettings.Fit == FitMode.None && byOption.Svg!.AsSpan().SequenceEqual(optionExpected)
                && byOption.Svg!.Length > plain.Svg!.Length && Encoding.UTF8.GetString(byOption.Cast!).Contains("\"st:fit=none\"", StringComparison.Ordinal),
                "the fit option is kept in the cast and drawn as the svg command draws it")
            & Expect(wrong.Error == "unknown fit: wide (expected: none, height, width, both)", $"wrong fit: {wrong.Error}");
    }

    // The --length option acts as on the CLI. On the Scenario tab the cast keeps it (st:length) and the SVG is the svg
    // command's from that cast. On the Cast tab it replaces the cast's speed. With --speed, or out of range, it is an error.
    internal static bool LengthAppliesInThePlayground()
    {
        const string yaml = "width: 80\nheight: 24\nsettings:\n  post-delay: 3\nsteps:\n  - echo one\n  - echo two\n";
        var outputs = Outputs(RecordedStep.Pipe("echo one", 0, [Out("one\n")]), RecordedStep.Pipe("echo two", 0, [Out("two\n")]));
        var plain = PlaygroundRender.RenderScenario(yaml, outputs, new PlaygroundOptions());
        var fitted = PlaygroundRender.RenderScenario(yaml, outputs, new PlaygroundOptions(Length: 5));
        if (plain.Error is not null || fitted.Error is not null)
            return Expect(false, $"render errors: {plain.Error} {fitted.Error}");

        var castText = Encoding.UTF8.GetString(fitted.Cast!);
        var recording = CastReader.ReadText(castText);
        var expected = SvgRender.RenderToUtf8(recording.Events, recording.Width, recording.Height, recording.RenderSettings, recording.LoopDuration);
        var fit = RenderSettingsResolver.FitLength(recording.Events, recording.RenderSettings, recording.LoopDuration);

        // The Cast tab: a cast recorded at 2x plays in at most 5 seconds instead, as `scenetake svg --length 5` plays it.
        var plainCast = Encoding.UTF8.GetString(plain.Cast!);
        var spedCast = PlaygroundRender.RenderScenario(yaml, outputs, new PlaygroundOptions(Speed: 2));
        var castTab = PlaygroundRender.RenderCast(Encoding.UTF8.GetString(spedCast.Cast!), new PlaygroundOptions(Length: 5));
        var plainRecording = CastReader.ReadText(plainCast);
        var castExpected = SvgRender.RenderToUtf8(plainRecording.Events, plainRecording.Width, plainRecording.Height,
            plainRecording.RenderSettings with { Length = 5 }, plainRecording.LoopDuration);

        var both = PlaygroundRender.RenderCast(plainCast, new PlaygroundOptions(Speed: 1.5, Length: 5));
        var tooShort = PlaygroundRender.RenderCast(plainCast, new PlaygroundOptions(Length: 0.5));
        return Expect(castText.Contains("\"st:length=5\"", StringComparison.Ordinal) && recording.RenderSettings.Length == 5, "the cast keeps the length")
            & Expect(fitted.Svg!.AsSpan().SequenceEqual(expected) && !fitted.Svg!.AsSpan().SequenceEqual(plain.Svg!), "the playground draws what the svg command draws from its cast")
            & Expect(fit is { Natural: > 5, Played: <= 5.001 }, $"the demo plays in at most 5 seconds: {fit?.Natural} → {fit?.Played}")
            & Expect(castTab.Error is null && castTab.Svg!.AsSpan().SequenceEqual(castExpected), $"the Cast tab's length replaces the cast's speed: {castTab.Error}")
            & Expect(both.Error == "--speed and --length both set how long the output plays: give one", $"speed and length: {both.Error}")
            & Expect(tooShort.Error?.Contains("length", StringComparison.Ordinal) == true, $"length out of range: {tooShort.Error}");
    }

    // The status line says how long the SVG plays, as the svg command's Written line does: the loop, then the speed
    // or the length when one is set. An error gives no length.
    internal static bool PlayedLengthIsShown()
    {
        const string yaml = "width: 80\nheight: 24\nsettings:\n  post-delay: 3\nsteps:\n  - echo one\n  - echo two\n";
        var outputs = Outputs(RecordedStep.Pipe("echo one", 0, [Out("one\n")]), RecordedStep.Pipe("echo two", 0, [Out("two\n")]));
        var plain = PlaygroundRender.RenderScenario(yaml, outputs, new PlaygroundOptions());
        if (plain.Error is not null)
            return Expect(false, $"render error: {plain.Error}");

        var castText = Encoding.UTF8.GetString(plain.Cast!);
        var loop = CastReader.ReadText(castText).LoopDuration;
        string Seconds(double seconds) => seconds.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + "s";
        var sped = PlaygroundRender.RenderScenario(yaml, outputs, new PlaygroundOptions(Speed: 2));
        var held = PlaygroundRender.RenderCast(castText, new PlaygroundOptions(EndHold: 4, FadeOut: 1));
        var fitted = PlaygroundRender.RenderCast(castText, new PlaygroundOptions(Length: 5));
        var failed = PlaygroundRender.RenderCast(castText, new PlaygroundOptions(Speed: 2, Length: 5));
        var events = CastReader.ReadText(castText).Events;
        return Expect(loop > 5 && plain.Played == Seconds(loop), $"as recorded: {plain.Played}, loop {loop}")
            & Expect(sped.Played == Seconds(loop / 2) + " at 2x", $"at 2x: {sped.Played}")
            // An end hold starts when the final screen shows, the event before the one that sets the default hold.
            & Expect(held.Played == Seconds(events[^2].Time + 4 + 1), $"end-hold 4 and fade-out 1: {held.Played}")
            & Expect(fitted.Played == "5.0s, length 5s", $"length 5: {fitted.Played}")
            & Expect(failed.Error is not null && failed.Played is null, $"an error gives no length: {failed.Played}");
    }

    // The playground has no files: the page gives it each image with a name. A background in the YAML or the option
    // finds an image by its file name, so a CLI path such as ../wall.webp works unchanged. The cast keeps no image,
    // and the SVG embeds the page's bytes.
    internal static bool BackgroundImagesComeFromThePage()
    {
        byte[] wall = [0x52, 0x49, 0x46, 0x46, 1, 2, 3, 4];
        var images = new Dictionary<string, byte[]>(StringComparer.Ordinal) { ["wall.webp"] = wall };
        var outputs = Outputs(RecordedStep.Pipe("echo hi", 0, [Out("hi\n")]));
        var embedded = "data:image/webp;base64," + Convert.ToBase64String(wall);
        string WithBackground(string background) => $"width: 80\nheight: 24\nrender:\n  background: {background}\nsteps:\n  - echo hi\n";

        var ok = true;
        foreach (var name in new[] { "wall.webp", "../wall.webp", "/home/me/wall.webp", @"C:\walls\wall.webp" })
        {
            var result = PlaygroundRender.RenderScenario(WithBackground(name), outputs, new PlaygroundOptions(Images: images));
            ok &= Expect(result.Error is null && Encoding.UTF8.GetString(result.Svg!).Contains(embedded, StringComparison.Ordinal), $"the YAML's {name} embeds wall.webp: {result.Error}");
            ok &= Expect(result.Cast is not null && !Encoding.UTF8.GetString(result.Cast).Contains("st:background", StringComparison.Ordinal), $"the cast of {name} names no image");
        }

        var missing = PlaygroundRender.RenderScenario(WithBackground("night.webp"), outputs, new PlaygroundOptions(Images: images));
        ok &= Expect(missing.Error == "invalid render.background: background image not loaded: night.webp (loaded: wall.webp)", $"a missing image names what is loaded: {missing.Error}");
        var none = PlaygroundRender.RenderScenario(WithBackground("wall.webp"), outputs, new PlaygroundOptions());
        ok &= Expect(none.Error == "invalid render.background: background image not loaded: wall.webp", $"no images: {none.Error}");
        var notImage = PlaygroundRender.RenderScenario(WithBackground("wall.bmp"), outputs, new PlaygroundOptions(Images: images));
        ok &= Expect(notImage.Error?.Contains(".png, .jpg, .gif, or .webp", StringComparison.Ordinal) == true, $"another extension: {notImage.Error}");

        // The option names an image too, on the Scenario tab and on the Cast tab, and replaces the YAML's colors.
        var option = PlaygroundRender.RenderScenario(WithBackground("\"#102030\""), outputs, new PlaygroundOptions(Background: "wall.webp", Images: images));
        ok &= Expect(option.Error is null && Encoding.UTF8.GetString(option.Svg!).Contains(embedded, StringComparison.Ordinal), $"the option's image replaces the YAML's color: {option.Error}");
        var colors = PlaygroundRender.RenderScenario(WithBackground("\"#102030\""), outputs, new PlaygroundOptions(Images: images));
        var castTab = PlaygroundRender.RenderCast(Encoding.UTF8.GetString(colors.Cast!), new PlaygroundOptions(Background: "../wall.webp", Images: images));
        ok &= Expect(castTab.Error is null && Encoding.UTF8.GetString(castTab.Svg!).Contains(embedded, StringComparison.Ordinal), $"the Cast tab's option: {castTab.Error}");
        var castMissing = PlaygroundRender.RenderCast(Encoding.UTF8.GetString(colors.Cast!), new PlaygroundOptions(Background: "night.webp", Images: images));
        ok &= Expect(castMissing.Error == "background image not loaded: night.webp (loaded: wall.webp)", $"the Cast tab's missing image: {castMissing.Error}");
        return ok;
    }

    // The images the playground publishes next to the samples: PlaygroundImage items in its project file.
    internal static Dictionary<string, byte[]> PublishedImages(string repoRoot)
    {
        var project = Path.Combine(repoRoot, "src", "Scenetake.Playground", "Scenetake.Playground.csproj");
        var images = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var element in System.Xml.Linq.XDocument.Load(project).Descendants("PlaygroundImage"))
        {
            foreach (var include in element.Attribute("Include")!.Value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var path = Path.GetFullPath(include, Path.GetDirectoryName(project)!);
                images.Add(Path.GetFileName(path), File.ReadAllBytes(path));
            }
        }

        return images;
    }

    internal static StepOutputs Outputs(params RecordedStep[] steps) => new()
    {
        Scenetake = "1.5.0",
        Os = "linux",
        Shell = "bash",
        Width = 80,
        Height = 24,
        Steps = steps,
    };

    internal static PipeStreamChunk Out(string text) => new(TimeSpan.FromMilliseconds(5), false, text);

    internal static string Yaml(params string[] commands) =>
        "width: 80\nheight: 24\nsteps:\n" + string.Concat(commands.Select(static command => $"  - {command}\n"));

    internal static PlaygroundResult Render(string yaml, StepOutputs outputs) =>
        PlaygroundRender.RenderScenario(yaml, outputs, new PlaygroundOptions(), renderSvg: false);

    internal static int Count(string text, string value)
    {
        var count = 0;
        for (var index = text.IndexOf(value, StringComparison.Ordinal); index >= 0; index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal))
            count++;
        return count;
    }

    internal static bool SameBytes(string name, byte[] expected, byte[] actual)
    {
        if (expected.AsSpan().SequenceEqual(actual))
            return true;

        var index = 0;
        while (index < expected.Length && index < actual.Length && expected[index] == actual[index])
            index++;
        var line = expected.AsSpan(0, Math.Min(index, expected.Length)).Count((byte)'\n') + 1;
        Console.Error.WriteLine($"  {name} differs at byte {index} (line {line}): expected {expected.Length} bytes, got {actual.Length}");
        return false;
    }

    internal static bool Expect(bool condition, string what)
    {
        if (!condition)
            Console.Error.WriteLine($"  expected: {what}");
        return condition;
    }


}
