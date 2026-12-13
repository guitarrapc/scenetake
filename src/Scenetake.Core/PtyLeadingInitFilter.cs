using System.Buffers;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Scenetake.Core;

/// <summary>
/// Removes the terminal setup that a shell or ConPTY writes before a command's own output, and the cleanup after an
/// alternate screen (spec_pty.md → Screen-state continuity).
/// </summary>
/// <param name="conPty">
/// Whether ConPTY wrote the output. It starts with line breaks of its own, and it draws the main screen again after any
/// alternate screen: its erases are cleanup, even when the program drew nothing on it, and its text stays.
/// </param>
/// <param name="inheritsCursor">
/// Whether ConPTY started at the recording's cursor (InheritCursor). It then sends no erase of its own, so a whole-screen
/// erase before any text is the program's, and it stays with what follows: the program's later positions count from the
/// cleared screen. A program that runs its own ConPTY without an inherited cursor starts with one.
/// </param>
internal sealed class PtyLeadingInitFilter(bool conPty = true, bool keepCursorQueries = false, bool inheritsCursor = false)
{
    private const int LeadingByteLimit = 4096;
    private const int CleanupByteLimit = 4096;
    private const byte Esc = 0x1B;
    private const byte Bel = 0x07;
    private const byte ShiftOut = 0x0E;
    private const byte ShiftIn = 0x0F;
    private const byte Can = 0x18;
    private const byte Sub = 0x1A;

    private readonly List<byte> pending = [];
    private FilterMode mode = FilterMode.LeadingInit;
    private int leadingBytesSeen;
    private int cleanupBytesSeen;
    private bool onAlternateScreen;
    private bool drewOnAlternateScreen;
    // Where the cleanup after an alternate screen has put ConPTY's cursor: the positions and line breaks it removed
    // moved it there. The text of ConPTY's redraw goes there (KeepRedrawText). Unknown until a position is removed.
    private bool cleanupPositionKnown;
    private int cleanupRow;
    private int cleanupColumn;
    private bool cleanupMovedCursor;
    private bool cleanupAwaitingRedraw;
    private bool cleanupSawErase;
    // Whether the last color sequence in that cleanup set colors or attributes, so that a space draws something.
    private bool cleanupColorsSet;

    // ConPTY only: the sets the output leaves, so that Complete can return to ASCII.
    private readonly CharsetShiftTracker? charsets = conPty ? new() : null;

    internal int StrippedByteCount { get; private set; }

    internal ReadOnlyMemory<byte> Process(ReadOnlyMemory<byte> input)
    {
        var output = ProcessCore(input);
        charsets?.Note(output.Span);
        return output;
    }

    private ReadOnlyMemory<byte> ProcessCore(ReadOnlyMemory<byte> input)
    {
        if (input.IsEmpty)
            return ReadOnlyMemory<byte>.Empty;

        if (pending.Count == 0 && TryProcessInputWithoutBuffering(input, out var directOutput))
            return directOutput;

        AppendPending(input.Span);

        var output = new List<byte>(pending.Count);
        while (pending.Count > 0)
        {
            var progressed = mode switch
            {
                FilterMode.LeadingInit => ProcessLeadingInit(output, out _),
                FilterMode.Passthrough => ProcessPassthrough(output, out _),
                FilterMode.AfterAlternateScreenExit => ProcessAfterAlternateScreenExit(output, out _),
                _ => false,
            };

            if (!progressed)
                break;
        }

        return output.Count == 0 ? ReadOnlyMemory<byte>.Empty : output.ToArray();
    }

