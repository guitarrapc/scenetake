using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using static Scenetake.Core.ScenarioCast;
using Scenetake.TestSupport;

namespace Scenetake.Core.Tests;

// Step keys `keys` and `timeout` (.github/docs/spec_scenario.md → steps, spec_pty.md → Keys and timeout).
// The parsing tests need only the sources. The integration tests record fixtures with a published binary
// (SCENETAKE_BIN) and need bash; on Windows that is Git Bash.

[Category("Smoke")]
public sealed class StepInputTests
{
    [Test]
    public async Task KeyNamesGiveTerminalBytes() => await Assert.That(StepInputCases.KeyNamesGiveTerminalBytes()).IsTrue();

    [Test]
    public async Task StepInputErrors() => await Assert.That(StepInputCases.StepInputErrors()).IsTrue();

    [Test]
    public async Task ValidStepInputHasNoError() => await Assert.That(StepInputCases.ValidStepInputHasNoError()).IsTrue();

    [Test]
    public async Task KeyActionsTimeKeysAndTyping() => await Assert.That(StepInputCases.KeyActionsTimeKeysAndTyping()).IsTrue();

    [Test]
    public async Task KeyActionsWaitForText() => await Assert.That(StepInputCases.KeyActionsWaitForText()).IsTrue();

    [Test]
    public async Task KeyActionsPauseBeforeKeys() => await Assert.That(StepInputCases.KeyActionsPauseBeforeKeys()).IsTrue();

    [Test]
    public async Task KeyActionsSettleLaterAfterEscape() => await Assert.That(StepInputCases.KeyActionsSettleLaterAfterEscape()).IsTrue();

    [Test]
    public async Task KeyEntryKeysAreChecked() => await Assert.That(StepInputCases.KeyEntryKeysAreChecked()).IsTrue();

    [Test]
    public async Task PlaygroundIgnoresKeysAndTimeout() => await Assert.That(StepInputCases.PlaygroundIgnoresKeysAndTimeout()).IsTrue();

    [Test]
    public async Task KeysProblemWarnsOrStops() => await Assert.That(StepInputCases.KeysProblemWarnsOrStops()).IsTrue();

    [Test]
    public async Task StepsWithInputGetTheRecordingsCursor() => await Assert.That(StepInputCases.StepsWithInputGetTheRecordingsCursor()).IsTrue();

    [Test]
    public async Task IntegrationCursorQueriesAreAnswered() => await Assert.That(StepInputCases.IntegrationCursorQueriesAreAnswered(TestEnv.RepoRoot)).IsTrue();

    [Test]
    public async Task IntegrationArrowsFollowTheCursorKeyMode() => await Assert.That(StepInputCases.IntegrationArrowsFollowTheCursorKeyMode(TestEnv.RepoRoot)).IsTrue();

    [Test]
    public async Task IntegrationLinesThatWrapOnTheLastRow() => await Assert.That(StepInputCases.IntegrationLinesThatWrapOnTheLastRow(TestEnv.RepoRoot)).IsTrue();

    [Test]
    public async Task FailureShowsTheScreen() => await Assert.That(StepInputCases.FailureShowsTheScreen()).IsTrue();

    [Test]
    public async Task FailureMasksMultilineOutputBeforeTakingItsTail()
    {
        var header = "-----BEGIN " + "PRIVATE KEY-----";
        const string payload = "mock-body-for-test";
        var text = header + "\n" + string.Concat(Enumerable.Repeat(payload + "\n", 24)) + "-----END " + "PRIVATE KEY-----\n";
        var masker = SecretMasker.ForScenario(new Scenario(), environment: null);
        var lines = FailureOutputTail(CommandExecution.FromPipe(text, "", 1), masker, maxLines: 2);
        await Assert.That(lines).IsEquivalentTo(new[] { new string('*', payload.Length), "-----END " + "PRIVATE KEY-----" });
        var separate = FailureOutputTail(CommandExecution.FromPipe(header + "\n" + payload, "stderr diagnostic", 1), masker, maxLines: 2);
        await Assert.That(separate).IsEquivalentTo(new[] { new string('*', payload.Length), "stderr diagnostic" });
    }

    [Test]
    public async Task BackgroundFailureStopsBeforeTheNextStep() => await Assert.That(StepInputCases.BackgroundFailureStopsBeforeTheNextStep()).IsTrue();

    [Test]
    public async Task IntegrationKeysReachTheCommand() => await Assert.That(StepInputCases.IntegrationKeysReachTheCommand(TestEnv.RepoRoot)).IsTrue();

    [Test]
    public async Task IntegrationTimeoutStopsCommands() => await Assert.That(StepInputCases.IntegrationTimeoutStopsCommands(TestEnv.RepoRoot)).IsTrue();

    [Test]
    public async Task IntegrationTimeoutDoesNotWaitForAProcessTheKillMissed() => await Assert.That(StepInputCases.IntegrationTimeoutDoesNotWaitForAProcessTheKillMissed(TestEnv.RepoRoot)).IsTrue();

    [Test]
    public async Task IntegrationPipeStepGetsNoInput() => await Assert.That(StepInputCases.IntegrationPipeStepGetsNoInput(TestEnv.RepoRoot)).IsTrue();

    [Test]
    public async Task IntegrationKeysWithoutPtyStopBeforeRecording() => await Assert.That(StepInputCases.IntegrationKeysWithoutPtyStopBeforeRecording(TestEnv.RepoRoot)).IsTrue();

    [Test]
    public async Task IntegrationWaitTypesWhenTheTextAppears() => await Assert.That(StepInputCases.IntegrationWaitTypesWhenTheTextAppears(TestEnv.RepoRoot)).IsTrue();

    [Test]
    public async Task IntegrationWaitGivesUp() => await Assert.That(StepInputCases.IntegrationWaitGivesUp(TestEnv.RepoRoot)).IsTrue();

    [Test]
    public async Task IntegrationStrictChecksTheWaits() => await Assert.That(StepInputCases.IntegrationStrictChecksTheWaits(TestEnv.RepoRoot)).IsTrue();

    [Test]
    public async Task IntegrationCommandEndsBeforeTheWait() => await Assert.That(StepInputCases.IntegrationCommandEndsBeforeTheWait(TestEnv.RepoRoot)).IsTrue();

    [Test]
    public async Task IntegrationHiddenStepKeysStop() => await Assert.That(StepInputCases.IntegrationHiddenStepKeysStop(TestEnv.RepoRoot)).IsTrue();

