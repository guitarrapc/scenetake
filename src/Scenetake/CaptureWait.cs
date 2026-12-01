using System.Text;

namespace Scenetake;

/// <summary>
/// A capture whose command goes on because it waits for a key, as vim, a pager, and a prompt do (spec_cli.md → Capture).
/// It runs in a PTY of its own that nobody types into, and shows nothing here, so <c>scenetake capture -- vim</c> stayed
/// at its first line, and the keys pressed went to the terminal around it, without a word about why.
/// </summary>
static class CaptureWait
{
    /// <summary>How long a command runs before the note.</summary>
    internal static readonly TimeSpan NoteAfter = TimeSpan.FromSeconds(5);

    internal const string InteractiveNeedsTerminal =
        "--interactive needs a real terminal to type in (stdin and stdout must not be redirected). Without one, use --timeout, or a scenario with 'keys', which scenetake types.";

    /// <param name="savedScenario">The <c>--save-scenario</c> file, which is there by now, so the same capture is refused and its step takes the keys instead. Null without one.</param>
    /// <param name="terminal">Whether a person is at a terminal, who can press Ctrl+C and type.</param>
    /// <param name="finalScreen">Whether the output is a still of the final screen: a stopped TUI has left its screen by then.</param>
    internal static string Note(string? savedScenario, bool terminal, bool finalScreen)
    {
        var note = new StringBuilder("Note: the command still runs after 5 s. A program that waits for keys, such as vim, gets none here.");
        note.AppendLine().Append(terminal ? "  Stop it with Ctrl+C, and " : "  Stop it, and ")
            .Append(savedScenario is null ? "use one of these:" : $"give the step in {savedScenario} one of these:");
        void Line(string what, string does) => note.AppendLine().Append("    ").Append(what.PadRight(26)).Append(does);

        if (terminal)
            Line(savedScenario is null ? "--interactive" : "'interactive: true'", "type into it yourself");
        if (!finalScreen)
            Line(savedScenario is null ? "--timeout 5" : "'timeout: 5'", "record it until it is stopped after 5 s");
        else if (savedScenario is null)
            Line("--timeout 5 --at 4", "draw its screen before it is stopped after 5 s");
        else
            Line("'timeout: 5'", "with 'at: 4' in outputs, draw its screen before it is stopped after 5 s");
        Line(savedScenario is null ? "'keys' in a scenario" : "'keys'", "keys that scenetake types");
        return note.ToString();
    }

    /// <summary>Writes <paramref name="note"/> when <paramref name="command"/> takes longer than <see cref="NoteAfter"/>.</summary>
    internal static async Task NoteAsync(Task command, string note)
    {
        using var cancel = new CancellationTokenSource();
        if (await Task.WhenAny(command, Task.Delay(NoteAfter, cancel.Token)) != command)
            Console.Error.WriteLine(note);
        cancel.Cancel();
    }
}
