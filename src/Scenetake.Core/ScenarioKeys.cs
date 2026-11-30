namespace Scenetake.Core;

/// <summary>
/// Finds keys in a scenario that scenetake does not read, so a misspelled key (`hightlight`, `ptty`,
/// `typing_speed`, `setting`) is reported instead of silently turning its feature off. Each finding says
/// where the key is and, when one fits, which key was meant or where the key belongs.
/// </summary>
/// <remarks>
/// The checks read the YAML as plain maps and lists, after the typed parse succeeded. There is no
/// exemption such as compose's <c>x-</c> keys: VYaml's typed parse does not register an anchor under a key
/// it skips, so an alias to it fails to parse, and such a key could only hold text scenetake ignores.
/// </remarks>
internal static class ScenarioKeys
{
    /// <summary>The keys a map-form step reads. Kept in step with the step key table in spec_scenario.md.</summary>
    internal static readonly string[] Step =
    [
        "run", "name", "id",
        "typing-speed", "typing-jitter", "pre-delay", "post-delay", "execution-duration",
        "stream-output", "max-duration", "silence-threshold", "max-idle",
        "run-highlight", "highlight", "stderr-color",
        "pty", "interactive", "normalize-typing", "continue-on-error",
        "keys", "timeout",
        "show", "clear", "card",
        "background", "wait", "wait-timeout",
        "keep-output", "rerun",
    ];

    /// <summary>The keys a <c>highlight</c> entry reads.</summary>
    internal static readonly string[] Highlight = ["color", "at"];

    /// <summary>The keys a <c>keys</c> entry reads.</summary>
    internal static readonly string[] KeyEntry = ["sleep", "wait", "type", "key"];

    /// <summary>
    /// The keys an <c>outputs</c> entry reads: the format, the file, the render keys it overrides, and the options of
    /// its format, named as the CLI names them without <c>--</c>.
    /// </summary>
    /// <summary>The keys a part of a <c>settings.prompt</c> list reads.</summary>
    internal static readonly string[] PromptPart = ["text", "color"];

    private const string OutputEntryWhere = "in an outputs entry";

    internal static readonly string[] OutputEntry =
    [
        "format", "file",
        "theme", "window", "window-title", "background", "margin", "padding", "opacity", "blur",
        "fit", "crop-top", "crop-bottom", "crop-left", "crop-right",
        "font-size", "font-family", "loop", "end-hold", "fade-out", "speed", "length",
        "at", "max-fps", "fps", "crf", "max-size", "size", "font-file",
    ];

    /// <summary>The keys of the typed sections, taken from the classes that read them.</summary>
    internal sealed record Known(
        IReadOnlyList<string> TopLevel,
        IReadOnlyList<string> Settings,
        IReadOnlyList<string> Render,
        IReadOnlyList<string> Theme);

    internal static List<string> FindUnknown(Dictionary<object, object?> root, Known known)
    {
        var levels = new (string Where, IReadOnlyList<string> Keys)[]
        {
            ("at the top level", known.TopLevel),
            ("under settings", known.Settings),
            ("under render", known.Render),
            ("under render.theme", known.Theme),
            ("in a step", Step),
            ("in a highlight entry", Highlight),
            ("in a keys entry", KeyEntry),
            (OutputEntryWhere, OutputEntry),
        };
        var findings = new List<string>();
        Check(root, known.TopLevel, "at the top level", levels, findings);

        if (root.GetValueOrDefault("settings") is Dictionary<object, object?> settings)
        {
            Check(settings, known.Settings, "in settings", levels, findings);
            if (settings.GetValueOrDefault("prompt") is List<object?> parts)
            {
                for (var i = 0; i < parts.Count; i++)
                {
                    if (parts[i] is Dictionary<object, object?> part)
                        Check(part, PromptPart, $"in settings.prompt part {i + 1}", levels, findings);
                }
            }
        }

        if (root.GetValueOrDefault("render") is Dictionary<object, object?> render)
        {
            Check(render, known.Render, "in render", levels, findings);
            if (render.GetValueOrDefault("theme") is Dictionary<object, object?> theme)
                Check(theme, known.Theme, "in render.theme", levels, findings);
        }

        if (root.GetValueOrDefault("steps") is List<object?> steps)
        {
            for (var i = 0; i < steps.Count; i++)
            {
                if (steps[i] is not Dictionary<object, object?> step)
                    continue;

                Check(step, Step, $"in step {i + 1}", levels, findings);
                if (step.GetValueOrDefault("highlight") is List<object?> highlights)
                {
                    for (var j = 0; j < highlights.Count; j++)
                    {
                        if (highlights[j] is Dictionary<object, object?> entry)
                            Check(entry, Highlight, $"in step {i + 1} highlight {j + 1}", levels, findings);
                    }
                }

                if (step.GetValueOrDefault("keys") is List<object?> keys)
                {
                    for (var j = 0; j < keys.Count; j++)
                    {
                        if (keys[j] is Dictionary<object, object?> entry)
                            Check(entry, KeyEntry, $"in step {i + 1} keys entry {j + 1}", levels, findings);
                    }
                }
            }
        }

        if (root.GetValueOrDefault("outputs") is List<object?> outputs)
        {
            for (var i = 0; i < outputs.Count; i++)
            {
                if (outputs[i] is Dictionary<object, object?> entry)
                    Check(entry, OutputEntry, $"in outputs entry {i + 1}", levels, findings);
            }
        }

        return findings;
    }

