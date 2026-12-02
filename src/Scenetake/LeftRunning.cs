namespace Scenetake;

/// <summary>
/// A command that starts a program and leaves it running, as <c>npm run dev &amp;</c> does (spec_scenario.md → Background
/// steps). A pipe step's output ends only when that program ends, so scenetake waited for a server without a word. A PTY
/// step's terminal closes with its shell, which ends the program, so a later step found no server.
/// </summary>
static class LeftRunning
{
    /// <summary>How long after its shell ended a command's output may stay open before the warning.</summary>
    internal static readonly TimeSpan WarnAfter = TimeSpan.FromSeconds(5);

    internal static string StepWarning(int step, string cmd, bool capture) => capture
        ? $"Warning: the command ended, but a program it started still runs and keeps its output open, so the recording waits for it: {cmd}"
        : $"Warning: step {step} ended, but a program it started still runs and keeps its output open, so the recording waits for it: {cmd}{Environment.NewLine}"
            + "  A server that later steps call belongs in a step with 'background: true', without '&'.";

    internal static string PhaseWarning(string phase, string cmd) =>
        $"Warning: a {phase} command ended, but a program it started still runs and keeps its output open, so scenetake waits for it: {cmd}"
        + (phase == "pre" ? $"{Environment.NewLine}  A server that the steps call belongs in a step with 'background: true', without '&'. It is stopped before post." : "");

    internal static string TerminalWarning(int step, bool capture) => capture
        ? "Warning: the command ends in '&', and its terminal closes when its shell ends, which ends the program it started. Leave the '&' out, with --timeout for a program that does not end by itself."
        : $"Warning: step {step} ends in '&', and a pty step's terminal closes when its shell ends, which ends the program it started."
            + $"{Environment.NewLine}  A server that later steps call belongs in a step with 'background: true', without '&' and 'pty: true'.";

    /// <summary>
    /// Whether <paramref name="cmd"/> ends by starting a program in the background. In cmd, <c>&amp;</c> only separates
    /// commands.
    /// </summary>
    internal static bool EndsInAmpersand(string cmd, string shell)
    {
        var text = cmd.AsSpan().TrimEnd();
        return text.EndsWith("&") && !text.EndsWith("&&") && !text.EndsWith("\\&") && !text.EndsWith("`&")
            && !Path.GetFileNameWithoutExtension(shell).Equals("cmd", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Waits until a command's output ends, after its shell did, and writes <paramref name="warning"/> when that takes
    /// more than <see cref="WarnAfter"/>.
    /// </summary>
    internal static async Task WaitForEndAsync(Task output, string? warning, CancellationToken cancel)
    {
        if (warning is not null
            && await Task.WhenAny(output, Task.Delay(WarnAfter, cancel)) != output
            && !cancel.IsCancellationRequested)
        {
            Console.Error.WriteLine(warning);
        }

        await output.WaitAsync(cancel);
    }
}
