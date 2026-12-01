namespace Scenetake;

/// <summary>
/// What the extension of an output name asks for (spec_cli.md → Output name). <c>-o demo.gif</c> used to write
/// <c>demo.svg</c> without a word: the extension was cut off, and the format was the default one.
/// </summary>
static class OutputName
{
    // Formats that scenetake does not write. A name that ends with one asks for it, so it is no name with a dot in it.
    private static readonly string[] OtherFormats = [".webm", ".webp", ".apng", ".avif", ".jpg", ".jpeg", ".mov", ".mkv"];

    internal static string Extension(OutputFormat format) => "." + format.ToString().ToLowerInvariant();

    /// <summary>The format that <paramref name="name"/> ends with, or null for a name without one, such as <c>demo</c> or <c>demo.v2</c>.</summary>
    internal static OutputFormat? Format(string name) => Path.GetExtension(name).ToLowerInvariant() switch
    {
        ".cast" => OutputFormat.Cast,
        ".svg" => OutputFormat.Svg,
        ".mp4" => OutputFormat.Mp4,
        ".png" => OutputFormat.Png,
        ".gif" => OutputFormat.Gif,
        _ => null,
    };

    /// <summary>
    /// Takes the format from a recording's output name, as <c>--format</c> gives it. A <c>.cast</c> only names the files:
    /// every recording writes the cast, whatever else it writes. False, with the error, for a name that asks for another
    /// format than <c>--format</c>, or for one that scenetake does not write.
    /// </summary>
    internal static bool TryTakeFormat(string name, ref OutputFormat format, ref bool formatGiven, out string error)
    {
        if (OtherFormatError(name) is { } other)
        {
            error = other;
            return false;
        }

        error = "";
        if (Format(name) is not { } named || named == OutputFormat.Cast)
            return true;

        if (formatGiven && named != format)
        {
            error = $"the output name ends with {Path.GetExtension(name)}, and --format is {Extension(format)[1..]}: name it {Rename(name, format)}, or leave --format out";
            return false;
        }

        format = named;
        formatGiven = true;
        return true;
    }

    /// <summary>The error for the output name of a command that writes one format, such as <c>scenetake gif in.cast out.mp4</c>, or null.</summary>
    internal static string? CommandError(string? name, OutputFormat format)
    {
        if (name is null)
            return null;
        if (OtherFormatError(name) is { } other)
            return other;
        if (Format(name) is not { } named || named == format)
            return null;

        var command = Extension(format)[1..];
        var writes = format switch { OutputFormat.Svg => "an SVG", OutputFormat.Png => "a PNG", OutputFormat.Gif => "a GIF", _ => "an mp4" };
        var instead = named == OutputFormat.Cast ? "" : $", or use the {Extension(named)[1..]} command";
        return $"the output name ends with {Path.GetExtension(name)}, and the {command} command writes {writes}: name it {Rename(name, format)}{instead}";
    }

    private static string? OtherFormatError(string name)
    {
        var extension = Path.GetExtension(name);
        return Array.IndexOf(OtherFormats, extension.ToLowerInvariant()) < 0
            ? null
            : $"the output name ends with {extension}, which scenetake does not write: use .svg, .mp4, .gif, or .png";
    }

    private static string Rename(string name, OutputFormat format) => Path.GetFileNameWithoutExtension(name) + Extension(format);
}
