using Scenetake.TestSupport;

namespace Scenetake.Tests;

// Secrets in the titles and in the console lines (.github/docs/specs/spec_scenario.md → Masking secrets), through a published
// binary (SCENETAKE_BIN) in bash. A capture's title is its command line, so a token typed there showed in the cast's
// header, the SVG's accessible name, and the title bar, while the recording itself hid it. The token is put together at
// run time, so no file in the repository holds one that a secret scanner would report.

public sealed class TitleMaskTests
{
    // A folder for the files the tests write, removed after the last test of the class.
    private static readonly string Work = Directory.CreateTempSubdirectory("scenetake-title-mask-test-").FullName;

    [After(Class)]
    public static void RemoveWork() => Directory.Delete(Work, recursive: true);

    [Test]
    public async Task IntegrationCaptureTitleIsHidden() => await Assert.That(TitleMaskCases.IntegrationCaptureTitleIsHidden(TestEnv.Binary, Work)).IsTrue();

    [Test]
    public async Task IntegrationScenarioTitlesAreHidden() => await Assert.That(TitleMaskCases.IntegrationScenarioTitlesAreHidden(TestEnv.Binary, Work)).IsTrue();

    [Test]
    public async Task IntegrationConsoleLinesHideSecrets() => await Assert.That(TitleMaskCases.IntegrationConsoleLinesHideSecrets(TestEnv.Binary, Work)).IsTrue();

    [Test]
    public async Task IntegrationReplayedTitlesKeepLearnedMasks() => await Assert.That(TitleMaskCases.IntegrationReplayedTitlesKeepLearnedMasks(TestEnv.Binary, Work)).IsTrue();
}

internal static class TitleMaskCases
{
    // A GitHub token: ghp_ and 36 letters and digits.
    private static readonly string Token = "gh" + "p_" + "Ab3dEf6hIj9lMn2pQr5tUv8xYz" + "1234567890";

    private static bool Expect(bool condition, string message)
    {
        if (!condition)
            Console.Error.WriteLine($"  {message}");
        return condition;
    }

    private static (int ExitCode, string Stderr) Run(string scenetake, string folder, params string[] args) => Mp4FfmpegCases.Exec(scenetake, folder, args);

    private static string NewFolder(string work, string name)
    {
        var folder = Path.Combine(work, name);
        Directory.CreateDirectory(folder);
        return folder;
    }

    // None of the files and none of the console's lines holds any of the secrets.
    private static bool NoneShows(string label, string folder, string stderr, string[] files, params string[] secrets)
    {
        var ok = true;
        foreach (var secret in secrets)
        {
            ok &= Expect(!stderr.Contains(secret, StringComparison.Ordinal), $"{label}: the console shows {secret}{Environment.NewLine}{stderr}");
            foreach (var file in files)
            {
                var path = Path.Combine(folder, file);
                ok &= Expect(File.Exists(path), $"{label}: {file} was not written{Environment.NewLine}{stderr}")
                    && Expect(!File.ReadAllText(path).Contains(secret, StringComparison.Ordinal), $"{label}: {file} shows {secret}");
            }
        }

        return ok;
    }

    private static string CastTitle(string castPath)
    {
        using var header = System.Text.Json.JsonDocument.Parse(File.ReadLines(castPath).First());
        return header.RootElement.TryGetProperty("title", out var title) ? title.GetString() ?? "" : "";
    }

    internal static bool IntegrationCaptureTitleIsHidden(string scenetake, string work)
    {
        TestEnv.RequireOnPath("bash");
        var folder = NewFolder(work, "capture");
        // A window draws the title, and the SVG names itself with it.
        var (exitCode, stderr) = Run(scenetake, folder, "capture", "--shell", "bash", "--format", "svg", "--window", "macos", "-o", "cap", "--",
            "echo", "Authorization: Bearer " + Token);
        var title = File.Exists(Path.Combine(folder, "cap.cast")) ? CastTitle(Path.Combine(folder, "cap.cast")) : "";
        return Expect(exitCode == 0, $"capture: exit {exitCode}{Environment.NewLine}{stderr}")
            & NoneShows("capture", folder, stderr, ["cap.cast", "cap.svg"], Token)
            // The title is still the command, with the token's characters hidden one for one.
            & Expect(title.StartsWith("echo 'Authorization: Bearer ", StringComparison.Ordinal) && title.Contains('*', StringComparison.Ordinal)
                && title.Length == $"echo 'Authorization: Bearer {Token}'".Length, $"capture: title {title}")
            & Expect(stderr.Contains("Masked 1 secret", StringComparison.Ordinal), $"capture: the Masked line{Environment.NewLine}{stderr}");
    }

