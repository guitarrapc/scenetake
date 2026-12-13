namespace Scenetake.Core;

/// <summary>
/// Follows which set a PTY step's output leaves in GL, and what it leaves in G0, so that the step can end with
/// ASCII again (spec_pty.md → Character sets at the step end). ConPTY sends SI only before the next plain
/// character, so a program that ends with soft font characters leaves GL on G1. scenetake then writes the next
/// step's comment, prompt, and command in that set. DEC line drawing does not do this: ConPTY sends it as Unicode.
/// </summary>
internal sealed class CharsetShiftTracker
{
    private const byte Esc = 0x1B;
    private const byte Bel = 0x07;
    private const byte ShiftOut = 0x0E;
    private const byte ShiftIn = 0x0F;
    private const byte Can = 0x18;
    private const byte Sub = 0x1A;

    private State _state;
    private bool _g0Designation;
    private bool _g0Ascii = true;
    private bool _glShifted;

    private enum State : byte
    {
        Text,
        Escape,
        // ESC ( and its intermediates: G0 is being designated.
        DesignateG0,
        // ESC ), *, +, -, ., /: another set is being designated.
        DesignateOther,
        // ESC and an intermediate other than a designation, such as ESC # 8.
        EscapeIntermediate,
        Csi,
        // DCS, OSC, SOS, PM, APC: their strings end at ST, BEL, CAN, or SUB.
        ControlString,
        ControlStringEscape,
    }

    /// <summary>The bytes to append so that the text after this output is plain ASCII, or empty when it already is.</summary>
    internal ReadOnlySpan<byte> Reset => (_glShifted, _g0Ascii) switch
    {
        (false, true) => [],
        (true, true) => [ShiftIn],
        (false, false) => "\u001b(B"u8,
        (true, false) => "\u000f\u001b(B"u8,
    };

    /// <summary>
    /// What <paramref name="text"/> leaves for the text after it: 0 when that text draws as ASCII. Bit 0 is another
    /// set in GL, and bit 1 a set other than ASCII in G0. Recording again compares it, because the screens of a
    /// step do not show it, and the steps after it do.
    /// </summary>
    internal static int EndState(string text)
    {
        var tracker = new CharsetShiftTracker();
        var chars = text.AsSpan();
        while (!chars.IsEmpty)
        {
            if (tracker._state == State.Text)
            {
                var at = chars.IndexOfAny('\u001b', '\u000e', '\u000f');
                if (at < 0)
                    break;
                chars = chars[at..];
            }

            // Every byte that counts is ASCII. Other characters are text, or inside a sequence as UTF-8 bytes are.
            var c = chars[0];
            ReadOnlySpan<byte> one = [c <= '\u007f' ? (byte)c : (byte)0x80];
            tracker.Note(one);
            chars = chars[1..];
        }

        return (tracker._glShifted ? 1 : 0) | (tracker._g0Ascii ? 0 : 2);
    }

    internal void Note(ReadOnlySpan<byte> bytes)
    {
        while (!bytes.IsEmpty)
        {
            if (_state == State.Text)
            {
                var at = bytes.IndexOfAny(Esc, ShiftOut, ShiftIn);
                if (at < 0)
                    return;
                var b = bytes[at];
                bytes = bytes[(at + 1)..];
                if (b == ShiftOut)
                    _glShifted = true;
                else if (b == ShiftIn)
                    _glShifted = false;
                else
                    _state = State.Escape;
                continue;
            }

            NoteSequenceByte(bytes[0]);
            bytes = bytes[1..];
        }
    }

    private void NoteSequenceByte(byte b)
    {
        // CAN and SUB cancel any sequence, and ESC starts another one, as in a terminal.
        if (b is Can or Sub)
        {
            _state = State.Text;
            return;
        }

        switch (_state)
        {
            case State.Escape:
                _state = b switch
                {
                    (byte)'(' => State.DesignateG0,
                    (byte)')' or (byte)'*' or (byte)'+' or (byte)'-' or (byte)'.' or (byte)'/' => State.DesignateOther,
                    (byte)'[' => State.Csi,
                    (byte)'P' or (byte)']' or (byte)'X' or (byte)'^' or (byte)'_' => State.ControlString,
                    Esc => State.Escape,
                    >= 0x20 and <= 0x2F => State.EscapeIntermediate,
                    _ => State.Text,
                };
                if (_state == State.DesignateG0)
                    _g0Designation = false;
                else if (b == (byte)'c')
                {
                    // RIS resets the sets and GL.
                    _g0Ascii = true;
                    _glShifted = false;
                }
                else if (b is (byte)'n' or (byte)'o')
                {
                    // LS2 and LS3 put G2 or G3 into GL.
                    _glShifted = true;
                }

                break;
            case State.DesignateG0:
                if (b is >= 0x20 and <= 0x2F)
                {
                    _g0Designation = true;
                }
                else if (b is >= 0x30 and <= 0x7E)
                {
                    // ESC ( B is ASCII. A final with an intermediate, such as ESC ( SP @, names another set.
                    _g0Ascii = b == (byte)'B' && !_g0Designation;
                    _state = State.Text;
                }
                else
                {
                    _state = b == Esc ? State.Escape : State.Text;
                }

                break;
            case State.DesignateOther:
            case State.EscapeIntermediate:
                if (b is < 0x20 or > 0x2F)
                    _state = b == Esc ? State.Escape : State.Text;
                break;
            case State.Csi:
                if (b is >= 0x40 and <= 0x7E)
                    _state = State.Text;
                else if (b == Esc)
                    _state = State.Escape;
                break;
            case State.ControlString:
                if (b == Esc)
                    _state = State.ControlStringEscape;
                else if (b == Bel)
                    _state = State.Text;
                break;
            case State.ControlStringEscape:
                // ESC \ ends the string. Any other ESC ends it too and starts a sequence of its own.
                if (b == (byte)'\\')
                {
                    _state = State.Text;
                }
                else
                {
                    _state = State.Escape;
                    NoteSequenceByte(b);
                }

                break;
        }
    }
}
