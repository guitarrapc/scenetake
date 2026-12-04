using System.Text;
using Scenetake.TestSupport;

namespace Scenetake.Core.Tests;

public sealed class TerminalTests
{
    [Test]
    public async Task SgrColorAndReset() => await Assert.That(TerminalCases.SgrColorAndReset()).IsTrue();

    [Test]
    public async Task MoveCursorAndOverwrite() => await Assert.That(TerminalCases.MoveCursorAndOverwrite()).IsTrue();

    [Test]
    public async Task CjkWideCharacter() => await Assert.That(TerminalCases.CjkWideCharacter()).IsTrue();

    [Test]
    public async Task WidthsFollowUnicode() => await Assert.That(TerminalCases.WidthsFollowUnicode()).IsTrue();

    [Test]
    public async Task TextAfterAnEmojiLandsWhereConPtyPutsIt() => await Assert.That(TerminalCases.TextAfterAnEmojiLandsWhereConPtyPutsIt()).IsTrue();

    [Test]
    public async Task NonBmpAfterFullLineWraps() => await Assert.That(TerminalCases.NonBmpAfterFullLineWraps()).IsTrue();

    [Test]
    public async Task CombiningMarkAfterLastColumn() => await Assert.That(TerminalCases.CombiningMarkAfterLastColumn()).IsTrue();

    [Test]
    public async Task BackspaceCancelsPendingWrap() => await Assert.That(TerminalCases.BackspaceCancelsPendingWrap()).IsTrue();

    [Test]
    public async Task TrueColorForeground() => await Assert.That(TerminalCases.TrueColorForeground()).IsTrue();

    [Test]
    public async Task ColonDelimitedTrueColor() => await Assert.That(TerminalCases.ColonDelimitedTrueColor()).IsTrue();

    [Test]
    public async Task AlternateScreen() => await Assert.That(TerminalCases.AlternateScreen()).IsTrue();

    [Test]
    public async Task AlternateScreenThroughResizeAndClone() => await Assert.That(TerminalCases.AlternateScreenThroughResizeAndClone()).IsTrue();

    [Test]
    public async Task StillScreenIsTheFrameAStillShows() => await Assert.That(TerminalCases.StillScreenIsTheFrameAStillShows()).IsTrue();

    [Test]
    public async Task FitFindsTheEdgesItFoundBefore() => await Assert.That(TerminalCases.FitFindsTheEdgesItFoundBefore()).IsTrue();

    [Test]
    public async Task CursorVisibility() => await Assert.That(TerminalCases.CursorVisibility()).IsTrue();

    [Test]
    public async Task SplitEscapeAcrossChunks() => await Assert.That(TerminalCases.SplitEscapeAcrossChunks()).IsTrue();

    [Test]
    public async Task SplitUtf8AcrossChunks() => await Assert.That(TerminalCases.SplitUtf8AcrossChunks()).IsTrue();

    [Test]
    public async Task Utf8ProcessMatchesString() => await Assert.That(TerminalCases.Utf8ProcessMatchesString()).IsTrue();

    [Test]
    public async Task CsiParameterWhitespace() => await Assert.That(TerminalCases.CsiParameterWhitespace()).IsTrue();

    [Test]
    public async Task InvalidUtf8Replacement() => await Assert.That(TerminalCases.InvalidUtf8Replacement()).IsTrue();

    [Test]
    public async Task InsertBlankCharacters() => await Assert.That(TerminalCases.InsertBlankCharacters()).IsTrue();

    [Test]
    public async Task ScrollRegion() => await Assert.That(TerminalCases.ScrollRegion()).IsTrue();

    [Test]
    public async Task ScrollRegionByCount() => await Assert.That(TerminalCases.ScrollRegionByCount()).IsTrue();

    [Test]
    public async Task InsertAndDeleteLines() => await Assert.That(TerminalCases.InsertAndDeleteLines()).IsTrue();

    [Test]
    public async Task SameTimeFramesKeepLastScreen() => await Assert.That(TerminalCases.SameTimeFramesKeepLastScreen()).IsTrue();

    [Test]
    public async Task SameTimeFramesWithBlankFinalScreen() => await Assert.That(TerminalCases.SameTimeFramesWithBlankFinalScreen()).IsTrue();

    [Test]
    public async Task NameCommentPrefixIgnoresTrailingAnsiControls() => await Assert.That(TerminalCases.NameCommentPrefixIgnoresTrailingAnsiControls()).IsTrue();

    [Test]
    public async Task NameCommentPrefixAfterAlternateScreen() => await Assert.That(TerminalCases.NameCommentPrefixAfterAlternateScreen()).IsTrue();

    [Test]
    public async Task AlternateScreenRestoreKeepsNextPromptAdjacent() => await Assert.That(TerminalCases.AlternateScreenRestoreKeepsNextPromptAdjacent()).IsTrue();

    [Test]
    public async Task VimRedrawAtScenarioHeight() => await Assert.That(TerminalCases.VimRedrawAtScenarioHeight()).IsTrue();

    [Test]
    public async Task SoftFontThroughG1AndShiftOut() => await Assert.That(TerminalCases.SoftFontThroughG1AndShiftOut()).IsTrue();

    [Test]
    public async Task SoftFontThroughG0WithIntermediate() => await Assert.That(TerminalCases.SoftFontThroughG0WithIntermediate()).IsTrue();

    [Test]
    public async Task DesignationWithIntermediatePrintsNothing() => await Assert.That(TerminalCases.DesignationWithIntermediatePrintsNothing()).IsTrue();

    [Test]
    public async Task LineDrawingDrawsBoxes() => await Assert.That(TerminalCases.LineDrawingDrawsBoxes()).IsTrue();

    [Test]
    public async Task LineDrawingSplitAcrossChunks() => await Assert.That(TerminalCases.LineDrawingSplitAcrossChunks()).IsTrue();

    [Test]
    public async Task LinesThroughAndOverText() => await Assert.That(TerminalCases.LinesThroughAndOverText()).IsTrue();

    [Test]
    public async Task ConcealedTextIsBlank() => await Assert.That(TerminalCases.ConcealedTextIsBlank()).IsTrue();

    [Test]
    public async Task StatusQueriesAreCalledWhereTheyAre() => await Assert.That(TerminalCases.StatusQueriesAreCalledWhereTheyAre()).IsTrue();

    [Test]
    public async Task SoftFontNamedZeroReplacesLineDrawing() => await Assert.That(TerminalCases.SoftFontNamedZeroReplacesLineDrawing()).IsTrue();

    [Test]
    public async Task SoftFontSplitAcrossChunks() => await Assert.That(TerminalCases.SoftFontSplitAcrossChunks()).IsTrue();

    [Test]
    public async Task SoftFontDesignatedBeforeLoad() => await Assert.That(TerminalCases.SoftFontDesignatedBeforeLoad()).IsTrue();

    [Test]
    public async Task UndefinedSoftFontCodeIsBlank() => await Assert.That(TerminalCases.UndefinedSoftFontCodeIsBlank()).IsTrue();

    [Test]
    public async Task SoftFontMatrixSizeFromData() => await Assert.That(TerminalCases.SoftFontMatrixSizeFromData()).IsTrue();

    [Test]
    public async Task SoftFontEraseControl() => await Assert.That(TerminalCases.SoftFontEraseControl()).IsTrue();

    [Test]
    public async Task OtherDcsStaySkipped() => await Assert.That(TerminalCases.OtherDcsStaySkipped()).IsTrue();

    [Test]
    public async Task SosPmApcStringsPrintNothing() => await Assert.That(TerminalCases.SosPmApcStringsPrintNothing()).IsTrue();

    [Test]
    public async Task SoftGlyphCellsDifferFromText() => await Assert.That(TerminalCases.SoftGlyphCellsDifferFromText()).IsTrue();

    [Test]
    public async Task SaveRestoreKeepsCharsets() => await Assert.That(TerminalCases.SaveRestoreKeepsCharsets()).IsTrue();

    [Test]
    public async Task ResetDropsSoftFonts() => await Assert.That(TerminalCases.ResetDropsSoftFonts()).IsTrue();

    [Test]
    public async Task SingleShiftMapsOneCharacter() => await Assert.That(TerminalCases.SingleShiftMapsOneCharacter()).IsTrue();

    [Test]
    public async Task CastCursorTrackerFollowsEvents() => await Assert.That(TerminalCases.CastCursorTrackerFollowsEvents()).IsTrue();

    [Test]
    public async Task OscFilterDropsTitlesAndPaths() => await Assert.That(TerminalCases.OscFilterDropsTitlesAndPaths()).IsTrue();

    [Test]
    public async Task OscFilterFollowsSequencesAcrossEvents() => await Assert.That(TerminalCases.OscFilterFollowsSequencesAcrossEvents()).IsTrue();

    [Test]
    public async Task OscFilterKeepsColorsAndOtherEscapes() => await Assert.That(TerminalCases.OscFilterKeepsColorsAndOtherEscapes()).IsTrue();

    [Test]
    public async Task OscFilterKeepsEventsWithoutOsc() => await Assert.That(TerminalCases.OscFilterKeepsEventsWithoutOsc()).IsTrue();

    [Test]
    public async Task TabMovesTheCursorOnly() => await Assert.That(TerminalCases.TabMovesTheCursorOnly()).IsTrue();

    [Test]
    public async Task UnterminatedStringEndsAtNextSequence() => await Assert.That(TerminalCases.UnterminatedStringEndsAtNextSequence()).IsTrue();