    private bool TryProcessInputWithoutBuffering(ReadOnlyMemory<byte> input, out ReadOnlyMemory<byte> output)
    {
        output = ReadOnlyMemory<byte>.Empty;
        var span = input.Span;
        if (span.IndexOf(Esc) >= 0)
            return false;

        if (mode == FilterMode.Passthrough)
        {
            NoteDrawing(span);
            output = input.ToArray();
            return true;
        }

        if (mode == FilterMode.LeadingInit && IsPrintableUtf8Start(span[0]))
        {
            mode = FilterMode.Passthrough;
            output = input.ToArray();
            return true;
        }

        // A text-only read in a redraw can be held without building an output list.
        if (conPty && mode == FilterMode.AfterAlternateScreenExit && cleanupAwaitingRedraw
            && IsPrintableUtf8Start(span[0]) && cleanupBytesSeen + span.Length <= CleanupByteLimit)
        {
            AppendPending(span);
            return true;
        }

        return false;
    }

    /// <summary>
    /// The output held back, and after ConPTY output that leaves another set in GL or G0, SI and ESC ( B. Each step
    /// has a ConPTY of its own, which sends SI only before the next plain character, and after the step scenetake
    /// writes the next comment, prompt, and command itself (spec_pty.md → Character sets at the step end).
    /// </summary>
    internal ReadOnlyMemory<byte> Complete()
    {
        var held = pending.ToArray();
        pending.Clear();
        if (held.Length > 0)
            mode = FilterMode.Passthrough;
        if (charsets is null)
            return held;

        charsets.Note(held);
        var reset = charsets.Reset;
        if (reset.IsEmpty)
            return held;

        var output = new byte[held.Length + reset.Length];
        held.CopyTo(output, 0);
        reset.CopyTo(output.AsSpan(held.Length));
        return output;
    }

    private bool ProcessLeadingInit(List<byte> output, out bool incomplete)
    {
        incomplete = false;
        var first = pending[0];
        if (IsPrintableUtf8Start(first))
        {
            mode = FilterMode.Passthrough;
            AppendAndClear(output, pending);
            return true;
        }

        if (first == Esc)
        {
            if (!TryConsumeEscape(output, EscapeContext.LeadingInit, out incomplete))
            {
                if (incomplete && leadingBytesSeen + pending.Count > LeadingByteLimit)
                {
                    mode = FilterMode.Passthrough;
                    AppendAndClear(output, pending);
                    return true;
                }

                return false;
            }
        }
        else if (conPty && first is (byte)'\r' or (byte)'\n' or (byte)'\t')
        {
            // ConPTY's own: it moves to the row it starts at. Off Windows the program wrote them, as inline fzf does to
            // make room for its list.
            StripPending(1);
        }
        else
        {
            output.Add(first);
            pending.RemoveAt(0);
        }

        leadingBytesSeen++;
        if (mode == FilterMode.LeadingInit && leadingBytesSeen > LeadingByteLimit)
        {
            mode = FilterMode.Passthrough;
            AppendAndClear(output, pending);
        }

        return true;
    }

    private bool ProcessPassthrough(List<byte> output, out bool incomplete)
    {
        incomplete = false;

        var escIndex = pending.IndexOf(Esc);
        if (escIndex < 0)
        {
            NoteDrawing(CollectionsMarshal.AsSpan(pending));
            AppendAndClear(output, pending);
            return true;
        }

        if (escIndex > 0)
        {
            NoteDrawing(CollectionsMarshal.AsSpan(pending)[..escIndex]);
            AppendRange(output, pending, 0, escIndex);
            pending.RemoveRange(0, escIndex);
            return true;
        }

        return TryConsumeEscape(output, EscapeContext.Passthrough, out incomplete);
    }

