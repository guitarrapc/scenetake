using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Scenetake.TestSupport;

namespace Scenetake.Tests;

// Color emoji in raster output (mp4, GIF, PNG). Small fonts built here, one for each color format, check every path on
// every OS: COLR version 0 and 1 (Windows), CBDT (Linux), sbix (macOS), and ligatures in GSUB and in morx (macOS).
// macOS CI also requires Apple Color Emoji so a font discovery regression cannot turn the installed-font check into a
// skip.

public sealed class ColorEmojiTests
{
    [Test]
    public async Task PresentationFollowsUnicode() => await Assert.That(ColorEmojiCases.PresentationFollowsUnicode()).IsTrue();

    [Test]
    public async Task PngDecoderReadsEveryColorTypeAndFilter() => await Assert.That(ColorEmojiCases.PngDecoderReadsEveryColorTypeAndFilter()).IsTrue();

    [Test]
    public async Task PngDecoderRefusesWhatItCannotRead() => await Assert.That(ColorEmojiCases.PngDecoderRefusesWhatItCannotRead()).IsTrue();

    [Test]
    public async Task ColrLayersHaveTheirColors() => await Assert.That(Skipping.Run(ColorEmojiCases.ColrLayersHaveTheirColors)).IsTrue();

    [Test]
    public async Task ColrPaintsGradientsTransformsAndComposites() => await Assert.That(Skipping.Run(ColorEmojiCases.ColrPaintsGradientsTransformsAndComposites)).IsTrue();

    [Test]
    public async Task ColrRadialSweepAndRotate() => await Assert.That(Skipping.Run(ColorEmojiCases.ColrRadialSweepAndRotate)).IsTrue();

    [Test]
    public async Task ColrGradientsPadRepeatAndReflect() => await Assert.That(Skipping.Run(ColorEmojiCases.ColrGradientsPadRepeatAndReflect)).IsTrue();

    [Test]
    public async Task ColrGradientAtCoincidentStops() => await Assert.That(ColorEmojiCases.ColrGradientAtCoincidentStops()).IsTrue();

    [Test]
    public async Task ColrClipBoxBoundsAFillOutsideAnyGlyph() => await Assert.That(Skipping.Run(ColorEmojiCases.ColrClipBoxBoundsAFillOutsideAnyGlyph)).IsTrue();

    [Test]
    public async Task MalformedColrFallsBackToTheOutline() => await Assert.That(Skipping.Run(ColorEmojiCases.MalformedColrFallsBackToTheOutline)).IsTrue();

    [Test]
    public async Task CbdtImagesInEveryIndexFormat() => await Assert.That(ColorEmojiCases.CbdtImagesInEveryIndexFormat()).IsTrue();

    [Test]
    public async Task CbdtUsesAStrikeThatContainsTheGlyph() => await Assert.That(ColorEmojiCases.CbdtUsesAStrikeThatContainsTheGlyph()).IsTrue();

    [Test]
    public async Task SbixImageSitsAtItsOriginInTheNearestStrike() => await Assert.That(ColorEmojiCases.SbixImageSitsAtItsOriginInTheNearestStrike()).IsTrue();

    [Test]
    public async Task SbixOriginIncludesTheOutlineBounds() => await Assert.That(ColorEmojiCases.SbixOriginIncludesTheOutlineBounds()).IsTrue();

    [Test]
    public async Task FaceOfOnlyImagesLoadsWithoutOutlines() => await Assert.That(ColorEmojiCases.FaceOfOnlyImagesLoadsWithoutOutlines()).IsTrue();

    [Test]
    public async Task KeycapLigatureIsDrawn() => await Assert.That(Skipping.Run(ColorEmojiCases.KeycapLigatureIsDrawn)).IsTrue();

    [Test]
    public async Task MorxLookupsInEveryFormat() => await Assert.That(ColorEmojiCases.MorxLookupsInEveryFormat()).IsTrue();

    [Test]
    public async Task MorxLigatureJoinsAndDeletesItsComponents() => await Assert.That(ColorEmojiCases.MorxLigatureJoinsAndDeletesItsComponents()).IsTrue();

    [Test]
    public async Task MorxContextualReplacesTheMarkAndTheCurrentGlyph() => await Assert.That(ColorEmojiCases.MorxContextualReplacesTheMarkAndTheCurrentGlyph()).IsTrue();

    [Test]
    public async Task MorxRunsTheDefaultHorizontalSubtables() => await Assert.That(ColorEmojiCases.MorxRunsTheDefaultHorizontalSubtables()).IsTrue();

    [Test]
    public async Task EmojiComesFromTheFirstColorFont() => await Assert.That(Skipping.Run(ColorEmojiCases.EmojiComesFromTheFirstColorFont)).IsTrue();

    [Test]
    public async Task FontsOfOnlyImagesDrawNoText() => await Assert.That(ColorEmojiCases.FontsOfOnlyImagesDrawNoText()).IsTrue();

    [Test]
    public async Task FontWithoutColorDrawsOutlines() => await Assert.That(Skipping.Run(ColorEmojiCases.FontWithoutColorDrawsOutlines)).IsTrue();

    [Test]
    public async Task FrameShowsTheEmojiInItsOwnColors() => await Assert.That(Skipping.Run(ColorEmojiCases.FrameShowsTheEmojiInItsOwnColors)).IsTrue();

    [Test]
    public async Task InstalledEmojiFontDrawsInColor() => await Assert.That(Skipping.Run(ColorEmojiCases.InstalledEmojiFontDrawsInColor)).IsTrue();
}

internal static class ColorEmojiCases
{
    // At 50 pixels a font unit is 1/20 pixel (1000 units per em). A cell is 31 pixels wide, so an emoji's 50 pixel
    // advance is centered in its two cells from pixel 6.
    private const int FontSize = 50;
    private const double Scale = FontSize / 1000.0;
    private const int Pen = 6;

    private static readonly (byte R, byte G, byte B, byte A)[] Palette =
        [(255, 0, 0, 255), (0, 0, 255, 255), (0, 255, 0, 255), (255, 255, 0, 255), (0, 0, 0, 255), (255, 255, 255, 255)];

    private const int Red = 0, Blue = 1, Green = 2, Yellow = 3, Black = 4, White = 5;

    // Glyphs of the outline fonts: shapes for layers, then the glyphs that characters map to, each a square.
    private const int Square = 1, Small = 2, Corner = 3, Bar = 4, EmojiA = 5, EmojiB = 6, EmojiC = 7, Heart = 8, One = 9, Selector = 10, Keycap = 11, KeycapLigature = 12, Smile = 13,
        EmojiD = 14, Loop = 15, BadOffset = 16, EmojiG = 17;

    // The coverage of a morx subtable for horizontal text only, which most have.
    private const uint Horizontal = 0;

    internal static bool PresentationFollowsUnicode()
    {
        static Presentation Of(string text) => EmojiPresentation.Of(text, Rune.GetRuneAt(text, 0));
        return Of("\U0001F600") == Presentation.Emoji
            && Of("❤") == Presentation.Default
            && Of("❤\uFE0F") == Presentation.Emoji
            && Of("\U0001F600\uFE0E") == Presentation.Text
            && Of("1\uFE0F\u20E3") == Presentation.Emoji
            && Of("a") == Presentation.Default
            // The first and last code point of a range, and one past each end.
            && EmojiPresentation.IsEmojiByDefault(0x231A) && EmojiPresentation.IsEmojiByDefault(0x231B)
            && !EmojiPresentation.IsEmojiByDefault(0x2319) && !EmojiPresentation.IsEmojiByDefault(0x231C)
            && EmojiPresentation.IsEmojiByDefault(0x1FAF8) && !EmojiPresentation.IsEmojiByDefault(0x1FAF9)
            && EmojiPresentation.IsEmojiByDefault(0x1F004) && !EmojiPresentation.IsEmojiByDefault(0x1F005)
            && EmojiPresentation.IsEmojiByDefault(0x26A1) && !EmojiPresentation.IsEmojiByDefault(0x2702);
    }

    internal static bool PngDecoderReadsEveryColorTypeAndFilter()
    {
        var ok = true;
        // RGBA through each of the five filters, with pixels that differ in every channel.
        var rgba = new byte[7 * 5 * 4];
        for (var i = 0; i < rgba.Length; i++)
            rgba[i] = (byte)(i * 37 + i / 4 * 11);
        for (var filter = 0; filter <= 4; filter++)
            ok &= Same(PngDecoder.Decode(TestPng.Write(7, 5, colorType: 6, depth: 8, Filtered(rgba, 7 * 4, 5, 4, filter)), out _, out _), rgba, $"RGBA filter {filter}");

        // The encoder's own palette and RGB images.
        foreach (var colors in new[] { 2, 300 })
        {
            var rgb = new byte[20 * 20 * 3];
            for (var i = 0; i < 400; i++)
                (rgb[i * 3], rgb[i * 3 + 1], rgb[i * 3 + 2]) = ((byte)(i % colors), (byte)(i % colors >> 1), 9);
            var expected = new byte[400 * 4];
            for (var i = 0; i < 400; i++)
                (expected[i * 4], expected[i * 4 + 1], expected[i * 4 + 2], expected[i * 4 + 3]) = (rgb[i * 3], rgb[i * 3 + 1], rgb[i * 3 + 2], 255);
            ok &= Same(PngDecoder.Decode(PngEncoder.Encode(rgb, 20, 20, out _), out _, out _), expected, $"encoder {colors} colors");
        }

        // Gray at 1 bit: 0b10110000 is white, black, white, white for a row of four.
        ok &= Same(PngDecoder.Decode(TestPng.Write(4, 1, 0, 1, Rows([0b1011_0000], 1)), out _, out _),
            [255, 255, 255, 255, 0, 0, 0, 255, 255, 255, 255, 255, 255, 255, 255, 255], "gray 1-bit");
        // Gray at 16 bits with a transparent key: the high byte is the value, and the key sample is transparent.
        ok &= Same(PngDecoder.Decode(TestPng.Write(2, 1, 0, 16, Rows([0x12, 0x34, 0xAB, 0xCD], 1), trns: [0x12, 0x34]), out _, out _),
            [0x12, 0x12, 0x12, 0, 0xAB, 0xAB, 0xAB, 255], "gray 16-bit with key");
        // Gray with alpha.
        ok &= Same(PngDecoder.Decode(TestPng.Write(2, 1, 4, 8, Rows([10, 20, 30, 40], 1)), out _, out _),
            [10, 10, 10, 20, 30, 30, 30, 40], "gray with alpha");
        // A palette at 2 bits with tRNS: indices 2, 1, 0, 1.
        ok &= Same(PngDecoder.Decode(TestPng.Write(4, 1, 3, 2, Rows([0b10_01_00_01], 1), plte: [1, 2, 3, 4, 5, 6, 7, 8, 9], trns: [0, 128]), out _, out _),
            [7, 8, 9, 255, 4, 5, 6, 128, 1, 2, 3, 0, 4, 5, 6, 128], "palette 2-bit");
        // RGB at 16 bits with a transparent key color.
        ok &= Same(PngDecoder.Decode(TestPng.Write(2, 1, 2, 16, Rows([1, 2, 3, 4, 5, 6, 9, 9, 9, 9, 9, 9], 1), trns: [1, 2, 3, 4, 5, 6]), out _, out _),
            [1, 3, 5, 0, 9, 9, 9, 255], "RGB 16-bit with key");
        // RGB at 8 bits with a key color, stored in the low bytes of tRNS.
        ok &= Same(PngDecoder.Decode(TestPng.Write(2, 1, 2, 8, Rows([1, 2, 3, 7, 7, 7], 1), trns: [0, 1, 0, 2, 0, 3]), out _, out _),
            [1, 2, 3, 0, 7, 7, 7, 255], "RGB 8-bit with key");
        return ok;
    }

