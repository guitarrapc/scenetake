using System.Buffers.Binary;
using System.IO.Compression;

namespace Scenetake;

internal sealed record PngResult(int Width, int Height, int Colors, long Bytes, FontFaceInfo Font);

/// <summary>
/// A still PNG of one screen of a recording: the screen an animated SVG shows at a given time, drawn by the mp4's
/// rasterizer, so it looks like that frame of an mp4. It needs no ffmpeg, except to decode a background image.
/// </summary>
internal static class PngRender
{
    /// <summary>
    /// The drawn frame: the same as an mp4 frame of the same <c>--size</c> (<see cref="Mp4Settings.FrameWidth"/> or
    /// <see cref="Mp4Settings.ShapeWidth"/>), but without the 3:1 padding, which is for video sites. Without them it is
    /// the terminal at its own size.
    /// </summary>
    internal static RasterLayout CreateLayout(ResolvedRenderSettings render, int cols, int rows, Mp4Settings frame = default) =>
        Mp4Render.CreateLayout(render, cols, rows, frame with { LimitAspect = false }, png: true);

    /// <summary>
    /// The PNG's size: <c>--size WxH</c>, or the drawn frame. A frame larger than <c>--size WxH</c> is scaled down to
    /// it (<see cref="ScaleDown"/>).
    /// </summary>
    internal static (int Width, int Height) OutputSize(RasterLayout layout, Mp4Settings frame) =>
        frame.FrameWidth > 0 ? (frame.FrameWidth, frame.FrameHeight) : (layout.Width, layout.Height);

    /// <summary>
    /// Renders the screen shown at <paramref name="at"/> seconds (<see cref="double.PositiveInfinity"/> for the final
    /// screen) and writes it to <paramref name="outputPath"/>. The file is written only after the image is encoded,
    /// so a failure leaves none behind. Every font file it loaded is released when it returns or throws, as for mp4.
    /// </summary>
    /// <param name="ffmpegPath">ffmpeg, which decodes a background image. Needed only when the background is an image.</param>
    /// <param name="frame"><c>--size</c>, as <see cref="CreateLayout"/> takes it.</param>
    /// <param name="hideCursor">Whether the PNG leaves the cursor out, as a still SVG at a step's id does.</param>
    internal static PngResult WritePng(
        IReadOnlyList<CastEvent> events,
        int width,
        int height,
        ResolvedRenderSettings render,
        double at,
        string outputPath,
        string? fontFile = null,
        string? ffmpegPath = null,
        Mp4Settings frame = default,
        bool hideCursor = false)
    {
        try
        {
            var (png, result) = Render(events, width, height, render, at, fontFile, ffmpegPath, frame, hideCursor);
            File.WriteAllBytes(outputPath, png);
            return result;
        }
        finally
        {
            LoadedFace.ReleaseAll();
        }
    }

