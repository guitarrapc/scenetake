using System.Text;
using static Scenetake.Core.ScenarioCast;
using Kind = Scenetake.RecordedKeys.PressKind;
using Scenetake.TestSupport;

namespace Scenetake.Tests;

// --save-keys turns the keys typed in an interactive step into `keys` entries, and `wait` entries match a PTY's
// output as text (.github/docs/specs/spec_pty.md → Saving the keys of an interactive step, Keys and timeout).

public sealed class KeyRecordingTests
{
    [Test]
    public async Task DecodeReadsXtermKeys() => await Assert.That(KeyRecordingCases.DecodeReadsXtermKeys()).IsTrue();

    [Test]
    public async Task DecodeLeavesOutTerminalAnswers() => await Assert.That(KeyRecordingCases.DecodeLeavesOutTerminalAnswers()).IsTrue();

    [Test]
    public async Task DecodeJoinsWhatAReadCutOff() => await Assert.That(KeyRecordingCases.DecodeJoinsWhatAReadCutOff()).IsTrue();

    [Test]
    public async Task DecodeReadsWin32InputMode() => await Assert.That(KeyRecordingCases.DecodeReadsWin32InputMode()).IsTrue();

    [Test]
    public async Task DecodePlacesHiddenPasswordKeys() => await Assert.That(KeyRecordingCases.DecodePlacesHiddenPasswordKeys()).IsTrue();

    [Test]
    public async Task EntriesGroupTypingAndKeepPauses() => await Assert.That(KeyRecordingCases.EntriesGroupTypingAndKeepPauses()).IsTrue();

    [Test]
    public async Task EntriesNoteWhatIsNotSaved() => await Assert.That(KeyRecordingCases.EntriesNoteWhatIsNotSaved()).IsTrue();

    [Test]
    public async Task SavedKeysReplayTheTypedBytes() => await Assert.That(KeyRecordingCases.SavedKeysReplayTheTypedBytes()).IsTrue();

    [Test]
    public async Task SavedKeysFileSaysWhatItLacks() => await Assert.That(KeyRecordingCases.SavedKeysFileSaysWhatItLacks()).IsTrue();

    [Test]
    public async Task WatcherFindsTextWithoutEscapes() => await Assert.That(KeyRecordingCases.WatcherFindsTextWithoutEscapes()).IsTrue();

    [Test]
    public async Task WatcherReadsAcrossAWrap() => await Assert.That(KeyRecordingCases.WatcherReadsAcrossAWrap()).IsTrue();

    [Test]
    public async Task WatcherTakesEachMatchOnce() => await Assert.That(KeyRecordingCases.WatcherTakesEachMatchOnce()).IsTrue();

    [Test]
    public async Task WatcherWaitsForLaterOutput() => await Assert.That(KeyRecordingCases.WatcherWaitsForLaterOutput()).IsTrue();

    [Test]
    public async Task WatcherFindsTextTheScreenShows() => await Assert.That(KeyRecordingCases.WatcherFindsTextTheScreenShows()).IsTrue();

    [Test]
    public async Task WatcherFindsTextThatStartedInEarlierReads() => await Assert.That(KeyRecordingCases.WatcherFindsTextThatStartedInEarlierReads()).IsTrue();
}

internal static class KeyRecordingCases
{

    internal static bool Expect(bool condition, string message)
    {
        if (!condition)
            Console.Error.WriteLine($"  {message}");
        return condition;
    }

    internal static TimedBytes At(double seconds, string text) => new(TimeSpan.FromSeconds(seconds), Encoding.UTF8.GetBytes(text));

    internal static TimedBytes Bytes(double seconds, params byte[] data) => new(TimeSpan.FromSeconds(seconds), data);

    internal static string ShowPresses(IEnumerable<RecordedKeys.Press> presses) =>
        string.Join(", ", presses.Select(static p => $"{p.Time}:{p.Kind}:{Show(p.Value)}"));

    internal static bool ExpectPresses(IReadOnlyList<RecordedKeys.Press> actual, params (Kind Kind, string Value)[] expected)
    {
        var ok = Expect(actual.Count == expected.Length, $"expected {expected.Length} presses, got {actual.Count}: {ShowPresses(actual)}");
        for (var i = 0; ok && i < expected.Length; i++)
        {
            ok &= Expect(actual[i].Kind == expected[i].Kind && actual[i].Value == expected[i].Value,
                $"press {i + 1}: got {actual[i].Kind}:{Show(actual[i].Value)}, expected {expected[i].Kind}:{Show(expected[i].Value)}");
        }

        return ok;
    }

