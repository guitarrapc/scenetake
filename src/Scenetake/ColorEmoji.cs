using System.Buffers;
using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using StbTrueTypeSharp;

namespace Scenetake;

/// <summary>How a cell's text asks to be drawn.</summary>
internal enum Presentation
{
    /// <summary>No selector, and a character that is text by default: the first font with the glyph draws it.</summary>
    Default,

    /// <summary>U+FE0F, or a character that is an emoji by default: a color font draws it if one has it.</summary>
    Emoji,

    /// <summary>U+FE0E: an outline draws it, never a color glyph.</summary>
    Text,
}

/// <summary>The emoji presentation rules of Unicode (UTS #51), which browsers follow when they pick a font for the SVG.</summary>
internal static class EmojiPresentation
{
    // Emoji_Presentation=Yes in Unicode 15.1, as the first and the last code point of each range.
    private static ReadOnlySpan<int> Ranges =>
    [
        0x231A, 0x231B, 0x23E9, 0x23EC, 0x23F0, 0x23F0, 0x23F3, 0x23F3, 0x25FD, 0x25FE, 0x2614, 0x2615, 0x2648, 0x2653,
        0x267F, 0x267F, 0x2693, 0x2693, 0x26A1, 0x26A1, 0x26AA, 0x26AB, 0x26BD, 0x26BE, 0x26C4, 0x26C5, 0x26CE, 0x26CE,
        0x26D4, 0x26D4, 0x26EA, 0x26EA, 0x26F2, 0x26F3, 0x26F5, 0x26F5, 0x26FA, 0x26FA, 0x26FD, 0x26FD, 0x2705, 0x2705,
        0x270A, 0x270B, 0x2728, 0x2728, 0x274C, 0x274C, 0x274E, 0x274E, 0x2753, 0x2755, 0x2757, 0x2757, 0x2795, 0x2797,
        0x27B0, 0x27B0, 0x27BF, 0x27BF, 0x2B1B, 0x2B1C, 0x2B50, 0x2B50, 0x2B55, 0x2B55, 0x1F004, 0x1F004, 0x1F0CF, 0x1F0CF,
        0x1F18E, 0x1F18E, 0x1F191, 0x1F19A, 0x1F1E6, 0x1F1FF, 0x1F201, 0x1F201, 0x1F21A, 0x1F21A, 0x1F22F, 0x1F22F,
        0x1F232, 0x1F236, 0x1F238, 0x1F23A, 0x1F250, 0x1F251, 0x1F300, 0x1F320, 0x1F32D, 0x1F335, 0x1F337, 0x1F37C,
        0x1F37E, 0x1F393, 0x1F3A0, 0x1F3CA, 0x1F3CF, 0x1F3D3, 0x1F3E0, 0x1F3F0, 0x1F3F4, 0x1F3F4, 0x1F3F8, 0x1F43E,
        0x1F440, 0x1F440, 0x1F442, 0x1F4FC, 0x1F4FF, 0x1F53D, 0x1F54B, 0x1F54E, 0x1F550, 0x1F567, 0x1F57A, 0x1F57A,
        0x1F595, 0x1F596, 0x1F5A4, 0x1F5A4, 0x1F5FB, 0x1F64F, 0x1F680, 0x1F6C5, 0x1F6CC, 0x1F6CC, 0x1F6D0, 0x1F6D2,
        0x1F6D5, 0x1F6D7, 0x1F6DC, 0x1F6DF, 0x1F6EB, 0x1F6EC, 0x1F6F4, 0x1F6FC, 0x1F7E0, 0x1F7EB, 0x1F7F0, 0x1F7F0,
        0x1F90C, 0x1F93A, 0x1F93C, 0x1F945, 0x1F947, 0x1F9FF, 0x1FA70, 0x1FA7C, 0x1FA80, 0x1FA88, 0x1FA90, 0x1FABD,
        0x1FABF, 0x1FAC5, 0x1FACE, 0x1FADB, 0x1FAE0, 0x1FAE8, 0x1FAF0, 0x1FAF8,
    ];

    /// <summary>The presentation of a cell's text, whose first scalar is <paramref name="first"/>.</summary>
    internal static Presentation Of(string text, Rune first)
    {
        // The terminal appends selectors and marks to the cell, so the selector is in the text after the first scalar.
        for (var i = first.Utf16SequenceLength; i < text.Length; i++)
        {
            if (text[i] == '️')
                return Presentation.Emoji;
            if (text[i] == '︎')
                return Presentation.Text;
        }

        return IsEmojiByDefault(first.Value) ? Presentation.Emoji : Presentation.Default;
    }

    internal static bool IsEmojiByDefault(int codepoint)
    {
        var ranges = Ranges;
        int low = 0, high = ranges.Length / 2 - 1;
        while (low <= high)
        {
            var mid = (low + high) >>> 1;
            if (codepoint < ranges[mid * 2])
                high = mid - 1;
            else if (codepoint > ranges[mid * 2 + 1])
                low = mid + 1;
            else
                return true;
        }

        return false;
    }
}

/// <summary>
/// The color tables of a loaded face: COLR with CPAL (outlines filled with colors and gradients, as in Segoe UI Emoji),
/// CBDT with CBLC (PNG images, as in Noto Color Emoji), or sbix (PNG images, as in Apple Color Emoji). The tables are
/// read through spans over the mapped file, so a malformed table throws inside <see cref="Draw"/>, and the glyph is
/// then drawn from its outline if the face has one, as if it had no color.
/// </summary>
internal sealed unsafe class ColorFace
{
    // How many paints one COLR glyph may visit, and how deep they may nest: a malformed table could loop.
    private const int MaxPaints = 10_000;
    private const int MaxDepth = 64;
    private const int MaxStops = 64;

    // How many scalars of a cell's text are mapped to glyphs for ligatures: a base, selectors, and marks.
    private const int MaxSequence = 16;

    private readonly byte* _data;
    private readonly Table _colr, _cpal, _cbdt, _cblc, _sbix, _cmap, _hmtx, _gsub, _morx, _glyf, _loca;
    private readonly bool _longLoca;
    private readonly int _glyphCount, _unitsPerEm, _longMetrics;
    private readonly int _cmapSubtable = -1;
    private int[]? _ligatureLookups;

    private ColorFace(byte* data, int glyphCount, Table colr, Table cpal, Table cbdt, Table cblc, Table sbix, Table cmap, Table head, Table hhea, Table hmtx, Table gsub, Table morx, Table glyf, Table loca)
    {
        _data = data;
        _glyphCount = glyphCount;
        _colr = colr;
        _cpal = cpal;
        _cbdt = cbdt;
        _cblc = cblc;
        _sbix = sbix;
        _cmap = cmap;
        _hmtx = hmtx;
        _gsub = gsub;
        _morx = morx;
        _glyf = glyf;
        _loca = loca;
        _unitsPerEm = head.Length >= 54 ? BinaryPrimitives.ReadUInt16BigEndian(Span(head)[18..]) : 0;
        _longLoca = head.Length >= 54 && U16(Span(head), 50) == 1;
        _longMetrics = hhea.Length >= 36 ? BinaryPrimitives.ReadUInt16BigEndian(Span(hhea)[34..]) : 0;
        _cmapSubtable = FindUnicodeSubtable(Span(cmap));
    }

    /// <summary>Whether the face has PNG images: a face of only those has no outlines for stb_truetype to load.</summary>
    internal bool HasBitmaps => _cbdt.Length != 0 || _sbix.Length != 0;

    /// <summary>Whether <see cref="GlyphIndex"/> can map characters: the face has a Unicode cmap subtable of format 4 or 12.</summary>
    internal bool HasCmap => _cmapSubtable >= 0;