    internal static bool PngDecoderRefusesWhatItCannotRead()
    {
        var pixels = Rows([1, 2, 3, 255], 1);
        var good = TestPng.Write(1, 1, 6, 8, pixels);
        var interlaced = (byte[])good.Clone();
        interlaced[28] = 1;
        var badFilter = TestPng.Write(1, 1, 6, 8, [5, 1, 2, 3, 255]);
        var noise = new byte[32 * 32 * 4];
        new Random(7).NextBytes(noise);
        var truncated = TestPng.Write(32, 32, 6, 8, Rows(noise, 32), truncateData: 200);
        var huge = (byte[])good.Clone();
        BinaryPrimitives.WriteInt32BigEndian(huge.AsSpan(16), 100_000);

        static bool Throws(byte[] png)
        {
            try
            {
                PngDecoder.Decode(png, out _, out _);
                return false;
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException)
            {
                return true;
            }
        }

        return PngDecoder.Decode(good, out var width, out var height) is { Length: 4 } && (width, height) == (1, 1)
            && PngDecoder.Decode(interlaced, out _, out _) is null
            && PngDecoder.Decode(huge, out _, out _) is null
            && PngDecoder.Decode([1, 2, 3], out _, out _) is null
            && Throws(badFilter)
            && Throws(truncated);
    }

    internal static bool ColrLayersHaveTheirColors()
    {
        // Version 0: a red square, and a blue square over its middle. A second glyph has a layer in the text color.
        var font = StandardFont("Test Colr Zero");
        font.Tables["COLR"] = ColrV0((EmojiA, [(Square, Red), (Small, Blue)]), (EmojiB, [(Square, Red), (Small, 0xFFFF)]));
        font.Tables["CPAL"] = Cpal();
        return WithGlyphs(font, glyphs =>
        {
            glyphs.TextColor = (10, 200, 30);
            var glyph = glyphs.Get("\U0001F600", false, false, 2);
            var text = glyphs.Get("\U0001F601", false, false, 2);
            return Check(glyph.Color is not null, "a color glyph")
                && Near(At(glyph, 500, 400), Palette[Blue], "the blue layer on top")
                && Near(At(glyph, 100, 100), Palette[Red], "the red layer below")
                && Check(At(glyph, 1100, 400).A == 0, "nothing past the square")
                && Near(At(text, 500, 400), (10, 200, 30, 255), "palette entry 0xFFFF in the text color");
        });
    }

    internal static bool ColrPaintsGradientsTransformsAndComposites()
    {
        var font = StandardFont("Test Colr One");
        font.Tables["COLR"] = ColrV1(
            [(EmojiA, Paints.Layers(4, 0)), (EmojiD, Paints.ColrGlyph(EmojiA))],
            [
                // A gradient from red at the left edge to blue at the right.
                Paints.Glyph(Square, Paints.Linear(0, 0, 1000, 0, 0, 1000, Paints.ColorLine(0, (0, Red), (1, Blue)))),
                // The small square in green, moved 300 units left.
                Paints.Translate(-300, 0, Paints.Glyph(Small, Paints.Solid(Green))),
                // Yellow, only where the corner square is (SRC_IN).
                Paints.Composite(Paints.Glyph(Square, Paints.Solid(Yellow)), 5, Paints.Glyph(Corner, Paints.Solid(Black))),
                // The corner square in white at half its size, about the origin.
                Paints.Transform(0.5, 0, 0, 0.5, 0, 0, Paints.Glyph(Corner, Paints.Solid(White))),
            ]);
        font.Tables["CPAL"] = Cpal();
        return WithGlyphs(font, glyphs =>
        {
            var glyph = glyphs.Get("\U0001F600", false, false, 2);
            var left = At(glyph, 50, 100);
            var middle = At(glyph, 500, 100);
            var right = At(glyph, 950, 100);
            var viaColrGlyph = glyphs.Get("\U0001F603", false, false, 2);
            return Check(glyph.Color is not null, "a color glyph")
                && Check(left.R > 220 && left.B < 40, $"red at the left, got {left}")
                && Check(right.B > 220 && right.R < 40, $"blue at the right, got {right}")
                && Check(Math.Abs(middle.R - middle.B) < 30 && middle.R > 100, $"between them in the middle, got {middle}")
                && Near(At(glyph, 200, 400), Palette[Green], "the moved square")
                && Check(At(glyph, 500, 450) is var unmoved && unmoved.G < 40, $"no green where the square was, got {unmoved}")
                && Near(At(glyph, 800, 700), Palette[Yellow], "the composite")
                && Near(At(glyph, 400, 350), Palette[White], "the scaled square")
                && Check(viaColrGlyph.Alpha.SequenceEqual(glyph.Alpha) && viaColrGlyph.Color!.SequenceEqual(glyph.Color!), "PaintColrGlyph draws the same glyph");
        });
    }

    internal static bool ColrRadialSweepAndRotate()
    {
        var font = StandardFont("Test Colr Radial");
        font.Tables["COLR"] = ColrV1(
            [(EmojiB, Paints.Layers(4, 0)),
                (EmojiG, Paints.Glyph(Square, Paints.Sweep(500, 400, 0, 1, Paints.ColorLine(0, (0, Red), (1, Blue))))),
                (EmojiA, Paints.Glyph(Square, Paints.Sweep(500, 400, 1, 1, Paints.ColorLine(0, (0, Red), (1, Blue))))),
                (EmojiC, Paints.Glyph(Square, Paints.Sweep(500, 400, 1, 1, Paints.ColorLine(1, (0, Red), (1, Blue)))))],
            [
                // White in the middle to black 400 units out.
                Paints.Glyph(Square, Paints.Radial(500, 400, 0, 500, 400, 400, Paints.ColorLine(0, (0, White), (1, Black)))),
                // A horizontal bar turned 90 degrees about the middle.
                Paints.RotateAround(0.5, 500, 400, Paints.Glyph(Bar, Paints.Solid(Red))),
                // The small square in green at half its size, about the origin: from (200, 150) to (300, 250).
                Paints.Scale(0.5, 0.5, Paints.Glyph(Small, Paints.Solid(Green))),
                // The small square in yellow at half its size, about (200, 600): from (300, 450) to (400, 550).
                Paints.ScaleAround(0.5, 0.5, 200, 600, Paints.Glyph(Small, Paints.Solid(Yellow))),
            ]);
        font.Tables["CPAL"] = Cpal();
        return WithGlyphs(font, glyphs =>
        {
            var radial = glyphs.Get("\U0001F601", false, false, 2);
            var sweep = glyphs.Get("\U0001F606", false, false, 2);
            var pad = glyphs.Get("\U0001F600", false, false, 2);
            var center = At(radial, 450, 400);
            var out300 = At(radial, 800, 400);
            var halfTurn = At(sweep, 500, 750);
            var past = At(sweep, 500, 50);
            return Check(center.R > 200 && center.G > 200, $"white near the middle, got {center}")
                && Check(Math.Abs(out300.G - 64) < 20, $"a quarter white 300 units out, got {out300}")
                && Near(At(radial, 500, 700), Palette[Red], "the turned bar")
                && Check(At(radial, 200, 400).G == At(radial, 200, 400).R, "no bar where it was before turning")
                && Near(At(radial, 250, 200), Palette[Green], "the square scaled about the origin")
                && Near(At(radial, 350, 500), Palette[Yellow], "the square scaled about a point")
                && Check(At(radial, 550, 350) is var small && small.R == small.G && small.G == small.B, $"only the gradient where the small square was, got {small}")
                && Check(At(sweep, 900, 450) is var start && start.R > 200 && start.B < 60, $"red at the start angle, got {start}")
                && Check(Math.Abs(halfTurn.R - halfTurn.B) < 40, $"between them at 90 degrees, got {halfTurn}")
                && Check(past.B > 220, $"the last color past the end angle, got {past}")
                && Near(At(pad, 500, 700), Palette[Red], "before the equal pad angles")
                && Near(At(pad, 500, 100), Palette[Blue], "after the equal pad angles");
        }) && WithFace(font, face => Check(face.Color!.Draw(face, EmojiC, Layout(), 2, (0, 0, 0)) is null,
            "equal repeat angles produce no color fill"));
    }

    internal static bool ColrGradientsPadRepeatAndReflect()
    {
        // Red to blue over the left half: past it the color line pads, repeats, or reflects.
        var font = StandardFont("Test Colr Extend");
        font.Tables["COLR"] = ColrV1(
            [
                (EmojiA, Paints.Glyph(Square, Paints.Linear(0, 0, 500, 0, 0, 1000, Paints.ColorLine(0, (0, Red), (1, Blue))))),
                (EmojiB, Paints.Glyph(Square, Paints.Linear(0, 0, 500, 0, 0, 1000, Paints.ColorLine(1, (0, Red), (1, Blue))))),
                (EmojiC, Paints.Glyph(Square, Paints.Linear(0, 0, 500, 0, 0, 1000, Paints.ColorLine(2, (0, Red), (1, Blue))))),
            ],
            []);
        font.Tables["CPAL"] = Cpal();
        return WithGlyphs(font, glyphs =>
        {
            // About 1.8 lengths of the line from its start: blue when padded, 0.8 of the way when repeated, 0.2 when
            // reflected.
            var pad = At(glyphs.Get("\U0001F600", false, false, 2), 900, 400);
            var repeat = At(glyphs.Get("\U0001F601", false, false, 2), 900, 400);
            var reflect = At(glyphs.Get("\U0001F602", false, false, 2), 900, 400);
            return Check(pad.B > 220 && pad.R < 20, $"pad, got {pad}")
                && Check(repeat.B > 180 && repeat.R is > 20 and < 80, $"repeat, got {repeat}")
                && Check(reflect.R > 180 && reflect.B is > 20 and < 80, $"reflect, got {reflect}");
        });
    }

