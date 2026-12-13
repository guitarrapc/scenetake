using System.Text;
using Scenetake.TestSupport;

namespace Scenetake.Core.Tests;

public sealed class PtyContinueTests
{
    [Test]
    public async Task StripClearHomeAndText() => await Assert.That(PtyContinueCases.StripClearHomeAndText()).IsTrue();

    [Test]
    public async Task SplitCsiAcrossChunks() => await Assert.That(PtyContinueCases.SplitCsiAcrossChunks()).IsTrue();

    [Test]
    public async Task KeepClearAfterPhaseEnd() => await Assert.That(PtyContinueCases.KeepClearAfterPhaseEnd()).IsTrue();

    [Test]
    public async Task KeepAlternateScreenAndEndPhase() => await Assert.That(PtyContinueCases.KeepAlternateScreenAndEndPhase()).IsTrue();

    [Test]
    public async Task KeepAlternateScreenExitAndFollowingText() => await Assert.That(PtyContinueCases.KeepAlternateScreenExitAndFollowingText()).IsTrue();

    [Test]
    public async Task StripAlternateScreenExitCleanup() => await Assert.That(PtyContinueCases.StripAlternateScreenExitCleanup()).IsTrue();

    [Test]
    public async Task KeepCharacterSets() => await Assert.That(PtyContinueCases.KeepCharacterSets()).IsTrue();

    [Test]
    public async Task KeepLeadingLineBreaksOffWindows() => await Assert.That(PtyContinueCases.KeepLeadingLineBreaksOffWindows()).IsTrue();

    [Test]
    public async Task KeepDrawingAfterAnEmptyAlternateScreen() => await Assert.That(PtyContinueCases.KeepDrawingAfterAnEmptyAlternateScreen()).IsTrue();

    [Test]
    public async Task StripOscAndInitOnly() => await Assert.That(PtyContinueCases.StripOscAndInitOnly()).IsTrue();

    [Test]
    public async Task KeepLineEraseDuringLeadingPhase() => await Assert.That(PtyContinueCases.KeepLineEraseDuringLeadingPhase()).IsTrue();

    [Test]
    public async Task StripPrivateModes() => await Assert.That(PtyContinueCases.StripPrivateModes()).IsTrue();

    [Test]
    public async Task StripLeadingNewlines() => await Assert.That(PtyContinueCases.StripLeadingNewlines()).IsTrue();

    [Test]
    public async Task KeepLargePassthroughChunk() => await Assert.That(PtyContinueCases.KeepLargePassthroughChunk()).IsTrue();

    [Test]
    public async Task StripCopilotStyleAlternateScreenExit() => await Assert.That(PtyContinueCases.StripCopilotStyleAlternateScreenExit()).IsTrue();

    [Test]
    public async Task KeepCopilotSummaryAfterAlternateScreenExit() => await Assert.That(PtyContinueCases.KeepCopilotSummaryAfterAlternateScreenExit()).IsTrue();

    [Test]
    public async Task KeepTextOfConPtyRedraw() => await Assert.That(PtyContinueCases.KeepTextOfConPtyRedraw()).IsTrue();

    [Test]
    public async Task FastPathOutputIsBufferIndependent() => await Assert.That(PtyContinueCases.FastPathOutputIsBufferIndependent()).IsTrue();

    [Test]
    public async Task StripLeadingCursorPositionQuery() => await Assert.That(PtyContinueCases.StripLeadingCursorPositionQuery()).IsTrue();

    [Test]
    public async Task OscEndsWhereTheCastFilterEndsIt() => await Assert.That(PtyContinueCases.OscEndsWhereTheCastFilterEndsIt()).IsTrue();

    [Test]
    public async Task KeepProgramClearWhenConPtyInheritsCursor() => await Assert.That(PtyContinueCases.KeepProgramClearWhenConPtyInheritsCursor()).IsTrue();

    [Test]
    public async Task ReturnToAsciiAfterConPtyCharsets() => await Assert.That(PtyContinueCases.ReturnToAsciiAfterConPtyCharsets()).IsTrue();
}

