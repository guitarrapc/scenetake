using Scenetake.Core;

namespace Scenetake;

/// <summary>
/// Whether a PTY step's program has put its terminal in application cursor mode (DECCKM, <c>CSI ? 1 h</c>). A terminal
/// then sends the arrows, Home, and End as ESC O and a letter, and a program that reads its keys from terminfo, as every
/// curses program does, knows them only in that form (spec_pty.md → Key names). On Windows too: ConPTY hands the mode
/// change on, gives a program that reads VT input the keys as they are written, and reads either form as a key press for
/// any other program.
/// </summary>
internal sealed class CursorKeyMode
{
    // Longer parameters are no mode change that a program writes.
    private const int MaxParameters = 64;

    private readonly byte[] parameters = new byte[MaxParameters];
    private int length;
    private State state;
    // Set where the output is read, and read where the keys are written.
    private volatile bool application;

    private enum State
    {
        Ground,
        Escape,
        Csi,
    }

    /// <summary>Whether the program's output so far leaves the terminal in application cursor mode.</summary>
    internal bool Application => application;

    /// <summary>Follows the program's output, whose sequences may be cut anywhere between two reads.</summary>
    internal void Append(ReadOnlySpan<byte> output)
    {
        while (!output.IsEmpty)
        {
            if (state == State.Ground)
            {
                // A string such as an OSC holds no ESC of its own: the first one ends it, as on a terminal.
                var escape = output.IndexOf((byte)0x1B);
                if (escape < 0)
                    return;

                output = output[(escape + 1)..];
                state = State.Escape;
                continue;
            }

            Feed(output[0]);
            output = output[1..];
        }
    }

    /// <summary>What the terminal sends now for a key that sends <paramref name="keyText"/> in normal cursor mode.</summary>
    internal string TextOf(string keyText) => application ? ScenarioCast.ApplicationCursorText(keyText) : keyText;

    private void Feed(byte b)
    {
        // ESC starts a new sequence anywhere. CAN and SUB cut the one in progress off.
        if (b == 0x1B)
        {
            state = State.Escape;
            return;
        }

        if (b is 0x18 or 0x1A)
        {
            state = State.Ground;
            return;
        }

        if (state == State.Escape)
        {
            length = 0;
            state = b == '[' ? State.Csi : State.Ground;
            // RIS resets the terminal.
            if (b == 'c')
                application = false;
            return;
        }

        if (b is >= 0x40 and <= 0x7E)
        {
            ApplyCsi(b);
            state = State.Ground;
        }
        else if (b >= 0x20)
        {
            if (length < MaxParameters)
                parameters[length] = b;
            length++;
        }
    }

    private void ApplyCsi(byte command)
    {
        if (length is 0 or > MaxParameters)
            return;

        var text = parameters.AsSpan(0, length);
        // DECSTR, the soft reset.
        if (command == 'p' && text.SequenceEqual("!"u8))
        {
            application = false;
            return;
        }

        if (command is not ((byte)'h' or (byte)'l') || text[0] != '?')
            return;

        // One sequence can set several modes.
        foreach (var range in text[1..].Split((byte)';'))
        {
            if (text[1..][range].SequenceEqual("1"u8))
                application = command == 'h';
        }
    }
}