    internal static bool ColrGradientAtCoincidentStops()
    {
        var font = StandardFont("Test Colr Coincident Stops");
        font.Tables["COLR"] = ColrV1(
            [(EmojiA, Paints.Glyph(Square, Paints.Linear(0, 0, 800, 0, 0, 800, Paints.ColorLine(0, (0, Red), (0.5, Red), (0.5, Blue), (1, Blue))))),
                (EmojiB, Paints.Glyph(Square, Paints.Linear(0, 0, 400, 0, 0, 800, Paints.ColorLine(1, (0, Red), (1, Blue))))),
                (EmojiC, Paints.Glyph(Square, Paints.Linear(0, 0, 800, 0, 0, 800, Paints.ColorLine(1, (0.5, Green)))))],
            []);
        font.Tables["CPAL"] = Cpal();
        return WithFace(font, face =>
        {
            // At 125 px the scale is exactly 1/8. The half-pixel pen puts a pixel center on the stop at 400 font units.
            var layout = RasterLayout.Create(125, 4, 1);
            var glyph = face.Color!.Draw(face, EmojiA, layout, 2, (0, 0, 0));
            var repeated = face.Color.Draw(face, EmojiB, layout, 2, (0, 0, 0));
            var solid = face.Color.Draw(face, EmojiC, layout, 2, (0, 0, 0));
            var stop = layout.CellWidth - 63 + 50;
            return Check(glyph is not null && repeated is not null && solid is not null, "all three gradients are drawn")
                && Near(Pixel(glyph!, stop - 1, -20), Palette[Red], "before the hard stop")
                && Near(Pixel(glyph!, stop, -20), Palette[Blue], "at the hard stop")
                && Near(Pixel(repeated!, stop, -20), Palette[Blue], "at the last stop before repeats")
                && Near(Pixel(repeated!, stop + 50, -20), Palette[Blue], "at the exact end of the next repeat")
                && Near(Pixel(solid!, stop, -20), Palette[Green], "a sole stop fills the gradient");
        });
    }

    internal static bool ColrClipBoxBoundsAFillOutsideAnyGlyph()
    {
        // A variable solid fill with no glyph around it, bounded only by the glyph's clip box: the left half.
        var font = StandardFont("Test Colr Clip");
        font.Tables["COLR"] = ColrV1([(EmojiC, Paints.VarSolid(Green)),
            (EmojiA, Paints.Translate(200, 0, Paints.ColrGlyph(EmojiC)))],
            [], [(EmojiA, EmojiA, 0, 0, 550, 800), (EmojiC, EmojiC, 0, 0, 500, 800)]);
        font.Tables["CPAL"] = Cpal();
        return WithGlyphs(font, glyphs =>
        {
            var glyph = glyphs.Get("\U0001F602", false, false, 2);
            var nested = glyphs.Get("\U0001F600", false, false, 2);
            return Near(At(glyph, 250, 400), Palette[Green], "inside the clip box")
                && Check(At(glyph, 750, 400).A == 0, "outside the clip box")
                && Near(At(nested, 350, 400), Palette[Green], "inside both clip boxes")
                && Check(At(nested, 100, 400).A == 0, "outside the translated clip box")
                && Check(At(nested, 650, 400).A == 0, "outside the parent's clip box");
        });
    }

    internal static bool MalformedColrFallsBackToTheOutline()
    {
        // A glyph that paints itself forever, and one whose paint lies past the end of the table. They are private use
        // characters, which no emoji font of the OS has to draw in their place.
        var font = StandardFont("Test Colr Broken");
        font.Tables["COLR"] = ColrV1([(Loop, Paints.ColrGlyph(Loop)), (BadOffset, [])], [], badOffsetFor: BadOffset);
        font.Tables["CPAL"] = Cpal();
        return WithGlyphs(font, glyphs =>
        {
            var loop = glyphs.Get("\uE000", false, false, 2);
            var bad = glyphs.Get("\uE001", false, false, 2);
            return Check(loop.Color is null && loop.Alpha.Any(a => a == 255), "the looping glyph is its outline")
                && Check(bad.Color is null && bad.Alpha.Any(a => a == 255), "the glyph with a bad offset is its outline");
        });
    }

    internal static bool CbdtImagesInEveryIndexFormat()
    {
        // The image is 100x80 at 100 pixels per em: red above blue, with its left 10 columns transparent. At 50 pixels it
        // is 50x40 from pixel 6, with its bottom on the baseline.
        var png = TestPng.Write(100, 80, 6, 8, Filtered(Image(100, 80), 400, 80, 4, 4));
        var ok = true;
        foreach (var (index, image) in new[] { (1, 17), (3, 17), (4, 18), (2, 19), (5, 19) })
        {
            var font = new FontBuilder { Family = "Test Cbdt", Outlines = false };
            var emoji = font.Glyph();
            font.Cmap[0x1F600] = emoji;
            (font.Tables["CBDT"], font.Tables["CBLC"]) = Cbdt(emoji, png, ppem: 100, (80, 100, 0, 80, 100), index, image);
            ok &= WithFace(font, face =>
            {
                var glyph = face.Color!.Draw(face, face.GlyphIndex(0x1F600), Layout(), 2, (0, 0, 0));
                return Check(glyph is not null, $"index format {index}")
                    && Near(Pixel(glyph!, 31, -30), Palette[Red], $"red above, index format {index}")
                    && Near(Pixel(glyph!, 31, -10), Palette[Blue], $"blue below, index format {index}")
                    && Check(Pixel(glyph!, 8, -30).A == 0, $"the transparent columns, index format {index}")
                    && Check(glyph!.OffsetX >= 6 && glyph.OffsetX <= 12 && glyph.OffsetY == -40 && glyph.OffsetY + glyph.Height == 0, $"placed at {glyph.OffsetX},{glyph.OffsetY} {glyph.Width}x{glyph.Height}");
            });
        }

        return ok;
    }

    internal static bool CbdtUsesAStrikeThatContainsTheGlyph()
    {
        var font = new FontBuilder { Family = "Test Cbdt Sparse Strike", Outlines = false };
        var left = font.Glyph();
        var emoji = font.Glyph();
        var right = font.Glyph();
        font.Cmap[0x1F600] = emoji;
        var large = TestPng.Write(100, 80, 6, 8, Filtered(Image(100, 80), 400, 80, 4, 0));
        var small = TestPng.Write(1, 1, 6, 8, [0, 0, 255, 0, 255]);
        var cbdt = new Bytes().U16(3).U16(0);
        var near = Strike(small, 1, 1, [left, right]);
        var far = Strike(large, 100, 80, [emoji]);
        const int firstIndex = 8 + 2 * 48;
        font.Tables["CBDT"] = cbdt.ToArray();
        font.Tables["CBLC"] = new Bytes().U16(3).U16(0).U32(2)
            .Raw(Size(firstIndex, near.Length, 2, left, right, 50))
            .Raw(Size(firstIndex + near.Length, far.Length, 1, emoji, emoji, 100))
            .Raw(near).Raw(far).ToArray();

        return WithFace(font, face =>
        {
            var glyph = face.Color!.Draw(face, emoji, Layout(), 2, (0, 0, 0));
            return Check(glyph is not null, "the 50 ppem strike has no bitmap for the middle glyph")
                && Near(Pixel(glyph!, 31, -30), Palette[Red], "the 100 ppem strike supplies the bitmap");
        });

        byte[] Strike(byte[] png, int width, int height, int[] glyphs)
        {
            var entries = new Bytes();
            var subtables = new Bytes();
            foreach (var glyph in glyphs)
            {
                entries.U16(glyph).U16(glyph).U32(glyphs.Length * 8 + subtables.Length);
                var start = cbdt.Length;
                cbdt.U8(height).U8(width).U8(0).U8(height).U8(width).U32(png.Length).Raw(png);
                subtables.U16(1).U16(17).U32(start).U32(0).U32(cbdt.Length - start);
            }

            return entries.Raw(subtables.ToArray()).ToArray();
        }

        static byte[] Size(int offset, int length, int subtables, int first, int last, int ppem) =>
            new Bytes().U32(offset).U32(length).U32(subtables).U32(0).Raw(new byte[24])
                .U16(first).U16(last).U8(ppem).U8(ppem).U8(32).U8(1).ToArray();
    }

    internal static bool SbixImageSitsAtItsOriginInTheNearestStrike()
    {
        // The 100 ppem strike has the red and blue image with its bottom 20 strike pixels below the baseline. The 20 ppem
        // strike has a green one. A second glyph is a 'dupe' of the first.
        var font = new FontBuilder { Family = "Test Sbix", Outlines = false };
        var emoji = font.Glyph();
        var copy = font.Glyph();
        font.Cmap[0x1F600] = emoji;
        font.Cmap[0x1F601] = copy;
        var large = TestPng.Write(100, 80, 6, 8, Filtered(Image(100, 80), 400, 80, 4, 2));
        var green = new byte[20 * 16 * 4];
        for (var i = 0; i < 20 * 16; i++)
            (green[i * 4 + 1], green[i * 4 + 3]) = (255, 255);
        var small = TestPng.Write(20, 16, 6, 8, Filtered(green, 80, 16, 4, 0));
        font.Tables["sbix"] = Sbix(3,
            (20, [(emoji, 0, 0, "png ", small)]),
            (100, [(emoji, 0, -20, "png ", large), (copy, 0, 0, "dupe", [0, (byte)emoji])]));
        return WithFace(font, face =>
        {
            var glyph = face.Color!.Draw(face, emoji, Layout(), 2, (0, 0, 0));
            var dupe = face.Color.Draw(face, copy, Layout(), 2, (0, 0, 0));
            var tiny = face.Color.Draw(face, emoji, RasterLayout.Create(16, 4, 1), 2, (0, 0, 0));
            return Check(glyph is not null && dupe is not null && tiny is not null, "drawn")
                && Near(Pixel(glyph!, 31, -25), Palette[Red], "red above")
                && Near(Pixel(glyph!, 31, 5), Palette[Blue], "blue below the baseline")
                && Check(glyph!.OffsetY == -30 && glyph.OffsetY + glyph.Height == 10, $"from {glyph.OffsetY} to {glyph.OffsetY + glyph.Height}")
                && Check(dupe!.Alpha.SequenceEqual(glyph.Alpha) && dupe.Color!.SequenceEqual(glyph.Color!), "the dupe draws the same image")
                && Check(tiny!.Color!.Where((_, i) => i % 3 == 1).Max() == 255 && tiny.Color!.Where((_, i) => i % 3 == 0).Max() == 0, "the 20 ppem strike at 16 pixels");
        });
    }