    internal static bool DecodeReadsXtermKeys()
    {
        var presses = RecordedKeys.Decode(
        [
            At(1.0, "l"), At(1.1, "s"), At(1.2, "\r"),
        At(2.0, "\u001b[A"), At(2.1, "\u001bOB"), At(2.2, "\u001b[5~"), At(2.3, "\u001b[3~"),
        At(2.4, "\u001bOP"), At(2.5, "\u001b[15~"), At(2.6, "\u001b[1~"), At(2.7, "\u001b[F"),
        At(3.0, "\u0003"), At(3.1, "\u007f"), At(3.2, "\t"), At(3.3, "\u001b"), At(3.4, "\u001bx"), At(3.5, "\u0008"),
        // A paste arrives in one read: each grapheme is a character, a line break is Enter.
        At(4.0, "あ👩‍💻\r"),
    ]);
        return ExpectPresses(presses,
            (Kind.Text, "l"), (Kind.Text, "s"), (Kind.Key, "enter"),
            (Kind.Key, "up"), (Kind.Key, "down"), (Kind.Key, "page-up"), (Kind.Key, "delete"),
            (Kind.Key, "f1"), (Kind.Key, "f5"), (Kind.Key, "home"), (Kind.Key, "end"),
            (Kind.Key, "ctrl+c"), (Kind.Key, "backspace"), (Kind.Key, "tab"), (Kind.Key, "escape"), (Kind.Key, "alt+x"), (Kind.Key, "ctrl+h"),
            (Kind.Text, "あ"), (Kind.Text, "👩‍💻"), (Kind.Key, "enter"))
            && Expect(presses[0].Time == 1.0 && presses[^1].Time == 4.0, $"times: {ShowPresses(presses)}");
    }

    internal static bool DecodeLeavesOutTerminalAnswers()
    {
        var presses = RecordedKeys.Decode(
        [
            // Answers the host terminal sends: cursor position, device attributes, a mode, a color, focus.
            At(1.0, "\u001b[12;40R"), At(1.1, "\u001b[?62;22c"), At(1.2, "\u001b[?2004;1$y"),
        At(1.3, "\u001b]11;rgb:0000/0000/0000\u001b\\"), At(1.4, "\u001b]10;rgb:ffff/ffff/ffff\u0007"), At(1.5, "\u001b[I"),
        // Bracketed paste markers around pasted text.
        At(2.0, "\u001b[200~ab\u001b[201~"),
        // Mouse reports and keys with modifiers have no key name.
        At(3.0, "\u001b[<0;10;5M"), At(3.1, "\u001b[M !!"), At(3.2, "\u001b[1;5A"), At(3.3, "\u001b[Z"), At(3.4, "\u001b[3;2~"),
        // Alt+] without the end of a string sequence is a key.
        At(4.0, "\u001b]"),
    ]);
        return ExpectPresses(presses,
            (Kind.Text, "a"), (Kind.Text, "b"),
            (Kind.Skipped, "mouse input"), (Kind.Skipped, "mouse input"),
            (Kind.Skipped, "ESC [1;5A, which has no key name"), (Kind.Skipped, "shift+tab, which has no key name"),
            (Kind.Skipped, "ESC [3;2~, which has no key name"),
            (Kind.Key, "alt+]"));
    }

    internal static bool DecodeJoinsWhatAReadCutOff()
    {
        var hiragana = Encoding.UTF8.GetBytes("あ");
        var presses = RecordedKeys.Decode(
        [
            // A sequence cut between two reads is one key, at the time of its first part.
            At(1.0, "\u001b["), At(1.01, "A"),
        // So is a character cut between its UTF-8 bytes, at the time its last byte arrived.
        Bytes(2.0, hiragana[0], hiragana[1]), Bytes(2.01, hiragana[2]),
        // A lone ESC at the end of a read is Escape, and the next read starts afresh.
        At(3.0, "\u001b"), At(3.5, "[x"),
    ]);
        return ExpectPresses(presses, (Kind.Key, "up"), (Kind.Text, "あ"), (Kind.Key, "escape"), (Kind.Text, "["), (Kind.Text, "x"))
            && Expect(presses[0].Time == 1.0 && Math.Abs(presses[1].Time - 2.01) < 1e-6, $"times: {ShowPresses(presses)}");
    }

