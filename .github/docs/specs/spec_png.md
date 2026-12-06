# PNG Output Specification

Status: **Implemented**

## Motivation

Some places take no SVG: Zenn uploads take PNG, JPEG, GIF, or WebP, and slides, issue trackers, and chat paste a picture. Often one screen is enough, such as the result of a command. A PNG keeps text sharp, as JPEG does not.

## Scope

- `--format png` on the scenario path writes the cast and `<stem>.png`. The `png` subcommand draws a PNG from an existing cast ([spec_cli.md](spec_cli.md)).
- One screen per PNG. `--at TIME` picks it: seconds, `end`, or a step's `id` ([spec_scenario.md](spec_scenario.md) → Step ids). The final screen is the default.
- `--size WxH` makes the PNG exactly that size, and `--size W:H` pads it to a shape, as for mp4 ([Size](#size)).
- Not in scope: an animated PNG, and `--max-size`, which only scales down and blurs the text. A larger `--font-size` makes a larger PNG, such as 32 for twice the size.

## What the PNG Shows

- **The screen.** The screen the animated SVG shows at `TIME`, from the same timeline: the last frame shown by then, after the trailing blank alternate-screen restore is trimmed. A time past the end gives the final screen, with a warning that names the recording's end. A time before the first output gives an empty terminal without a cursor. A still SVG with the same `--at` shows the same cells ([spec_svg.md](spec_svg.md) → Still SVG), and at a step's `id` neither has a cursor.
- **The pixels.** The PNG is drawn by the mp4's rasterizer, so it is the frame of an mp4 of the same `--size` shown at the same time, pixel for pixel: fonts from `font-family` or `--font-file`, color emoji, soft font glyphs, the drawn block and box characters, the window chrome, the background, opacity, and blur ([spec_mp4.md](spec_mp4.md)). Like that frame, a PNG without a background has no margin, shadow, or rounded corners. Without `--size` its sides are even.
- **Fonts.** An SVG uses the viewer's fonts. A PNG uses the fonts installed where scenetake runs, and the log names the one it used. Emoji come from that machine's emoji font, in color ([spec_mp4.md](spec_mp4.md) → Color emoji).
- **ffmpeg.** Only a background image needs it, to decode the `.png`, `.jpg`, `.gif`, or `.webp` file, as for mp4. Any ffmpeg does: libx264 is not needed. Without one the run stops before anything is recorded and says that a color or gradient needs none.

## Size

| Option | The PNG |
|---|---|
| none | The terminal at its own size, as an mp4 without `--size`, but never padded to 3:1. That padding is for video sites, and a PNG goes into a page or a post, as a GIF does. |
| `--size WxH` | Exactly `W×H`, such as `1200x630` for a link preview. The text, the title bar, and the space around them are drawn as large as they fit, and the rest is padding, as in an mp4 frame of that size ([spec_mp4.md](spec_mp4.md) → Exact size). A side may be odd, since a PNG has no yuv420p. A terminal too large for `W×H` at its own font size is drawn at that size and scaled down by area: each pixel is the mean of the pixels it covers. |
| `--size W:H` | Padded to the shape `W:H` at the terminal's own size, as an mp4 is ([spec_mp4.md](spec_mp4.md) → Shape). |

The same rules hold for `--format png` and an outputs entry's `size`. An odd `--size` for an mp4 or a GIF is still an error, now given once the format is known, since `--size` can come before `--format`.

## Encoding

scenetake writes the PNG itself: the signature, `IHDR`, `PLTE` for a palette, one `IDAT`, and `IEND`, each with its CRC-32. It writes no other chunks, so no time or version is stored, and the same pixels give the same file on the same .NET runtime.

| Image | How it is stored |
|---|---|
| 256 colors or fewer | A palette in the order colors first appear, at 1, 2, 4, or 8 bits per pixel for up to 2, 4, 16, or 256 colors. Rows have no filter, as the PNG specification advises for palette images. |
| More colors | 8-bit RGB. Each row takes the filter (None, Sub, Up, Average, or Paeth) whose output has the smallest sum of absolute values. |

zlib comes from .NET (`ZLibStream`, smallest size).

Sizes measured with the samples:

| PNG | Pixels | Colors | Size |
|---|---|---|---|
| `basic`, final screen | 820×488 | over 256 | 61.5KB |
| `basic`, `--font-size 32` | 1632×976 | over 256 | 128.9KB |
| macOS window on a gradient (`basic`) | 884×586 | over 256 | 75.5KB |
| `pty` at 8.5s (matrix rain) | 620×288 | over 256 | 40.1KB |
| `sl` at 5s | 820×362 | 244 | 5.6KB |
| `nyancat` at 4s | 980×528 | 15 | 1.5KB |
| an empty terminal | 820×488 | 1 | 144 bytes |

## Size Limit and Errors

- A frame is limited as an mp4 frame is, (width + 128) × (height + 128) below 2^28, which keeps the RGB frame within one array. The error names the PNG and does not mention ffmpeg.
- On the scenario path the font, the frame size, and the ffmpeg for a background image are checked before `pre`. A PNG render that fails after the recording deletes a PNG from an earlier run and keeps the cast.
- The PNG is written only after it is fully encoded, so a failure leaves no partial file.

## Binary Size

The NativeAOT binary for win-x64 grew by 147KB (4,406,272 to 4,553,216 bytes, 3.3%). zlib (`System.IO.Compression.Native`), which scenetake did not link before, is 114KB of it, and the PNG and still-SVG code 33KB.

`--size`, the still without a cursor at a step's id, and the warning for a time past the end added 11.8KB on 2026-12-03 (5,142,528 to 5,154,304 bytes).

## Alternatives Not Chosen

| Idea | Why not |
|---|---|
| PNG through ffmpeg | Every PNG would need ffmpeg, which npm and binary installs do not bring, and the bytes would change with the ffmpeg version. |
| Rasterizing the SVG with another renderer | Another renderer to ship and keep in step. The mp4 rasterizer already draws the same cells, and a PNG that matches the mp4 frame is easy to test. |
| A deflate encoder of scenetake's own | It would save most of zlib's 114KB. zlib compresses better and is maintained by .NET. Not tried yet. |
| The SVG's transparent margin, shadow, and rounded corners | The rasterizer draws opaque RGB frames for video. A PNG that is the mp4 frame keeps one look for raster output. With a background the window has its shadow and corners. |
| JPEG | It blurs text and adds noise around it. |
| ffmpeg's lanczos to scale a PNG down to its `--size` | Only a terminal that does not fit at its own font size is scaled, and it would then need ffmpeg, as no other PNG does. Scaling down by area keeps the text as sharp as a smaller size allows. |
| `--max-size` for a PNG | It only scales down, which blurs the text. `--size WxH` gives an exact size with the text drawn for it, and `--font-size` a smaller PNG. |

## Lessons Learned

- **Antialiased text gives most screens more than 256 colors.** Every sample with text came out as RGB. A palette pays off for screens of blocks and few glyphs: `nyancat` needs 15 colors and 1.5KB.
- **A still replayed the recording four times** (2026-11-26). With fit, the canvas came from the still's frame on the whole terminal, found by one replay and drawn by a second one up to it. The PNG then did both again on the canvas. Now one replay per canvas keeps a copy of the screen of each frame that may be the one shown, and a canvas that is the whole terminal reuses the first screen. A copy of a cell costs about what parsing a character does, so frames are copied only when copies of all frames there can be cost no more than the recording's output. The first version copied until that budget ran out and then replayed anyway, which made a typing cast such as `sl` slower than before. When the times never fall, the frame shown is known once the next event comes after the time, and that one frame is always copied. The final PNG of nyancat went from 105ms to 71ms, matrix from 291ms to 238ms, and demo from 107ms to 96ms, and a still SVG of matrix from 158ms to 138ms (AOT, Windows 11, median of 5, byte-identical). A test compares the still screen with the frame that the old way picks and draws, for many times and canvases.
- **A PNG had no `--size`** (2026-12-03). Scaling was left out because a scaled PNG blurs its text. Since 2026-12-01 `--size WxH` draws the text larger instead of scaling it, so that reason no longer held. A user who makes still images for blog posts and link previews, which ask for sizes such as 1200×630, chose the other tool for this alone. The PNG now takes `--size` as an mp4 does.
- **A still at a step's id had a grey cursor** (2026-12-03). A step's id names the moment its output ends, when the cursor waits alone on the line below, before the next prompt. `--at end` has no cursor, since the recording hides it after the last output. A still at an id now leaves the cursor out, so the image shows the result, and fit no longer keeps the cursor's empty row. A time in seconds keeps the cursor, since it may show typing.
- **A time past the end was silent** (2026-12-03). `--at 99` on a recording of 12 seconds gave the final screen without a word, so a mistyped time or a recording that became shorter went unnoticed. A warning now names the end. It is not an error, because a large number is a known way to get the final screen.
- **The filter was chosen for each byte** (2026-11-27). An RGB PNG tries the five filters on each row and keeps the one with the smallest sum. One loop for all five picked the filter's formula for each byte, which took 19ms of the 36ms needed to encode a 1044×626 frame. A loop for each filter brings encoding to 22ms, with the same bytes (in process, median of 7). A test compares each filter's bytes and sum with the old loop.

## Cross-Document Notes

- [spec_cli.md](spec_cli.md) — `--format png`, the `png` subcommand, `--at`, `--size`, `--font-file`, and their errors.
- [spec_svg.md](spec_svg.md) → Still SVG — the same screen as an SVG.
- [spec_mp4.md](spec_mp4.md) — the rasterizer, fonts, window chrome, and background that the PNG shares.