    private bool ProcessAfterAlternateScreenExit(List<byte> output, out bool incomplete)
    {
        incomplete = false;
        var first = pending[0];
        if (IsPrintableUtf8Start(first))
        {
            if (TryFindCursorPositionCsiEnd(0, out var cursorCsiEnd, out var foundQuery))
            {
                if (conPty)
                    KeepRedrawText(output, cursorCsiEnd);
                else
                    StripPending(cursorCsiEnd);
                cleanupBytesSeen += cursorCsiEnd;
                return true;
            }

            if (foundQuery)
            {
                mode = FilterMode.Passthrough;
                return true;
            }

            // A read can stop in the first word, before the erase or cursor position that identifies the redraw.
            if (PendingEndsWithIncompleteCsi()
                || (((conPty && cleanupAwaitingRedraw) || pending.IndexOf(Esc) >= 0)
                    && cleanupBytesSeen + pending.Count <= CleanupByteLimit))
            {
                incomplete = true;
                return false;
            }

            mode = FilterMode.Passthrough;
            AppendAndClear(output, pending);
            return true;
        }

        if (first == Esc)
        {
            if (!TryConsumeEscape(output, EscapeContext.AfterAlternateScreenExit, out incomplete))
            {
                if (incomplete && cleanupBytesSeen + pending.Count > CleanupByteLimit)
                {
                    mode = FilterMode.Passthrough;
                    AppendAndClear(output, pending);
                    return true;
                }

                return false;
            }
        }
        else if (first is ShiftOut or ShiftIn || cleanupMovedCursor && first is (byte)'\r' or (byte)'\n')
        {
            // Line breaks after a forwarded move reach the row where the redraw will write.
            if (first == (byte)'\r')
                cleanupColumn = 1;
            output.Add(first);
            pending.RemoveAt(0);
        }
        else
        {
            // Any other byte than ESC, a line break or a tab included, is dropped one at a time.
            if (first == (byte)'\r')
                cleanupColumn = 1;
            else if (first == (byte)'\n')
                cleanupRow++;
            else
                cleanupPositionKnown = false;
            StripPending(1);
        }

        cleanupBytesSeen++;
        if (mode == FilterMode.AfterAlternateScreenExit && cleanupBytesSeen > CleanupByteLimit)
        {
            mode = FilterMode.Passthrough;
            AppendAndClear(output, pending);
        }

        return true;
    }

    private void AppendPending(ReadOnlySpan<byte> input)
    {
        pending.EnsureCapacity(pending.Count + input.Length);
        foreach (var value in input)
            pending.Add(value);
    }

    private bool TryConsumeEscape(List<byte> output, EscapeContext context, out bool incomplete)
    {
        incomplete = false;
        if (pending.Count < 2)
        {
            incomplete = true;
            return false;
        }

        return pending[1] switch
        {
            (byte)'[' => TryConsumeCsi(output, context, out incomplete),
            (byte)']' => TryConsumeOsc(output, context, out incomplete),
            _ => TryConsumeOtherEscape(output, out incomplete),
        };
    }