internal static class PtyContinueCases
{

    internal static string Filter(params string[] chunks)
    {
        var filter = new PtyLeadingInitFilter();
        var output = new List<byte>();
        foreach (var chunk in chunks)
        {
            var filtered = filter.Process(Encoding.UTF8.GetBytes(chunk));
            output.AddRange(filtered.ToArray());
        }

        output.AddRange(filter.Complete().ToArray());
        return Encoding.UTF8.GetString(output.ToArray());
    }

    internal static bool StripClearHomeAndText()
    {
        var output = Filter("\u001b[?25l\u001b[2J\u001b[m\u001b[Htext");
        return output == "text";
    }

    internal static bool StripLeadingCursorPositionQuery()
    {
        // ConPTY started at the recording's cursor (InheritCursor) opens with a cursor position query, which
        // scenetake answers itself. It is dropped there, like the other startup controls. A query a program
        // sends after its first output stays, as every control in the output does.
        var leading = Filter("\u001b[6n\u001b[?9001h\u001b[?1004h\u001b[m\u001b]0;bash\u0007\u001b[?25htext");
        var later = Filter("text\u001b[6nmore");
        return leading == "text" && later == "text\u001b[6nmore";
    }

    internal static bool KeepProgramClearWhenConPtyInheritsCursor()
    {
        // ConPTY that starts at the recording's cursor (InheritCursor) sends no erase of its own, so a whole-screen
        // erase before any text is the program's. A program that runs its own ConPTY without an inherited cursor clears
        // the screen first, and its later positions count from row 1: without the erase, the line it printed after
        // its alternate screen landed over the recording's earlier rows. ConPTY's own startup controls still go, and
        // so does Clear-Host, which ConPTY sends as a cursor home and line erases. Without an inherited cursor, as in
        // an interactive step, ConPTY's own start erases the screen, and that erase goes as before.
        static string Inherited(params string[] chunks)
        {
            var filter = new PtyLeadingInitFilter(inheritsCursor: true);
            var output = new List<byte>();
            foreach (var chunk in chunks)
                output.AddRange(filter.Process(Encoding.UTF8.GetBytes(chunk)).ToArray());
            output.AddRange(filter.Complete().ToArray());
            return Encoding.UTF8.GetString(output.ToArray());
        }

        const string start = "\u001b[6n\u001b[?9001h\u001b[?1004h\u001b[m\u001b]0;pwsh\u0007\u001b[?25h";
        const string clear = "\u001b[2J\u001b[H\u001b[K\r\n\u001b[K\u001b[H";
        const string tui = "\u001b[?1049hTUI\u001b[?1049l";
        var nested = Inherited(start, "\u001b[?25l" + clear + tui, "\u001b[?25lbye\u001b[K\r\n\u001b[K\u001b[2;1H\u001b[?25h");
        var split = Inherited(start, "\u001b[?25l\u001b[2", "J\u001b[Hhi");
        var clearHost = Inherited(start, "\u001b[?25l\u001b[H\u001b[?25h", "\u001b[?25l\u001b[K\r\n\u001b[K\u001b[H\u001b[?25h", "after\r\n");
        var notInherited = Filter(start, "\u001b[?25l" + clear + "text");
        return Expect(nested == clear + tui + "bye\u001b[2;1H", nested)
            && Expect(split == "\u001b[2J\u001b[Hhi", split)
            && Expect(clearHost == "\u001b[K\u001b[Kafter\r\n", clearHost)
            && Expect(notInherited == "\u001b[K\u001b[Ktext", notInherited);

        static bool Expect(bool ok, string actual)
        {
            if (!ok)
                Console.Error.WriteLine($"  actual: {actual.Replace("\u001b", "\\e", StringComparison.Ordinal).Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal)}");
            return ok;
        }
    }

    internal static bool SplitCsiAcrossChunks()
    {
        var output = Filter("\u001b[2", "Jtext");
        return output == "text";
    }