    internal static bool DecodeReadsWin32InputMode()
    {
        // ESC [ Vk ; Sc ; Uc ; Kd ; Cs ; Rc _ for each key press and release, as ConPTY asks the host terminal to send.
        var presses = RecordedKeys.Decode(
        [
            At(1.0, "\u001b[16;42;0;1;16;1_\u001b[65;30;65;1;16;1_\u001b[65;30;65;0;16;1_\u001b[16;42;0;0;0;1_"),
        At(1.1, "\u001b[38;72;0;1;0;1_\u001b[38;72;0;0;0;1_"),
        At(1.2, "\u001b[38;72;0;1;8;1_"),
        At(1.3, "\u001b[13;28;13;1;0;1_"),
        At(1.4, "\u001b[8;14;8;1;0;1_"),
        At(1.5, "\u001b[27;1;27;1;0;1_"),
        At(1.6, "\u001b[67;46;3;1;8;1_"),
        At(1.7, "\u001b[88;45;120;1;2;1_"),
        At(1.8, "\u001b[116;63;0;1;0;1_"),
        At(1.9, "\u001b[9;15;9;1;16;1_"),
        // AltGr (Ctrl and Alt) types the character itself.
        At(2.0, "\u001b[81;16;64;1;10;1_"),
        // A held key repeats.
        At(2.1, "\u001b[66;48;98;1;0;3_"),
        // A record without a virtual key carries one character of a sequence: here a cursor position report.
        At(2.2, "\u001b[0;0;27;1;0;1_\u001b[0;0;91;1;0;1_\u001b[0;0;53;1;0;1_\u001b[0;0;59;1;0;1_\u001b[0;0;49;1;0;1_\u001b[0;0;82;1;0;1_"),
        // Fields at the end can be left out.
        At(2.3, "\u001b[67;46;99;1_"),
    ]);
        return ExpectPresses(presses,
            (Kind.Text, "A"), (Kind.Key, "up"), (Kind.Skipped, "ESC [1;5A, which has no key name"), (Kind.Key, "enter"),
            (Kind.Key, "backspace"), (Kind.Key, "escape"), (Kind.Key, "ctrl+c"), (Kind.Key, "alt+x"), (Kind.Key, "f5"),
            (Kind.Skipped, "shift+tab, which has no key name"), (Kind.Text, "@"),
            (Kind.Text, "b"), (Kind.Text, "b"), (Kind.Text, "b"), (Kind.Text, "c"));
    }

    internal static bool DecodePlacesHiddenPasswordKeys()
    {
        var presses = RecordedKeys.Decode(
            [At(1.0, "s"), At(1.1, "u"), At(5.0, "l")],
            [TimeSpan.FromSeconds(3.0), TimeSpan.FromSeconds(3.2), TimeSpan.FromSeconds(3.4)]);
        return ExpectPresses(presses,
            (Kind.Text, "s"), (Kind.Text, "u"), (Kind.Hidden, ""), (Kind.Hidden, ""), (Kind.Hidden, ""), (Kind.Text, "l"))
            && Expect(presses[2].Time == 3.0 && presses[4].Time == 3.4, $"times: {ShowPresses(presses)}");
    }

    internal static RecordedKeys.Press P(double time, Kind kind, string value = "") => new(time, kind, value);