    private bool TryConsumeCsi(List<byte> output, EscapeContext context, out bool incomplete)
    {
        incomplete = false;
        var finalIndex = -1;
        for (var i = 2; i < pending.Count; i++)
        {
            var value = pending[i];
            if (value is >= 0x40 and <= 0x7E)
            {
                finalIndex = i;
                break;
            }
        }

        if (finalIndex < 0)
        {
            incomplete = true;
            return false;
        }

        var finalByte = pending[finalIndex];
        var length = finalIndex + 1;
        var parameterCount = CountCsiParameterBytes(finalIndex);
        byte[]? rentedParameters = null;
        Span<byte> parameterBuffer = parameterCount <= 128
            ? stackalloc byte[parameterCount]
            : rentedParameters = ArrayPool<byte>.Shared.Rent(parameterCount);
        var parameters = parameterBuffer[..parameterCount];
        CopyCsiParameters(finalIndex, parameters);

        try
        {
            if (IsAlternateScreenMode(finalByte, parameters, out var alternateEnabled))
            {
                AppendRange(output, pending, 0, length);
                pending.RemoveRange(0, length);
                // A program that leaves the alternate screen without drawing on it, as dialog does when it starts, goes on
                // to draw the main screen: what follows is its output.
                var drewNothing = onAlternateScreen && !drewOnAlternateScreen;
                if (onAlternateScreen != alternateEnabled)
                    drewOnAlternateScreen = false;
                onAlternateScreen = alternateEnabled;
                if (alternateEnabled || (drewNothing && !conPty))
                {
                    mode = FilterMode.Passthrough;
                }
                else
                {
                    mode = FilterMode.AfterAlternateScreenExit;
                    cleanupBytesSeen = 0;
                    cleanupPositionKnown = false;
                    cleanupColorsSet = false;
                    cleanupMovedCursor = false;
                    cleanupAwaitingRedraw = false;
                    cleanupSawErase = false;
                }
                return true;
            }

            // The program cleared the screen: the leading phase ends here (inheritsCursor).
            if (inheritsCursor && context == EscapeContext.LeadingInit && finalByte == (byte)'J' && parameters.SequenceEqual("2"u8))
            {
                mode = FilterMode.Passthrough;
                AppendRange(output, pending, 0, length);
                pending.RemoveRange(0, length);
                return true;
            }

            var conPtyCleanup = conPty && context == EscapeContext.AfterAlternateScreenExit;
            var restoresAttributes = conPtyCleanup && cleanupColorsSet && finalByte == (byte)'m';
            if (!restoresAttributes && ShouldStripCsi(finalByte, parameters, context))
            {
                if (context == EscapeContext.AfterAlternateScreenExit && finalByte is (byte)'H' or (byte)'f')
                {
                    // An erase followed by another position can close a redraw with no printable cells.
                    cleanupAwaitingRedraw = !cleanupPositionKnown || !cleanupSawErase;
                    cleanupSawErase = false;
                    (cleanupRow, cleanupColumn) = ReadPosition(parameters);
                    cleanupPositionKnown = true;
                    cleanupMovedCursor = false;
                }
                else if (conPtyCleanup && finalByte is (byte)'J' or (byte)'K')
                {
                    cleanupSawErase = true;
                }

                StrippedByteCount += length;
                pending.RemoveRange(0, length);
                return true;
            }

            // These moves need the row or column of the position removed from the redraw.
            if (conPtyCleanup && cleanupPositionKnown && finalByte is >= (byte)'A' and <= (byte)'G' or (byte)'d' or (byte)'`')
            {
                AppendPosition(output, cleanupRow, cleanupColumn);
                cleanupPositionKnown = false;
                cleanupMovedCursor = true;
            }
            if (cleanupMovedCursor && finalByte is >= (byte)'A' and <= (byte)'G' or (byte)'`')
                cleanupColumn = 0;
            if (context == EscapeContext.AfterAlternateScreenExit && finalByte == (byte)'m')
                cleanupColorsSet = SetsColors(parameters);

            AppendRange(output, pending, 0, length);
            pending.RemoveRange(0, length);
            return true;
        }
        finally
        {
            if (rentedParameters is not null)
                ArrayPool<byte>.Shared.Return(rentedParameters);
        }
    }

    // An OSC ends where CastOscFilter and the terminal end it: at BEL, CAN, SUB, or ESC \, which belong to it, or before
    // the ESC of another sequence. Ending only at BEL or ESC \ hid the text after an OSC that another sequence cut
    // short until a later BEL: up to the byte limits here, and in Passthrough until the step ended.
    private bool TryConsumeOsc(List<byte> output, EscapeContext context, out bool incomplete)
    {
        incomplete = false;
        for (var i = 2; i < pending.Count; i++)
        {
            int end;
            var value = pending[i];
            if (value is Bel or Can or Sub)
            {
                end = i + 1;
            }
            else if (value == Esc)
            {
                // ESC \ ends it, and any other ESC starts the next sequence. Which one it is needs the next byte.
                if (i + 1 >= pending.Count)
                    break;
                end = pending[i + 1] == (byte)'\\' ? i + 2 : i;
            }
            else
            {
                continue;
            }

            if (context == EscapeContext.Passthrough)
            {
                AppendRange(output, pending, 0, end);
                pending.RemoveRange(0, end);
                return true;
            }

            StripPending(end);
            return true;
        }

        incomplete = true;
        return false;
    }