    internal static bool IntegrationScenarioTitlesAreHidden(string scenetake, string work)
    {
        TestEnv.RequireOnPath("bash");
        var folder = NewFolder(work, "scenario");
        const string host = "internal.example.com";
        // The title, the window's title, and an outputs entry's own window title. Only they show the secrets: the step
        // prints neither, so the Masked line counts what the titles hid. A dark and a light SVG print a <picture> whose
        // alt text is the title.
        File.WriteAllText(Path.Combine(folder, "t.yaml"), $"""
            title: "deploy to {host}"
            shell: bash
            render:
              window: macos
              window-title: "ssh {host}"
            settings:
              mask:
                - {host}
            outputs:
              - format: svg
              - format: svg
                theme: light
                window-title: "token {Token}"
                file: light.svg
            steps:
              - echo hi
            """.Replace("\r\n", "\n", StringComparison.Ordinal));

        var recorded = Run(scenetake, folder, "--save-outputs", "t.outputs.json", "t.yaml");
        var ok = Expect(recorded.ExitCode == 0, $"record: exit {recorded.ExitCode}{Environment.NewLine}{recorded.Stderr}")
            & NoneShows("record", folder, recorded.Stderr, ["t.cast", "t.svg", "light.svg"], host, Token)
            & Expect(CastTitle(Path.Combine(folder, "t.cast")) == "deploy to " + new string('*', host.Length), $"record: title {CastTitle(Path.Combine(folder, "t.cast"))}")
            & Expect(recorded.Stderr.Contains("settings.mask", StringComparison.Ordinal) && recorded.Stderr.Contains("GitHub token", StringComparison.Ordinal)
                && recorded.Stderr.Contains("<picture>", StringComparison.Ordinal), $"record: the Masked line and the <picture>{Environment.NewLine}{recorded.Stderr}");

        // A replay writes the cast again from the outputs file, with the titles from the YAML.
        foreach (var file in new[] { "t.cast", "t.svg", "light.svg" })
            File.Delete(Path.Combine(folder, file));
        var replayed = Run(scenetake, folder, "--replay", "t.outputs.json", "t.yaml");
        return ok
            & Expect(replayed.ExitCode == 0, $"replay: exit {replayed.ExitCode}{Environment.NewLine}{replayed.Stderr}")
            & NoneShows("replay", folder, replayed.Stderr, ["t.cast", "t.svg", "light.svg"], host, Token);
    }

    internal static bool IntegrationConsoleLinesHideSecrets(string scenetake, string work)
    {
        TestEnv.RequireOnPath("bash");
        var folder = NewFolder(work, "console");
        // The running lines, a background step's lines, a show: none step's line, the warning of a step that exits
        // non-zero, and with --strict the error that quotes the command and the end of its output. The second run finds
        // the first step in the cast that the first run wrote, and says it does not run it.
        File.WriteAllText(Path.Combine(folder, "c.yaml"), $"""
            shell: bash
            steps:
              - run: "echo kept # {Token}"
                rerun: false
              - run: "true # {Token}"
                show: none
              - run: "sleep 30 # {Token}"
                background: true
              - run: 'echo "{Token} failed"; exit 3'
                name: "uses {Token}"
            """.Replace("\r\n", "\n", StringComparison.Ordinal));

        var warned = Run(scenetake, folder, "c.yaml");
        var strict = Run(scenetake, folder, "--strict", "c.yaml");
        return Expect(warned.ExitCode == 0 && warned.Stderr.Contains("Warning: step exited 3", StringComparison.Ordinal)
                && warned.Stderr.Contains("running (show: none)", StringComparison.Ordinal)
                && warned.Stderr.Contains("starting (background)", StringComparison.Ordinal)
                && warned.Stderr.Contains("stopped (background)", StringComparison.Ordinal), $"warned: exit {warned.ExitCode}{Environment.NewLine}{warned.Stderr}")
            & NoneShows("warned", folder, warned.Stderr, ["c.cast"], Token)
            & Expect(strict.ExitCode == 1 && strict.Stderr.Contains("not run (rerun: false)", StringComparison.Ordinal)
                && strict.Stderr.Contains("--strict stopped at step 4", StringComparison.Ordinal)
                && strict.Stderr.Contains("  | ghp_", StringComparison.Ordinal), $"strict: exit {strict.ExitCode}{Environment.NewLine}{strict.Stderr}")
            & NoneShows("strict", folder, strict.Stderr, [], Token);
    }

    internal static bool IntegrationReplayedTitlesKeepLearnedMasks(string scenetake, string work)
    {
        TestEnv.RequireOnPath("bash");
        const string value = "mock-title-value-482";
        var folder = NewFolder(work, "learned-title");
        var path = Path.Combine(folder, "demo.yaml");
        var yaml = $"""
            title: "Title {value}"
            shell: bash
            render:
              window: macos
              window-title: "Window {value}"
            outputs:
              - format: svg
                window-title: "Override {value}"
                file: demo.svg
            steps:
              - run: "export DEMO_API_KEY=mock-title-value-'482'"
                show: none
              - echo hi
            """;
        File.WriteAllText(path, yaml);

        var recorded = Run(scenetake, folder, "--save-outputs", "demo.outputs.json", "demo.yaml");
        var replay = Run(scenetake, folder, "--replay", "demo.outputs.json", "demo.yaml");
        var files = new[] { "demo.cast", "demo.svg", "demo.outputs.json" };
        var ok = Expect(recorded.ExitCode == 0 && replay.ExitCode == 0, recorded.Stderr + replay.Stderr)
            & NoneShows("replay", folder, replay.Stderr, files, value)
            & Expect(CastTitle(Path.Combine(folder, files[0])) == "Title " + new string('*', value.Length), "replay kept the recorded title mask")
            & Expect(File.ReadAllText(Path.Combine(folder, files[1])).Contains("Override " + new string('*', value.Length), StringComparison.Ordinal), "replay kept the output title mask");
        File.WriteAllText(path, yaml.Replace($"title: \"Title {value}\"", "title: \"Edited heading\"", StringComparison.Ordinal));
        var edited = Run(scenetake, folder, "--replay", "demo.outputs.json", "demo.yaml");
        return ok & Expect(edited.ExitCode == 0 && CastTitle(Path.Combine(folder, files[0])) == "Edited heading", edited.Stderr);
    }
}
