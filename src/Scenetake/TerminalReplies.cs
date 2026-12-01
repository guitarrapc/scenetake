using System.Text;
using MiniPty;

namespace Scenetake;

/// <summary>
/// Answers what a PTY step's program asks its terminal: where the cursor is (<c>CSI 6 n</c>), and whether the terminal is
/// there (<c>CSI 5 n</c>). A terminal emulator answers them, and so does ConPTY. A Unix PTY has no screen, so a program
/// that asks, such as inline fzf, waited for an answer that never came and read the step's keys as if they were it
/// (spec_pty.md → Cursor queries).
/// </summary>
internal sealed class TerminalReplies
{
    private readonly PtySession _session;
    private readonly ScreenBuffer _buffer;
    private readonly AnsiParser _parser;
    private readonly PtyLeadingInitFilter _filter = new(conPty: false, keepCursorQueries: true);

    /// <param name="cursor">The recording's 1-based cursor as the command starts.</param>
    internal TerminalReplies(PtySession session, int width, int height, (int Row, int Column) cursor)
    {
        _session = session;
        var theme = TerminalTheme.ForMeasuring();
        _buffer = new ScreenBuffer(width, height, theme);
        _buffer.MoveCursorTo(cursor.Row - 1, cursor.Column - 1);
        _parser = new AnsiParser(_buffer, theme) { StatusQuery = code => Reply(code) };
    }

    /// <summary>Plays the program's output, and answers the queries in it.</summary>
    internal void Append(ReadOnlyMemory<byte> output) => _parser.ProcessUtf8(_filter.Process(output).Span);

    /// <summary>The answer to a status query with <paramref name="code"/>, or null for one that is not answered.</summary>
    internal static string? Answer(int code, int row, int column, int width) => code switch
    {
        5 => "\u001b[0n",
        // A cursor that waits to wrap is still on the last column.
        6 => $"\u001b[{row + 1};{Math.Min(column, width - 1) + 1}R",
        _ => null,
    };

    private void Reply(int code)
    {
        if (Answer(code, _buffer.CursorRow, _buffer.CursorCol, _buffer.Width) is { } answer)
            _ = WriteAsync(answer);
    }

    // Not awaited where the output is read: a program that does not read its input must not stop that.
    private async Task WriteAsync(string answer)
    {
        try
        {
            await _session.WriteInputAsync(answer, Encoding.UTF8).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
        {
            // The program asked and ended.
        }
    }
}
