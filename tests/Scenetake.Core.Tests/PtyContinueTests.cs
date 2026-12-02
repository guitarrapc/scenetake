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
    public async Task StripCopilotBannerTeardownAfterAlternateScreenExit() => await Assert.That(PtyContinueCases.StripCopilotBannerTeardownAfterAlternateScreenExit()).IsTrue();

    [Test]
    public async Task FastPathOutputIsBufferIndependent() => await Assert.That(PtyContinueCases.FastPathOutputIsBufferIndependent()).IsTrue();

    [Test]
    public async Task StripLeadingCursorPositionQuery() => await Assert.That(PtyContinueCases.StripLeadingCursorPositionQuery()).IsTrue();

    [Test]
    public async Task OscEndsWhereTheCastFilterEndsIt() => await Assert.That(PtyContinueCases.OscEndsWhereTheCastFilterEndsIt()).IsTrue();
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

    internal static bool StripCopilotBannerTeardownAfterAlternateScreenExit()
    {
        var output = Filter(
            "\u001b[?1049hcopilot",
            "\u001b[=0;1u\u001b[>4;0m\u001b[?1049l",
            "  \r\n  \u001b[38;2;145;152;161m╭─╮╭─╮   Changes    \u001b[38;2;22;198;12m+0 \u001b[38;2;231;72;86m-0\u001b[m\r\n" +
            "  \u001b[38;2;145;152;161m╰─╯╰─╯   AI Credits \u001b[m7.62 (13s)\r\n" +
            "  \u001b[38;2;145;152;161m█ ▘▝ █   Tokens     ↑ \u001b[m30.3k \u001b[38;2;145;152;161m(30.3k written) • ↓ \u001b[m47\r\n" +
            "   \u001b[38;2;145;152;161m▔▔▔▔    Resume     \u001b[mcopilot --resume=d8f9c819-9dde-4249-a215-bb41236820c5\u001b[8;1H\u001b[?25h",
            "$ ");
        return output == "\u001b[?1049hcopilot\u001b[=0;1u\u001b[>4;0m\u001b[?1049l$ ";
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
}