    /// <summary>The color tables of the face at <paramref name="faceOffset"/>, or null when it has none that can be drawn.</summary>
    internal static ColorFace? TryCreate(byte* data, long size, int faceOffset, int glyphCount)
    {
        var colr = Find(data, size, faceOffset, "COLR"u8);
        var cpal = Find(data, size, faceOffset, "CPAL"u8);
        var cbdt = Find(data, size, faceOffset, "CBDT"u8);
        var cblc = Find(data, size, faceOffset, "CBLC"u8);
        var sbix = Find(data, size, faceOffset, "sbix"u8);
        if (colr.Length == 0 || cpal.Length == 0)
            colr = cpal = default;
        if (cbdt.Length == 0 || cblc.Length == 0)
            cbdt = cblc = default;
        if (colr.Length == 0 && cbdt.Length == 0 && sbix.Length == 0)
            return null;

        return new ColorFace(data, glyphCount, colr, cpal, cbdt, cblc, sbix,
            Find(data, size, faceOffset, "cmap"u8), Find(data, size, faceOffset, "head"u8),
            Find(data, size, faceOffset, "hhea"u8), Find(data, size, faceOffset, "hmtx"u8), Find(data, size, faceOffset, "GSUB"u8),
            Find(data, size, faceOffset, "morx"u8),
            sbix.Length == 0 ? default : Find(data, size, faceOffset, "glyf"u8),
            sbix.Length == 0 ? default : Find(data, size, faceOffset, "loca"u8));
    }

    /// <summary>
    /// The glyph that draws a cell's <paramref name="text"/>, whose first scalar is <paramref name="first"/>: the first
    /// glyph after the font's ligatures join the base with the selectors and marks after it, such as the keycap
    /// 1 U+FE0F U+20E3. The ligatures are in GSUB, or in morx for a font without GSUB, as HarfBuzz picks between them.
    /// Without a ligature it is <paramref name="first"/>. The terminal puts each emoji of a ZWJ sequence, a skin tone,
    /// or a flag in a cell of its own, so those are not joined here.
    /// </summary>
    internal int Ligate(LoadedFace face, string text, int first)
    {
        if ((_gsub.Length == 0 && _morx.Length == 0) || !Rune.TryGetRuneAt(text, 0, out var start) || start.Utf16SequenceLength == text.Length)
            return first;

        Span<int> glyphs = stackalloc int[MaxSequence];
        Span<int> bare = stackalloc int[MaxSequence];
        int length = 0, bareLength = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            if (length == MaxSequence)
                break;
            var glyph = face.GlyphIndex(rune.Value);
            if (glyph == 0)
                continue;
            glyphs[length++] = glyph;
            if (rune.Value != 0xFE0F)
                bare[bareLength++] = glyph;
        }

        if (length < 2)
            return first;

