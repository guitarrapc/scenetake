using Scenetake.Core;

namespace Scenetake;

/// <summary>
/// How far a PTY step's <c>keys</c> have been played, and what is said when the step ends before they all were
/// (spec_pty.md → Keys that did not play). The keys are written by one task, and looked at by the one that runs the step.
/// </summary>
internal sealed class KeysPlay(IReadOnlyList<ScenarioCast.KeyAction> keys)
{
    private readonly TaskCompletionSource<string> _gaveUp = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private volatile Task? _openWait;
    private volatile int _next;

    /// <summary>The action being played.</summary>
    internal int Next => _next;

    /// <summary>The wait being played, which completes when the output shows its text. Null while a key or a sleep is.</summary>
    internal Task? OpenWait
    {
        get => _openWait;
        set => _openWait = value;
    }

    /// <summary>Completes with the problem when a wait gave up in a step that stops then.</summary>
    internal Task<string> GaveUp => _gaveUp.Task;

    internal void GiveUp(string problem) => _gaveUp.TrySetResult(problem);

    /// <summary>The action has been played: the next one comes.</summary>
    internal void Done()
    {
        _openWait = null;
        _next++;
    }

    /// <summary>The problem of a step that its timeout stops now: an action it did not come to, or null.</summary>
    internal string? ProblemAtTimeout(double timeout)
    {
        var next = _next;
        var open = _openWait;
        // The wait found its text just now, and the writer has not gone on yet.
        if (open is { IsCompleted: true })
            (next, open) = (next + 1, null);
        if (next >= keys.Count)
            return null;

        var key = keys[next];
        var seconds = RenderSettingsResolver.FormatSeconds(timeout);
        return open is not null && key.Wait is { } text
            ? $"keys entry {key.Entry} waited for {JsonEscape.JsonString(text)} until the timeout ({seconds} s), and the output did not show it"
            : $"keys entry {key.Entry} was not played before the timeout ({seconds} s)";
    }

    /// <summary>
    /// The problem of a step whose command ended by itself: a wait whose text did not come, or null. Keys left over are
    /// none, as a person stops typing into a closed program. <paramref name="output"/> holds all the output there is.
    /// </summary>
    internal string? ProblemAtExit(PtyOutputWatcher? output)
    {
        var typed = true;
        for (var i = _next; i < keys.Count; i++)
        {
            if (keys[i].Wait is not { } text)
            {
                typed = false;
                continue;
            }

            // A wait after a key that was not written looks for the answer to it, which cannot be there.
            var found = typed && (i == _next && _openWait is { } open ? open : output?.WaitAsync(text)) is { IsCompleted: true };
            if (!found)
                return $"keys entry {keys[i].Entry} waited for {JsonEscape.JsonString(text)}, and the command ended before its output showed it";
        }

        return null;
    }
}
