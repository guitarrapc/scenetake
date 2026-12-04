namespace Scenetake;

/// <summary>
/// Takes ConPTY's request for win32-input-mode (<c>CSI ? 9001 h</c>, and its reset with <c>l</c>) out of an interactive
/// step's output before scenetake shows that output in the console it runs in (spec_pty.md → Interactive PTY).
/// </summary>
/// <remarks>
/// The console honors the request and then sends each key as one record of that mode. A terminal whose click or focus
/// report the console reads as typed keys, such as the Claude desktop app's terminal, then reaches the program as an Esc
/// key and the rest as text: fzf quits, and vim leaves insert mode. Plain VT input, which ConPTY reads too, keeps such a
/// report in one piece. The cast keeps the output as the program wrote it. Only the form ConPTY writes is taken out.
/// </remarks>
internal sealed class HostInputModeFilter
{
    private static ReadOnlySpan<byte> Request => "\e[?9001"u8;

    // The start of a request at the end of one read, held back until the next read shows how it ends.
    private readonly byte[] held = new byte[Request.Length];
    private int heldLength;

    /// <summary>
    /// The bytes of <paramref name="output"/> to show, after what an earlier read held back. A request cut between two
    /// reads is taken out too. Output without a request is returned as it is.
    /// </summary>
    internal ReadOnlyMemory<byte> Filter(ReadOnlyMemory<byte> output)
    {
        var span = output.Span;
        if (heldLength == 0 && span.IndexOf(Request) < 0 && HeldStartLength(span) == 0)
            return output;

        var input = new byte[heldLength + span.Length];
        held.AsSpan(0, heldLength).CopyTo(input);
        span.CopyTo(input.AsSpan(heldLength));
        heldLength = 0;

        var shown = new byte[input.Length];
        var written = 0;
        ReadOnlySpan<byte> rest = input;
        while (true)
        {
            var at = rest.IndexOf(Request);
            // A request whose final byte is not here yet is held back below.
            if (at < 0 || at + Request.Length == rest.Length)
                break;

            var end = at + Request.Length;
            if (rest[end] is (byte)'h' or (byte)'l')
            {
                rest[..at].CopyTo(shown.AsSpan(written));
                written += at;
                rest = rest[(end + 1)..];
            }
            else
            {
                // Another mode, such as CSI ? 90011 h, or a list of modes, stays.
                rest[..end].CopyTo(shown.AsSpan(written));
                written += end;
                rest = rest[end..];
            }
        }

        var start = HeldStartLength(rest);
        rest[..^start].CopyTo(shown.AsSpan(written));
        written += rest.Length - start;
        rest[^start..].CopyTo(held);
        heldLength = start;
        return shown.AsMemory(0, written);
    }

    /// <summary>What is still held back when the output ends: it was no request.</summary>
    internal ReadOnlyMemory<byte> Flush()
    {
        var rest = held.AsSpan(0, heldLength).ToArray();
        heldLength = 0;
        return rest;
    }

    // The length of the longest end of output that is the start of a request, up to the whole CSI ? 9001.
    private static int HeldStartLength(ReadOnlySpan<byte> output)
    {
        for (var length = Math.Min(Request.Length, output.Length); length > 0; length--)
        {
            if (output[^length..].SequenceEqual(Request[..length]))
                return length;
        }

        return 0;
    }
}