    [Test]
    public async Task EraseScrollbackChangesNothing() => await Assert.That(TerminalCases.EraseScrollbackChangesNothing()).IsTrue();

    [Test]
    public async Task SgrColonSubParameters() => await Assert.That(TerminalCases.SgrColonSubParameters()).IsTrue();

    [Test]
    public async Task MarkOutsideBmpJoinsPreviousCell() => await Assert.That(TerminalCases.MarkOutsideBmpJoinsPreviousCell()).IsTrue();

    [Test]
    public async Task WideCharacterHalvesSplit() => await Assert.That(TerminalCases.WideCharacterHalvesSplit()).IsTrue();

    [Test]
    public async Task EraseAndScrollFillWithBackgroundOnly() => await Assert.That(TerminalCases.EraseAndScrollFillWithBackgroundOnly()).IsTrue();

    [Test]
    public async Task Ansi256ColorsAboveSixteenAreTheSameInEveryTheme() => await Assert.That(TerminalCases.Ansi256ColorsAboveSixteenAreTheSameInEveryTheme()).IsTrue();
}

internal static class TerminalCases
{
    internal static bool Ansi256ColorsAboveSixteenAreTheSameInEveryTheme()
    {
        // 256-color text for 16-255 is made once for every parser, and 0-15 come from the theme: each theme gets its own
        // color 3, and both get the same cube and gray colors, with ';' and with ':'.
        var dark = DarkTheme();
        var gray = TerminalTheme.FromResolved(new ResolvedTheme("#000000", "#ffffff", string.Join(':', Enumerable.Range(0, 16).Select(static i => $"#{i * 16:X2}{i * 16:X2}{i * 16:X2}"))));
        static string[] Colors(TerminalTheme theme)
        {
            var buffer = new ScreenBuffer(10, 1, theme);
            new AnsiParser(buffer, theme).Process("\u001b[38;5;3mA\u001b[38;5;196mB\u001b[48;5;240mC\u001b[38;5;16mD\u001b[38:5:231mE");
            return [buffer.GetCell(0, 0).Foreground, buffer.GetCell(0, 1).Foreground, buffer.GetCell(0, 2).Background, buffer.GetCell(0, 3).Foreground, buffer.GetCell(0, 4).Foreground];
        }

        var first = Colors(dark);
        var second = Colors(gray);
        var again = Colors(dark);
        return first is [_, "#FF0000", "#585858", "#000000", "#FFFFFF"]
            && first[0] == dark.AnsiPalette[3]
            && second[0] == gray.AnsiPalette[3] && second[0] != first[0]
            && second.AsSpan(1).SequenceEqual(first.AsSpan(1))
            && again.AsSpan().SequenceEqual(first);
    }

    internal static bool TabMovesTheCursorOnly()
    {
        // A tab passes over the cells without writing them, stops at the last column, and leaves no background behind.
        var theme = DarkTheme();
        var over = new ScreenBuffer(20, 2, theme);
        new AnsiParser(over, theme).Process("abcdefghij\r\u001b[1Cx\ty");
        var edge = new ScreenBuffer(20, 2, theme);
        new AnsiParser(edge, theme).Process("0123456789abcdefg\tZ");
        var colored = new ScreenBuffer(20, 2, theme);
        new AnsiParser(colored, theme).Process("\u001b[41mA\tB");

        return RowText(over, 0) == "axcdefghyj"
            && RowText(edge, 0) == "0123456789abcdefg  Z" && RowText(edge, 1) == "" && edge.CursorRow == 0
            && colored.GetCell(0, 1).Background == colored.DefaultStyle.Background
            && colored.GetCell(0, 8).Text == "B" && colored.GetCell(0, 8).Background == theme.AnsiPalette[1];
    }

    internal static bool UnterminatedStringEndsAtNextSequence()
    {
        // An OSC or DCS without BEL or ST ends at the next ESC, CAN, or SUB, as in a terminal: the output after it
        // shows, in the next chunk too. A soft font cut off that way does not load.
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(20, 6, theme);
        var parser = new AnsiParser(buffer, theme);
        parser.Process("before\r\n\u001b]0;title\u001b[1mafter\u001b[0m\r\n");
        parser.Process("more\r\n\u001b]0;t\u0018can\r\n\u001b]0;t\u001asub\r\n");
        parser.Process(Decdld("1;1;0;5;0;2;6;0", "@", Diagonal())[..^2] + "\u001b(@!");

        return RowText(buffer, 0) == "before"
            && RowText(buffer, 1) == "after" && buffer.GetCell(1, 0).Bold
            && RowText(buffer, 2) == "more"
            && RowText(buffer, 3) == "can"
            && RowText(buffer, 4) == "sub"
            && buffer.GetCell(5, 0) is { Text: "!", Glyph: null };
    }

    internal static bool EraseScrollbackChangesNothing()
    {
        // ED 3 erases the scrollback, which scenetake does not keep. An unknown ED or EL mode changes nothing either.
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(10, 3, theme);
        new AnsiParser(buffer, theme).Process("line1\r\nline2\r\nline3\u001b[2;1H\u001b[3J\u001b[9J\u001b[9K");

        return RowText(buffer, 0) == "line1" && RowText(buffer, 1) == "line2" && RowText(buffer, 2) == "line3";
    }

    internal static bool SgrColonSubParameters()
    {
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(10, 2, theme);
        var parser = new AnsiParser(buffer, theme);
        // 4:0 ends the underline, 4:3 is a curly one, and 58 with its color draws nothing in either form.
        parser.Process("\u001b[1;4:0mA\u001b[0m\u001b[4:3mB\u001b[0m\u001b[4;58;2;255;0;0mC\u001b[0m\u001b[58:2::255:0:0;1mD\u001b[0m");
        // A color space before r, empty or not, and 58;5;n read as one code.
        parser.Process("\u001b[38:2:0:255:128:0mE\u001b[0m\u001b[48:2::0:0:255mF\u001b[0m\u001b[4;58;5;196mG\u001b[0m\u001b[38:5:1mH");
        var plain = buffer.DefaultStyle;

        return buffer.GetCell(0, 0) is { Text: "A", Bold: true, Decoration: TextDecoration.None }
            && buffer.GetCell(0, 1) is { Text: "B", Decoration: TextDecoration.Underline, Italic: false }
            && buffer.GetCell(0, 2).ToStyle() == plain.With(TextDecoration.Underline, true)
            && buffer.GetCell(0, 3).ToStyle() == plain with { Bold = true }
            && buffer.GetCell(0, 4).Foreground == "#FF8000"
            && buffer.GetCell(0, 5).ToStyle() == plain with { Background = "#0000FF" }
            && buffer.GetCell(0, 6).ToStyle() == plain.With(TextDecoration.Underline, true)
            && buffer.GetCell(0, 7).ToStyle() == plain with { Foreground = theme.AnsiPalette[1] };
    }

    internal static bool LinesThroughAndOverText()
    {
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(20, 2, theme);
        var parser = new AnsiParser(buffer, theme);
        // Each line starts and ends on its own: 29 leaves the underline, 24 the strike, and 0 ends all of them.
        parser.Process("\u001b[9mA\u001b[4mB\u001b[29mC\u001b[24mD\u001b[53mE\u001b[9mF\u001b[55mG\u001b[0mH");
        // 21 is a double underline, and ends with 24 as any other does.
        parser.Process("\u001b[1;21mI\u001b[24mJ\u001b[0;4;9;53mK");
        var expected = new[]
        {
            TextDecoration.Strike, TextDecoration.Strike | TextDecoration.Underline, TextDecoration.Underline, TextDecoration.None,
            TextDecoration.Overline, TextDecoration.Overline | TextDecoration.Strike, TextDecoration.Strike, TextDecoration.None,
            TextDecoration.Underline, TextDecoration.None, TextDecoration.Underline | TextDecoration.Strike | TextDecoration.Overline,
        };
        for (var col = 0; col < expected.Length; col++)
        {
            if (buffer.GetCell(0, col).Decoration != expected[col])
            {
                Console.Error.WriteLine($"  cell {col} ({buffer.GetCell(0, col).Text}): {buffer.GetCell(0, col).Decoration}, not {expected[col]}");
                return false;
            }
        }

        // A change of the line alone is another row to the renderers.
        var plain = new ScreenBuffer(20, 2, theme);
        new AnsiParser(plain, theme).Process("AB");
        var struck = new ScreenBuffer(20, 2, theme);
        new AnsiParser(struck, theme).Process("A\u001b[9mB\u001b[0m");
        return buffer.GetCell(0, 8).Bold
            && !plain.RowEquals(struck, 0) && plain.RowHash(0) != struck.RowHash(0)
            && plain.ComputeCanvasSignature(20, 2) != struck.ComputeCanvasSignature(20, 2);
    }