    [Test]
    public async Task IntegrationSaveKeysNeedsAnInteractiveStep() => await Assert.That(StepInputCases.IntegrationSaveKeysNeedsAnInteractiveStep(TestEnv.RepoRoot)).IsTrue();
}

internal static class StepInputCases
{

    internal static bool Expect(bool condition, string message)
    {
        if (!condition)
            Console.Error.WriteLine($"  {message}");
        return condition;
    }

    internal static bool KeyNamesGiveTerminalBytes()
    {
        var cases = new (string Name, string? Text)[]
        {
        ("enter", "\r"), ("Return", "\r"), ("tab", "\t"), ("space", " "), ("backspace", "\u007f"),
        ("escape", "\u001b"), ("ESC", "\u001b"),
        ("up", "\u001b[A"), ("down", "\u001b[B"), ("right", "\u001b[C"), ("left", "\u001b[D"),
        ("home", "\u001b[H"), ("end", "\u001b[F"), ("page-up", "\u001b[5~"), ("pagedown", "\u001b[6~"),
        ("insert", "\u001b[2~"), ("delete", "\u001b[3~"), ("f1", "\u001bOP"), ("F5", "\u001b[15~"), ("f12", "\u001b[24~"),
        ("ctrl+c", "\u0003"), ("CTRL+Z", "\u001a"), ("ctrl+a", "\u0001"), (" ctrl+d ", "\u0004"),
        ("alt+x", "\u001bx"), ("alt+.", "\u001b."),
        // Not keys scenetake knows: a typo, ctrl with a digit, alt with nothing or a name, f13.
        ("entr", null), ("ctrl+1", null), ("ctrl+", null), ("alt+", null), ("alt+up", null), ("f13", null), ("", null),
        };

        var ok = true;
        foreach (var (name, text) in cases)
            ok &= Expect(KeyText(name) == text, $"KeyText(\"{name}\") gave {Show(KeyText(name))}, expected {Show(text)}");
        return ok;
    }

    internal static bool StepInputErrors()
    {
        var cases = new (string Steps, string Expected)[]
        {
        ("- run: cat\n  keys: [{key: enter}]", "Step 1 key 'keys' requires 'pty: true'"),
        ("- run: cat\n  pty: true\n  interactive: true\n  keys: [{key: enter}]", "Step 1 key 'keys' does not apply to 'interactive: true'"),
        ("- run: cat\n  pty: true\n  interactive: true\n  timeout: 5", "Step 1 key 'timeout' does not apply to 'interactive: true'"),
        ("- run: cat\n  timeout: 0", "Step 1 key 'timeout' must be a number of seconds above 0, such as 5, not '0'"),
        ("- run: cat\n  timeout: -1", "must be a number of seconds above 0"),
        ("- run: cat\n  timeout: 5s", "must be a number of seconds above 0, such as 5, not '5s'"),
        ("- run: cat\n  timeout: true", "must be a number of seconds above 0, such as 5, not 'true'"),
        ("- run: cat\n  timeout: [5]", "must be a number of seconds above 0, such as 5, not a list"),
        ("- run: cat\n  pty: true\n  keys: enter", "Step 1 key 'keys' must be a list"),
        ("- run: cat\n  pty: true\n  keys: [enter]", "Step 1 keys entry 1 must be a mapping with 'sleep', 'wait', 'type', or 'key'"),
        ("- run: cat\n  pty: true\n  keys: [{kye: q}]", "Step 1 keys entry 1 needs 'sleep', 'wait', 'type', or 'key'"),
        ("- run: cat\n  pty: true\n  keys: [{type: a, key: enter}]", "Step 1 keys entry 1 has both 'type' and 'key'"),
        ("- run: cat\n  pty: true\n  keys: [{sleep: -1}]", "Step 1 keys entry 1 'sleep' must be a number of seconds"),
        ("- run: cat\n  pty: true\n  keys: [{sleep: 1s}]", "'sleep' must be a number of seconds, such as 0.5, not '1s'"),
        ("- run: cat\n  pty: true\n  keys: [{type: ''}]", "Step 1 keys entry 1 'type' must be text to type"),
        ("- run: cat\n  pty: true\n  keys: [{type: [a, b]}]", "'type' must be text to type, not a list"),
        ("- run: cat\n  pty: true\n  keys: [{key: entr}]", "Step 1 keys entry 1 has an unknown key 'entr'. Use a name such as enter"),
        ("- echo first\n- run: cat\n  pty: true\n  keys: [{sleep: 1}, {key: ctrl+1}]", "Step 2 keys entry 2 has an unknown key 'ctrl+1'"),
        ("- run: cat\n  pty: true\n  keys: [{wait: ''}]", "Step 1 keys entry 1 'wait' must be text the program prints, such as \"[y/N]\", not ''"),
        // Spaces and line breaks at the ends do not count when the output is matched, so they alone match nothing.
        ("- run: cat\n  pty: true\n  keys: [{wait: \"  \\n\"}]", "Step 1 keys entry 1 'wait' must be text the program prints"),
        ("- run: cat\n  pty: true\n  keys: [{wait: [a]}]", "'wait' must be text the program prints, such as \"[y/N]\", not a list"),
        ("- run: cat\n  pty: true\n  keys: [{wait: {a: b}}]", "'wait' must be text the program prints"),
        };

        var ok = true;
        foreach (var (steps, expected) in cases)
        {
            var error = FindStepKeyError(ParseScenario("steps:\n" + Indent(steps)));
            ok &= Expect(error is not null && error.Contains(expected, StringComparison.Ordinal),
                $"for\n{steps}\n  expected an error with \"{expected}\", got {Show(error)}");
        }

        return ok;
    }

    internal static bool ValidStepInputHasNoError()
    {
        var yaml = """
        steps:
          - run: btop
            pty: true
            timeout: 4.5
            keys:
              - sleep: 2
              - sleep: 1
                key: Down
              - type: ":q"
              - type: 42
              - key: ctrl+c
              - wait: "[y/N]"
                type: "y\n"
              - sleep: 1
                wait: 42
                key: enter
              - wait: "done"
          - run: ping localhost
            timeout: 3
        """;
        var error = FindStepKeyError(ParseScenario(yaml));
        return Expect(error is null, $"expected no error, got {Show(error)}")
            & Expect(FindUnknownScenarioKeys(yaml).Count == 0, $"expected no unknown keys, got {string.Join("; ", FindUnknownScenarioKeys(yaml))}");
    }

