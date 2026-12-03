using System.Text;
using Scenetake.Core;

namespace Scenetake;

internal static class Delays
{
    /// <summary>
    /// A wait in seconds as a delay that Task.Delay and CancellationTokenSource accept: about 24 days at most, which a
    /// recording never reaches. A longer timeout or wait-timeout would make them throw instead of waiting.
    /// </summary>
    internal static TimeSpan Of(double seconds) =>
        seconds * 1000 >= int.MaxValue ? TimeSpan.FromMilliseconds(int.MaxValue) : TimeSpan.FromSeconds(Math.Max(seconds, 0));
}

/// <summary>
/// A PTY step's output as plain text, for the <c>wait</c> entries of its <c>keys</c>. Escape sequences are left
/// out. Line breaks, cursor moves, and runs of spaces all count as one space, because a program can move the
/// cursor where it could print spaces (ConPTY does), and a line can wrap anywhere. The box a curses program draws with DEC
/// line drawing is the lines it shows, not the letters it writes for them. A wait looks for its text in the
/// output that arrived after the previous entry, and takes everything up to the end of the match, so the next wait
/// looks further on, as expect does. With a screen size, a wait also finds text that the screen shows, when part of it
/// was drawn after the previous wait found its text: vim draws a word as it is typed, a letter at a time between other
/// moves, so the output never has the line in one piece.
/// </summary>
internal sealed class PtyOutputWatcher
{
    /// <summary>
    /// The most text kept for a wait. Older output is dropped, so a program that draws for a long time without
    /// printing the text does not grow it without end.
    /// </summary>
    private const int MaxText = 65536;

    private readonly Lock gate = new();
    private readonly Decoder decoder = Encoding.UTF8.GetDecoder();
    private readonly StringBuilder text = new();
    private char[] decoded = [];
    // How much of the text the pending wait has looked through. Text only grows at its end until a wait takes it or the
    // oldest is dropped, so the next look starts just before here: a match that ends in the new output can start at
    // most the needle's length back. Searching all of it after every read, up to MaxText characters, was slow while a
    // program drew a lot.
    private int searched;
    private State state;
    // Which of G0 and G1 are DEC line drawing, and which of the two draws: SO and SI choose it.
    // A set's name with an intermediate, as a soft font has (ESC ( SP 0), is another set.
    private char designating;
    private bool longName;
    private bool g0DrawsLines;
    private bool g1DrawsLines;
    private bool shiftedOut;
    private string? pending;
    private TaskCompletionSource? found;

    // A line that wraps on the last row of ConPTY's screen (ConPtyWraps): a line break, a move back to the end of the row
    // it scrolled, and the last character again. The moves to look for, none without a ConPTY.
    private readonly string? wrapMove;
    private readonly string? wideWrapMove;
    private readonly ScreenBuffer? screen;
    private readonly AnsiParser? screenParser;

    // A copy of the screen that reads the same output, whose cells hold Earlier until the program writes them again after
    // the last wait found its text, or before any wait has, after the last key. Scrolls and erases move them with the
    // text, which a copy of the cells could not.
    private const string Earlier = "﷐";
    private readonly ScreenBuffer? drawn;
    private readonly AnsiParser? drawnParser;
    private bool waitFound;
    // The screen as text, and for each character whether it was drawn since the last wait. Reused for each look.
    private char[] screenText = [];
    private bool[] screenDrawn = [];
    private readonly StringBuilder parameters = new();
    private Wrap wrap;
    private char last;
    private char previous;
    private bool repeatBeforeClear;

    private enum Wrap
    {
        None,
        Return,
        LineBreak,
        Moved,
        SecondHalf,
        Repeated,
    }

    internal PtyOutputWatcher()
    {
    }

    /// <summary>
    /// For output that a terminal of this size shows. <paramref name="conPty"/>: ConPTY writes it, which draws a line
    /// that wraps on the last row again (ConPtyWraps).
    /// </summary>
    internal PtyOutputWatcher(int width, int height, (int Row, int Column)? cursor = null, bool conPty = true)
    {
        var theme = TerminalTheme.ForMeasuring();
        screen = new ScreenBuffer(width, height, theme);
        drawn = new ScreenBuffer(width, height, theme);
        if (cursor is { } start)
        {
            screen.MoveCursorTo(start.Row - 1, start.Column - 1);
            drawn.MoveCursorTo(start.Row - 1, start.Column - 1);
        }

        screenParser = new AnsiParser(screen, theme);
        drawnParser = new AnsiParser(drawn, theme);
        if (conPty && height >= 2)
        {
            wrapMove = $"{height - 1};{width}";
            wideWrapMove = $"{height - 1};{width - 1}";
        }
    }