    // ESC, intermediates 0x20-0x2F, and a final byte. ESC ( 0 is one of three bytes: taking only two left its 0 behind as
    // text, and ESC ( B after an alternate screen showed a B.
    private bool TryConsumeOtherEscape(List<byte> output, out bool incomplete)
    {
        incomplete = false;
        var final = 1;
        while (final < pending.Count && pending[final] is >= 0x20 and <= 0x2F)
            final++;
        if (final >= pending.Count)
        {
            incomplete = true;
            return false;
        }

        // Malformed: the two bytes alone, as a sequence without intermediates.
        var length = pending[final] is >= 0x30 and <= 0x7E ? final + 1 : 2;
        // A character set chosen while the cleanup goes on is the one the text after it is drawn with.
        var choosesCharset = length > 2 && pending[1] is (byte)'(' or (byte)')' or (byte)'*' or (byte)'+' or (byte)'-' or (byte)'.' or (byte)'/';
        if (mode == FilterMode.AfterAlternateScreenExit && !choosesCharset)
        {
            StripPending(length);
            return true;
        }

        AppendRange(output, pending, 0, length);
        pending.RemoveRange(0, length);
        return true;
    }

    private void NoteDrawing(ReadOnlySpan<byte> text)
    {
        if (onAlternateScreen && !drewOnAlternateScreen && text.IndexOfAnyExceptInRange((byte)0, (byte)0x1F) >= 0)
            drewOnAlternateScreen = true;
    }

    private int CountCsiParameterBytes(int finalIndex)
    {
        var count = 0;
        for (var i = 2; i < finalIndex; i++)
        {
            if (pending[i] is >= 0x30 and <= 0x3F)
                count++;
        }

        return count;
    }

    private void CopyCsiParameters(int finalIndex, Span<byte> destination)
    {
        var offset = 0;
        for (var i = 2; i < finalIndex; i++)
        {
            if (pending[i] is >= 0x30 and <= 0x3F)
                destination[offset++] = pending[i];
        }
    }

    private bool ShouldStripCsi(byte finalByte, ReadOnlySpan<byte> parameters, EscapeContext context)
    {
        if (context == EscapeContext.Passthrough)
            return false;

        if (finalByte == (byte)'J' && IsOneOf(parameters, ""u8, "0"u8, "1"u8, "2"u8))
            return true;

        if (context == EscapeContext.AfterAlternateScreenExit && finalByte == (byte)'K')
            return true;

        if ((finalByte == (byte)'H' || finalByte == (byte)'f') && !parameters.StartsWith("?"u8))
            return true;

        if (finalByte == (byte)'m' && IsOneOf(parameters, ""u8, "0"u8))
            return true;

        // A cursor position query. ConPTY sends it first when it starts at the recording's cursor
        // (InheritCursor); scenetake has already answered it, and a player has nothing to answer.
        if (!keepCursorQueries && finalByte == (byte)'n' && parameters.SequenceEqual("6"u8))
            return true;

        return IsStripPrivateMode(finalByte, parameters);
    }

    private static bool IsStripPrivateMode(byte finalByte, ReadOnlySpan<byte> parameters)
    {
        if (finalByte is not ((byte)'h' or (byte)'l') || !parameters.StartsWith("?"u8))
            return false;

        var anyMode = false;
        foreach (var mode in SplitModes(parameters[1..]))
        {
            anyMode = true;
            if (!IsOneOf(mode, "12"u8, "25"u8, "9001"u8, "1004"u8, "2004"u8))
                return false;
        }

        return anyMode;
    }

    private static bool IsAlternateScreenMode(byte finalByte, ReadOnlySpan<byte> parameters, out bool enabled)
    {
        enabled = finalByte == (byte)'h';
        if (finalByte is not ((byte)'h' or (byte)'l') || !parameters.StartsWith("?"u8))
            return false;

        foreach (var mode in SplitModes(parameters[1..]))
        {
            if (IsOneOf(mode, "1049"u8, "47"u8, "1047"u8))
                return true;
        }

        return false;
    }

    private static bool IsOneOf(ReadOnlySpan<byte> value, ReadOnlySpan<byte> first, ReadOnlySpan<byte> second) =>
        value.SequenceEqual(first) || value.SequenceEqual(second);