    internal static bool KeyActionsTimeKeysAndTyping()
    {
        var step = ParseCommand(ParseScenario("""
        steps:
          - run: vim
            pty: true
            keys:
              - sleep: 1
              - sleep: 0.5
                key: escape
              - type: "a😀\nb"
              - key: enter
              - sleep: 2
        """).Steps![0]);

        var actions = BuildKeyActions(step.Extra, speed: 0.1, jitter: 0, new Random(1));
        var expected = new (double Delay, string Text)[]
        {
        (1.5, "\u001b"),   // both sleeps, then the key
        (0.5, "a"),        // typing after a key waits the key pause, as a key does
        (0.1, "😀"),       // one grapheme, after a typing delay
        (0.1, "\r"),       // a line break is Enter
        (0.1, "b"),
        (0.6, "\r"),       // the key after typed text waits the key pause after the typing delay
                           // The trailing sleep writes nothing, so it is no action.
        };

        var ok = Expect(actions.Count == expected.Length, $"expected {expected.Length} actions, got {actions.Count}: {string.Join(", ", actions.Select(a => $"{a.Delay}:{Show(a.Text)}"))}");
        for (var i = 0; ok && i < expected.Length; i++)
        {
            ok &= Expect(Math.Abs(actions[i].Delay - expected[i].Delay) < 1e-9 && actions[i].Text == expected[i].Text,
                $"action {i + 1}: got {actions[i].Delay}:{Show(actions[i].Text)}, expected {expected[i].Delay}:{Show(expected[i].Text)}");
        }

        // A step without keys draws nothing from the random sequence, so the typing of other steps is unchanged.
        var random = new Random(7);
        var none = BuildKeyActions(ParseCommand("echo hi").Extra, 0.1, 0.05, random);
        ok &= Expect(none.Count == 0 && random.Next() == new Random(7).Next(), "a step without keys drew from the random sequence");
        return ok;
    }

    internal static bool KeyActionsWaitForText()
    {
        const string withWaits = """
        steps:
          - run: setup
            pty: true
            keys:
              - sleep: 1
                wait: "Continue? [y/N]"
                type: "yn"
              - wait: 42
              - key: enter
              - sleep: 0.5
        """;
        var actions = BuildKeyActions(ParseCommand(ParseScenario(withWaits).Steps![0]).Extra, speed: 0.1, jitter: 0, new Random(1));
        // Settled: recording again compares the screen before the write, as the program had time to answer the last one.
        var expected = new (double Delay, string Text, string? Wait, int Entry, bool Settled)[]
        {
        (1, "", "Continue? [y/N]", 1, false),   // the sleep, then the wait, which writes nothing
        (0.5, "y", null, 1, true),              // typing waits the key pause after the text is there
        (0.1, "n", null, 1, true),
        (0.1, "", "42", 2, false),              // a number is text too, and the wait after typed text waits one typing delay
        (0.5, "\r", null, 3, true),             // a key with no sleep before it waits half a second after the wait
        };

        var ok = Expect(actions.Count == expected.Length, $"expected {expected.Length} actions, got {actions.Count}: {string.Join(", ", actions.Select(a => $"{a.Delay}:{Show(a.Text)}:{Show(a.Wait)}:{a.Entry}"))}");
        for (var i = 0; ok && i < expected.Length; i++)
        {
            var (delay, text, wait, entry, settled) = expected[i];
            ok &= Expect(Math.Abs(actions[i].Delay - delay) < 1e-9 && actions[i].Text == text && actions[i].Wait == wait && actions[i].Entry == entry && actions[i].Settled == settled,
                $"action {i + 1}: got {actions[i].Delay}:{Show(actions[i].Text)}:{Show(actions[i].Wait)}:{actions[i].Entry}:{actions[i].Settled}, expected {delay}:{Show(text)}:{Show(wait)}:{entry}:{settled}");
        }

        // At the default typing speed the screens between typed characters count. Typing faster than a program answers
        // leaves none to compare.
        var usual = BuildKeyActions(ParseCommand(ParseScenario(withWaits).Steps![0]).Extra, speed: 0.05, jitter: 0.015, new Random(1));
        ok &= Expect(usual[2] is { Text: "n", Settled: true }, $"typed at 0.05 s: {usual[2].Delay} s, settled {usual[2].Settled}");
        var fast = BuildKeyActions(ParseCommand(ParseScenario(withWaits).Steps![0]).Extra, speed: 0.01, jitter: 0, new Random(1));
        ok &= Expect(fast[2] is { Text: "n", Settled: false } && fast[4] is { Text: "\r", Settled: true }, $"typed at 0.01 s: {fast[2].Settled}, key after it: {fast[4].Settled}");

        // A wait draws no typing delay, so the steps after it type as they would without it.
        var withRandom = new Random(7);
        BuildKeyActions(ParseCommand(ParseScenario(withWaits).Steps![0]).Extra, 0.1, 0.05, withRandom);
        var withoutRandom = new Random(7);
        BuildKeyActions(ParseCommand(ParseScenario("""
        steps:
          - run: setup
            pty: true
            keys:
              - type: "yn"
              - key: enter
        """).Steps![0]).Extra, 0.1, 0.05, withoutRandom);
        ok &= Expect(withRandom.Next() == withoutRandom.Next(), "a wait drew from the random sequence");
        return ok;
    }

    internal static bool KeyActionsSettleLaterAfterEscape()
    {
        const string vim = """
        steps:
          - run: vim
            pty: true
            keys:
              - type: "ab"
              - key: escape
              - type: ":wq"
              - key: escape
              - key: tab
              - key: escape
              - wait: "x"
              - sleep: 0
                type: "y"
              - sleep: 0.2
                type: "z"
        """;
        var actions = BuildKeyActions(ParseCommand(ParseScenario(vim).Steps![0]).Extra, speed: 0.05, jitter: 0, new Random(1));
        // A write at the key pause after Escape or sooner may come before the program tells Escape from a key
        // sequence. A wait ends that time, and a write right after a wait, with sleep: 0, does not count either.
        var expected = "a- b+ esc+ :- w+ q+ esc+ tab- esc+ wait- y- z+";
        var got = string.Join(" ", actions.Select(static a => (a.Wait is not null ? "wait" : a.Text == "\u001b" ? "esc" : a.Text == "\t" ? "tab" : a.Text) + (a.Settled ? "+" : "-")));
        return Expect(got == expected, $"settled writes: {got}, expected {expected}");
    }

