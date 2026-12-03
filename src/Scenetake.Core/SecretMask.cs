using System.Buffers;
using System.Globalization;
using System.Text;

namespace Scenetake.Core;

/// <summary>
/// Hides secrets in what a recording shows: the texts in <c>settings.mask</c>, and with <c>settings.mask-auto</c> (on
/// by default) known token formats, the values of <c>KEY=value</c> pairs whose key names a secret, passwords in URLs,
/// Bearer tokens, JSON Web Tokens, private key blocks, and the values of the environment's secret variables. Each
/// hidden character becomes <c>*</c>, two for a wide character, so every line keeps its width and a full-screen
/// program's layout stays in place.
/// </summary>
/// <remarks>
/// The masker reads a step's output as one stream, so a secret split across two reads is found. It skips color codes
/// (SGR) and control strings such as OSC, so a secret that a tool colors in parts is found too. Cursor moves end a run
/// of text: text that a full-screen program draws in different places is not joined. A token keeps its recognizable
/// prefix (<c>ghp_****</c>), and a pair keeps its key, so a reader still sees what was hidden.
/// Patterns are matched by hand-written scanners: a regular expression engine would add about half a megabyte to the
/// Native AOT binary.
/// </remarks>
internal sealed class SecretMasker
{
    internal const char MaskChar = '*';

    /// <summary>Environment values shorter than this are not hidden: short values such as <c>1</c> or <c>true</c> are everywhere.</summary>
    internal const int MinEnvironmentValueLength = 8;

    // A value shorter than this is not taken as a secret in a KEY=value pair: `token_count: 5` stays.
    private const int MinPairValueLength = 4;

    /// <summary>A computer name or git name shorter than this is not hidden: <c>me</c> is everywhere.</summary>
    internal const int MinPersonalLength = 3;

    // This file avoids LINQ, tuples in collections, and other generics over value types: Native AOT compiles a copy of
    // such code for each value type, and the first version of this masker cost 84 KB of binary.
    private string[] _literals;
    private string[] _literalLabels;
    private readonly PersonalDetail[] _personal;
    private readonly bool _auto;
    private readonly Dictionary<string, int> _counts = new(StringComparer.Ordinal);
    // The secrets counted so far, so a value that shows again is not counted again.
    private readonly HashSet<string> _counted = new(StringComparer.Ordinal);
    // Each way a command may write the folder that shows as a stand-in (FindPaths), longest first. The stand-in is
    // written as that way writes its separators.
    private readonly string[] _pathTexts;
    private readonly byte[][] _pathStandIns;
    // For each way, the stand-in when it is a path under that way's own text, as `~/demo/app` is under `~/demo`, or
    // null. Text there that already reads as the stand-in stays, or it would grow each time a replay masks it again.
    private readonly string?[] _pathStandInsUnder;
    private bool _brokenPath;

    private SecretMasker(List<string> literals, List<string> labels, List<PersonalDetail> personal, bool auto, List<PathStandIn> paths)
    {
        SortLongestFirst(literals, labels);
        _literals = literals.ToArray();
        _literalLabels = labels.ToArray();
        // Longest first, as for the listed texts: a git email that holds the git name is hidden as an email.
        _personal = personal.ToArray();
        Array.Sort(_personal, static (a, b) => b.Value.Length.CompareTo(a.Value.Length));
        _auto = auto;

        var texts = new List<string>();
        var standIns = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths)
            AddSpellings(path, texts, standIns, seen);

        // Longest first, keeping the order of equal lengths. The lists are short.
        for (var i = 1; i < texts.Count; i++)
        {
            for (var j = i; j > 0 && texts[j].Length > texts[j - 1].Length; j--)
            {
                (texts[j], texts[j - 1]) = (texts[j - 1], texts[j]);
                (standIns[j], standIns[j - 1]) = (standIns[j - 1], standIns[j]);
            }
        }