    internal static bool SbixOriginIncludesTheOutlineBounds()
    {
        var font = new FontBuilder { Family = "Test Sbix With Outline" };
        var emoji = font.Glyph(Rect(200, 200, 800, 800));
        font.Cmap[0x1F600] = emoji;
        var png = TestPng.Write(100, 80, 6, 8, Filtered(Image(100, 80), 400, 80, 4, 0));
        // The nearer strike stores a one-pixel grayscale TIFF. The supported PNG is in the larger strike.
        var tiff = new Bytes().U16(0x4D4D).U16(42).U32(8).U16(9);
        foreach (var (tag, type, value) in new[] { (256, 3, 1), (257, 3, 1), (258, 3, 8), (259, 3, 1), (262, 3, 1),
            (273, 4, 122), (277, 3, 1), (278, 4, 1), (279, 4, 1) })
            tiff.U16(tag).U16(type).U32(1).U32(type == 3 ? value << 16 : value);
        tiff.U32(0).U8(128);
        font.Tables["sbix"] = Sbix(2, (50, [(emoji, 0, 0, "tiff", tiff.ToArray())]), (100, [(emoji, 0, 0, "png ", png)]));
        return WithFace(font, face =>
        {
            var glyph = face.Color!.Draw(face, emoji, Layout(), 2, (0, 0, 0));
            return Check(glyph is not null && glyph.OffsetX == 21 && glyph.OffsetY + glyph.Height == -10,
                $"outline minimum moves the image ten pixels up and right, got x {glyph?.OffsetX}, bottom {glyph?.OffsetY + glyph?.Height}");
        });
    }

    internal static bool FaceOfOnlyImagesLoadsWithoutOutlines()
    {
        var png = TestPng.Write(100, 80, 6, 8, Filtered(Image(100, 80), 400, 80, 4, 0));
        var ok = true;
        foreach (var format4 in new[] { false, true })
        {
            // Format 4 holds only the BMP, so it maps check marks: one through its glyph array, one through its delta.
            var font = new FontBuilder { Family = $"Test Images {format4}", Outlines = false, Format4 = format4 };
            var emoji = font.Glyph();
            var other = font.Glyph();
            font.Cmap[format4 ? 0x2705 : 0x1F600] = emoji;
            font.Cmap[format4 ? 0x2714 : 0x1F680] = other;
            (font.Tables["CBDT"], font.Tables["CBLC"]) = Cbdt(emoji, png, 100, (80, 100, 0, 80, 100), 1, 17);
            var path = font.Write();
            try
            {
                var info = FontCatalog.ReadFaces(path).Single();
                var face = LoadedFace.TryLoad(info);
                var first = format4 ? 0x2705 : 0x1F600;
                var second = format4 ? 0x2714 : 0x1F680;
                ok &= Check(info.Color && info.BitmapOnly, $"catalog flags, format 4 {format4}")
                    && Check(face is { BitmapOnly: true, Font: null, Color: not null }, "loaded without stb_truetype")
                    && Check(face!.GlyphIndex(first) == emoji && face.GlyphIndex(second) == other && face.GlyphIndex(first + 1) == 0, "its own cmap")
                    && Check(Refused(path), "--font-file refuses a font of only images");
            }
            finally
            {
                LoadedFace.ReleaseAll();
                Mp4RenderCases.TryDeleteFile(path);
            }
        }

        return ok;

        static bool Refused(string path)
        {
            try
            {
                GlyphSource.Create("monospace", path, Layout());
                return false;
            }
            catch (FontNotFoundException ex)
            {
                return ex.Message.Contains("no usable outline font", StringComparison.Ordinal);
            }
        }
    }

    internal static bool KeycapLigatureIsDrawn()
    {
        var ok = true;
        foreach (var (extension, withSelector) in new[] { (false, true), (true, true), (false, false) })
        {
            var font = StandardFont($"Test Keycap {extension} {withSelector}");
            font.Tables["COLR"] = ColrV0((KeycapLigature, [(Square, Blue)]));
            font.Tables["CPAL"] = Cpal();
            font.Tables["GSUB"] = GsubLigature(One, withSelector ? [Selector, Keycap] : [Keycap], KeycapLigature, extension);
            ok &= WithGlyphs(font, glyphs =>
            {
                var keycap = glyphs.Get("1\uFE0F\u20E3", false, false, 2);
                return Near(At(keycap, 500, 400), Palette[Blue], $"the keycap, extension {extension}, listed with U+FE0F {withSelector}");
            });
        }

        // A font without GSUB, as Apple Color Emoji, joins through morx: the sequence with U+FE0F, or without it.
        foreach (var withSelector in new[] { true, false })
        {
            var font = StandardFont($"Test Morx Keycap {withSelector}");
            font.Tables["COLR"] = ColrV0((KeycapLigature, [(Square, Blue)]));
            font.Tables["CPAL"] = Cpal();
            font.Tables["morx"] = MorxTable(1, (2, Horizontal, 1, withSelector ? MorxKeycaps(KeycapLigature, Heart) : MorxKeycaps(null, KeycapLigature)));
            ok &= WithGlyphs(font, glyphs => Near(At(glyphs.Get("1\uFE0F\u20E3", false, false, 2), 500, 400), Palette[Blue], $"the morx keycap, listed with U+FE0F {withSelector}"));
        }

        // GSUB comes before morx, as in HarfBuzz: here morx would join the keycap into Heart, which has no color.
        var both = StandardFont("Test GSUB And Morx Keycap");
        both.Tables["COLR"] = ColrV0((KeycapLigature, [(Square, Blue)]));
        both.Tables["CPAL"] = Cpal();
        both.Tables["GSUB"] = GsubLigature(One, [Selector, Keycap], KeycapLigature, false);
        both.Tables["morx"] = MorxTable(1, (2, Horizontal, 1, MorxKeycaps(Heart, Heart)));
        ok &= WithGlyphs(both, glyphs => Near(At(glyphs.Get("1\uFE0F\u20E3", false, false, 2), 500, 400), Palette[Blue], "GSUB before morx"));

        // A morx table cut short joins nothing. The face is read alone: through the fallback chain, an installed emoji
        // font would draw the keycap instead.
        var cut = StandardFont("Test Cut Morx Keycap");
        cut.Tables["COLR"] = ColrV0((KeycapLigature, [(Square, Blue)]));
        cut.Tables["CPAL"] = Cpal();
        cut.Tables["morx"] = MorxTable(1, (2, Horizontal, 1, MorxKeycaps(KeycapLigature, Heart)))[..60];
        ok &= WithFace(cut, face => Check(face.Color!.Ligate(face, "1\uFE0F\u20E3", One) == One, "a morx table cut short joins nothing"));
        return ok;
    }

    internal static bool MorxLookupsInEveryFormat()
    {
        // A noncontextual subtable maps 5, 6, and 8 alone and 12 to 14 to one glyph. 7 sits inside the range of format
        // 4, 8, and 10, and maps to itself; 3 and 16 are outside every range.
        (int, int)[] map = [(5, 9), (6, 10), (8, 11), (12, 15), (13, 15), (14, 15)];
        var ok = true;
        foreach (var (format, size) in new[] { (0, 2), (2, 2), (4, 2), (6, 2), (8, 2), (10, 1), (10, 2), (10, 4) })
        {
            ok &= Shape(MorxTable(1, (4, Horizontal, 1, AatLookup(format, map, size))), [5, 6, 7, 8, 3, 13, 16], [9, 10, 7, 11, 3, 15, 16],
                $"lookup format {format} with {size} byte values");
        }

        return ok;
    }

    internal static bool MorxLigatureJoinsAndDeletesItsComponents()
    {
        var keycaps = MorxTable(1, (2, Horizontal, 1, MorxKeycaps(KeycapLigature, Heart)));
        return Shape(keycaps, [One, Selector, Keycap], [KeycapLigature], "1 U+FE0F U+20E3")
            && Shape(keycaps, [One, Keycap], [Heart], "1 U+20E3")
            && Shape(keycaps, [Square, One, Selector, Keycap, One, Keycap, Small], [Square, KeycapLigature, Heart, Small], "two keycaps among other glyphs")
            && Shape(keycaps, [One, One, Keycap], [One, Heart], "the second 1 is the keycap's")
            && Shape(keycaps, [One, Selector], [One, Selector], "no action at the end of the text")
            // A keycap alone runs the three-component action on a stack of one, which stops without a ligature.
            && Shape(keycaps, [Keycap], [Keycap], "a stack underflow")
            && Shape(keycaps, [Selector, Keycap], [Selector, Keycap], "a stack underflow after a glyph that is no component")
            // One stays under the cursor until the bound moves it on, and is still one component.
            && Shape(MorxTable(1, (2, Horizontal, 1, MorxKeycaps(KeycapLigature, Heart, dontAdvance: true))), [One, Selector, Keycap], [KeycapLigature],
                "a component that does not advance");
    }

    internal static bool MorxContextualReplacesTheMarkAndTheCurrentGlyph()
    {
        var contextual = MorxTable(1, (1, Horizontal, 1, MorxContextual(loop: false)));
        return Shape(contextual, [One, Selector], [Square, Small], "the marked 1 and the selector after it")
            && Shape(contextual, [Square, One, Selector, One], [Square, Square, Small, Square], "the last 1, marked, at the end of the text")
            && Shape(contextual, [Selector], [Selector], "nothing at the end of the text when no glyph is marked")
            && Shape(contextual, [Selector, One], [Selector, Square], "a glyph marked after a glyph that is not")
            && Shape(MorxTable(1, (1, Horizontal, 1, MorxContextual(loop: true))), [Square, One, Selector], [Square, Square, Small],
                "an entry that never advances is moved on");
    }

    internal static bool MorxRunsTheDefaultHorizontalSubtables()
    {
        var keycaps = MorxKeycaps(KeycapLigature, Heart);
        var oneToSquare = AatLookup(6, [(One, Square)]);
        var squareToSmall = AatLookup(6, [(Square, Small)]);
        return Shape(MorxTable(1, (2, Horizontal, 2, keycaps)), [One, Selector, Keycap], [One, Selector, Keycap], "a subtable whose flags are off by default")
            && Shape(MorxTable(1, (2, 0x80000000, 1, keycaps)), [One, Selector, Keycap], [One, Selector, Keycap], "a vertical subtable")
            && Shape(MorxTable(1, (2, 0xA0000000, 1, keycaps)), [One, Selector, Keycap], [KeycapLigature], "a subtable for both directions")
            && Shape(MorxTable(1, (2, 0x40000000, 1, keycaps)), [Keycap, Selector, One], [KeycapLigature], "a descending subtable reads from the end")
            // The subtables run in order, each on what the one before it made.
            && Shape(MorxTable(1, (4, Horizontal, 1, oneToSquare), (4, Horizontal, 1, squareToSmall)), [One, Square], [Small, Small], "subtables in order")
            && Shape(MorxTable(3, (4, Horizontal, 2, oneToSquare)), [One], [Square], "a subtable whose flag is one of the defaults")
            // Rearrangement and insertion subtables are skipped, and a table of another version is not read.
            && Shape(MorxTable(1, (0, Horizontal, 1, keycaps), (5, Horizontal, 1, keycaps)), [One, Selector, Keycap], [One, Selector, Keycap], "rearrangement and insertion")
            && Shape([.. MorxTable(1, (4, Horizontal, 1, oneToSquare)).Select((b, i) => i == 1 ? (byte)1 : b)], [One], [One], "morx version 1");
    }