    internal static bool KeyActionsPauseBeforeKeys()
    {
        const string menu = """
        steps:
          - run: menu
            pty: true
            keys:
              - key: down
              - key: down
              - sleep: 0
                key: enter
              - sleep: 1
              - key: escape
              - wait: "menu"
                key: down
              - sleep: 0.2
                wait: "x"
                key: up
              - type: "ab"
              - key: enter
              - sleep: 0
                type: "c"
              - sleep: 0.3
                key: tab
              - type: "d"
              - sleep: 0
                key: enter
        """;
        var random = new Random(7);
        var actions = BuildKeyActions(ParseCommand(ParseScenario(menu).Steps![0]).Extra, speed: 0.1, jitter: 0, random);
        var expected = new (double Delay, string Text, string? Wait)[]
        {
        (0.5, "\u001b[B", null),   // the first key waits for the program to draw
        (0.5, "\u001b[B", null),   // a key after a key
        (0, "\r", null),           // sleep: 0 writes it at once
        (1, "\u001b", null),       // a sleep in an entry of its own sets the time of the key after it
        (0, "", "menu"),
        (0.5, "\u001b[B", null),   // after the wait that found its text
        (0.2, "", "x"),
        (0.5, "\u001b[A", null),   // the sleep came before the wait, so the key still waits
        (0.5, "a", null),          // typed text after a key waits the key pause too
        (0.1, "b", null),
        (0.6, "\r", null),         // a key right after typed text waits the key pause after the typing delay
        (0, "c", null),            // sleep: 0 types at once
        (0.4, "\t", null),         // a sleep after typed text adds to the typing delay
        (0.5, "d", null),
        (0.1, "\r", null),         // sleep: 0 after typed text leaves the typing delay, as Enter in a typed line
        };

        var ok = Expect(actions.Count == expected.Length, $"expected {expected.Length} actions, got {actions.Count}: {string.Join(", ", actions.Select(a => $"{a.Delay}:{Show(a.Text)}:{Show(a.Wait)}"))}");
        for (var i = 0; ok && i < expected.Length; i++)
        {
            var (delay, text, wait) = expected[i];
            ok &= Expect(Math.Abs(actions[i].Delay - delay) < 1e-9 && actions[i].Text == text && actions[i].Wait == wait,
                $"action {i + 1}: got {actions[i].Delay}:{Show(actions[i].Text)}:{Show(actions[i].Wait)}, expected {delay}:{Show(text)}:{Show(wait)}");
        }

        // Only the typed characters draw from the random sequence: four of them.
        var drawn = new Random(7);
        for (var i = 0; i < 4; i++)
            drawn.NextDouble();
        ok &= Expect(random.Next() == drawn.Next(), "a key pause drew from the random sequence");
        return ok;
    }

    internal static bool KeyEntryKeysAreChecked()
    {
        var findings = FindUnknownScenarioKeys("""
        steps:
          - run: top
            pty: true
            timout: 3
            keys:
              - slep: 1
                key: q
              - sleep: 1
                type: x
                delay: 2
        """);
        var expected = new[]
        {
        "unknown key 'timout' in step 1 (did you mean 'timeout'?)",
        "unknown key 'slep' in step 1 keys entry 1 (did you mean 'sleep'?)",
        "unknown key 'delay' in step 1 keys entry 2",
    };

        var ok = Expect(findings.Count == expected.Length, $"expected {expected.Length} findings, got: {string.Join("; ", findings)}");
        foreach (var message in expected)
            ok &= Expect(findings.Contains(message), $"missing finding \"{message}\" in: {string.Join("; ", findings)}");
        return ok;
    }

    // The playground has no command to type into or stop: the output it replays already holds what the keys did.
    // The step still matches its recording, and the steps after it type as on the CLI.
    internal static bool PlaygroundIgnoresKeysAndTimeout()
    {
        const string withKeys = """
        width: 40
        height: 6
        steps:
          - run: cat
            pty: true
            timeout: 2
            keys:
              - type: "hi"
              - key: ctrl+d
          - echo after
        """;
        const string withoutKeys = """
        width: 40
        height: 6
        steps:
          - run: cat
            pty: true
            timeout: 2
          - echo after
        """;
        // What cat echoed in a 40x6 PTY, and the pipe output of echo.
        var recordedCat = new StepOutputs
        {
            Scenetake = "test",
            Os = "linux",
            Shell = "bash",
            Width = 40,
            Height = 6,
            Steps =
            [
                RecordedStep.Pty("cat", 0, null, [new TimedBytes(TimeSpan.FromSeconds(0.1), Encoding.UTF8.GetBytes("hi"))]),
            RecordedStep.Pipe("echo after", 0, [new PipeStreamChunk(TimeSpan.Zero, false, "after\n")]),
        ],
        };
        var result = PlaygroundRender.RenderScenario(withKeys, recordedCat, new PlaygroundOptions());
        var ok = Expect(result.Error is null, $"render failed: {result.Error}");
        ok &= Expect(result.Steps.All(static step => step.Recorded), "a step lost its recording");
        ok &= Expect(result.NotApplied.Count == 0, $"keys or timeout listed as not applied: {string.Join("; ", result.NotApplied)}");

        // The typed command after the keys step types with the delays the CLI draws: keys typing draws two delays
        // first. Without keys, `echo after` would start typing earlier in the random sequence.
        var plain = PlaygroundRender.RenderScenario(withoutKeys, recordedCat, new PlaygroundOptions());
        ok &= Expect(plain.Error is null, $"render without keys failed: {plain.Error}");
        ok &= Expect(!Encoding.UTF8.GetString(result.Cast!).Equals(Encoding.UTF8.GetString(plain.Cast!), StringComparison.Ordinal),
            "removing keys did not change the typing of later steps, so the playground does not draw their delays");
        return ok;
    }

    // Runs the scenario with a fake runner, and returns the commands it ran, the stop, and stderr.
    private static (List<string> Ran, List<bool> StopAtProblem, FailedStep? Failure, string Stderr) RunSteps(string yaml, bool strict, Func<StepStart, CommandExecution> run, Func<FailedStep?>? backgroundFailure = null)
    {
        var ran = new List<string>();
        var stops = new List<bool>();
        var original = Console.Error;
        using var captured = new StringWriter();
#pragma warning disable TUnit0055
        Console.SetError(captured);
        try
        {
            var options = new GenerateOptions { LogRunning = false, Strict = strict, BackgroundFailure = backgroundFailure };
            var (_, failure) = GenerateAsync(ParseScenario(yaml), options, step =>
            {
                ran.Add(step.Command.Cmd);
                stops.Add(step.StopAtKeysProblem);
                return Task.FromResult(run(step));
            }).GetAwaiter().GetResult();
            return (ran, stops, failure, captured.ToString());
        }
        finally
        {
            Console.SetError(original);
        }
#pragma warning restore TUnit0055
    }