    internal static bool KeepClearAfterPhaseEnd()
    {
        var output = Filter("text\u001b[2J");
        return output == "text\u001b[2J";
    }

    internal static bool KeepAlternateScreenAndEndPhase()
    {
        var output = Filter("\u001b[2J\u001b[?1049hmatrix\u001b[2J");
        return output == "\u001b[?1049hmatrix\u001b[2J";
    }

    internal static bool KeepAlternateScreenExitAndFollowingText()
    {
        var output = Filter("\u001b[2J\u001b[H\u001b[?1049hmatrix\u001b[?1049lafter");
        return output == "\u001b[?1049hmatrix\u001b[?1049lafter";
    }

    internal static bool StripAlternateScreenExitCleanup()
    {
        var output = Filter("\u001b[2J", "\u001b[H\u001b[?1049hmatrix\u001b[?1049l", "\u001b[?25l\u001b[H\u001b[K\r\n\u001b[K\r\n\u001b[H\u001b[?25hafter");
        return output == "\u001b[?1049hmatrix\u001b[?1049lafter";
    }

    internal static bool KeepCharacterSets()
    {
        // ESC ( 0 is one sequence of three bytes, in every phase and over a chunk's end: its last byte is not text. After
        // an alternate screen the set stays, for the text after it, while the cleanup around it goes.
        var afterExit = Filter("\u001b[?1049hTUI\u001b[?1049l\u001b(B\u001b[mbye");
        var linesAfterExit = Filter("\u001b[?1049hTUI\u001b[?1049l\u001b[H\u001b(0\u001b[Klqk\u001b(Bx");
        var shifted = Filter("\u001b[?1049hTUI\u001b[?1049l\u001b)0\r\n\u000elqk\u000fx");
        var split = Filter("\u001b[?1049hTUI\u001b[?1049l\u001b", "(", "Bbye");
        var leading = Filter("\u001b(B\u001b[2J\u001b[Htext");
        var passthrough = Filter("text\u001b(", "0q\u001b(B");
        // Other sequences after the exit are still cleanup, ones with an intermediate too.
        var other = Filter("\u001b[?1049hTUI\u001b[?1049l\u001b>\u001b#8bye");
        return afterExit == "\u001b[?1049hTUI\u001b[?1049l\u001b(Bbye"
            && linesAfterExit == "\u001b[?1049hTUI\u001b[?1049l\u001b(0lqk\u001b(Bx"
            && shifted == "\u001b[?1049hTUI\u001b[?1049l\u001b)0\u000elqk\u000fx"
            && split == "\u001b[?1049hTUI\u001b[?1049l\u001b(Bbye"
            && leading == "\u001b(Btext"
            && passthrough == "text\u001b(0q\u001b(B"
            && other == "\u001b[?1049hTUI\u001b[?1049lbye";
    }

    internal static bool KeepLeadingLineBreaksOffWindows()
    {
        // ConPTY starts with line breaks of its own. Off Windows they are the program's: blank lines before its text, a
        // tab, and the room inline fzf makes for its list before it moves back up and draws it. The other startup
        // controls go as before.
        static string Unix(params string[] chunks)
        {
            var filter = new PtyLeadingInitFilter(conPty: false);
            var output = new List<byte>();
            foreach (var chunk in chunks)
                output.AddRange(filter.Process(Encoding.UTF8.GetBytes(chunk)).ToArray());
            output.AddRange(filter.Complete().ToArray());
            return Encoding.UTF8.GetString(output.ToArray());
        }

        return Unix("\r\n\r\n\thello\r\n") == "\r\n\r\n\thello\r\n"
            && Unix("\r\n", "\r\nhello") == "\r\n\r\nhello"
            && Unix("\u001b[2J\u001b[H\r\nhello") == "\r\nhello"
            && Unix("\u001b[?25l\u001b[J\u001b[6n\u001b[?25h", "\u001b[?25l\n\u001b[G\n\u001b[G\u001b[2A\u001b[G\u001b[6n> ") == "\n\u001b[G\n\u001b[G\u001b[2A\u001b[G> "
            && Filter("\r\n\r\n\thello") == "hello";
    }