    private static bool IsOneOf(ReadOnlySpan<byte> value, ReadOnlySpan<byte> first, ReadOnlySpan<byte> second, ReadOnlySpan<byte> third) =>
        value.SequenceEqual(first) || value.SequenceEqual(second) || value.SequenceEqual(third);

    private static bool IsOneOf(ReadOnlySpan<byte> value, ReadOnlySpan<byte> first, ReadOnlySpan<byte> second, ReadOnlySpan<byte> third, ReadOnlySpan<byte> fourth) =>
        value.SequenceEqual(first) || value.SequenceEqual(second) || value.SequenceEqual(third) || value.SequenceEqual(fourth);

    private static bool IsOneOf(ReadOnlySpan<byte> value, ReadOnlySpan<byte> first, ReadOnlySpan<byte> second, ReadOnlySpan<byte> third, ReadOnlySpan<byte> fourth, ReadOnlySpan<byte> fifth) =>
        value.SequenceEqual(first) || value.SequenceEqual(second) || value.SequenceEqual(third) || value.SequenceEqual(fourth) || value.SequenceEqual(fifth);

    private static ModeSplitEnumerable SplitModes(ReadOnlySpan<byte> modes) => new(modes);

    private readonly ref struct ModeSplitEnumerable
    {
        private readonly ReadOnlySpan<byte> modes;

        public ModeSplitEnumerable(ReadOnlySpan<byte> modes)
        {
            this.modes = modes;
        }

        public ModeSplitEnumerator GetEnumerator() => new(modes);
    }

    private ref struct ModeSplitEnumerator
    {
        private ReadOnlySpan<byte> remaining;

        public ModeSplitEnumerator(ReadOnlySpan<byte> modes)
        {
            remaining = modes;
            Current = ReadOnlySpan<byte>.Empty;
        }

        public ReadOnlySpan<byte> Current { get; private set; }

        public bool MoveNext()
        {
            while (true)
            {
                if (remaining.IsEmpty)
                    return false;

                var separator = remaining.IndexOf((byte)';');
                var mode = separator < 0 ? remaining : remaining[..separator];
                remaining = separator < 0 ? ReadOnlySpan<byte>.Empty : remaining[(separator + 1)..];
                mode = TrimAsciiWhitespace(mode);
                if (mode.IsEmpty)
                    continue;

                Current = mode;
                return true;
            }
        }
    }

    private static ReadOnlySpan<byte> TrimAsciiWhitespace(ReadOnlySpan<byte> value)
    {
        var start = 0;
        var end = value.Length - 1;
        while (start <= end && value[start] is (byte)' ' or (byte)'\t')
            start++;
        while (end >= start && value[end] is (byte)' ' or (byte)'\t')
            end--;

        return value[start..(end + 1)];
    }

    private void StripPending(int length)
    {
        StrippedByteCount += length;
        pending.RemoveRange(0, length);
    }

