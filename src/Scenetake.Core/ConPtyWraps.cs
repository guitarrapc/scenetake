using System.Buffers;
using System.Text;

namespace Scenetake.Core;

/// <summary>
/// Puts back together a line that ConPTY wrote in two. When a line reaches the last column of the last row and goes on,
/// ConPTY writes a line break, moves the cursor back to the end of the row it just scrolled up, writes that row's last
/// character again, and goes on: <c>…abc\r\n ESC[23;80H c def…</c> on 80×24. Above the last row it passes the line on as
/// the program wrote it. A terminal shows the same without the detour, since it wraps the line by itself, and what reads
/// the output finds a token or a path that the wrap cut in one piece (spec_pty.md → Lines that wrap on the last row).
/// </summary>
internal static class ConPtyWraps
{
    private const byte Esc = 0x1B;

    /// <summary>
    /// The output without the detours, one part per part of <paramref name="output"/>, or null when it has none.
    /// </summary>
    /// <param name="output">The output of one command, in the parts it was read in.</param>
    /// <param name="row">The 1-based row ConPTY starts at.</param>
    /// <param name="column">The 1-based column ConPTY starts at.</param>
    internal static ReadOnlyMemory<byte>[]? Join(IReadOnlyList<ReadOnlyMemory<byte>> output, int width, int height, int row, int column)
    {
        if (height < 2)
            return null;

        // The cursor can move back to either column because a wide character occupies two cells.
        var lastColumn = Encoding.ASCII.GetBytes($"\u001b[{height - 1};{width}H");
        var wideColumn = Encoding.ASCII.GetBytes($"\u001b[{height - 1};{width - 1}H");
        if (!HasMove(output, lastColumn, wideColumn))
            return null;

        var total = 0;
        foreach (var part in output)
            total += part.Length;
        var all = new byte[total];
        var offset = 0;
        foreach (var part in output)
        {
            part.Span.CopyTo(all.AsSpan(offset));
            offset += part.Length;
        }

        // Played on a screen of its own, so the same bytes from a program that draws there are left as they are.
        var theme = TerminalTheme.ForMeasuring();
        var buffer = new ScreenBuffer(width, height, theme);
        buffer.MoveCursorTo(row - 1, column - 1);
        var parser = new AnsiParser(buffer, theme);

        // Each detour's line break, its cursor move, and the character written again: start and end, in order.
        List<int>? removed = null;
        var played = 0;
        // The last character, while nothing but colors and the like came after it.
        var last = 0;
        var lastEnd = 0;
        var i = 0;
        while (i < all.Length)
        {
            var neutral = SkipNeutral(all, i);
            if (neutral > i)
            {
                i = neutral;
                continue;
            }

            if (all[i] >= 0x20 && all[i] != 0x7F)
            {
                last = i++;
                while (i < all.Length && (all[i] & 0xC0) == 0x80)
                    i++;
                lastEnd = i;
                continue;
            }

            if (lastEnd > last && all.AsSpan(i).StartsWith("\r\n"u8) && TryReadDetour(i, all.AsSpan(last, lastEnd - last), out var move, out var moveEnd, out var again))
            {
                removed ??= [];
                removed.Add(i);
                removed.Add(i + 2);
                removed.Add(move);
                removed.Add(moveEnd);
                removed.Add(again);
                removed.Add(again + (lastEnd - last));
                i = again + (lastEnd - last);
                last = again;
                lastEnd = i;
                continue;
            }

            // A cursor move or another control: a line break after it is no detour of the line before it.
            lastEnd = last;
            if (all[i++] == Esc && i < all.Length && all[i] == (byte)'[')
            {
                do
                    i++;
                while (i < all.Length && all[i] is >= 0x20 and <= 0x3F);
            }
        }

        return removed is null ? null : Without(output, removed);

        bool TryReadDetour(int at, ReadOnlySpan<byte> character, out int move, out int moveEnd, out int again)
        {
            move = SkipNeutral(all, at + 2);
            moveEnd = again = 0;
            var wide = Rune.DecodeFromUtf8(character, out var rune, out _) == OperationStatus.Done && ScreenBuffer.IsWideCodePoint(rune.Value);
            var expected = wide ? wideColumn : lastColumn;
            if (!all.AsSpan(move).StartsWith(expected))
                return false;

            moveEnd = move + expected.Length;
            again = SkipNeutral(all, moveEnd);
            if (!all.AsSpan(again).StartsWith(character))
                return false;

            // The line goes on. Otherwise the terminal would not scroll where ConPTY did.
            var next = SkipNeutral(all, again + character.Length);
            if (next >= all.Length || all[next] < 0x20 || all[next] == 0x7F)
                return false;

            // The bytes are compared, not the screen's cell: concealed text (SGR 8) is blank there, and the cast keeps
            // what was written.
            parser.ProcessUtf8(all.AsSpan(played, at - played));
            played = at;
            return buffer.PendingWrap && buffer.CursorRow == height - 1 && !buffer.IsAlternateScreen;
        }
    }