    internal static bool EmojiComesFromTheFirstColorFont()
    {
        // A font of outlines comes first in font-family and has every character. The color font after it has color for
        // the emoji and for U+2764, and a third font has only images.
        var mono = StandardFont("Test First Mono");
        var color = StandardFont("Test Second Color");
        color.Cmap.Remove(0x263A);
        color.Tables["COLR"] = ColrV0((EmojiA, [(Square, Red)]), (Heart, [(Square, Green)]), (Smile, [(Square, Blue)]));
        color.Tables["CPAL"] = Cpal();
        var images = new FontBuilder { Family = "Test Third Images", Outlines = false };
        var check = images.Glyph();
        images.Cmap[0x2705] = check;
        (images.Tables["CBDT"], images.Tables["CBLC"]) = Cbdt(check, TestPng.Write(100, 80, 6, 8, Filtered(Image(100, 80), 400, 80, 4, 0)), 100, (80, 100, 0, 80, 100), 1, 17);
        mono.Cmap.Remove(0x2764);
        var paths = new[] { mono.Write(), color.Write(), images.Write() };
        var installed = typeof(FontCatalog).GetField("s_installed", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        installed.SetValue(null, paths.SelectMany(FontCatalog.ReadFaces).Concat(FontCatalog.Installed).ToList());
        try
        {
            var glyphs = GlyphSource.Create("\"Test First Mono\", \"Test Second Color\", \"Test Third Images\"", null, Layout());
            var emoji = glyphs.Get("\U0001F600", false, false, 2);
            var text = glyphs.Get("\U0001F600\uFE0E", false, false, 2);
            var smile = glyphs.Get("☺", false, false, 2);
            var heart = glyphs.Get("❤", false, false, 2);
            var checkMark = glyphs.Get("✅", false, false, 2);
            var checkText = glyphs.Get("✅\uFE0E", false, false, 2);
            var bold = glyphs.Get("\U0001F600", true, true, 2);
            return Near(At(emoji, 500, 400), Palette[Red], "an emoji from the color font after the outline font")
                && Check(text.Color is null && text.Alpha.Any(a => a == 255), "U+FE0E draws the outline")
                && Check(smile.Color is null, "a character that is text by default comes from the first font")
                && Near(At(heart, 500, 400), Palette[Green], "the first font with it has color for it")
                && Near(Pixel(checkMark, 31, -30), Palette[Red], "a font of only images")
                && Check(checkText.Color is null, "a font of only images draws nothing in text presentation")
                && Check(bold.Alpha.SequenceEqual(emoji.Alpha) && bold.Color!.SequenceEqual(emoji.Color!), "no synthetic bold or italic on an emoji")
                && Check(glyphs.Primary.Family == "Test First Mono", "the log names the outline font");
        }
        finally
        {
            FontCatalog.Rescan();
            LoadedFace.ReleaseAll();
            foreach (var path in paths)
                Mp4RenderCases.TryDeleteFile(path);
        }
    }

    internal static bool FontsOfOnlyImagesDrawNoText()
    {
        // The only installed font has images and no outlines, as a container with only Noto Color Emoji.
        var images = new FontBuilder { Family = "Test Only Images", Outlines = false };
        var check = images.Glyph();
        images.Cmap[0x2705] = check;
        (images.Tables["CBDT"], images.Tables["CBLC"]) = Cbdt(check, TestPng.Write(100, 80, 6, 8, Filtered(Image(100, 80), 400, 80, 4, 0)), 100, (80, 100, 0, 80, 100), 1, 17);
        var path = images.Write();
        var installed = typeof(FontCatalog).GetField("s_installed", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        installed.SetValue(null, FontCatalog.ReadFaces(path));
        try
        {
            GlyphSource.Create("\"Test Only Images\", monospace", null, Layout());
            return Check(false, "a font of only images is no font to draw text with");
        }
        catch (FontNotFoundException ex)
        {
            return Check(ex.Message.Contains("no installed font matches", StringComparison.Ordinal), ex.Message);
        }
        finally
        {
            FontCatalog.Rescan();
            LoadedFace.ReleaseAll();
            Mp4RenderCases.TryDeleteFile(path);
        }
    }

    internal static bool FontWithoutColorDrawsOutlines()
    {
        var font = StandardFont("Test Outlines");
        return WithGlyphs(font, glyphs =>
        {
            var smile = glyphs.Get("☺", false, false, 2);
            var face = LoadedFace.TryLoad(glyphs.Primary);
            return Check(face is { Color: null, BitmapOnly: false }, "no color tables")
                && Check(smile.Color is null && At(smile, 500, 400).A == 255, "the outline in the foreground");
        });
    }

    internal static bool FrameShowsTheEmojiInItsOwnColors()
    {
        // The emoji in a red foreground keeps its own red and blue: the theme's red (#e66e6c) is nowhere.
        var font = StandardFont("Test Frame");
        font.Tables["COLR"] = ColrV0((EmojiA, [(Square, Red), (Small, Blue)]));
        font.Tables["CPAL"] = Cpal();
        var fontPath = font.Write();
        var cast = Path.Combine(Path.GetTempPath(), $"scenetake-emoji-{Guid.NewGuid():N}.cast");
        try
        {
            File.WriteAllText(cast, "{\"version\":3,\"term\":{\"cols\":8,\"rows\":2},\"tags\":[\"st:fit=none\"]}\n[0.0,\"o\",\"\\u001b[31m\\ud83d\\ude00\\u001b[?25l\"]\n");
            var recording = CastReader.Read(cast);
            var renderer = new Mp4FrameRenderer(recording.Events, recording.Width, recording.Height, recording.RenderSettings,
                Mp4Settings.Default with { Fps = 10, FontFile = fontPath },
                RenderSettingsResolver.ResolveLoopDuration(recording.LoopDuration, recording.Events, recording.RenderSettings));
            byte[]? last = null;
            renderer.Render(pixels => last = (byte[])pixels.Clone());
            int Count((byte, byte, byte) color)
            {
                var count = 0;
                for (var i = 0; i < last!.Length; i += 3)
                {
                    if ((last[i], last[i + 1], last[i + 2]) == color)
                        count++;
                }

                return count;
            }

            return Check(Count((255, 0, 0)) > 20, "red pixels")
                && Check(Count((0, 0, 255)) > 4, "blue pixels")
                && Check(Count((0xe6, 0x6e, 0x6c)) == 0, "no pixel in the foreground color");
        }
        finally
        {
            LoadedFace.ReleaseAll();
            Mp4RenderCases.TryDeleteFile(cast);
            Mp4RenderCases.TryDeleteFile(fontPath);
        }
    }

    internal static bool InstalledEmojiFontDrawsInColor()
    {
        const int smile = 0x1F600;
        const string appleEmoji = "/System/Library/Fonts/Apple Color Emoji.ttc";
        try
        {
            var requireApple = OperatingSystem.IsMacOS()
                && (File.Exists(appleEmoji) || Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true");
            if (requireApple)
            {
                if (!Check(File.Exists(appleEmoji), "Apple Color Emoji is installed"))
                    return false;

                var apple = FontCatalog.Installed.Where(info => info.Path == appleEmoji && info.Color)
                    .Select(LoadedFace.TryLoad).FirstOrDefault(face => face is { Color: not null } && face.GlyphIndex(smile) != 0);
                if (!Check(apple is { Color: { } color } && color.Draw(apple, apple.GlyphIndex(smile), Layout(), 2, (0, 0, 0)) is { } appleGlyph
                    && SaturatedPixels(appleGlyph) > 100, "Apple Color Emoji is discovered, loaded and drawn in color"))
                    return false;

                // The Apple font has no GSUB: its keycaps join in morx, into images that a lone digit does not have.
                var source = GlyphSource.Create("monospace", null, Layout());
                foreach (var keycap in new[] { "1\uFE0F\u20E3", "#\uFE0F\u20E3", "*\uFE0F\u20E3" })
                {
                    var digit = apple!.GlyphIndex(keycap[0]);
                    var joined = apple.Color!.Ligate(apple, keycap, digit);
                    if (!Check(digit != 0 && joined != digit && apple.Color.Draw(apple, joined, Layout(), 2, (0, 0, 0)) is { Color: not null } drawn
                        && OpaquePixels(drawn) > 1000 && OpaquePixels(source.Get(keycap, false, false, 2)) > 1000, $"Apple Color Emoji joins {keycap} through morx"))
                        return false;
                }
            }
            else if (!FontCatalog.Installed.Any(info => info.Color && LoadedFace.TryLoad(info) is { } face && face.GlyphIndex(smile) != 0))
            {
                Skip.Test("no color emoji font is installed");
            }

            var glyph = GlyphSource.Create("monospace", null, Layout()).Get("\U0001F600", false, false, 2);
            var colorful = SaturatedPixels(glyph);
            return Check(colorful > 100, $"{colorful} saturated pixels in the default fallback emoji");
        }
        finally
        {
            LoadedFace.ReleaseAll();
        }

        static int SaturatedPixels(RasterGlyph glyph)
        {
            var colorful = 0;
            for (var i = 0; glyph.Color is { } rgb && i < glyph.Alpha.Length; i++)
            {
                var (r, g, b) = (rgb[i * 3], rgb[i * 3 + 1], rgb[i * 3 + 2]);
                if (glyph.Alpha[i] == 255 && Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) > 100)
                    colorful++;
            }

            return colorful;
        }

        // The opaque pixels of a glyph in its own colors: none for one drawn in the foreground.
        static int OpaquePixels(RasterGlyph glyph) => glyph.Color is null ? 0 : glyph.Alpha.Count(a => a == 255);
    }

    // A 100 pixel wide image: the top half red, the bottom half blue, and the 10 columns at the left transparent.
    private static byte[] Image(int width, int height)
    {
        var rgba = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var at = (y * width + x) * 4;
                (rgba[at], rgba[at + 2], rgba[at + 3]) = y < height / 2 ? ((byte)255, (byte)0, (byte)255) : ((byte)0, (byte)255, (byte)255);
                if (x < 10)
                    rgba[at + 3] = 0;
            }
        }

        return rgba;
    }

    private static RasterLayout Layout() => RasterLayout.Create(FontSize, 4, 1);

    private static FontBuilder StandardFont(string family)
    {
        var font = new FontBuilder { Family = family };
        font.Glyph(Rect(0, 0, 1000, 800)); // Square
        font.Glyph(Rect(400, 300, 600, 500)); // Small
        font.Glyph(Rect(700, 600, 900, 800)); // Corner
        font.Glyph(Rect(100, 380, 900, 420)); // Bar
        for (var glyph = EmojiA; glyph <= EmojiG; glyph++)
            font.Glyph(glyph is Selector or Keycap ? [] : [Rect(0, 0, 1000, 800)[0]]);
        font.Cmap[0x1F600] = EmojiA;
        font.Cmap[0x1F601] = EmojiB;
        font.Cmap[0x1F602] = EmojiC;
        font.Cmap[0x1F603] = EmojiD;
        font.Cmap[0xE000] = Loop;
        font.Cmap[0xE001] = BadOffset;
        font.Cmap[0x1F606] = EmojiG;
        font.Cmap[0x2764] = Heart;
        font.Cmap['1'] = One;
        font.Cmap[0xFE0F] = Selector;
        font.Cmap[0x20E3] = Keycap;
        font.Cmap[0x263A] = Smile;
        return font;
    }