    private static CommandExecution PtyOutput(string text, string? problem = null) =>
        new(0, true, "", "", [new TimedBytes(TimeSpan.FromMilliseconds(5), Encoding.UTF8.GetBytes(text))], null, null) { KeysProblem = problem };

    internal static bool KeysProblemWarnsOrStops()
    {
        const string problem = "keys entry 1 waited for \"Name?\" until the timeout (2 s), and the output did not show it";
        static string Yaml(string extra) => $"shell: bash\nsteps:\n  - run: app\n    pty: true\n    timeout: 2\n{extra}    keys:\n      - wait: \"Name?\"\n  - run: next\n    pty: true\n";
        CommandExecution Run(StepStart step) => PtyOutput("menu\r\n", step.Command.Cmd == "app" ? problem : null);

        // Without --strict the recording goes on with a warning.
        var plain = RunSteps(Yaml(""), strict: false, Run);
        var ok = Expect(plain.Failure is null && plain.Ran.SequenceEqual(["app", "next"]), $"plain: stopped at {plain.Failure?.Number}, ran {string.Join(", ", plain.Ran)}");
        ok &= Expect(plain.Stderr.Contains($"Warning: step 1 {problem}", StringComparison.Ordinal), $"plain: no warning in {plain.Stderr}");
        ok &= Expect(!plain.StopAtProblem[0], "plain: a wait that gives up does not end the step");

        // --strict stops at the step, with what it showed, and without the warning.
        var strict = RunSteps(Yaml(""), strict: true, Run);
        ok &= Expect(strict.Failure is { Number: 1, Problem: problem, Hidden: false, Background: false } && strict.Ran.SequenceEqual(["app"]), $"strict: {strict.Failure}, ran {string.Join(", ", strict.Ran)}");
        ok &= Expect(strict.Failure?.OutputTail.SequenceEqual(["menu"]) == true, $"strict: the tail is {string.Join("|", strict.Failure?.OutputTail ?? [])}");
        ok &= Expect(!strict.Stderr.Contains("Warning", StringComparison.Ordinal), $"strict: {strict.Stderr}");
        ok &= Expect(strict.StopAtProblem[0], "strict: a wait that gives up ends the step");

        // continue-on-error: a warning, with --strict too.
        var allowed = RunSteps(Yaml("    continue-on-error: true\n"), strict: true, Run);
        ok &= Expect(allowed.Failure is null && allowed.Ran.Count == 2 && allowed.Stderr.Contains($"Warning: step 1 {problem}", StringComparison.Ordinal), $"continue-on-error: {allowed.Failure}, {allowed.Stderr}");
        ok &= Expect(!allowed.StopAtProblem[0], "continue-on-error: a wait that gives up does not end the step");

        // An exit code says more than the keys that the command left unread.
        var failed = RunSteps(Yaml(""), strict: true, step => Run(step) with { ExitCode = 5 });
        ok &= Expect(failed.Failure is { ExitCode: 5, Problem: null }, $"exit code: {failed.Failure}");

        // A show: none step stops with or without --strict, unless it may fail.
        var hidden = RunSteps(Yaml("    show: none\n"), strict: false, Run);
        ok &= Expect(hidden.Failure is { Number: 1, Hidden: true, Problem: problem } && hidden.Ran.Count == 1 && hidden.StopAtProblem[0], $"show: none: {hidden.Failure}");
        var hiddenAllowed = RunSteps(Yaml("    show: none\n    continue-on-error: true\n"), strict: true, Run);
        return ok & Expect(hiddenAllowed.Failure is null && hiddenAllowed.Ran.Count == 2 && hiddenAllowed.Stderr.Contains($"Warning: step 1 {problem}", StringComparison.Ordinal), $"show: none with continue-on-error: {hiddenAllowed.Failure}, {hiddenAllowed.Stderr}");
    }

    internal static bool StepsWithInputGetTheRecordingsCursor()
    {
        // The cursor a program's query is answered with: where the recording's cursor is as the command starts. Only a PTY
        // step with keys or a timeout can answer, and only where no ConPTY does.
        const string yaml = """
            shell: bash
            width: 20
            height: 6
            steps:
              - echo one
              - run: app
                pty: true
                timeout: 5
              - run: plain
                pty: true
              - run: hidden
                pty: true
                show: none
                keys:
                  - wait: "x"
              - run: last
                pty: true
                keys:
                  - key: enter
            """;
        static List<string> Cursors(string yaml, bool answer)
        {
            var cursors = new List<string>();
            GenerateAsync(ParseScenario(yaml), new GenerateOptions { LogRunning = false, AnswerCursorQueries = answer }, step =>
            {
                cursors.Add($"{step.Command.Cmd} {(step.QueryCursor is { } cursor ? $"{cursor.Row},{cursor.Column}" : "none")} {(step.PtyStartCursor is null ? "" : "start")}".TrimEnd());
                return Task.FromResult(step.UsePty ? PtyOutput("out\r\n") : CommandExecution.FromPipeStream("1\n2\n3\n", "", 0, [new PipeStreamChunk(TimeSpan.FromMilliseconds(5), false, "1\n2\n3\n")]));
            }).GetAwaiter().GetResult();
            return cursors;
        }

        // Rows 1-4 are the first step, and the command typed on row 5 ends on row 6. By the last step the screen of 6
        // rows has scrolled, and the cursor is on its last row.
        var answered = Cursors(yaml, answer: true);
        var plain = Cursors(yaml, answer: false);
        return Expect(answered.SequenceEqual(["echo one none", "app 6,1", "plain none", "hidden 6,1", "last 6,1"]), $"answered: {string.Join(" | ", answered)}")
            & Expect(plain.All(static line => line.EndsWith("none", StringComparison.Ordinal)), $"not answered: {string.Join(" | ", plain)}");
    }

