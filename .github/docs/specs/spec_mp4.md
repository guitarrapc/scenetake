# mp4 Output Specification

Status: **Implemented**

## Motivation

Full-screen TUIs (`matrix`, `btop`, banner animations) redraw most cells every frame. SVG is a lossless, symbolic format whose size grows with changed cells × frames, and GIF is limited by its 256-color palette and 10ms frame delays. Both get too large to share.

| Recording | SVG | GIF (agg) | mp4 |
|---|---|---|---|
| `matrix --fps 60`, 200×60, 7.5s | 17.0MB (117MB before the encoding work in spec_svg.md) | 19MB | 4.4MB; 2.8MB with `--max-size 1280x1024` |
| Same, 384×108 (4K frame) | 53.2MB (455MB before) | — | 14.9MB |
| `samples/basic.cast` (typing) | **46KB** | 414KB | 83KB |
| `samples/git.cast` (typing) | **31KB** | — | 147KB |

X (Twitter) accepts H.264 mp4, not SVG. SVG stays the right format for typing demos embedded in a README. mp4 is for heavy output and sharing.

Where recordings get shared (checked 2026-10-29):

| Destination | Limit |
|---|---|
| X video (API upload) | H.264 High profile, yuv420p, up to 60fps, up to 1280×1024, aspect ratio 1:3 to 3:1 ([Shape for video sites](#shape-for-video-sites), checked 2026-11-23) |
| X GIF | 15MB, up to 1280×1080, up to 350 frames, up to 300M total pixels |
| GitHub attachments | Video (mp4, mov, webm): 10MB on free plans, 100MB on paid plans. Images and GIF: 10MB. |

Sources: [X API: Media best practices](https://docs.x.com/x-api/media/quickstart/best-practices.md), [GitHub Docs: Attaching files](https://docs.github.com/en/get-started/writing-on-github/working-with-advanced-formatting/attaching-files).

No practical H.264 encoder exists for .NET, and operating-system encoders differ per platform; Linux has none. scenetake therefore draws frames itself and pipes them to an external `ffmpeg`. ffmpeg runs as a separate program and is not linked, so scenetake's license and binaries are unaffected by the ffmpeg build.

## Scope

- **Entry points:** `--format mp4` on the scenario path and the `mp4` subcommand for existing casts. CLI details: [spec_cli.md](spec_cli.md).
  - The name `mp4` mirrors `svg`, so format names match subcommand names and leave room for `webm` or `gif` later. `video` was considered.
- **Samples:** no mp4 files are committed to `samples/`, because every regeneration would add binary churn.
- **Output:** H.264 High profile, yuv420p, BT.709, constant frame rate, `+faststart`.
- **Rendering:** the same VT emulator and cell color rules as [spec_svg.md](spec_svg.md). Glyphs are drawn by StbTrueTypeSharp (Unlicense OR MIT, pure C#, works under Native AOT).
- **Window chrome:** `--window macos|windows` draws the SVG title bar and buttons ([Window chrome](#window-chrome)).
- **Color emoji** come from the operating system's emoji font, as a browser draws them in the SVG ([Color emoji](#color-emoji)).
- **Not supported yet:**
  - font ligatures (such as `=>` in Fira Code) and audio
  - codecs other than H.264

## Rendering

### Timing

- Frame `k` shows the screen after every event with time ≤ `k / fps`. States shorter than one frame are not shown.
- The video length is the SVG loop period, so it includes the final hold, `end-hold` when set, and `fade-out`. With `speed`, the events play on the sped-up timeline before the hold and the fade are added, as in the SVG ([spec_svg.md](spec_svg.md#playback-speed) → Playback speed). A GIF follows the same timeline.
- `fade-out` blends each frame after the hold toward the same frame without the terminal's contents: its background, the window, and `background`, drawn once when the fade starts. A frame stands for the time up to the next one, so the last frame is fully faded. The screen does not change during the fade, because it follows the last event. `loop` does not apply: whether an mp4 plays again is the player's choice.
- Like the SVG, `--format mp4` renders the cast it just wrote, so it gives the same file as `scenetake mp4` on that cast with the same options.
- Like the SVG, nothing is shown before the first event, not even the cursor. A cast with no events differs: its SVG shows the cursor throughout, while the mp4 shows only the background.
- Like the SVG, a trailing blank alternate-screen restore is dropped, so a TUI recording ends on the app's last screen.

### Layout

- **Cells:** the SVG cell metrics rounded to whole pixels: width `font-size × 0.62`, height `font-size × 1.25`, baseline `font-size × 0.95`. That is 10×20 with a baseline of 15 at 16px.
- **Padding:** the SVG inner padding, filled with the theme background. There is no transparent outer margin, because video has no alpha.
- **Even sizes:** width and height are rounded up to even numbers, because yuv420p requires it.
- **Canvas:** the largest terminal size across resize events, as in the SVG.
- **Size limits:** two limits come from ffmpeg and x264, and both are checked before recording.
  - ffmpeg accepts a raw frame only while (width + 128) × (height + 128) is below 2^28, about 16000×16000. A 512×512 terminal is within it at `--font-size 36` and over it from 37. The error suggests a smaller `--font-size` or terminal size. `--max-size` cannot help, because it scales the frame after ffmpeg reads it.
  - x264 accepts at most 16384 pixels on each side of the encoded video. 512 columns are 15904 pixels wide at `--font-size 50` and 16416 from 51. `--max-size` scales the video below the limit, and the error suggests it.
  - With `--size`, the ffmpeg limit applies to the padded frame ([Exact size](#exact-size)). A terminal far from the frame's shape can pass it: 512×1 at `--font-size 50` is 15934×89 there, which `--size 16x16384` pads to 15934×16316416. The error suggests a `--size` closer to the terminal's shape.
  - The padding to 3:1 ([Shape for video sites](#shape-for-video-sites)) counts too. 512×1 at `--font-size 128` is about 40000 pixels wide, within the limit as a strip and over it padded to a third of that in height. The error suggests a smaller `--font-size` or terminal size, and says the mp4 pads to 3:1 without `--size`.
  - So does `--size W:H` ([Shape](#shape)). A shape far from the terminal's can pass the limit, such as `1:16384` on an 820×108 frame, over 13 million pixels tall. The error names the shape and suggests one closer to the terminal's.

### Colors and Cursor

- Cell colors use the same rules as the SVG: reverse video, and bold and faint intensity.
- The cursor is a block in the theme foreground at 50% opacity, following DECTCEM.

### Fonts

- **Lookup order:**
  1. `--font-file`, if given.
  2. Each family in `font-family` that is installed. The generic `monospace` and `ui-monospace` mean the operating system's default monospace fonts.
  3. Fallbacks for CJK, symbols, braille, and emoji (for example BIZ UDGothic, Segoe UI Symbol, and Segoe UI Emoji on Windows, Hiragino and Apple Color Emoji on macOS, Noto Sans CJK and Noto Color Emoji on Linux).

  Each character uses the first font that has it, except an emoji, which uses the first font that has it in color ([Color emoji](#color-emoji)). Characters no font has draw as an outlined box.
- **Installed fonts** are found by reading only each file's headers. A file is skipped when it cannot be read or one of its tables lies outside the file. A face is skipped when stb_truetype could not use it:
  - it has no outlines stb_truetype draws (CFF2, or bitmaps in black and white) and no color images, or no `head`, `hhea`, or `hmtx` table. A face of only color images, such as Noto Color Emoji, draws emoji and nothing else.
  - its cmap has no Unicode subtable (symbol fonts such as Symbol and Wingdings).

  The render scans again when it starts, after the steps, so a font that `pre` or the steps install is used. The check before `pre` still needs one usable font, so `pre` cannot install the only one. A font reached through a symbolic link loads like the file it points to.
- **Loading a face** checks what stb_truetype reads without bounds checks: the fields it reads from `head`, `hhea`, and `maxp`, the lengths of `hmtx` and `loca`, and every `loca` entry against the end of `glyf`. A face that fails is skipped like a missing one. A glyph id from the cmap at or past maxp's glyph count reads as missing. Damaged glyph outlines and cmap subtables are not checked otherwise.
- **`--font-file`** is an error when the file has no usable face (a font of only color images, such as Noto Color Emoji, draws no text and is not one), or when any face it would draw with (regular, bold, italic, bold-italic) fails to load, instead of falling back to another font. That check does not keep the file mapped, so a `pre` command can replace the font file. The render releases every font file it loaded when it ends, whether it succeeds or fails, so `post` can replace or delete them too.
- **Memory.** Font files are memory-mapped, so a face is never read whole. Loading reads the table directory, the fields it checks, every `loca` entry, and the cmap encoding records, plus the header and indexes of a CFF face. A glyph lookup reads only what it touches.
- **The log** names the regular face of the first family in the chain whose regular face loads. A family whose regular file fails the load checks draws no regular text, so it is passed over. When no regular face loads, the log names the first family.
- **mp4 depends on the machine.** The same cast renders with the fonts installed where scenetake runs, whereas an SVG uses the viewer's fonts. Pass `--font-file` to pin the font.
- **Bold and italic** use real faces when the family has them. Otherwise they are synthesized: bold draws the glyph again, shifted right by a 24th of the font size (as FreeType does), and italic slants the rows. Variable fonts always use synthetic bold.
- **Procedural glyphs:** box drawing (U+2500–U+257F, except the diagonals), block elements (U+2580–U+259F), and braille (U+2800–U+28FF) are drawn as shapes that reach the cell edges.
- **Soft font glyphs** (DECDLD, [spec_svg.md](spec_svg.md) → Soft fonts) use no font. Their bitmap is stretched to the cell, and each pixel's alpha is the share of its area the glyph's pixels cover. A 12×24 matrix in a 10×20 cell keeps every stroke, where picking the nearest glyph pixel would drop whole rows and columns. They have no bold or italic form.

### Color emoji

Emoji draw in their own colors, as a browser draws them in the SVG. mp4, GIF, and PNG share this.

- **Fonts.** The operating system's emoji font draws them. No emoji font is bundled.

  | OS | Font | Color format |
  |---|---|---|
  | Windows 11 | Segoe UI Emoji | COLR version 1: shapes filled with colors and gradients |
  | macOS | Apple Color Emoji | sbix: PNG images |
  | Linux | Noto Color Emoji | CBDT: PNG images |

  Another font in `font-family` or `--font-file` with one of these formats (or COLR version 0) draws in color too. A machine without a color font draws emoji as outlines, as before.
- **Emoji or text.** A character follows its Unicode presentation, as browsers do:
  - With U+FE0F after it, or when it is an emoji by default (Unicode's Emoji_Presentation, such as 😀 or ✅), it comes from the first font in the chain that has it in color. A font earlier in the chain that has only its outline, as many monospace and symbol fonts do, is passed over.
  - With U+FE0E after it, it is the outline from the first font that has one. A font of only images, such as Noto Color Emoji, draws nothing then.
  - Any other character, such as ❤ or ☺ without a selector, comes from the first font that has it, in color when that font has color for it.
- **Size and place.** Like an outline, the emoji is scaled to the font size and centered on its advance in its cells. One wider than its cells is scaled down to fit them, so it never covers the next cell. Among strikes with a PNG record for the glyph, the renderer uses the smallest strike at least as large as the font size, or the largest available strike if all are smaller. It decodes the selected image and falls back to the next font or to an outline if decoding fails.
- **Keycaps.** 1️⃣, #️⃣, and *️⃣ join into one glyph through the font's ligatures, so the key is drawn around the digit. The ligatures come from GSUB, or from `morx` in a font without GSUB, such as Apple Color Emoji. A font with both uses GSUB, as HarfBuzz does, and so the browsers that show the SVG through it. ZWJ sequences, skin tones, and flags are not joined, because the terminal gives each of their emoji a cell of its own, and most terminals show them apart too.
- **Colors.** An emoji keeps its own colors in every theme and in every cell color. A COLR layer in the text color takes the theme's foreground.
- **Bold and italic** are not synthesized on an emoji, as a browser does not synthesize them either.
- **Not drawn as the font means:**
  - COLR blend modes other than the Porter-Duff ones, SCREEN, and MULTIPLY draw as normal (SRC_OVER). Variable COLR glyphs draw their default instance. Segoe UI Emoji uses neither.
  - sbix images in JPEG or TIFF are not read. Apple Color Emoji has PNG images.
  - `morx` runs only the subtables its chain turns on by default, and only noncontextual, contextual, and ligature ones. Rearrangement and insertion subtables are skipped: Apple Color Emoji turns them on only through features that are off by default. A damaged `morx` joins nothing, and the first character is drawn alone.
  - An emoji that is text by default, such as 🌡 or ☑, takes one cell without U+FE0F, as in a terminal, and is scaled down into it.
  - The window title draws emoji as outlines.
- **A damaged color table** falls back to the outline when available. Examples include out-of-range glyph IDs or table offsets, paints that refer to themselves, nesting deeper than 64, more than 10,000 paints for one glyph, and unreadable PNG data. Emoji PNGs are limited to 1024 pixels on a side and 16 MiB of compressed image data.

### Window chrome

`--window macos` and `--window windows` (or `st:window` in the cast header) draw the SVG title bar above the terminal:

- **Same geometry and colors as the SVG:**
  - a 34px bar, with a separator line on macOS, and on Windows the Windows Terminal tab row with the same tab, icon, and glyphs;
  - the bar color follows the light or dark terminal background;
  - macOS has three traffic-light circles on the left, Windows the minimize, maximize, and close glyphs on the right;
  - sizes are fixed pixels and do not scale with `font-size`, except in a `--size WxH` frame, which enlarges them with the text ([Exact size](#exact-size)).
- **Title:** the same text, font size, color, place, and cut as the SVG's ([spec_svg.md](spec_svg.md) → Window title, background, margin, and padding). Its glyphs come from the first installed family of the SVG title's font list, bold on macOS: Segoe UI on Windows, Helvetica Neue on macOS unless SF Pro is installed, and usually DejaVu Sans on Linux. Each glyph takes its own width, and a centered title is centered by the width it draws, as the SVG's `text-anchor` does. With none of those families installed, the fallback fonts draw it.
- **Without a background:** the SVG's outer margin, drop shadow, rounded corners, and outer border are left out. Video has no transparency, so the margin would need some made-up background color. The bar instead runs flush with the top edge of the frame, the way terminal recorders usually draw a window bar. `--margin` has nothing to show and does not apply.
- **On a background:** the window stands `margin` pixels in (32 by default), with the SVG's 1-pixel border and rounded corners, anti-aliased, the dark macOS edge line, and the SVG's shadow: the window's shape 10 px down, blurred with a deviation of 14, darkening the background by up to 45% outside the window. The shadow is drawn once per video, with the background. A changed row is drawn again from the frame as first drawn, so the edge line and the rounded corners stay.
- **Resizing:** the bar spans the full canvas width and does not follow terminal resize events.

### Background

`--background` (or `render.background`, or `st:background` in the cast header) fills the frame around the window, as in the SVG:

| Value | Drawn |
|---|---|
| One color | That color |
| 2–4 colors | A gradient from the top-left corner to the bottom-right one. A pixel's place on it is (x/width + y/height) / 2, as in the SVG's gradient in bounding-box units. |
| An image file | Decoded by ffmpeg to the frame size: scaled to cover it and cropped to it, centered, as the SVG's `xMidYMid slice` does |

The background is drawn once per video and copied into each frame before the window.

### Translucent window

`--opacity` and `--blur` (or `render.opacity` and `render.blur`, or `st:opacity` and `st:blur` in the cast header) work as in the SVG ([spec_svg.md](spec_svg.md) → Translucent window: opacity and blur):

- **Blended:** the theme background inside the window and the title bar, over the background at the opacity. The border, buttons, title, text, cursor, and cell backgrounds the program set stay opaque. Without a background the window is opaque.
- **Blur:** a Gaussian blur of the background inside the window's box, done once per video. Edge pixels repeat outward and values blur as stored (sRGB), as the SVG's filter is set to.
- **A changed row** is drawn again over the window as it was first drawn, with the background showing through, instead of being filled with the theme background.

### Downscaling

`--max-size WxH` fits the video inside `W×H`, keeping the aspect ratio and even sizes, and never enlarges it. Frames are drawn at the normal font size, then scaled down with a lanczos filter.

### Exact size

`--size WxH` makes the video exactly `W×H`. Video editors and tools that join clips expect one frame size, such as 1920×1080. A terminal's size moves in whole cells, 10×20 pixels at 16px, so it rarely lands on such a size by itself: 190×53 is 1920×1068.

- **Everything is drawn as large as it fits.** The text takes the largest whole font size, from 16px, with which the terminal fits the frame, and the window's chrome, padding, and margin are enlarged as much: the title bar with its title, buttons, and lines, the corners, the border, the shadow, and the blur. 80×24 in 1920×1080 is drawn at 35px, 2.19 times its size, and with macOS chrome at 33px with a bar of 70. Nothing is scaled up after it is drawn, so text and edges stay sharp.
- **`font-size`** below 16 keeps the text smaller beside the chrome and padding. When the terminal fits at 16px, larger values leave the frame to set the scale of the text and chrome together.
- **At most 8 times** the terminal's size, which is 128px, the largest `font-size`, from 16px. A 1×1 terminal does not fill the frame. The shadow's blur takes longer the more it is enlarged.
- **What is left** is padding in the theme background, with the terminal centered. An odd spare pixel goes to the right or below. 190×53 fits at 16px and no larger, and gets 6 pixels above and 6 below.
- **A larger terminal**, one that does not fit at 16px (or at a smaller `font-size`), is drawn at `font-size`, padded to the frame's shape, then scaled down to `W×H` with lanczos, as with `--max-size`. At a `font-size` over 16 its chrome is larger as much. 200×60 (2020×1208) is padded to 2148×1208 and scaled to 1920×1080; the text area ends up 1806 pixels wide with about 57 pixels on each side.
- **Window chrome:** the title bar stays at the top edge and spans the frame. The padding goes around the terminal below it, so no strip of background appears above the bar.
- **With a background:** the window, with its margin, is enlarged, stays centered, and the frame shows more background around it. A larger `margin` makes the window smaller in the frame. 10×3 at 16px with macOS chrome is a 120×102 window, 32 pixels in: in 368×332 it is 240×204, 64 pixels in.
- **Even sides:** yuv420p needs even sides. An odd `W` or `H` is an error rather than rounded, because the output must be the size asked for.
- `--size WxH` and `--max-size` are an error together: `--size WxH` already sets the output size.
- **Render only.** The terminal's columns and rows stay as recorded, and the program sees the same terminal. `--size` works on existing casts through the `mp4` subcommand.
- The padding is drawn into scenetake's frames, not added by ffmpeg, so it is exactly the theme background and the title bar can span it.
- **Matching text sizes across clips.** Use the same frame size and sizing options, including the window chrome, padding and margins. Set `fit: none` to keep matching recorded columns and rows.
- **A PNG** takes `--size` too, laid out the same way, and may have odd sides. Its scaling down is by area, without ffmpeg ([spec_png.md](spec_png.md) → Size).

### Shape

`--size W:H` pads the video to the shape `W:H`, such as `16:9`, `9:16`, or `1:1`, at the terminal's own size: above and below when the terminal is wider, left and right when it is taller, centered as `--size WxH` pads. Nothing is scaled, so the text keeps the size `--font-size` gives it. 80×5 at 16px (820×108) becomes 820×462 at `16:9`, and 80×24 (820×488) becomes 868×488.

- **Why.** A site that asks for 16:9 asks for a shape, not for pixels. `--size 1280x720` gave that shape, but its look changed with the terminal: an 820-pixel terminal sat small in the middle of a mostly empty frame, and a 2020-pixel one was scaled down. The shape form pads only as much as the shape needs. Since 2026-12-01 `--size WxH` enlarges the terminal instead, and the shape form is for a video at the terminal's own size.
- **Even sides.** The padded side is rounded up to even for yuv420p, so the shape is off by less than 2 pixels: 820×461.25 becomes 820×462.
- **With `--max-size`.** The shape sets only the shape, so `--max-size` then scales the padded frame: `--size 16:9 --max-size 1280x1024` fits X at 16:9. `--size WxH` with `--max-size` stays an error.
- **Over 3:1.** The shape asked for wins over the 3:1 an mp4 takes without `--size` ([Shape for video sites](#shape-for-video-sites)): `--size 5:1` gives 5:1.
- **A GIF** takes it as an mp4 does. A GIF without `--size` keeps the terminal's own shape.
- **Whole numbers.** Each side is `1`–`16384`, so `1920:1080` works as `16:9` does. `2.39:1` is an error: `239:100` is the same shape.
- **In YAML.** `size: 16:9` needs no quotes: YAML 1.2, which scenetake reads, has no base-60 numbers, so the value is text.

### Shape for video sites

Without `--size`, an mp4 wider than 3:1 is padded to 3:1, and one taller than 1:3 to 1:3, as `--size` pads: the terminal, or the window on its background, centered, the rest the theme background or the background around the window, an odd pixel to the right or below. 80×5 at 16px (820×108) becomes 820×274. `--max-size` then scales the padded frame. A GIF, a PNG, and an SVG keep the terminal's own shape.

- **Why.** `fit: height`, the default, leaves out the empty rows below the output, so a short demo is a strip: a card and one command in an 80×24 terminal came out 820×122 (6.7:1), and two lines of output 820×88. X's media upload guidance asks for 1:3 to 3:1 (consumer guides give 2.39:1), and a video player draws such a strip small in its box. The README's mp4 for X (`max-size: 1280x1024`) made one without a word.
- **Why padding, not rows.** Keeping more of the terminal's empty rows would show a terminal that is filled from the top, but a card is centered in the rows that fit keeps when it is recorded ([spec_scenario.md](spec_scenario.md) → Card steps), so it would sit high. Padding keeps the cast's layout and is what `--size` already draws.
- **Why 3:1 and not 16:9.** 3:1 is the edge of what X takes. A demo that is already within it keeps its size, so a typical recording does not change, and `--size 16:9` gives 16:9 when a site asks for it ([Shape](#shape)).
- **Why not GIF.** A GIF goes into a page, a README or Zenn, where the strip is the demo's own shape and padding would only add empty space. X and Reddit take mp4.

## Encoding

| Setting | Value | Why |
|---|---|---|
| Codec | libx264, High profile, yuv420p | X requires H.264 High with yuv420p, and it plays in every browser and on phones. |
| Quality | `--crf`, default `23`, range `1`–`51` | x264's default. Higher values make smaller files. `0` (lossless) is rejected: x264 then writes the High 4:4:4 Predictive profile, which X and many players reject. |
| Preset | `slower` | Smaller than `slow` on every recording tested, at equal or higher SSIM. `veryslow` was larger on typing and took 1.4–2.1× as long. |
| Psychovisual tuning | Off (`-psy 0`) | It spends bits on texture detail; terminal frames are flat color and sharp text. Off was smaller at equal or higher SSIM and looked the same side by side. |
| Motion search range | 128 pixels (`merange`; `slower` searches 16) | A scroll moves text by whole rows, 20 pixels at the default font size, so a 16-pixel search missed scrolls and coded the moved text again. A wider search also finds the same character elsewhere in recent frames, which redrawn TUIs repeat. 15–45% smaller at the same CRF. SSIM rose, except on interactive-pty, where it fell by 0.00003. Typing encodes as fast as before; matrix 200×60 takes 8.0s instead of 3.3s. |
| Keyframes | At most every 30 seconds | A keyframe redraws the whole screen while the frames between are tiny. In a typing demo, x264's default interval (250 frames, 8.3s at 30fps) added a keyframe that alone was 21% of the file. 30 seconds keeps seeking cheap. |
| Scene cuts | Threshold 10 (`scenecut`; x264's default is 40) | When output scrolls the screen, the default threshold starts a keyframe that codes the whole screen again, though most of it only moved. Keyframes were 61–87% of typing videos. Encoding time is unchanged. |
| Keyframes at screen switches | Forced on the first non-blank frame after a full-screen program enters or leaves the alternate screen; at least 1 second apart and at most 1000 per video | The lower threshold also dropped some cuts where a TUI replaced the whole screen, most when `--size` padding made the change a smaller share of the frame (TuiDemo at 1920×1080: 3.7% larger). scenetake sees those switches as it replays the recording. With both, 15 of 29 recordings were 0.1–19% smaller at equal SSIM than with x264's defaults, 10 were unchanged, and 4 were 0.1–2.0% larger. The spacing keeps a program that flips screens rapidly from turning every frame into a keyframe; later switches are left to x264. The limit keeps the list of times well inside Windows' 32767-character command line. |
| Reference frames | 8, capped so the stream stays within level 5.2 | 8 references at 4K would need level 6.0, which many phone and TV decoders lack. 4K gets 5. |
| Frame rate | `--fps`, default `30`, max `60`. With `speed` above 1, the default is 30 times the speed, up to 60 | 30fps keeps terminal motion smooth. For `matrix --fps 60` it is 28% smaller than 60fps (4.4MB vs 6.1MB). X allows up to 60. A sped-up video at the default rate keeps the frames of 30fps at 1x ([spec_svg.md](spec_svg.md#playback-speed) → Playback speed). |
| Color | BT.709 conversion and BT.709 tags | Untagged output (ffmpeg's default BT.601 conversion) shifts theme colors in players that assume BT.709. |
| Container | mp4 with `+faststart` | Playback and upload processing can start before the whole file arrives. |

## ffmpeg

- **Locating ffmpeg.** The `SCENETAKE_FFMPEG` environment variable names the binary. Otherwise scenetake uses `ffmpeg` on `PATH`, skipping a relative entry such as `.`, which names the current directory, as the shell lookup does. A background image is decoded with `-nostdin`: with a file input ffmpeg would otherwise read keys from scenetake's stdin.
- **Required encoder.** scenetake checks for the libx264 encoder before rendering. An ffmpeg that does not answer within 15 seconds is an error. When ffmpeg is missing or lacks libx264, the error ends with "Install ffmpeg with libx264, or set `SCENETAKE_FFMPEG` to its path." A GIF or a PNG's background image leaves "with libx264" out. The install commands for each OS are in the README, not in the error or `--help` (Alternatives Not Chosen).
- **Output path.** The output folder must exist, the output path must not be a directory, and it must not be the input file. These are checked before rendering. On the scenario path all three are checked before `pre`, except the folder when `pre` has commands, and all three again after `pre`, which may create the folder, or put a directory or a link to the scenario where an output goes ([spec_cli.md](spec_cli.md) → Output Paths).
- **Earlier output.** A file already at the output path is deleted when encoding starts, so a failed encode or a Ctrl+C never leaves a video from an earlier run. Font and frame-size errors found by the checks before `pre`, or by the `mp4` subcommand, keep it. On the scenario path any render failure after the recording deletes it, because it no longer matches the new cast. On the `mp4` subcommand a cast that cannot be read deletes it, as with SVG.
- **Partial files.** scenetake encodes to a temporary file in the output folder, named `.<output name>.<id>.partial`, and renames it when ffmpeg succeeds. On failure or Ctrl+C, ffmpeg is stopped and the temporary file is deleted, so a partial `.mp4` is not left behind. A crash inside stb_truetype, on a font whose glyph data is damaged, would still leave one. Ctrl+C ends scenetake about one second later, with the platform's interrupt exit code (130 on Unix, `0xC000013A` on Windows).

## Failure Behavior

### Scenario path (`--format mp4`)

| Phase | On failure |
|---|---|
| Output path a directory, the output is the scenario file, or the output folder missing when there is no `pre` | Checked before `pre`: error, nothing recorded, exit `1` |
| ffmpeg missing, no libx264, no usable font, or a frame over the size limits | Checked before `pre`: error, nothing recorded, exit `1` |
| `pre` | Unchanged ([spec_pre_post.md](spec_pre_post.md)) |
| An output check fails after `pre` (folder missing, or `pre` put a directory or a link to the scenario where an output goes) | Error before the recording; `post` runs; exit `1`, or the failing `post` command's code |
| Cast write | Error; mp4 is not attempted; `post` runs; exit `1`, or the failing `post` command's code |
| mp4 render or encode | Cast is kept; no `.mp4`, and one from an earlier run is deleted; exit non-zero; `post` still runs |
| Ctrl+C while encoding | Cast is kept; no `.mp4` (an earlier one was deleted when encoding started) or temporary file; ffmpeg stopped; `post` does not run |
| `post` | Unchanged |

### `mp4` subcommand

| Situation | Behavior |
|---|---|
| The output is the input file (for example `scenetake mp4 clip.mp4`) | Error before anything is read; the input is untouched; exit `1` |
| Cast errors | Same as the `svg` subcommand: a cast that is not found keeps an `.mp4` from an earlier run, and a cast that cannot be read deletes it |
| ffmpeg missing or no libx264 | Error saying to install ffmpeg with libx264 or set `SCENETAKE_FFMPEG`; exit `1` |
| Output folder missing, or output path is a directory | Error naming the path, before rendering; exit `1` |
| Font not found | Error naming `--font-file`; an `.mp4` from an earlier run is kept; exit `1` |
| Frame over the size limits | Error suggesting a smaller `--font-size` or terminal, `--max-size` when a side is over x264's 16384, or a `--size` or shape closer to the terminal's when the padded frame is over ffmpeg's limit; an `.mp4` from an earlier run is kept; exit `1` |
| Encode failure | Error with the end of ffmpeg's stderr; no output file (an earlier one was deleted when encoding started); exit `1` |
| Ctrl+C while encoding | No output or temporary file; ffmpeg stopped |

The input file is never modified by the `mp4` subcommand.

## Testing

| Suite | Coverage | Needs |
|---|---|---|
| `tests/Scenetake.Tests/Mp4RenderTests.cs` | Layout, colors, cursor, procedural glyphs (also at font sizes 1–3), soft font glyphs scaled by coverage and drawn in the cell's color, frame timing, trailing trim, keyframes at alternate-screen switches (on the first non-blank frame, a repeated enter not counted, spaced by a second, at most 1000, none for a trimmed end), colors that stay in their cells beside green text, letters inside their row at font sizes 8–64, underline, strikethrough, and overline in their places, option parsing, ffmpeg arguments (forced keyframe times included), `--size WxH` padding and scaling (title bar included), enlarging the terminal (the largest font size, a larger and a smaller `font-size`, a terminal too large, the largest scale, padding and margin) and its window (each part of a frame at twice the size being that frame enlarged: chrome, shadow, and blur, and the title's size, place, and cut), `--size W:H` shapes (wider, taller, already in shape, past 3:1, with a title bar, with `--max-size`, and too far from the terminal's), both size limits and the padded frame's limit, the ffmpeg probe timeout, output path checks, font files that are malformed, symbol-only, unreadable (Unix only), fail to load, or have short tables, out-of-range glyph ids, every `--font-file` face loading, a valid font file accepted and not held open by the check or after the render, a font reached through a symbolic link, the installed fonts rescanned, the log naming a font that loads, the default fonts passing the table checks, the window on a background (border, corners, edge line, and shadow outside it), a translucent window over the background with a row drawn again, the blur under it, and the title in its sans-serif at each glyph's own width, centered | An installed font (skips without one). Three tests also skip when their premise fails: the unreadable-file test when it runs as a user who can read any file, such as root, the bold-face test when the installed font cannot make a regular and bold collection, and the log test when the copied font's own family does not load. The release after the render can fail only on Windows, which refuses to replace a mapped file. The link test skips without permission to make symbolic links. |
| `tests/Scenetake.Tests/Mp4FfmpegTests.cs` | Option rules (`--size` included), missing ffmpeg, no libx264, encode failure with no leftover file, scenario path keeps the cast and still runs `post`, an earlier `.mp4` is gone while ffmpeg runs and kept on a font or frame-size error, outputs never replace the input (also through a directory link, a file link, a link whose target passes through another link, a `..` in a link's target on Unix, and on Windows `\\?\` and `\??\` spellings, also while the input is held open without read sharing), the output folder checked after `pre`, or before it when there is no `pre`, and the rest before it, every output check run again after `pre` (`pre` puts a directory, or a link to the scenario, where the cast goes), a relative link target reached through a directory link resolved as each OS resolves it, scenario errors found before `pre` (YAML the parser rejects, a missing shell, a list as `run`), a shell name that matches a file in the current directory (Windows skips the file, Unix stops before `pre`), step keys that contradict each other found before `pre`, `post` run when the cast write fails or the recording stops (an interactive step whose output is redirected, a PTY command holding a NUL), an error rather than an unhandled exception when a step removes the scenario's working folder, SVG failures reported while the output is held open, a font that `pre` or a step installs used by the render (Linux only), ffmpeg, font, terminal size, and frame size (also padded by `--size`) checked before `pre`, real encodes checked with `ffprobe` (exact `--size` frames, padded and scaled, and `--size 16:9` alone, with `--max-size`, and unquoted in an outputs entry, included) and for the motion search range and scene-cut threshold x264 records in the stream, forced keyframes on the frames meant (x264 alone makes none there), SIGINT mid-encode leaves no files, an earlier `.mp4` included (Unix only) | `SCENETAKE_BIN`; real encodes also need `ffmpeg` and `ffprobe` on `PATH`. Without permission to make links, the link cases print a note and are left out. The font-install test skips without a TrueType font with outlines and a Windows family name under `/usr/share/fonts` or `/usr/local/share/fonts`. |
| `tests/Scenetake.Tests/ColorEmojiTests.cs` | Unicode presentation and fallback, PNG color types and filters, COLR layers, gradients and nested clips, sparse CBDT strikes, sbix bitmap placement and strike selection, keycaps through GSUB and through `morx` (GSUB first, a damaged `morx`), `morx` lookups in every format, its ligature, contextual, and noncontextual subtables, the subtables it skips, and a cursor that does not advance, bitmap-only fonts, and emoji colors in an mp4 frame. | Generated fonts and the system emoji font. macOS CI requires Apple Color Emoji to load, draw in color, and join 1️⃣, #️⃣, and *️⃣. |
| `tests/Scenetake.Tests/ScenarioRenderTests.cs` | `--format mp4` gives the same file as the `mp4` subcommand on the written cast. The scenario puts an event 0.3ms past a frame edge, so rendering from the in-memory events would differ | `SCENETAKE_BIN`, `ffmpeg` |

CI runs these suites on all six platforms. GitHub runner images ship no ffmpeg, so real encodes are skipped there. A separate Linux job runs the three suites, the `Ffmpeg` test category, with real encodes and the Native AOT binary. It gets ffmpeg 7.0.2 with libx264 as a static build from a GitHub release (eugeneware/ffmpeg-static, pinned by digest), not from apt: on 2026-11-18 a slow Ubuntu mirror made `apt-get install ffmpeg`, 87 packages, take over 9 minutes twice, and the job hit its 10-minute limit.

## Cross-Document Notes

- [spec_cli.md](spec_cli.md): `--format mp4`, the `mp4` subcommand, mp4 options.
- [spec_svg.md](spec_svg.md): the VT emulator, color rules, cell metrics, and timing that mp4 shares.
- [spec_cast.md](spec_cast.md): `render` metadata in the cast header (font size, font family, theme).

## Alternatives Not Chosen

Sizes are for `matrix --fps 60` at 200×60, 7.5s, 60fps unless noted. CRF values are not comparable across codecs.

| Idea | Why not |
|---|---|
| Built-in encoder, no ffmpeg | No practical managed H.264 encoder exists. OS encoders (Media Foundation, VideoToolbox) differ per platform, and Linux has none. |
| HEVC, AV1, VP9, animated WebP or AVIF | No clear size win at tested settings: H.264 crf 23 was 12.5MB, against HEVC crf 28 9.0MB, AV1 crf 35 14.2MB, VP9 crf 35 20.2MB, AVIF 14.1MB, and WebP q75 at 30fps 16MB. They are slower, and X requires H.264. The pipe can add them later. |
| yuv444 | Sharper colored text, but larger (13.7MB vs 12.5MB), and many players reject it. Colored text looked nearly identical after yuv420p. |
| GIF from ffmpeg | Larger than agg (27MB vs 19MB at 30fps) and still limited to 256 colors and 10ms frame delays. X caps GIFs at 15MB and 350 frames. |
| `-tune animation` or `stillimage` | Neither helped consistently. `animation` was 7% larger on matrix and 4% smaller on typing; `stillimage` was 7% and 10% larger. |
| A fallback encoder when libx264 is missing | `libopenh264` has no CRF mode, and Fedora's build may be a stub. scenetake errors instead, saying to install ffmpeg with libx264. |
| Install commands for each OS in the error and `mp4 --help` | They were there until 2026-11-26. Package names and their caveats differ by OS and change over time (Fedora's default `ffmpeg-free` has no libx264, and winget's PATH change reaches only terminals opened later), so keeping them right in the binary took a release for each change. The README lists them, and the error says what is missing. |
| Bundling ffmpeg in the release archives (as Console2Svg does on Windows) | mp4 needs libx264, which only GPL builds have. The archives would then carry a GPLv3 binary of about 85MB against scenetake's 2MB, and its source would have to be offered too. BtbN's builds cover Windows and glibc Linux, not macOS or musl. Checked 2026-11-24. |
| Named presets (`--preset x`) | `--max-size 1280x1024`, documented in the README, covers X. |
| A pixel size in the scenario that picks columns and rows | Columns and rows are what the program sees through the PTY, while pixels also depend on font size, window chrome, and format (SVG cells are 9.92 pixels wide, mp4 cells 10). A render option would then change the recording, existing casts could not use it, and rows still would not land on 1080. `--size` pads the video instead, and the README lists the columns and rows for common resolutions. |
| Scaling the drawn frame up to fill `--size` | A scale such as 2.2× blurs text and edges. Drawn at the larger size they are sharp. |
| Text below 16px so a large terminal fits `--size` without scaling | Small text drawn directly is less legible than larger text scaled down (Lessons Learned → Small text). |
| `font-size` as the size of the text in a `--size WxH` frame | A scenario's `font-size` is often for its README SVG, such as 12. An mp4 entry with `size: 1920x1080` would then have 12px text in the middle of the frame. A margin or a padding leaves space around a terminal. |
| A font size in fractions of a pixel, to leave less padding | Cells are whole pixels, so the size would still move in steps, and the frame's shape is rarely the terminal's. What is left across or down, whichever limits the size, is less than one step: at most 80 pixels across or 48 down for 80×24, and the padding. |
| ffmpeg's `pad` filter for `--size` | Padding around the finished frame cannot widen the title bar, and its color would come from ffmpeg's conversion rather than the theme background as drawn. |
| A separate key for the shape (`aspect: 16:9`) | Three keys for the frame, `size`, `max-size`, and `aspect`, would need two rules for which go together, and `aspect` with `size` would conflict. `size` already says how the frame is drawn, so `WxH` or `W:H` in one key keeps the rule to one sentence: `size` sets the exact size or the shape, and `max-size` the limit. |
| An exact ratio, padding both sides to a multiple of it | 16:9 at even sides would need a width that is a multiple of 32: 820×108 would become 832×468, padded at the sides too. A shape with large terms pads far more, such as 956×400 for `239:100`. Padding one side leaves the shape off by less than 2 pixels, which a player shows as the same shape. |
| `size: none` to keep the terminal's shape | Not asked for yet. The strip an mp4 would keep goes into a page, where a GIF or an SVG shows it. |
| Both formats in one run (`--format svg,mp4`) | One format per run. Run the `svg` or `mp4` subcommand on the written cast for the other. |
| Frame rate following the recording | Fixed default 30fps: 28% smaller than 60fps for matrix and still smooth. `--fps` raises it. |
| A bundled font | About 0.3–0.6MB per face. `--font-file` pins the font when output must match across machines. |
| A bundled emoji font | Noto Color Emoji is 11MB, twice the binary. The operating system's emoji font is what a browser on that machine draws in the SVG. |
| COLR version 0 only | Segoe UI Emoji keeps version 0 layers for older readers, but they fill each shape with one solid color. Version 1 draws the gradients that a browser shows. |
| An image library to decode the PNGs in CBDT and sbix | ImageSharp needs a paid license for some commercial use, and SkiaSharp ships a native library for each platform. Emoji images need only an inflate, five filters, and a few pixel formats, on top of the ZLibStream that the PNG output already uses. |
| Joining ZWJ sequences, skin tones, and flags into one glyph | The terminal gives each of their emoji a cell of its own, as most terminals do. One glyph would cover cells that the screen holds apart. |
| Exhaustive motion search (`esa`, `tesa`) | Not smaller for the time. On matrix 200×60 at 30fps and CRF 23, `esa` over 64 pixels gave 4.3MB in 13.2s and `tesa` 4.3MB in 23.0s, against `umh` over 128 pixels, 4.4MB in 8.0s. |
| A wider motion search (192 or 256 pixels) | Matrix 200×60 at 30fps shrank to 4.0MB and 3.7MB but took 12.8s and 17.9s. Typing gained under 1% at 192. |
| 16 reference frames | With the 128-pixel search, matrix 200×60 at 30fps was 3.8MB instead of 4.4MB but took 14.4s instead of 8.0s, and typing was about 1% larger at equal SSIM. 4K stays capped at 5 by level 5.2. |
| No scene cuts, or a threshold of 15 or 20 | With the 128-pixel search, turning scene cuts off was mixed: git 28% and scenario_format 24% smaller, interactive-pty 7% larger. Over 12 recordings that threshold 10 changed, 15 and 20 saved less: 5.9% and 4.7% on average at equal SSIM, against 6.6%. Each also left one recording slightly larger (20: the git log and vim recording at `--size 1920x1080`, +2.5%). |
| Dropping exact duplicate frames (variable frame rate) | ffmpeg's `mpdecimate` with every threshold at 0 drops only frames identical to the one before. Typing and TUI videos were 4–27% smaller at equal SSIM and encoded 15–40% faster, while matrix 200×60 was 2% larger. But the video then ends at the last change, so the final hold is lost, and editors expect a constant frame rate. |
| Fewer x264 threads | x264 starts 1.5 threads per logical CPU, at most one per two macroblock rows: 48 for 4K and 38 for 200×60 on a 32-thread CPU. They peaked at 2.0GB of memory for matrix 200×60 and 7.2GB for 4K. 24 threads peaked at 1.5GB and 4.7GB, but 4K took 7% longer, and 8 threads took 1.5× (200×60) and 2.2× (4K) as long. The thread count follows the CPU, so machines that start many threads usually have the memory. |
| Converting to yuv420p in scenetake | ffmpeg then skips its RGB conversion and reads half the bytes. ffmpeg alone was 3–16% faster, before the time scenetake would spend converting. The conversion would have to match ffmpeg's BT.709 conversion exactly, or theme colors shift. |
| Other x264 options | Measured with the 16-pixel search, at equal SSIM over CRF 20–29: `subme 11` was 2–4% smaller at 1.2× the time. `aq-mode`, `aq-strength`, deblocking, 16 B-frames, no scene cuts, and a 250-frame lookahead were within 3% on average or mixed between recordings. A chroma QP offset moved bits between chroma and luma, and SSIM and PSNR disagreed on it. Turning off the macroblock tree was 16–27% larger on typing and TUIs. |

## Lessons Learned

- **Native AOT.** StbTrueTypeSharp 1.26.13 publishes under Native AOT with no warnings. It grew the win-x64 binary by about 225KB (4.28MB → 4.51MB).
- **Per-glyph fallback is needed even for common fonts.** Consolas has no braille, and Consolas Bold has no `━`. Cascadia has box drawing, blocks, and braille, but no CJK.
- **Color.** ffmpeg's default RGB→YUV conversion is BT.601 and adds no color tags. A player decoding as BT.709 showed the default theme background `#282c34` as (38, 44, 52) instead of (40, 44, 52). Converting and tagging as BT.709 makes it exact.
- **Variable fonts.** Windows 11's Cascadia Mono and Cascadia Code are variable fonts. stb_truetype draws only their default instance, so bold has to be synthesized. The first synthetic bold added a whole pixel to the right of every inked pixel. At 16 px that filled the gaps of `m`, `w`, `M`, `W`, and `@` in Cascadia Mono, and the init template's bold title card showed blobs on its first frame (2026-12-05). A shift of a 24th of the font size keeps the gaps open from 12 px to 32 px, and `tests/Scenetake.Tests/Mp4RenderTests.cs` measures the gaps of a bold `m` in a font the test writes. The test first counted the strokes of the installed font's `m`, and it failed on Linux and macOS: the stems of DejaVu Sans Mono's regular `m` at 12 px are a pixel wide and fall across two pixels each, so the count read one stroke. A test on the pixels of an installed font holds only for the fonts it was tried with.
- **Box drawing from fonts breaks.** Font box-drawing and block glyphs, including double lines, leave gaps between rows at a 1.25 line height. Drawing them as shapes fixed TUI borders.
- **Small text.** Text drawn at 16px and downscaled 50% is clearly more legible than text drawn at 8px, because stb_truetype does not hint glyphs.
- **ffmpeg builds differ.** Fedora 41's `ffmpeg-free` has no libx264, only `libopenh264` and hardware encoders. BtbN's LGPL builds also lack it. Checking up front gives a clear error instead of a failed encode.
- **A frame's size says nothing about the picture** (2026-12-01). `--size 1920x1080` gave a video of that size with the terminal as a stamp in its middle: 80×24 took 19% of it, and a recording with `fit: height` less. The advice was a larger `--font-size`, which left the bar, its buttons, and the margins at their fixed pixels, small beside the text. A person who asks for 1920×1080 wants to fill it, so `--size WxH` now enlarges the text and the window together. It costs some time: the init template's recording at 1920×1080 took 2.6s instead of 2.1s, and at 3840×2160 with a blur under a translucent window 11.1s instead of 7.6s (AOT, Windows 11).
- **Trailing-blank check cost.** Hashing the whole screen after every event accounted for about 6.6s of a 10.5s 4K render. A parse-only pass shows whether the final screen is blank, and only then does the full check run. 4K rendering dropped to 3.9s.
- **Encoding dominates.** A 4K (3860×2168), 30fps, 7.7s matrix recording takes about 17s end to end, most of it in x264.
  - Rendering runs while x264 encodes, because ffmpeg queues the frames it reads. On 2026-11-09 a whole run took as long as ffmpeg alone on frames rendered beforehand, within the timing noise (about 13s for a 10s matrix 200×60 recording, 20–26s at 4K; 0.86s against 0.73s for basic, where the libx264 check (about 0.09s) and loading fonts add the rest).
  - The trailing-blank check still runs before the first frame and delayed it by 0.6s at 200×60 and 1.1s at 4K, which the timing noise hid.
- **Frames without new screens** (2026-11-26). The frame loop asked for a canvas-sized copy of the screen every time it drew one. With `fit: height`, the default, the canvas is often smaller than the terminal, so a 120×40 matrix cast of 150 frames allocated 74MB for its frames. Drawing into the copy of the frame before took that to 15MB, and scenetake's own CPU time for the mp4 from 531ms to 453ms (AOT, Windows 11, median of 5). The end-to-end time stayed with x264, and the videos were byte-identical.
- **The shadow was blurred under the window** (2026-11-26). With a background, the vertical pass of the shadow's blur ran for every pixel of its area, and the result was then dropped where the window covers the pixel, which is most of the area. Looking at the cover first gives the same frame. A PNG with a background and a window went from 281ms to 248ms.
- **The window's shapes were sampled in every pixel** (2026-11-27). On a background, the window's body, its border, and the line inside the border each tested 16 points of every pixel they cover, through a delegate. Of the 131ms it took to draw the window of a 1044×626 frame, the body and its border took 44ms and the line 46ms. A rounded rectangle now first tells whether a pixel is wholly inside or wholly outside it, and only the pixels at its edges and corners are sampled: 9.1ms and 3.7ms. The shadow's pass across also leaves out the rows beside the middle of the window, which the pass down never reads, and the shadow went from 39ms to 17ms. The whole window now takes 31ms (in process, median of 7). A frame also no longer draws the cursor's row again when only another row changed, and the title is no longer drawn once just to measure it. A PNG of nyancat with a macOS window on a gradient went from 280ms to 145ms, and a translucent, blurred Windows one of demo from 291ms to 187ms. A GIF of nyancat went from 814ms to 698ms and an mp4 of demo from 1,030ms to 944ms, where scenetake's own CPU time fell by 35% and 40% (AOT, Windows 11, median of 7, byte-identical). Tests compare each pixel's count with its 16 points, the shadow with the pass across over every row, and frames drawn one after another with frames drawn alone.
- **Pixels beside the cells stayed drawn on** (2026-11-27). On a background, a row drawn again came back from the cleared frame only inside the window's border. With a small padding, the first and the last column reach past that: at `padding: 0` a cursor or a cell's background there covers the 1-pixel border, and a bold or italic glyph reaches past the window onto the background. Those pixels stayed after the cursor, the background, or the glyph left, and a cursor that stayed was shaded once more each time its row was drawn. A row now comes back across the whole frame, so a frame drawn after others is the frame drawn alone. Only mp4 and GIF on a background with a small padding change. The samples, with the default padding, are byte-identical.
- **One encoder check per ffmpeg** (2026-11-26). Starting ffmpeg to list its encoders takes about 63ms, and each mp4 output in a scenario's outputs list did it again before anything ran. The result is kept for the run by the file's path, time, and size, so a file that changed is checked again. A failed check is not kept, as it stops the run.
- **Ctrl+C reaches ffmpeg too.** A console Ctrl+C (or a terminal's SIGINT to the process group) also reaches ffmpeg, which then finalizes its output on its own.
  - The cleanup must therefore stop ffmpeg and remove the temporary file itself, from the Ctrl+C handler: once that handler returns, the process ends, so `finally` blocks never run.
  - On Windows with a Scoop shim, the process scenetake waits for is the shim. The real ffmpeg can still hold the file for a moment after the shim exits, so a single delete attempt failed now and then and left a `.partial` (1 in 3 tries). Retrying the delete for up to 3 seconds made all 10 later tries clean.
- **stb_truetype trusts the file.** It reads tables through raw pointers without bounds checks. A font whose `glyf` table pointed past the end of the file crashed scenetake with an access violation, so no cleanup ran and a `.partial` file stayed. The font scan therefore checks each table's offset and length against the file size. A table inside the file can still be too short: an empty `loca` at the end of the file crashed the same way on non-ASCII text, and silently drew no text on ASCII. Loading a face therefore also checks the table lengths and every `loca` entry.
- **Symbol fonts.** `stbtt_InitFont` fails on a font whose cmap has only a symbol subtable (Symbol, Wingdings, Marlett). Before the scan checked for a Unicode subtable, such a font in `font-family` aborted the render instead of falling back to the next family.
- **Fallback memory.** A character no font has, such as a Powerline symbol without a Nerd Font, is looked up in every fallback font. Reading each file into memory raised the peak working set from 17MB to 109MB on Windows 11. With memory-mapped files it peaks at about 18MB, about 1MB above plain ASCII (17MB). Most of that comes from checking each fallback face's `loca` table when it loads.
- **Tiny font sizes.** At the smallest font sizes a line is wider than the cell: a heavy line at font sizes 1–2, and a double line up to 5. At 1–2 drawing it wrote past the glyph's mask and failed the render, so lines and fills are clipped to the cell.
- **A hung ffmpeg.** Reading ffmpeg's stdout to the end blocks until ffmpeg closes it, normally when it exits, so a timed wait after the read never times out. An ffmpeg that hung for 25 seconds took 25 seconds and was reported as having no libx264. The probe reads stdout asynchronously, so its 15-second timeout holds. It also closes ffmpeg's stdin, so a wrapper that waits for input finishes instead of hanging.
- **The input as its own output.** Without an output path, the output takes the input's name with the new extension. So `scenetake mp4 clip.mp4` named the input as its output, and the failed render deleted the input. Outputs are checked against the input before anything else runs.
- **ffmpeg's size limits are far below .NET's.** The first size check only kept the RGB frame within one array, about 715 million pixels. x264 rejects a side over 16384, and ffmpeg a raw frame from about 258 to 264 million pixels depending on its shape, so frames between those passed the check and failed only after the recording.
- **`pre` may replace the font.** Keeping the `--font-file` mapped from the check before `pre` locked it on Windows, so a `pre` that copied a new font over it failed. The check releases the file. The render's own mapping also outlived the render, so a `post` that restored or deleted the font failed the same way. The render releases its fonts when it ends.
- **Font links.** FileInfo reports a symbolic link's own size, so a font installed as a link (Ubuntu's font package ships several) failed the table checks and was skipped, while the log still named it. The size comes from the opened file, and the log passes over a family whose regular face fails to load, as **The log** above describes.
- **Ctrl+C skips cleanup that waits for a failure.** Deleting an earlier `.mp4` in the catch block missed Ctrl+C, which ends the process from its handler. Deleting it when encoding starts covers both.
- **Draining frames on Windows.** A stand-in ffmpeg that drained stdin with `more >nul` stopped reading after about 65,500 lines and waited: with lines of 1, 3, 4, 5 or 300 bytes, 65,533 lines went through and 65,534 hung. Lines of 2 bytes still went through at 140,000. A dark background such as `#0a0a0a` puts that many LF bytes in the frames, so the render, which has no timeout there, hung. The tests drain stdin with PowerShell instead.
- **Color emoji came in three formats** (2026-12-03). Each operating system ships its emoji in another color format (COLR version 1, sbix, CBDT), so reading one of them would have left emoji black and white on the other two. Segoe UI Emoji fills shapes with linear and radial gradients, scales and moves them, and cuts them with SRC_IN composites, up to 7 paints deep. It has no sweep gradient, no variations, and no layer in the text color. Noto Color Emoji has one strike of 109 pixels per em, which is scaled to the font size.
- **The first font with the character drew emoji in black and white.** On Windows, Segoe UI Symbol comes before Segoe UI Emoji in the fallback chain and has outlines of 😀, ✅, ⚡, and many more. Rendering in color from the font that has the character first would still have drawn them as outlines. An emoji therefore comes from the first font that has it in color, as browsers choose.
- **Noto Color Emoji was never loaded.** The font scan skipped every face without outlines, and stb_truetype refuses one. A face of only color images now loads without stb_truetype, and scenetake reads its cmap itself.
- **A font of only images is no font for text.** Once Noto Color Emoji counted as a font, a machine with only it installed passed the font check and drew every letter as a box. The check now needs a font with outlines.
- **Cost.** The win-x64 AOT binary grew by 66.5KB (5,154,816 → 5,222,912 bytes, +1.3%), the PNG decoder included. Each emoji is drawn once and kept like any glyph. A PNG of 25 emoji took 69ms instead of 53ms at font size 40, and as long as before at 16 (48ms) and as an mp4 (210ms) (AOT, Windows 11, median of 7). All 25 sample casts, which have no emoji, gave byte-identical PNGs, GIFs, and mp4s.
- **Apple Color Emoji joins its keycaps in `morx`** (2026-12-04). It has no GSUB at all, so reading GSUB alone drew 1️⃣ on macOS as a plain 1 from the text font: the Apple font has no image for a lone digit. Generated fonts passed on every OS, and only the installed font showed the gap. Its `morx` (macOS 27) has one chain of 25 subtables. The 16 on by default are noncontextual, ligature, and contextual ones, and its rearrangement and insertion subtables run only with features that are off by default. A ligature subtable takes 1, U+FE0F, and U+20E3, or 1 and U+20E3, into one glyph and puts a deleted glyph in place of the others.
- **Testing Ctrl+C.** A non-interactive shell starts background jobs with SIGINT ignored, and programs inherit that. A naive `cmd & kill -INT $!` test therefore never reaches the handler; use job control (`set -m`) or start the process directly. On Windows, Ctrl+C was sent with `AttachConsole` + `GenerateConsoleCtrlEvent` to a child in its own console. That is too fragile for CI, so the automated test is Unix only.
- **Encoder defaults for terminal frames (2026-10-29).** The first defaults (`slow`, psy on, x264's keyframe every 250 frames) were revised after measuring where the bytes went.
  - In the typing demo, keyframes were 46% of the video data, while the frames between were tens of bytes. There were three: the blank first frame (0.8KB), a scene cut at 6.0s (46.8KB), and the 250-frame interval at 14.3s (42.1KB). Raising the interval alone removed the last one and saved 21% (200.6KB → 158.5KB).
  - The same frames were then encoded with several settings and compared by SSIM against a lossless reference:

    | Recording | Before | `slower`, psy off, keyframe ≤ 30s | SSIM before → after |
    |---|---|---|---|
    | basic (typing) | 200.6KB | 98.4KB (−51%) | 0.99708 → 0.99733 |
    | interactive-pty (TUI) | 636.6KB | 463.9KB (−27%) | 0.99742 → 0.99737 |
    | pty (small matrix) | 586.9KB | 435.2KB (−26%) | 0.97270 → 0.97467 |
    | matrix 200×60 | 10.0MB | 8.0MB (−20%) | 0.94244 → 0.94761 |
    | matrix 384×108 (refs capped to 5) | 32.1MB | 26.4MB (−18%) | 0.94132 → 0.94566 |

  - With psy on and the same rare keyframes, `veryslow` was 31% smaller than the old default on typing, against 46% for `slower`, and took 1.4–2.1× as long as `slower` in repeated timings.
  - Skipping duplicate frames (`mpdecimate`, variable frame rate) saved less and lowered SSIM.
  - `--crf 25` with the new settings is another 8–19% smaller at roughly the old SSIM. That trade is left to the user rather than made the default.
- **Motion search range (2026-10-30).** x264's `slower` searches motion within 16 pixels, and one row of text is 20 pixels at the default font size, so it missed scrolls.
  - In the typing demo, the frames after a scroll took 1.0–3.3KB each with the 16-pixel search and 0.2–0.8KB with 32 pixels.
  - Sizes at CRF 23 from the `mp4` subcommand, and the time x264 took on the same frames read from a lossless file:

    | Recording | 16 pixels | 128 pixels | Encode time |
    |---|---|---|---|
    | basic (typing) | 98.4KB | 83.3KB (−15%) | 0.8s, unchanged |
    | git (typing) | 226.0KB | 183.7KB (−19%) | — |
    | interactive-pty (TUI) | 463.9KB | 261.0KB (−44%) | 1.8s → 1.9s |
    | pty (small matrix) | 435.2KB | 310.0KB (−29%) | — |
    | matrix 200×60 | 8.0MB | 4.4MB (−45%) | 3.3s → 8.0s |
    | matrix 384×108 | 26.4MB | 14.9MB (−44%) | 10.3s → 16.6s |

  - At equal SSIM, from sizes over CRF 20–29 compared against a lossless render, the 128-pixel search saved 17–21% on typing, 31% on pty, 42% on interactive-pty, and 51% on matrix.
  - The saving grows with the row height. On basic it was 12% at font size 12 (15-pixel rows, inside the old range), 17% at 16, and 72% at 24 (30-pixel rows). On interactive-pty it was 40%, 42%, and 63%.
  - Matrix redraws most characters in place every frame, so its saving does not come from scrolls. It kept growing with the range, which fits the encoder copying the same character from elsewhere on screen.
  - A range just above one row went wrong with exhaustive search: `tesa` over 24 pixels, the `placebo` preset's search, made basic 55% larger (98.4KB → 152.0KB). `umh` over 24 pixels saved only 2–4%.
  - The comparison has to match frames by number. The lossless reference was ffv1 in Matroska, which rounds timestamps to milliseconds, so matching by time paired neighboring frames, and matrix PSNR barely moved with CRF (32.1dB at CRF 20, 32.0dB at 23; 43.3dB and 41.4dB once frames were paired by number).
- **Scene-cut threshold (2026-11-09).** After the wider motion search, most of a typing video was keyframes: 61% of basic, 85% of git and 87% of demo.
  - Besides the blank first frame, they were scene cuts where a burst of output filled or scrolled the screen. In basic, curl's output at 6.0s moved the earlier lines up 6 rows and filled the rest; that one keyframe was 45KB of 74KB. A predicted frame can copy the moved rows, while a keyframe codes the whole screen again.
  - Measured as for the motion search range, at equal SSIM over CRF 20–29 against a lossless render, on 29 recordings:
    - the 13 samples, git and interactive-pty at font size 24, basic at 12, and scenario_format at 32 with `--max-size 1280x1024`;
    - a long `git log --stat` followed by vim paging through a source file, at its size and with `--size 1920x1080`;
    - MiniPty's TuiDemo `--autoplay` tour (a dashboard, a file tree, braille charts, and a border drag in the alternate screen) at 80×24 with `--window macos`, also at font size 24 and with `--size 1920x1080`, and at 120×40;
    - matrix 200×60 at its size and with `--max-size 1280x1024`, matrix 384×108 (4K), and matrix 120×36 through five color patterns in a row, 100×30 in kana, and 80×24 at 60fps.

    | Recording | Threshold 10 against 40 | Also keyframes at screen switches |
    |---|---|---|
    | scenario_format | −18.5% | −18.5% |
    | git, at font size 16 / 24 | −13.2% / −14.2% | −13.2% / −14.2% |
    | interactive-pty, at font size 16 / 24 | −10.9% / −11.0% | −11.9% / −12.4% |
    | pty | −2.6% | −10.0% |
    | quickstart | −4.8% | −4.8% |
    | scenario_format at 32 with `--max-size` | −3.2% | −3.2% |
    | demo | −1.0% | −1.0% |
    | TuiDemo at 120×40 | −0.9% | −1.1% |
    | matrix 80×24 / kana | −0.6% / −0.4% | −0.6% / −0.6% |
    | TuiDemo at `--size 1920x1080` | +3.7% | −0.3% |
    | stream-output | −0.3% | −0.3% |
    | matrix 200×60 | 0% | −0.1% |
    | TuiDemo at font size 24 | 0% | +0.1% |
    | matrix color patterns | 0% | +0.3% |
    | git log and vim, at `--size 1920x1080` | −0.8% | +1.0% |
    | git log and vim | +1.6% | +2.0% |
    | 10 others, including TuiDemo at 80×24 and 4K matrix | 0% | 0% |

    On average over the 29, threshold 10 alone saved 2.7% and with forced keyframes 3.1%. The largest increase fell from 3.7% to 2.0%.
  - No video had decode errors.
  - Sizes at the same CRF fell more than these, because quality also fell. stream-output was 26% smaller at CRF 23 with SSIM 0.99891 → 0.99689, the same size at equal SSIM; its worst frame looked the same as before side by side. TuiDemo at 120×40 lost its cut where the braille plot redraws after the border drag, and that frame's SSIM fell from 0.9953 to 0.9895, which also looked the same.
  - In the git log and vim recording, the cut in the middle of the scrolling `git log` moved 11 frames earlier, to a frame that cost 17KB instead of 66KB, and the frame of the old cut became a 31KB predicted frame. The bytes saved and the quality lost nearly cancel out, leaving it 1.6% larger at equal SSIM. No screen switch is involved, so forced keyframes cannot help there.
  - TuiDemo at `--size 1920x1080` lost both of its cuts at threshold 10, where the TUI first draws its screen and where it leaves the alternate screen. The padding is unchanged background, so the same change is a smaller share of the frame and no longer reaches the lower threshold. At its own size the frames were identical to threshold 40. Forcing keyframes on those two frames brought it back.
  - The frame to force is the first non-blank one after the switch, not the switch itself. TuiDemo enters the alternate screen one frame before it draws, so a keyframe on the switch was a 1KB blank frame and the screen was still drawn in a predicted frame. vim draws its first screen over several frames, so its forced keyframe is a partly drawn screen of a few KB. Forcing the frame where vim finished drawing instead measured about the same (+1.6% and +1.0% for the two git log and vim recordings).
  - pty gained most from forced keyframes. Threshold 40 cut in the middle of the matrix run (21KB at 9.1s) and where matrix exits and the shell screen returns (16KB at 9.9s). Threshold 10 alone dropped both, so the returning screen was coded in predicted frames. The forced keyframes put back the one at the exit and added a 1KB one where matrix starts.
  - Matrix kept the same keyframes, a few KB each where the screen was quiet: while it runs, every frame changes about as much as the one before, so no frame stands out as a cut. Switching between color patterns, including fire's red background, did not change that. At 200×60 and 4K the forced keyframes are the frames x264 already cut; in the kana and 80×24 recordings the one where matrix starts is a new keyframe under 1KB.
  - Encoding time did not change. Finding the switches is part of the replay before the first frame that already checks for a trailing blank screen, so it adds no pass over the recording unless that check trims the end.