    private static bool HasMove(IReadOnlyList<ReadOnlyMemory<byte>> output, ReadOnlySpan<byte> lastColumn, ReadOnlySpan<byte> wideColumn)
    {
        // A cursor move can straddle any number of reads. Two signed 32-bit coordinates and the control bytes fit here.
        Span<byte> boundary = stackalloc byte[48];
        var overlap = Math.Max(lastColumn.Length, wideColumn.Length) - 1;
        var tail = 0;
        for (var i = 0; i < output.Count; i++)
        {
            var part = output[i].Span;
            var head = Math.Min(part.Length, overlap);
            part[..head].CopyTo(boundary[tail..]);
            var across = boundary[..(tail + head)];
            if (across.IndexOf(lastColumn) >= 0 || across.IndexOf(wideColumn) >= 0 ||
                part.IndexOf(lastColumn) >= 0 || part.IndexOf(wideColumn) >= 0)
                return true;

            tail = Math.Min(tail + part.Length, overlap);
            if (part.Length >= tail)
                part[^tail..].CopyTo(boundary);
            else
                across[^tail..].CopyTo(boundary);
        }

        return false;
    }

    // Past what draws nothing and leaves the cursor where it is: colors (SGR), which ConPTY resets before the line break
    // and sets again after it, hyperlinks and other OSC strings, and the cursor's visibility.
    private static int SkipNeutral(byte[] bytes, int at)
    {
        while (at + 2 < bytes.Length && bytes[at] == Esc)
        {
            var end = at + 2;
            if (bytes[at + 1] == (byte)'[')
            {
                if (bytes.AsSpan(end).StartsWith("?25h"u8) || bytes.AsSpan(end).StartsWith("?25l"u8))
                {
                    at = end + 4;
                    continue;
                }

                while (end < bytes.Length && (bytes[end] is >= (byte)'0' and <= (byte)'9' || bytes[end] is (byte)';' or (byte)':'))
                    end++;
                if (end >= bytes.Length || bytes[end] != (byte)'m')
                    return at;
                at = end + 1;
            }
            else if (bytes[at + 1] == (byte)']')
            {
                while (end < bytes.Length && bytes[end] is not (0x07 or Esc))
                    end++;
                if (end < bytes.Length && bytes[end] == 0x07)
                    at = end + 1;
                else if (end + 1 < bytes.Length && bytes[end + 1] == (byte)'\\')
                    at = end + 2;
                else
                    return at;
            }
            else
            {
                return at;
            }
        }

        return at;
    }

    private static ReadOnlyMemory<byte>[] Without(IReadOnlyList<ReadOnlyMemory<byte>> output, List<int> removed)
    {
        var result = new ReadOnlyMemory<byte>[output.Count];
        var offset = 0;
        var next = 0;
        for (var i = 0; i < result.Length; i++)
        {
            var part = output[i];
            var kept = new byte[part.Length];
            var length = 0;
            var from = 0;
            while (next < removed.Count && removed[next] < offset + part.Length)
            {
                var start = Math.Max(removed[next] - offset, from);
                part.Span[from..start].CopyTo(kept.AsSpan(length));
                length += start - from;
                from = Math.Min(removed[next + 1] - offset, part.Length);
                // A range that goes on in the next part ends there.
                if (removed[next + 1] > offset + part.Length)
                    break;
                next += 2;
            }

            part.Span[from..].CopyTo(kept.AsSpan(length));
            length += part.Length - from;
            result[i] = length == part.Length ? part : kept.AsMemory(0, length);
            offset += part.Length;
        }

        return result;
    }
}
