using System.Text;

namespace Scenetake.Core.Tests;

// A line that wraps on the last row, which ConPTY writes in two (.github/docs/specs/spec_pty.md → Lines that wrap on the last
// row). The outputs are what ConPTY wrote on Windows 11 for an 80x24 screen that had scrolled.

public sealed class ConPtyWrapsTests
{
    [Test]
    public async Task WrappedLinesAreJoined() => await Assert.That(ConPtyWrapsCases.WrappedLinesAreJoined()).IsTrue();

    [Test]
    public async Task CutsBetweenReadsDoNotMatter() => await Assert.That(ConPtyWrapsCases.CutsBetweenReadsDoNotMatter()).IsTrue();

    [Test]
    public async Task OtherOutputIsLeftAsItIs() => await Assert.That(ConPtyWrapsCases.OtherOutputIsLeftAsItIs()).IsTrue();

    [Test]
    public async Task AWrappedTokenIsHidden() => await Assert.That(ConPtyWrapsCases.AWrappedTokenIsHidden()).IsTrue();

    [Test]
    public async Task InteractiveOutputIsJoinedToo() => await Assert.That(ConPtyWrapsCases.InteractiveOutputIsJoinedToo()).IsTrue();
}

internal static class ConPtyWrapsCases
{
    private const string Back = "\u001b[23;80H";
    private const string WideBack = "\u001b[23;79H";

    private static bool Expect(bool condition, string message)
    {
        if (!condition)
            Console.Error.WriteLine($"  {message}");
        return condition;
    }

    private static string Show(string text) => text.Replace("\u001b", "<ESC>", StringComparison.Ordinal).Replace("\r", "<CR>", StringComparison.Ordinal).Replace("\n", "<LF>", StringComparison.Ordinal);

    private static string Of(char c, int count) => new(c, count);

    private static string? Join(string output, int row = 24, int column = 1) => Join([output], row, column);

    private static string? Join(string[] parts, int row = 24, int column = 1)
    {
        var bytes = new ReadOnlyMemory<byte>[parts.Length];
        for (var i = 0; i < parts.Length; i++)
            bytes[i] = Encoding.UTF8.GetBytes(parts[i]);
        return Text(ConPtyWraps.Join(bytes, 80, 24, row, column));
    }

    private static string? Text(ReadOnlyMemory<byte>[]? joined)
    {
        if (joined is null)
            return null;
        using var all = new MemoryStream();
        foreach (var part in joined)
            all.Write(part.Span);
        return Encoding.UTF8.GetString(all.ToArray());
    }

    // What the screen shows after the output, colors included, on a screen whose cursor was on the last row.
    private static string Screen(string output)
    {
        var theme = TerminalTheme.ForMeasuring();
        var buffer = new ScreenBuffer(80, 24, theme);
        buffer.MoveCursorTo(23, 0);
        var parser = new AnsiParser(buffer, theme);
        parser.Process(output);
        var screen = new StringBuilder();
        for (var row = 0; row < 24; row++)
        {
            for (var column = 0; column < 80; column++)
            {
                var cell = buffer.GetCell(row, column);
                screen.Append(cell.Text).Append(cell.ToStyle());
            }

            screen.Append('\n');
        }

        return screen.Append(buffer.CursorRow).Append(',').Append(buffer.CursorCol).ToString();
    }