    internal static bool IntegrationCursorQueriesAreAnswered(string repoRoot)
    {
        // ConPTY answers them on Windows.
        if (OperatingSystem.IsWindows())
        {
            Skip.Test("not on Windows: ConPTY answers");
            return true;
        }

        if (!TryGetBinary(out var bin))
            return true;

        var run = RunFixture(bin, repoRoot, "step-input-cursor-query.yaml", "--strict");
        return Expect(run.ExitCode == 0, $"exit {run.ExitCode}: {run.Stderr}")
            & Expect(run.Text.Contains("at 4 1.", StringComparison.Ordinal), $"the first program: {run.Text}")
            & Expect(run.Text.Contains("\r\nabc at 8 4.", StringComparison.Ordinal), $"the second program: {run.Text}");
    }

    internal static bool IntegrationArrowsFollowTheCursorKeyMode(string repoRoot)
    {
        if (!TryGetBinary(out var bin))
            return true;

        // On Windows bash reads VT input, which ConPTY passes on as it is written.
        var run = RunFixture(bin, repoRoot, "step-input-cursor-keys.yaml", "--strict");
        return Expect(run.ExitCode == 0, $"exit {run.ExitCode}: {run.Stderr}")
            & Expect(run.Text.Contains("got OB OH [B.", StringComparison.Ordinal), $"the keys the program read: {run.Text}");
    }

    internal static bool IntegrationLinesThatWrapOnTheLastRow(string repoRoot)
    {
        if (!TryGetBinary(out var bin))
            return true;

        // On Windows ConPTY writes such a line in two (ConPtyWraps). The token in it is hidden, and a wait finds its text.
        var run = RunFixture(bin, repoRoot, "pty-wrap-last-row.yaml", "--strict");
        return Expect(run.ExitCode == 0, $"exit {run.ExitCode}: {run.Stderr}")
            & Expect(run.Text.Contains(" ghp_************************************\r\n", StringComparison.Ordinal), $"the token: {run.Text}")
            & Expect(run.Text.Contains("0000 Overwrite the file?", StringComparison.Ordinal) && run.Text.Contains("got yes.", StringComparison.Ordinal), $"the prompt: {run.Text}")
            & Expect(!run.Text.Contains("\u001b[9;60H", StringComparison.Ordinal), $"a wrap is left: {run.Text}");
    }

    internal static bool FailureShowsTheScreen()
    {
        // A TUI draws on the alternate screen by moving the cursor, and leaves it when Ctrl+C stops it.
        var execution = new CommandExecution(0, true, "", "",
        [
            new(TimeSpan.FromSeconds(1), Encoding.UTF8.GetBytes("\u001b[?1049h\u001b[2J\u001b[2;3H\u001b[32mTodo\u001b[0m\u001b[4;3H日本 q quit")),
            new(TimeSpan.FromSeconds(3), Encoding.UTF8.GetBytes("\u001b[?1049lbye\r\n")),
        ], null, null);
        var stopped = FailureScreenTail(execution with { StoppedAt = TimeSpan.FromSeconds(2) }, 30, 6);
        var ended = FailureScreenTail(execution, 30, 6);
        var long_ = FailureScreenTail(PtyOutput(string.Join("\r\n", Enumerable.Range(1, 40))), 30, 40, maxLines: 3);
        return Expect(stopped.SequenceEqual(["  Todo", "", "  日本 q quit"]), $"the screen when it was stopped: {string.Join("|", stopped)}")
            & Expect(ended.SequenceEqual(["bye"]), $"the screen at the end: {string.Join("|", ended)}")
            & Expect(long_.SequenceEqual(["38", "39", "40"]), $"the last lines: {string.Join("|", long_)}")
            & Expect(FailureScreenTail(PtyOutput(""), 30, 6).Count == 0, "no output");
    }

    internal static bool BackgroundFailureStopsBeforeTheNextStep()
    {
        const string yaml = "shell: bash\nsteps:\n  - echo one\n  - echo two\n";
        var failure = new FailedStep(9, "serve", 3, []) { Background = true, AfterReady = true, Problem = "exited 3 before the recording ended" };
        static CommandExecution Run(StepStart step) => CommandExecution.FromPipeStream("x\n", "", 0, [new PipeStreamChunk(TimeSpan.FromMilliseconds(5), false, "x\n")]);

        // The command fails while the first step runs: the second does not run.
        var asked = 0;
        var before = RunSteps(yaml, strict: true, Run, () => ++asked >= 2 ? failure : null);
        var ok = Expect(ReferenceEquals(before.Failure, failure) && before.Ran.SequenceEqual(["echo one"]), $"before the next step: {before.Failure}, ran {string.Join(", ", before.Ran)}");

        // It fails while the last step runs.
        asked = 0;
        var last = RunSteps(yaml, strict: true, Run, () => ++asked >= 3 ? failure : null);
        return ok
            & Expect(ReferenceEquals(last.Failure, failure) && last.Ran.Count == 2, $"after the last step: {last.Failure}, ran {string.Join(", ", last.Ran)}")
            & Expect(RunSteps(yaml, strict: true, Run, () => null).Failure is null, "nothing failed");
    }

    internal static bool IntegrationKeysReachTheCommand(string repoRoot)
    {
        if (!TryGetBinary(out var bin))
            return true;

        var run = RunFixture(bin, repoRoot, "step-input-keys.yaml");
        return Expect(run.ExitCode == 0, $"exit {run.ExitCode}: {run.Stderr}")
            && Expect(run.Text.Contains("hello:abc", StringComparison.Ordinal), $"read did not get the typed keys; cast text: {run.Text}");
    }

    internal static bool IntegrationTimeoutStopsCommands(string repoRoot)
    {
        if (!TryGetBinary(out var bin))
            return true;

        var run = RunFixture(bin, repoRoot, "step-input-timeout.yaml");
        // Three steps of 1 s, one of them with the 2 s Ctrl+C grace and the SIGTERM second, plus typing and startup.
        // Without the timeouts the run takes at least 90 s.
        var ok = Expect(run.ExitCode == 0, $"exit {run.ExitCode}: {run.Stderr}");
        ok &= Expect(run.Elapsed < TimeSpan.FromSeconds(40), $"took {run.Elapsed.TotalSeconds:F1} s");
        ok &= Expect(run.Text.Contains("interrupted", StringComparison.Ordinal), $"Ctrl+C did not reach the trap; cast text: {run.Text}");
        ok &= Expect(run.Text.Contains("pipe-started", StringComparison.Ordinal), "the pipe step lost what it printed before the timeout");
        ok &= Expect(run.Text.Contains("after-timeouts", StringComparison.Ordinal), "the step after the timeouts did not run");
        ok &= Expect(Regex.Matches(run.Stderr, @"stopped after 1 s \(timeout\)").Count == 3, $"expected three stop lines in stderr: {run.Stderr}");
        ok &= Expect(!run.Stderr.Contains("exited with code", StringComparison.Ordinal), $"a stop by timeout warned as a failure: {run.Stderr}");
        return ok;
    }