    internal static bool KeepDrawingAfterAnEmptyAlternateScreen()
    {
        // dialog enters the alternate screen, leaves it without drawing on it, and draws the main screen. Off Windows
        // that is its output. ConPTY draws the main screen again by itself, which is cleanup as before.
        const string start = "\u001b[?1049h\u001b[22;0;0t\u001b(B\u001b[m\u001b[H\u001b[2J\u001b[?1049l";
        const string box = "\u001b[H\u001b[2J\u001b[2;4H\u001b(0lqk\u001b(B\u001b[3;4HOK";
        static string Unix(params string[] chunks)
        {
            var filter = new PtyLeadingInitFilter(conPty: false);
            var output = new List<byte>();
            foreach (var chunk in chunks)
                output.AddRange(filter.Process(Encoding.UTF8.GetBytes(chunk)).ToArray());
            output.AddRange(filter.Complete().ToArray());
            return Encoding.UTF8.GetString(output.ToArray());
        }

        // A screen that something was drawn on is cleaned up after, off Windows too.
        const string drawn = "\u001b[?1049h\u001b[2JTUI\u001b[?1049l";
        return Unix(start + box) == start + box
            && Unix(start, box) == start + box
            && Filter(start + "\u001b[H\u001b[K\r\n\u001b[Hafter") == start + "after"
            && Unix(drawn + "\u001b[H\u001b[K\r\nafter") == drawn + "after"
            && Unix("\u001b[?1049hTUI\u001b[?1049h\u001b[?1049l", "\u001b[H\u001b[2Jafter") == "\u001b[?1049hTUI\u001b[?1049h\u001b[?1049lafter"
            && Unix(drawn, "abc\u001b[6n", "\u001b[Hafter") == drawn + "abc\u001b[6n\u001b[Hafter"
            && Unix(drawn, "abc\u001b[0", "6n", "\u001b[Hafter") == drawn + "abc\u001b[06n\u001b[Hafter"
            && Unix("\u001b[?1049h", "TUI", "\u001b[?1049l\u001b[Hafter") == "\u001b[?1049hTUI\u001b[?1049lafter";
    }

    internal static bool StripOscAndInitOnly()
    {
        var output = Filter("\u001b]0;title\u0007\u001b[?25h\u001b[0m");
        return output == "";
    }

    internal static bool KeepLineEraseDuringLeadingPhase()
    {
        var output = Filter("\u001b[2Ktext");
        return output == "\u001b[2Ktext";
    }

    internal static bool StripPrivateModes()
    {
        var output = Filter("\u001b[?9001h\u001b[?1004l\u001b[?2004htext");
        return output == "text";
    }

    internal static bool StripLeadingNewlines()
    {
        var output = Filter(string.Join("", Enumerable.Repeat("\r\n", 20)), "\u001b[?1049hvim");
        return output == "\u001b[?1049hvim";
    }

    internal static bool KeepLargePassthroughChunk()
    {
        var payload = new string('x', 100_000);
        var output = Filter("start", payload + "\u001b[2Jtail");
        return output == "start" + payload + "\u001b[2Jtail";
    }

    internal static bool StripCopilotStyleAlternateScreenExit()
    {
        var output = Filter(
            "\u001b[?1049hcopilot",
            "\u001b[?1049l\u001b[?12h\u001b[?25l\u001b[H\u001b[K\r\n\u001b[K\r\n\u001b[H\u001b[?25hafter");
        return output == "\u001b[?1049hcopilot\u001b[?1049lafter";
    }