    private static int[][] Rect(int x0, int y0, int x1, int y1) => [[x0, y0, x0, y1, x1, y1, x1, y0]];

    private static bool WithGlyphs(FontBuilder font, Func<GlyphSource, bool> test)
    {
        var path = font.Write();
        try
        {
            return test(GlyphSource.Create("monospace", path, Layout()));
        }
        finally
        {
            LoadedFace.ReleaseAll();
            Mp4RenderCases.TryDeleteFile(path);
        }
    }

    private static bool WithFace(FontBuilder font, Func<LoadedFace, bool> test)
    {
        var path = font.Write();
        try
        {
            return LoadedFace.TryLoad(FontCatalog.ReadFaces(path).Single()) is { } face && test(face);
        }
        finally
        {
            LoadedFace.ReleaseAll();
            Mp4RenderCases.TryDeleteFile(path);
        }
    }

    // The pixel that holds the point (x, y) in font units of an emoji drawn by the standard fonts.
    private static (int R, int G, int B, int A) At(RasterGlyph glyph, double x, double y) =>
        Pixel(glyph, (int)Math.Floor(Pen + x * Scale), (int)Math.Floor(-y * Scale));

    // The pixel at x right of the cell's left edge and y below the baseline: its color and alpha, or -1 for a glyph
    // drawn in the foreground.
    private static (int R, int G, int B, int A) Pixel(RasterGlyph glyph, int x, int y)
    {
        x -= glyph.OffsetX;
        y -= glyph.OffsetY;
        if (x < 0 || y < 0 || x >= glyph.Width || y >= glyph.Height)
            return (0, 0, 0, 0);
        var i = y * glyph.Width + x;
        return glyph.Color is { } rgb ? (rgb[i * 3], rgb[i * 3 + 1], rgb[i * 3 + 2], glyph.Alpha[i]) : (-1, -1, -1, glyph.Alpha[i]);
    }

    private static bool Near((int R, int G, int B, int A) actual, (byte R, byte G, byte B, byte A) expected, string what) =>
        Check(Math.Abs(actual.R - expected.R) <= 8 && Math.Abs(actual.G - expected.G) <= 8 && Math.Abs(actual.B - expected.B) <= 8 && actual.A >= 250,
            $"{what}: expected {expected}, got {actual}");

    private static bool Check(bool ok, string what)
    {
        if (!ok)
            Console.Error.WriteLine($"  failed: {what}");
        return ok;
    }

    private static bool Same(byte[]? actual, byte[] expected, string what) =>
        Check(actual is not null && actual.SequenceEqual(expected), $"{what}: {(actual is null ? "null" : string.Join(',', actual.Take(16)))}");

    // Rows of raw samples, each with filter byte 0.
    private static byte[] Rows(byte[] samples, int height)
    {
        var stride = samples.Length / height;
        var rows = new byte[height * (stride + 1)];
        for (var y = 0; y < height; y++)
            samples.AsSpan(y * stride, stride).CopyTo(rows.AsSpan(y * (stride + 1) + 1));
        return rows;
    }

    // Rows filtered with one PNG filter, as an encoder writes them.
    private static byte[] Filtered(byte[] samples, int stride, int height, int bytesPerPixel, int filter)
    {
        var rows = new byte[height * (stride + 1)];
        for (var y = 0; y < height; y++)
        {
            rows[y * (stride + 1)] = (byte)filter;
            for (var i = 0; i < stride; i++)
            {
                int left = i >= bytesPerPixel ? samples[y * stride + i - bytesPerPixel] : 0;
                int above = y > 0 ? samples[(y - 1) * stride + i] : 0;
                int upperLeft = y > 0 && i >= bytesPerPixel ? samples[(y - 1) * stride + i - bytesPerPixel] : 0;
                var predicted = filter switch { 0 => 0, 1 => left, 2 => above, 3 => (left + above) / 2, _ => PngEncoder.Paeth(left, above, upperLeft) };
                rows[y * (stride + 1) + 1 + i] = (byte)(samples[y * stride + i] - predicted);
            }
        }

        return rows;
    }

    private static byte[] Cpal()
    {
        var table = new Bytes().U16(0).U16(Palette.Length).U16(1).U16(Palette.Length).U32(14).U16(0);
        foreach (var (r, g, b, a) in Palette)
            table.U8(b).U8(g).U8(r).U8(a);
        return table.ToArray();
    }

    private static byte[] ColrV0(params (int Glyph, (int Glyph, int Palette)[] Layers)[] bases)
    {
        var layerCount = bases.Sum(entry => entry.Layers.Length);
        var table = new Bytes().U16(0).U16(bases.Length).U32(14).U32(14 + bases.Length * 6).U16(layerCount);
        var first = 0;
        foreach (var (glyph, layers) in bases.OrderBy(entry => entry.Glyph))
        {
            table.U16(glyph).U16(first).U16(layers.Length);
            first += layers.Length;
        }

        foreach (var (_, layers) in bases.OrderBy(entry => entry.Glyph))
        {
            foreach (var (glyph, palette) in layers)
                table.U16(glyph).U16(palette);
        }

        return table.ToArray();
    }

    private static byte[] ColrV1((int Glyph, byte[] Paint)[] bases, byte[][] layers, (int First, int Last, int XMin, int YMin, int XMax, int YMax)[]? clips = null, int badOffsetFor = -1)
    {
        var baseList = new Bytes().U32(bases.Length);
        var offset = 4 + bases.Length * 6;
        foreach (var (glyph, paint) in bases.OrderBy(entry => entry.Glyph))
        {
            baseList.U16(glyph).U32(glyph == badOffsetFor ? 0xFFFFFF : offset);
            offset += paint.Length;
        }

        foreach (var (_, paint) in bases.OrderBy(entry => entry.Glyph))
            baseList.Raw(paint);

        var layerList = new Bytes().U32(layers.Length);
        offset = 4 + layers.Length * 4;
        foreach (var layer in layers)
        {
            layerList.U32(offset);
            offset += layer.Length;
        }

        foreach (var layer in layers)
            layerList.Raw(layer);

        Bytes? clipList = null;
        if (clips is not null)
        {
            clipList = new Bytes().U8(1).U32(clips.Length);
            for (var i = 0; i < clips.Length; i++)
                clipList.U16(clips[i].First).U16(clips[i].Last).U24(5 + clips.Length * 7 + i * 9);
            foreach (var clip in clips)
                clipList.U8(1).U16(clip.XMin).U16(clip.YMin).U16(clip.XMax).U16(clip.YMax);
        }

        var layerOffset = 34 + baseList.Length;
        var clipOffset = clipList is null ? 0 : layerOffset + layerList.Length;
        return new Bytes().U16(1).U16(0).U32(0).U32(0).U16(0).U32(34).U32(layerOffset).U32(clipOffset).U32(0).U32(0)
            .Raw(baseList.ToArray()).Raw(layerList.ToArray()).Raw(clipList?.ToArray() ?? []).ToArray();
    }

    // One strike with one glyph, through the given index subtable format and image format.
    private static (byte[] Cbdt, byte[] Cblc) Cbdt(int glyph, byte[] png, int ppem, (int Height, int Width, int BearingX, int BearingY, int Advance) m, int indexFormat, int imageFormat)
    {
        var data = imageFormat switch
        {
            17 => new Bytes().U8(m.Height).U8(m.Width).U8(m.BearingX).U8(m.BearingY).U8(m.Advance).U32(png.Length).Raw(png),
            18 => new Bytes().U8(m.Height).U8(m.Width).U8(m.BearingX).U8(m.BearingY).U8(m.Advance).U8(0).U8(0).U8(0).U32(png.Length).Raw(png),
            _ => new Bytes().U32(png.Length).Raw(png),
        };
        var cbdt = new Bytes().U16(3).U16(0).Raw(data.ToArray()).ToArray();
        var length = data.Length;
        var big = new Bytes().U8(m.Height).U8(m.Width).U8(m.BearingX).U8(m.BearingY).U8(m.Advance).U8(0).U8(0).U8(0).ToArray();
        var subtable = new Bytes().U16(indexFormat).U16(imageFormat).U32(4);
        switch (indexFormat)
        {
            case 1:
                subtable.U32(0).U32(length);
                break;
            case 3:
                subtable.U16(0).U16(length);
                break;
            case 2:
                subtable.U32(length).Raw(big);
                break;
            case 4:
                subtable.U32(1).U16(glyph).U16(0).U16(0).U16(length);
                break;
            default:
                subtable.U32(length).Raw(big).U32(1).U16(glyph);
                break;
        }

        var cblc = new Bytes().U16(3).U16(0).U32(1)
            .U32(56).U32(8 + subtable.Length).U32(1).U32(0)
            .U8(ppem * 8 / 10).U8(-(ppem * 2 / 10)).Raw(new byte[10]).Raw(new byte[12])
            .U16(glyph).U16(glyph).U8(ppem).U8(ppem).U8(32).U8(1)
            .U16(glyph).U16(glyph).U32(8)
            .Raw(subtable.ToArray());
        return (cbdt, cblc.ToArray());
    }

    private static byte[] Sbix(int glyphCount, params (int Ppem, (int Glyph, int X, int Y, string Type, byte[] Data)[] Glyphs)[] strikes)
    {
        var table = new Bytes().U16(1).U16(1).U32(strikes.Length);
        var offset = 8 + strikes.Length * 4;
        var bodies = new List<byte[]>();
        foreach (var (ppem, glyphs) in strikes)
        {
            var records = new byte[glyphCount][];
            for (var g = 0; g < glyphCount; g++)
            {
                records[g] = glyphs.FirstOrDefault(entry => entry.Glyph == g) is { Type: not null } record
                    ? new Bytes().U16(record.X).U16(record.Y).Raw(Encoding.ASCII.GetBytes(record.Type)).Raw(record.Data).ToArray()
                    : [];
            }

            var strike = new Bytes().U16(ppem).U16(72);
            var at = 4 + (glyphCount + 1) * 4;
            foreach (var record in records)
            {
                strike.U32(at);
                at += record.Length;
            }

            strike.U32(at);
            foreach (var record in records)
                strike.Raw(record);
            table.U32(offset);
            offset += strike.Length;
            bodies.Add(strike.ToArray());
        }

        foreach (var body in bodies)
            table.Raw(body);
        return table.ToArray();
    }