    internal static bool IntegrationTimeoutDoesNotWaitForAProcessTheKillMissed(string repoRoot)
    {
        if (!TryGetBinary(out var bin))
            return true;

        var run = RunFixture(bin, repoRoot, "step-input-timeout-escaped.yaml");
        // The stop after 1 s and 2 s of reading after it, plus typing and startup. Waiting for the pipe takes 30 s.
        var ok = Expect(run.ExitCode == 0, $"exit {run.ExitCode}: {run.Stderr}");
        ok &= Expect(run.Elapsed < TimeSpan.FromSeconds(20), $"took {run.Elapsed.TotalSeconds:F1} s");
        ok &= Expect(run.Text.Contains("escaped-started", StringComparison.Ordinal), "the step lost what it printed before the timeout");
        ok &= Expect(run.Text.Contains("after-escape", StringComparison.Ordinal), "the step after it did not run");
        return ok;
    }

    internal static bool IntegrationPipeStepGetsNoInput(string repoRoot)
    {
        if (!TryGetBinary(out var bin))
            return true;

        // scenetake's input is a pipe that stays open with nothing in it, as a terminal is when no one types. pre and a
        // step that read it get the end of input at once.
        var run = RunFixtureWithInput(bin, repoRoot, "step-input-stdin.yaml", keepInputOpen: true, []);
        var ok = Expect(run.ExitCode == 0, $"exit {run.ExitCode}: {run.Stderr}");
        ok &= Expect(run.Elapsed < TimeSpan.FromSeconds(30), $"took {run.Elapsed.TotalSeconds:F1} s");
        ok &= Expect(run.Text.Contains("step-read:[]", StringComparison.Ordinal) && run.Text.Contains("after-read", StringComparison.Ordinal),
            $"cast text: {run.Text}");
        ok &= Expect(run.Stderr.Contains("pre-read:[]", StringComparison.Ordinal), $"stderr: {run.Stderr}");
        return ok;
    }

    internal static bool IntegrationKeysWithoutPtyStopBeforeRecording(string repoRoot)
    {
        if (!TryGetBinary(out var bin))
            return true;

        var run = RunFixture(bin, repoRoot, "step-input-keys-without-pty.yaml");
        return Expect(run.ExitCode != 0, "a keys step without pty was recorded")
            && Expect(run.Stderr.Contains("Step 1 key 'keys' requires 'pty: true'", StringComparison.Ordinal), $"stderr: {run.Stderr}")
            && Expect(!run.Stderr.Contains("running:", StringComparison.Ordinal), "a step ran before the error");
    }

    internal static bool IntegrationWaitTypesWhenTheTextAppears(string repoRoot)
    {
        if (!TryGetBinary(out var bin))
            return true;

        var run = RunFixture(bin, repoRoot, "step-input-wait.yaml");
        var ok = Expect(run.ExitCode == 0, $"exit {run.ExitCode}: {run.Stderr}");
        // Typed at once, the answer would go to the read before the prompt, and the prompt would get nothing.
        ok &= Expect(run.Text.Contains("hello:abc early:.", StringComparison.Ordinal),
            $"the answer was not typed after the prompt; cast text: {run.Text}");
        // Each wait for the same prompt finds a prompt of its own: a second wait that matched the first prompt again
        // would type b before the second early read, which would take it.
        ok &= Expect(run.Text.Contains("got:a\r", StringComparison.Ordinal) && run.Text.Contains("got:b\r", StringComparison.Ordinal),
            $"a prompt did not get its answer; cast text: {run.Text}");
        ok &= Expect(!run.Stderr.Contains("goes on without it", StringComparison.Ordinal), $"a wait gave up: {run.Stderr}");
        return ok;
    }

    internal static bool IntegrationWaitGivesUp(string repoRoot)
    {
        if (!TryGetBinary(out var bin))
            return true;

        var run = RunFixture(bin, repoRoot, "step-input-wait-missing.yaml");
        var ok = Expect(run.ExitCode == 0, $"exit {run.ExitCode}: {run.Stderr}");
        // Without a timeout the wait gives up after 10 s and the keys go on: Ctrl+C ends the sleep.
        ok &= Expect(run.Stderr.Contains("Warning: step 1 keys entry 1 waited 10 s for \"never printed\" and goes on without it", StringComparison.Ordinal),
            $"no warning for the wait that gave up: {run.Stderr}");
        // With a timeout the wait lasts until it, and the warning says that its text did not come.
        ok &= Expect(run.Stderr.Contains("stopped after 2 s (timeout)", StringComparison.Ordinal), $"the step timeout did not stop the wait: {run.Stderr}");
        ok &= Expect(run.Stderr.Contains("Warning: step 2 keys entry 1 waited for \"never printed\" until the timeout (2 s), and the output did not show it", StringComparison.Ordinal),
            $"no warning for the wait that the timeout ended: {run.Stderr}");
        ok &= Expect(Regex.Matches(run.Stderr, "goes on without it").Count == 1, $"the step with a timeout gave up its wait: {run.Stderr}");
        ok &= Expect(run.Text.Contains("after-waits", StringComparison.Ordinal), "the step after the waits did not run");
        // 10 s, the 2 s timeout, typing, startup. Without the limit the first sleep alone takes 30 s.
        ok &= Expect(run.Elapsed < TimeSpan.FromSeconds(28), $"took {run.Elapsed.TotalSeconds:F1} s");
        return ok;
    }

    internal static bool IntegrationStrictChecksTheWaits(string repoRoot)
    {
        if (!TryGetBinary(out var bin))
            return true;

        // Every wait finds its text: in what the command prints as it ends, and before a timeout that ends it.
        var run = RunFixture(bin, repoRoot, "step-input-wait-checks.yaml", "--strict");
        var ok = Expect(run.ExitCode == 0, $"exit {run.ExitCode}: {run.Stderr}");
        ok &= Expect(!run.Stderr.Contains("Warning", StringComparison.Ordinal), $"a warning: {run.Stderr}");
        ok &= Expect(run.Text.Contains("hello:abc", StringComparison.Ordinal) && run.Text.Contains("after-checks", StringComparison.Ordinal), $"cast text: {run.Text}");

        // The first step of this one may go differently (continue-on-error), the second may not.
        var missing = RunFixture(bin, repoRoot, "step-input-wait-missing.yaml", "--strict");
        ok &= Expect(missing.ExitCode == 1 && missing.Text.Length == 0, $"exit {missing.ExitCode}, cast {missing.Text.Length}: {missing.Stderr}");
        ok &= Expect(missing.Stderr.Contains("keys entry 1 waited 10 s for \"never printed\" and goes on without it", StringComparison.Ordinal), $"the first step: {missing.Stderr}");
        ok &= Expect(missing.Stderr.Contains("Error: --strict stopped at step 2: keys entry 1 waited for \"never printed\" until the timeout (2 s), and the output did not show it: echo second; sleep 30", StringComparison.Ordinal)
            && missing.Stderr.Contains("  | second", StringComparison.Ordinal), $"the second step: {missing.Stderr}");
        return ok & Expect(!missing.Stderr.Contains("running: echo after-waits", StringComparison.Ordinal), $"the step after it ran: {missing.Stderr}");
    }