    /// <summary>Keys whose value is a color, <c>#rgb</c> or <c>#rrggbb</c>.</summary>
    internal static readonly string[] ColorKeys = ["background", "fg", "bg", "palette"];

    /// <summary>Keys whose value is a style, which takes a hex color as <c>fg:#rrggbb</c> (spec_highlight.md).</summary>
    internal static readonly string[] StyleKeys = ["stderr-color", "run-highlight", "color"];

    /// <summary>
    /// Finds a color written without quotes, such as <c>background: #1e3c72</c>. YAML reads <c>#</c> after a space
    /// as the start of a comment, so the key gets no value, and the scenario ran without the color and without a
    /// word. A line counts only when the parsed scenario has that key with no value somewhere, so a <c>#fff</c>
    /// inside a script block is not taken for one.
    /// </summary>
    internal static List<string> FindUnquotedColors(string yaml, Dictionary<object, object?> root)
    {
        var emptyKeys = new HashSet<string>(StringComparer.Ordinal);
        CollectEmptyKeys(root, emptyKeys);
        var findings = new List<string>();
        if (emptyKeys.Count == 0)
            return findings;

        var lines = yaml.Replace("\r\n", "\n").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].AsSpan().TrimStart();
            if (line.StartsWith("- "))
                line = line[2..].TrimStart();

            var colon = line.IndexOf(':');
            if (colon <= 0)
                continue;

            var key = line[..colon].Trim().ToString();
            var isColor = ColorKeys.Contains(key);
            if ((!isColor && !StyleKeys.Contains(key)) || !emptyKeys.Contains(key))
                continue;

            // A comment needs a space before its #, as in `key: #1e3c72`; `key:#1e3c72` is not one.
            var rest = line[(colon + 1)..];
            if (rest.IsEmpty || !char.IsWhiteSpace(rest[0]))
                continue;

            var text = rest.Trim().ToString();
            if (!StartsWithHexColor(text))
                continue;