        try
        {
            var mapped = length;
            length = Ligate(glyphs[..length]);
            // A font may list a sequence with or without U+FE0F: the one that joins into fewer glyphs is drawn.
            if (length > 1 && bareLength > 1 && bareLength < mapped && Ligate(bare[..bareLength]) < length)
                return bare[0];
            return length > 0 ? glyphs[0] : first;
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or IndexOutOfRangeException or InvalidDataException or OverflowException or IOException)
        {
            return first;
        }
    }

    // Joins `glyphs` in place through GSUB, or else morx, and gives how many remain.
    private int Ligate(Span<int> glyphs)
    {
        if (_gsub.Length == 0)
            return Morx.Apply(Span(_morx), glyphs, _glyphCount);

        var gsub = Span(_gsub);
        return Ligate(gsub, _ligatureLookups ??= LigatureLookups(gsub), glyphs);
    }

    // The GSUB lookups of the ccmp, liga, rlig, and clig features that are ligatures, directly or through an extension.
    private static int[] LigatureLookups(ReadOnlySpan<byte> gsub)
    {
        var features = U16(gsub, 6);
        var list = U16(gsub, 8);
        var lookupCount = U16(gsub, list);
        var used = new bool[lookupCount];
        var featureCount = U16(gsub, features);
        for (var i = 0; i < featureCount; i++)
        {
            var record = features + 2 + i * 6;
            var tag = gsub.Slice(record, 4);
            if (!tag.SequenceEqual("ccmp"u8) && !tag.SequenceEqual("liga"u8) && !tag.SequenceEqual("rlig"u8) && !tag.SequenceEqual("clig"u8))
                continue;

            var feature = features + U16(gsub, record + 4);
            var count = U16(gsub, feature + 2);
            for (var k = 0; k < count; k++)
            {
                var index = U16(gsub, feature + 4 + k * 2);
                if (index < lookupCount)
                    used[index] = true;
            }
        }

        var lookups = new List<int>();
        for (var i = 0; i < lookupCount; i++)
        {
            if (!used[i])
                continue;
            var lookup = list + U16(gsub, list + 2 + i * 2);
            if (U16(gsub, lookup) is 4 or 7)
                lookups.Add(lookup);
        }

        return [.. lookups];
    }

    // Applies the ligature lookups in order, each from the first glyph to the last, and gives the new length.
    private static int Ligate(ReadOnlySpan<byte> gsub, int[] lookups, Span<int> glyphs)
    {
        var length = glyphs.Length;
        foreach (var lookup in lookups)
        {
            var type = U16(gsub, lookup);
            var subtables = U16(gsub, lookup + 4);
            for (var i = 0; i < length - 1; i++)
            {
                for (var s = 0; s < subtables; s++)
                {
                    var subtable = lookup + U16(gsub, lookup + 6 + s * 2);
                    if (type == 7)
                    {
                        if (U16(gsub, subtable + 2) != 4)
                            continue;
                        subtable = checked(subtable + (int)U32(gsub, subtable + 4));
                    }

                    if (!TryLigature(gsub, subtable, glyphs[i..length], out var count, out var ligature))
                        continue;

                    glyphs[i] = ligature;
                    glyphs[(i + count)..length].CopyTo(glyphs[(i + 1)..]);
                    length -= count - 1;
                    break;
                }
            }
        }

        return length;
    }

    // The ligature that a ligature substitution subtable makes of the glyphs at the start of `glyphs`, if any.
    private static bool TryLigature(ReadOnlySpan<byte> gsub, int subtable, ReadOnlySpan<int> glyphs, out int count, out int ligature)
    {
        count = ligature = 0;
        var coverage = Coverage(gsub, subtable + U16(gsub, subtable + 2), glyphs[0]);
        if (coverage < 0 || coverage >= U16(gsub, subtable + 4))
            return false;

        var set = subtable + U16(gsub, subtable + 6 + coverage * 2);
        var ligatures = U16(gsub, set);
        for (var l = 0; l < ligatures; l++)
        {
            var at = set + U16(gsub, set + 2 + l * 2);
            var components = U16(gsub, at + 2);
            if (components < 2 || components > glyphs.Length)
                continue;

            var matches = true;
            for (var c = 1; c < components && matches; c++)
                matches = U16(gsub, at + 4 + (c - 1) * 2) == glyphs[c];
            if (!matches)
                continue;

            count = components;
            ligature = U16(gsub, at);
            return true;
        }

        return false;
    }

    // The coverage index of `glyph` in a coverage table of format 1 or 2, or -1.
    private static int Coverage(ReadOnlySpan<byte> gsub, int at, int glyph)
    {
        var format = U16(gsub, at);
        var count = U16(gsub, at + 2);
        int low = 0, high = count - 1;
        while (low <= high)
        {
            var mid = (low + high) >>> 1;
            if (format == 1)
            {
                var id = U16(gsub, at + 4 + mid * 2);
                if (glyph == id)
                    return mid;
                if (glyph < id)
                    high = mid - 1;
                else
                    low = mid + 1;
            }
            else if (format == 2)
            {
                var range = at + 4 + mid * 6;
                if (glyph < U16(gsub, range))
                    high = mid - 1;
                else if (glyph > U16(gsub, range + 2))
                    low = mid + 1;
                else
                    return U16(gsub, range + 4) + glyph - U16(gsub, range);
            }
            else
            {
                return -1;
            }
        }

        return -1;
    }

    /// <summary>The glyph for <paramref name="codepoint"/> in the Unicode cmap, or 0: for a face stb_truetype cannot load.</summary>
    internal int GlyphIndex(int codepoint)
    {
        if (_cmapSubtable < 0)
            return 0;

        try
        {
            var table = Span(_cmap)[_cmapSubtable..];
            return BinaryPrimitives.ReadUInt16BigEndian(table) == 12 ? Format12(table, codepoint) : Format4(table, codepoint);
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or IndexOutOfRangeException)
        {
            return 0;
        }
    }

    /// <summary>
    /// The color glyph for <paramref name="glyph"/> in a cell <paramref name="span"/> columns wide, or null when the face
    /// has no color for it or its tables are malformed. Like an outline, it is scaled to the font size, shrunk to fit the
    /// cell when wider, and centered on its advance. Palette entry 0xFFFF, the text color, is <paramref name="foreground"/>.
    /// </summary>
    internal RasterGlyph? Draw(LoadedFace face, int glyph, RasterLayout layout, int span, (byte R, byte G, byte B) foreground)
    {
        if ((uint)glyph >= (uint)_glyphCount)
            return null;

        try
        {
            if (_colr.Length != 0 && !face.BitmapOnly && DrawColr(face, glyph, layout, span, foreground) is { } colr)
                return colr;
            if (_cbdt.Length != 0 && DrawCbdt(glyph, layout, span) is { } cbdt)
                return cbdt;
            if (_sbix.Length != 0 && DrawSbix(glyph, layout, span) is { } sbix)
                return sbix;
            return null;
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or IndexOutOfRangeException or InvalidDataException or OverflowException or IOException)
        {
            return null;
        }
    }

    private RasterGlyph? DrawColr(LoadedFace face, int glyph, RasterLayout layout, int span, (byte R, byte G, byte B) foreground)
    {
        var colr = Span(_colr);
        var version = U16(colr, 0);
        var paint = version >= 1 && colr.Length >= 34 ? FindPaint(colr, glyph) : -1;
        var layers = paint < 0 ? FindLayers(colr, glyph) : default;
        if (paint < 0 && layers.Count == 0)
            return null;

        int advance;
        StbTrueType.stbtt_GetGlyphHMetrics(face.Font, glyph, &advance, null);
        var scale = StbTrueType.stbtt_ScaleForMappingEmToPixels(face.Font, layout.FontSize);
        var pen = Fit(advance * scale, layout, span, ref scale);
        var canvas = new Canvas(layout, span);
        var device = new Affine(scale, 0, 0, -scale, pen - canvas.Left, -canvas.Top);
        var fg = new Vector4(foreground.R / 255f, foreground.G / 255f, foreground.B / 255f, 1);
        var painter = new ColrPainter(colr, Span(_cpal), face.Font, _glyphCount, canvas.Width, canvas.Height, device, fg);
        if (paint >= 0)
            painter.PaintGlyph(glyph, paint, canvas.Pixels);
        else
            painter.PaintLayers(layers.First, layers.Count, canvas.Pixels);
        return canvas.ToGlyph();
    }

    // The pen position that centers an advance of `advance` pixels in the cell, with `scale` shrunk when it is wider.
    private static float Fit(float advance, RasterLayout layout, int span, ref float scale)
    {
        var box = (float)(layout.CellWidth * span);
        if (advance > box && advance > 0)
        {
            scale *= box / advance;
            advance = box;
        }

        return (box - advance) / 2f;
    }

    // COLR version 1: the offset of the glyph's paint in the BaseGlyphList, or -1.
    private static int FindPaint(ReadOnlySpan<byte> colr, int glyph)
    {
        var list = (int)U32(colr, 14);
        if (list == 0)
            return -1;

        var count = (int)U32(colr, list);
        int low = 0, high = count - 1;
        while (low <= high)
        {
            var mid = (low + high) >>> 1;
            var record = list + 4 + mid * 6;
            var id = U16(colr, record);
            if (glyph < id)
                high = mid - 1;
            else if (glyph > id)
                low = mid + 1;
            else
                return checked(list + (int)U32(colr, record + 2));
        }

        return -1;
    }

    // COLR version 0: the glyph's first layer record and how many there are.
    private static (int First, int Count) FindLayers(ReadOnlySpan<byte> colr, int glyph)
    {
        var count = U16(colr, 2);
        var records = (int)U32(colr, 4);
        int low = 0, high = count - 1;
        while (low <= high)
        {
            var mid = (low + high) >>> 1;
            var record = records + mid * 6;
            var id = U16(colr, record);
            if (glyph < id)
                high = mid - 1;
            else if (glyph > id)
                low = mid + 1;
            else
                return (U16(colr, record + 2), U16(colr, record + 4));
        }

        return default;
    }

    private RasterGlyph? DrawCbdt(int glyph, RasterLayout layout, int span)
    {
        var cblc = Span(_cblc);
        var sizes = (int)U32(cblc, 4);
        int bestPpem = 0, data = 0, length = 0, imageFormat = 0;
        BitmapMetrics? indexMetrics = null;
        for (var i = 0; i < sizes; i++)
        {
            var size = 8 + i * 48;
            if (glyph < U16(cblc, size + 40) || glyph > U16(cblc, size + 42))
                continue;

            var ppem = cblc[size + 45];
            if (ppem == 0 || (bestPpem != 0 && !Better(ppem, bestPpem, layout.FontSize)))
                continue;

            // A strike's glyph range can contain gaps.
            if (TryFindBitmap(cblc, size, glyph, out var start, out var bytes, out var format, out var candidateMetrics)
                && format is 17 or 18 or 19)
                (bestPpem, data, length, imageFormat, indexMetrics) = (ppem, start, bytes, format, candidateMetrics);
        }

        if (bestPpem == 0)
            return null;

        var cbdt = Span(_cbdt).Slice(data, length);
        BitmapMetrics metrics;
        ReadOnlySpan<byte> png;
        switch (imageFormat)
        {
            case 17: // small metrics, then the PNG
                metrics = new BitmapMetrics(cbdt[0], cbdt[1], (sbyte)cbdt[2], (sbyte)cbdt[3], cbdt[4]);
                png = cbdt.Slice(9, (int)U32(cbdt, 5));
                break;
            case 18: // big metrics, then the PNG
                metrics = new BitmapMetrics(cbdt[0], cbdt[1], (sbyte)cbdt[2], (sbyte)cbdt[3], cbdt[4]);
                png = cbdt.Slice(12, (int)U32(cbdt, 8));
                break;
            case 19: // metrics in the index, then the PNG
                if (indexMetrics is not { } shared)
                    return null;
                metrics = shared;
                png = cbdt.Slice(4, (int)U32(cbdt, 0));
                break;
            default:
                return null; // the black-and-white and grayscale bitmaps of EBDT
        }

        var scale = (float)layout.FontSize / bestPpem;
        var pen = Fit(metrics.Advance * scale, layout, span, ref scale);
        return DrawImage(png, layout, span, pen + metrics.BearingX * scale, metrics.BearingY * scale, metrics.Width * scale, metrics.Height * scale);
    }

    private static bool Better(int candidate, int current, int fontSize) =>
        current < fontSize ? candidate > current : candidate >= fontSize && candidate < current;

    // The glyph's bitmap in CBDT through the strike's index subtables (formats 1 to 5).
    private static bool TryFindBitmap(ReadOnlySpan<byte> cblc, int size, int glyph, out int data, out int length, out int imageFormat, out BitmapMetrics? metrics)
    {
        data = length = imageFormat = 0;
        metrics = null;
        var list = (int)U32(cblc, size);
        var count = (int)U32(cblc, size + 8);
        for (var i = 0; i < count; i++)
        {
            var record = list + i * 8;
            int first = U16(cblc, record), last = U16(cblc, record + 2);
            if (glyph < first || glyph > last)
                continue;

            var subtable = checked(list + (int)U32(cblc, record + 4));
            var indexFormat = U16(cblc, subtable);
            imageFormat = U16(cblc, subtable + 2);
            var imageData = (int)U32(cblc, subtable + 4);
            int start, end;
            switch (indexFormat)
            {
                case 1:
                    start = (int)U32(cblc, subtable + 8 + (glyph - first) * 4);
                    end = (int)U32(cblc, subtable + 12 + (glyph - first) * 4);
                    break;
                case 3:
                    start = U16(cblc, subtable + 8 + (glyph - first) * 2);
                    end = U16(cblc, subtable + 10 + (glyph - first) * 2);
                    break;
                case 2:
                    {
                        var imageSize = (int)U32(cblc, subtable + 8);
                        metrics = BigMetrics(cblc, subtable + 12);
                        start = checked(imageSize * (glyph - first));
                        end = checked(start + imageSize);
                        break;
                    }

                case 4:
                    {
                        var glyphs = (int)U32(cblc, subtable + 8);
                        start = end = 0;
                        for (var k = 0; k < glyphs; k++)
                        {
                            var pair = subtable + 12 + k * 4;
                            if (U16(cblc, pair) != glyph)
                                continue;
                            start = U16(cblc, pair + 2);
                            end = U16(cblc, pair + 6);
                            break;
                        }

                        break;
                    }

                case 5:
                    {
                        var imageSize = (int)U32(cblc, subtable + 8);
                        metrics = BigMetrics(cblc, subtable + 12);
                        var glyphs = (int)U32(cblc, subtable + 20);
                        start = end = 0;
                        for (var k = 0; k < glyphs; k++)
                        {
                            if (U16(cblc, subtable + 24 + k * 2) != glyph)
                                continue;
                            start = checked(imageSize * k);
                            end = checked(start + imageSize);
                            break;
                        }

                        break;
                    }

                default:
                    return false;
            }

            if (end <= start)
                return false; // a glyph without a bitmap in this strike

            data = checked(imageData + start);
            length = end - start;
            return true;
        }

        return false;
    }

    private static BitmapMetrics BigMetrics(ReadOnlySpan<byte> table, int at) =>
        new(table[at], table[at + 1], (sbyte)table[at + 2], (sbyte)table[at + 3], table[at + 4]);

    private RasterGlyph? DrawSbix(int glyph, RasterLayout layout, int span)
    {
        if (_unitsPerEm == 0 || _longMetrics == 0)
            return null;

        var sbix = Span(_sbix);
        var strikes = (int)U32(sbix, 4);
        ReadOnlySpan<byte> best = default;
        int bestPpem = 0, width = 0, height = 0;
        for (var i = 0; i < strikes; i++)
        {
            var strike = (int)U32(sbix, 8 + i * 4);
            var ppem = U16(sbix, strike);
            if (ppem == 0 || (bestPpem != 0 && !Better(ppem, bestPpem, layout.FontSize)))
                continue;

            var record = SbixPngRecord(sbix, strike, glyph);
            if (!record.IsEmpty && PngDecoder.TryReadSize(record[8..], out var candidateWidth, out var candidateHeight))
            {
                best = record;
                (bestPpem, width, height) = (ppem, candidateWidth, candidateHeight);
            }
        }

        if (best.IsEmpty)
            return null;

        var advance = (float)Advance(glyph) * layout.FontSize / _unitsPerEm;
        var scale = (float)layout.FontSize / bestPpem;
        var pen = Fit(advance, layout, span, ref scale);
        var x = (short)U16(best, 0);
        var y = (short)U16(best, 2);
        var (outlineX, outlineY) = SbixOutlineOrigin(glyph);
        var outlineScale = scale * bestPpem / _unitsPerEm;
        return DrawImage(best[8..], layout, span, pen + x * scale + outlineX * outlineScale,
            (y + height) * scale + outlineY * outlineScale, width * scale, height * scale);
    }

    private ReadOnlySpan<byte> SbixPngRecord(ReadOnlySpan<byte> sbix, int strike, int glyph)
    {
        for (var hop = 0; hop < 2; hop++)
        {
            var start = checked(strike + (int)U32(sbix, strike + 4 + glyph * 4));
            var end = checked(strike + (int)U32(sbix, strike + 8 + glyph * 4));
            if (end - start < 8)
                return default;

            var record = sbix[start..end];
            var type = record.Slice(4, 4);
            if (type.SequenceEqual("png "u8))
                return record;
            if (!type.SequenceEqual("dupe"u8) || record.Length < 10)
                return default;

            // The duplicate can supply a PNG even though the original record has no image payload.
            glyph = U16(record, 8);
            if (glyph >= _glyphCount)
                return default;
        }

        return default;
    }

    // For a glyph with contours, sbix offsets are relative to its lower-left outline bounds.
    private (int X, int Y) SbixOutlineOrigin(int glyph)
    {
        if (_glyf.Length == 0 || _loca.Length == 0)
            return default;

        var loca = Span(_loca);
        var start = _longLoca ? U32(loca, glyph * 4) : (uint)U16(loca, glyph * 2) * 2;
        var end = _longLoca ? U32(loca, (glyph + 1) * 4) : (uint)U16(loca, (glyph + 1) * 2) * 2;
        if (end > (uint)_glyf.Length || end <= start || end - start < 10)
            return default;

        var outline = Span(_glyf)[(int)start..(int)end];
        return U16(outline, 0) == 0 ? default : ((short)U16(outline, 2), (short)U16(outline, 4));
    }

    private int Advance(int glyph)
    {
        var hmtx = Span(_hmtx);
        var index = Math.Min(glyph, _longMetrics - 1);
        return U16(hmtx, index * 4);
    }

    // Draws a PNG with its top-left corner `left` pixels right of the cell's left edge and `top` pixels above the
    // baseline, scaled to `width` × `height` pixels by area.
    private static RasterGlyph? DrawImage(ReadOnlySpan<byte> png, RasterLayout layout, int span, float left, float top, float width, float height)
    {
        var rgba = PngDecoder.Decode(png, out var imageWidth, out var imageHeight);
        if (rgba is null || width <= 0 || height <= 0)
            return null;

        var canvas = new Canvas(layout, span);
        var x0 = left - canvas.Left;
        var y0 = -top - canvas.Top;
        // Each canvas pixel is the mean of the image pixels it covers, premultiplied by alpha, so a pixel the image
        // covers in part is as transparent as the part it leaves.
        var stepX = imageWidth / width;
        var stepY = imageHeight / height;
        var area = stepX * stepY;
        var pixels = canvas.Pixels;
        for (var y = Math.Max(0, (int)MathF.Floor(y0)); y < Math.Min(canvas.Height, (int)MathF.Ceiling(y0 + height)); y++)
        {
            var v0 = Math.Max(0, (y - y0) * stepY);
            var v1 = Math.Min(imageHeight, (y + 1 - y0) * stepY);
            for (var x = Math.Max(0, (int)MathF.Floor(x0)); x < Math.Min(canvas.Width, (int)MathF.Ceiling(x0 + width)); x++)
            {
                var u0 = Math.Max(0, (x - x0) * stepX);
                var u1 = Math.Min(imageWidth, (x + 1 - x0) * stepX);
                var sum = Vector4.Zero;
                for (var v = (int)v0; v < v1; v++)
                {
                    var wy = Math.Min(v1, v + 1) - Math.Max(v0, v);
                    for (var u = (int)u0; u < u1; u++)
                    {
                        var at = (v * imageWidth + u) * 4;
                        var alpha = rgba[at + 3] / 255f;
                        var premultiplied = new Vector4(rgba[at] * alpha, rgba[at + 1] * alpha, rgba[at + 2] * alpha, 255 * alpha) / 255f;
                        sum += premultiplied * (wy * (Math.Min(u1, u + 1) - Math.Max(u0, u)));
                    }
                }

                pixels[y * canvas.Width + x] = sum / area;
            }
        }

        return canvas.ToGlyph();
    }

    private ReadOnlySpan<byte> Span(Table table) => new(_data + table.Offset, table.Length);

    private static Table Find(byte* data, long size, int faceOffset, ReadOnlySpan<byte> tag) =>
        FontTables.TryFind(data, size, faceOffset, tag, out var offset, out var length) && offset <= int.MaxValue && length <= int.MaxValue
            ? new Table((int)offset, (int)length)
            : default;

    // The offset in cmap of a Unicode subtable of format 12, or else of format 4, or -1.
    private static int FindUnicodeSubtable(ReadOnlySpan<byte> cmap)
    {
        if (cmap.Length < 4)
            return -1;

        var best = -1;
        try
        {
            var count = U16(cmap, 2);
            for (var i = 0; i < count; i++)
            {
                var record = 4 + i * 8;
                int platform = U16(cmap, record), encoding = U16(cmap, record + 2);
                if (platform != 0 && !(platform == 3 && encoding is 1 or 10))
                    continue;

                var offset = (int)U32(cmap, record + 4);
                var format = U16(cmap, offset);
                if (format == 12)
                    return offset;
                if (format == 4 && best < 0)
                    best = offset;
            }
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or IndexOutOfRangeException)
        {
            // A record past the end of cmap: what was found before it stands.
        }

        return best;
    }

    private static int Format4(ReadOnlySpan<byte> table, int codepoint)
    {
        if (codepoint > 0xFFFF)
            return 0;

        var segments = U16(table, 6) / 2;
        int low = 0, high = segments - 1;
        while (low <= high)
        {
            var mid = (low + high) >>> 1;
            var end = U16(table, 14 + mid * 2);
            if (codepoint > end)
            {
                low = mid + 1;
                continue;
            }

            var start = U16(table, 16 + segments * 2 + mid * 2);
            if (codepoint < start)
            {
                high = mid - 1;
                continue;
            }

            var delta = U16(table, 16 + segments * 4 + mid * 2);
            var rangeAt = 16 + segments * 6 + mid * 2;
            var range = U16(table, rangeAt);
            if (range == 0)
                return (codepoint + delta) & 0xFFFF;

            var glyph = U16(table, rangeAt + range + (codepoint - start) * 2);
            return glyph == 0 ? 0 : (glyph + delta) & 0xFFFF;
        }

        return 0;
    }

    private static int Format12(ReadOnlySpan<byte> table, int codepoint)
    {
        var groups = (int)U32(table, 12);
        int low = 0, high = groups - 1;
        while (low <= high)
        {
            var mid = (low + high) >>> 1;
            var group = 16 + mid * 12;
            if ((uint)codepoint < U32(table, group))
                high = mid - 1;
            else if ((uint)codepoint > U32(table, group + 4))
                low = mid + 1;
            else
                return (int)Math.Min(U32(table, group + 8) + ((uint)codepoint - U32(table, group)), int.MaxValue);
        }

        return 0;
    }

    private static int U16(ReadOnlySpan<byte> table, int at) => BinaryPrimitives.ReadUInt16BigEndian(table[at..]);

    private static uint U32(ReadOnlySpan<byte> table, int at) => BinaryPrimitives.ReadUInt32BigEndian(table[at..]);

    private readonly record struct Table(int Offset, int Length);

    // Pixel metrics of a bitmap glyph: its size, the left edge and the top above the baseline, and the advance.
    private readonly record struct BitmapMetrics(int Height, int Width, int BearingX, int BearingY, int Advance);

    /// <summary>
    /// The pixels a color glyph is drawn into, premultiplied: the cell's row band, from half a cell left of the cell to half
    /// a cell right of its span, since a glyph may reach a little past its advance.
    /// </summary>
    private sealed class Canvas
    {
        internal Canvas(RasterLayout layout, int span)
        {
            var margin = Math.Max(1, layout.CellWidth / 2);
            Left = -margin;
            Top = -layout.Baseline;
            Width = layout.CellWidth * span + margin * 2;
            Height = layout.CellHeight;
            Pixels = new Vector4[Width * Height];
        }

        internal int Left { get; }

        internal int Top { get; }

        internal int Width { get; }

        internal int Height { get; }

        internal Vector4[] Pixels { get; }

        /// <summary>The visible part as a glyph with its own colors, or null when nothing is visible.</summary>
        internal RasterGlyph? ToGlyph()
        {
            int minX = Width, minY = Height, maxX = -1, maxY = -1;
            for (var y = 0; y < Height; y++)
            {
                for (var x = 0; x < Width; x++)
                {
                    if (ToByte(Pixels[y * Width + x].W) == 0)
                        continue;
                    minX = Math.Min(minX, x);
                    maxX = Math.Max(maxX, x);
                    minY = Math.Min(minY, y);
                    maxY = Math.Max(maxY, y);
                }
            }

            if (maxX < 0)
                return null;

            var width = maxX - minX + 1;
            var height = maxY - minY + 1;
            var alpha = new byte[width * height];
            var rgb = new byte[width * height * 3];
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var pixel = Pixels[(minY + y) * Width + minX + x];
                    var i = y * width + x;
                    alpha[i] = ToByte(pixel.W);
                    if (alpha[i] == 0)
                        continue;
                    rgb[i * 3] = ToByte(pixel.X / pixel.W);
                    rgb[i * 3 + 1] = ToByte(pixel.Y / pixel.W);
                    rgb[i * 3 + 2] = ToByte(pixel.Z / pixel.W);
                }
            }

            return new RasterGlyph(width, height, Left + minX, Top + minY, alpha) { Color = rgb };
        }

        private static byte ToByte(float value) => (byte)Math.Clamp((int)(value * 255 + 0.5f), 0, 255);
    }

    /// <summary>An affine transform: x' = XX·x + XY·y + DX, y' = YX·x + YY·y + DY, as COLR's Affine2x3.</summary>
    private readonly record struct Affine(double XX, double YX, double XY, double YY, double DX, double DY)
    {
        internal static readonly Affine Identity = new(1, 0, 0, 1, 0, 0);

        /// <summary>This transform after <paramref name="inner"/>: a point goes through <paramref name="inner"/> first.</summary>
        internal Affine Then(Affine inner) => new(
            XX * inner.XX + XY * inner.YX, YX * inner.XX + YY * inner.YX,
            XX * inner.XY + XY * inner.YY, YX * inner.XY + YY * inner.YY,
            XX * inner.DX + XY * inner.DY + DX, YX * inner.DX + YY * inner.DY + DY);

        internal (double X, double Y) Apply(double x, double y) => (XX * x + XY * y + DX, YX * x + YY * y + DY);

        internal bool TryInvert(out Affine inverse)
        {
            var determinant = XX * YY - XY * YX;
            if (!double.IsFinite(determinant) || Math.Abs(determinant) < 1e-12)
            {
                inverse = default;
                return false;
            }

            var xx = YY / determinant;
            var xy = -XY / determinant;
            var yx = -YX / determinant;
            var yy = XX / determinant;
            inverse = new Affine(xx, yx, xy, yy, -(xx * DX + xy * DY), -(yx * DX + yy * DY));
            return true;
        }

        internal static Affine Translate(double x, double y) => new(1, 0, 0, 1, x, y);

        internal static Affine Scale(double x, double y) => new(x, 0, 0, y, 0, 0);

        internal Affine Around(double x, double y) => Translate(x, y).Then(this).Then(Translate(-x, -y));
    }

    /// <summary>
    /// Draws a COLR glyph: version 1 paints (layers, solid colors, linear, radial, and sweep gradients, transforms, other
    /// color glyphs, and composites) or version 0 layers. Each paint is drawn over the canvas through the coverage of
    /// the outlines that enclose it, as Skia draws each layer through its clip. Variable paints draw their default instance.
    /// </summary>
    private ref struct ColrPainter
    {
        private readonly ReadOnlySpan<byte> _colr;
        private readonly ReadOnlySpan<byte> _cpal;
        private readonly StbTrueType.stbtt_fontinfo _font;
        private readonly int _glyphCount;
        private readonly int _width, _height;
        private readonly Affine _device;
        private readonly Vector4 _foreground;
        private int _paints;

        internal ColrPainter(ReadOnlySpan<byte> colr, ReadOnlySpan<byte> cpal, StbTrueType.stbtt_fontinfo font, int glyphCount, int width, int height, Affine device, Vector4 foreground)
        {
            _colr = colr;
            _cpal = cpal;
            _font = font;
            _glyphCount = glyphCount;
            _width = width;
            _height = height;
            _device = device;
            _foreground = foreground;
        }

        internal void PaintGlyph(int glyph, int paint, Vector4[] target) =>
            PaintClippedGlyph(glyph, paint, Affine.Identity, target, null, 0);

        private void PaintClippedGlyph(int glyph, int paint, Affine m, Vector4[] target, byte[]? clip, int depth)
        {
            var mask = ClipBox(glyph, m);
            try
            {
                if (mask is not null && clip is not null)
                    Intersect(mask, clip);
                Paint(paint, m, target, mask ?? clip, depth);
            }
            finally
            {
                if (mask is not null)
                    ArrayPool<byte>.Shared.Return(mask);
            }
        }

        internal void PaintLayers(int first, int count, Vector4[] target)
        {
            var records = (int)U32(_colr, 8);
            for (var i = 0; i < count; i++)
            {
                var record = records + (first + i) * 4;
                var mask = Outline(U16(_colr, record), Affine.Identity);
                if (mask is null)
                    continue;
                try
                {
                    Fill(target, mask, Color(U16(_colr, record + 2), 1));
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(mask);
                }
            }
        }

        private void Paint(int at, Affine m, Vector4[] target, byte[]? clip, int depth)
        {
            if (depth > MaxDepth || ++_paints > MaxPaints)
                throw new InvalidDataException("COLR paints nest too deep");

            var format = _colr[at];
            switch (format)
            {
                case 1: // PaintColrLayers
                    {
                        var list = (int)U32(_colr, 18);
                        var count = _colr[at + 1];
                        var first = (int)U32(_colr, at + 2);
                        for (var i = 0; i < count; i++)
                            Paint(checked(list + (int)U32(_colr, checked(list + 4 + (first + i) * 4))), m, target, clip, depth + 1);
                        break;
                    }

                case 2 or 3: // PaintSolid
                    Fill(target, clip, Color(U16(_colr, at + 1), F2Dot14(at + 3)));
                    break;
                case >= 4 and <= 9: // PaintLinearGradient, PaintRadialGradient, PaintSweepGradient
                    Gradient(at, format, m, target, clip);
                    break;
                case 10: // PaintGlyph: the child paint through the glyph's outline
                    {
                        var mask = Outline(U16(_colr, at + 4), m);
                        if (mask is null)
                            break;
                        try
                        {
                            if (clip is not null)
                                Intersect(mask, clip);
                            Paint(Child(at, 1), m, target, mask, depth + 1);
                        }
                        finally
                        {
                            ArrayPool<byte>.Shared.Return(mask);
                        }

                        break;
                    }

                case 11: // PaintColrGlyph
                    {
                        var glyph = U16(_colr, at + 1);
                        var paint = FindPaint(_colr, glyph);
                        if (paint >= 0)
                            PaintClippedGlyph(glyph, paint, m, target, clip, depth + 1);
                        break;
                    }

                case 12 or 13: // PaintTransform
                    {
                        var t = Child(at, 4);
                        Paint(Child(at, 1), m.Then(new Affine(Fixed(t), Fixed(t + 4), Fixed(t + 8), Fixed(t + 12), Fixed(t + 16), Fixed(t + 20))), target, clip, depth + 1);
                        break;
                    }

                case 14 or 15: // PaintTranslate
                    Paint(Child(at, 1), m.Then(Affine.Translate(FWord(at + 4), FWord(at + 6))), target, clip, depth + 1);
                    break;
                case 16 or 17: // PaintScale
                    Paint(Child(at, 1), m.Then(Affine.Scale(F2Dot14(at + 4), F2Dot14(at + 6))), target, clip, depth + 1);
                    break;
                case 18 or 19: // PaintScaleAroundCenter
                    Paint(Child(at, 1), m.Then(Affine.Scale(F2Dot14(at + 4), F2Dot14(at + 6)).Around(FWord(at + 8), FWord(at + 10))), target, clip, depth + 1);
                    break;
                case 20 or 21: // PaintScaleUniform
                    Paint(Child(at, 1), m.Then(Affine.Scale(F2Dot14(at + 4), F2Dot14(at + 4))), target, clip, depth + 1);
                    break;
                case 22 or 23: // PaintScaleUniformAroundCenter
                    Paint(Child(at, 1), m.Then(Affine.Scale(F2Dot14(at + 4), F2Dot14(at + 4)).Around(FWord(at + 6), FWord(at + 8))), target, clip, depth + 1);
                    break;
                case 24 or 25: // PaintRotate
                    Paint(Child(at, 1), m.Then(Rotate(F2Dot14(at + 4))), target, clip, depth + 1);
                    break;
                case 26 or 27: // PaintRotateAroundCenter
                    Paint(Child(at, 1), m.Then(Rotate(F2Dot14(at + 4)).Around(FWord(at + 6), FWord(at + 8))), target, clip, depth + 1);
                    break;
                case 28 or 29: // PaintSkew
                    Paint(Child(at, 1), m.Then(Skew(F2Dot14(at + 4), F2Dot14(at + 6))), target, clip, depth + 1);
                    break;
                case 30 or 31: // PaintSkewAroundCenter
                    Paint(Child(at, 1), m.Then(Skew(F2Dot14(at + 4), F2Dot14(at + 6)).Around(FWord(at + 8), FWord(at + 10))), target, clip, depth + 1);
                    break;
                case 32: // PaintComposite: the source over the backdrop by the mode, then the result over the target
                    {
                        var backdrop = ArrayPool<Vector4>.Shared.Rent(_width * _height);
                        var source = ArrayPool<Vector4>.Shared.Rent(_width * _height);
                        try
                        {
                            Array.Clear(backdrop, 0, _width * _height);
                            Array.Clear(source, 0, _width * _height);
                            Paint(Child(at, 5), m, backdrop, null, depth + 1);
                            Paint(Child(at, 1), m, source, null, depth + 1);
                            var mode = _colr[at + 4];
                            for (var i = 0; i < _width * _height; i++)
                            {
                                var result = Compose(source[i], backdrop[i], mode);
                                var coverage = clip is null ? 1 : clip[i] / 255f;
                                target[i] = result * coverage + target[i] * (1 - result.W * coverage);
                            }
                        }
                        finally
                        {
                            ArrayPool<Vector4>.Shared.Return(backdrop);
                            ArrayPool<Vector4>.Shared.Return(source);
                        }

                        break;
                    }

                default:
                    throw new InvalidDataException($"unknown COLR paint format {format}");
            }
        }

        private void Intersect(byte[] mask, byte[] clip)
        {
            for (var i = 0; i < _width * _height; i++)
                mask[i] = (byte)((mask[i] * clip[i] + 127) / 255);
        }

        // Porter-Duff modes 0-12 (CLEAR to PLUS), SCREEN, and MULTIPLY. The other blend modes are drawn as SRC_OVER.
        private static Vector4 Compose(Vector4 s, Vector4 d, int mode) => mode switch
        {
            0 => Vector4.Zero,
            1 => s,
            2 => d,
            4 => d + s * (1 - d.W),
            5 => s * d.W,
            6 => d * s.W,
            7 => s * (1 - d.W),
            8 => d * (1 - s.W),
            9 => s * d.W + d * (1 - s.W),
            10 => d * s.W + s * (1 - d.W),
            11 => s * (1 - d.W) + d * (1 - s.W),
            12 => Vector4.Min(s + d, Vector4.One),
            13 => s + d - s * d,
            23 => s * (1 - d.W) + d * (1 - s.W) + s * d,
            _ => s + d * (1 - s.W),
        };

        private void Fill(Vector4[] target, byte[]? clip, Vector4 color)
        {
            for (var i = 0; i < _width * _height; i++)
            {
                var source = clip is null ? color : color * (clip[i] / 255f);
                target[i] = source + target[i] * (1 - source.W);
            }
        }

        private void Gradient(int at, int format, Affine m, Vector4[] target, byte[]? clip)
        {
            if (!_device.Then(m).TryInvert(out var inverse))
                return;

            Span<float> offsets = stackalloc float[MaxStops];
            Span<Vector4> colors = stackalloc Vector4[MaxStops];
            var line = Child(at, 1);
            var extend = _colr[line] is 1 or 2 ? _colr[line] : 0;
            var stopSize = (format & 1) == 1 ? 10 : 6; // a variable color line has a variation index after each stop
            var count = Math.Min(U16(_colr, line + 1), MaxStops);
            if (count == 0)
                return;
            for (var i = 0; i < count; i++)
            {
                var stop = line + 3 + i * stopSize;
                var offset = F2Dot14(stop);
                var color = Color(U16(_colr, stop + 2), F2Dot14(stop + 4));
                // Insertion sort keeps stops at the same offset in their order.
                var j = i;
                for (; j > 0 && offsets[j - 1] > offset; j--)
                {
                    offsets[j] = offsets[j - 1];
                    colors[j] = colors[j - 1];
                }

                offsets[j] = offset;
                colors[j] = color;
            }

            offsets = offsets[..count];
            colors = colors[..count];
            double x0 = FWord(at + 4), y0 = FWord(at + 6);
            double dx = 0, dy = 0, length = 0;
            double r0 = 0, cdx = 0, cdy = 0, dr = 0, a = 0;
            double start = 0, sweep = 0;
            switch (format)
            {
                case 4 or 5:
                    {
                        // The gradient runs from p0 to p1 projected onto the normal of p0→p2.
                        double x1 = FWord(at + 8), y1 = FWord(at + 10), x2 = FWord(at + 12), y2 = FWord(at + 14);
                        double nx = y2 - y0, ny = -(x2 - x0);
                        var normal = nx * nx + ny * ny;
                        if (normal == 0)
                            (dx, dy) = (x1 - x0, y1 - y0);
                        else
                        {
                            var k = ((x1 - x0) * nx + (y1 - y0) * ny) / normal;
                            (dx, dy) = (k * nx, k * ny);
                        }

                        length = dx * dx + dy * dy;
                        if (length == 0)
                            return;
                        break;
                    }

                case 6 or 7:
                    r0 = U16(_colr, at + 8);
                    cdx = FWord(at + 10) - x0;
                    cdy = FWord(at + 12) - y0;
                    dr = U16(_colr, at + 14) - r0;
                    a = cdx * cdx + cdy * cdy - dr * dr;
                    break;
                default:
                    start = (F2Dot14(at + 8) + 1) * 180.0;
                    sweep = (F2Dot14(at + 10) + 1) * 180.0 - start;
                    if (sweep == 0 && extend != 0)
                        return;
                    break;
            }

            for (var y = 0; y < _height; y++)
            {
                for (var x = 0; x < _width; x++)
                {
                    var i = y * _width + x;
                    if (clip is not null && clip[i] == 0)
                        continue;

                    var (gx, gy) = inverse.Apply(x + 0.5, y + 0.5);
                    var px = gx - x0;
                    var py = gy - y0;
                    double t;
                    if (format <= 5)
                    {
                        t = (px * dx + py * dy) / length;
                    }
                    else if (format <= 7)
                    {
                        // The largest t whose circle, between the start and end circles, passes through the point.
                        var b = px * cdx + py * cdy + r0 * dr;
                        var c = px * px + py * py - r0 * r0;
                        if (Math.Abs(a) < 1e-9)
                        {
                            if (b == 0)
                                continue;
                            t = c / (2 * b);
                        }
                        else
                        {
                            var discriminant = b * b - a * c;
                            if (discriminant < 0)
                                continue;
                            var root = Math.Sqrt(discriminant);
                            var t1 = (b + root) / a;
                            var t2 = (b - root) / a;
                            t = Math.Max(t1, t2);
                            if (r0 + t * dr < 0)
                                t = Math.Min(t1, t2);
                        }

                        if (r0 + t * dr < 0)
                            continue;
                    }
                    else
                    {
                        var angle = Math.Atan2(py, px) * (180 / Math.PI);
                        if (angle < 0)
                            angle += 360;
                        t = sweep == 0
                            ? (angle < start ? double.NegativeInfinity : double.PositiveInfinity)
                            : (angle - start) / sweep;
                    }

                    var source = Sample(offsets, colors, extend, t);
                    if (clip is not null)
                        source *= clip[i] / 255f;
                    target[i] = source + target[i] * (1 - source.W);
                }
            }
        }

        // The color line at t, premultiplied: extend 0 pads with the end colors, 1 repeats, and 2 reflects.
        private static Vector4 Sample(ReadOnlySpan<float> offsets, ReadOnlySpan<Vector4> colors, int extend, double t)
        {
            if (colors.Length == 1)
                return colors[0];

            double first = offsets[0], last = offsets[^1];
            var period = last - first;
            if (period == 0)
                return extend != 0 ? Vector4.Zero : t < first ? colors[0] : colors[^1];

            if (extend == 1 && (t < first || t > last))
            {
                var u = Modulo(t - first, period);
                // A repeat above the original interval ends at its last stop.
                t = t > last && u == 0 ? last : first + u;
            }
            else if (extend == 2)
            {
                var u = Modulo(t - first, 2 * period);
                t = first + (u <= period ? u : 2 * period - u);
            }

            if (t < first)
                return colors[0];
            if (t >= last)
                return colors[^1];

            for (var i = 1; i < offsets.Length; i++)
            {
                if (t >= offsets[i])
                    continue;
                var span = offsets[i] - offsets[i - 1];
                return Vector4.Lerp(colors[i - 1], colors[i], (float)((t - offsets[i - 1]) / span));
            }

            return colors[^1];
        }

        private static double Modulo(double value, double period)
        {
            var result = value % period;
            return result < 0 ? result + period : result;
        }

        // The coverage of a glyph's outline through `m` and the device transform, rented: the caller returns it.
        private byte[]? Outline(int glyph, Affine m)
        {
            if ((uint)glyph >= (uint)_glyphCount)
                throw new InvalidDataException("COLR outline glyph is outside the font's glyph range");

            StbTrueType.stbtt_vertex* vertices = null;
            var count = StbTrueType.stbtt_GetGlyphShape(_font, glyph, &vertices);
            if (count <= 0 || vertices == null)
                return null;

            try
            {
                var transform = _device.Then(m);
                // stb_truetype takes 16-bit vertices, so they are stored in a fraction of a pixel that keeps the
                // outline in range: 1/64 pixel, or coarser for an outline that reaches far outside the canvas.
                double extent = Math.Max(_width, _height);
                for (var i = 0; i < count; i++)
                {
                    ref var v = ref vertices[i];
                    var (x, y) = transform.Apply(v.x, v.y);
                    extent = Math.Max(extent, Math.Max(Math.Abs(x), Math.Abs(y)));
                    if (v.type >= 3)
                    {
                        (x, y) = transform.Apply(v.cx, v.cy);
                        extent = Math.Max(extent, Math.Max(Math.Abs(x), Math.Abs(y)));
                    }

                    if (v.type == 4)
                    {
                        (x, y) = transform.Apply(v.cx1, v.cy1);
                        extent = Math.Max(extent, Math.Max(Math.Abs(x), Math.Abs(y)));
                    }
                }

                var unit = Math.Min(64, 32000 / extent);
                for (var i = 0; i < count; i++)
                {
                    ref var v = ref vertices[i];
                    var (x, y) = transform.Apply(v.x, v.y);
                    var (cx, cy) = transform.Apply(v.cx, v.cy);
                    var (cx1, cy1) = transform.Apply(v.cx1, v.cy1);
                    // A move or a line has no control points, and what is in them may fall outside 16 bits.
                    v.x = ToShort(x * unit);
                    v.y = ToShort(y * unit);
                    v.cx = ToShort(cx * unit);
                    v.cy = ToShort(cy * unit);
                    v.cx1 = ToShort(cx1 * unit);
                    v.cy1 = ToShort(cy1 * unit);
                }

                var mask = ArrayPool<byte>.Shared.Rent(_width * _height);
                Array.Clear(mask, 0, _width * _height);
                fixed (byte* pixels = mask)
                {
                    var bitmap = new StbTrueType.stbtt__bitmap { w = _width, h = _height, stride = _width, pixels = pixels };
                    var inverseUnit = (float)(1 / unit);
                    // The vertices are already in canvas pixels with y down, so nothing is flipped.
                    StbTrueType.stbtt_Rasterize(&bitmap, 0.35f, vertices, count, inverseUnit, inverseUnit, 0, 0, 0, 0, 0, null, false);
                }

                return mask;
            }
            finally
            {
                StbTrueType.stbtt_FreeShape(_font, vertices);
            }
        }

        // The glyph's clip box in the ClipList as a rented mask, or null when it has none.
        private byte[]? ClipBox(int glyph, Affine m)
        {
            var list = (int)U32(_colr, 22);
            if (list == 0 || _colr[list] != 1)
                return null;

            var count = (int)U32(_colr, list + 1);
            int low = 0, high = count - 1;
            while (low <= high)
            {
                var mid = (low + high) >>> 1;
                var clip = list + 5 + mid * 7;
                if (glyph < U16(_colr, clip))
                {
                    high = mid - 1;
                    continue;
                }

                if (glyph > U16(_colr, clip + 2))
                {
                    low = mid + 1;
                    continue;
                }

                var box = checked(list + U24(clip + 4));
                var xMin = FWord(box + 1);
                var yMin = FWord(box + 3);
                var xMax = FWord(box + 5);
                var yMax = FWord(box + 7);
                var transform = _device.Then(m);
                var (ax, ay) = transform.Apply(xMin, yMin);
                var (bx, by) = transform.Apply(xMax, yMin);
                var (cx, cy) = transform.Apply(xMin, yMax);
                var (dx, dy) = transform.Apply(xMax, yMax);
                var minX = Math.Min(Math.Min(ax, bx), Math.Min(cx, dx));
                var maxX = Math.Max(Math.Max(ax, bx), Math.Max(cx, dx));
                var minY = Math.Min(Math.Min(ay, by), Math.Min(cy, dy));
                var maxY = Math.Max(Math.Max(ay, by), Math.Max(cy, dy));
                if (!double.IsFinite(minX) || !double.IsFinite(maxX) || !double.IsFinite(minY) || !double.IsFinite(maxY))
                    throw new InvalidDataException("COLR clip box has nonfinite bounds");

                var left = (int)Math.Clamp(Math.Floor(minX), 0, _width);
                var right = (int)Math.Clamp(Math.Ceiling(maxX), 0, _width);
                var top = (int)Math.Clamp(Math.Floor(minY), 0, _height);
                var bottom = (int)Math.Clamp(Math.Ceiling(maxY), 0, _height);
                var invertible = transform.TryInvert(out var inverse);
                var mask = ArrayPool<byte>.Shared.Rent(_width * _height);
                Array.Clear(mask, 0, _width * _height);
                if (!invertible || xMax <= xMin || yMax <= yMin)
                    return mask;

                if (transform.XY == 0 && transform.YX == 0)
                {
                    for (var y = top; y < bottom; y++)
                        mask.AsSpan(y * _width + left, right - left).Fill(255);
                }
                else
                {
                    // A rotated or skewed box covers only part of its pixel-aligned bounds.
                    for (var y = top; y < bottom; y++)
                    {
                        for (var x = left; x < right; x++)
                        {
                            var (gx, gy) = inverse.Apply(x + 0.5, y + 0.5);
                            if (gx >= xMin && gx < xMax && gy >= yMin && gy < yMax)
                                mask[y * _width + x] = 255;
                        }
                    }
                }

                return mask;
            }

            return null;
        }

        // A CPAL color of the first palette, premultiplied, with its alpha times `alpha`. 0xFFFF is the text color.
        private Vector4 Color(int index, float alpha)
        {
            Vector4 color;
            if (index == 0xFFFF)
            {
                color = _foreground;
            }
            else
            {
                if (index >= U16(_cpal, 2))
                    throw new InvalidDataException("CPAL index out of range");
                var record = checked((int)U32(_cpal, 8) + (U16(_cpal, 12) + index) * 4); // BGRA
                color = new Vector4(_cpal[record + 2], _cpal[record + 1], _cpal[record], _cpal[record + 3]) / 255f;
            }

            var a = Math.Clamp(color.W * alpha, 0, 1);
            return new Vector4(color.X * a, color.Y * a, color.Z * a, a);
        }

        private static short ToShort(double value) => (short)Math.Clamp(Math.Round(value), short.MinValue, short.MaxValue);

        private static Affine Rotate(double turns)
        {
            var angle = turns * Math.PI;
            var (sin, cos) = Math.SinCos(angle);
            return new Affine(cos, sin, -sin, cos, 0, 0);
        }

        private static Affine Skew(double x, double y) => new(1, Math.Tan(y * Math.PI), -Math.Tan(x * Math.PI), 1, 0, 0);

        private int Child(int at, int field) => checked(at + U24(at + field));

        private int U24(int at) => (_colr[at] << 16) | (_colr[at + 1] << 8) | _colr[at + 2];

        private float F2Dot14(int at) => (short)U16(_colr, at) / 16384f;

        private double FWord(int at) => (short)U16(_colr, at);

        private double Fixed(int at) => (int)U32(_colr, at) / 65536.0;
    }
}