    /// <summary>The encoded PNG and its line for the log. The caller releases the fonts.</summary>
    internal static (byte[] Png, PngResult Result) Render(
        IReadOnlyList<CastEvent> events,
        int width,
        int height,
        ResolvedRenderSettings render,
        double at,
        string? fontFile = null,
        string? ffmpegPath = null,
        Mp4Settings frame = default,
        bool hideCursor = false)
    {
        var theme = TerminalTheme.FromResolved(render.Theme);
        // The canvas and the screen a still SVG shows on it, from as few replays as it takes (ResolveStill).
        var canvas = TerminalReplay.ResolveStill(events, width, height, render.Crop, render.Fit, theme, at, out var still, hideCursor);
        var layout = CreateLayout(render, canvas.Width, canvas.Height, frame);
        var glyphs = GlyphSource.Create(render.FontFamily, fontFile, layout);
        var desktop = render.Background is { } background
            ? DesktopRaster.Render(layout, background, (frameWidth, frameHeight) => Ffmpeg.DecodeImage(
                ffmpegPath ?? throw new InvalidOperationException("a background image needs ffmpeg to decode it"), background.ImagePath!, frameWidth, frameHeight))
            : null;
        var titleGlyphs = layout.Window != WindowStyle.None && !string.IsNullOrEmpty(render.WindowTitle)
            ? Mp4FrameRenderer.CreateTitleGlyphs(layout, render.FontFamily, fontFile)
            : null;
        var raster = new FrameRasterizer(layout, theme, glyphs, desktop, titleGlyphs, render.WindowTitle, render.WindowOpacity, render.WindowBlur);

        // Before the first screen the terminal is empty, without a cursor.
        var view = still ?? new ScreenBuffer(canvas.Width, canvas.Height, theme) { CursorVisible = false };
        raster.Draw(view);

        var (outputWidth, outputHeight) = OutputSize(layout, frame);
        var pixels = outputWidth == layout.Width && outputHeight == layout.Height
            ? raster.Pixels
            : ScaleDown(raster.Pixels, layout.Width, layout.Height, outputWidth, outputHeight);
        var png = PngEncoder.Encode(pixels, outputWidth, outputHeight, out var colors);
        return (png, new PngResult(outputWidth, outputHeight, colors, png.Length, glyphs.Primary));
    }

    /// <summary>
    /// RGB24 <paramref name="rgb"/> scaled down to <paramref name="width"/> × <paramref name="height"/> by area: each
    /// pixel is the mean of the pixels it covers, and a pixel it covers in part counts for that part. Only a terminal that
    /// does not fit its <c>--size WxH</c> at its own font size is scaled, as an mp4's encoder scales it. ffmpeg's lanczos
    /// would need ffmpeg for every such PNG, and scaling down by area keeps text as sharp as it can be.
    /// </summary>
    internal static byte[] ScaleDown(ReadOnlySpan<byte> rgb, int sourceWidth, int sourceHeight, int width, int height)
    {
        var columns = AreaShares(sourceWidth, width);
        var rows = AreaShares(sourceHeight, height);
        // Across first: each source row becomes a row of the output's width.
        var across = new float[sourceHeight * width * 3];
        for (var y = 0; y < sourceHeight; y++)
        {
            var line = rgb.Slice(y * sourceWidth * 3, sourceWidth * 3);
            var target = across.AsSpan(y * width * 3, width * 3);
            for (var x = 0; x < width; x++)
            {
                float r = 0, g = 0, b = 0;
                foreach (var (index, share) in columns[x])
                {
                    r += line[index * 3] * share;
                    g += line[index * 3 + 1] * share;
                    b += line[index * 3 + 2] * share;
                }

                target[x * 3] = r;
                target[x * 3 + 1] = g;
                target[x * 3 + 2] = b;
            }
        }

        var output = new byte[width * height * 3];
        var stride = width * 3;
        for (var y = 0; y < height; y++)
        {
            var target = output.AsSpan(y * stride, stride);
            for (var i = 0; i < stride; i++)
            {
                float sum = 0;
                foreach (var (index, share) in rows[y])
                    sum += across[index * stride + i] * share;
                target[i] = (byte)Math.Clamp((int)(sum + 0.5f), 0, 255);
            }
        }

        return output;
    }

    // For each of the `target` pixels, the source pixels it covers and the share of each in it, which add up to 1.
    private static (int Index, float Share)[][] AreaShares(int source, int target)
    {
        var shares = new (int, float)[target][];
        for (var t = 0; t < target; t++)
        {
            var start = (double)t * source / target;
            var end = (double)(t + 1) * source / target;
            var first = (int)start;
            var last = Math.Min(source - 1, (int)Math.Ceiling(end) - 1);
            var covered = new (int, float)[last - first + 1];
            for (var s = first; s <= last; s++)
                covered[s - first] = (s, (float)((Math.Min(end, s + 1) - Math.Max(start, s)) * target / source));
            shares[t] = covered;
        }

        return shares;
    }
}