    internal static bool KeepCopilotSummaryAfterAlternateScreenExit()
    {
        // Copilot CLI prints a summary when it leaves the alternate screen, and a terminal shows it. Until 2026-12-04 the
        // cleanup removed it with the redraw it came in.
        const string summary =
            "  \r\n  \u001b[38;2;145;152;161m╭─╮╭─╮   Changes    \u001b[38;2;22;198;12m+0 \u001b[38;2;231;72;86m-0\u001b[m\r\n" +
            "  \u001b[38;2;145;152;161m╰─╯╰─╯   AI Credits \u001b[m7.62 (13s)\r\n" +
            "  \u001b[38;2;145;152;161m█ ▘▝ █   Tokens     ↑ \u001b[m30.3k \u001b[38;2;145;152;161m(30.3k written) • ↓ \u001b[m47\r\n" +
            "   \u001b[38;2;145;152;161m▔▔▔▔    Resume     \u001b[mcopilot --resume=d8f9c819-9dde-4249-a215-bb41236820c5";
        var output = Filter(
            "\u001b[?1049hcopilot",
            "\u001b[=0;1u\u001b[>4;0m\u001b[?1049l",
            summary + "\u001b[8;1H\u001b[?25h",
            "$ ");
        // The spaces that start a row after a line break move the cursor, so they leave what the recording drew there.
        var kept = summary
            .Replace("\r\n   \u001b", "\r\n\u001b[3C\u001b", StringComparison.Ordinal)
            .Replace("\r\n  \u001b", "\r\n\u001b[2C\u001b", StringComparison.Ordinal);
        return output == "\u001b[?1049hcopilot\u001b[=0;1u\u001b[>4;0m\u001b[?1049l" + kept + "\u001b[8;1H$ ";
    }

    internal static bool KeepTextOfConPtyRedraw()
    {
        // What ConPTY wrote after fzf left the alternate screen with a line picked (2026-12-04): it draws every row of
        // the main screen again, with the line on the row it was printed on and an erase on each row, and moves the
        // cursor below it. The line stays where the redraw puts it. The erases go, since ConPTY does not know what
        // earlier steps left on those rows, and so do the line breaks after the line.
        const string ui = "\u001b[?1049h\u001b[22;0;0t\u001b[?25l\u001b[1;3Hfix list";
        const string leave = "\u001b[0 q\u001b[23;2t\u001b[?1049l\u001b[23;0;0t\u001b[?1003;1006l";
        var redraw = "\u001b[?25l\u001b[H\u001b[K\r\n488319a fix: gif\u001b[K\r\n"
            + string.Concat(Enumerable.Repeat("\u001b[K\r\n", 21)) + "\u001b[K\u001b[3;1H\u001b[?25h";
        const string end = "\u001b[?9001l\u001b[?1004l";
        const string expected = ui + leave + "\u001b[2;1H488319a fix: gif\u001b[3;1H";

        static bool Same(string actual, string expected, string what)
        {
            if (actual != expected)
                Console.Error.WriteLine($"  {what}: {Show(actual)}{Environment.NewLine}  expected {Show(expected)}");
            return actual == expected;
        }

        static string Show(string text) => text.Replace("\u001b", "\\e", StringComparison.Ordinal).Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);

        var ok = Same(Filter(ui, leave, redraw, end), expected, "fzf");
        // A read that ends inside the result has no closing cursor position yet.
        for (var cut = 1; cut < redraw.Length; cut++)
            ok &= Same(Filter(ui, leave, redraw[..cut], redraw[cut..], end), expected, $"cut at {cut}");

