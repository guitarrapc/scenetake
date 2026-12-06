# PNG Output Specification

Status: **Implemented**

## Motivation

Zenn, slides, issue trackers, and chat take a picture, not an SVG. Often one screen is enough. A PNG keeps text sharp, as JPEG does not.

## Scope

- `--format png` on the scenario path writes the cast and `<stem>.png`. The `png` subcommand draws a PNG from a cast ([spec_cli.md](spec_cli.md)).
- One screen per PNG. `--at TIME` picks it: seconds, `end`, or a step `id` ([spec_scenario.md](spec_scenario.md) → Step ids). The default is the final screen.
- Not in scope: animated PNG, and `--max-size`, which only scales down and blurs text. A larger `--font-size` makes a larger PNG.

## What the PNG Shows

- **Screen.** The screen that the animated SVG shows at `TIME`: the last frame by then, after the trailing blank alternate-screen restore is trimmed. A still SVG with the same `--at` shows the same cells ([spec_svg.md](spec_svg.md) → Still SVG).
  - Past the end: the final screen, with a warning that names the end. It is not an error, because a large number is a known way to get the final screen.
  - Before the first output: an empty terminal without a cursor.
  - At a step `id`: no cursor, and fit keeps no row for it, so the image shows the result. `--at end` has no cursor either. A time in seconds keeps the cursor, since it can show typing.
- **Pixels.** The mp4 rasterizer draws the PNG, so it equals the mp4 frame of the same `--size` at the same time. Fonts, color emoji, window chrome, background, opacity, and blur are as in the mp4 ([spec_mp4.md](spec_mp4.md)). Without a background it has no margin, shadow, or rounded corners. Without `--size` its sides are even.
- **Fonts.** A PNG uses the fonts installed where scenetake runs, and the log names the one it used. Emoji come from that machine's emoji font ([spec_mp4.md](spec_mp4.md) → Color emoji).
- **ffmpeg.** Only a background image needs it, as for mp4, and any build does. Without ffmpeg the run stops before recording and says that a color or gradient needs none.

## Size

| Option | The PNG |
|---|---|
| none | The terminal at its own size, never padded to 3:1. That padding is for video sites, and a PNG goes into a page, as a GIF does. |
| `--size WxH` | Exactly `W×H`, such as `1200x630` for a link preview. Text, title bar, and margins are drawn as large as they fit, the rest is padding ([spec_mp4.md](spec_mp4.md) → Exact size). A side may be odd. A terminal too large at its own font size is scaled down by area: each pixel is the mean of the pixels it covers. |
| `--size W:H` | Padded to the shape `W:H` ([spec_mp4.md](spec_mp4.md) → Shape). |

The same rules hold for an outputs entry's `size`. An odd `--size` for mp4 or GIF is an error once the format is known.

## Encoding

scenetake writes the PNG itself, each chunk with its CRC-32:

```
signature
IHDR
PLTE    palette images only
IDAT    one
IEND
```

It writes no other chunks, so no time or version is stored. The same pixels give the same file on the same .NET runtime. zlib comes from .NET at smallest size.

| Image | Stored as |
|---|---|
| 256 colors or fewer | A palette in order of first use, at 1, 2, 4, or 8 bits per pixel. Rows have no filter, as the PNG specification advises. |
| More colors | 8-bit RGB. Each row takes the filter (None, Sub, Up, Average, Paeth) with the smallest sum of absolute values. |

## Size Limit and Errors

- A frame is limited as an mp4 frame: (width + 128) × (height + 128) below 2^28. The error names the PNG, not ffmpeg.
- On the scenario path, the font, the frame size, and ffmpeg for a background image are checked before `pre`. A PNG render that fails after recording deletes the PNG of an earlier run and keeps the cast.
- The file is written only when fully encoded, so a failure leaves no partial file.

## Alternatives Not Chosen

| Idea | Why not |
|---|---|
| PNG through ffmpeg | Every PNG would need ffmpeg, and the bytes would change with its version. |
| Another SVG rasterizer | Another renderer to ship. The mp4 rasterizer draws the same cells. |
| Own deflate encoder | It would save most of zlib's 114KB, but zlib compresses better and .NET maintains it. Not tried. |
| The SVG's transparent margin, shadow, and corners | The rasterizer draws opaque frames for video. One look for raster output. |
| JPEG | It blurs text and adds noise. |
| ffmpeg lanczos to fit `--size` | Only a terminal too large is scaled, and it would then need ffmpeg. Area scaling keeps text as sharp as the size allows. |