    private enum State
    {
        Ground,
        Escape,
        Csi,
        EscapeIntermediate,
        String,
        StringEscape,
    }

    /// <summary>Adds output from the PTY. Ends a wait whose text it completes.</summary>
    internal void Append(ReadOnlySpan<byte> data)
    {
        lock (gate)
        {
            drawnParser?.ProcessUtf8(data);
            if (screenParser is not null)
            {
                // A carriage return clears the pending wrap, so read the cursor just before it.
                while (wrapMove is not null && data.IndexOf((byte)'\r') is var end && end >= 0)
                {
                    screenParser.ProcessUtf8(data[..end]);
                    var canWrap = screen!.PendingWrap && screen.CursorRow == screen.Height - 1 && !screen.IsAlternateScreen;
                    Decode(data[..(end + 1)], canWrap);
                    screenParser.ProcessUtf8(data.Slice(end, 1));
                    data = data[(end + 1)..];
                }

                screenParser.ProcessUtf8(data);
            }

            Decode(data);
            CheckWait();
        }
    }

    /// <summary>
    /// Adds output that its stream's own decoder read, such as a background command's, which on Windows may be in the
    /// console's code page rather than UTF-8 (<see cref="PipeOutputDecoder"/>).
    /// </summary>
    internal void Append(ReadOnlySpan<char> chars)
    {
        lock (gate)
        {
            foreach (var c in chars)
                Feed(c);
            CheckWait();
        }
    }

    private void Decode(ReadOnlySpan<byte> data, bool canWrap = false)
    {
        var count = decoder.GetCharCount(data, flush: false);
        if (decoded.Length < count)
            decoded = new char[Math.Max(count, 4096)];
        count = decoder.GetChars(data, decoded, flush: false);
        for (var i = 0; i < count; i++)
            Feed(decoded[i], canWrap && i == count - 1);
    }

    private void CheckWait()
    {
        if (text.Length > MaxText)
        {
            var dropped = text.Length - MaxText / 2;
            text.Remove(0, dropped);
            searched = Math.Max(0, searched - dropped);
        }

        if (pending is not null && TryTake(pending))
        {
            found!.TrySetResult();
            pending = null;
            found = null;
        }
    }

    /// <summary>Forgets the output so far: a key is about to be written, and a later wait looks for the answer to it.</summary>
    internal void Clear()
    {
        lock (gate)
        {
            text.Clear();
            searched = 0;
            // The terminal can still redraw the last glyph written before the key.
            repeatBeforeClear = wrap is Wrap.SecondHalf or Wrap.Repeated;
            // Until a wait has found its text, the screen as it is before a key is the screen before the answer to it:
            // keys typed at a prompt that no wait looked for must not let a later wait find that prompt.
            if (!waitFound)
                drawn?.FillText(Earlier);
        }
    }

    /// <summary>At EOF, a putative wrap without a following character is an ordinary cursor move.</summary>
    internal void Complete()
    {
        lock (gate)
        {
            EndWrap();
            CheckWait();
        }
    }

    /// <summary>
    /// Completes when <paramref name="needle"/> is in the output, at once when it already is. Spaces at its ends do
    /// not count, and runs of spaces inside it match as one, as in the output.
    /// </summary>
    internal Task WaitAsync(string needle)
    {
        var normalized = Normalize(needle);
        lock (gate)
        {
            // A new text: none of the output has been looked through for it yet.
            searched = 0;
            if (TryTake(normalized))
                return Task.CompletedTask;

            pending = normalized;
            found = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            return found.Task;
        }
    }

    /// <summary>Gives up the wait in progress.</summary>
    internal void StopWaiting()
    {
        lock (gate)
        {
            pending = null;
            found = null;
        }
    }

    /// <summary>The output as plain text so far, for tests.</summary>
    internal string Text
    {
        get
        {
            lock (gate)
                return text.ToString();
        }
    }

