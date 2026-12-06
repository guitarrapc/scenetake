using Scenetake.TestSupport;

namespace Scenetake.Tests;

// What the extension of an output name asks for (.github/docs/specs/spec_cli.md → Output name).

public sealed class OutputNameTests
{
    // A folder for the files the tests write, removed after the last test of the class.
    private static readonly string Work = Directory.CreateTempSubdirectory("scenetake-output-name-test-").FullName;

    [After(Class)]
    public static void RemoveWork() => Directory.Delete(Work, recursive: true);

    [Test]
    public async Task ExtensionSetsTheFormat() => await Assert.That(OutputNameCases.ExtensionSetsTheFormat()).IsTrue();

    [Test]
    public async Task CommandsWriteOneFormat() => await Assert.That(OutputNameCases.CommandsWriteOneFormat()).IsTrue();

    [Test]
    public async Task OnlyAFormatsExtensionIsReplaced() => await Assert.That(OutputNameCases.OnlyAFormatsExtensionIsReplaced()).IsTrue();

    [Test]
    public async Task IntegrationOutputNames() => await Assert.That(OutputNameCases.IntegrationOutputNames(TestEnv.Binary, Work)).IsTrue();
}

internal static class OutputNameCases
{
    private static bool Expect(bool condition, string message)
    {
        if (!condition)
            Console.Error.WriteLine($"  {message}");
        return condition;
    }

    internal static bool ExtensionSetsTheFormat()
    {
        var ok = true;
        foreach (var (name, given, expected, expectedGiven) in new (string, OutputFormat?, OutputFormat, bool)[]
        {
            // capture writes an SVG and a scenario the cast when nothing names a format.
            ("demo", null, OutputFormat.Svg, false),
            ("demo.gif", null, OutputFormat.Gif, true),
            ("demo.SVG", null, OutputFormat.Svg, true),
            ("folder/demo.mp4", null, OutputFormat.Mp4, true),
            ("demo.png", OutputFormat.Png, OutputFormat.Png, true),
            // Every recording writes the cast, so its name goes with any format.
            ("demo.cast", null, OutputFormat.Svg, false),
            ("demo.cast", OutputFormat.Gif, OutputFormat.Gif, true),
            // Another dot is part of the name.
            ("demo.v2", null, OutputFormat.Svg, false),
            ("folder.gif/demo", null, OutputFormat.Svg, false),
        })
        {
            var (format, formatGiven) = (given ?? OutputFormat.Svg, given is not null);
            var took = OutputName.TryTakeFormat(name, ref format, ref formatGiven, out var error);
            ok &= Expect(took && error.Length == 0 && format == expected && formatGiven == expectedGiven, $"{name} with {given}: {took} {error} {format} {formatGiven}");
        }

        foreach (var (name, format, expected) in new (string, OutputFormat, string)[]
        {
            ("out/demo.gif", OutputFormat.Svg, "the output name ends with .gif, and --format is svg: name it demo.svg, or leave --format out"),
            ("demo.svg", OutputFormat.Cast, "the output name ends with .svg, and --format is cast: name it demo.cast, or leave --format out"),
            ("demo.webm", OutputFormat.Mp4, "the output name ends with .webm, which scenetake does not write: use .svg, .mp4, .gif, or .png"),
            ("demo.JPG", OutputFormat.Png, "the output name ends with .JPG, which scenetake does not write: use .svg, .mp4, .gif, or .png"),
        })
        {
            var (asked, formatGiven) = (format, true);
            var took = OutputName.TryTakeFormat(name, ref asked, ref formatGiven, out var error);
            ok &= Expect(!took && error == expected, $"{name} with {format}: {took} {error}");
        }

        return ok;
    }

    internal static bool CommandsWriteOneFormat()
    {
        var ok = true;
        foreach (var (name, format, expected) in new (string?, OutputFormat, string?)[]
        {
            (null, OutputFormat.Gif, null),
            ("out", OutputFormat.Gif, null),
            ("out.v2", OutputFormat.Gif, null),
            ("out.GIF", OutputFormat.Gif, null),
            ("a/out.mp4", OutputFormat.Gif, "the output name ends with .mp4, and the gif command writes a GIF: name it out.gif, or use the mp4 command"),
            ("out.svg", OutputFormat.Png, "the output name ends with .svg, and the png command writes a PNG: name it out.png, or use the svg command"),
            ("out.gif", OutputFormat.Mp4, "the output name ends with .gif, and the mp4 command writes an mp4: name it out.mp4, or use the gif command"),
            ("out.cast", OutputFormat.Svg, "the output name ends with .cast, and the svg command writes an SVG: name it out.svg"),
            ("out.webp", OutputFormat.Gif, "the output name ends with .webp, which scenetake does not write: use .svg, .mp4, .gif, or .png"),
        })
        {
            var error = OutputName.CommandError(name, format);
            ok &= Expect(error == expected, $"{name} for {format}: {error}");
        }

        return ok;
    }