    internal static bool ConcealedTextIsBlank()
    {
        // SGR 8 hides text, and the cells keep their place and background: two for a wide character, none for a mark.
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(20, 2, theme);
        var parser = new AnsiParser(buffer, theme);
        parser.Process("\u001b[41;4;8mab日e\u0301\u001b[28mc\u001b[8md\u001b[0me\u001b[8m\u2764\ufe0f\u001b[28mX");
        var occupied = new ScreenBuffer(10, 2, theme);
        // The concealed B occupies column 2 when the selector tries to widen the preceding glyph.
        new AnsiParser(occupied, theme).Process("A\u001b[8mB\u001b[28m\u001b[2G\ufe0fX");
        var soft = new ScreenBuffer(10, 2, theme);
        var softParser = new AnsiParser(soft, theme);
        var concealedGlyph = "\u001b[8m\u001b( @!\u001b(B\u001b[28m";
        softParser.Process(Decdld("1;1;0;5;0;2;6;0", " @", Diagonal()) + $"A{concealedGlyph}\u001b[2G\ufe0fX\r\n{concealedGlyph}\ufe0fX");
        var plain = buffer.DefaultStyle;
        var red = plain with { Background = theme.AnsiPalette[1] };
        return buffer.GetCell(0, 1).Text == " "
            && buffer.GetCell(0, 0).ToStyle() == red
            && buffer.GetCell(0, 2) is { Text: " ", IsWide: true } && buffer.GetCell(0, 3).IsWideContinuation
            && buffer.GetCell(0, 4).Text == " "
            && buffer.GetCell(0, 5) is { Text: "c", Decoration: TextDecoration.Underline }
            && buffer.GetCell(0, 6).Text == " "
            && buffer.GetCell(0, 7).ToStyle() == plain
            && buffer.GetCell(0, 8) is { Text: " ", IsWide: true } && buffer.GetCell(0, 9).IsWideContinuation
            && buffer.GetCell(0, 10).Text == "X"
            && !occupied.GetCell(0, 0).IsWide && occupied.GetCell(0, 1).Text == "X"
            && !soft.GetCell(0, 0).IsWide && soft.GetCell(0, 1).Text == "X"
            && soft.GetCell(1, 0) is { Text: " ", Glyph: null, IsWide: false } && soft.GetCell(1, 1).Text == "X";
    }

    internal static bool MarkOutsideBmpJoinsPreviousCell()
    {
        // An ideographic variation selector (U+E0100) after a kanji takes no cell, so the next character keeps its place.
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(10, 2, theme);
        new AnsiParser(buffer, theme).Process("葛\U000E0100飾|");

        return buffer.GetCell(0, 0) is { Text: "葛\U000E0100", IsWide: true }
            && buffer.GetCell(0, 2).Text == "飾"
            && buffer.GetCell(0, 4).Text == "|"
            && buffer.CursorCol == 5;
    }

    internal static bool WideCharacterHalvesSplit()
    {
        // A change that reaches one cell of a wide character blanks both, keeping its colors, as a terminal does.
        static ScreenBuffer After(string text)
        {
            var theme = DarkTheme();
            var buffer = new ScreenBuffer(6, 1, theme);
            new AnsiParser(buffer, theme).Process(text);
            return buffer;
        }

        static bool Plain(ScreenCell cell, string text) => cell.Text == text && !cell.IsWide && !cell.IsWideContinuation;
        static bool Wide(ScreenBuffer buffer, int col, string text) =>
            buffer.GetCell(0, col) is { IsWide: true } left && left.Text == text && buffer.GetCell(0, col + 1).IsWideContinuation;

        var rightHalf = After("あいう\u001b[1;2HA");
        var leftHalf = After("あい\u001b[1;1HB");
        var wideOver = After("aあ\u001b[1;1Hい");
        var eraseLine = After("あい\u001b[1;2H\u001b[K");
        var eraseChars = After("あい\u001b[1;3H\u001b[1X");
        var delete = After("あいう\u001b[1;2H\u001b[1P");
        var insert = After("あいう\u001b[1;2H\u001b[1@");
        var colored = After("\u001b[44mあ\u001b[0m\u001b[1;2HC");

        return Plain(rightHalf.GetCell(0, 0), " ") && Plain(rightHalf.GetCell(0, 1), "A") && Wide(rightHalf, 2, "い")
            && Plain(leftHalf.GetCell(0, 0), "B") && Plain(leftHalf.GetCell(0, 1), " ") && Wide(leftHalf, 2, "い")
            && Wide(wideOver, 0, "い") && Plain(wideOver.GetCell(0, 2), " ")
            && RowText(eraseLine, 0) == "" && Plain(eraseLine.GetCell(0, 0), " ")
            && Wide(eraseChars, 0, "あ") && Plain(eraseChars.GetCell(0, 2), " ") && Plain(eraseChars.GetCell(0, 3), " ")
            && Plain(delete.GetCell(0, 0), " ") && Wide(delete, 1, "い") && Wide(delete, 3, "う")
            && Plain(insert.GetCell(0, 0), " ") && Plain(insert.GetCell(0, 1), " ") && Plain(insert.GetCell(0, 2), " ")
            && Wide(insert, 3, "い") && Plain(insert.GetCell(0, 5), " ")
            && Plain(colored.GetCell(0, 0), " ") && colored.GetCell(0, 0).Background == DarkTheme().AnsiPalette[4];
    }

    internal static bool EraseAndScrollFillWithBackgroundOnly()
    {
        // Erases and the lines a scroll brings in take the current background color and nothing else, as with bce.
        var theme = DarkTheme();
        var blue = theme.AnsiPalette[4];
        var erase = new ScreenBuffer(6, 2, theme);
        new AnsiParser(erase, theme).Process("\u001b[31;44;1;4;7mX\u001b[K");
        var scroll = new ScreenBuffer(6, 2, theme);
        var scrollParser = new AnsiParser(scroll, theme);
        scrollParser.Process("\u001b[44ma\r\nb\r\nc");
        var blueRow = scroll.GetCell(1, 3);
        scrollParser.Process("\u001b[0m\r\nd");
        var reset = new ScreenBuffer(6, 2, theme);
        new AnsiParser(reset, theme).Process("\u001b[44m\u001bc\u001b[K");

        return erase.GetCell(0, 1).ToStyle() == erase.DefaultStyle with { Background = blue }
            && blueRow.ToStyle() == scroll.DefaultStyle with { Background = blue }
            && scroll.GetCell(0, 3).ToStyle() == scroll.DefaultStyle with { Background = blue }
            && scroll.GetCell(1, 3).ToStyle() == scroll.DefaultStyle
            && reset.GetCell(0, 0).ToStyle() == reset.DefaultStyle && reset.IsRowBlank(0);
    }

    internal static bool CastCursorTrackerFollowsEvents()
    {
        // A Windows PTY step starts ConPTY at the cursor this reports, so it must match what a player shows:
        // a 1-based row and column, wrapped lines, scrolling at the bottom, UTF-8 events from earlier PTY
        // steps, and only the events added since the last call.
        var tracker = new CastCursorTracker(10, 4);
        var events = new List<CastEvent> { CastEvent.Output(0, "$ ls\r\n") };
        var afterTyping = tracker.Advance(events);
        events.Add(CastEvent.Output(0.1, "0123456789ab"));
        var afterWrap = tracker.Advance(events);
        events.Add(CastEvent.Marker(0.2, "name"));
        events.Add(CastEvent.OutputUtf8(0.3, Encoding.UTF8.GetBytes("\r\n1\r\n2\r\n3\r\n")));
        var afterScroll = tracker.Advance(events);
        var again = tracker.Advance(events);
        return afterTyping == (2, 1) && afterWrap == (3, 3) && afterScroll == (4, 1) && again == (4, 1);
    }


    internal static TerminalTheme DarkTheme() =>
        TerminalTheme.FromResolved(new ResolvedTheme(
            "#d0d0d0",
            "#282c34",
            "#151515:#ac4142:#7e8e50:#e5b567:#6c99bb:#9f4e85:#7dd6cf:#d0d0d0:#505050:#ac4142:#7e8e50:#e5b567:#6c99bb:#9f4e85:#7dd6cf:#f5f5f5"));

    internal static void Feed(AnsiParser parser, params string[] chunks)
    {
        foreach (var chunk in chunks)
            parser.Process(chunk);
    }

    internal static bool SgrColorAndReset()
    {
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(8, 2, theme);
        var parser = new AnsiParser(buffer, theme);
        parser.Process("\u001b[31mA\u001b[0mB");

        return buffer.GetCell(0, 0).Text == "A"
            && buffer.GetCell(0, 0).Foreground == theme.AnsiPalette[1]
            && buffer.GetCell(0, 1).Text == "B"
            && buffer.GetCell(0, 1).Foreground == theme.Foreground;
    }

    internal static bool MoveCursorAndOverwrite()
    {
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(8, 2, theme);
        var parser = new AnsiParser(buffer, theme);
        parser.Process("ABC\u001b[1D!");

        return buffer.GetCell(0, 0).Text == "A"
            && buffer.GetCell(0, 1).Text == "B"
            && buffer.GetCell(0, 2).Text == "!";
    }

    internal static bool CjkWideCharacter()
    {
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(8, 2, theme);
        var parser = new AnsiParser(buffer, theme);
        parser.Process("\u4e2d");

        return buffer.GetCell(0, 0).Text == "\u4e2d"
            && buffer.GetCell(0, 0).IsWide
            && buffer.GetCell(0, 1).IsWideContinuation
            && buffer.CursorCol == 2;
    }

