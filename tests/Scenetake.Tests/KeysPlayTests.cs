using System.Text;

namespace Scenetake.Tests;

// What a PTY step says when it ends before its keys were all played (.github/docs/specs/spec_pty.md → Keys that did not play).
// The steps themselves are recorded in StepInputTests.

public sealed class KeysPlayTests
{
    [Test]
    public async Task TimeoutNamesTheEntryItCameBefore() => await Assert.That(KeysPlayCases.TimeoutNamesTheEntryItCameBefore()).IsTrue();

    [Test]
    public async Task CursorAnswersAreOneBased() => await Assert.That(KeysPlayCases.CursorAnswersAreOneBased()).IsTrue();

    [Test]
    public async Task ExitChecksTheWaitsLeft() => await Assert.That(KeysPlayCases.ExitChecksTheWaitsLeft()).IsTrue();
}

internal static class KeysPlayCases
{
    private static bool Expect(bool condition, string message)
    {
        if (!condition)
            Console.Error.WriteLine($"  {message}");
        return condition;
    }

    private static ScenarioCast.KeyAction Key(int entry) => new(0, "x", Entry: entry);

    private static ScenarioCast.KeyAction Wait(int entry, string text) => new(0, "", text, entry);

    internal static bool TimeoutNamesTheEntryItCameBefore()
    {
        ScenarioCast.KeyAction[] keys = [Wait(1, "Name?"), Key(1), Key(2)];

        // The wait is open: its text never came.
        var waiting = new KeysPlay(keys);
        _ = waiting.StartWait(new PtyOutputWatcher(), "Name?");
        var ok = Expect(waiting.ProblemAtTimeout(2.5) == "keys entry 1 waited for \"Name?\" until the timeout (2.5 s), and the output did not show it",
            $"an open wait: {waiting.ProblemAtTimeout(2.5)}");

        // The text came just now, and the writer has not gone on yet: the key after the wait is the one not played.
        var found = new KeysPlay(keys);
        var prompt = new PtyOutputWatcher();
        prompt.Append("Name?"u8);
        _ = found.StartWait(prompt, "Name?");
        ok &= Expect(found.ProblemAtTimeout(2) == "keys entry 1 was not played before the timeout (2 s)", $"a wait just found: {found.ProblemAtTimeout(2)}");

        // A sleep before the last key was too long.
        var left = new KeysPlay(keys);
        left.Done();
        left.Done();
        ok &= Expect(left.ProblemAtTimeout(2) == "keys entry 2 was not played before the timeout (2 s)", $"a key left: {left.ProblemAtTimeout(2)}");

        // Every key was played, and the timeout ended a command that keeps running: no problem.
        left.Done();
        ok &= Expect(left.ProblemAtTimeout(2) is null, $"all played: {left.ProblemAtTimeout(2)}");

        // The last entry is a wait whose text came just now.
        var last = new KeysPlay([Wait(1, "ready")]);
        var ready = new PtyOutputWatcher();
        _ = last.StartWait(ready, "ready");
        ready.Append("ready"u8);
        return ok
            & Expect(last.ProblemAtTimeout(2) is null, $"a last wait just found: {last.ProblemAtTimeout(2)}")
            & Expect(new KeysPlay([]).ProblemAtTimeout(2) is null, "no keys");
    }

    internal static bool CursorAnswersAreOneBased() =>
        Expect(TerminalReplies.Answer(6, 0, 0, 80) == "\u001b[1;1R", "the top left")
        & Expect(TerminalReplies.Answer(6, 11, 3, 80) == "\u001b[12;4R", "a cell")
        & Expect(TerminalReplies.Answer(6, 2, 80, 80) == "\u001b[3;80R", "a cursor that waits to wrap is on the last column")
        & Expect(TerminalReplies.Answer(5, 2, 2, 80) == "\u001b[0n", "the terminal is there")
        & Expect(TerminalReplies.Answer(0, 2, 2, 80) is null && TerminalReplies.Answer(15, 2, 2, 80) is null, "other queries");

    internal static bool ExitChecksTheWaitsLeft()
    {
        static PtyOutputWatcher Output(string text)
        {
            var output = new PtyOutputWatcher();
            output.Append(Encoding.UTF8.GetBytes(text));
            return output;
        }

        // A wait the writer had not come to is looked for in all of the output.
        var ok = Expect(new KeysPlay([Wait(1, "saved")]).ProblemAtExit(Output("file saved\r\n")) is null, "the text is in the output");
        ok &= Expect(new KeysPlay([Wait(1, "saved"), Wait(2, "bye")]).ProblemAtExit(Output("saved, then bye")) is null, "two waits in order");
        ok &= Expect(new KeysPlay([Wait(1, "bye"), Wait(2, "saved")]).ProblemAtExit(Output("saved, then bye")) == "keys entry 2 waited for \"saved\", and the command ended before its output showed it",
            "each wait looks after the text of the one before it");
        ok &= Expect(new KeysPlay([Wait(3, "Name?")]).ProblemAtExit(Output("error\r\n")) == "keys entry 3 waited for \"Name?\", and the command ended before its output showed it", "the text did not come");

        // A wait that was open when the command ended: the last output completes it, or does not.
        var output = new PtyOutputWatcher();
        var open = new KeysPlay([Wait(1, "done"), Key(2)]);
        _ = open.StartWait(output, "done");
        ok &= Expect(open.ProblemAtExit(output) is not null, "an open wait without its text");
        output.Append("all done"u8);
        ok &= Expect(open.ProblemAtExit(output) is null, "the text came with the last output, and a key left over is no problem");

        // Keys left over are dropped, as a person stops typing into a closed program. A wait after one of them still
        // checks what the command showed.
        ok &= Expect(new KeysPlay([Key(1), Key(2)]).ProblemAtExit(null) is null, "keys left over");
        ok &= Expect(new KeysPlay([Key(1), Wait(2, "saved")]).ProblemAtExit(Output("saved")) is null, "a wait after a key left over finds its text");
        ok &= Expect(new KeysPlay([Key(1), Wait(2, "saved")]).ProblemAtExit(Output("failed")) == "keys entry 2 waited for \"saved\", and the command ended before its output showed it",
            "a wait after a key left over does not find its text");

        var played = new KeysPlay([Wait(1, "saved")]);
        played.Done();
        return ok
            & Expect(played.ProblemAtExit(Output("")) is null, "every action was played")
            & Expect(new KeysPlay([]).ProblemAtExit(null) is null, "no keys");
    }
}