/// <summary>
/// Writes RGB24 pixels as a PNG. A terminal screen has few colors: text in a handful of theme colors, with the shades
/// that antialiasing adds. An image of 256 colors or fewer gets a palette, which is about a third of the size of RGB;
/// others are RGB, with the filter chosen per row. zlib comes from .NET.
/// </summary>
internal static class PngEncoder
{
    private const int MaxPaletteColors = 256;
    private static readonly uint[] CrcTable = BuildCrcTable();

    /// <param name="colors">The number of colors in the image, or 0 when it has more than 256.</param>
    internal static byte[] Encode(ReadOnlySpan<byte> rgb, int width, int height, out int colors)
    {
        if (width <= 0 || height <= 0 || rgb.Length != (long)width * height * 3)
            throw new ArgumentException($"expected {width}x{height} RGB24 pixels, got {rgb.Length} bytes");

        using var output = new MemoryStream();
        output.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]);

        var palette = TryIndex(rgb, out var indices);
        colors = palette?.Count ?? 0;
        var bitDepth = palette is null ? 8 : palette.Count switch { <= 2 => 1, <= 4 => 2, <= 16 => 4, _ => 8 };

        Span<byte> header = stackalloc byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], height);
        header[8] = (byte)bitDepth;
        header[9] = palette is null ? (byte)2 : (byte)3; // RGB, or palette indices
        // header[10..13]: deflate, adaptive filtering, no interlace
        WriteChunk(output, "IHDR"u8, header);

        if (palette is not null)
        {
            var entries = new byte[palette.Count * 3];
            for (var i = 0; i < palette.Count; i++)
            {
                entries[i * 3] = (byte)(palette[i] >> 16);
                entries[i * 3 + 1] = (byte)(palette[i] >> 8);
                entries[i * 3 + 2] = (byte)palette[i];
            }

            WriteChunk(output, "PLTE"u8, entries);
        }

        using (var data = new MemoryStream())
        {
            using (var zlib = new ZLibStream(data, CompressionLevel.SmallestSize, leaveOpen: true))
            {
                if (palette is null)
                    WriteFilteredRgbRows(zlib, rgb, width, height);
                else
                    WritePackedRows(zlib, indices!, width, height, bitDepth);
            }

            WriteChunk(output, "IDAT"u8, data.GetBuffer().AsSpan(0, (int)data.Length));
        }

        WriteChunk(output, "IEND"u8, []);
        return output.ToArray();
    }

    /// <summary>
    /// Each pixel's index in the palette, in the order colors first appear, or null when there are more than 256
    /// colors. The order makes the output the same for the same pixels.
    /// </summary>
    private static List<int>? TryIndex(ReadOnlySpan<byte> rgb, out byte[]? indices)
    {
        var palette = new List<int>();
        var lookup = new Dictionary<int, byte>();
        indices = new byte[rgb.Length / 3];
        var last = -1;
        byte lastIndex = 0;
        for (int i = 0, p = 0; i < rgb.Length; i += 3, p++)
        {
            var color = (rgb[i] << 16) | (rgb[i + 1] << 8) | rgb[i + 2];
            if (color != last)
            {
                if (!lookup.TryGetValue(color, out lastIndex))
                {
                    if (palette.Count == MaxPaletteColors)
                    {
                        indices = null;
                        return null;
                    }

                    lastIndex = (byte)palette.Count;
                    lookup.Add(color, lastIndex);
                    palette.Add(color);
                }

                last = color;
            }

            indices[p] = lastIndex;
        }

        return palette;
    }

    /// <summary>Palette rows packed at <paramref name="bitDepth"/>, without filters, as the PNG specification advises for palette images.</summary>
    private static void WritePackedRows(Stream zlib, byte[] indices, int width, int height, int bitDepth)
    {
        var row = new byte[1 + (width * bitDepth + 7) / 8];
        var perByte = 8 / bitDepth;
        for (var y = 0; y < height; y++)
        {
            Array.Clear(row);
            var source = indices.AsSpan(y * width, width);
            for (var x = 0; x < width; x++)
            {
                var shift = 8 - bitDepth * (x % perByte + 1);
                row[1 + x / perByte] |= (byte)(source[x] << shift);
            }

            zlib.Write(row);
        }
    }

    /// <summary>
    /// RGB rows, each with the filter whose output has the smallest sum of absolute values: the usual heuristic, which
    /// suits flat backgrounds and runs of text.
    /// </summary>
    private static void WriteFilteredRgbRows(Stream zlib, ReadOnlySpan<byte> rgb, int width, int height)
    {
        const int Bpp = 3;
        var stride = width * Bpp;
        var candidates = new byte[5][];
        for (var f = 0; f < candidates.Length; f++)
            candidates[f] = new byte[1 + stride];

        var zeros = new byte[stride];
        for (var y = 0; y < height; y++)
        {
            var row = rgb.Slice(y * stride, stride);
            ReadOnlySpan<byte> up = y == 0 ? zeros : rgb.Slice((y - 1) * stride, stride);
            var best = 0;
            var bestSum = long.MaxValue;
            for (var filter = 0; filter < candidates.Length; filter++)
            {
                var output = candidates[filter];
                output[0] = (byte)filter;
                var sum = FilterRow(filter, row, up, output.AsSpan(1));
                if (sum < bestSum)
                {
                    bestSum = sum;
                    best = filter;
                }
            }

            zlib.Write(candidates[best]);
        }
    }

    /// <summary>
    /// Writes <paramref name="row"/> through one filter and returns the sum of the absolute values it wrote. A loop for
    /// each filter, with the first pixel, which has nothing to its left, apart: choosing the filter inside the loop
    /// for each byte took about as long as compressing the rows.
    /// </summary>
    internal static long FilterRow(int filter, ReadOnlySpan<byte> row, ReadOnlySpan<byte> up, Span<byte> output)
    {
        const int Bpp = 3;
        output = output[..row.Length];
        up = up[..row.Length];
        long sum = 0;
        switch (filter)
        {
            case 0:
                for (var i = 0; i < row.Length; i++)
                    sum += Store(output, i, row[i]);
                break;
            case 1:
                for (var i = 0; i < Bpp; i++)
                    sum += Store(output, i, row[i]);
                for (var i = Bpp; i < row.Length; i++)
                    sum += Store(output, i, row[i] - row[i - Bpp]);
                break;
            case 2:
                for (var i = 0; i < row.Length; i++)
                    sum += Store(output, i, row[i] - up[i]);
                break;
            case 3:
                for (var i = 0; i < Bpp; i++)
                    sum += Store(output, i, row[i] - (up[i] >> 1));
                for (var i = Bpp; i < row.Length; i++)
                    sum += Store(output, i, row[i] - ((row[i - Bpp] + up[i]) >> 1));
                break;
            default:
                // With nothing to the left, Paeth predicts the byte above.
                for (var i = 0; i < Bpp; i++)
                    sum += Store(output, i, row[i] - up[i]);
                for (var i = Bpp; i < row.Length; i++)
                    sum += Store(output, i, row[i] - Paeth(row[i - Bpp], up[i], up[i - Bpp]));
                break;
        }

        return sum;
    }

    private static int Store(Span<byte> output, int index, int difference)
    {
        var value = (byte)difference;
        output[index] = value;
        return value < 128 ? value : 256 - value;
    }

    internal static int Paeth(int left, int above, int upperLeft)
    {
        var estimate = left + above - upperLeft;
        var toLeft = Math.Abs(estimate - left);
        var toAbove = Math.Abs(estimate - above);
        var toUpperLeft = Math.Abs(estimate - upperLeft);
        if (toLeft <= toAbove && toLeft <= toUpperLeft)
            return left;
        return toAbove <= toUpperLeft ? above : upperLeft;
    }

    private static void WriteChunk(Stream output, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        output.Write(number);
        output.Write(type);
        output.Write(data);
        var crc = UpdateCrc(UpdateCrc(0xFFFFFFFFu, type), data) ^ 0xFFFFFFFFu;
        BinaryPrimitives.WriteUInt32BigEndian(number, crc);
        output.Write(number);
    }

    internal static uint Crc32(ReadOnlySpan<byte> data) => UpdateCrc(0xFFFFFFFFu, data) ^ 0xFFFFFFFFu;

    private static uint UpdateCrc(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (var b in data)
            crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return crc;
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++)
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            table[n] = c;
        }

        return table;
    }
}