    /// <summary>
    /// Keeps the text of ConPTY's redraw of the main screen, which the pending output holds up to the cursor position
    /// that ends it (<paramref name="end"/>), and leaves out its erases. ConPTY draws every row again after an alternate
    /// screen: the rows it knows with their text, such as the line fzf prints when it leaves the screen, and an erase on
    /// every row, since it does not know what earlier steps left there. The text goes where the cleanup put the cursor,
    /// and the line breaks after the last text are left out with the erases, since the position at the end moves the
    /// cursor anyway. The spaces that start a row are blank cells to ConPTY for the same reason, such as where the
    /// recording drew the prompt: they move the cursor instead, or go with the row when nothing else is on it. A redraw
    /// that draws nothing then goes as a whole, as one without text does.
    /// </summary>
    private void KeepRedrawText(List<byte> output, int end)
    {
        var outputStart = output.Count;
        var initialColorsSet = cleanupColorsSet;
        var drew = false;
        if (cleanupPositionKnown)
            AppendPosition(output, cleanupRow, cleanupColumn);

        var finalStart = pending.LastIndexOf(Esc, end - 1);
        var breaksStart = -1;
        var atRowStart = (cleanupPositionKnown || cleanupMovedCursor) && cleanupColumn == 1;
        var heldSpaces = 0;
        for (var i = 0; i < finalStart;)
        {
            var value = pending[i];
            if (value is (byte)'\r' or (byte)'\n')
            {
                StrippedByteCount += heldSpaces;
                heldSpaces = 0;
                atRowStart = true;
                if (breaksStart < 0)
                    breaksStart = i;
                i++;
                continue;
            }

            if (value == (byte)' ' && atRowStart && !cleanupColorsSet)
            {
                heldSpaces++;
                i++;
                continue;
            }

            var length = 1;
            var colors = false;
            if (value == Esc && i + 1 < finalStart && pending[i + 1] == (byte)'[')
            {
                var csiEnd = i + 2;
                while (csiEnd < finalStart && pending[csiEnd] is < 0x40 or > 0x7E)
                    csiEnd++;
                if (csiEnd < finalStart)
                {
                    length = csiEnd + 1 - i;
                    if (pending[csiEnd] is (byte)'K' or (byte)'J' or (byte)'X')
                    {
                        StrippedByteCount += length;
                        i += length;
                        continue;
                    }

                    colors = pending[csiEnd] == (byte)'m';
                }
            }

            if (breaksStart >= 0)
            {
                AppendBreaks(output, breaksStart, i);
                breaksStart = -1;
            }

            if (heldSpaces > 0)
            {
                AppendCursorForward(output, heldSpaces);
                StrippedByteCount += heldSpaces;
                heldSpaces = 0;
            }

            // A color sequence draws nothing, so the spaces after it may still start the row.
            if (colors)
                cleanupColorsSet = SetsColors(CollectionsMarshal.AsSpan(pending)[(i + 2)..(i + length - 1)]);
            else
                atRowStart = false;
            drew |= length == 1;

            AppendRange(output, pending, i, length);
            i += length;
        }

        StrippedByteCount += heldSpaces;
        if (breaksStart >= 0)
            StrippedByteCount += CountBreaks(breaksStart, finalStart);

        if (drew)
        {
            AppendRange(output, pending, finalStart, end - finalStart);
        }
        else
        {
            StrippedByteCount += end - finalStart;
            cleanupColorsSet = initialColorsSet;
            output.RemoveRange(outputStart, output.Count - outputStart);
        }

        var parameters = CollectionsMarshal.AsSpan(pending)[(finalStart + 2)..(end - 1)];
        (cleanupRow, cleanupColumn) = ReadPosition(parameters);
        cleanupPositionKnown = true;
        cleanupMovedCursor = false;
        cleanupAwaitingRedraw = false;
        cleanupSawErase = false;
        pending.RemoveRange(0, end);
    }

    // The line breaks from start to end, with the erases between them left out.
    private void AppendBreaks(List<byte> output, int start, int end)
    {
        for (var i = start; i < end; i++)
        {
            if (pending[i] is (byte)'\r' or (byte)'\n')
                output.Add(pending[i]);
        }
    }

    private int CountBreaks(int start, int end)
    {
        var count = 0;
        for (var i = start; i < end; i++)
        {
            if (pending[i] is (byte)'\r' or (byte)'\n')
                count++;
        }

        return count;
    }

    /// <summary>The 1-based row and column of a cursor position's parameters (<c>CSI row ; column H</c>).</summary>
    private static (int Row, int Column) ReadPosition(ReadOnlySpan<byte> parameters)
    {
        var separator = parameters.IndexOf((byte)';');
        var row = ReadNumber(separator < 0 ? parameters : parameters[..separator]);
        var column = separator < 0 ? 1 : ReadNumber(parameters[(separator + 1)..]);
        return (row, column);

        static int ReadNumber(ReadOnlySpan<byte> digits)
        {
            var value = 0;
            foreach (var digit in digits)
            {
                if (digit is < (byte)'0' or > (byte)'9')
                    break;
                value = Math.Min(value * 10 + (digit - '0'), 9999);
            }

            return Math.Max(value, 1);
        }
    }