    private static readonly (string What, string Output, string Joined)[] Wrapped =
    [
        ("two wraps in one line", Of('A', 70) + $"bcdefghijk\r\n{Back}klmnopqrst{Of('Z', 71)}\r\n{Back}ZZZ\r\n", Of('A', 70) + $"bcdefghijklmnopqrst{Of('Z', 73)}\r\n"),
        ("colors, reset before the break and set again", $"\u001b[31m{Of('C', 75)}\u001b[1mdefgh\u001b[m\r\n\u001b[31m\u001b[1m{Back}hijklm\u001b[22m\u001b[K\r\u001b[m\n",
            $"\u001b[31m{Of('C', 75)}\u001b[1mdefgh\u001b[m\u001b[31m\u001b[1mijklm\u001b[22m\u001b[K\r\u001b[m\n"),
        ("a background", $"\u001b[41m{Of('B', 75)}defgh\u001b[m\r\n\u001b[41m{Back}hijklm{Of(' ', 75)}\u001b[24;1H\u001b[m\n", $"\u001b[41m{Of('B', 75)}defgh\u001b[m\u001b[41mijklm{Of(' ', 75)}\u001b[24;1H\u001b[m\n"),
        ("wide characters", $"{Of('W', 70)}日本語日本\r\n{WideBack}本語日本語\r\n", $"{Of('W', 70)}日本語日本語日本語\r\n"),
        ("a wide character that does not fit, after a space of ConPTY's own", $"{Of('W', 71)}日本語日 \r\n{Back} 本語\r\n", $"{Of('W', 71)}日本語日 本語\r\n"),
        ("emoji", $"{Of('W', 72)}😀😀😀😀\r\n{WideBack}😀😀\r\n", $"{Of('W', 72)}😀😀😀😀😀\r\n"),
        ("a hyperlink", $"{Of('L', 70)}\u001b]8;;https://example.com/a\u001b\\abcdefghij\u001b]8;;\u001b\\\r\n\u001b]8;;https://example.com/a\u001b\\{Back}jklm\u001b]8;;\u0007\r\n",
            $"{Of('L', 70)}\u001b]8;;https://example.com/a\u001b\\abcdefghij\u001b]8;;\u001b\\\u001b]8;;https://example.com/a\u001b\\klm\u001b]8;;\u0007\r\n"),
        ("concealed text", $"\u001b[8m{Of('S', 76)}abcd\r\n{Back}defg\u001b[0m\r\n", $"\u001b[8m{Of('S', 76)}abcdefg\u001b[0m\r\n"),
        ("a space at the end of the row", $"{Of('M', 76)}    \r\n{Back}     end\r\n", $"{Of('M', 76)}        end\r\n"),
        ("the cursor hidden while it draws", $"{Of('H', 79)}x\u001b[?25l\r\n{Back}xyz\u001b[?25h\r\n", $"{Of('H', 79)}x\u001b[?25lyz\u001b[?25h\r\n"),
        ("after other lines", $"one\r\ntwo\r\n{Of('T', 79)}x\r\n{Back}xyz\r\n", $"one\r\ntwo\r\n{Of('T', 79)}xyz\r\n"),
    ];

    internal static bool WrappedLinesAreJoined()
    {
        var ok = true;
        foreach (var (what, output, joined) in Wrapped)
        {
            var actual = Join(output);
            ok &= Expect(actual == joined, $"{what}: {Show(actual ?? "as it was")}");
            // The picture is the same without the detour.
            ok &= Expect(Screen(output) == Screen(joined), $"{what}: the screen differs");
        }

        // From the top of the screen, the output itself scrolls it.
        var scrolled = string.Concat(Enumerable.Range(1, 23).Select(line => $"{line}\r\n")) + $"{Of('T', 79)}x\r\n{Back}xyz\r\n";
        return ok & Expect(Join(scrolled, row: 1) == scrolled.Replace($"\r\n{Back}x", "", StringComparison.Ordinal), "from the first row");
    }

    internal static bool CutsBetweenReadsDoNotMatter()
    {
        var ok = true;
        foreach (var (what, output, joined) in Wrapped)
        {
            var bytes = Encoding.UTF8.GetBytes(output);
            for (var cut = 0; cut <= bytes.Length; cut++)
            {
                var parts = ConPtyWraps.Join([bytes.AsMemory(0, cut), bytes.AsMemory(cut)], 80, 24, 24, 1);
                ok &= Expect(parts is { Length: 2 } && Text(parts) == joined, $"{what}, cut at {cut}: {Show(Text(parts) ?? "as it was")}");
            }

            var single = new ReadOnlyMemory<byte>[bytes.Length];
            for (var i = 0; i < single.Length; i++)
                single[i] = bytes.AsMemory(i, 1);
            ok &= Expect(Text(ConPtyWraps.Join(single, 80, 24, 24, 1)) == joined, $"{what}, a byte at a time");
        }

        return ok;
    }

    internal static bool OtherOutputIsLeftAsItIs()
    {
        var ok = true;
        foreach (var (what, output, row) in new (string, string, int)[]
        {
            ("a line that ends on the last column", $"{Of('E', 79)}x\u001b[24;1H\nnext\r\n", 24),
            ("a line of its own after it", $"{Of('E', 79)}x\r\n{Back}x\r\nnext\r\n", 24),
            ("the end of the output", $"{Of('E', 79)}x\r\n{Back}x", 24),
            ("a cursor move after it", $"{Of('E', 79)}x\r\n{Back}x\u001b[24;1Hy", 24),
            ("another character", $"{Of('E', 79)}x\r\n{Back}yz\r\n", 24),
            ("not the last column", $"{Of('E', 70)}x\r\n{Back}xyz\r\n", 24),
            ("not the last row", $"{Of('E', 79)}x\r\n{Back}xyz\r\n", 10),
            ("another row", $"{Of('E', 79)}x\r\n\u001b[22;80Hxyz\r\n", 24),
            ("a full-screen program", $"\u001b[?1049h\u001b[24;1H{Of('E', 79)}x\r\n{Back}xyz\u001b[?1049l", 24),
            ("a frame drawn cell by cell", $"\u001b[22;80H|\r\n{Back}|\r\n\u001b[24;80H|", 24),
            ("no detour", "hello\r\n", 24),
        })
        {
            ok &= Expect(Join(output, row) is null, $"{what}: {Show(Join(output, row) ?? "")}");
        }

        // The same bytes with a detour before them: only that one goes.
        var mixed = $"{Of('A', 79)}x\r\n{Back}xyz\r\n{Of('E', 79)}x\r\n{Back}x\u001b[24;1Hy";
        return ok & Expect(Join(mixed) == $"{Of('A', 79)}xyz\r\n{Of('E', 79)}x\r\n{Back}x\u001b[24;1Hy", $"mixed: {Show(Join(mixed) ?? "")}");
    }