        // Text with colors and an erase in its row keeps the colors. The text of later rows keeps the line breaks that
        // bring it there. A cursor move that goes out leaves the text where that move put it.
        ok &= Same(Filter(ui, leave, "\u001b[H\u001b[K\r\n\u001b[38;5;2mone\u001b[m\u001b[5Xtwo\u001b[K\r\nthree\u001b[K\r\n\u001b[K\u001b[4;1H"),
            ui + leave + "\u001b[38;5;2m\u001b[2;1Hone\u001b[mtwo\r\nthree\u001b[4;1H", "colors");
        ok &= Same(Filter(ui, leave, "\u001b[4;2H\u001b[3Cpicked\u001b[K\u001b[5;1H"), ui + leave + "\u001b[4;2H\u001b[3Cpicked\u001b[5;1H", "cursor move");
        ok &= Same(Filter(ui, leave, "\u001b[4;2H\u001b[3C\r\npicked\u001b[K\u001b[6;1H"),
            ui + leave + "\u001b[4;2H\u001b[3C\r\npicked\u001b[6;1H", "line after cursor move");
        ok &= Same(Filter(ui, leave, "\u001b[4;1H\u001b[44m\u001b[m   picked\u001b[K\u001b[5;1H"),
            ui + leave + "\u001b[44m\u001b[m\u001b[4;1H\u001b[3Cpicked\u001b[5;1H", "reset before text");
        // The spaces that start a row are cells ConPTY thinks blank, such as where the recording drew the prompt before the
        // command (2026-12-04, Copilot CLI's summary: "$ " was lost). They move the cursor, and a row of spaces alone goes
        // with its erase. Spaces in colors draw, so they stay. A redraw of spaces alone goes as one without text does.
        ok &= Same(Filter(ui, leave, "\u001b[H\u001b[K\r\n  \u001b[K\r\n  ╭─╮ Changes \u001b[32m+0\u001b[m\u001b[K\r\n   ▔▔ Resume\u001b[K\r\n\u001b[K\u001b[5;1H"),
            ui + leave + "\u001b[2;1H\r\n\u001b[2C╭─╮ Changes \u001b[32m+0\u001b[m\r\n\u001b[3C▔▔ Resume\u001b[5;1H", "leading spaces");
        ok &= Same(Filter(ui, leave, "\u001b[H\u001b[K\r\n\u001b[44m    \u001b[m\u001b[K\r\n\u001b[K\u001b[3;1H"),
            ui + leave + "\u001b[44m\u001b[2;1H    \u001b[m\u001b[3;1H", "spaces in colors");
        ok &= Same(Filter(ui, leave, "\u001b[H\u001b[K\r\n  \u001b[K\r\n\u001b[K\u001b[3;1H", end, "after"), ui + leave + "after", "spaces alone");
        // A redraw without text goes as before, and off Windows the program's own cleanup does too.
        ok &= Same(Filter(ui, leave, "\u001b[?25l\u001b[H\u001b[K\r\n\u001b[K\u001b[2;1H\u001b[?25h", end, "after"), ui + leave + "after", "no text");
        foreach (var cleanup in new[] { "", "\u001b[H\u001b[K\r\n\u001b[K\u001b[2;1H", "\u001b[H\u001b[K\r\npicked\u001b[K\u001b[3;1H" })
        {
            var direct = new PtyLeadingInitFilter();
            _ = direct.Process(Encoding.UTF8.GetBytes(ui + leave + cleanup));
            ok &= Same(Encoding.UTF8.GetString(direct.Process("first"u8.ToArray()).Span), "first", "ordinary text is emitted in its original read");
        }
        var unix = new PtyLeadingInitFilter(conPty: false);
        var unixOutput = Encoding.UTF8.GetString([.. unix.Process(Encoding.UTF8.GetBytes(ui + leave + redraw)).ToArray(), .. unix.Complete().ToArray()]);
        ok &= Same(unixOutput, ui + leave, "off Windows");
        return ok;
    }

    internal static bool OscEndsWhereTheCastFilterEndsIt()
    {
        // An OSC ends at BEL, CAN, SUB, ESC \, or before the ESC of another sequence, as CastOscFilter and the
        // terminal end it. Ending only at BEL or ESC \ kept the text after it as part of the OSC: stripped or held
        // with it at the start of a step, and held until the step ended once the output had begun.
        var leading = Filter("\u001b]0;title\u001b[?25lhello");
        var cancelled = Filter("\u001b]0;title\u0018hello");
        var substituted = Filter("\u001b]0;title\u001ahello");
        var stringEnd = Filter("\u001b]0;title\u001b\\hello");

        var filter = new PtyLeadingInitFilter();
        var first = Encoding.UTF8.GetString(filter.Process(Encoding.UTF8.GetBytes("$ ")).Span);
        var second = Encoding.UTF8.GetString(filter.Process(Encoding.UTF8.GetBytes("\u001b]0;t\u001b[31mred")).Span);
        // An ESC at the end of a read may begin ESC \, so the OSC waits for the next byte.
        var split = Encoding.UTF8.GetString(filter.Process(Encoding.UTF8.GetBytes("\u001b]0;u\u001b")).Span);
        var afterSplit = Encoding.UTF8.GetString(filter.Process(Encoding.UTF8.GetBytes("\\blue")).Span);

        return leading == "hello" && cancelled == "hello" && substituted == "hello" && stringEnd == "hello"
            && first == "$ " && second == "\u001b]0;t\u001b[31mred"
            && split == "" && afterSplit == "\u001b]0;u\u001b\\blue";
    }

    internal static bool FastPathOutputIsBufferIndependent()
    {
        var filter = new PtyLeadingInitFilter();
        var source = Encoding.UTF8.GetBytes("hello");
        var output = filter.Process(source);

        source[0] = (byte)'X';

        return Encoding.UTF8.GetString(output.Span) == "hello";
    }

    internal static bool ReturnToAsciiAfterConPtyCharsets()
    {
        // What the in-box ConPTY sent for a program that ended with soft font characters (2026-12-13): the font in G1
        // and SO before its codes, with no SI, since ConPTY sends SI only before the next plain character. The step
        // ends in ASCII, or the next step's comment, prompt, and command draw in the soft font.
        const string font = "\u001bP1;1;0;16;0;2;32;0{@??~~;~~??\u001b\\";
        var shiftedOut = Filter(font + "\u001b)@\u001b[2;1H", "\u000e!\"#\r\n", "\u001b[?9001l\u001b[?1004l");
        // ConPTY drops a font over 16x32, but passes its G0 designation and not the program's ESC ( B.
        var g0 = Filter("\u001b( @!\"#\r\n");
        // A soft font may be named " B": with its intermediate it is not ASCII.
        var namedB = Filter("\u001b( B!");
        var both = Filter("\u001b( @\u001b)0\u000elq");
        // Over chunk ends, and LS2, which puts G2 in GL.
        var split = Filter("x\u001b", "(", " ", "@y");
        var lockingShift = Filter("\u001b*0\u001bnq");
        // Output that already ends in ASCII stays as it is, and RIS resets everything. The text of a string, such as a
        // DCS or an OSC title, is skipped as the renderer skips it: an SI there does not shift.
        var shiftedIn = Filter(font + "\u001b)@\u000e!\u000fx");
        var g0Back = Filter("\u001b( @!\u001b", "(B");
        var inStrings = Filter("x\u001b( @\u001b)@\u000e!\u001bP1;1;0;0;0;2;0;0{@??\u000f\u001b\\\u001b]0;a\u000f\u0007y");
        var ris = Filter("x\u001b( @\u000e!\u001bcy");
        // Off Windows the bytes are the program's, as a terminal gets them.
        var unix = new PtyLeadingInitFilter(conPty: false);
        var unixOutput = Encoding.UTF8.GetString(unix.Process("x\u001b( @\u000e!"u8.ToArray()).Span)
            + Encoding.UTF8.GetString(unix.Complete().Span);
        return shiftedOut.EndsWith("\u000e!\"#\r\n\u001b[?9001l\u001b[?1004l\u000f", StringComparison.Ordinal)
            && g0 == "\u001b( @!\"#\r\n\u001b(B"
            && namedB == "\u001b( B!\u001b(B"
            && both == "\u001b( @\u001b)0\u000elq\u000f\u001b(B"
            && split == "x\u001b( @y\u001b(B"
            && lockingShift == "\u001b*0\u001bnq\u000f"
            && shiftedIn == font + "\u001b)@\u000e!\u000fx"
            && g0Back == "\u001b( @!\u001b(B"
            && inStrings.EndsWith("y\u000f\u001b(B", StringComparison.Ordinal)
            && ris.EndsWith("y", StringComparison.Ordinal)
            && unixOutput == "x\u001b( @\u000e!";
    }
}