    // A ccmp feature with one ligature lookup, directly or through an extension, and a ligature listed first that does
    // not match.
    private static byte[] GsubLigature(int first, int[] rest, int ligature, bool extension)
    {
        var ligatureSet = new Bytes().U16(2).U16(6).U16(14)
            .U16(ligature).U16(3).U16(rest[0]).U16(rest[0]); // first, rest[0], rest[0]: not the sequence drawn
        var match = new Bytes().U16(ligature).U16(rest.Length + 1);
        foreach (var glyph in rest)
            match.U16(glyph);
        ligatureSet.Raw(match.ToArray());
        var substitution = new Bytes().U16(1).U16(8).U16(1).U16(14).U16(1).U16(1).U16(first).Raw(ligatureSet.ToArray());
        var subtable = extension ? new Bytes().U16(1).U16(4).U32(8).Raw(substitution.ToArray()) : substitution;
        var lookup = new Bytes().U16(extension ? 7 : 4).U16(0).U16(1).U16(8).Raw(subtable.ToArray());
        var lookupList = new Bytes().U16(1).U16(4).Raw(lookup.ToArray());
        var featureList = new Bytes().U16(1).Raw("ccmp"u8.ToArray()).U16(8).U16(0).U16(1).U16(0);
        return new Bytes().U16(1).U16(0).U16(10).U16(12).U16(12 + featureList.Length).U16(0)
            .Raw(featureList.ToArray()).Raw(lookupList.ToArray()).ToArray();
    }

    // Runs morx over `glyphs` of a font of 20 glyphs and compares the glyphs that remain with `expected`.
    private static bool Shape(byte[] morx, int[] glyphs, int[] expected, string what)
    {
        var buffer = glyphs.ToArray();
        var length = Morx.Apply(morx, buffer, 20);
        return Check(buffer.AsSpan(0, length).SequenceEqual(expected), $"{what}: expected {string.Join(',', expected)}, got {string.Join(',', buffer.Take(length))}");
    }

    // A morx table of version 2 with one chain whose default flags are `flags`: a feature entry, then the subtables in
    // order, each its type, coverage bits, feature flags, and body.
    private static byte[] MorxTable(uint flags, params (int Type, uint Coverage, uint Flags, byte[] Body)[] subtables)
    {
        var chain = new Bytes();
        foreach (var (type, coverage, subtableFlags, body) in subtables)
            chain.U32(12 + body.Length).U32(coverage | (uint)type).U32(subtableFlags).Raw(body);
        return new Bytes().U16(2).U16(0).U32(1)
            .U32(flags).U32(16 + 12 + chain.Length).U32(1).U32(subtables.Length)
            .U16(1).U16(0).U32(flags).U32(0xFFFFFFFF) // required ligatures on, which the default flags already are
            .Raw(chain.ToArray()).ToArray();
    }

    // The extended state table that begins a contextual or ligature subtable: the classes of glyphs (4 and up, through a
    // lookup of format 2), a row of entry indices by class for each state, and the entries; then the subtable's own
    // tables, whose offsets follow the four of the header.
    private static byte[] StateTable(int classes, (int Glyph, int Value)[] glyphClasses, int[][] states, byte[] entries, params byte[][] tables)
    {
        var classTable = AatLookup(2, glyphClasses);
        var stateArray = new Bytes();
        foreach (var entry in states.SelectMany(row => row))
            stateArray.U16(entry);
        var header = 16 + tables.Length * 4;
        var body = new Bytes().U32(classes).U32(header).U32(header + classTable.Length).U32(header + classTable.Length + stateArray.Length);
        var offset = header + classTable.Length + stateArray.Length + entries.Length;
        foreach (var table in tables)
        {
            body.U32(offset);
            offset += table.Length;
        }

        body.Raw(classTable).Raw(stateArray.ToArray()).Raw(entries);
        foreach (var table in tables)
            body.Raw(table);
        return body.ToArray();
    }

    // A ligature subtable that joins 1 U+FE0F U+20E3 (glyphs One, Selector, Keycap) into `withSelector` and 1 U+20E3 into
    // `alone`, as Apple Color Emoji joins its keycaps. Without `withSelector`, a selector after 1 starts over. Each action
    // pops a component and adds the component table's entry for its glyph to the ligature's index: 0 for each component
    // of the first ligature, and 1 for the keycap of the second. A keycap with no 1 before it runs the first ligature's
    // actions on a stack too short for them. With `dontAdvance`, the cursor stays on a 1 that it sets as a component.
    private static byte[] MorxKeycaps(int? withSelector, int alone, bool dontAdvance = false)
    {
        const int SetComponent = 0x8000, DontAdvance = 0x4000, PerformAction = 0x2000;
        const long Last = 0x80000000;
        var entries = new Bytes()
            .U16(0).U16(0).U16(0) // 0: nothing, and back to the start
            .U16(2).U16(SetComponent | (dontAdvance ? DontAdvance : 0)).U16(0) // 1: a 1 is a component
            .U16(3).U16(SetComponent).U16(0) // 2: the selector after it is a component
            .U16(0).U16(SetComponent | PerformAction).U16(0) // 3: the keycap ends 1 U+FE0F U+20E3, through actions 0 to 2
            .U16(0).U16(SetComponent | PerformAction).U16(3); // 4: the keycap ends 1 U+20E3, through actions 3 and 4
        // The classes: end of text, out of bounds, deleted, end of line, One, Selector, and Keycap.
        int[] start = [0, 0, 0, 0, 1, 0, 3];
        int[] afterOne = [0, 0, 0, 0, 1, withSelector is null ? 0 : 2, 4];
        int[] afterSelector = [0, 0, 0, 0, 1, 0, 3];
        var actions = new Bytes().U32(Pop(Keycap, 0)).U32(Pop(Selector, 1)).U32(Last | Pop(One, 2)).U32(Pop(Keycap, 3)).U32(Last | Pop(One, 2));
        var components = new Bytes().U16(0).U16(0).U16(0).U16(1);
        var ligatures = new Bytes().U16(withSelector ?? 0).U16(alone);
        return StateTable(7, [(One, 4), (Selector, 5), (Keycap, 6)], [start, start, afterOne, afterSelector], entries.ToArray(),
            actions.ToArray(), components.ToArray(), ligatures.ToArray());

        // An action whose 30-bit offset takes `glyph` to entry `component` of the component table.
        static long Pop(int glyph, int component) => (component - glyph) & 0x3FFFFFFF;
    }

    // A contextual subtable: a 1 (One) that a selector follows becomes Square, and the selector Small, and a 1 that is
    // marked last becomes Square at the end of the text. In the start state the end of the text would turn a selector
    // under the cursor into Small, which CoreText does not do when no glyph is marked. With `loop`, the cursor stays on
    // a glyph of no class until the bound moves it on.
    private static byte[] MorxContextual(bool loop)
    {
        var entries = new Bytes()
            .U16(0).U16(loop ? 0x4000 : 0).U16(0xFFFF).U16(0xFFFF) // 0: nothing
            .U16(2).U16(0x8000).U16(0xFFFF).U16(0xFFFF) // 1: mark the 1
            .U16(0).U16(0).U16(0).U16(1) // 2: a selector after it: the mark through lookup 0, the selector through lookup 1
            .U16(0).U16(0).U16(0xFFFF).U16(1) // 3: the end of the text in the start state: the current glyph through lookup 1
            .U16(0).U16(0).U16(0).U16(0xFFFF); // 4: the end of the text after a 1: the mark through lookup 0
        // The classes: end of text, out of bounds, deleted, end of line, One, and Selector.
        int[] start = [3, 0, 0, 0, 1, 0];
        int[] afterOne = [4, 0, 0, 0, 1, 2];
        var mark = AatLookup(6, [(One, Square)]);
        var current = AatLookup(8, [(Selector, Small)]);
        var substitutions = new Bytes().U32(8).U32(8 + mark.Length).Raw(mark).Raw(current);
        return StateTable(6, [(One, 4), (Selector, 5)], [start, start, afterOne], entries.ToArray(), substitutions.ToArray());
    }

    // An AAT lookup table of `format` that gives each glyph in `values` its value; format 10 stores values of `size`
    // bytes. Format 0 has a value for each of 20 glyphs, and formats 4, 8, and 10 for each glyph from the first in
    // `values` to the last: a glyph not in `values` keeps itself. Formats 2, 4, and 6 end with the 0xFFFF unit that
    // fonts have, and format 2 has a segment for each run of glyphs with one value.
    private static byte[] AatLookup(int format, (int Glyph, int Value)[] values, int size = 2)
    {
        var map = values.ToDictionary(v => v.Glyph, v => v.Value);
        var glyphs = map.Keys.Order().ToArray();
        int first = glyphs[0], last = glyphs[^1];
        var table = new Bytes().U16(format);
        switch (format)
        {
            case 0:
                for (var glyph = 0; glyph < 20; glyph++)
                    table.U16(map.GetValueOrDefault(glyph, glyph));
                break;
            case 2:
                {
                    var segments = new List<(int Last, int First, int Value)>();
                    foreach (var glyph in glyphs)
                    {
                        if (segments.Count > 0 && segments[^1].Last == glyph - 1 && segments[^1].Value == map[glyph])
                            segments[^1] = segments[^1] with { Last = glyph };
                        else
                            segments.Add((glyph, glyph, map[glyph]));
                    }

                    BinarySearchHeader(table, 6, segments.Count + 1);
                    foreach (var segment in segments)
                        table.U16(segment.Last).U16(segment.First).U16(segment.Value);
                    table.U16(0xFFFF).U16(0xFFFF).U16(0);
                    break;
                }

            case 4:
                // One segment from the first glyph to the last, whose values follow the two units.
                BinarySearchHeader(table, 6, 2);
                table.U16(last).U16(first).U16(12 + 2 * 6).U16(0xFFFF).U16(0xFFFF).U16(0);
                for (var glyph = first; glyph <= last; glyph++)
                    table.U16(map.GetValueOrDefault(glyph, glyph));
                break;
            case 6:
                BinarySearchHeader(table, 4, glyphs.Length + 1);
                foreach (var glyph in glyphs)
                    table.U16(glyph).U16(map[glyph]);
                table.U16(0xFFFF).U16(0);
                break;
            case 8:
                table.U16(first).U16(last - first + 1);
                for (var glyph = first; glyph <= last; glyph++)
                    table.U16(map.GetValueOrDefault(glyph, glyph));
                break;
            case 10:
                table.U16(size).U16(first).U16(last - first + 1);
                for (var glyph = first; glyph <= last; glyph++)
                {
                    var value = map.GetValueOrDefault(glyph, glyph);
                    _ = size switch { 1 => table.U8(value), 2 => table.U16(value), _ => table.U32(value) };
                }

                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(format));
        }