    internal static bool WidthsFollowUnicode()
    {
        // East_Asian_Width W and F in Unicode 15.1 are two cells, everything else one: emoji that are emoji by default,
        // and not those that are text by default.
        int[] wide =
        [
            0x1100, 0x115F, 0x231A, 0x231B, 0x2329, 0x26A1, 0x2728, 0x2B50, 0x2B55, 0x3000, 0x4E00, 0xAC00, 0xFF01, 0xFFE6,
            0x17000, 0x1B000, 0x1F004, 0x1F18E, 0x1F600, 0x1F680, 0x1F7E0, 0x1F7F0, 0x1F90C, 0x1FA70, 0x1FAE0, 0x1FAF8,
            0x20000, 0x3FFFD,
        ];
        int[] narrow =
        [
            'a', 0xE9, 0x10FF, 0x1160, 0x2319, 0x231C, 0x2611, 0x26A0, 0x2764, 0x303F, 0x3248, 0x4DC0, 0xFF61, 0x1F321,
            0x1F5A5, 0x1F6E0, 0x1F6C6, 0x1F7EC, 0x1F90B, 0x1F93B, 0x1F946, 0x1FA7D, 0x1FAF9, 0x3FFFE,
        ];
        var ok = wide.All(ScreenBuffer.IsWideCodePoint) && !narrow.Any(ScreenBuffer.IsWideCodePoint);

        // The binary search finds both ends of every range, and nothing just outside one.
        var ranges = ScreenBuffer.WideRanges.ToArray();
        for (var i = 0; i < ranges.Length; i += 2)
        {
            ok &= ranges[i] <= ranges[i + 1] && (i == 0 || ranges[i] > ranges[i - 1] + 1)
                && ScreenBuffer.IsWideCodePoint(ranges[i]) && ScreenBuffer.IsWideCodePoint(ranges[i + 1])
                && !ScreenBuffer.IsWideCodePoint(ranges[i] - 1) && !ScreenBuffer.IsWideCodePoint(ranges[i + 1] + 1);
        }

        return ok;
    }

    internal static bool TextAfterAnEmojiLandsWhereConPtyPutsIt()
    {
        // What Windows 11's ConPTY sent for a line that writes three of a character and then Z at column 8: it counts
        // ⚡ and ⌚ as two cells, 🌡, ☑, ䷀, and 🖥 as one, and 🌡 with U+FE0F as two (recorded 2026-12-03).
        string[] lines =
        [
            "a⚡⚡⚡Z", "e⌚⌚⌚Z", "b🌡🌡🌡\e[3CZ", "c☑☑☑\e[3CZ", "d䷀䷀䷀\e[3CZ", "f🖥🖥🖥   Z", "a🌡️🌡️🌡️Z",
        ];
        var theme = DarkTheme();
        foreach (var line in lines)
        {
            var buffer = new ScreenBuffer(20, 2, theme);
            new AnsiParser(buffer, theme).Process(line);
            if (buffer.GetCell(0, 7).Text != "Z")
            {
                Console.Error.WriteLine($"Z is not at column 8 after {line}");
                return false;
            }
        }

        return true;
    }

    internal static bool NonBmpAfterFullLineWraps()
    {
        // A full line leaves the cursor on its last column. The next character starts the next line and keeps the
        // last one: an emoji (wide) and a math letter (narrow) are both outside the BMP, as Nerd Font icons are.
        var theme = DarkTheme();
        var wide = new ScreenBuffer(4, 3, theme);
        new AnsiParser(wide, theme).Process("abcd\U0001F600x");
        var narrow = new ScreenBuffer(4, 3, theme);
        new AnsiParser(narrow, theme).Process("abcd\U0001D400x");

        return wide.GetCell(0, 3).Text == "d"
            && wide.GetCell(1, 0).Text == "\U0001F600" && wide.GetCell(1, 0).IsWide
            && wide.GetCell(1, 2).Text == "x" && wide.CursorRow == 1
            && narrow.GetCell(0, 3).Text == "d"
            && narrow.GetCell(1, 0).Text == "\U0001D400"
            && narrow.GetCell(1, 1).Text == "x" && narrow.CursorRow == 1;
    }

    internal static bool CombiningMarkAfterLastColumn()
    {
        // e + U+0301, as macOS writes file names, that ends at the margin: the accent goes on the e in the last column.
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(4, 2, theme);
        new AnsiParser(buffer, theme).Process("abcé");

        return buffer.GetCell(0, 2).Text == "c"
            && buffer.GetCell(0, 3).Text == "é"
            && buffer.CursorRow == 0;
    }

    internal static bool BackspaceCancelsPendingWrap()
    {
        // After a write to the last column, BS moves back one and the next character overwrites there.
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(4, 2, theme);
        new AnsiParser(buffer, theme).Process("abcd\bX");

        return buffer.GetCell(0, 0).Text == "a"
            && buffer.GetCell(0, 2).Text == "X"
            && buffer.GetCell(0, 3).Text == "d"
            && buffer.GetCell(1, 0).Text == " "
            && buffer.CursorRow == 0 && buffer.CursorCol == 3;
    }