            var first = text.Split([' ', '\t', ','], StringSplitOptions.RemoveEmptyEntries)[0];
            findings.Add(isColor
                ? $"line {i + 1}: '{key}' has no value: YAML reads '{text}' as a comment. Quote the color: {key}: \"{text}\""
                : $"line {i + 1}: '{key}' has no value: YAML reads '{text}' as a comment. Quote the style: {key}: \"fg:{first}\"");
        }

        return findings;

        static bool StartsWithHexColor(string text)
        {
            if (text.Length < 4 || text[0] != '#')
                return false;

            var digits = 1;
            while (digits < text.Length && char.IsAsciiHexDigit(text[digits]))
                digits++;
            return digits - 1 is 3 or 6 && (digits == text.Length || !char.IsAsciiLetterOrDigit(text[digits]));
        }
    }

    /// <summary>
    /// Finds steps without a command, which record nothing: an entry left empty, or one whose command YAML reads as a
    /// comment, as <c>- # list the files</c> and <c>run: #!/bin/sh</c>.
    /// </summary>
    internal static List<string> FindEmptySteps(Dictionary<object, object?> root)
    {
        var findings = new List<string>();
        if (root.GetValueOrDefault("steps") is not List<object?> steps)
            return findings;

        for (var i = 0; i < steps.Count; i++)
        {
            object? command = steps[i];
            if (command is Dictionary<object, object?> map)
            {
                // Without run, a card or a clear step is whole, and another mapping is an error.
                if (map.ContainsKey("card") || map.ContainsKey("clear") || !map.TryGetValue("run", out command))
                    continue;
            }

            if (command is null)
                findings.Add($"step {i + 1} has no command, so it records nothing. YAML reads '#' as the start of a comment: quote a command that starts with it.");
            else if (command is string text && string.IsNullOrWhiteSpace(text))
                findings.Add($"step {i + 1} has an empty command, so it records nothing.");
        }

        return findings;
    }

    /// <summary>Every key of every mapping in the scenario whose value is null.</summary>
    private static void CollectEmptyKeys(object? node, HashSet<string> keys)
    {
        switch (node)
        {
            case Dictionary<object, object?> map:
                foreach (var (key, value) in map)
                {
                    if (value is null)
                        keys.Add(key?.ToString() ?? "");
                    else
                        CollectEmptyKeys(value, keys);
                }

                break;
            case List<object?> list:
                foreach (var item in list)
                    CollectEmptyKeys(item, keys);
                break;
        }
    }

    private static void Check(
        Dictionary<object, object?> map,
        IReadOnlyList<string> keys,
        string where,
        (string Where, IReadOnlyList<string> Keys)[] levels,
        List<string> findings)
    {
        foreach (var rawKey in map.Keys)
        {
            var key = rawKey?.ToString() ?? "";
            if (keys.Contains(key))
                continue;

            var hint = Hint(key, keys, where, levels);
            findings.Add(hint is null ? $"unknown key '{key}' {where}" : $"unknown key '{key}' {where} ({hint})");
        }
    }

    private static string? Hint(string key, IReadOnlyList<string> keys, string where, (string Where, IReadOnlyList<string> Keys)[] levels)
    {
        if (key == "<<")
            return "YAML merge keys are not supported, so nothing is merged";

        // Another spelling of a key of this map: typing_speed, TypingSpeed, Settings.
        var normalized = Normalize(key);
        foreach (var known in keys)
        {
            if (Normalize(known) == normalized)
                return $"did you mean '{known}'?";
        }

        // A key of another map, such as pty under settings or font-size at the top level.
        var elsewhere = new List<string>();
        foreach (var level in levels)
        {
            if (ReferenceEquals(level.Keys, keys) || elsewhere.Contains(level.Where))
                continue;

            foreach (var known in level.Keys)
            {
                if (Normalize(known) == normalized)
                {
                    elsewhere.Add(level.Where);
                    break;
                }
            }
        }
        // An outputs entry repeats render's keys for one file. Where render has the key too, render is the likely place.
        if (elsewhere.Count > 1)
            elsewhere.Remove(OutputEntryWhere);
        if (elsewhere.Count > 0)
            return $"it belongs {string.Join(" or ", elsewhere)}";

        // A typo of a key of this map: hightlight, ptty, setting, preest.
        var limit = key.Length >= 5 ? 2 : 1;
        string? best = null;
        var bestDistance = int.MaxValue;
        foreach (var known in keys)
        {
            var distance = Distance(normalized, Normalize(known));
            if (distance <= limit && distance < bestDistance)
            {
                best = known;
                bestDistance = distance;
            }
        }

        return best is null ? null : $"did you mean '{best}'?";
    }

    /// <summary>Lowercase kebab-case: TypingSpeed, typingSpeed, typing_speed and "typing speed" all become typing-speed.</summary>
    private static string Normalize(string key)
    {
        var builder = new System.Text.StringBuilder(key.Length + 4);
        for (var i = 0; i < key.Length; i++)
        {
            var c = key[i];
            if (char.IsUpper(c))
            {
                if (i > 0 && key[i - 1] is not ('-' or '_' or ' ') && !char.IsUpper(key[i - 1]))
                    builder.Append('-');
                builder.Append(char.ToLowerInvariant(c));
            }
            else
            {
                builder.Append(c is '_' or ' ' ? '-' : c);
            }
        }

        return builder.ToString();
    }

    /// <summary>Edit distance where swapping two neighbors counts as one edit (optimal string alignment).</summary>
    private static int Distance(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++)
            d[i, 0] = i;
        for (var j = 0; j <= b.Length; j++)
            d[0, j] = j;

        for (var i = 1; i <= a.Length; i++)
        {
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                    d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
            }
        }

        return d[a.Length, b.Length];
    }
}