    internal static bool IntegrationCommandEndsBeforeTheWait(string repoRoot)
    {
        if (!TryGetBinary(out var bin))
            return true;

        const string problem = "keys entry 1 waited for \"name?\", and the command ended before its output showed it";
        var plain = RunFixture(bin, repoRoot, "step-input-wait-ended.yaml");
        var strict = RunFixture(bin, repoRoot, "step-input-wait-ended.yaml", "--strict");
        return Expect(plain.ExitCode == 0 && plain.Stderr.Contains($"Warning: step 1 {problem}", StringComparison.Ordinal) && plain.Text.Contains("after-ended", StringComparison.Ordinal), $"plain {plain.ExitCode}: {plain.Stderr}")
            & Expect(strict.ExitCode == 1 && strict.Stderr.Contains($"Error: --strict stopped at step 1: {problem}: printf", StringComparison.Ordinal), $"strict {strict.ExitCode}: {strict.Stderr}")
            & Expect(strict.Stderr.Contains("  | one", StringComparison.Ordinal) && strict.Stderr.Contains("  | two", StringComparison.Ordinal), $"strict, the screen: {strict.Stderr}")
            & Expect(strict.Stderr.Contains("post-ran", StringComparison.Ordinal) && strict.Text.Length == 0, $"strict, post and the cast: {strict.Stderr}");
    }

    internal static bool IntegrationHiddenStepKeysStop(string repoRoot)
    {
        if (!TryGetBinary(out var bin))
            return true;

        var run = RunFixture(bin, repoRoot, "step-input-wait-hidden.yaml");
        return Expect(run.ExitCode == 1 && run.Text.Length == 0, $"exit {run.ExitCode}: {run.Stderr}")
            & Expect(run.Stderr.Contains("Error: step 1 (show: none) keys entry 1 waited for \"never printed\" until the timeout (2 s), and the output did not show it: echo preparing", StringComparison.Ordinal), run.Stderr)
            & Expect(run.Stderr.Contains("post-ran", StringComparison.Ordinal) && !run.Stderr.Contains("running: echo after-hidden", StringComparison.Ordinal), run.Stderr);
    }

    internal static bool IntegrationSaveKeysNeedsAnInteractiveStep(string repoRoot)
    {
        if (!TryGetBinary(out var bin))
            return true;

        var keys = Path.Combine(Path.GetTempPath(), $"scenetake-keys-{Guid.NewGuid():N}.yaml");
        var run = RunFixture(bin, repoRoot, "step-input-keys.yaml", "--save-keys", keys);
        return Expect(run.ExitCode != 0, "--save-keys without an interactive step recorded")
            && Expect(run.Stderr.Contains("--save-keys saves the keys typed in 'interactive: true' steps, and this scenario has none", StringComparison.Ordinal), $"stderr: {run.Stderr}")
            && Expect(!run.Stderr.Contains("running:", StringComparison.Ordinal), "a step ran before the error")
            && Expect(!File.Exists(keys), "a keys file was written");
    }

    internal static bool TryGetBinary(out string bin)
    {
        bin = TestEnv.Binary;
        return true;
    }

    internal static (int ExitCode, string Stderr, string Text, TimeSpan Elapsed) RunFixture(string bin, string repoRoot, string fixture, params string[] options) =>
        RunFixtureWithInput(bin, repoRoot, fixture, keepInputOpen: false, options);

    // keepInputOpen: scenetake's input is a pipe that this process holds open and never writes to.
    internal static (int ExitCode, string Stderr, string Text, TimeSpan Elapsed) RunFixtureWithInput(string bin, string repoRoot, string fixture, bool keepInputOpen, string[] options)
    {
        var stem = Path.Combine(Path.GetTempPath(), $"scenetake-step-input-{Guid.NewGuid():N}");
        var psi = new ProcessStartInfo(bin)
        {
            RedirectStandardInput = keepInputOpen,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = repoRoot,
        };
        foreach (var option in options)
            psi.ArgumentList.Add(option);
        psi.ArgumentList.Add(Path.Combine("tests", "fixtures", fixture));
        psi.ArgumentList.Add(stem);

        var stopwatch = Stopwatch.StartNew();
        using var process = Process.Start(psi)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(TimeSpan.FromSeconds(120)))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"{fixture} ran for over 120 s");
        }

        stopwatch.Stop();
        var cast = stem + ".cast";
        var text = File.Exists(cast) ? CastText(cast) : "";
        if (File.Exists(cast))
            File.Delete(cast);
        return (process.ExitCode, stdout.Result + stderr.Result, text, stopwatch.Elapsed);
    }

    // The output events of a cast as plain text, without escape sequences.
    internal static string CastText(string path)
    {
        var builder = new StringBuilder();
        foreach (var line in File.ReadLines(path).Skip(1))
        {
            using var json = JsonDocument.Parse(line);
            if (json.RootElement[1].GetString() == "o")
                builder.Append(json.RootElement[2].GetString());
        }

        return Regex.Replace(builder.ToString(), @"\x1b(\[[0-9;?]*[ -/]*[@-~]|\][^\x07\x1b]*(\x07|\x1b\\)|[()][0-9A-Za-z]|[=>78])", "");
    }

    internal static string Indent(string text) => string.Join('\n', text.Split('\n').Select(static line => "  " + line));

    // A string with its control characters escaped, for messages. JsonSerializer has no reflection in these builds.
    internal static string Show(string? text) =>
        text is null ? "null" : "\"" + string.Concat(text.Select(static c => char.IsControl(c) ? $"\\u{(int)c:x4}" : c.ToString())) + "\"";

}