    internal static bool AWrappedTokenIsHidden()
    {
        // The step as it is composed: the token and the folder are found across the wrap, and the line stays whole.
        var token = "ghp_abcdefghijklmnopqrstuvwxyz" + "0123456789";
        var head = Of('T', 59) + " ";
        var tokenOutput = $"{head}{token[..20]}\r\n{Back}{token[19..]}\r\n";
        var folder = "/home/adal/projects/demo";
        var pathOutput = $"{head}{folder[..20]}\r\n{Back}{folder[19..]}/src\r\n";
        // The first step scrolls the screen, so the others write on its last row.
        var scenario = ScenarioCast.ParseScenario("settings:\n  typing-speed: 0\n  typing-jitter: 0\nsteps:\n  - run: fill\n    pty: true\n  - run: token\n    pty: true\n  - run: path\n    pty: true\n");
        var outputs = new Dictionary<string, string>
        {
            ["fill"] = string.Concat(Enumerable.Range(1, 40).Select(line => $"{line}\r\n")),
            ["token"] = tokenOutput,
            ["path"] = pathOutput,
        };
        var masker = SecretMasker.ForScenario(scenario, null, null, [new PathStandIn(folder, "/work")]);
        var text = new StringBuilder();
        foreach (var conPty in new[] { true, false })
        {
            var options = new GenerateOptions { TrackPtyCursor = conPty, Masker = masker, LogRunning = false };
            var (events, _) = ScenarioCast.GenerateAsync(scenario, options, step => Task.FromResult(new CommandExecution(
                0, true, "", "", [new TimedBytes(TimeSpan.FromMilliseconds(10), Encoding.UTF8.GetBytes(outputs[step.Command.Cmd]))], null, null))).GetAwaiter().GetResult();
            foreach (var e in events)
                text.Append(e.HasUtf8Output ? Encoding.UTF8.GetString(e.Utf8Output.Span) : e.Data);
            text.Append("\n====\n");
        }

        var both = text.ToString().Split("\n====\n");
        return Expect(both[0].Contains(head + "ghp_" + Of('*', 36) + "\r\n", StringComparison.Ordinal) && !both[0].Contains("0123456789", StringComparison.Ordinal), $"the token: {Show(both[0])}")
            & Expect(both[0].Contains(head + "/work/src\r\n", StringComparison.Ordinal), $"the folder: {Show(both[0])}")
            // Off Windows nothing writes a detour, and the same bytes are a program's own.
            & Expect(both[1].Contains(Back, StringComparison.Ordinal), "joined without a ConPTY");
    }

    internal static bool InteractiveOutputIsJoinedToo()
    {
        // ConPTY starts an interactive step on a screen of its own.
        var output = string.Concat(Enumerable.Range(1, 23).Select(line => $"{line}\r\n")) + $"{Of('T', 79)}x\r\n{Back}xyz\r\n";
        var bytes = Encoding.UTF8.GetBytes(output);
        var cut = bytes.Length - 12;
        var composed = ScenarioCast.ComposeInteractivePtyOutput(
            [new TimedBytes(TimeSpan.FromSeconds(1), bytes.AsMemory(0, cut)), new TimedBytes(TimeSpan.FromSeconds(2), bytes.AsMemory(cut))],
            null, normalizeTyping: false, typingSpeed: 0, default, 80, 24, verbose: false, conPty: true);
        var text = new StringBuilder();
        foreach (var chunk in composed.Chunks)
            text.Append(Encoding.UTF8.GetString(chunk.Data.Span));
        return Expect(text.ToString().EndsWith($"{Of('T', 79)}xyz\r\n", StringComparison.Ordinal), Show(text.ToString()));
    }
}