    private static void AppendPosition(List<byte> output, int row, int column)
    {
        Span<byte> text = stackalloc byte[16];
        text[0] = Esc;
        text[1] = (byte)'[';
        var length = 2;
        if (row != 1 || column != 1)
        {
            row.TryFormat(text[length..], out var written, default, CultureInfo.InvariantCulture);
            length += written;
            text[length++] = (byte)';';
            column.TryFormat(text[length..], out written, default, CultureInfo.InvariantCulture);
            length += written;
        }

        text[length++] = (byte)'H';
        foreach (var value in text[..length])
            output.Add(value);
    }

    // Whether SGR parameters leave colors or attributes set: anything but CSI m and CSI 0 m.
    private static bool SetsColors(ReadOnlySpan<byte> parameters) =>
        parameters.IndexOfAnyExcept((byte)'0', (byte)';') >= 0;

    // CSI n C: the cursor moves n columns right, and the cells it passes keep what they show.
    private static void AppendCursorForward(List<byte> output, int count)
    {
        Span<byte> text = stackalloc byte[16];
        text[0] = Esc;
        text[1] = (byte)'[';
        count.TryFormat(text[2..], out var written, default, CultureInfo.InvariantCulture);
        var length = 2 + written;
        text[length++] = (byte)'C';
        foreach (var value in text[..length])
            output.Add(value);
    }

    private static bool IsPrintableUtf8Start(byte value) =>
        value != Esc && value != 0x7F && (value >= 0x20 || value >= 0x80);

    private bool TryFindCursorPositionCsiEnd(int startIndex, out int endIndex, out bool foundQuery)
    {
        endIndex = 0;
        foundQuery = false;
        for (var i = startIndex; i < pending.Count; i++)
        {
            if (pending[i] != Esc || i + 1 >= pending.Count || pending[i + 1] != (byte)'[')
                continue;

            var finalIndex = -1;
            for (var j = i + 2; j < pending.Count; j++)
            {
                var value = pending[j];
                if (value is >= 0x40 and <= 0x7E)
                {
                    finalIndex = j;
                    break;
                }
            }

            if (finalIndex < 0)
                return false;

            if (!conPty && pending[finalIndex] == (byte)'n')
            {
                foundQuery = true;
                return false;
            }

            if (pending[finalIndex] is (byte)'H' or (byte)'f' && !CsiParametersStartWithPrivate(i + 2, finalIndex))
            {
                endIndex = finalIndex + 1;
                return true;
            }

            i = finalIndex;
        }

        return false;
    }

    private bool CsiParametersStartWithPrivate(int start, int finalIndex)
    {
        for (var i = start; i < finalIndex; i++)
        {
            if (pending[i] == (byte)'?')
                return true;
        }

        return false;
    }

    private bool PendingEndsWithIncompleteCsi()
    {
        var escIndex = pending.LastIndexOf(Esc);
        if (escIndex < 0 || escIndex + 1 >= pending.Count || pending[escIndex + 1] != (byte)'[')
            return false;

        for (var i = escIndex + 2; i < pending.Count; i++)
        {
            if (pending[i] is >= 0x40 and <= 0x7E)
                return false;
        }

        return true;
    }

    private static void AppendAndClear(List<byte> output, List<byte> source)
    {
        AppendRange(output, source, 0, source.Count);
        source.Clear();
    }

    private static void AppendRange(List<byte> output, List<byte> source, int start, int length)
    {
        output.EnsureCapacity(output.Count + length);
        for (var i = 0; i < length; i++)
            output.Add(source[start + i]);
    }

    private enum FilterMode
    {
        LeadingInit,
        Passthrough,
        AfterAlternateScreenExit,
    }

    private enum EscapeContext
    {
        LeadingInit,
        Passthrough,
        AfterAlternateScreenExit,
    }
}