        _pathTexts = texts.ToArray();
        _pathStandIns = new byte[standIns.Count][];
        _pathStandInsUnder = new string?[standIns.Count];
        for (var i = 0; i < standIns.Count; i++)
        {
            _pathStandIns[i] = Encoding.UTF8.GetBytes(standIns[i]);
            if (standIns[i].Length > texts[i].Length && standIns[i].StartsWith(texts[i], StringComparison.OrdinalIgnoreCase))
                _pathStandInsUnder[i] = standIns[i];
        }
    }

    /// <summary>
    /// Each way a command writes <paramref name="path"/>'s folder, with its stand-in written the same way. A Windows
    /// folder is <c>C:\Users\ada</c>, <c>C:/Users/ada</c> (Git Bash's <c>pwd -W</c>, Node.js), Git Bash's
    /// <c>/c/Users/ada</c>, and <c>C:\\Users\\ada</c> in JSON. A Unix folder is its path. A folder from <c>~</c> is
    /// <c>~/demo</c>, and <c>~\demo</c> as a PowerShell prompt writes it. A root folder has none: every path starts with it.
    /// </summary>
    private static void AddSpellings(PathStandIn path, List<string> texts, List<string> standIns, HashSet<string> seen)
    {
        var folder = path.Folder.TrimEnd('/', '\\');
        // `cwd-as: ~/my-app/` would show a path under it as ~/my-app//src. A stand-in that is only a separator, or has a
        // colon before it as a drive's root does, keeps it, and a path under the folder then shows two separators.
        var trimmed = path.StandIn.TrimEnd('/', '\\');
        var shown = trimmed.Length == 0 || trimmed.EndsWith(':') ? path.StandIn : trimmed;
        if (folder.Length > 2 && folder[0] == '~' && folder[1] is '/' or '\\')
        {
            var slash = folder.Replace('\\', '/');
            Add(slash, shown.Replace('\\', '/'));
            Add(slash.Replace('/', '\\'), shown.Replace('/', '\\'));
        }
        else if (folder.Length >= 2 && char.IsAsciiLetter(folder[0]) && folder[1] == ':')
        {
            if (folder.Length == 2)
                return;

            var back = folder.Replace('/', '\\');
            var slash = folder.Replace('\\', '/');
            var standInBack = shown.Replace('/', '\\');
            var standInSlash = shown.Replace('\\', '/');
            Add(back, standInBack);
            Add(slash, standInSlash);
            Add("/" + char.ToLowerInvariant(folder[0]) + slash[2..], standInSlash);
            Add(back.Replace(@"\", @"\\", StringComparison.Ordinal), standInBack.Replace(@"\", @"\\", StringComparison.Ordinal));
        }
        else if (folder.StartsWith('/'))
        {
            Add(folder, shown.Replace('\\', '/'));
        }

        void Add(string text, string standIn)
        {
            if (!seen.Add(text))
                return;
            texts.Add(text);
            standIns.Add(standIn);
        }
    }

    // Longest first, so a listed text that contains another one is hidden as a whole. The lists are short.
    private static void SortLongestFirst(List<string> literals, List<string> labels)
    {
        for (var i = 1; i < literals.Count; i++)
        {
            for (var j = i; j > 0 && literals[j].Length > literals[j - 1].Length; j--)
            {
                (literals[j], literals[j - 1]) = (literals[j - 1], literals[j]);
                (labels[j], labels[j - 1]) = (labels[j - 1], labels[j]);
            }
        }
    }

    /// <summary>
    /// Adds the values of secret variables that a command exported for the steps after it (ShellState), so a later
    /// command that prints one shows stars, as for the variables scenetake started with. Only with mask-auto.
    /// </summary>
    internal void Learn(List<KeyValuePair<string, string?>>? environment)
    {
        if (!_auto || environment is null || environment.Count == 0)
            return;

        var literals = new List<string>(_literals);
        var labels = new List<string>(_literalLabels);
        var added = false;
        foreach (var (name, value) in environment)
        {
            if (value is { Length: >= MinEnvironmentValueLength } && IsSecretKey(name) && !IsNonSecretValue(value) && !literals.Contains(value))
            {
                literals.Add(value);
                labels.Add("environment value");
                added = true;
            }
        }

        if (!added)
            return;

        SortLongestFirst(literals, labels);
        _literals = literals.ToArray();
        _literalLabels = labels.ToArray();
    }

    /// <summary>
    /// The masker for a scenario, or null when it would hide nothing: no <c>settings.mask</c> texts,
    /// <c>settings.mask-auto: false</c>, and no personal details to hide. <paramref name="environment"/> gives the
    /// values of secret variables to hide, and <paramref name="personal"/> the details that name the person who
    /// records, which <c>settings.mask-personal: false</c> leaves shown. <paramref name="paths"/> gives the folder that
    /// shows as a stand-in: cwd as <c>cwd-as</c> gives it. The playground has none of them, because its outputs were
    /// masked when they were recorded.
    /// </summary>
    internal static SecretMasker? ForScenario(Scenario scenario, IEnumerable<KeyValuePair<string, string?>>? environment, IEnumerable<PersonalDetail>? personal = null,
        IEnumerable<PathStandIn>? paths = null)
    {
        var settings = scenario.Settings;
        var auto = settings?.MaskAuto ?? true;
        var literals = new List<string>();
        var labels = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var text in settings?.Mask ?? [])
        {
            if (!string.IsNullOrEmpty(text) && seen.Add(text))
            {
                literals.Add(text);
                labels.Add("settings.mask");
            }
        }

        if (auto && environment is not null)
        {
            foreach (var (name, value) in environment)
            {
                if (value is { Length: >= MinEnvironmentValueLength } && IsSecretKey(name) && !IsNonSecretValue(value) && seen.Add(value))
                {
                    literals.Add(value);
                    labels.Add("environment value");
                }
            }
        }

        var standIns = new List<PathStandIn>(paths ?? []);
        var details = new List<PersonalDetail>();
        if ((settings?.MaskPersonal ?? true) && personal is not null)
        {
            // Case is ignored: Windows gives the computer name in upper case, and hostname prints it as it was set.
            var seenDetails = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var detail in personal)
            {
                var value = detail.Value.Trim();
                if (IsPersonalValue(value, detail.Kind) && seenDetails.Add(value))
                    details.Add(new PersonalDetail(value, detail.Kind));
            }
        }

        return literals.Count == 0 && !auto && details.Count == 0 && standIns.Count == 0 ? null : new SecretMasker(literals, labels, details, auto, standIns);
    }

    // Accounts and host names that name no person: containers, CI runners, and cloud images use them, and they are
    // words a demo prints for other reasons, such as `npm run dev` or `docker`.
    private static readonly HashSet<string> GenericNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "root", "admin", "administrator", "user", "guest", "nobody", "demo", "test", "dev", "runner", "runneradmin",
        "ubuntu", "debian", "vscode", "node", "codespace", "gitpod", "docker", "vagrant", "ec2-user", "app", "api",
        "web", "localhost",
    };

    /// <summary>
    /// Whether a personal detail is worth hiding: a name of at least <see cref="MinPersonalLength"/> characters that is
    /// not all digits and not one of <see cref="GenericNames"/>, or an email.
    /// </summary>
    private static bool IsPersonalValue(string value, string kind)
    {
        if (value.Length < MinPersonalLength)
            return false;

        var allDigits = true;
        foreach (var c in value)
        {
            if (char.IsControl(c))
                return false;
            allDigits &= char.IsAsciiDigit(c);
        }

        return !allDigits && (kind == PersonalDetail.GitEmail || !GenericNames.Contains(value));
    }

    /// <summary>The process's environment variables, for <see cref="ForScenario"/>: the commands inherit them.</summary>
    internal static IEnumerable<KeyValuePair<string, string?>> ProcessEnvironment()
    {
        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
            yield return new((string)entry.Key, entry.Value as string);
    }

    /// <summary>How many different secrets were hidden, by kind, such as <c>GitHub token: 2</c>. Empty when nothing was.</summary>
    internal IReadOnlyDictionary<string, int> Counts => _counts;

    /// <summary>
    /// A line for stderr that says which secrets were hidden, such as <c>Masked 3 secrets: 2 key=value secrets, 1 GitHub
    /// token</c>, or null. Personal details have their own line (<see cref="PersonalSummary"/>).
    /// </summary>
    internal string? Summary()
    {
        var secretKinds = new List<string>();
        foreach (var kind in _counts.Keys)
        {
            if (!PersonalDetail.IsKind(kind))
                secretKinds.Add(kind);
        }

        if (secretKinds.Count == 0)
            return null;

        var kinds = secretKinds.ToArray();
        var counts = _counts;
        Array.Sort(kinds, (a, b) => counts[a] != counts[b] ? counts[b].CompareTo(counts[a]) : string.CompareOrdinal(a, b));

        var total = 0;
        var text = new StringBuilder();
        foreach (var kind in kinds)
        {
            total += counts[kind];
            text.Append(text.Length == 0 ? "" : ", ").Append(counts[kind]).Append(' ').Append(counts[kind] == 1 ? kind : Plural(kind));
        }

        return $"Masked {total} secret{(total == 1 ? "" : "s")}: {text}";

        // settings.mask is the key's name, which stays as it is.
        static string Plural(string kind) => kind switch
        {
            "settings.mask" => kind,
            "password in a URL" => "passwords in URLs",
            _ => kind + "s",
        };
    }

    /// <summary>
    /// A line for stderr that says which personal details were hidden, such as <c>Masked personal details: computer
    /// name, git email</c>, or null. A detail is one value, so the line names kinds without counts.
    /// </summary>
    internal string? PersonalSummary()
    {
        var text = new StringBuilder();
        foreach (var kind in PersonalDetail.Kinds)
        {
            if (_counts.ContainsKey(kind))
                text.Append(text.Length == 0 ? "" : ", ").Append(kind);
        }

        return text.Length == 0 ? null : $"Masked personal details: {text}";
    }

    /// <summary>Text that may hold escape sequences, such as a typed command or a step's comment line.</summary>
    internal string MaskText(string text)
    {
        if (text.Length == 0)
            return text;

        var masked = MaskSegments([Encoding.UTF8.GetBytes(text)]);
        return masked is null ? text : Encoding.UTF8.GetString(masked[0]);
    }

    /// <summary><see cref="MaskText"/> for text the recording does not show, so <see cref="Counts"/> leaves it out.</summary>
    internal string MaskUncounted(string text)
    {
        if (text.Length == 0)
            return text;

        var masked = MaskSegments([Encoding.UTF8.GetBytes(text)], count: false);
        return masked is null ? text : Encoding.UTF8.GetString(masked[0]);
    }

    /// <summary>Whether masking would change <paramref name="text"/>. Text that was masked already has only stars left to hide.</summary>
    internal bool Hides(string text) => !string.Equals(MaskUncounted(text), text, StringComparison.Ordinal);

    /// <summary>A PTY step's output chunks, read as one stream. The same list when nothing is hidden.</summary>
    internal IReadOnlyList<TimedBytes> MaskPty(IReadOnlyList<TimedBytes> chunks)
    {
        var segments = new ReadOnlyMemory<byte>[chunks.Count];
        for (var i = 0; i < segments.Length; i++)
            segments[i] = chunks[i].Data;

        var masked = MaskSegments(segments);
        if (masked is null)
            return chunks;

        var result = new TimedBytes[chunks.Count];
        for (var i = 0; i < result.Length; i++)
            result[i] = new TimedBytes(chunks[i].Time, masked[i]);
        return result;
    }

    /// <summary>Output that is already timed, as an interactive step composes it.</summary>
    internal ComposedPtyOutput MaskComposed(ComposedPtyOutput output)
    {
        var segments = new ReadOnlyMemory<byte>[output.Chunks.Count];
        for (var i = 0; i < segments.Length; i++)
            segments[i] = output.Chunks[i].Data;

        var masked = MaskSegments(segments);
        if (masked is null)
            return output;

        var chunks = new (double Time, ReadOnlyMemory<byte> Data)[segments.Length];
        for (var i = 0; i < chunks.Length; i++)
            chunks[i] = (output.Chunks[i].Time, masked[i]);
        return new ComposedPtyOutput(chunks, output.End);
    }

    /// <summary>
    /// A pipe step's output chunks. stdout and stderr are two streams, each read as a whole: a secret is never split
    /// between them. <paramref name="cuts"/>, one per chunk, says where the cast ends a sequence that the chunk's
    /// stream left open (<see cref="ScenarioCast.StreamedPipeCuts"/>). The same list when nothing is hidden.
    /// </summary>
    internal IReadOnlyList<PipeStreamChunk> MaskPipe(IReadOnlyList<PipeStreamChunk> chunks, PipeReadCuts[]? cuts = null)
    {
        PipeStreamChunk[]? result = null;
        for (var pass = 0; pass < 2; pass++)
        {
            var stderr = pass == 1;
            var indices = new List<int>();
            for (var i = 0; i < chunks.Count; i++)
            {
                if (chunks[i].IsStderr == stderr)
                    indices.Add(i);
            }

            if (indices.Count == 0)
                continue;

            var segments = new ReadOnlyMemory<byte>[indices.Count];
            var streamCuts = new List<int>();
            var offset = 0;
            for (var k = 0; k < segments.Length; k++)
            {
                var bytes = Encoding.UTF8.GetBytes(chunks[indices[k]].Text);
                segments[k] = bytes;
                var at = cuts?[indices[k]] ?? PipeReadCuts.None;
                if ((at & PipeReadCuts.Before) != 0)
                    streamCuts.Add(offset);
                if ((at & PipeReadCuts.AfterText) != 0)
                {
                    var end = bytes.Length;
                    while (end > 0 && bytes[end - 1] is (byte)'\n' or (byte)'\r')
                        end--;
                    streamCuts.Add(offset + end);
                }

                offset += bytes.Length;
            }

            var masked = MaskSegments(segments, cuts: streamCuts.ToArray());
            if (masked is null)
                continue;

            if (result is null)
            {
                result = new PipeStreamChunk[chunks.Count];
                for (var i = 0; i < result.Length; i++)
                    result[i] = chunks[i];
            }

            for (var k = 0; k < indices.Count; k++)
            {
                var chunk = result[indices[k]];
                result[indices[k]] = new PipeStreamChunk(chunk.Time, chunk.IsStderr, Encoding.UTF8.GetString(masked[k]));
            }
        }

        return result ?? chunks;
    }

    /// <summary>
    /// The segments with each hidden character replaced, one array per segment, or null when nothing is hidden. A
    /// character whose bytes are split between two segments is replaced in the first.
    /// </summary>
    private byte[][]? MaskSegments(ReadOnlyMemory<byte>[] segments, bool count = true, int[]? cuts = null)
    {
        var total = 0;
        foreach (var segment in segments)
            total += segment.Length;
        if (total == 0)
            return null;

        var all = new byte[total];
        var segmentStarts = new int[segments.Length + 1];
        var offset = 0;
        for (var i = 0; i < segments.Length; i++)
        {
            segmentStarts[i] = offset;
            segments[i].Span.CopyTo(all.AsSpan(offset));
            offset += segments[i].Length;
        }

        segmentStarts[^1] = total;

        var text = VisibleText.Read(all, cuts ?? []);
        var paths = FindPaths(text);
        if (count && !_brokenPath)
            _brokenPath = ShowsBrokenPath(text, paths);
        var hidden = Find(text.Text, count, paths);
        if (hidden is null && paths is null)
            return null;

        // The visible characters to replace, in byte order. Each has its first byte, its byte count, and how many *
        // stand for it. Stand-ins have no bytes, and the second half of a surrogate pair has its first half's bytes.
        // A path's first character becomes the path's stand-in, and its other characters go. The color codes between
        // them stay, so the text after the path keeps its colors.
        var replaced = new List<int>();
        var replacements = new List<byte[]?>();
        var lastStart = -1;
        for (var k = 0; k < text.Text.Length; k++)
        {
            var path = paths is null ? 0 : paths[k];
            if ((path == 0 && (hidden is null || !hidden[k])) || text.Starts[k] < 0 || text.Starts[k] == lastStart)
                continue;
            replaced.Add(k);
            replacements.Add(path > 0 ? _pathStandIns[path - 1] : path < 0 ? [] : null);
            lastStart = text.Starts[k];
        }

        if (replaced.Count == 0)
            return null;

        var result = new byte[segments.Length][];
        var next = 0;
        var skipUntil = 0;
        var writer = new ArrayBufferWriter<byte>();
        for (var s = 0; s < segments.Length; s++)
        {
            writer.Clear();
            var end = segmentStarts[s + 1];
            var b = Math.Max(segmentStarts[s], skipUntil);
            while (b < end)
            {
                // Replaced characters start in byte order, each after the bytes of the one before.
                var nextStart = next < replaced.Count ? text.Starts[replaced[next]] : int.MaxValue;
                if (nextStart == b)
                {
                    var k = replaced[next];
                    if (replacements[next++] is { } replacement)
                    {
                        replacement.CopyTo(writer.GetSpan(replacement.Length));
                        writer.Advance(replacement.Length);
                    }
                    else
                    {
                        var width = text.WidthAt(k);
                        writer.GetSpan(width)[..width].Fill((byte)MaskChar);
                        writer.Advance(width);
                    }

                    skipUntil = b + text.LengthAt(k);
                    b = skipUntil;
                    continue;
                }

                // The bytes up to the next replaced character, or to the end of the segment, stay as they are.
                var copyEnd = nextStart > b ? Math.Min(end, nextStart) : end;
                all.AsSpan(b, copyEnd - b).CopyTo(writer.GetSpan(copyEnd - b));
                writer.Advance(copyEnd - b);
                b = copyEnd;
            }

            result[s] = writer.WrittenSpan.ToArray();
        }

        return result;
    }

    /// <summary>
    /// Where a folder that shows as a stand-in starts and ends in <paramref name="visible"/>, or null when none does:
    /// <c>i + 1</c> at the first character of a path written as spelling <c>i</c>, and −1 at its other characters. A
    /// path is the folder itself or the start of a path under it. It stands apart from the text around it: no letter,
    /// digit, <c>_</c>, <c>-</c>, <c>.</c>, <c>~</c>, or separator before it (<c>/mnt/c/Users/ada</c> is not
    /// <c>/c/Users/ada</c>), and no name goes on after it (<c>/home/ada2</c>, <c>/home/ada.old</c>). Case is ignored,
    /// as Windows and macOS ignore it.
    /// </summary>
    /// <remarks>
    /// A stand-in changes the line's width. A full-screen program places its text by column and redraws only what
    /// changed, so a path drawn on its screen (the alternate screen) is left as it is. So is a path that a cursor move
    /// cuts: it was drawn in parts.
    /// </remarks>
    private int[]? FindPaths(VisibleText visible)
    {
        var text = visible.Text;
        int[]? paths = null;
        for (var i = 0; i < _pathTexts.Length; i++)
        {
            var path = _pathTexts[i];
            for (var at = text.IndexOf(path, StringComparison.OrdinalIgnoreCase); at >= 0; at = text.IndexOf(path, at + 1, StringComparison.OrdinalIgnoreCase))
            {
                var end = at + path.Length;
                if ((at > 0 && IsPathChar(text[at - 1])) || NameGoesOn(text, end) || !Replaceable(at, end))
                    continue;
                if (_pathStandInsUnder[i] is { } under && text.AsSpan(at).StartsWith(under, StringComparison.OrdinalIgnoreCase) && !NameGoesOn(text, at + under.Length))
                    continue;

                paths ??= new int[text.Length];
                paths[at] = i + 1;
                for (var k = at + 1; k < end; k++)
                    paths[k] = -1;
            }
        }

        return paths;

        // Drawn in one piece outside a full-screen program, and not part of a longer path found before.
        bool Replaceable(int start, int end)
        {
            for (var k = start; k < end; k++)
            {
                if (visible.Starts[k] < 0 || visible.IsFixed(k) || (paths is not null && paths[k] != 0))
                    return false;
            }

            return true;
        }
    }

    /// <summary>
    /// Whether output masked since the last call shows a folder that should show as a stand-in, because its path is not
    /// in one piece there (<see cref="ShowsBrokenPath"/>).
    /// </summary>
    internal bool TakeBrokenPath()
    {
        var broken = _brokenPath;
        _brokenPath = false;
        return broken;
    }

    /// <summary>
    /// Whether <paramref name="visible"/> shows a folder's path that the program broke over two lines, or cut after its
    /// first third with <c>…</c> or <c>...</c>, as PowerShell's lists and tables do at their width. Such a path is left
    /// as it is: joining lines that only look like a path would change what the program showed.
    /// </summary>
    private bool ShowsBrokenPath(VisibleText visible, int[]? paths)
    {
        // A line shorter than this was not broken at a width.
        const int MinBrokenLine = 40;

        var text = visible.Text;
        foreach (var path in _pathTexts)
        {
            var name = path.LastIndexOfAny(['/', '\\']) + 1;
            var first = path[..1];
            for (var at = text.IndexOf(first, StringComparison.OrdinalIgnoreCase); at >= 0; at = text.IndexOf(first, at + 1, StringComparison.OrdinalIgnoreCase))
            {
                if ((at > 0 && IsPathChar(text[at - 1])) || visible.IsFixed(at) || (paths is not null && paths[at] != 0))
                    continue;

                var t = at;
                var p = 0;
                var broken = false;
                while (p < path.Length && t < text.Length)
                {
                    if (char.ToUpperInvariant(text[t]) == char.ToUpperInvariant(path[p]))
                    {
                        t++;
                        p++;
                        continue;
                    }

                    if ((p > name || p * 3 >= path.Length) && (text[t] == '…' || text.AsSpan(t).StartsWith("...")))
                        return true;

                    // Padding, the line break, and the indent of the next line.
                    var next = t;
                    var lineBreak = -1;
                    while (next < text.Length && text[next] is ' ' or '\n')
                    {
                        if (text[next] == '\n' && lineBreak < 0)
                            lineBreak = next;
                        next++;
                    }

                    if (lineBreak < 0 || lineBreak - (text.LastIndexOf('\n', lineBreak - 1) + 1) < MinBrokenLine)
                        break;
                    broken = true;
                    t = next;
                }

                if (p == path.Length && broken && !NameGoesOn(text, t))
                    return true;
            }
        }

        return false;
    }

    private static bool IsPathChar(char c) => char.IsLetterOrDigit(c) || c is '_' or '-' or '.' or '~' or '/' or '\\';

    /// <summary>Whether the name before <paramref name="end"/> goes on there, so a path that ends there is another folder's.</summary>
    private static bool NameGoesOn(string text, int end)
    {
        return end < text.Length && (IsNameChar(text[end]) || (text[end] == '.' && end + 1 < text.Length && IsNameChar(text[end + 1])));

        static bool IsNameChar(char c) => char.IsLetterOrDigit(c) || c is '_' or '-' or '~';
    }

    /// <summary>
    /// Which characters of <paramref name="text"/> to hide, or null when none. A character of a path that shows as a
    /// stand-in (<paramref name="paths"/>) is not hidden: the stand-in takes its place.
    /// </summary>
    private bool[]? Find(string text, bool count, int[]? paths)
    {
        bool[]? hidden = null;
        // For the count: the kind of each hide, and which hide reached each character first (CountSecrets).
        List<string>? kinds = null;
        int[]? firstHide = null;

        // Line breaks and the spaces that stand for cursor moves have no bytes, so marking them changes nothing.
        void Hide(int start, int end, string label)
        {
            var call = -1;
            for (var k = start; k < end; k++)
            {
                hidden ??= new bool[text.Length];
                if (hidden[k] || (paths is not null && paths[k] != 0))
                    continue;

                hidden[k] = true;
                if (!count)
                    continue;

                if (call < 0)
                {
                    kinds ??= [];
                    call = kinds.Count;
                    kinds.Add(label);
                }

                (firstHide ??= new int[text.Length])[k] = call;
            }
        }

        for (var i = 0; i < _literals.Length; i++)
        {
            var literal = _literals[i];
            for (var at = text.IndexOf(literal, StringComparison.Ordinal); at >= 0; at = text.IndexOf(literal, at + literal.Length, StringComparison.Ordinal))
                Hide(at, at + literal.Length, _literalLabels[i]);
        }

        FindPersonal(text, Hide);

        if (_auto)
        {
            FindPrivateKeys(text, Hide);
            FindPrefixedTokens(text, Hide);
            FindJsonWebTokens(text, Hide);
            FindUrlPasswords(text, Hide);
            FindBearerTokens(text, Hide);
            FindPairs(text, Hide);
        }

        if (hidden is not null && kinds is not null && firstHide is not null)
            CountSecrets(text, hidden, kinds, firstHide);

        return hidden;
    }

    /// <summary>
    /// Counts each run of hidden characters as one secret, of the kind that hid its first character first. Two finders
    /// that hide one value, as the GitHub token finder and the key=value finder do in <c>GITHUB_TOKEN=ghp_…</c>, find
    /// one secret. A value counts once however often it shows, so a token typed in a command and printed by it is one.
    /// </summary>
    private void CountSecrets(string text, bool[] hidden, List<string> kinds, int[] firstHide)
    {
        for (var start = 0; start < hidden.Length; start++)
        {
            if (!hidden[start])
                continue;

            var end = start;
            var first = int.MaxValue;
            for (; end < hidden.Length && hidden[end]; end++)
                first = Math.Min(first, firstHide[end]);

            if (_counted.Add(text[start..end]))
            {
                var kind = kinds[first];
                _counts[kind] = _counts.GetValueOrDefault(kind) + 1;
            }

            start = end;
        }
    }

    private delegate void HideRange(int start, int end, string label);

    /// <summary>
    /// Each personal detail where it stands as a whole word, ignoring case: <c>ada@name</c>, <c>name.local</c>,
    /// <c>Author: Name</c> in <c>git log</c>. A git name inside a web address or after a leading <c>@</c> stays
    /// (<see cref="InAddress"/>).
    /// </summary>
    private void FindPersonal(string text, HideRange hide)
    {
        foreach (var detail in _personal)
        {
            var value = detail.Value;
            for (var at = text.IndexOf(value, StringComparison.OrdinalIgnoreCase); at >= 0; at = text.IndexOf(value, at + 1, StringComparison.OrdinalIgnoreCase))
            {
                // A name inside a longer word is another word: git name `ann` in `annual` or `ann-marie`.
                var end = at + value.Length;
                if ((at > 0 && IsWordChar(text[at - 1])) || (end < text.Length && IsWordChar(text[end])))
                    continue;

                if (detail.StaysInAddress && InAddress(text, at))
                    continue;

                hide(at, end, detail.Kind);
            }
        }
    }

    /// <summary>
    /// Whether the word at <paramref name="at"/> is part of a web address or a handle: <c>https://host/name</c>,
    /// <c>github.com/name</c>, <c>git@github.com:name/repo</c>, or <c>@name</c> as in <c>@name/tool</c>. There it is the
    /// name a person publishes under, which a demo shows on purpose. A path such as <c>/home/name</c>,
    /// <c>C:\Users\name</c>, or <c>./name</c> is not an address.
    /// </summary>
    private static bool InAddress(string text, int at)
    {
        var start = at;
        while (start > 0 && !IsAddressEnd(text[start - 1]))
            start--;

        var before = text.AsSpan(start, at - start);
        if (before is "@")
            return true;

        // A file URL names a local path, such as file:///C:/Users/name, and no published name.
        var scheme = before.IndexOf("://", StringComparison.Ordinal);
        if (scheme >= 0)
            return !before[..scheme].EndsWith("file", StringComparison.OrdinalIgnoreCase);

        // A host name before the first / or :, as github.com is in github.com/name and git@github.com:name/repo.
        var hostEnd = before.IndexOfAny('/', ':');
        if (hostEnd <= 0)
            return false;

        var host = before[..hostEnd];
        if (host.IndexOf('\\') >= 0)
            return false;

        var userEnd = host.LastIndexOf('@');
        if (userEnd >= 0)
            host = host[(userEnd + 1)..];

        var dot = host.IndexOf('.');
        return dot > 0 && dot + 1 < host.Length && char.IsAsciiLetter(host[dot + 1]);
    }

    private static bool IsAddressEnd(char c) =>
        char.IsWhiteSpace(c) || c is '"' or '\'' or '`' or '(' or ')' or '<' or '>' or '[' or ']' or '{' or '}' or ',' or ';' or '|';

    /// <summary>The body of a PEM private key, between its BEGIN and END lines, which stay.</summary>
    private static void FindPrivateKeys(string text, HideRange hide)
    {
        for (var at = text.IndexOf("-----BEGIN ", StringComparison.Ordinal); at >= 0; at = text.IndexOf("-----BEGIN ", at + 1, StringComparison.Ordinal))
        {
            var lineEnd = text.IndexOf('\n', at);
            var header = lineEnd < 0 ? text[at..] : text[at..lineEnd];
            if (!header.Contains("PRIVATE KEY-----", StringComparison.Ordinal) || lineEnd < 0)
                continue;

            var end = text.IndexOf("-----END ", lineEnd, StringComparison.Ordinal);
            hide(lineEnd + 1, end < 0 ? text.Length : end, "private key");
        }
    }

    private sealed class TokenFormat(string prefix, string label, TokenChars chars, int minLength, int ExactLength = 0)
    {
        internal string Prefix { get; } = prefix;
        internal string Label { get; } = label;
        internal TokenChars Chars { get; } = chars;
        internal int MinLength { get; } = minLength;
        internal int ExactLength { get; } = ExactLength;
    }

    [Flags]
    private enum TokenChars
    {
        Upper = 1,
        Lower = 2,
        Digit = 4,
        Underscore = 8,
        Hyphen = 16,
        Alnum = Upper | Lower | Digit,
        Word = Alnum | Underscore,
        WordHyphen = Word | Hyphen,
        AlnumHyphen = Alnum | Hyphen,
    }

    // Formats that providers publish for their keys. The body after the prefix is hidden, and the prefix says what it was.
    private static readonly TokenFormat[] TokenFormats =
    [
        new("ghp_", "GitHub token", TokenChars.Alnum, 36),
        new("gho_", "GitHub token", TokenChars.Alnum, 36),
        new("ghu_", "GitHub token", TokenChars.Alnum, 36),
        new("ghs_", "GitHub token", TokenChars.Alnum, 36),
        new("ghr_", "GitHub token", TokenChars.Alnum, 36),
        new("github_pat_", "GitHub token", TokenChars.Word, 22),
        new("glpat-", "GitLab token", TokenChars.WordHyphen, 20),
        new("xoxb-", "Slack token", TokenChars.AlnumHyphen, 10),
        new("xoxp-", "Slack token", TokenChars.AlnumHyphen, 10),
        new("xoxa-", "Slack token", TokenChars.AlnumHyphen, 10),
        new("xoxr-", "Slack token", TokenChars.AlnumHyphen, 10),
        new("xoxs-", "Slack token", TokenChars.AlnumHyphen, 10),
        new("xoxe-", "Slack token", TokenChars.AlnumHyphen, 10),
        new("AKIA", "AWS access key", TokenChars.Upper | TokenChars.Digit, 16, ExactLength: 16),
        new("ASIA", "AWS access key", TokenChars.Upper | TokenChars.Digit, 16, ExactLength: 16),
        new("sk-", "API key", TokenChars.WordHyphen, 20),
        new("sk_live_", "Stripe key", TokenChars.Alnum, 16),
        new("sk_test_", "Stripe key", TokenChars.Alnum, 16),
        new("rk_live_", "Stripe key", TokenChars.Alnum, 16),
        new("rk_test_", "Stripe key", TokenChars.Alnum, 16),
        new("whsec_", "Stripe key", TokenChars.Alnum, 16),
        new("AIza", "Google API key", TokenChars.WordHyphen, 35, ExactLength: 35),
        new("npm_", "npm token", TokenChars.Alnum, 36),
        new("pypi-", "PyPI token", TokenChars.WordHyphen, 50),
        new("hf_", "Hugging Face token", TokenChars.Alnum, 30),
        new("dckr_pat_", "Docker token", TokenChars.WordHyphen, 20),
    ];

    private static void FindPrefixedTokens(string text, HideRange hide)
    {
        foreach (var format in TokenFormats)
        {
            for (var at = text.IndexOf(format.Prefix, StringComparison.Ordinal); at >= 0; at = text.IndexOf(format.Prefix, at + 1, StringComparison.Ordinal))
            {
                // The prefix must start a word: `task-...` does not hold an `sk-` key.
                if (at > 0 && IsWordChar(text[at - 1]))
                    continue;

                var start = at + format.Prefix.Length;
                var end = start;
                while (end < text.Length && Allows(format.Chars, text[end]))
                    end++;

                var length = end - start;
                if (length < format.MinLength || (format.ExactLength > 0 && (length != format.ExactLength || (end < text.Length && IsWordChar(text[end])))))
                    continue;

                hide(start, end, format.Label);
            }
        }
    }

    /// <summary>A JSON Web Token: three base64url parts, the first two JSON objects. The header part stays.</summary>
    private static void FindJsonWebTokens(string text, HideRange hide)
    {
        for (var at = text.IndexOf("eyJ", StringComparison.Ordinal); at >= 0; at = text.IndexOf("eyJ", at + 1, StringComparison.Ordinal))
        {
            if (at > 0 && IsBase64UrlChar(text[at - 1]))
                continue;

            var headerEnd = SkipBase64Url(text, at);
            if (headerEnd - at < 10 || headerEnd >= text.Length || text[headerEnd] != '.')
                continue;

            var payloadEnd = SkipBase64Url(text, headerEnd + 1);
            if (payloadEnd - headerEnd - 1 < 10 || payloadEnd >= text.Length || text[payloadEnd] != '.')
                continue;

            var signatureEnd = SkipBase64Url(text, payloadEnd + 1);
            if (signatureEnd - payloadEnd - 1 < 10)
                continue;

            hide(headerEnd + 1, signatureEnd, "JSON Web Token");
            at = signatureEnd - 1;
        }

        static int SkipBase64Url(string text, int i)
        {
            while (i < text.Length && IsBase64UrlChar(text[i]))
                i++;
            return i;
        }
    }

    /// <summary>The password in <c>scheme://user:password@host</c>.</summary>
    private static void FindUrlPasswords(string text, HideRange hide)
    {
        for (var at = text.IndexOf("://", StringComparison.Ordinal); at >= 0; at = text.IndexOf("://", at + 3, StringComparison.Ordinal))
        {
            if (at == 0 || !char.IsAsciiLetter(text[at - 1]))
                continue;

            var colon = -1;
            var i = at + 3;
            for (; i < text.Length; i++)
            {
                var c = text[i];
                if (c is '@' or '/' or '\n' or ' ' or '"' or '\'' or '<' or '>')
                    break;
                if (c == ':' && colon < 0)
                    colon = i;
            }

            if (i >= text.Length || text[i] != '@' || colon < 0 || colon == i - 1)
                continue;

            var password = text.AsSpan(colon + 1, i - colon - 1);
            if (IsNonSecretValue(password))
                continue;

            hide(colon + 1, i, "password in a URL");
        }
    }

    /// <summary>The token after <c>Bearer</c>, as an Authorization header or a curl option shows it.</summary>
    private static void FindBearerTokens(string text, HideRange hide)
    {
        for (var at = text.IndexOf("Bearer ", StringComparison.OrdinalIgnoreCase); at >= 0; at = text.IndexOf("Bearer ", at + 1, StringComparison.OrdinalIgnoreCase))
        {
            if (at > 0 && IsWordChar(text[at - 1]))
                continue;

            var start = at + "Bearer ".Length;
            while (start < text.Length && text[start] == ' ')
                start++;

            var end = start;
            while (end < text.Length && IsTokenValueChar(text[end]))
                end++;

            if (end - start >= 16 && !IsNonSecretValue(text.AsSpan(start, end - start)))
                hide(start, end, "Bearer token");
        }
    }

    /// <summary>
    /// The value in <c>KEY=value</c>, <c>key: value</c>, <c>"key": "value"</c>, or <c>--password=value</c>, when the
    /// key names a secret (<see cref="IsSecretKey"/>).
    /// </summary>
    private static void FindPairs(string text, HideRange hide)
    {
        for (var i = 1; i < text.Length; i++)
        {
            var separator = text[i];
            if (separator is not ('=' or ':'))
                continue;

            // ==, !=, <=, >=, ::, and :// are not pairs.
            var next = i + 1 < text.Length ? text[i + 1] : '\0';
            var previous = text[i - 1];
            if (next == separator || previous is '!' or '<' or '>' or '=' || (separator == ':' && (previous == ':' || next == '/')))
                continue;

            if (!TryReadKey(text, i, out var keyStart, out var keyEnd) || !IsSecretKey(text.AsSpan(keyStart, keyEnd - keyStart)))
                continue;

            if (TryReadValue(text, i + 1, out var start, out var end))
                hide(start, end, "key=value secret");
        }
    }

    // Where the key before the separator starts and ends, read where it is: FindPairs asks at every = and : of a step's
    // output, a timestamp's included, and a string for each was waste.
    private static bool TryReadKey(string text, int separator, out int start, out int end)
    {
        start = 0;
        end = 0;
        var j = separator - 1;
        while (j >= 0 && text[j] == ' ')
            j--;
        if (j < 0)
            return false;

        if (text[j] is '"' or '\'')
        {
            var quote = text[j];
            var open = j - 1;
            while (open >= 0 && text[open] != quote && text[open] != '\n' && j - open <= 64)
                open--;
            if (open < 0 || text[open] != quote || open == j - 1)
                return false;

            start = open + 1;
            end = j;
            return true;
        }

        end = j + 1;
        while (j >= 0 && end - j <= 64 && IsKeyChar(text[j]))
            j--;
        if (j + 1 == end)
            return false;

        start = j + 1;
        return true;
    }

    private static bool TryReadValue(string text, int from, out int start, out int end)
    {
        start = from;
        while (start < text.Length && text[start] == ' ')
            start++;
        end = start;
        if (start >= text.Length || text[start] == '\n')
            return false;

        var quote = text[start] is '"' or '\'' or '`' ? text[start] : '\0';
        if (quote != '\0')
        {
            start++;
            end = start;
            while (end < text.Length && text[end] != quote && text[end] != '\n')
                end++;
            if (end >= text.Length || text[end] != quote)
                return false;
        }
        else
        {
            while (end < text.Length && !IsValueEnd(text[end]))
                end++;
        }

        // `Authorization: Bearer <token>`: the scheme stays, the credential after it is hidden.
        var value = text.AsSpan(start, end - start);
        var space = value.IndexOf(' ');
        var word = space < 0 ? value : value[..space];
        if (IsAuthScheme(word))
        {
            var credential = start + word.Length;
            while (credential < text.Length && text[credential] == ' ')
                credential++;
            var credentialEnd = credential;
            while (credentialEnd < text.Length && credentialEnd < (quote != '\0' ? end : text.Length) && !IsValueEnd(text[credentialEnd]))
                credentialEnd++;
            start = credential;
            end = credentialEnd;
        }
        else if (quote != '\0' && space >= 0)
        {
            // A quoted value with spaces is a sentence, such as "token": "not set yet".
            return false;
        }
        else if (quote == '\0' && StartsADescription(text, from, start, end))
        {
            return false;
        }

        var secret = text.AsSpan(start, end - start);
        return secret.Length >= MinPairValueLength && !IsNonSecretValue(secret);
    }

    /// <summary>
    /// Whether an unquoted value is the first word of a description in a help table, as in
    /// <c>secret:        Manage GitHub secrets</c> from <c>gh --help</c>: two or more spaces after the colon put it in a
    /// column, it has only letters, and one space and another word follow it. A value that a table puts in a column has
    /// two or more spaces after it, or nothing, and a token has digits or signs.
    /// </summary>
    private static bool StartsADescription(string text, int from, int start, int end)
    {
        if (text[from - 1] != ':' || start - from < 2 || end + 1 >= text.Length || text[end] != ' ' || !char.IsLetterOrDigit(text[end + 1]))
            return false;

        foreach (var c in text.AsSpan(start, end - start))
        {
            if (!char.IsLetter(c))
                return false;
        }

        return true;
    }

    private static bool IsAuthScheme(ReadOnlySpan<char> word) =>
        word.Equals("Bearer", StringComparison.OrdinalIgnoreCase)
        || word.Equals("Basic", StringComparison.OrdinalIgnoreCase)
        || word.Equals("Token", StringComparison.OrdinalIgnoreCase)
        || word.Equals("Bot", StringComparison.OrdinalIgnoreCase)
        || word.Equals("Digest", StringComparison.OrdinalIgnoreCase);

    // The last word of a key that names a secret: GITHUB_TOKEN, db_password, clientSecret.
    private static readonly string[] SecretWords =
    [
        "password", "passwd", "passphrase", "secret", "token", "apikey", "credential", "credentials",
        "privatekey", "accesskey", "secretkey", "authorization",
    ];

    // Words that make a following "key" a secret: API_KEY, AccountKey, x-api-key. PUBLIC_KEY and KEY alone are not.
    private static readonly string[] KeyQualifiers =
    [
        "api", "access", "private", "secret", "signing", "encryption", "account", "master", "client", "subscription",
    ];

    /// <summary>
    /// Whether a variable or key name names a secret: its last word is one of <see cref="SecretWords"/>, or it ends in
    /// "key" after one of <see cref="KeyQualifiers"/>. Words split at <c>_</c>, <c>-</c>, <c>.</c>, and camelCase.
    /// <c>token_endpoint</c> and <c>PASSWORD_FILE</c> do not name one: their last word is not a secret's.
    /// </summary>
    internal static bool IsSecretKey(string name) => IsSecretKey(name.AsSpan());

    // The words are read where they are, without a string for each: FindPairs asks for every key in a step's output.
    // A word is a run of ASCII letters and digits. fooBar and HTTPServer split before the upper case letter that
    // starts a word. Case is ignored, and the words hold only ASCII, so OrdinalIgnoreCase is a compare in lower case.
    private static bool IsSecretKey(ReadOnlySpan<char> name)
    {
        // The last word and the one before it, as start and end.
        int lastStart = -1, lastEnd = -1, beforeStart = -1, beforeEnd = -1, wordStart = -1;
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            var startsWord = char.IsAsciiLetterOrDigit(c) && char.IsAsciiLetterUpper(c) && wordStart >= 0
                && (char.IsAsciiLetterLower(name[i - 1]) || char.IsAsciiDigit(name[i - 1])
                    || (i + 1 < name.Length && char.IsAsciiLetterLower(name[i + 1]) && char.IsAsciiLetterUpper(name[i - 1])));
            if (wordStart >= 0 && (!char.IsAsciiLetterOrDigit(c) || startsWord))
            {
                (beforeStart, beforeEnd, lastStart, lastEnd) = (lastStart, lastEnd, wordStart, i);
                wordStart = -1;
            }

            if (char.IsAsciiLetterOrDigit(c) && wordStart < 0)
                wordStart = i;
        }

        if (wordStart >= 0)
            (beforeStart, beforeEnd, lastStart, lastEnd) = (lastStart, lastEnd, wordStart, name.Length);
        if (lastStart < 0)
            return false;

        var last = name[lastStart..lastEnd];
        return IsOneOf(last, SecretWords)
            || (last.Equals("key", StringComparison.OrdinalIgnoreCase) && beforeStart >= 0 && IsOneOf(name[beforeStart..beforeEnd], KeyQualifiers));

        static bool IsOneOf(ReadOnlySpan<char> word, string[] words)
        {
            foreach (var candidate in words)
            {
                if (word.Equals(candidate, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }
    }

    /// <summary>Values that are not secrets: placeholders, references to variables, and masks.</summary>
    private static bool IsNonSecretValue(ReadOnlySpan<char> value)
    {
        if (value.IsEmpty || value[0] is '$' or '%' or '{' or '<')
            return true;

        var allStars = true;
        var allDigits = true;
        foreach (var c in value)
        {
            allStars &= c == MaskChar;
            allDigits &= char.IsAsciiDigit(c);
        }

        if (allStars || allDigits)
            return true;

        return value.Equals("null", StringComparison.OrdinalIgnoreCase)
            || value.Equals("true", StringComparison.OrdinalIgnoreCase)
            || value.Equals("false", StringComparison.OrdinalIgnoreCase)
            || value.Equals("none", StringComparison.OrdinalIgnoreCase)
            || value.Equals("undefined", StringComparison.OrdinalIgnoreCase);
    }

    private static bool Allows(TokenChars chars, char c) =>
        (char.IsAsciiLetterUpper(c) && chars.HasFlag(TokenChars.Upper))
        || (char.IsAsciiLetterLower(c) && chars.HasFlag(TokenChars.Lower))
        || (char.IsAsciiDigit(c) && chars.HasFlag(TokenChars.Digit))
        || (c == '_' && chars.HasFlag(TokenChars.Underscore))
        || (c == '-' && chars.HasFlag(TokenChars.Hyphen));

    private static bool IsWordChar(char c) => char.IsAsciiLetterOrDigit(c) || c is '_' or '-';

    private static bool IsBase64UrlChar(char c) => char.IsAsciiLetterOrDigit(c) || c is '_' or '-';

    private static bool IsKeyChar(char c) => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.';

    private static bool IsTokenValueChar(char c) => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '~' or '+' or '/' or '=';

    private static bool IsValueEnd(char c) => c is ' ' or '\n' or ',' or ';' or ')' or ']' or '}' or '>' or '"' or '\'' or '`';

    /// <summary>
    /// The text a stream shows, with each character's place in the bytes. Color codes and control strings such as OSC
    /// are left out. Controls that move the cursor, and most other sequences, become <c>\n</c>, and a cursor move to
    /// the right becomes spaces. Those stand-ins have no bytes of their own (start −1), so they are never replaced.
    /// </summary>
    private sealed class VisibleText
    {
        // Every step's output goes through here, so it keeps one char and one int per character, and finds a
        // character's byte count and width again from its bytes when it is replaced, which few are. Five lists that
        // were copied to arrays at the end allocated about 30 bytes per byte of output.
        private readonly byte[] _bytes;
        private char[] _chars;
        private int[] _starts;
        // Made at the first character on the alternate screen; most output has none.
        private bool[]? _fixed;
        private int _count;
        private readonly int[] _cuts;
        private int _nextCut;
        // Between a program's switch to the alternate screen and its switch back: a full-screen program draws there.
        private bool _alternate;

        private VisibleText(byte[] bytes, int[] cuts)
        {
            _bytes = bytes;
            // Each character has a byte of its own, except the stand-ins for tabs and cursor moves to the right, so
            // the byte count is enough unless a cursor move stands for many spaces.
            var capacity = Math.Max(16, bytes.Length);
            _chars = new char[capacity];
            _starts = new int[capacity];
            _cuts = cuts;
        }

        internal string Text { get; private set; } = "";

        /// <summary>
        /// Each character's first byte, or −1 for a stand-in, which has no bytes. Longer than <see cref="Text"/>: only
        /// its first <c>Text.Length</c> entries are characters.
        /// </summary>
        internal int[] Starts => _starts;

        /// <summary>Whether character <paramref name="k"/> is on the alternate screen, where a full-screen program places text by column.</summary>
        internal bool IsFixed(int k) => _fixed is not null && _fixed[k];

        /// <summary>The byte count of character <paramref name="k"/>: its whole UTF-8 sequence, which both halves of a surrogate pair share.</summary>
        internal int LengthAt(int k)
        {
            var start = _starts[k];
            if (start < 0)
                return 0;
            if (_bytes[start] < 0x80)
                return 1;
            Rune.DecodeFromUtf8(_bytes.AsSpan(start), out _, out var consumed);
            return consumed;
        }

        /// <summary>The columns character <paramref name="k"/> takes: 0 for a combining mark, 2 for a wide character.</summary>
        internal int WidthAt(int k)
        {
            var start = _starts[k];
            if (start < 0)
                return 0;
            if (_bytes[start] < 0x80)
                return 1;
            Rune.DecodeFromUtf8(_bytes.AsSpan(start), out var rune, out _);
            return IsCombining(rune) ? 0 : ScreenBuffer.IsWideCodePoint(rune.Value) ? 2 : 1;
        }

        private bool _lastIsBreak;

        private void Add(char c, int start)
        {
            if (_count == _chars.Length)
            {
                var size = _chars.Length * 2;
                Array.Resize(ref _chars, size);
                Array.Resize(ref _starts, size);
                if (_fixed is not null)
                    Array.Resize(ref _fixed, size);
            }

            _chars[_count] = c;
            _starts[_count] = start;
            if (_alternate)
                (_fixed ??= new bool[_chars.Length])[_count] = true;
            _count++;
            _lastIsBreak = false;
        }

        // One stand-in for a run of line breaks and control sequences.
        private void Break()
        {
            if (_lastIsBreak)
                return;
            Add('\n', -1);
            _lastIsBreak = true;
        }

        /// <summary>
        /// <paramref name="cuts"/>, in ascending order, are the places where the cast writes a byte from outside the
        /// stream that ends a sequence the stream left open.
        /// </summary>
        internal static VisibleText Read(byte[] bytes, int[] cuts)
        {
            var visible = new VisibleText(bytes, cuts);
            Span<char> chars = stackalloc char[2];
            var i = 0;
            while (i < bytes.Length)
            {
                var b = bytes[i];
                if (b == 0x1B)
                {
                    i = visible.SkipEscape(bytes, i);
                    continue;
                }

                if (b < 0x20)
                {
                    // A control that moves the cursor ends a run of text. The others draw nothing, such as a BEL or
                    // CAN that comes after its string has ended, or SO and SI, which pick the set the next letters
                    // come from. `tput sgr0` writes SI after a color for some terminals.
                    if (b == (byte)'\t')
                        visible.Add(' ', -1);
                    else if (b is (byte)'\n' or (byte)'\r' or 0x08 or 0x0B or 0x0C)
                        visible.Break();
                    i++;
                    continue;
                }

                if (b == 0x7F)
                {
                    i++;
                    continue;
                }

                if (b < 0x80)
                {
                    visible.Add((char)b, i);
                    i++;
                    continue;
                }

                if (Rune.DecodeFromUtf8(bytes.AsSpan(i), out var rune, out var consumed) != OperationStatus.Done)
                {
                    visible.Break();
                    i++;
                    continue;
                }

                if (rune.Value is >= 0x80 and <= 0x9F)
                {
                    // Of the C1 controls, only IND, NEL, and RI move the cursor in the terminal that plays the
                    // cast. One that starts a sequence there is read past too: the SVG renderer draws the text
                    // after it.
                    if (rune.Value is 0x84 or 0x85 or 0x8D)
                        visible.Break();
                }
                else
                {
                    // LengthAt and WidthAt read the same sequence again at i.
                    var count = rune.EncodeToUtf16(chars);
                    for (var k = 0; k < count; k++)
                        visible.Add(chars[k], i);
                }

                i += consumed;
            }

            visible.Text = new string(visible._chars, 0, visible._count);
            return visible;
        }

        // The first cut after position, or the end of the bytes. SkipEscape calls it with growing positions.
        private int NextCut(int position, int length)
        {
            while (_nextCut < _cuts.Length && _cuts[_nextCut] <= position)
                _nextCut++;
            return _nextCut < _cuts.Length ? _cuts[_nextCut] : length;
        }

        private int SkipEscape(byte[] bytes, int i)
        {
            if (i + 1 >= bytes.Length)
                return bytes.Length;

            // At a cut the cast writes a byte from outside this stream, which ends a sequence that this stream left
            // open.
            var limit = NextCut(i, bytes.Length);
            var kind = bytes[i + 1];
            if (limit == i + 1 || kind == 0x1B)
            {
                // A second ESC, or a byte that the cast writes at a cut, ends this one. A program that asks tmux to
                // pass a sequence through writes each ESC in it twice.
                return i + 1;
            }

            // CAN and SUB cancel the escape and draw nothing.
            if (kind is 0x18 or 0x1A)
                return i + 2;

            if (kind == (byte)'[')
            {
                var j = i + 2;
                while (j < limit && bytes[j] is >= 0x20 and <= 0x3F)
                    j++;
                if (j >= limit)
                    return limit;

                // ESC starts the next sequence and CAN or SUB cancels this one. Either way it draws nothing.
                var final = bytes[j];
                if (final == 0x1B)
                    return j;
                if (final is 0x18 or 0x1A)
                    return j + 1;

                // ?1049, ?1047, and ?47 switch to the alternate screen (h) and back (l), as vim, less, and htop do.
                if (final is (byte)'h' or (byte)'l' && j > i + 2 && bytes[i + 2] == (byte)'?' && NamesAlternateScreen(bytes.AsSpan(i + 3, j - i - 3)))
                    _alternate = final == (byte)'h';

                if (final == (byte)'C')
                {
                    // ConPTY writes a run of spaces as a cursor move to the right: `KEY:\e[1Cvalue`.
                    var count = ParseCount(bytes.AsSpan(i + 2, j - i - 2));
                    for (var k = 0; k < Math.Min(count, 512); k++)
                        Add(' ', -1);
                }
                else if (final is not ((byte)'m' or (byte)'X')
                    && !(final == (byte)'K' && (j == i + 2 || (j == i + 3 && bytes[i + 2] == (byte)'0'))))
                {
                    // Colors (m), erased cells (X), and an erase to the end of the line (K or 0K) leave the text
                    // joined: a tool that colors matches can write `\e[K` after each color. Any other sequence ends a
                    // run, as most move the cursor or change the screen, and 1K or 2K erases the text before.
                    Break();
                }

                return j + 1;
            }

            if (kind is (byte)']' or (byte)'P' or (byte)'X' or (byte)'^' or (byte)'_')
            {
                // OSC (titles, hyperlinks, colors), DCS, SOS, PM, APC (a soft font, an image): no player of the cast
                // draws a character for one, so the text on either side shows in one piece.
                var kept = kind != (byte)']' || CastOscFilter.KeepsOsc(bytes.AsSpan(i + 2, limit - i - 2));
                var next = StringEnd(bytes, i + 2, limit, kept);
                if (next >= 0)
                    return next;

                // Nothing ends it before the output does. An OSC that the cast drops shows nothing. Any other string
                // was most likely cut off, and what follows is the program's own output, which the cast keeps.
                return kept ? i + 2 : bytes.Length;
            }

            // An ST whose string has already ended does nothing.
            if (kind == (byte)'\\')
                return i + 2;

            if (kind is >= 0x20 and <= 0x2F)
            {
                // A character set choice such as ESC ( B, which curses writes inside text.
                var j = i + 1;
                while (j < limit && bytes[j] is >= 0x20 and <= 0x2F)
                    j++;
                return j < limit && bytes[j] == 0x1B ? j : Math.Min(j + 1, limit);
            }

            Break();
            return i + 2;
        }

        /// <summary>
        /// Where the text after a control string starts, or −1 when nothing ends the string. It ends at the first byte
        /// where anything that shows the cast ends it. The SVG renderer and the cast filter end a string at BEL, CAN,
        /// SUB, ESC \, or the ESC of the next sequence. The terminal that plays the
        /// cast ends a string at ESC, CAN, SUB, or a C1 control, but an OSC that the cast drops
        /// (<paramref name="kept"/> false) never reaches it. A cut at <paramref name="limit"/> ends the string too. Ending a string later than
        /// any of them would hide from the masker text that a viewer sees.
        /// </summary>
        private static int StringEnd(byte[] bytes, int start, int limit, bool kept)
        {
            for (var j = start; j < limit; j++)
            {
                var b = bytes[j];
                if (b is 0x07 or 0x18 or 0x1A)
                    return j + 1;

                if (b == 0x1B)
                {
                    // An ESC at the end of the bytes ends nothing here: the cast filter drops one that ends the step.
                    // In a pipe step the other stream may follow it, and then a kept string's data is searched too.
                    if (j + 1 >= bytes.Length)
                        return -1;
                    return j + 1 < limit && bytes[j + 1] == (byte)'\\' ? j + 2 : j;
                }

                // U+0080 to U+009F in UTF-8. ST (U+009C) is the string's own end, and any other control is read next.
                if (kept && b == 0xC2 && j + 1 < limit && bytes[j + 1] is >= 0x80 and <= 0x9F)
                    return bytes[j + 1] == 0x9C ? j + 2 : j;
            }

            return limit < bytes.Length ? limit : -1;
        }

        private static bool NamesAlternateScreen(ReadOnlySpan<byte> parameters)
        {
            var mode = 0;
            for (var k = 0; k <= parameters.Length; k++)
            {
                if (k == parameters.Length || parameters[k] == (byte)';')
                {
                    if (mode is 47 or 1047 or 1049)
                        return true;
                    mode = 0;
                }
                else if (parameters[k] is >= (byte)'0' and <= (byte)'9')
                {
                    mode = Math.Min(mode * 10 + (parameters[k] - '0'), 100_000);
                }
                else
                {
                    return false;
                }
            }

            return false;
        }

        private static int ParseCount(ReadOnlySpan<byte> parameters)
        {
            var count = 0;
            foreach (var b in parameters)
            {
                if (b is < (byte)'0' or > (byte)'9')
                    return 1;
                count = Math.Min(count * 10 + (b - '0'), 10_000);
            }

            return Math.Max(count, 1);
        }

        private static bool IsCombining(Rune rune) =>
            Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.SpacingCombiningMark;
    }
}

/// <summary>
/// A detail that names the person who records: their computer name, git name, or git email.
/// <c>settings.mask-personal</c> (on by default) hides it. The CLI collects them on the recording machine
/// (PersonalDetails.cs). The playground has none: its outputs were masked when they were recorded.
/// </summary>
internal sealed class PersonalDetail(string value, string kind)
{
    internal const string ComputerName = "computer name";
    internal const string GitName = "git name";
    internal const string GitEmail = "git email";

    /// <summary>The kinds, in the order the CLI names them.</summary>
    internal static readonly string[] Kinds = [ComputerName, GitName, GitEmail];

    internal string Value { get; } = value;
    internal string Kind { get; } = kind;

    /// <summary>
    /// Whether the detail stays in a web address or after a leading @: a git name is often the name a person publishes
    /// under, as in <c>github.com/name</c>. A computer name and an email are not.
    /// </summary>
    internal bool StaysInAddress => Kind is GitName;

    internal static bool IsKind(string label) => Array.IndexOf(Kinds, label) >= 0;
}

/// <summary>
/// A folder whose path the recording shows as another text: the folder the steps start in, as <c>cwd-as</c> gives it.
/// <c>pwd</c>, a stack trace, and an error message then show the same path on every machine. The CLI gives each form
/// of a folder that a command may print: the long and the short (8.3) name on Windows, the path with its links
/// resolved on Unix, which <c>pwd</c> prints when it reads the folder from the system, and the path from <c>~</c> for a
/// folder under the home folder, which a prompt writes (bash's <c>\w</c>, zsh's <c>%~</c>).
/// </summary>
/// <param name="folder">A full path in the form of the machine that records, or a path that starts with <c>~/</c>.</param>
/// <param name="standIn">What shows in its place. Its <c>/</c> and <c>\</c> are written as the path's own.</param>
internal sealed class PathStandIn(string folder, string standIn)
{
    internal string Folder { get; } = folder;
    internal string StandIn { get; } = standIn;
}
