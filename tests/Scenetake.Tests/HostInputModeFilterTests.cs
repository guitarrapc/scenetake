using System.Text;

namespace Scenetake.Tests;

// An interactive step's output reaches the console scenetake runs in without ConPTY's win32-input-mode request
// (.github/docs/specs/spec_pty.md → Interactive PTY). With it, the console sends a click or focus report as separate keys,
// and the program reads an Esc key: fzf quit at a click on 2026-12-04.

public sealed class HostInputModeFilterTests
{
    [Test]
    public async Task TakesTheRequestOut() => await Assert.That(HostInputModeFilterCases.TakesTheRequestOut()).IsTrue();

    [Test]
    public async Task TakesItOutWhereverAReadEnds() => await Assert.That(HostInputModeFilterCases.TakesItOutWhereverAReadEnds()).IsTrue();

    [Test]
    public async Task OtherSequencesStay() => await Assert.That(HostInputModeFilterCases.OtherSequencesStay()).IsTrue();
}

internal static class HostInputModeFilterCases
{
    private static string Shown(params string[] reads)
    {
        var filter = new HostInputModeFilter();
        var shown = new StringBuilder();
        foreach (var read in reads)
            shown.Append(Encoding.UTF8.GetString(filter.Filter(Encoding.UTF8.GetBytes(read)).Span));
        shown.Append(Encoding.UTF8.GetString(filter.Flush().Span));
        return shown.ToString();
    }

    private static bool Same(string what, string expected, string actual)
    {
        if (expected == actual)
            return true;

        Console.Error.WriteLine($"  {what}: expected <{Visible(expected)}>, got <{Visible(actual)}>");
        return false;
    }

    private static string Visible(string text) => text.Replace("\e", "ESC", StringComparison.Ordinal);

    internal static bool TakesTheRequestOut()
    {
        // ConPTY's first output asks for the mode and for focus reports, and its last one resets both.
        var ok = Same("at the start", "\e[?1004hfzf", Shown("\e[?9001h\e[?1004hfzf"))
            & Same("at the end", "done\e[?1004l", Shown("done\e[?9001l\e[?1004l"))
            & Same("twice in a read", "ab", Shown("\e[?9001ha\e[?9001lb"))
            & Same("over three reads", "\e[?1004h", Shown("\e[?9", "00", "1h\e[?1004h"));

        // Output without a request is shown as it was read, with no copy.
        var filter = new HostInputModeFilter();
        ReadOnlyMemory<byte> plain = Encoding.UTF8.GetBytes("plain \e[31mred\e[m");
        if (!filter.Filter(plain).Equals(plain))
        {
            Console.Error.WriteLine("  output without a request was copied");
            ok = false;
        }

        return ok;
    }

    internal static bool TakesItOutWhereverAReadEnds()
    {
        const string output = "x\e[?9001h\e[?1004h\e[2Jy\e[?9001l";
        const string expected = "x\e[?1004h\e[2Jy";
        var ok = true;
        for (var cut = 0; cut <= output.Length; cut++)
            ok &= Same($"cut at {cut}", expected, Shown(output[..cut], output[cut..]));

        var bytes = new string[output.Length];
        for (var i = 0; i < output.Length; i++)
            bytes[i] = output[i].ToString();
        return ok & Same("one byte a read", expected, Shown(bytes));
    }

    internal static bool OtherSequencesStay()
    {
        // Another mode, a list of modes, and a sequence that only starts like the request are the program's.
        return Same("a longer mode", "\e[?90011h", Shown("\e[?90011h"))
            & Same("a list of modes", "\e[?9001;1004h", Shown("\e[?9001;1004h"))
            & Same("a shorter mode", "\e[?900h", Shown("\e[?900h"))
            & Same("cursor keys", "\e[?1h", Shown("\e[?1h"))
            & Same("a held start that turns out to be color", "abc\e[31m", Shown("abc\e[", "31m"))
            & Same("a held start at the end of the output", "abc\e[?9001", Shown("abc\e[?9001"))
            & Same("ESC twice", "\e\e[?1004h", Shown("\e", "\e[?9001h\e[?1004h"));
    }
}