/// <summary>
/// Reads the PNG images of color emoji fonts (CBDT and sbix) into RGBA: every color type and bit depth, without
/// interlacing. It checks no CRC, since a font's image is read only to draw it, and a damaged one throws
/// <see cref="InvalidDataException"/>, after which the glyph is drawn as if it had no color.
/// </summary>
internal static class PngDecoder
{
    private const int MaxSide = 1024;
    // Even a 16-bit RGBA image at MaxSide needs only about 8 MiB of decoded scanlines. Cap the separate IDAT copy.
    private const int MaxCompressedBytes = 16 * 1024 * 1024;

    /// <summary>The width and height in the IHDR chunk, without decoding the image.</summary>
    internal static bool TryReadSize(ReadOnlySpan<byte> png, out int width, out int height)
    {
        width = height = 0;
        if (png.Length < 24 || !png[..8].SequenceEqual(Signature) || !png.Slice(12, 4).SequenceEqual("IHDR"u8))
            return false;

        width = BinaryPrimitives.ReadInt32BigEndian(png[16..]);
        height = BinaryPrimitives.ReadInt32BigEndian(png[20..]);
        return width is > 0 and <= MaxSide && height is > 0 and <= MaxSide;
    }

    /// <summary>RGBA, 4 bytes per pixel with straight alpha, or null when the data is not a PNG this reads.</summary>
    internal static byte[]? Decode(ReadOnlySpan<byte> png, out int width, out int height)
    {
        if (!TryReadSize(png, out width, out height) || png.Length < 33)
            return null;

        int depth = png[24], type = png[25];
        if (png[26] != 0 || png[27] != 0 || png[28] != 0)
            return null; // another compression, filter method, or interlacing

        var channels = type switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, 6 => 4, _ => 0 };
        var valid = type switch
        {
            0 => depth is 1 or 2 or 4 or 8 or 16,
            3 => depth is 1 or 2 or 4 or 8,
            _ => depth is 8 or 16,
        };
        if (channels == 0 || !valid)
            return null;