    /// <summary><paramref name="needle"/> as the output is kept: runs of white space as one space, none at the ends.</summary>
    internal static string Normalize(string needle)
    {
        var builder = new StringBuilder(needle.Length);
        foreach (var c in needle)
        {
            if (char.IsWhiteSpace(c) || char.IsControl(c))
            {
                if (builder.Length > 0 && builder[^1] != ' ')
                    builder.Append(' ');
            }
            else
            {
                builder.Append(c);
            }
        }

        return builder.ToString().TrimEnd(' ');
    }

    private bool TryTake(string needle)
    {
        if (needle.Length == 0)
            return true;

        // The first match starts at or after `from`: one that starts before it ends inside the text already looked
        // through, which held none.
        var from = Math.Max(0, searched - needle.Length + 1);
        var index = from >= text.Length ? -1 : text.ToString(from, text.Length - from).IndexOf(needle, StringComparison.Ordinal);
        if (index >= 0)
        {
            text.Remove(0, from + index + needle.Length);
        }
        else
        {
            searched = text.Length;
            if (!ScreenShowsDrawn(needle))
                return false;

            // The output so far is taken, as up to a match in it: the next wait looks for what comes after.
            text.Clear();
        }

        searched = 0;
        // What is on the screen now was there when this wait found its text, so a later wait does not find it again.
        drawn?.FillText(Earlier);
        waitFound = true;
        return true;
    }

    /// <summary>
    /// Whether the screen shows <paramref name="needle"/>, with a character of it drawn after the previous wait found its
    /// text. The screen is read as the output is: the end of each row and runs of spaces count as one space. A text that
    /// was all there before, such as a prompt that the previous wait found, is not found again.
    /// </summary>
    private bool ScreenShowsDrawn(string needle)
    {
        if (screen is null || drawn is null)
            return false;

        // A cell holds one code point, two chars at most, and each row ends in a space.
        var size = (screen.Width * 2 + 1) * screen.Height;
        if (screenText.Length < size)
        {
            screenText = new char[size];
            screenDrawn = new bool[size];
        }

        var length = 0;
        for (var row = 0; row < screen.Height; row++)
        {
            for (var col = 0; col < screen.Width; col++)
            {
                var cell = screen.GetCell(row, col);
                if (cell.IsWideContinuation)
                    continue;

                var cellText = cell.Text;
                if (cellText.Length == 0 || char.IsWhiteSpace(cellText[0]))
                {
                    AddScreenSpace(ref length);
                    continue;
                }

                var isDrawn = drawn.GetCell(row, col).Text != Earlier;
                foreach (var c in cellText)
                {
                    screenText[length] = c;
                    screenDrawn[length] = isDrawn;
                    length++;
                }
            }

            AddScreenSpace(ref length);
        }

        var shown = screenText.AsSpan(0, length);
        for (var start = 0; start <= length - needle.Length;)
        {
            var index = shown[start..].IndexOf(needle, StringComparison.Ordinal);
            if (index < 0)
                return false;

            var at = start + index;
            if (screenDrawn.AsSpan(at, needle.Length).Contains(true))
                return true;
            start = at + 1;
        }

        return false;

        void AddScreenSpace(ref int end)
        {
            if (end > 0 && screenText[end - 1] != ' ')
            {
                screenText[end] = ' ';
                screenDrawn[end] = false;
                end++;
            }
        }
    }