    internal static string ShowEntries(IEnumerable<RecordedKeys.Entry> entries) =>
        string.Join(" | ", entries.Select(static e =>
            $"{(e.Comments.Count > 0 ? "#" + string.Join("#", e.Comments) + " " : "")}sleep={e.Sleep?.ToString() ?? "-"} type={Show(e.Type)} key={e.Key ?? "-"}"));

    internal static bool ExpectEntries(IReadOnlyList<RecordedKeys.Entry> actual, params (double? Sleep, string? Type, string? Key)[] expected)
    {
        var ok = Expect(actual.Count == expected.Length, $"expected {expected.Length} entries, got {actual.Count}: {ShowEntries(actual)}");
        for (var i = 0; ok && i < expected.Length; i++)
        {
            ok &= Expect(Nullable.Equals(actual[i].Sleep, expected[i].Sleep) && actual[i].Type == expected[i].Type && actual[i].Key == expected[i].Key,
                $"entry {i + 1}: got {ShowEntries([actual[i]])}, expected sleep={expected[i].Sleep?.ToString() ?? "-"} type={Show(expected[i].Type)} key={expected[i].Key ?? "-"}");
        }

        return ok;
    }

    internal static bool EntriesGroupTypingAndKeepPauses()
    {
        // vim: i, a pause, two characters, Escape at once, a pause, :wq and Enter.
        var entries = RecordedKeys.ToEntries(
        [
            P(1.23, Kind.Text, "i"),
        P(2.0, Kind.Text, "H"), P(2.2, Kind.Text, "i"),
        P(2.25, Kind.Key, "escape"),
        P(3.15, Kind.Text, ":"), P(3.3, Kind.Text, "w"), P(3.45, Kind.Text, "q"), P(3.6, Kind.Key, "enter"),
        // Enter ends the typed line: what comes next is an entry of its own, however soon.
        P(3.7, Kind.Text, "y"),
        // A pause of half a second or more inside typing starts an entry.
        P(4.35, Kind.Text, "z"),
        // Enter after a pause, or after a key, is a key of its own.
        P(5.0, Kind.Key, "enter"),
        P(5.1, Kind.Key, "down"), P(5.13, Kind.Key, "enter"),
        // Typing right after a key, as at a prompt that Enter opened.
        P(5.15, Kind.Text, "n"),
        P(5.8, Kind.Key, "tab"), P(6.0, Kind.Text, "x"),
    ], typingSpeed: 0.05);
        // The sleep before typed text keeps the person's pause. After typed text the replay already waits one
        // typing delay, so the sleep is that much shorter: 2.0 - 1.23 - 0.05 = 0.72.
        return ExpectEntries(entries,
            (1.2, "i", null),
            (0.7, "Hi", null),
            // A key at once after typed text says so too: without a sleep it would wait half a second in the replay.
            (0.0, null, "escape"),
            (0.9, ":wq\n", null),
            (0.1, "y", null),
            (0.6, "z", null),
            (0.6, null, "enter"),
            (0.1, null, "down"),
            // A key at once after a key says so, because one without a sleep waits half a second in the replay.
            (0.0, null, "enter"),
            // So does typing at once after a key, which waits half a second too.
            (0.0, "n", null),
            (0.6, null, "tab"),
            (0.2, "x", null));
    }

    internal static bool EntriesNoteWhatIsNotSaved()
    {
        var entries = RecordedKeys.ToEntries(
        [
            P(1.0, Kind.Text, "a"),
        P(1.2, Kind.Skipped, "mouse input"), P(1.3, Kind.Skipped, "mouse input"),
        P(1.55, Kind.Text, "b"),
        P(2.0, Kind.Hidden), P(2.1, Kind.Hidden), P(2.2, Kind.Hidden),
        P(3.0, Kind.Key, "enter"),
        P(4.0, Kind.Skipped, "ESC [1;5A, which has no key name"),
    ], typingSpeed: 0.05);
        var ok = ExpectEntries(entries,
            (1.0, "a", null),
            (0.5, "b", null),
            // The pause after a password counts from its last key.
            (0.8, null, "enter"),
            (null, null, null));
        ok &= Expect(entries.Count == 4 && entries[1].Comments.SequenceEqual(["not saved: mouse input"]),
            $"many mouse reports are one note before the next entry: {ShowEntries(entries)}");
        ok &= Expect(entries.Count == 4 && entries[2].Comments.Count == 1 && entries[2].Comments[0].Contains("password", StringComparison.Ordinal),
            $"the password keys are one note: {ShowEntries(entries)}");
        ok &= Expect(entries.Count == 4 && entries[3].Comments.SequenceEqual(["not saved: ESC [1;5A, which has no key name"]),
            $"a note after the last key ends the list: {ShowEntries(entries)}");
        return ok;
    }

    // The YAML the file holds reads back as the same keys: each step parses without an error or an unknown key, and
    // its keys write the bytes the person typed (Enter as CR, the arrows as xterm sends them).
    internal static bool SavedKeysReplayTheTypedBytes()
    {
        var run = "printf 'say \"hi\"\\n' \\\n  && vim 'a b.txt'";
        var yaml = RecordedKeys.FormatFile("demo.yaml",
        [
            new SavedStepKeys(3, run, 0.05,
        [
            At(1.2, "i"), At(2.0, "H"), At(2.1, "\""), At(2.2, "\\"), At(2.3, "\u001b"),
            At(3.0, "\u001bOA"), At(3.5, ":"), At(3.6, "w"), At(3.7, "q"), At(3.8, "\r"),
        ], []),
        new SavedStepKeys(5, "top", 0.1, [At(2.0, "q")], []),
    ], everyKeySaved: false);

        var scenario = ParseScenario(yaml);
        var ok = Expect(FindStepKeyError(scenario) is null, $"error: {FindStepKeyError(scenario)}\n{yaml}");
        ok &= Expect(FindUnknownScenarioKeys(yaml).Count == 0, $"unknown keys: {string.Join("; ", FindUnknownScenarioKeys(yaml))}\n{yaml}");
        if (!ok)
            return false;

        var vim = ParseCommand(scenario.Steps![0]);
        ok &= Expect(vim.Cmd == run, $"run read back as {Show(vim.Cmd)}");
        var written = string.Concat(BuildKeyActions(vim.Extra, 0.05, 0, new Random(1)).Select(static action => action.Text));
        ok &= Expect(written == "iH\"\\\u001b\u001b[A:wq\r", $"keys write {Show(written)}\n{yaml}");

        var top = ParseCommand(scenario.Steps![1]);
        var topKeys = BuildKeyActions(top.Extra, 0.1, 0, new Random(1));
        ok &= Expect(topKeys.Count == 1 && topKeys[0].Text == "q" && Math.Abs(topKeys[0].Delay - 2.0) < 1e-9,
            $"top keys: {string.Join(", ", topKeys.Select(static k => $"{k.Delay}:{Show(k.Text)}"))}");
        ok &= Expect(yaml.Contains("  # step 3\n  - run: ", StringComparison.Ordinal) && yaml.Contains("  # step 5\n", StringComparison.Ordinal),
            $"each step says which it is:\n{yaml}");
        ok &= Expect(!yaml.Contains("Windows", StringComparison.Ordinal), $"the password warning is for Windows only:\n{yaml}");
        return ok;
    }

    internal static bool SavedKeysFileSaysWhatItLacks()
    {
        var yaml = RecordedKeys.FormatFile("demo.yaml",
        [
            new SavedStepKeys(1, "sudo true", 0.05, [At(1.0, "\u001b[<0;3;4M"), At(4.0, "\u001b[1;5C")], [TimeSpan.FromSeconds(2.0), TimeSpan.FromSeconds(2.5)]),
        new SavedStepKeys(2, "sleep 1", 0.05, [], []),
    ], everyKeySaved: true);

        var ok = Expect(FindStepKeyError(ParseScenario(yaml)) is null, $"error: {FindStepKeyError(ParseScenario(yaml))}\n{yaml}");
        ok &= Expect(yaml.Contains("      # not saved: mouse input\n", StringComparison.Ordinal), $"no mouse note:\n{yaml}");
        ok &= Expect(yaml.Contains("      # not saved: keys typed while the program read a password.", StringComparison.Ordinal), $"no password note:\n{yaml}");
        ok &= Expect(yaml.Contains("      # not saved: ESC [1;5C, which has no key name\n", StringComparison.Ordinal), $"no note for ctrl+right:\n{yaml}");
        ok &= Expect(yaml.Contains("    # no keys were typed in this step\n", StringComparison.Ordinal), $"a step without keys says so:\n{yaml}");
        ok &= Expect(yaml.Contains("a password too", StringComparison.Ordinal), $"Windows saves passwords and the file must say so:\n{yaml}");
        // Only comments under keys: an empty list, which a replay accepts.
        var steps = ParseScenario(yaml).Steps!;
        ok &= Expect(BuildKeyActions(ParseCommand(steps[0]).Extra, 0.05, 0, new Random(1)).Count == 0, "a step with only notes has keys to write");
        return ok;
    }

    internal static bool WatcherFindsTextWithoutEscapes()
    {
        var cases = new (string Output, string Wait)[]
        {
        ("\u001b[1;32mName?\u001b[0m ", "Name? "),             // colors, and a space at the end that does not count
        ("hello\u001b[3Cworld", "hello world"),               // ConPTY moves the cursor where spaces would be
        ("hello\u001b[2;1Hworld", "hello world"),             // a cursor move parts words as a line break does
        ("wrapped\r\nline", "wrapped line"),
        ("a   b\tc", "a b c"),                                // runs of spaces are one
        ("\u001b]0;secret title\u0007ready", "ready"),        // OSC ends with BEL
        ("\u001bPq#0;2;0;0;0\u001b\\done", "done"),           // DCS ends with ST
        ("\u001b(Bplain\u001b=", "plain"),
        // A curses box is the lines it shows. The text in it stays text, and so does the text after it.
        ("\u001b(0lq\u001b(B Todo \u001b(0qk\u001b(B", "┌─ Todo ─┐"),
        ("\u001b)0\u000ex\u000f quit \u000ex\u000f", "│ quit │"),
        ("\u001b(0q\u001b( 0quit", "─quit"),
        ("\u001b(0q\u001bcquit", "─quit"),
        ("[y/N]", "[y/N]"),
        };

        var ok = true;
        foreach (var (output, wait) in cases)
        {
            var watcher = new PtyOutputWatcher();
            watcher.Append(Encoding.UTF8.GetBytes(output));
            ok &= Expect(watcher.WaitAsync(wait).IsCompleted, $"{Show(wait)} not found in {Show(output)}, read as {Show(watcher.Text)}");
        }

        var titled = new PtyOutputWatcher();
        titled.Append(Encoding.UTF8.GetBytes("\u001b]0;secret title\u0007\u001b[31mred"));
        ok &= Expect(titled.Text == "red", $"escape sequences left text: {Show(titled.Text)}");
        ok &= Expect(PtyOutputWatcher.Normalize("  a \n\t b  ") == "a b", $"Normalize gave {Show(PtyOutputWatcher.Normalize("  a \n\t b  "))}");
        return ok;
    }

    internal static bool WatcherReadsAcrossAWrap()
    {
        var ok = true;
        foreach (var (row, column, output, wait, found) in new (int, int, string, string, bool)[]
        {
            (24, 65, "Overwrite the fi\r\n\u001b[23;80Hile? [y/N]", "Overwrite the file?", true),
            (24, 65, "\u001b[1mOverwrite the fi\u001b[m\r\n\u001b[1m\u001b[23;80Hile? [y/N]\u001b[m", "the file?", true),
            (24, 67, "Overwrite the \r\n\u001b[23;80H file? [y/N]", "Overwrite the file?", true),
            (24, 70, "Open \u001b]8;;https://example.com\u001b\\the fi\u001b]8;;\u001b\\\u001b[?25l\r\n\u001b]8;;https://example.com\u0007\u001b[23;80Hile\u001b[?25h now?", "Open the file now?", true),
            (24, 67, "ファイルを上書\r\n\u001b[23;79H書きしますか", "上書きしますか", true),
            (24, 74, "done 😀\r\n\u001b[23;79H😀ok", "😀ok", true),
            (24, 65, "Overwrite the fi\r\n\u001b[12;80Hile?", "the file?", false),
            (24, 65, "Overwrite the fi\r\n\u001b[23;80Hxle?", "the fi xle?", true),
            (24, 65, "Overwrite the fi\r\nile?", "the fi ile?", true),
            (1, 1, "abc\r\n\u001b[23;80Hcdef", "abcdef", false),
            (24, 77, "abc\r\n\u001b[23;80Hcdef", "abc cdef", true),
            (1, 1, "\u001b[?1049h\u001b[24;78Habc\r\n\u001b[23;80Hcdef", "abc cdef", true),
            (24, 78, "abc\r\n\u001b[23;80Hc", "abc c", true),
        })
        {
            var bytes = Encoding.UTF8.GetBytes(output);
            for (var cut = 0; cut <= bytes.Length; cut++)
            {
                // A live wait may have already searched the first read when the repeated character arrives.
                var watcher = new PtyOutputWatcher(80, 24, (row, column));
                var match = watcher.WaitAsync(wait);
                watcher.Append(bytes.AsSpan(0, cut));
                watcher.Append(bytes.AsSpan(cut));
                watcher.Complete();
                ok &= Expect(match.IsCompleted == found, $"{Show(wait)} in {Show(output)} cut at {cut}, read as {Show(watcher.Text)}");
            }
        }

        // Without a ConPTY the same bytes are the program's own.
        var plain = new PtyOutputWatcher();
        plain.Append("the fi\r\n\u001b[23;80Hile?"u8);
        return ok & Expect(plain.WaitAsync("the fi ile?").IsCompleted, $"read as {Show(plain.Text)}");
    }

    internal static bool WatcherTakesEachMatchOnce()
    {
        var watcher = new PtyOutputWatcher();
        watcher.Append(Encoding.UTF8.GetBytes("next? a\r\ngot:a\r\nnext? "));
        var ok = Expect(watcher.WaitAsync("next?").IsCompleted, "the first prompt was not found");
        ok &= Expect(watcher.WaitAsync("next?").IsCompleted, "the second prompt was not found");
        ok &= Expect(!watcher.WaitAsync("next?").IsCompleted, "a third prompt was found in two");
        watcher.StopWaiting();

        // A key clears what came before it: the next wait looks for the answer to the key.
        watcher.Append(Encoding.UTF8.GetBytes("old prompt"));
        watcher.Clear();
        ok &= Expect(!watcher.WaitAsync("old prompt").IsCompleted, "output from before the key was found");
        watcher.StopWaiting();

        var wrapped = new PtyOutputWatcher(80, 24, (24, 80));
        wrapped.Append("T"u8);
        wrapped.Clear();
        var redrawn = wrapped.WaitAsync("TRIGGER");
        wrapped.Append("\r\n\u001b[23;80HTRIGGER"u8);
        ok &= Expect(!redrawn.IsCompleted && wrapped.Text == "RIGGER", $"the wrap repeated a letter from before the key: {Show(wrapped.Text)}");
        wrapped.StopWaiting();

        var redrawEnded = new PtyOutputWatcher(80, 24, (24, 80));
        redrawEnded.Append("T\r\n\u001b[23;80HT"u8);
        redrawEnded.Clear();
        var held = redrawEnded.WaitAsync("T");
        redrawEnded.Complete();
        ok &= Expect(!held.IsCompleted, "the last read repeated a letter from before the key");
        redrawEnded.StopWaiting();
        return ok;
    }

    internal static bool WatcherFindsTextThatStartedInEarlierReads()
    {
        // A wait looks through each read from a little before where it stopped: a text whose start came in earlier
        // reads is still found, one character at a time, and after a long output dropped the oldest text.
        var watcher = new PtyOutputWatcher();
        var wait = watcher.WaitAsync("ready to go");
        foreach (var c in "xx ready to g")
            watcher.Append(Encoding.UTF8.GetBytes(c.ToString()));
        var ok = Expect(!wait.IsCompleted, "found before its last character came");
        watcher.Append("o"u8);
        ok &= Expect(wait.IsCompleted, $"not found when its last character came, read as {Show(watcher.Text)}");

        var late = new PtyOutputWatcher();
        var lateWait = late.WaitAsync("needle in hay");
        var hay = Encoding.UTF8.GetBytes(new string('h', 999) + "\r\n");
        for (var i = 0; i < 100; i++)
            late.Append(hay);
        late.Append("needle in"u8);
        ok &= Expect(!lateWait.IsCompleted, "found before the whole text came");
        late.Append(" hay"u8);
        ok &= Expect(lateWait.IsCompleted, "not found after a long output");

        // A new wait looks through the output that an earlier wait, given up, had already looked through.
        var again = new PtyOutputWatcher();
        _ = again.WaitAsync("never shows");
        again.Append("prompt> "u8);
        again.StopWaiting();
        ok &= Expect(again.WaitAsync("prompt>").IsCompleted, "a new wait skipped output that an earlier wait had searched");
        return ok;
    }

    internal static bool WatcherWaitsForLaterOutput()
    {
        var watcher = new PtyOutputWatcher();
        var wait = watcher.WaitAsync("完了 ok");
        var ok = Expect(!wait.IsCompleted, "found before any output");

        // The text arrives in pieces: a character cut between its UTF-8 bytes, and a color sequence cut in two.
        var bytes = Encoding.UTF8.GetBytes("完了");
        watcher.Append(bytes.AsSpan(0, 2));
        watcher.Append(bytes.AsSpan(2));
        watcher.Append(Encoding.UTF8.GetBytes("\u001b[3"));
        ok &= Expect(!wait.IsCompleted, "found before the whole text arrived");
        watcher.Append(Encoding.UTF8.GetBytes("2m ok"));
        ok &= Expect(wait.IsCompleted, $"not found after it arrived, read as {Show(watcher.Text)}");

        // A long output that never has the text is cut to its end, so it does not grow without end.
        var waitForEnd = watcher.WaitAsync("the end");
        var line = Encoding.UTF8.GetBytes(new string('x', 1000) + "\r\n");
        for (var i = 0; i < 200; i++)
            watcher.Append(line);
        ok &= Expect(watcher.Text.Length <= 65536, $"kept {watcher.Text.Length} characters");
        watcher.Append(Encoding.UTF8.GetBytes("the end"));
        ok &= Expect(waitForEnd.IsCompleted, "the text after a long output was not found");
        return ok;
    }

    internal static bool WatcherFindsTextTheScreenShows()
    {
        var ok = true;
        foreach (var conPty in new[] { false, true })
        {
            // vim, as it wrote `ciwfeature` and Escape on Linux: the word is marked, the cursor goes back, and each letter
            // comes between cursor codes. The output never has "the feature" in one piece, the screen does.
            var vim = new PtyOutputWatcher(40, 5, conPty: conPty);
            vim.Append("\u001b[1;1Hfix the bug\u001b[2;1H~\u001b[1;5H"u8);
            ok &= Expect(vim.WaitAsync("fix the bug").IsCompleted, $"conPty={conPty}: the first wait found nothing");
            vim.Clear();
            vim.Append("\u001b[1;9H"u8);
            vim.Clear();
            vim.Append("\u001b[?25lbu$\u0008\u0008\u0008\u001b[?25h"u8);
            foreach (var c in "feature")
            {
                vim.Clear();
                vim.Append(Encoding.UTF8.GetBytes($"\u001b[?25l{c}\u001b[?25h"));
            }

            vim.Clear();
            vim.Append("\u0008"u8);
            ok &= Expect(vim.WaitAsync("the feature").IsCompleted, $"conPty={conPty}: the screen's text was not found, the output read as {Show(vim.Text)}");
            // That wait took it: the same text again needs more drawing.
            ok &= Expect(!vim.WaitAsync("the feature").IsCompleted, $"conPty={conPty}: the same screen was found twice");
            vim.StopWaiting();

            // Two prompts with the same text: the one that a wait found does not count for the next wait, also when
            // a line scrolls it up.
            var prompts = new PtyOutputWatcher(20, 3, conPty: conPty);
            prompts.Append("\u001b[3;1Hnext? "u8);
            ok &= Expect(prompts.WaitAsync("next?").IsCompleted, $"conPty={conPty}: the first prompt was not found");
            prompts.Clear();
            prompts.Append("a\r\n"u8);
            var second = prompts.WaitAsync("next?");
            ok &= Expect(!second.IsCompleted, $"conPty={conPty}: the prompt that the first wait found was found again");
            prompts.Append("got:a\r\n"u8);
            ok &= Expect(!second.IsCompleted, $"conPty={conPty}: a scroll made the found prompt new");
            prompts.Append("ne"u8);
            prompts.Append("\u001b[?25lxt?\u001b[?25h "u8);
            ok &= Expect(second.IsCompleted, $"conPty={conPty}: the second prompt was not found");

            // Before any wait has found its text, a key starts the answer: a prompt drawn before it does not count.
            var unwaited = new PtyOutputWatcher(20, 3, conPty: conPty);
            unwaited.Append("next? "u8);
            unwaited.Clear();
            unwaited.Append("a\u001b[1;7H"u8);
            ok &= Expect(!unwaited.WaitAsync("next?").IsCompleted, $"conPty={conPty}: a prompt from before the key was found");
            unwaited.StopWaiting();

            // A text that was all there before does not count when only the cells around it change.
            var around = new PtyOutputWatcher(20, 3, conPty: conPty);
            around.Append("ready: no"u8);
            ok &= Expect(around.WaitAsync("ready:").IsCompleted, $"conPty={conPty}: ready was not found");
            around.Append("\u001b[1;8Hyes"u8);
            ok &= Expect(around.WaitAsync("ready: yes").IsCompleted, $"conPty={conPty}: a text with a new part was not found");
            around.Append("\u001b[2;1Hdone"u8);
            ok &= Expect(!around.WaitAsync("ready: yes").IsCompleted, $"conPty={conPty}: a text that was all there was found again");
            around.StopWaiting();
        }

        // A watcher without a screen size reads the output only.
        var plain = new PtyOutputWatcher();
        plain.Append("fix the bug\u001b[1;9Hfeature"u8);
        plain.Clear();
        return ok & Expect(!plain.WaitAsync("the feature").IsCompleted, "a watcher without a screen found text that only a screen shows");
    }

    // A string with its control characters escaped, for messages.
    internal static string Show(string? text) =>
        text is null ? "null" : "\"" + string.Concat(text.Select(static c => char.IsControl(c) ? $"\\u{(int)c:x4}" : c.ToString())) + "\"";
}