    internal static bool OnlyAFormatsExtensionIsReplaced()
    {
        var folder = Path.GetFullPath("scenes");
        string Stem(string? name) => RenderSettingsResolver.ResolveOutputStem(Path.Combine(folder, "demo.v1.yaml"), name is null ? null : Path.Combine(folder, name));
        string Svg(string? name) => RenderSettingsResolver.ResolveCastSvgOutputPath(Path.Combine(folder, "demo.v1.cast"), name is null ? null : Path.Combine(folder, name));
        string At(string name) => Path.Combine(folder, name);
        return Expect(Stem(null) == At("demo.v1") && Stem("out") == At("out") && Stem("out.GIF") == At("out") && Stem("out.cast") == At("out"), $"stems: {Stem(null)}, {Stem("out.GIF")}")
            && Expect(Stem("release-1.5") == At("release-1.5") && Stem("demo.light") == At("demo.light") && Stem("demo.v2.mp4") == At("demo.v2"), $"dots: {Stem("release-1.5")}, {Stem("demo.v2.mp4")}")
            && Expect(Svg(null) == At("demo.v1.svg") && Svg("out") == At("out.svg") && Svg("out.svg") == At("out.svg") && Svg("release-1.5") == At("release-1.5.svg"), $"svg: {Svg(null)}, {Svg("release-1.5")}");
    }

    internal static bool IntegrationOutputNames(string scenetake, string work)
    {
        var ok = true;
        string In(string name) => Path.Combine(work, name);
        File.WriteAllText(In("demo.yaml"), "width: 40\nheight: 6\nsettings:\n  typing-speed: 0.001\n  pre-delay: 0\n  post-delay: 0\nsteps:\n  - echo hello\n");
        File.WriteAllText(In("list.yaml"), File.ReadAllText(In("demo.yaml")) + "outputs:\n  - format: svg\n  - format: svg\n    theme: light\n    file: list-light\n");
        // No ffmpeg here: a GIF stops on it, before anything runs, which shows that the name asked for one.
        var noFfmpeg = new Dictionary<string, string> { ["SCENETAKE_FFMPEG"] = In("no-ffmpeg") };
        (int ExitCode, string Stderr) Run(params string[] args) => Mp4FfmpegCases.Exec(scenetake, work, args, noFfmpeg);

        var svg = Run("demo.yaml", "named.svg");
        ok &= Expect(svg.ExitCode == 0 && File.Exists(In("named.svg")) && File.Exists(In("named.cast")), $"named.svg: exit {svg.ExitCode}{Environment.NewLine}{svg.Stderr}");
        var cast = Run("demo.yaml", "plain.cast");
        ok &= Expect(cast.ExitCode == 0 && File.Exists(In("plain.cast")) && !File.Exists(In("plain.svg")), $"plain.cast: exit {cast.ExitCode}{Environment.NewLine}{cast.Stderr}");
        var dotted = Run("capture", "--pipe", "-o", "release-1.5", "echo hi");
        ok &= Expect(dotted.ExitCode == 0 && File.Exists(In("release-1.5.svg")) && File.Exists(In("release-1.5.cast")), $"release-1.5: exit {dotted.ExitCode}{Environment.NewLine}{dotted.Stderr}");

        // The name asks for the format, so its options apply and its needs are checked.
        foreach (var args in new[] { ["capture", "--pipe", "-o", "clip.gif", "--fps", "10", "echo hi"], new[] { "--fps", "10", "demo.yaml", "clip.gif" } })
        {
            var gif = Run(args);
            ok &= Expect(gif.ExitCode == 1 && gif.Stderr.Contains("no-ffmpeg", StringComparison.Ordinal) && !File.Exists(In("clip.cast")) && !File.Exists(In("clip.svg")),
                $"{string.Join(' ', args)}: exit {gif.ExitCode}{Environment.NewLine}{gif.Stderr}");
        }

        // The outputs list gives way to the name, as it does to --format, and says so.
        var list = Run("list.yaml", "only.svg");
        ok &= Expect(list.ExitCode == 0 && File.Exists(In("only.svg")) && !File.Exists(In("list-light.svg"))
            && list.Stderr.Contains("Note: the output name only.svg writes only that file: the scenario's outputs are not written.", StringComparison.Ordinal), $"only.svg: exit {list.ExitCode}{Environment.NewLine}{list.Stderr}");
        var stem = Run("list.yaml", "both.cast");
        ok &= Expect(stem.ExitCode == 0 && File.Exists(In("both.svg")) && File.Exists(In("list-light.svg")) && !stem.Stderr.Contains("Note:", StringComparison.Ordinal), $"both.cast: exit {stem.ExitCode}{Environment.NewLine}{stem.Stderr}");

        foreach (var (args, error) in new (string[] Args, string Error)[]
        {
            (["--format", "svg", "demo.yaml", "bad.gif"], "the output name ends with .gif, and --format is svg"),
            (["capture", "-o", "bad.webm", "echo hi"], "the output name ends with .webm, which scenetake does not write"),
            (["gif", "plain.cast", "bad.mp4"], "the gif command writes a GIF: name it bad.gif, or use the mp4 command"),
            (["mp4", "plain.cast", "bad.gif"], "the mp4 command writes an mp4"),
            (["png", "plain.cast", "bad.svg"], "the png command writes a PNG"),
            (["svg", "plain.cast", "bad.png"], "the svg command writes an SVG"),
        })
        {
            var bad = Run(args);
            ok &= Expect(bad.ExitCode == 1 && bad.Stderr.Contains(error, StringComparison.Ordinal) && Directory.GetFiles(work, "bad*").Length == 0, $"{string.Join(' ', args)}: exit {bad.ExitCode}{Environment.NewLine}{bad.Stderr}");
        }

        return ok;
    }
}