    private void Feed(char c, bool canWrap = false)
    {
        switch (state)
        {
            case State.Ground:
                if (c == '\u001b')
                {
                    state = State.Escape;
                    break;
                }

                if (wrapMove is not null && IsWrappedAgain(c, canWrap))
                    break;
                if (char.IsWhiteSpace(c))
                    AddSpace();
                else if (!char.IsControl(c))
                    text.Append((shiftedOut ? g1DrawsLines : g0DrawsLines) ? CharsetState.DrawLine(c) : c);
                else if (c is '\u000e' or '\u000f')
                    shiftedOut = c == '\u000e';
                // Other control characters, such as BEL or backspace, print nothing.
                break;

            case State.Escape:
                state = c switch
                {
                    '[' => State.Csi,
                    ']' or 'P' or 'X' or '^' or '_' => State.String,
                    >= ' ' and <= '/' => State.EscapeIntermediate,
                    _ => State.Ground,
                };
                designating = c;
                longName = false;
                parameters.Clear();
                // A hyperlink (OSC) draws nothing.
                if (c is not ('[' or ']'))
                    EndWrap();
                // RIS designates ASCII again.
                if (c == 'c')
                    g0DrawsLines = g1DrawsLines = shiftedOut = false;
                // Index, next line, and reverse index move the cursor to another line.
                if (c is 'D' or 'E' or 'M')
                    AddSpace();
                break;

            case State.Csi:
                if (c == '\u001b')
                {
                    state = State.Escape;
                }
                else if (c is >= '@' and <= '~')
                {
                    // Colors and the cursor's visibility leave it where it is.
                    if (wrap == Wrap.LineBreak && c == 'H' && IsParameters(ExpectedWrapMove()))
                    {
                        wrap = Wrap.Moved;
                        state = State.Ground;
                        break;
                    }

                    if (c != 'm' && !(c is 'h' or 'l' && IsParameters("?25")))
                        EndWrap();
                    // Cursor moves part what is on either side, as a line break does. Forward (C) stands for spaces.
                    if (c is 'A' or 'B' or 'C' or 'D' or 'E' or 'F' or 'G' or 'H' or 'd' or 'f')
                        AddSpace();
                    state = State.Ground;
                }
                else if (wrapMove is not null && parameters.Length < 16)
                {
                    parameters.Append(c);
                }

                break;

            case State.EscapeIntermediate:
                if (c is >= '0' and <= '~')
                {
                    var drawsLines = c == '0' && !longName;
                    if (designating == '(')
                        g0DrawsLines = drawsLines;
                    else if (designating == ')')
                        g1DrawsLines = drawsLines;
                    state = State.Ground;
                }
                else
                {
                    longName = true;
                }

                break;

            case State.String:
                if (c == '\u0007')
                    state = State.Ground;
                else if (c == '\u001b')
                    state = State.StringEscape;
                break;

            case State.StringEscape:
                // ST (ESC \) ends the string. Any other ESC ends it too and starts a sequence, as on a terminal.
                if (c == '\\')
                {
                    state = State.Ground;
                }
                else
                {
                    state = State.Escape;
                    Feed(c);
                }

                break;
        }
    }

    private void AddSpace()
    {
        if (text.Length > 0 && text[^1] != ' ')
            text.Append(' ');
    }

    private bool IsParameters(string? move) => move is not null && parameters.Equals(move);

    private string? ExpectedWrapMove()
    {
        if (!Rune.TryCreate(last, out var rune) && !Rune.TryCreate(previous, last, out rune))
            return null;

        return ScreenBuffer.IsWideCodePoint(rune.Value) ? wideWrapMove : wrapMove;
    }

    /// <summary>
    /// Holds a possible wrap until another character would make the terminal scroll.
    /// </summary>
    private bool IsWrappedAgain(char c, bool canWrap)
    {
        switch (wrap)
        {
            case Wrap.Return when c == '\n':
                wrap = Wrap.LineBreak;
                return true;

            case Wrap.Moved when c == previous && char.IsSurrogatePair(previous, last):
                wrap = Wrap.SecondHalf;
                return true;

            case Wrap.Moved when c == last && !char.IsSurrogate(c):
            case Wrap.SecondHalf when c == last:
                wrap = Wrap.Repeated;
                return true;

            case Wrap.Repeated when !char.IsControl(c):
                wrap = Wrap.None;
                repeatBeforeClear = false;
                break;
        }

        EndWrap();
        if (canWrap && c == '\r' && last != '\0')
        {
            wrap = Wrap.Return;
            return true;
        }

        previous = last;
        last = !char.IsControl(c) ? c : '\0';
        return false;
    }

    private void EndWrap()
    {
        if (wrap == Wrap.None)
            return;

        // A pending wait only sees finalized text, so a later read cannot invalidate a match.
        AddSpace();
        if (!repeatBeforeClear && wrap is Wrap.SecondHalf or Wrap.Repeated && char.IsSurrogatePair(previous, last))
            text.Append(previous);
        if (!repeatBeforeClear && wrap == Wrap.Repeated && !char.IsWhiteSpace(last))
            text.Append(last);
        wrap = Wrap.None;
        repeatBeforeClear = false;
    }
}