        return table.ToArray();
    }

    private static void BinarySearchHeader(Bytes table, int unitSize, int units)
    {
        var selector = System.Numerics.BitOperations.Log2((uint)units);
        var range = unitSize << selector;
        table.U16(unitSize).U16(units).U16(range).U16(selector).U16(unitSize * units - range);
    }

    internal static class Paints
    {
        internal static byte[] Solid(int palette) => new Bytes().U8(2).U16(palette).U16(F2(1)).ToArray();

        internal static byte[] VarSolid(int palette) => new Bytes().U8(3).U16(palette).U16(F2(1)).U32(0).ToArray();

        internal static byte[] Glyph(int glyph, byte[] child) => new Bytes().U8(10).U24(6).U16(glyph).Raw(child).ToArray();

        internal static byte[] ColrGlyph(int glyph) => new Bytes().U8(11).U16(glyph).ToArray();

        internal static byte[] Layers(int count, int first) => new Bytes().U8(1).U8(count).U32(first).ToArray();

        internal static byte[] Translate(int dx, int dy, byte[] child) => new Bytes().U8(14).U24(8).U16(dx).U16(dy).Raw(child).ToArray();

        internal static byte[] Scale(double x, double y, byte[] child) => new Bytes().U8(16).U24(8).U16(F2(x)).U16(F2(y)).Raw(child).ToArray();

        internal static byte[] ScaleAround(double x, double y, int cx, int cy, byte[] child) =>
            new Bytes().U8(18).U24(12).U16(F2(x)).U16(F2(y)).U16(cx).U16(cy).Raw(child).ToArray();

        internal static byte[] RotateAround(double turns, int x, int y, byte[] child) => new Bytes().U8(26).U24(10).U16(F2(turns)).U16(x).U16(y).Raw(child).ToArray();

        internal static byte[] Transform(double xx, double yx, double xy, double yy, double dx, double dy, byte[] child) =>
            new Bytes().U8(12).U24(7).U24(7 + child.Length).Raw(child)
                .U32(Fixed(xx)).U32(Fixed(yx)).U32(Fixed(xy)).U32(Fixed(yy)).U32(Fixed(dx)).U32(Fixed(dy)).ToArray();

        internal static byte[] Composite(byte[] source, int mode, byte[] backdrop) =>
            new Bytes().U8(32).U24(8).U8(mode).U24(8 + source.Length).Raw(source).Raw(backdrop).ToArray();

        internal static byte[] ColorLine(int extend, params (double Offset, int Palette)[] stops)
        {
            var line = new Bytes().U8(extend).U16(stops.Length);
            foreach (var (offset, palette) in stops)
                line.U16(F2(offset)).U16(palette).U16(F2(1));
            return line.ToArray();
        }

        internal static byte[] Linear(int x0, int y0, int x1, int y1, int x2, int y2, byte[] line) =>
            new Bytes().U8(4).U24(16).U16(x0).U16(y0).U16(x1).U16(y1).U16(x2).U16(y2).Raw(line).ToArray();

        internal static byte[] Radial(int x0, int y0, int r0, int x1, int y1, int r1, byte[] line) =>
            new Bytes().U8(6).U24(16).U16(x0).U16(y0).U16(r0).U16(x1).U16(y1).U16(r1).Raw(line).ToArray();

        internal static byte[] Sweep(int x, int y, double start, double end, byte[] line) =>
            new Bytes().U8(8).U24(12).U16(x).U16(y).U16(F2(start - 1)).U16(F2(end - 1)).Raw(line).ToArray();

        private static int F2(double value) => (int)Math.Round(value * 16384) & 0xFFFF;

        private static long Fixed(double value) => (long)Math.Round(value * 65536) & 0xFFFFFFFF;
    }

    /// <summary>A big-endian byte writer for font tables.</summary>
    internal sealed class Bytes
    {
        private readonly List<byte> _data = [];

        internal int Length => _data.Count;

        internal Bytes U8(int value)
        {
            _data.Add((byte)value);
            return this;
        }

        internal Bytes U16(int value) => U8(value >> 8).U8(value);

        internal Bytes U24(int value) => U8(value >> 16).U8(value >> 8).U8(value);

        internal Bytes U32(long value) => U8((int)(value >> 24)).U8((int)(value >> 16)).U8((int)(value >> 8)).U8((int)value);

        internal Bytes Raw(byte[] data)
        {
            _data.AddRange(data);
            return this;
        }

        internal Bytes Pad4()
        {
            while (_data.Count % 4 != 0)
                _data.Add(0);
            return this;
        }

        internal byte[] ToArray() => [.. _data];
    }

    /// <summary>
    /// Builds a TrueType font: square outlines in glyf (or none), a Unicode cmap of format 12 or 4, the metrics tables,
    /// a name, and any color tables. Every glyph advances 1000 units, one em.
    /// </summary>
    internal sealed class FontBuilder
    {
        private readonly List<int[][]> _outlines = [[]];

        internal string Family { get; init; } = "Test";

        internal bool Outlines { get; init; } = true;

        internal bool Format4 { get; init; }

        internal SortedDictionary<int, int> Cmap { get; } = [];

        internal SortedDictionary<string, byte[]> Tables { get; } = new(StringComparer.Ordinal);

        /// <summary>Adds a glyph of on-curve contours, each x0, y0, x1, y1, …, and gives its id.</summary>
        internal int Glyph(params int[][] contours)
        {
            _outlines.Add(contours);
            return _outlines.Count - 1;
        }

        internal string Write()
        {
            var path = Path.Combine(Path.GetTempPath(), $"scenetake-emoji-{Guid.NewGuid():N}.ttf");
            File.WriteAllBytes(path, Build());
            return path;
        }

        private byte[] Build()
        {
            var tables = new SortedDictionary<string, byte[]>(Tables, StringComparer.Ordinal);
            var count = _outlines.Count;
            if (Outlines)
            {
                var glyf = new Bytes();
                var loca = new Bytes();
                foreach (var contours in _outlines)
                {
                    loca.U32(glyf.Length);
                    if (contours.Length == 0)
                        continue;
                    var xs = contours.SelectMany(c => c.Where((_, i) => i % 2 == 0)).ToArray();
                    var ys = contours.SelectMany(c => c.Where((_, i) => i % 2 == 1)).ToArray();
                    glyf.U16(contours.Length).U16(xs.Min()).U16(ys.Min()).U16(xs.Max()).U16(ys.Max());
                    var end = -1;
                    foreach (var contour in contours)
                    {
                        end += contour.Length / 2;
                        glyf.U16(end);
                    }

                    glyf.U16(0);
                    foreach (var _ in xs)
                        glyf.U8(1); // on the curve, 16-bit coordinates
                    var previous = 0;
                    foreach (var x in xs)
                    {
                        glyf.U16(x - previous);
                        previous = x;
                    }

                    previous = 0;
                    foreach (var y in ys)
                    {
                        glyf.U16(y - previous);
                        previous = y;
                    }

                    glyf.Pad4();
                }

                loca.U32(glyf.Length);
                tables["glyf"] = glyf.ToArray();
                tables["loca"] = loca.ToArray();
            }

            tables["head"] = new Bytes().U32(0x10000).U32(0x10000).U32(0).U32(0x5F0F3CF5).U16(0).U16(1000)
                .Raw(new byte[16]).U16(0).U16(-200).U16(1000).U16(1000).U16(0).U16(8).U16(2).U16(1).U16(0).ToArray();
            tables["hhea"] = new Bytes().U32(0x10000).U16(800).U16(-200).U16(0).U16(1000).U16(0).U16(0).U16(1000).U16(1).U16(0).U16(0)
                .Raw(new byte[8]).U16(0).U16(count).ToArray();
            tables["maxp"] = new Bytes().U32(0x5000).U16(count).ToArray();
            var hmtx = new Bytes();
            for (var i = 0; i < count; i++)
                hmtx.U16(1000).U16(0);
            tables["hmtx"] = hmtx.ToArray();
            tables["cmap"] = Format4 ? CmapFormat4() : CmapFormat12();
            var name = Encoding.BigEndianUnicode.GetBytes(Family);
            tables["name"] = new Bytes().U16(0).U16(1).U16(18).U16(3).U16(1).U16(0x409).U16(1).U16(name.Length).U16(0).Raw(name).ToArray();

            var font = new Bytes().U32(0x10000).U16(tables.Count).U16(0).U16(0).U16(0);
            var offset = 12 + tables.Count * 16;
            foreach (var (tag, data) in tables)
            {
                font.Raw(Encoding.ASCII.GetBytes(tag)).U32(0).U32(offset).U32(data.Length);
                offset += (data.Length + 3) & ~3;
            }

            foreach (var data in tables.Values)
                font.Raw(data).Pad4();
            return font.ToArray();
        }

        private byte[] CmapFormat12()
        {
            var subtable = new Bytes().U16(12).U16(0).U32(16 + Cmap.Count * 12).U32(0).U32(Cmap.Count);
            foreach (var (codepoint, glyph) in Cmap)
                subtable.U32(codepoint).U32(codepoint).U32(glyph);
            return new Bytes().U16(0).U16(1).U16(3).U16(10).U32(12).Raw(subtable.ToArray()).ToArray();
        }

        // One segment for each character, the first through the glyph array and the others through their delta, then
        // the closing 0xFFFF segment.
        private byte[] CmapFormat4()
        {
            var entries = Cmap.ToArray();
            var segments = entries.Length + 1;
            var subtable = new Bytes().U16(4).U16(16 + segments * 8 + 2).U16(0).U16(segments * 2).U16(0).U16(0).U16(0);
            foreach (var (codepoint, _) in entries)
                subtable.U16(codepoint);
            subtable.U16(0xFFFF).U16(0);
            foreach (var (codepoint, _) in entries)
                subtable.U16(codepoint);
            subtable.U16(0xFFFF);
            for (var i = 0; i < entries.Length; i++)
                subtable.U16(i == 0 ? 0 : entries[i].Value - entries[i].Key);
            subtable.U16(1);
            for (var i = 0; i < entries.Length; i++)
                subtable.U16(i == 0 ? segments * 2 : 0);
            subtable.U16(0);
            subtable.U16(entries[0].Value);
            return new Bytes().U16(0).U16(1).U16(3).U16(1).U32(12).Raw(subtable.ToArray()).ToArray();
        }
    }

    /// <summary>Writes a PNG of raw rows (each with its filter byte) that the decoder must read.</summary>
    internal static class TestPng
    {
        internal static byte[] Write(int width, int height, int colorType, int depth, byte[] rows, byte[]? plte = null, byte[]? trns = null, int truncateData = 0)
        {
            using var compressed = new MemoryStream();
            using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
                zlib.Write(rows);
            var idat = compressed.ToArray()[..^truncateData];
            var png = new Bytes().Raw([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]);
            Chunk(png, "IHDR", new Bytes().U32(width).U32(height).U8(depth).U8(colorType).U8(0).U8(0).U8(0).ToArray());
            if (plte is not null)
                Chunk(png, "PLTE", plte);
            if (trns is not null)
                Chunk(png, "tRNS", trns);
            Chunk(png, "IDAT", idat);
            Chunk(png, "IEND", []);
            return png.ToArray();
        }

        private static void Chunk(Bytes png, string type, byte[] data)
        {
            var typed = Encoding.ASCII.GetBytes(type).Concat(data).ToArray();
            png.U32(data.Length).Raw(typed).U32(PngEncoder.Crc32(typed));
        }
    }
}