        ReadOnlySpan<byte> palette = default, transparency = default;
        using var compressed = new MemoryStream();
        for (var at = 8; at + 12 <= png.Length;)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(png[at..]);
            if (length < 0 || at + 12L + length > png.Length)
                return null;

            var chunk = png.Slice(at + 4, 4);
            var data = png.Slice(at + 8, length);
            if (chunk.SequenceEqual("PLTE"u8))
                palette = data;
            else if (chunk.SequenceEqual("tRNS"u8))
                transparency = data;
            else if (chunk.SequenceEqual("IDAT"u8))
            {
                if (data.Length > MaxCompressedBytes - compressed.Length)
                    return null;
                compressed.Write(data);
            }
            else if (chunk.SequenceEqual("IEND"u8))
                break;
            at += 12 + length;
        }

        if (type == 3 && palette.Length < 3)
            return null;

        var bitsPerPixel = channels * depth;
        var stride = (width * bitsPerPixel + 7) / 8;
        var step = Math.Max(1, bitsPerPixel / 8); // the byte to the left that a filter predicts from
        var rows = new byte[height * (stride + 1)];
        compressed.Position = 0;
        using (var zlib = new ZLibStream(compressed, CompressionMode.Decompress))
            zlib.ReadExactly(rows);

        // The tRNS color of an RGB image as its samples are stored: 16-bit values, or their low bytes for 8-bit samples.
        byte[]? key = type != 2 || transparency.Length < 6 ? null
            : depth == 16 ? transparency[..6].ToArray()
            : [transparency[1], transparency[3], transparency[5]];
        var rgba = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            var row = rows.AsSpan(y * (stride + 1) + 1, stride);
            var up = y == 0 ? default : rows.AsSpan((y - 1) * (stride + 1) + 1, stride);
            Unfilter(rows[y * (stride + 1)], row, up, step);
            for (var x = 0; x < width; x++)
            {
                var pixel = rgba.AsSpan((y * width + x) * 4, 4);
                switch (type)
                {
                    case 0:
                        {
                            var gray = Sample(row, x, depth);
                            pixel[0] = pixel[1] = pixel[2] = Scale(gray, depth);
                            pixel[3] = transparency.Length >= 2 && gray == BinaryPrimitives.ReadUInt16BigEndian(transparency) ? (byte)0 : (byte)255;
                            break;
                        }

                    case 3:
                        {
                            var index = Sample(row, x, depth);
                            if (index * 3 + 3 > palette.Length)
                                throw new InvalidDataException("palette index out of range");
                            palette.Slice(index * 3, 3).CopyTo(pixel);
                            pixel[3] = index < transparency.Length ? transparency[index] : (byte)255;
                            break;
                        }

                    default:
                        {
                            // Gray with alpha, RGB, or RGBA at 8 or 16 bits: the high byte of a 16-bit sample.
                            var size = depth / 8;
                            var source = row.Slice(x * channels * size, channels * size);
                            if (type == 4)
                            {
                                pixel[0] = pixel[1] = pixel[2] = source[0];
                                pixel[3] = source[size];
                            }
                            else
                            {
                                pixel[0] = source[0];
                                pixel[1] = source[size];
                                pixel[2] = source[2 * size];
                                pixel[3] = type == 6 ? source[3 * size] : key is not null && source.SequenceEqual(key) ? (byte)0 : (byte)255;
                            }

                            break;
                        }
                }
            }
        }

        return rgba;
    }

    private static ReadOnlySpan<byte> Signature => [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    private static void Unfilter(byte filter, Span<byte> row, ReadOnlySpan<byte> up, int step)
    {
        for (var i = 0; i < row.Length; i++)
        {
            int left = i >= step ? row[i - step] : 0;
            int above = up.IsEmpty ? 0 : up[i];
            int upperLeft = i >= step && !up.IsEmpty ? up[i - step] : 0;
            var predicted = filter switch
            {
                0 => 0,
                1 => left,
                2 => above,
                3 => (left + above) / 2,
                4 => PngEncoder.Paeth(left, above, upperLeft),
                _ => throw new InvalidDataException($"unknown PNG filter {filter}"),
            };
            row[i] = (byte)(row[i] + predicted);
        }
    }

    // The sample of pixel x in a row of 1, 2, 4, 8, or 16-bit samples of one channel.
    private static int Sample(ReadOnlySpan<byte> row, int x, int depth) => depth switch
    {
        16 => BinaryPrimitives.ReadUInt16BigEndian(row[(x * 2)..]),
        8 => row[x],
        _ => (row[x * depth / 8] >> (8 - depth - x * depth % 8)) & ((1 << depth) - 1),
    };

    private static byte Scale(int sample, int depth) => depth switch
    {
        16 => (byte)(sample >> 8),
        8 => (byte)sample,
        _ => (byte)(sample * 255 / ((1 << depth) - 1)),
    };
}
