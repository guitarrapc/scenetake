using System.Text;

namespace Scenetake.Tests;

// Which form the arrow keys go out in (.github/docs/specs/spec_pty.md → Key names). A program that reads them is recorded in
// StepInputTests.

public sealed class CursorKeyModeTests
{
    [Test]
    public async Task FollowsTheMode() => await Assert.That(CursorKeyModeCases.FollowsTheMode()).IsTrue();

    [Test]
    public async Task ReadsSequencesAcrossReads() => await Assert.That(CursorKeyModeCases.ReadsSequencesAcrossReads()).IsTrue();

    [Test]
    public async Task OnlyCursorKeysChange() => await Assert.That(CursorKeyModeCases.OnlyCursorKeysChange()).IsTrue();
}

internal static class CursorKeyModeCases
{
    private static bool Expect(bool condition, string message)
    {
        if (!condition)
            Console.Error.WriteLine($"  {message}");
        return condition;
    }

    private static bool ModeAfter(string output)
    {
        var mode = new CursorKeyMode();
        mode.Append(Encoding.UTF8.GetBytes(output));
        return mode.Application;
    }

    internal static bool FollowsTheMode()
    {
        var ok = Expect(!ModeAfter(""), "normal at first");
        // Set and reset, alone and among other modes, as ncurses and less write them.
        foreach (var on in new[] { "\u001b[?1h", "x\u001b[?1049h\u001b[22;0;0t\u001b[?1h\u001b=text", "\u001b[?25;1h", "\u001b[?1;2004h", "\u001b[?1l\u001b[?1h", "\u001b]0;title\u0007\u001b[?1h", "\u001b]0;open\u001b[?1h" })
            ok &= Expect(ModeAfter(on), $"on after {Show(on)}");
        foreach (var off in new[] { "\u001b[?1h\u001b[?1l", "\u001b[?1h\u001b[?1;25l", "\u001b[?1h\u001bc", "\u001b[?1h\u001b[!p" })
            ok &= Expect(!ModeAfter(off), $"off after {Show(off)}");
        // Another mode, the ANSI mode 1, the keypad, text that only looks like the sequence, and a sequence cut off.
        foreach (var other in new[] { "\u001b[?12h", "\u001b[?1049h", "\u001b[?21h", "\u001b[1h", "\u001b[h", "\u001b=", "[?1h", "\u001b[?1\u0018h", "\u001b[?1\u001b[0mh", "\u001b[?1m" })
            ok &= Expect(!ModeAfter(other), $"still normal after {Show(other)}");
        foreach (var other in new[] { "\u001b[?1h\u001b[?25l", "\u001b[?1h\u001b[p", "\u001b[?1h\u001b[0m\u001b[H", "\u001b[?1h\u001b(B" })
            ok &= Expect(ModeAfter(other), $"still on after {Show(other)}");
        // Parameters longer than any program writes are read over, and the sequence after them is not.
        return ok
            & Expect(!ModeAfter("\u001b[?" + new string('1', 500) + ";1h"), "long parameters")
            & Expect(ModeAfter("\u001b[?" + new string('1', 500) + "h\u001b[?1h"), "a sequence after long parameters");
    }

    internal static bool ReadsSequencesAcrossReads()
    {
        var output = Encoding.UTF8.GetBytes("日本\u001b[?25l\u001b[?1h\u001b=menu");
        for (var cut = 0; cut <= output.Length; cut++)
        {
            var mode = new CursorKeyMode();
            mode.Append(output.AsSpan(0, cut));
            mode.Append(output.AsSpan(cut));
            if (!Expect(mode.Application, $"cut at {cut}"))
                return false;
        }

        var single = new CursorKeyMode();
        foreach (var b in output)
            single.Append([b]);
        return Expect(single.Application, "a byte at a time");
    }

    internal static bool OnlyCursorKeysChange()
    {
        var normal = new CursorKeyMode();
        var application = new CursorKeyMode();
        application.Append("\u001b[?1h"u8);
        var changed = new List<string>();
        var ok = true;
        foreach (var name in ScenarioCast.KeyNames)
        {
            var text = ScenarioCast.KeyText(name)!;
            ok &= Expect(normal.TextOf(text) == text, $"{name} in normal mode");
            if (application.TextOf(text) is var sent && sent != text)
                changed.Add($"{name}={sent[1..]}");
        }

        return ok
            & Expect(changed.Order(StringComparer.Ordinal).SequenceEqual(["down=OB", "end=OF", "home=OH", "left=OD", "right=OC", "up=OA"]), string.Join(" ", changed))
            & Expect(application.TextOf("[") == "[" && application.TextOf("\u001b") == "\u001b" && application.TextOf("B") == "B", "typed characters")
            & Expect(application.TextOf(ScenarioCast.KeyText("ctrl+a")!) == "\u0001" && application.TextOf(ScenarioCast.KeyText("alt+[")!) == "\u001b[", "ctrl and alt");
    }

    private static string Show(string text) => text.Replace("\u001b", "ESC", StringComparison.Ordinal);
}