    internal static bool TrueColorForeground()
    {
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(8, 2, theme);
        var parser = new AnsiParser(buffer, theme);
        parser.Process("\u001b[38;2;255;128;0mA\u001b[0m");

        return buffer.GetCell(0, 0).Text == "A"
            && string.Equals(buffer.GetCell(0, 0).Foreground, "#FF8000", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool ColonDelimitedTrueColor()
    {
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(8, 2, theme);
        var parser = new AnsiParser(buffer, theme);
        parser.Process("\u001b[38:2:255:128:0mA\u001b[0m");

        return buffer.GetCell(0, 0).Text == "A"
            && string.Equals(buffer.GetCell(0, 0).Foreground, "#FF8000", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool AlternateScreen()
    {
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(8, 4, theme);
        var parser = new AnsiParser(buffer, theme);
        parser.Process("MAIN\u001b[?1049hALT\u001b[?1049l");

        return buffer.GetCell(0, 0).Text == "M"
            && buffer.GetCell(0, 1).Text == "A"
            && buffer.GetCell(0, 2).Text == "I"
            && buffer.GetCell(0, 3).Text == "N";
    }

    // Recordings for the still and fit checks: typing, a full-screen program, frames that each redraw the whole screen
    // (where a still keeps copies), a final screen that a restore leaves blank, times that fall, markers, and a resize.
    private static List<(string Name, IReadOnlyList<CastEvent> Events, int Width, int Height)> ReplayCases()
    {
        var cases = new List<(string, IReadOnlyList<CastEvent>, int, int)>();
        foreach (var path in new[] { "samples/pty.cast", "samples/showcase/vim.cast", "samples/demo.cast" })
        {
            var recording = CastReader.Read(TestEnv.RepoPath(path));
            cases.Add((path, recording.Events, recording.Width, recording.Height));
        }

        var frames = new List<CastEvent> { CastEvent.Output(0.1, "$ ") };
        for (var frame = 0; frame < 30; frame++)
        {
            var screen = new System.Text.StringBuilder("\u001b[H");
            for (var row = 0; row < 4; row++)
                screen.Append($"\u001b[3{(frame + row) % 7 + 1}m{new string((char)('a' + (frame + row) % 26), 20)}\r\n");
            frames.Add(CastEvent.Output(0.2 + frame * 0.1, screen.ToString()));
            frames.Add(CastEvent.Output(0.2 + frame * 0.1, $"\u001b[{frame % 4 + 1};1H"));
        }

        frames.Add(CastEvent.Output(3.5, "\u001b[0m"));
        cases.Add(("redrawn frames", frames, 20, 6));

        cases.Add(("blank at the end", new List<CastEvent>
        {
            CastEvent.Output(0.5, "$ hello\r\n$ "),
            CastEvent.Output(1.0, "\u001b[?1049h\u001b[H\u001b[2J"),
            CastEvent.Output(1.2, "\u001b[3;5HTUI"),
            CastEvent.Output(1.6, "\u001b[2J\u001b[?1049l\u001b[2J\u001b[H"),
        }, 20, 6));

        cases.Add(("falling times", new List<CastEvent>
        {
            CastEvent.Output(0.5, "one "),
            CastEvent.Output(0.3, "two "),
            CastEvent.Marker(0.4, "m"),
            CastEvent.Output(0.8, "three\r\n"),
            CastEvent.Output(0.6, "four"),
            CastEvent.Resize(0.9, 12, 4),
            CastEvent.Output(1.0, "five"),
        }, 20, 6));
        return cases;
    }

    private static bool SameScreen(ScreenBuffer? actual, ScreenBuffer? expected)
    {
        if (actual is null || expected is null)
            return actual is null && expected is null;
        if (actual.Width != expected.Width || actual.Height != expected.Height || actual.CursorVisible != expected.CursorVisible
            || actual.CursorRow != expected.CursorRow || actual.CursorCol != expected.CursorCol)
            return false;
        for (var row = 0; row < actual.Height; row++)
        {
            if (!actual.RowEquals(expected, row))
                return false;
        }

        return true;
    }

    internal static bool StillScreenIsTheFrameAStillShows()
    {
        // A still's screen comes from one replay that keeps copies, or from a replay up to its frame. Every way must give
        // the frame that SelectStill picks from BuildFrames, as ReplayStill draws it.
        var theme = DarkTheme();
        foreach (var (name, events, width, height) in ReplayCases())
        {
            var (canvasWidth, canvasHeight) = TerminalReplay.ResolveCanvasSize(width, height, events);
            var times = new List<double> { -1, 0, double.PositiveInfinity };
            foreach (var ev in events)
                times.AddRange([ev.Time, ev.Time + 0.0005, ev.Time + 0.05]);

            foreach (var canvas in new[] { CanvasWindow.Whole(canvasWidth, canvasHeight), new CanvasWindow(1, 1, canvasWidth - 2, canvasHeight - 2) })
            {
                foreach (var at in times)
                {
                    var expected = TerminalReplay.SelectStill(TerminalReplay.BuildFrames(events, width, height, canvas, theme, lastOfSameTime: true), at) is { } frame
                        ? TerminalReplay.ReplayStill(events, width, height, canvas, theme, frame)
                        : null;
                    if (!SameScreen(TerminalReplay.StillScreen(events, width, height, canvas, theme, at), expected))
                    {
                        Console.Error.WriteLine($"  {name}: the still at {at} on {canvas.Left},{canvas.Top},{canvas.Width}x{canvas.Height} differs");
                        return false;
                    }
                }
            }
        }

        return true;
    }

    internal static bool FitFindsTheEdgesItFoundBefore()
    {
        // The fit pass looks at the screen after each run of events that share a time, without the hash that skipped a
        // screen seen before. It must find the edges that the pass over the frames found.
        var theme = DarkTheme();
        foreach (var (name, events, width, height) in ReplayCases())
        {
            foreach (var fit in new[] { FitMode.Height, FitMode.Width, FitMode.Both })
            {
                foreach (var crop in new[] { new CropSpec(0, 0, 0, 0), new CropSpec(1, 0, 2, 1) })
                {
                    var (canvasWidth, canvasHeight) = TerminalReplay.ResolveCanvasSize(width, height, events);
                    var cropped = new CanvasWindow(crop.Left, crop.Top, canvasWidth - crop.Left - crop.Right, canvasHeight - crop.Top - crop.Bottom);
                    var rows = 0;
                    var cols = 0;
                    foreach (var capture in TerminalReplay.EnumerateCaptures(events, width, height, CanvasWindow.Whole(canvasWidth, canvasHeight), theme, lastOfSameTime: true))
                    {
                        var (captureRows, captureCols) = capture.View.ContentExtent(cropped);
                        rows = Math.Max(rows, captureRows);
                        cols = Math.Max(cols, captureCols);
                    }

                    var expectedWidth = fit is FitMode.Width or FitMode.Both ? Math.Max(1, cols) : cropped.Width;
                    var expectedHeight = fit is FitMode.Height or FitMode.Both ? Math.Max(1, rows) : cropped.Height;
                    var actual = TerminalReplay.ResolveCanvas(events, width, height, crop, fit, theme);
                    if (actual.Left != cropped.Left || actual.Top != cropped.Top || actual.Width != expectedWidth || actual.Height != expectedHeight)
                    {
                        Console.Error.WriteLine($"  {name}, fit {fit}: {actual.Width}x{actual.Height}, the frames give {expectedWidth}x{expectedHeight}");
                        return false;
                    }
                }
            }
        }

        return true;
    }

    internal static bool AlternateScreenThroughResizeAndClone()
    {
        // The alternate screen's cells exist only while the program is on it: a resize and a copy made there keep
        // them, and a resize made after leaving it does not bring them back.
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(8, 4, theme);
        var parser = new AnsiParser(buffer, theme);
        parser.Process("MAIN\u001b[?1049hALT");
        buffer.Resize(6, 3);
        var copyOnAlt = buffer.Clone();
        var ok = buffer.GetCell(0, 0).Text == "A" && copyOnAlt.GetCell(0, 2).Text == "T";
        parser.Process("\u001b[?1049l");
        ok &= buffer.GetCell(0, 0).Text == "M" && buffer.GetCell(0, 3).Text == "N" && copyOnAlt.GetCell(0, 0).Text == "A";
        buffer.Resize(7, 3);
        var copyOnMain = buffer.Clone();
        parser.Process("\u001b[?1049h");
        ok &= buffer.IsRowBlank(0) && copyOnMain.GetCell(0, 0).Text == "M";
        parser.Process("\u001b[?1049l");
        return ok && buffer.GetCell(0, 0).Text == "M";
    }

    internal static bool CursorVisibility()
    {
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(8, 2, theme);
        var parser = new AnsiParser(buffer, theme);
        parser.Process("\u001b[?25l");

        return !buffer.CursorVisible;
    }

    internal static bool SplitEscapeAcrossChunks()
    {
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(12, 2, theme);
        var parser = new AnsiParser(buffer, theme);
        Feed(parser, "\u001b[", "31mA\u001b[", "0mB");

        return buffer.GetCell(0, 0).Text == "A"
            && buffer.GetCell(0, 1).Text == "B";
    }

    internal static void FeedUtf8(AnsiParser parser, byte[][] chunks)
    {
        foreach (var chunk in chunks)
            parser.ProcessUtf8(chunk);
    }

    internal static bool SplitUtf8AcrossChunks()
    {
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(8, 2, theme);
        var parser = new AnsiParser(buffer, theme);
        var utf8 = "\u4e2d"u8.ToArray();
        FeedUtf8(parser, [utf8[..2], utf8[2..]]);

        return buffer.GetCell(0, 0).Text == "\u4e2d"
            && buffer.GetCell(0, 0).IsWide
            && buffer.GetCell(0, 1).IsWideContinuation
            && buffer.CursorCol == 2;
    }

    internal static bool Utf8ProcessMatchesString()
    {
        var theme = DarkTheme();
        var stringBuffer = new ScreenBuffer(12, 2, theme);
        var utf8Buffer = new ScreenBuffer(12, 2, theme);
        var stringParser = new AnsiParser(stringBuffer, theme);
        var utf8Parser = new AnsiParser(utf8Buffer, theme);
        const string text = "\u001b[31mA\u001b[0mB\u4e2d";
        stringParser.Process(text);
        utf8Parser.ProcessUtf8(Encoding.UTF8.GetBytes(text));

        for (var col = 0; col < 4; col++)
        {
            if (stringBuffer.GetCell(0, col).Text != utf8Buffer.GetCell(0, col).Text)
                return false;
            if (stringBuffer.GetCell(0, col).Foreground != utf8Buffer.GetCell(0, col).Foreground)
                return false;
        }

        return stringBuffer.CursorCol == utf8Buffer.CursorCol;
    }

    internal static bool CsiParameterWhitespace()
    {
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(8, 2, theme);
        var parser = new AnsiParser(buffer, theme);
        parser.Process("\u001b[ 31mA\u001b[0m");

        return buffer.GetCell(0, 0).Text == "A"
            && buffer.GetCell(0, 0).Foreground == theme.AnsiPalette[1];
    }

    internal static bool InvalidUtf8Replacement()
    {
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(8, 2, theme);
        var parser = new AnsiParser(buffer, theme);
        parser.ProcessUtf8([0xFF]);

        return buffer.GetCell(0, 0).Text == "\uFFFD";
    }

    internal static bool InsertBlankCharacters()
    {
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(6, 2, theme);
        var parser = new AnsiParser(buffer, theme);
        parser.Process("ABCD\u001b[2G\u001b[2@Z");

        return buffer.GetCell(0, 0).Text == "A"
            && buffer.GetCell(0, 1).Text == "Z"
            && buffer.GetCell(0, 3).Text == "B";
    }

    internal static bool ScrollRegion()
    {
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(5, 4, theme);
        var parser = new AnsiParser(buffer, theme);
        parser.Process("\u001b[1;1HAAAAA\u001b[2;1HBBBBB\u001b[3;1HCCCCC\u001b[4;1HDDDDD");
        parser.Process("\u001b[2;3r\u001b[3;1H\n");

        return buffer.GetCell(0, 0).Text == "A"
            && buffer.GetCell(1, 0).Text == "C"
            && buffer.GetCell(2, 0).Text == " "
            && buffer.GetCell(3, 0).Text == "D";
    }

    /// <summary>Rows A–E with a red C, scroll region rows 2–4, after <paramref name="sequence"/>: the first letter of each row.</summary>
    internal static (string Rows, bool RedMoved) ScrollRegionAfter(string sequence, int redRow)
    {
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(3, 5, theme);
        var parser = new AnsiParser(buffer, theme);
        parser.Process("\u001b[1;1HAAA\u001b[2;1HBBB\u001b[3;1H\u001b[31mCCC\u001b[m\u001b[4;1HDDD\u001b[5;1HEEE\u001b[2;4r");
        parser.Process(sequence);
        var rows = string.Concat(Enumerable.Range(0, buffer.Height).Select(row => buffer.GetCell(row, 0).Text == " " ? "." : buffer.GetCell(row, 0).Text));
        var red = redRow < 0 || (buffer.GetCell(redRow, 2).Text == "C" && buffer.GetCell(redRow, 2).Foreground == theme.AnsiPalette[1]);
        return (rows, red);
    }

    internal static bool ScrollRegionByCount()
    {
        // Whole rows move together, styles included; rows outside the region stay.
        return ScrollRegionAfter("\u001b[2S", redRow: -1) == ("AD..E", true)
            && ScrollRegionAfter("\u001b[1S", redRow: 1) == ("ACD.E", true)
            && ScrollRegionAfter("\u001b[2T", redRow: -1) == ("A..BE", true)
            && ScrollRegionAfter("\u001b[1T", redRow: 3) == ("A.BCE", true)
            && ScrollRegionAfter("\u001b[9S", redRow: -1) == ("A...E", true)
            && ScrollRegionAfter("\u001b[9T", redRow: -1) == ("A...E", true)
            && ScrollRegionAfter("\u001b[4;1H\n", redRow: 1) == ("ACD.E", true);
    }

    internal static bool InsertAndDeleteLines()
    {
        // Lines move from the cursor row to the bottom of the scroll region; outside it nothing happens.
        return ScrollRegionAfter("\u001b[3;1H\u001b[L", redRow: 3) == ("AB.CE", true)
            && ScrollRegionAfter("\u001b[2;1H\u001b[2M", redRow: -1) == ("AD..E", true)
            && ScrollRegionAfter("\u001b[3;1H\u001b[9M", redRow: -1) == ("AB..E", true)
            && ScrollRegionAfter("\u001b[2;1H\u001b[2L", redRow: -1) == ("A..BE", true)
            && ScrollRegionAfter("\u001b[5;1H\u001b[M", redRow: 2) == ("ABCDE", true);
    }

    internal static List<CastEvent> OutputEvents(params (double Time, string Data)[] events) =>
        events.Select(e => e.Data.StartsWith('#') ? CastEvent.Marker(e.Time, e.Data) : CastEvent.Output(e.Time, e.Data)).ToList();

    internal static bool SameTimeFramesKeepLastScreen()
    {
        // Writes within one millisecond: only the screen after the last of them is kept, at the event
        // that wrote it. A marker between same-time writes does not split them. The cursor hidden and
        // shown again at 1.0 leaves the screen as it was, so that time adds no frame.
        var theme = DarkTheme();
        var events = OutputEvents(
            (0.5, "a"), (0.5, "#mark"), (0.5, "b"), (0.5, "c"),
            (1.0, "\u001b[?25l"), (1.0, "\u001b[?25h"),
            (1.5, "d"), (2.0, "e"), (2.0, "#end"));
        var all = TerminalReplay.BuildFrames(events, 8, 2, CanvasWindow.Whole(8, 2), theme);
        var last = TerminalReplay.BuildFrames(events, 8, 2, CanvasWindow.Whole(8, 2), theme, lastOfSameTime: true);

        // What a caller that keeps the last of frames sharing a time sees, without repeats of an unchanged screen.
        var kept = all.Where((f, i) => i + 1 == all.Count || all[i + 1].Time != f.Time).ToList();
        kept = kept.Where((f, i) => i == 0 || kept[i - 1].Signature != f.Signature).ToList();
        return all.Count == 7
            && last.Select(f => (f.Time, f.Signature)).SequenceEqual(kept.Select(f => (f.Time, f.Signature)))
            && last.Select(f => f.EventIndex).SequenceEqual([3, 6, 7]);
    }

    internal static bool SameTimeFramesWithBlankFinalScreen()
    {
        // A blank final screen after leaving the alternate screen is trimmed, which needs every frame:
        // both modes return the same list.
        var theme = DarkTheme();
        var events = OutputEvents(
            (0.0, "\u001b[?1049h"), (0.5, "x"), (0.5, "y"), (1.0, "\u001b[2J"), (1.0, "\u001b[?1049l"));
        var all = TerminalReplay.BuildFrames(events, 8, 2, CanvasWindow.Whole(8, 2), theme);
        var last = TerminalReplay.BuildFrames(events, 8, 2, CanvasWindow.Whole(8, 2), theme, lastOfSameTime: true);
        return all.Count > 0
            && !all[^1].IsBlank
            && last.Select(f => (f.Time, f.Signature, f.EventIndex)).SequenceEqual(all.Select(f => (f.Time, f.Signature, f.EventIndex)));
    }

    internal static bool NameCommentPrefixIgnoresTrailingAnsiControls()
    {
        var events = new List<CastEvent>
    {
        CastEvent.OutputUtf8(0, Encoding.UTF8.GetBytes("Running inside PTY\r\n\u001b]0;bash\a\u001b[?25h")),
        CastEvent.OutputUtf8(0.1, Encoding.UTF8.GetBytes("\u001b[?9001l\u001b[?1004l")),
    };

        return CastEventLayout.NameCommentPrefixForLastEvent(events) == "";
    }

    internal static bool NameCommentPrefixAfterAlternateScreen()
    {
        static string Prefix(params string[] outputs) =>
            CastEventLayout.NameCommentPrefixForLastEvent(outputs.Select((o, i) => CastEvent.Output(i * 0.1, o)).ToList());

        // less ends its alternate screen on "(END)" with no line break: the main screen comes back on the line
        // below the typed command, so the next step's comment follows with no blank line.
        var less = Prefix("$ less long.txt\r\n", "\u001b[?1049h\u001b[22;0;0t\u001b[?1h\u001b=\rline 1\r\nline 2\r\n\u001b[7m(END)\u001b[27m", "\r\u001b[K\u001b[?1l\u001b>\u001b[?1049l\u001b[23;0;0t");
        // Among other modes in one sequence too.
        var combined = Prefix("$ tui\r\n", "\u001b[?1004;1049hdrawn", "\u001b[?1049;1004l");
        // A line the main screen had not ended still needs its line break after the switch back.
        var unended = Prefix("partial", "\u001b[?1049hdrawn\r\n", "\u001b[?1049l");
        // Text after the switch back counts as usual.
        var printedAfter = Prefix("$ fzf\r\n", "\u001b[?1049hlist", "\u001b[?1049lbanana");
        // A switch back with no switch to the alternate screen in the whole recording changes nothing.
        var strayLeave = Prefix("$ tool\r\n", "abc\u001b[?1049l");
        // ?47 and ?1047 do not restore the cursor: only 1049 does.
        var otherMode = Prefix("$ tui\r\n", "\u001b[?1047hdrawn", "\u001b[?1047l");
        // A switch to the alternate screen before the 4096 characters read: the switch back finds the line ended.
        var longTui = Prefix("$ long\r\n", "\u001b[?1049h" + new string('x', 5000), "\u001b[?1049l");

        return less == ""
            && combined == ""
            && unended == "\r\n"
            && printedAfter == "\r\n"
            && strayLeave == "\r\n"
            && otherMode == "\r\n"
            && longTui == "";
    }

    internal static bool VimRedrawAtScenarioHeight()
    {
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(80, 24, theme);
        var parser = new AnsiParser(buffer, theme);

        parser.Process("\u001b[?1049h\u001b[2J");
        parser.Process("\u001b[3;1H#\u001b[10X");
        parser.Process("\u001b[3;3Hscenetake\u001b[5;1HEnglish\u001b[24;1H-- INSERT --\u001b[3;1H");

        return buffer.GetCell(2, 0).Text == "#"
            && buffer.GetCell(2, 2).Text == "s"
            && RowText(buffer, 23).Contains("INSERT", StringComparison.Ordinal)
            && buffer.CursorRow == 2
            && buffer.CursorCol == 0;
    }

    internal static bool AlternateScreenRestoreKeepsNextPromptAdjacent()
    {
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(80, 24, theme);
        var parser = new AnsiParser(buffer, theme);
        parser.Process("$ matrix 3\r\n");
        parser.Process("\u001b[?1049h");
        parser.Process("\u001b[80GX");
        parser.Process("\u001b[?1049l");
        parser.Process("$ ");

        return RowText(buffer, 0).StartsWith("$ matrix 3", StringComparison.Ordinal)
            && RowText(buffer, 1) == "$"
            && buffer.IsRowBlank(2)
            && buffer.CursorRow == 1
            && buffer.CursorCol == 2;
    }

    // Soft fonts (DECDLD). Glyphs are written as rows of '#' and '.', top row first.

    internal static string[] Diagonal() => ["#....", ".#...", "..#..", "...#.", "....#", "....."];
    internal static string[] TopBar() => ["#####", ".....", ".....", ".....", ".....", "....."];

    /// <summary>Sixel data for one glyph: one band per six rows, one character per column, top pixel in bit 0.</summary>
    internal static string SixelGlyph(string[] rows)
    {
        var sb = new StringBuilder();
        var width = rows.Max(r => r.Length);
        for (var band = 0; band * 6 < rows.Length; band++)
        {
            if (band > 0)
                sb.Append('/');
            for (var x = 0; x < width; x++)
            {
                var bits = 0;
                for (var k = 0; k < 6; k++)
                {
                    var y = band * 6 + k;
                    if (y < rows.Length && x < rows[y].Length && rows[y][x] == '#')
                        bits |= 1 << k;
                }

                sb.Append((char)(0x3F + bits));
            }
        }

        return sb.ToString();
    }

    /// <summary>A DECDLD string: <c>ESC P parameters { name glyph;glyph… ESC \</c>.</summary>
    internal static string Decdld(string parameters, string name, params string[][] glyphs) =>
        "\u001bP" + parameters + "{" + name + string.Join(';', glyphs.Select(SixelGlyph)) + "\u001b\\";

    internal static bool GlyphIs(ScreenCell cell, string[] rows)
    {
        if (cell.Glyph is not { } glyph || glyph.Width != rows[0].Length || glyph.Height != rows.Length)
            return false;
        for (var y = 0; y < rows.Length; y++)
        {
            for (var x = 0; x < rows[y].Length; x++)
            {
                if (glyph.IsSet(x, y) != (rows[y][x] == '#'))
                    return false;
            }
        }

        return true;
    }

    internal static bool SoftFontThroughG1AndShiftOut()
    {
        // The in-box Windows ConPTY's form: the font renamed to "@", designated into G1, and each run of
        // its characters between SO and SI. Text outside SO/SI stays ASCII.
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(10, 2, theme);
        var parser = new AnsiParser(buffer, theme);
        parser.Process(Decdld("1;1;0;5;0;2;6;0", "@", Diagonal(), TopBar()) + "\u001b)@x\u000E!\"\u000F!");

        return buffer.GetCell(0, 0) is { Text: "x", Glyph: null }
            && GlyphIs(buffer.GetCell(0, 1), Diagonal()) && buffer.GetCell(0, 1).Text == "!"
            && GlyphIs(buffer.GetCell(0, 2), TopBar())
            && buffer.GetCell(0, 3) is { Text: "!", Glyph: null }
            && buffer.CursorCol == 4;
    }

    internal static bool SoftFontThroughG0WithIntermediate()
    {
        // The form a program writes itself (matrix on Unix, or the out-of-band ConPTY): a name with an
        // intermediate, designated into G0, then ASCII designated back.
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(10, 2, theme);
        var parser = new AnsiParser(buffer, theme);
        parser.Process(Decdld("1;1;0;5;0;2;6;0", " @", Diagonal()) + "\u001b( @!\u001b(B!");

        return GlyphIs(buffer.GetCell(0, 0), Diagonal())
            && buffer.GetCell(0, 1) is { Text: "!", Glyph: null }
            && buffer.CursorCol == 2;
    }

    internal static bool DesignationWithIntermediatePrintsNothing()
    {
        // ESC ( SP @ is one sequence. Reading only one byte after "(" used to print the "@".
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(10, 2, theme);
        var parser = new AnsiParser(buffer, theme);
        parser.Process("\u001b( @AB\u001b(Bq");

        return RowText(buffer, 0) == "ABq" && buffer.CursorCol == 3;
    }

    internal static bool LineDrawingDrawsBoxes()
    {
        // curses with TERM=xterm-256color switches G0 (smacs is ESC ( 0), and with TERM=vt100 or screen it designates G1
        // once (enacs) and switches with SO and SI. The letters used to show as lqqqk.
        static string Draw(string text)
        {
            var theme = DarkTheme();
            var buffer = new ScreenBuffer(40, 2, theme);
            new AnsiParser(buffer, theme).Process(text);
            return RowText(buffer, 0).TrimEnd();
        }

        static bool Is(string text, string expected)
        {
            var drawn = Draw(text);
            if (drawn == expected)
                return true;
            Console.Error.WriteLine($"  drew {drawn}, expected {expected}");
            return false;
        }

        return Is("\u001b(0lqwqk\u001b(B q", "┌─┬─┐ q")
            & Is("\u001b(B\u001b)0\u000etqnqu\u000f t", "├─┼─┤ t")
            & Is("\u001b(0mqvqj x\u001b(Bx", "└─┴─┘ │x")
            // Codes outside 0x5F-0x7E stay ASCII, and every code in it has a drawing of one cell.
            & Is("\u001b(0A1[^\u001b(B", "A1[^")
            & Is("\u001b(0_`abcdefghijklmnopqrstuvwxyz{|}~\u001b(B|", " ◆▒␉␌␍␊°±␤␋┘┐┌└┼⎺⎻─⎼⎽├┤┴┬│≤≥π≠£·|")
            // Colors go on top, and text that is not ASCII is what it is.
            & Is("\u001b(0\u001b[31mq\u001b[0m日q\u001b(B", "─日 ─")
            // A single shift draws one character, LS2 and LS3 draw from G2 and G3.
            & Is("\u001b*0\u001bNqq", "─q")
            & Is("\u001b+0\u001boq\u000fq", "─q")
            // DECSC and DECRC keep it with the cursor, RIS goes back to ASCII.
            & Is("\u001b(0\u001b7\u001b(Bx\u001b8q", "─")
            & Is("\u001b(0\u001bcq", "q")
            // A set of 96 characters named 0, and a name with an intermediate, are other sets.
            & Is("\u001b-0\u000eq\u000f", "q")
            & Is("\u001b( 0q", "q");
    }

    internal static bool LineDrawingSplitAcrossChunks()
    {
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(10, 1, theme);
        var parser = new AnsiParser(buffer, theme);
        foreach (var chunk in (string[])["\u001b", "(", "0l", "q", "\u001b(", "Bq"])
            parser.Process(chunk);
        return RowText(buffer, 0).TrimEnd() == "┌─q";
    }

    internal static bool StatusQueriesAreCalledWhereTheyAre()
    {
        // The cursor is the one at the query, not at the end of the output, also when a query comes in parts.
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(10, 4, theme);
        var queries = new List<string>();
        var parser = new AnsiParser(buffer, theme) { StatusQuery = code => queries.Add($"{code}@{buffer.CursorRow},{buffer.CursorCol}") };
        parser.Process("ab\u001b[6ncd\r\n\u001b[5n");
        parser.Process("x\u001b[");
        parser.Process("6");
        parser.Process("ny");
        // Other reports are not status queries: a private one, device attributes, and text.
        parser.Process("\u001b[?6n\u001b[c\u001b[>0c6n");
        // Without a listener they draw nothing, as before.
        var silent = new ScreenBuffer(10, 1, theme);
        new AnsiParser(silent, theme).Process("a\u001b[6nb");
        var found = string.Join(" ", queries);
        if (found != "6@0,2 5@1,0 6@1,1")
            Console.Error.WriteLine($"  queries: {found}");
        return found == "6@0,2 5@1,0 6@1,1" && RowText(silent, 0).TrimEnd() == "ab";
    }

    internal static bool SoftFontNamedZeroReplacesLineDrawing()
    {
        // A soft font may take the name of the line drawing set, before or after it is designated.
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(10, 1, theme);
        var parser = new AnsiParser(buffer, theme);
        parser.Process("\u001b(0q" + Decdld("1;1;0;5;0;2;6;0", "0", Diagonal()) + "!\u001b(B!");
        return buffer.GetCell(0, 0) is { Text: "─", Glyph: null } && GlyphIs(buffer.GetCell(0, 1), Diagonal()) && buffer.GetCell(0, 2) is { Text: "!", Glyph: null };
    }

    internal static bool SoftFontSplitAcrossChunks()
    {
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(10, 2, theme);
        var parser = new AnsiParser(buffer, theme);
        var load = Decdld("1;1;0;5;0;2;6;0", " @", Diagonal()) + "\u001b( @!";
        var cuts = new[] { 3, 12, load.IndexOf('\\'), load.Length - 3 };
        var start = 0;
        foreach (var cut in cuts)
        {
            parser.Process(load[start..cut]);
            start = cut;
        }

        parser.Process(load[start..]);
        return GlyphIs(buffer.GetCell(0, 0), Diagonal()) && buffer.CursorCol == 1;
    }

    internal static bool SoftFontDesignatedBeforeLoad()
    {
        // A designation names a set. The font is used once it loads, whichever comes first.
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(10, 2, theme);
        var parser = new AnsiParser(buffer, theme);
        parser.Process("\u001b( @!" + Decdld("1;1;0;5;0;2;6;0", " @", Diagonal()) + "!");

        return buffer.GetCell(0, 0) is { Text: "!", Glyph: null } && GlyphIs(buffer.GetCell(0, 1), Diagonal());
    }

    internal static bool UndefinedSoftFontCodeIsBlank()
    {
        // One glyph at 0x21. 0x22 has none and draws blank, as on DEC terminals. Space stays a space in a 94-character set.
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(10, 2, theme);
        var parser = new AnsiParser(buffer, theme);
        parser.Process(Decdld("1;1;0;5;0;2;6;0", "@", Diagonal()) + "\u001b(@\" !");

        return buffer.GetCell(0, 0) is { Text: " ", Glyph: null }
            && buffer.GetCell(0, 1) is { Text: " ", Glyph: null }
            && GlyphIs(buffer.GetCell(0, 2), Diagonal());
    }

    internal static bool SoftFontMatrixSizeFromData()
    {
        // Pcmw 0 and Pcmh 0: the width is the widest glyph, the height six rows per band.
        string[] tall = ["#....", ".....", ".....", ".....", ".....", ".....", "....#"];
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(10, 2, theme);
        var parser = new AnsiParser(buffer, theme);
        parser.Process(Decdld("1;1;0;0;0;2;0;0", "@", tall) + "\u001b(@!");

        return buffer.GetCell(0, 0).Glyph is { Width: 5, Height: 12 } glyph
            && glyph.IsSet(0, 0) && glyph.IsSet(4, 6) && !glyph.IsSet(4, 0);
    }

    internal static bool SoftFontEraseControl()
    {
        // Pe 1 replaces only the codes it loads; Pe 0 replaces the whole font.
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(10, 2, theme);
        var parser = new AnsiParser(buffer, theme);
        parser.Process(Decdld("1;1;0;5;0;2;6;0", "@", Diagonal(), Diagonal()) + Decdld("1;2;1;5;0;2;6;0", "@", TopBar()) + "\u001b(@!\"");
        parser.Process(Decdld("1;2;0;5;0;2;6;0", "@", TopBar()) + "!\"");

        return GlyphIs(buffer.GetCell(0, 0), Diagonal()) && GlyphIs(buffer.GetCell(0, 1), TopBar())
            && buffer.GetCell(0, 2) is { Text: " ", Glyph: null } && GlyphIs(buffer.GetCell(0, 3), TopBar());
    }

    internal static string OscFilterText(List<CastEvent> events) =>
        string.Concat(events.Where(e => e.Kind == CastEventKind.Output)
            .Select(e => e.HasUtf8Output ? Encoding.UTF8.GetString(e.Utf8Output.Span) : e.Data));

    internal static bool OscFilterDropsTitlesAndPaths()
    {
        // ConPTY's title is the shell's full path. vim, shells and ls put folders, host names and file URLs in
        // OSC 0/2, 7, 9;9, 133, 633 and 8; OSC 52 carries the clipboard. Only what a terminal draws is left.
        var events = new List<CastEvent>
    {
        CastEvent.OutputUtf8(0, Encoding.UTF8.GetBytes("out 日本\r\n\u001b]0;C:\\Users\\me\\scoop\\shims\\pwsh.EXE\a\u001b[?25h")),
        CastEvent.Output(0.1, "\u001b]2;README.md (D:\\work\\secret) - VIM\u001b\\vim"),
        CastEvent.Output(0.2, "\u001b]7;file://host/home/me\a\u001b]9;9;C:\\Users\\me\a\u001b]133;A\a\u001b]633;P;Cwd=/home/me\a$ "),
        CastEvent.Output(0.3, "\u001b]8;;file://host/home/me/a.txt\aa.txt\u001b]8;;\a \u001b]52;c;c2VjcmV0\a\u001b]l old-style title\u001b\\"),
    };
        var filtered = CastOscFilter.RemovePrivateSequences(events);
        var text = OscFilterText(filtered);
        var ok = text == "out 日本\r\n\u001b[?25hvim$ a.txt " && filtered.Count == 4;
        if (!ok)
            Console.Error.WriteLine($"  text: {text.Replace("\u001b", "\\e")} ({filtered.Count} events)");
        return ok;
    }

    internal static bool OscFilterFollowsSequencesAcrossEvents()
    {
        // A PTY read can end anywhere in a sequence: after ESC, inside the code, inside the body, or between
        // the ESC and backslash of ST. An event left with nothing is dropped, except the last one, which
        // sets the recording's length and stays empty.
        var events = new List<CastEvent>
    {
        CastEvent.OutputUtf8(0.0, "a\u001b"u8.ToArray()),
        CastEvent.OutputUtf8(0.1, "]"u8.ToArray()),
        CastEvent.OutputUtf8(0.2, "0;C:\\Users\\me"u8.ToArray()),
        CastEvent.OutputUtf8(0.3, "\\pwsh.EXE\u001b"u8.ToArray()),
        CastEvent.OutputUtf8(0.4, "\\b\u001b"u8.ToArray()),
        CastEvent.Marker(0.45, "step"),
        CastEvent.OutputUtf8(0.5, "[1mc\u001b]2"u8.ToArray()),
        CastEvent.OutputUtf8(0.6, ";title\a"u8.ToArray()),
    };
        var filtered = CastOscFilter.RemovePrivateSequences(events);
        var text = OscFilterText(filtered);
        var times = string.Join(",", filtered.Select(e => e.Time.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)));
        var ok = text == "ab\u001b[1mc"
            && times == "0,0.4,0.45,0.5,0.6"
            && filtered[^1].Kind == CastEventKind.Output && OscFilterText([filtered[^1]]) == ""
            && filtered[2].Kind == CastEventKind.Marker;
        if (!ok)
            Console.Error.WriteLine($"  text: {text.Replace("\u001b", "\\e")} times: {times}");
        return ok;
    }

    internal static bool OscFilterKeepsColorsAndOtherEscapes()
    {
        // Color OSCs set the palette and stay. CSI, DCS (soft fonts) and a bare ESC are not OSCs. An ESC inside
        // a dropped OSC that is not ST ends it, and the sequence it starts is kept.
        var input = "\u001b]4;1;rgb:ff/00/00\a\u001b]11;#000000\u001b\\\u001b]104\a\u001b[31mred\u001b[0m\u001bP1;1{ @\u001b\\\u001b7\u001b]0;t\u001b[2Kx";
        var filtered = CastOscFilter.RemovePrivateSequences([CastEvent.Output(0, input)]);
        var text = OscFilterText(filtered);
        var expected = "\u001b]4;1;rgb:ff/00/00\a\u001b]11;#000000\u001b\\\u001b]104\a\u001b[31mred\u001b[0m\u001bP1;1{ @\u001b\\\u001b7\u001b[2Kx";
        if (text != expected)
            Console.Error.WriteLine($"  text: {text.Replace("\u001b", "\\e")}");
        return text == expected;
    }

    internal static bool OscFilterKeepsEventsWithoutOsc()
    {
        // Events without an OSC are passed on as they are: same instance data, string events stay strings.
        var typed = CastEvent.Output(0, "🎉");
        var sgr = CastEvent.Output(0.1, "\u001b[1;96m");
        var bytes = CastEvent.OutputUtf8(0.2, "\u001b[?25lplain\r\n"u8.ToArray());
        var filtered = CastOscFilter.RemovePrivateSequences([typed, sgr, bytes]);
        return filtered.Count == 3 && filtered[0] == typed && filtered[1] == sgr
            && filtered[2].Utf8Output.Equals(bytes.Utf8Output);
    }

    internal static bool OtherDcsStaySkipped()
    {
        // DECRQSS and a Sixel image (whose data has "{") are not soft fonts and print nothing.
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(10, 2, theme);
        var parser = new AnsiParser(buffer, theme);
        parser.Process("\u001bP$qm\u001b\\A\u001bPq#0;2;0;0;0#0~~{{\u001b\\B\u001bP1;1{@\u001b\\C");

        return RowText(buffer, 0) == "ABC" && buffer.GetCell(0, 2).Glyph is null;
    }

    internal static bool SosPmApcStringsPrintNothing()
    {
        // An inline image's data (APC), a privacy message (PM), and SOS are strings like DCS. The masker does not search
        // their data, so drawing it would show text that was never masked.
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(10, 4, theme);
        var parser = new AnsiParser(buffer, theme);
        parser.Process("A\u001b_Ga=T;QUJD\u001b\\B\u001b^pm\u001b\\C\u001bXsos\u001b\\D\r\n");
        // A string cut off by CAN, SUB, or another sequence hides only itself, as in a terminal. BEL ends it too.
        parser.Process("E\u001b_Gdata\u001b[1mF\u001b_x\u0018G\u001b^y\u001aH\u001bXz\u0007I\r\n");
        // A read that ends inside the string, or on an ESC in it, waits for the next one.
        parser.Process("\u001b_Gda");
        parser.Process("ta\u001b");
        parser.Process("\\J\r\n");
        // A program that asks tmux to pass a sequence through writes each ESC in it twice. The first one does nothing, so
        // the DCS after it is still a string.
        parser.Process("\u001b\u001bPq API\u001b\\K");

        return RowText(buffer, 0) == "ABCD" && RowText(buffer, 1) == "EFGHI" && RowText(buffer, 2) == "J" && RowText(buffer, 3) == "K";
    }

    internal static bool SoftGlyphCellsDifferFromText()
    {
        // A glyph cell and a plain cell with the same code are different rows. Equal bitmaps are one glyph.
        var theme = DarkTheme();
        var soft = new ScreenBuffer(4, 1, theme);
        new AnsiParser(soft, theme).Process(Decdld("1;1;0;5;0;2;6;0", "@", Diagonal()) + "\u001b(@!");
        var other = new ScreenBuffer(4, 1, theme);
        new AnsiParser(other, theme).Process(Decdld("1;1;0;5;0;2;6;0", " A", Diagonal()) + "\u001b( A!");
        var plain = new ScreenBuffer(4, 1, theme);
        new AnsiParser(plain, theme).Process("!");

        var copy = new ScreenCell[4];
        plain.CopyRowTo(0, copy);
        return !soft.RowEquals(plain, 0) && !soft.RowEquals(0, copy)
            && soft.RowHash(0) != plain.RowHash(0)
            && soft.ComputeCanvasSignature(4, 1) != plain.ComputeCanvasSignature(4, 1)
            && !soft.IsRowBlank(0)
            && ReferenceEquals(soft.GetCell(0, 0).Glyph, other.GetCell(0, 0).Glyph)
            && soft.RowEquals(other, 0);
    }

    internal static bool SaveRestoreKeepsCharsets()
    {
        // DECSC saves the designations and the GL shift with the cursor, and DECRC brings them back.
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(10, 2, theme);
        var parser = new AnsiParser(buffer, theme);
        parser.Process(Decdld("1;1;0;5;0;2;6;0", "@", Diagonal()) + "\u001b)@\u000E\u001b7\u000F\u001b8!");

        return GlyphIs(buffer.GetCell(0, 0), Diagonal());
    }

    internal static bool ResetDropsSoftFonts()
    {
        // RIS resets the designations and drops every soft font.
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(10, 2, theme);
        var parser = new AnsiParser(buffer, theme);
        parser.Process(Decdld("1;1;0;5;0;2;6;0", "@", Diagonal()) + "\u001b(@\u001bc!\u001b(@!");

        return buffer.GetCell(0, 0) is { Text: "!", Glyph: null } && buffer.GetCell(0, 1) is { Text: "!", Glyph: null };
    }

    internal static bool SingleShiftMapsOneCharacter()
    {
        // SS2 takes the next character from G2 only.
        var theme = DarkTheme();
        var buffer = new ScreenBuffer(10, 2, theme);
        var parser = new AnsiParser(buffer, theme);
        parser.Process(Decdld("1;1;0;5;0;2;6;0", "@", Diagonal()) + "\u001b*@\u001bN!!");

        return GlyphIs(buffer.GetCell(0, 0), Diagonal()) && buffer.GetCell(0, 1) is { Text: "!", Glyph: null };
    }

    internal static string RowText(ScreenBuffer buffer, int row)
    {
        var chars = new char[buffer.Width];
        for (var col = 0; col < buffer.Width; col++)
            chars[col] = buffer.GetCell(row, col).Text.Length == 1 ? buffer.GetCell(row, col).Text[0] : ' ';
        return new string(chars).TrimEnd();
    }
}
