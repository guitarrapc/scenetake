# mp4 Output Specification

Status: **Implemented**

## Motivation

Full-screen TUIs (`matrix`, `btop`) redraw most cells every frame. SVG size grows with changed cells × frames. GIF has 256 colors and 10ms frame delays. Both get too large to share.

| Recording | SVG | GIF (agg) | mp4 |
|---|---|---|---|
| `matrix --fps 60`, 200×60, 7.5s | 17.0MB | 19MB | 4.4MB, 2.8MB with `--max-size 1280x1024` |
| `samples/basic.cast` (typing) | **46KB** | 414KB | 83KB |

SVG stays the right format for typing demos in a README. mp4 is for heavy output and for sharing: X accepts H.264 mp4, not SVG.

| Destination | Limit |
|---|---|
| X video (API upload) | H.264 High, yuv420p, up to 60fps, up to 1280×1024, aspect ratio 1:3 to 3:1 |
| X GIF | 15MB, up to 1280×1080, up to 350 frames, up to 300M total pixels |
| GitHub attachments | Video: 10MB on free plans, 100MB on paid plans. Images and GIF: 10MB. |

Sources: [X media best practices](https://docs.x.com/x-api/media/quickstart/best-practices.md), [GitHub attachments](https://docs.github.com/en/get-started/writing-on-github/working-with-advanced-formatting/attaching-files).

No practical H.264 encoder exists for .NET, and Linux has no OS encoder. So scenetake draws the frames and pipes them to an external `ffmpeg`. ffmpeg is not linked, so its build does not affect scenetake's license or binaries.

## Scope

- **Entry points:** `--format mp4` on the scenario path, and the `mp4` subcommand for existing casts ([spec_cli.md](spec_cli.md)). The name `mp4` mirrors `svg`, so format names match subcommand names.
- **Output:** H.264 High profile, yuv420p, BT.709, constant frame rate, `+faststart`. No mp4 is committed to `samples/`, to avoid binary churn.
- **Rendering:** the VT emulator and cell color rules of [spec_svg.md](spec_svg.md). StbTrueTypeSharp (Unlicense OR MIT, pure C#, Native AOT safe) draws the glyphs.
- **Not supported:** font ligatures, audio, and codecs other than H.264.

## Rendering

### Timing

- Frame `k` shows the screen after every event with time ≤ `k / fps`. States shorter than one frame do not show.
- The video length is the SVG loop period: the final hold, `end-hold`, and `fade-out` included. `speed` works as in the SVG ([spec_svg.md](spec_svg.md#playback-speed)).
- `fade-out` blends each frame toward the same frame without the terminal's contents. The last frame is fully faded. `loop` does not apply.
- `--format mp4` renders the cast it wrote, so it equals `scenetake mp4` on that cast.
- As in the SVG, nothing shows before the first event, and a trailing blank alternate-screen restore is dropped. A cast with no events shows only the background.

### Layout

- **Cells:** SVG cell metrics rounded to whole pixels: width `font-size × 0.62`, height `font-size × 1.25`, baseline `font-size × 0.95`. At 16px that is 10×20.
- **Padding:** the SVG inner padding, in the theme background. Video has no alpha, so no transparent margin.
- **Even sizes:** width and height round up to even numbers for yuv420p.
- **Canvas:** the largest terminal size across resize events.
- **Size limits**, checked before the recording:
  - ffmpeg reads a raw frame only while (width + 128) × (height + 128) < 2^28, about 16000×16000. The error suggests a smaller `--font-size` or terminal. `--max-size` cannot help, because it scales after ffmpeg reads the frame.
  - x264 accepts at most 16384 pixels per side. The error suggests `--max-size`.
  - The ffmpeg limit applies after padding by `--size` or to 3:1. The error then suggests a `--size` nearer the terminal's shape, or says that the mp4 pads to 3:1 without `--size`.

### Colors and Cursor

Cell colors follow the SVG rules. The cursor is a block in the theme foreground at 50% opacity and follows DECTCEM.

### Fonts

- **Lookup order:**
  1. `--font-file`.
  2. Each installed family in `font-family`. `monospace` and `ui-monospace` mean the OS default monospace fonts.
  3. Fallbacks for CJK, symbols, braille, and emoji, for example:

     | OS | Fallbacks |
     |---|---|
     | Windows | BIZ UDGothic, Segoe UI Symbol, Segoe UI Emoji |
     | macOS | Hiragino, Apple Color Emoji |
     | Linux | Noto Sans CJK, Noto Color Emoji |

  Each character uses the first font that has it. A character that no font has draws as an outlined box.
- **Usable faces.** scenetake skips a face that stb_truetype cannot draw. Such a face has no outlines it reads (CFF2, bitmaps) and no color images, lacks `head`, `hhea`, or `hmtx`, or has no Unicode cmap (Symbol, Wingdings). A face of only color images, such as Noto Color Emoji, loads but draws emoji only. A symbolic link loads like its target.
- **Damaged faces.** stb_truetype reads tables without bounds checks, and a crash skips cleanup. scenetake checks offsets, the fields stb_truetype reads, and each `loca` entry, and skips a failing face. A glyph id past maxp's count reads as missing.
- **Rescan.** The render scans again after the steps, so fonts that `pre` or the steps install work. The check before `pre` still needs one font with outlines, so `pre` cannot install the only one.
- **`--font-file`** is an error when it has no face with outlines. A font of only color images does not count. It is also an error when a face it draws with (regular, bold, italic, bold-italic) fails to load. It does not fall back.
- **Files stay free.** Font files are memory-mapped. The check before `pre` keeps none open, and the render releases them when it ends. So `pre` and `post` can replace or delete a font. Windows refuses that for a mapped file.
- **The log** names the regular face of the first family whose regular face loads. When none loads, it names the first family.
- **Machine fonts.** An mp4 uses the fonts where scenetake runs, unlike an SVG. `--font-file` pins the font.
- **Bold and italic** use real faces when they exist. Synthetic bold draws the glyph again, shifted right by 1/24 of the font size (as FreeType does). Synthetic italic slants the rows. Variable fonts always use synthetic bold, because stb_truetype draws only their default instance.
- **Procedural glyphs:** box drawing (U+2500–U+257F, except diagonals), block elements (U+2580–U+259F), and braille (U+2800–U+28FF) are shapes that reach the cell edges. Font glyphs leave gaps between rows at a 1.25 line height. Lines are clipped to the cell at tiny font sizes.
- **Soft font glyphs** (DECDLD, [spec_svg.md](spec_svg.md) → Soft fonts) are stretched to the cell. A pixel's alpha is the share of its area that glyph pixels cover, so no stroke is lost. They have no bold or italic.

### Color emoji

Emoji draw in color, as browsers draw them in the SVG, in mp4, GIF, and PNG. scenetake bundles no emoji font and reads each OS emoji font's format:

| OS | Font | Color format |
|---|---|---|
| Windows 11 | Segoe UI Emoji | COLR version 1 (gradients) |
| macOS | Apple Color Emoji | sbix (PNG) |
| Linux | Noto Color Emoji | CBDT (PNG) |

Another font in `font-family` or `--font-file` with one of these formats, or COLR version 0, draws in color. Without a color font, emoji draw as outlines.

- **Presentation**, as in browsers: with U+FE0F, or when Emoji_Presentation is set (😀, ✅), the first font that has the character in color draws it. Earlier outline-only fonts, such as Segoe UI Symbol, are passed over. With U+FE0E, the first outline draws it. Other characters (❤, ☺) come from the first font that has them, in color if it has color.
- **Size:** scaled to the font size, centered, and never wider than its cells. A bitmap font uses the smallest strike at least as large as the font size, else the largest. An image that fails to decode falls back to the next font or the outline.
- **Keycaps** (1️⃣, #️⃣, *️⃣) join through GSUB ligatures, or through `morx` when a font has no GSUB, as Apple Color Emoji does. ZWJ sequences, skin tones, and flags are not joined.
- **Colors** stay the emoji's own in every theme, except a COLR layer in the text color, which takes the theme foreground. No synthetic bold or italic.
- **Limits:** COLR blend modes other than Porter-Duff, SCREEN, and MULTIPLY draw as SRC_OVER. Variable COLR glyphs draw their default instance. sbix JPEG and TIFF are not read. `morx` runs only default-on noncontextual, contextual, and ligature subtables. A damaged `morx` joins nothing, and the first character draws alone. A text-default emoji (🌡, ☑) without U+FE0F takes one cell. The window title draws emoji as outlines.
- **Damaged color data** falls back to the outline. Examples: bad ids or offsets, paints that refer to themselves, nesting past 64, over 10,000 paints per glyph, or bad PNG data. Emoji PNGs have a limit of 1024 pixels per side and 16 MiB compressed.

### Window chrome

`--window macos|windows` (or `st:window`) draws the SVG title bar above the terminal:

- **Same as the SVG:** a 34px bar (the Windows Terminal tab row on Windows). Its color follows the light or dark theme background, not `--background`. macOS traffic lights go left, Windows buttons right. Sizes are fixed pixels, except under `--size WxH` ([Exact size](#exact-size)).
- **Title:** the SVG title's text, size, color, place, and cut ([spec_svg.md](spec_svg.md) → Window title, background, margin, and padding). It draws in the first installed family of the SVG title's font list (bold on macOS), each glyph at its own width. With none of those families installed, the fallback fonts draw it.
- **Without a background:** no margin, shadow, rounded corners, or outer border, because video has no transparency. The bar is flush with the top edge. `--margin` does not apply.
- **On a background:** the window is `margin` pixels in (default 32). It has the SVG's border, rounded corners, macOS edge line, and shadow (10px down, deviation 14, up to 45% darker).
- The bar spans the full canvas width and does not follow resize events.

### Background

`--background` (or `render.background`, or `st:background`) fills the frame around the window:

| Value | Drawn |
|---|---|
| One color | That color |
| 2–4 colors | A gradient from top-left to bottom-right. A pixel's place is (x/width + y/height) / 2. |
| An image file | Decoded by ffmpeg, scaled to cover the frame, centered, and cropped (`xMidYMid slice`) |

### Translucent window

`--opacity` and `--blur` (or `render.*`, `st:*`) work as in the SVG ([spec_svg.md](spec_svg.md) → Translucent window: opacity and blur). The theme background of the window and title bar blends over the background. Text, border, buttons, cursor, and program-set cell backgrounds stay opaque. The blur is Gaussian, with edge pixels repeated and values in sRGB. Without a background the window is opaque.

### Downscaling

`--max-size WxH` fits the video inside `W×H`, keeps the aspect ratio and even sizes, and never enlarges. Frames are drawn at the normal font size, then scaled down with lanczos.

### Exact size

`--size WxH` makes the video exactly `W×H`, such as 1920×1080, which editors and clip tools expect. A terminal moves in whole cells, so it rarely lands on such a size. Text and window grow to fill it.

- **As large as it fits.** The text takes the largest whole font size, from 16px, at which the terminal fits. Chrome, padding, margin, shadow, and blur grow by the same scale. Nothing is scaled up after drawing, so edges stay sharp. 80×24 in 1920×1080 draws at 35px.
- **Limits.** At most 8 times the size, which is 128px. A `font-size` below 16 keeps the text smaller than the chrome. When the terminal fits at 16px, a larger `font-size` leaves the frame to set the scale.
- **The rest** is theme-background padding around the centered terminal. An odd pixel goes right or below. The title bar stays at the top and spans the frame. On a background, the window stays centered.
- **Too large at 16px:** drawn at `font-size`, padded to the frame's shape, and scaled down with lanczos.
- **Errors:** an odd `W` or `H`, and `--size WxH` with `--max-size`. yuv420p needs even sides, and an odd side is not rounded, because the output must be the size asked for.
- **Render only.** Columns and rows stay as recorded, so `--size` works on existing casts. scenetake draws the padding, so it is exactly the theme background.
- **Matching clips** need the same frame size and sizing options, and `fit: none` to match columns and rows.
- **A PNG** takes `--size` with the same layout, may have odd sides, and scales down by area ([spec_png.md](spec_png.md) → Size).

### Shape

`--size W:H` (such as `16:9`, `9:16`, `1:1`) pads the video to that shape at the terminal's own size, centered as `--size WxH` pads. Nothing is scaled. 820×108 becomes 820×462 at `16:9`. Sites ask for a shape, not pixels.

- The padded side rounds up to even, so the shape is off by less than 2 pixels.
- `--max-size` then scales the padded frame: `--size 16:9 --max-size 1280x1024` fits X.
- The shape wins over the 3:1 rule below: `--size 5:1` gives 5:1.
- A GIF takes it too.
- Each side is a whole number, `1`–`16384`. `2.39:1` is an error: use `239:100`.
- `size: 16:9` needs no quotes in YAML. YAML 1.2 has no base-60 numbers.

### Shape for video sites

Without `--size`, an mp4 wider than 3:1 is padded to 3:1, and one taller than 1:3 to 1:3, as `--size` pads. 820×108 becomes 820×274. `--max-size` then scales it. A GIF, a PNG, and an SVG keep the terminal's shape.

- **Why.** `fit: height`, the default, makes a short demo a strip, such as 6.7:1. X asks for 1:3 to 3:1, and players draw a strip small.
- **Why padding, not rows.** A card is centered in the rows kept ([spec_scenario.md](spec_scenario.md) → Card steps), so extra rows would move it up.
- **Why 3:1, not 16:9.** 3:1 is X's edge, so most demos keep their size. `--size 16:9` gives 16:9.
- **Why not GIF.** A GIF goes into a page, where a strip fits.

## Encoding

| Setting | Value | Why |
|---|---|---|
| Codec | libx264, High, yuv420p | X requires it, and it plays everywhere. |
| Quality | `--crf`, default `23`, range `1`–`51` | x264's default. `0` is rejected: it writes High 4:4:4 Predictive, which X and many players reject. |
| Preset | `slower` | Smaller than `slow` at equal or higher SSIM. `veryslow` was larger on typing and slower. |
| Psychovisual tuning | Off (`-psy 0`) | Terminal frames are flat color and sharp text. Off is smaller at equal SSIM. |
| Motion search range | 128 pixels (`merange`) | A scroll moves text by whole rows (20 pixels at 16px), past `slower`'s 16. TUIs repeat characters elsewhere on screen. 15–45% smaller. |
| Keyframes | At most every 30 seconds | A keyframe codes the whole screen. At x264's 250 frames, one was 21% of a typing demo. 30 seconds keeps seeking cheap. |
| Scene cuts | Threshold 10 (`scenecut`, default 40) | At 40, output that scrolls starts a keyframe, though most of the screen only moved. |
| Keyframes at screen switches | Forced on the first non-blank frame after the alternate screen is entered or left. At least 1 second apart, at most 1000 per video. | Threshold 10 drops some full-screen changes, most under `--size` padding. A TUI can enter one frame before it draws. The spacing stops a flipping program from making every frame a keyframe. The limit fits Windows' 32767-character command line. |
| Reference frames | 8, capped to level 5.2 | Level 6.0 is missing on many phone and TV decoders. 4K gets 5. |
| Frame rate | `--fps`, default `30`, max `60`. With `speed` above 1, default 30 × speed, up to 60. | Smooth for terminals, and 28% smaller than 60fps on matrix. |
| Color | BT.709 conversion and tags | ffmpeg's default BT.601 without tags shifts theme colors in BT.709 players. |
| Container | mp4, `+faststart` | Playback and upload processing start before the file arrives in full. |

## ffmpeg

- **Locating ffmpeg.** `SCENETAKE_FFMPEG` names the binary. Otherwise scenetake uses `ffmpeg` on `PATH` and skips relative entries such as `.`. A background image is decoded with `-nostdin`, so ffmpeg does not read scenetake's stdin.
- **Required encoder.** scenetake checks for libx264 before rendering, because some builds lack it (Fedora's `ffmpeg-free`, BtbN's LGPL builds). An ffmpeg that does not answer in 15 seconds is an error. The error ends with "Install ffmpeg with libx264, or set `SCENETAKE_FFMPEG` to its path." For a GIF or a PNG background, it leaves out "with libx264". The README has the install commands.
- **Output path.** The output folder must exist, and the output must be neither a directory nor the input. The scenario path checks before and after `pre` ([spec_cli.md](spec_cli.md) → Output Paths).
- **Earlier output** is deleted when encoding starts, so a failed encode or Ctrl+C never leaves an old video. Font and frame-size errors found before rendering keep it.
- **Partial files.** scenetake encodes to `.<output name>.<id>.partial` in the output folder and renames it on success. On failure or Ctrl+C it stops ffmpeg and deletes the file. A crash inside stb_truetype can still leave one. Ctrl+C exits about one second later with 130 on Unix or `0xC000013A` on Windows.

## Failure Behavior

### Scenario path (`--format mp4`)

| Phase | On failure |
|---|---|
| Output path (folder only without `pre`), ffmpeg, libx264, font, or frame size | Before `pre`: error, nothing recorded, exit `1` |
| `pre` | Unchanged ([spec_pre_post.md](spec_pre_post.md)) |
| Output check after `pre`, or cast write | Error. `post` runs. Exit `1`, or the failing `post` command's code. |
| mp4 render or encode | Cast kept, no `.mp4`, earlier one deleted, exit non-zero, `post` runs |
| Ctrl+C while encoding | Cast kept, no `.mp4` or temporary file, ffmpeg stopped, `post` does not run |

### `mp4` subcommand

| Situation | Behavior |
|---|---|
| Output is the input file | Error before reading. The input is never modified. Exit `1`. |
| Cast errors | As `svg`: a missing cast keeps an earlier `.mp4`, an unreadable cast deletes it |
| ffmpeg or libx264 missing, output folder missing, output a directory | Error, exit `1` |
| Font not found, frame over the size limits | Error with a suggestion, earlier `.mp4` kept, exit `1` |
| Encode failure | Error with the end of ffmpeg's stderr, no output file, exit `1` |
| Ctrl+C while encoding | No output or temporary file, ffmpeg stopped |

## Testing

| Suite | Guards | Needs |
|---|---|---|
| Render | Layout, glyphs, sizing, window. A frame drawn after others equals that frame drawn alone. | An installed font, else skipped |
| ffmpeg | Option rules, failures, no leftover files, outputs never replace the input (also through links), `ffprobe` checks of real encodes | `SCENETAKE_BIN`, `ffmpeg`, `ffprobe` |
| Color emoji | Presentation, the three color formats, keycaps | macOS CI requires Apple Color Emoji to draw in color and join keycaps |
| Scenario render | `--format mp4` equals the `mp4` subcommand on the written cast | `SCENETAKE_BIN`, `ffmpeg` |

A Linux CI job (`Ffmpeg` category) runs real encodes with static ffmpeg 7.0.2 from eugeneware/ffmpeg-static, pinned by digest. `apt-get install ffmpeg` can exceed the 10-minute job limit.

## Alternatives Not Chosen

| Idea | Why not |
|---|---|
| Built-in encoder, no ffmpeg | No managed H.264 encoder. Linux has no OS encoder. |
| HEVC, AV1, VP9, WebP, AVIF | No clear size win, slower, and X requires H.264. |
| yuv444 | Larger, and many players reject it. |
| GIF from ffmpeg | Larger than agg, with the same GIF limits. |
| `-tune animation` or `stillimage` | No consistent gain. |
| Fallback encoder (`libopenh264`) | No CRF mode. Fedora's build may be a stub. |
| Install commands in the error and `--help` | They change per OS and over time. The README keeps them. |
| Bundled ffmpeg | libx264 needs a GPL build of about 85MB with its source. No macOS or musl builds. |
| Named presets | `--max-size 1280x1024` covers X. |
| Pixel size that picks columns and rows | Pixels depend on font, chrome, and format, so a render option would change the recording. |
| Scaling up to fill `--size` | Blurs text. |
| Text below 16px to fit `--size` | stb_truetype does not hint. Small text is less legible than scaled-down text. |
| `font-size` as the text size in `--size WxH` | A README value such as 12 is tiny in the frame. |
| Fractional font sizes | Cells are whole pixels, so padding stays. |
| ffmpeg `pad` filter | Cannot widen the title bar. Its color comes from ffmpeg's conversion. |
| A separate `aspect` key | `size` with `WxH` or `W:H` keeps one rule. |
| Exact ratios padded on both sides | Pad far more for under 2 pixels. |
| `size: none` | Not asked for. A strip belongs in a GIF or an SVG. |
| Several formats per run | Run the other subcommand on the cast. |
| Frame rate from the recording | Fixed 30fps is smaller and smooth. |
| A bundled font | 0.3–0.6MB per face. `--font-file` pins one. |
| A bundled emoji font | Noto Color Emoji is 11MB. |
| COLR version 0 only | One solid color per shape, no gradients. |
| An image library for emoji PNGs | License or native-library cost, for an inflate and five filters. |
| Joined ZWJ, skin tones, flags | One glyph would cover cells that the terminal keeps apart. |
| Exhaustive motion search (`esa`, `tesa`) | Not smaller for the time. |
| A wider motion search (192 or 256) | Much slower. Typing gained under 1%. |
| 16 reference frames | Much slower. Typing was larger at equal SSIM. |
| No scene cuts, or threshold 15 or 20 | Mixed, or less saving than 10. |
| Other x264 options | `subme 11`: 2–4% smaller at 1.2× the time. AQ, deblocking, B-frames, lookahead: within 3% or mixed. No macroblock tree: 16–27% larger. |
| Dropping duplicate frames | Loses the final hold. Editors expect a constant frame rate. |
| Fewer x264 threads | Slower. Machines with many threads usually have the memory. |
| yuv420p conversion in scenetake | Must match ffmpeg's BT.709 conversion exactly. |

## Lessons Learned

- **Ctrl+C reaches ffmpeg too.** After the handler returns, the process ends without running `finally`. So the handler stops ffmpeg and deletes the partial file.
- **A Scoop shim** exits before ffmpeg releases the file, so the delete retries for up to 3 seconds.
- **`FileInfo` on a symbolic link** gives the link's size. Table checks take the size from the opened file. Ubuntu ships fonts as links.
- **Reading ffmpeg's stdout to the end** blocks until it exits. The probe reads it asynchronously and closes stdin.
- **Pixel tests on installed fonts** hold only for fonts already tried.
- **Apple Color Emoji has no GSUB.** Only the installed font shows this, not generated fonts.
- **`more >nul` on Windows** stops reading after about 65,500 lines. Test ffmpeg stand-ins drain stdin with PowerShell.
- **SIGINT tests:** a non-interactive shell starts background jobs with SIGINT ignored. Use `set -m`. Windows Ctrl+C is too fragile for CI.
