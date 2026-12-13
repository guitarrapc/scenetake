# SVG Output Specification

Status: **Implemented**

## Motivation

For README and documentation embeds, animated SVG is often better than GIF: smaller files, crisp scaling, and no player.

External tools such as [agg](https://docs.asciinema.org/manual/agg/) (GIF) and [asg](https://github.com/kingsword09/asg) (SVG) convert casts, but a second install and a second command add friction. Built-in SVG output writes `.cast` and `.svg` in one run. The cast stays the canonical artifact ([spec_cast.md](spec_cast.md)).

Rich TUI recordings (`copilot --banner`, `sl`, `matrix`) work on the scenario path with `pty: true` ([spec_pty.md](spec_pty.md)), or from external asciinema casts through the `svg` subcommand.

## Scope

- SVG output via `--format svg` or the `svg` subcommand ([spec_cli.md](spec_cli.md)). Scenario `render:` keys: [spec_scenario.md](spec_scenario.md).
- Built-in C# renderer. No bundled external binary.
- Row-diff animated SVG: only changed rows, each shown and hidden by a CSS `visibility` animation. Optional `--max-fps` frame sampling, default off.
- The [VT emulator](#vt-emulator) that every renderer shares, and the timing and layout rules below.
- Named color themes, `dark` by default ([spec_scenario.md](spec_scenario.md) → Color themes). Default `font-size` `16`, and a default `font-family` stack for programming.
- Block cursor: `theme.fg` at 50% opacity, no blink. DECTCEM (`\e[?25h`, `\e[?25l`) shows and hides it.
- Window chrome: optional `macos` or `windows` frame. Default: plain terminal.

## `svg` Subcommand — Input and Events

- Reads asciicast v2 or v3 ([spec_cast.md](spec_cast.md)). Render settings: CLI > cast header > defaults.
- Processes `"o"` and `"r"`. Skips `"i"`, `"m"`, and `"x"` without a warning. Other codes warn once and continue.
- An invalid or out-of-range resize warns once and is skipped.
- The canvas is the largest size across the header and all valid `"r"` events. On shrink, a viewport clip shows the current size inside the fixed canvas.

## Renderer Requirements

### VT emulator

| Category | Support |
|---|---|
| CSI cursor (`A`–`F`, `G`, `H`, `d`), scroll region (`r`), save/restore (`s`, `u`, `ESC 7/8`), alternate screen (`?1049h/l`), cursor visibility (`?25h/l`) | Yes |
| Tab (HT) | Moves to the next stop (every 8 columns), at most to the last column. It writes nothing |
| Erase (`J`, `K`, `X`), insert/delete (`@`, `P`, `L`, `M`, `S`, `T`) | Erased cells, and lines that a scroll brings in, take the current background color only (xterm's bce). `ED 3` changes nothing: there is no scrollback |
| SGR: bold, faint, italic, underline, strikethrough, overline, reverse, conceal, 16/256/true color | `;` and `:` forms. Double underline (`21`) draws single. Concealed text (`8`) keeps its cells and shows only the background. The cast keeps what the program wrote. Numbers after a colon belong to the code before them: `4:0` ends the underline, `4:1`–`4:5` start one, and `38:2::r:g:b` may name a color space. The underline color (`58`) is read and not drawn |
| Wide characters, surrogate pairs, combining marks, VS | Two cells when East_Asian_Width is W or F in Unicode 15.1, as glibc and ConPTY count. A text-default emoji such as 🌡 takes one cell, and two with U+FE0F. A mark outside the BMP joins the character before it. A change to one cell of a wide character blanks both cells and keeps their colors |
| Last column | The cursor stays there until the next character wraps, also for characters outside the BMP. A backspace cancels the pending wrap |
| OSC, DCS other than soft fonts, SOS, PM, APC | Skipped. Each ends at BEL, `ESC \`, CAN, SUB, or the ESC of another sequence. The cast filter and the masker end one at the same bytes |
| G0–G3, SI/SO, LS2/LS3, SS2/SS3 | [DEC line drawing](#dec-line-drawing) and [Soft fonts](#soft-fonts). Other sets draw as ASCII |
| Block elements U+2580–U+259F | Rects that cover their exact part of the cell, as in mp4 |

A cell draws in the color the program set. The renderer adds no tint, because no terminal does.

### DEC line drawing

curses programs draw boxes with the VT100 line drawing set (`ESC ( 0`, `lqqqk`, `ESC ( B`, or G1 with SO and SI). ncurses does so with `TERM=xterm-256color`, the `TERM` of a Unix PTY step. The Windows ConPTY turns these into Unicode before scenetake reads them.

0x5F–0x7E draw what a VT100 draws. Other codes stay as they are.

| Codes | Draw |
|---|---|
| `j k l m n q t u v w x` | box lines |
| `a` `` ` `` `f` `g` | ▒ ◆ ° ± |
| `o p r s` | scan lines |
| `y z { \| } ~` | ≤ ≥ π ≠ £ · |
| `b c d e h i` | control-code symbols |
| `_` | blank |

- A cell holds the character it shows, so every output, a `--strict` error screen, and a `keys` `wait` see `┌─┐`. The cast keeps the program's bytes.
- The set holds until another designation or RIS, as in a terminal. A soft font named `0` replaces it.

### Soft fonts

A program can load glyphs with DECDLD and draw them with ASCII codes, as `matrix --mode movie` does. Without support a recording shows `#`, `2`, `=` instead of the glyphs.

- **Loading.** `ESC P Pfn;Pcn;Pe;Pcmw;Pss;Pt;Pcmh;Pcss { name glyph;glyph… ESC \`

  | Parameter | Meaning |
  |---|---|
  | Pcn | First code is 0x20 + Pcn, at least 0x21 for a 94-character set (Pcss 0) |
  | Pcmw × Pcmh | Glyph matrix in pixels. Pcmw 2–4 mean widths 5–7. 0 comes from the data |
  | Pe | 0 replaces the font of that name, 1 only the codes loaded, 2 drops every font first |

  Other DCS strings (Sixel, DECRQSS, tmux passthrough) stay skipped. A string cut off by CAN, SUB, or ESC does not load.
- **Selecting.** `ESC (`, `)`, `*`, `+` and `ESC -`, `.`, `/` designate G0–G3, with an optional intermediate (`ESC ( SP @`). SI, SO, LS2, LS3, SS2, and SS3 shift as usual. A designation before or after the load uses the font. DECSC/DECRC save and restore designations and GL. RIS drops every font.
- **Two byte streams, same cells:**

  | Path | Font name | Set | Characters |
  |---|---|---|---|
  | Unix, or the out-of-band ConPTY | as written (` @`) | G0 (`ESC ( SP @`), then `ESC ( B` | plain ASCII |
  | The in-box Windows ConPTY | rewritten to `@` | G1 (`ESC ) @`) | each run between SO and SI |

- **The in-box ConPTY keeps fonts up to 16×32.** It drops a larger matrix (17×32, 16×33, 24×48 on build 26300), but passes the program's `ESC ( SP @` and not its `ESC ( B`. The codes then draw as ASCII, or as an earlier font of that name. A program that ends with its soft font characters gets no SI from ConPTY. A step ends in ASCII either way ([spec_pty.md](spec_pty.md) → Character sets at the step end).

- **Cells and drawing.** An undefined code draws blank, as on DEC terminals. Glyphs are compared by bitmap, so the same font loaded twice draws the same. The matrix stretches to the cell: 12×24 becomes 9.92×20 at 16px. mp4: [spec_mp4.md](spec_mp4.md) → Fonts.
- **The program decides.** It sees scenetake's PTY, so it cannot detect support. The in-box ConPTY answers DA1 itself, and on Unix nothing answers. The scenario tells the program, for example `run: matrix --mode movie --soft-font`. matrix 1.2.0 has no `--soft-font`, and under scenetake it uses the soft font only on Windows with `WT_SESSION` set.

### Animation and layout (plain terminal)

- Replay follows cast event times. `--max-fps` caps sampling when set.
- The scenario path renders the cast it just wrote (millisecond times, no markers, header settings, plus `--max-fps`). So `scenetake --format svg` and `scenetake svg` on that cast write the same SVG.
- Self-contained: CSS only, no JavaScript. Lines end with `\n` on every OS.
- The animation loops forever. One cycle matches agg with `--last-frame-duration 0`: play through the last output event, hold the final frame for the previous output-to-output gap, restart at `t = 0`.
- **Ending** ([spec_scenario.md](spec_scenario.md) → `render`):

  | Key | Effect on the end |
  |---|---|
  | `end-hold` | Replaces the hold. The last event only sets the default hold ([spec_scenario.md](spec_scenario.md) → Pauses) and is left out, so the hold starts at the final screen |
  | `fade-out` | Seconds after the hold. Rows and cursor fade linearly to 0. Terminal background, window, and `background` stay |
  | `speed` | Applies first. Loop = last event time ÷ speed, plus default hold ÷ speed, or plus `end-hold` |
  | `loop: false` | Plays once and keeps the final screen. No fade |

- **Layer timing.**
  - Hidden layers use `visibility: hidden`. Elements at opacity 0 are still painted, and playback stutters.
  - Show and hide times are whole milliseconds. Offsets resolve 1µs and round toward overlap, so a layer and its replacement never leave a gap.
  - Class names are lowercase. HTML quirks mode matches class selectors case-insensitively.
  - Without `--max-fps`, of several screens at one cast time only the last is drawn.
- Trailing blank frames after an alternate-screen restore are trimmed when the stream shows a screen clear.
- Cell metrics in units of `font-size`: width 0.62, row height 1.25, baseline 0.95 below the row's top. 0.95 keeps common monospace fonts inside their row. `dominant-baseline: central` would follow the viewer's font and differ from mp4.
- Padding when `window` is `none`: outer 8px transparent margin. Inner horizontal `font-size × 10/16` (4–16px), vertical `font-size × 4/16` (2–8px).
- Rendering memory stays near the output size, not events × screen size. Rows scrolled off the top are dropped.

### Row encoding

- Block element shades (░ ▒ ▓) are 25%, 50%, and 75% `fill-opacity`. Rects avoid the seams of font glyphs.
- Underline, strikethrough, and overline run over spaces between words, up to the row's last such non-space character, as in mp4. They also run under block elements and soft font glyphs, as in mp4.
- Default-color text inherits its fill from a group. A CSS rule on `text` would override every `fill` attribute.
- A cell of more than one UTF-16 unit never shares an `x` list: browsers count addressable characters differently.
- U+FFFE and U+FFFF are written as U+FFFD, because they make the SVG unreadable. A literal `<` in `<style>` is escaped as `&lt;`: it is an XML error, and inline HTML drops the stylesheet.

### Still SVG

`--at TIME` writes one screen: what the animated SVG shows `TIME` seconds into the recording. `end` is the final held screen. A step `id` is the screen right after that step's output ([spec_cli.md](spec_cli.md) → Options, [spec_scenario.md](spec_scenario.md) → Step ids).

- Same frames as the animation, after the trailing blank restore is trimmed. So `end` is not the shell's screen after a full-screen program clears.
- Same window, title, background, opacity, and blur. No animation or fade, so converters that ignore `@keyframes` show it. `--max-fps`, `loop`, `end-hold`, `fade-out`, and `speed` do not apply.
- Before the first output: the empty terminal. After the end: the final screen, with a warning. At a step `id`: no cursor.
- **Why.** A page or a slide often needs only the result, and some viewers ignore CSS animation.

### Playback speed

Plays the SVG, mp4, and GIF that many times as fast.

| Scenario | CLI | `outputs` entry | Cast tag | Default | Values |
|---|---|---|---|---|---|
| `render.speed` | `--speed` | `speed` | `st:speed` | `1` | `0.25`–`4` |

- Every event time and the default end hold are divided by the speed, so typing, pauses, and output keep their rhythm.
- `end-hold` and `fade-out` stay seconds of the output: they set how long a viewer sees the final screen. `--at` names recording time. A PNG has no speed.
- The cast keeps the recorded times, so each output can have its own speed. Other players ignore the tag. `Written:` lines: [spec_cli.md](spec_cli.md).
- **Frame rates.** At speed s, f fps shows the recording as f / s fps would. So without `--fps`, a speed above 1 multiplies the default (mp4 30, GIF 20), rounded up, to at most 60 and 50. A slower speed keeps the default. A given `--fps` is kept. SVG has no frame rate.
- **Why one factor.** A slow demo is slow everywhere. Tuning each timing key changes the rhythm and needs a new run. One factor applies per output without a run.
- **Why 0.25 to 4.** At 4x typing is a blur. 0.25x follows a fast full-screen program.

### Length

Plays the SVG, mp4, and GIF in at most that many seconds. The author sets the limit and scenetake decides where time goes.

| Scenario | CLI | `outputs` entry | Cast tag | Default | Values |
|---|---|---|---|---|---|
| `render.length` | `--length` | `length` | `st:length` | as recorded | `1`–`600` |

Setting `length` with `speed` is an error. A CLI option replaces the other one from the scenario or the cast.

- **What shrinks.** Each gap between two events is one kind. Kinds shrink in this order, each to its floor, all gaps of a kind by one factor:

  | Order | Kind | What it is | Floor |
  |---|---|---|---|
  | 1 | Wait | A gap over 0.5 s inside output with nothing drawn: a build's silence, `sleep`, a person thinking | 0.3 s |
  | 2 | Pause | The still screen after a step's output up to the next typed character. It holds `post-delay`, the next comment and prompt, the next `pre-delay`, and trailing codes that draw nothing | 0.6 s + 0.08 s per output line (at most 3 s), and 0.15 s before the next command |
  | 2 | Pause | After a card | 1.0 s + 0.25 s per line |
  | 2 | Pause | Before the first command: prompt, opening pause, first `pre-delay` | 0.45 s |
  | 2 | Pause | A `pre-delay` with no output before it (after a card or a clear step) | 0.15 s |
  | 2 | Pause | The default end hold, and other gaps over 0.2 s | 1 s for the hold, 0.3 s otherwise |
  | 3 | Typing | Gaps between typed characters | 0.025 s a character |
  | — | Motion | Gaps up to 0.5 s inside output | Never shrinks |
  | — | Structure | Gaps up to 0.2 s outside output | Never shrinks |

- A recording within the length plays as recorded. Nothing is stretched. An explicit `end-hold` and `fade-out` count as they are.
- **Cannot fit.** At every floor the output plays at its shortest. stderr warns with that length and the three longest steps then, and suggests leaving out steps or output, or setting `speed`. A uniform speed-up past the floors would make text unreadable, so that choice stays with the author.
- **Step names.** Each gap goes to the step whose time holds it ([spec_scenario.md](spec_scenario.md) → Time per step). So no step is longer at its shortest than that table says. A recording, a replay, and the playground name steps by table number, cards and clear steps included. A cast alone (`svg --length`) names a step by what it types, such as `"npm test" (2.1s)`, or by its time. There, a step begins after the previous step's output, and a card's time belongs to no step. One step names none.
- **Where the steps are.** From the `st:steps` tag ([spec_scenario.md](spec_scenario.md) → Recording again). Typed characters are the events before a step's Enter, back to its prompt. A one-character prompt looks typed, and the closing prompt of `end-prompt: true` tells it apart. Without one, its `pre-delay` shrinks as typing. Without the tag, the cast plays as recorded, with a warning.
- The cast keeps the recorded times. The same cast always gives the same timing.
- Without `--fps`, mp4 and GIF raise their default rate as for speed, by recorded length over played length.
- **Why at render time.** Each output can differ, and reading pauses need line counts that only the finished recording has.
- **Why at most.** A stretched short demo looks sluggish. Real limits are upper ones (X's 140 s, a reader's patience).
- **Why this order.** A wait shows nothing. A pause is reading time. Typing is the demo itself.
- **Why the still screen shrinks as one.** The viewer reads the output for the whole still screen, whichever pause the time comes from.

### Fit and crop

Crop cuts cells from each edge. Then fit moves edges in to the content. SVG, still SVG, mp4, PNG, and GIF draw the same window.

| Scenario | CLI | Cast tag | Default | Values |
|---|---|---|---|---|
| `render.crop-top`, `crop-bottom`, `crop-left`, `crop-right` | `--crop-*` | `st:crop-*` | 0 | cells cut from that edge |
| `render.fit` | `--fit` | `st:fit` | `height` | `none`, `height` (bottom edge), `width` (right edge), `both` |

- **Default `height`.** Rows below the content are dropped and the width stays. `none` is stored as `st:fit=none`.
- **Why height only.** Empty rows below a short demo are the common waste. A fitted width would give README demos side by side different widths.
- **What fit keeps.** The last row and column that any screen shows inside the cropped window: a non-blank cell or the visible cursor. A screen that is cleared later still counts, so text never runs off the edge. A still (`--at`, PNG) and its `Written:` size use only its own screen. Top and left stay at the crop. An empty recording keeps one row and one column.
- **The cast keeps the terminal size.** The window applies at render time. A PTY step needs its size before it starts, so measuring afterwards keeps the recording correct.
- **Drawn as a smaller terminal.** The window draws the same SVG as a recording in a terminal of that size. A cursor outside it is not drawn. A wide character cut by an edge draws blank.
- **Errors.** A crop that leaves no row or column is an error. The scenario path checks before the run. A cast is checked before the render, at its largest resize.
- **Why crop.** Crop shows part of a screen, such as a full-screen program's top rows, or a command's output without the line that typed it.
- **Cost.** With `fit: none` and no crop, a render does no extra work.

### Window chrome

An optional OS-style frame for README embeds. Default `none`.

| Source | Key / flag | Values |
|--------|------------|--------|
| Scenario | `render.window` | `macos`, `windows` (omit = `none`) |
| Cast header (v3) | `st:window=…` in `tags` | Written when not `none` |
| CLI | `--window` | `none`, `macos`, `windows` |

CLI > cast header > `none`. An unknown value is an error on the scenario path and the CLI. An invalid cast tag warns once and falls back to `none`.

- A title bar, border, rounded frame, and shadow replace the 8px outer margin. Inner padding is as in plain mode.
- **macOS:** three traffic-light circles at the left, the title centered, a line under the bar.
- **Windows:** the Windows Terminal tab row. The active tab has the terminal's background and holds a terminal icon, the title, and a close glyph. New-tab (+) and dropdown (∨) follow it. Minimize, maximize, and close sit at the right, each centered in 46 px. The row is `#1c1c1c` (dark) or `#ebebeb` (light). Glyphs take the title's color.
- **Icon:** an outlined 15 × 12 window with `>_`, the generic terminal sign. A recording does not name its shell, and PowerShell's filled, slanted logo belongs to PowerShell.
- **Shadow:** without a background, the faint shadow of the 1-pixel frame (2 px down, deviation 4, 22%). The 12 px margin has no room for more. On a background, the whole window casts a desktop shadow (10 px down, deviation 14, 45% black) over the whole canvas. A translucent window masks the shadow under itself.
- **Edge line:** dark macOS windows have a white 1-pixel line at 16% opacity just inside the edge, so the edge shows on a dark background.
- **Corners:** the title bar rounds its top corners only, because a fully rounded bar leaves gaps at the terminal. Both systems round window corners by 8 px. Terminal background, cell backgrounds, and cursor stay inside the rounded bottom corners at any padding and opacity.
- **Colors:** the luminance of `theme.bg` picks the light or dark palette. Other `theme` overrides affect terminal content only.
- **Resize:** the chrome follows `"r"` events.
- **mp4** draws the same bar ([spec_mp4.md](spec_mp4.md) → Window chrome).

#### Fixed chrome geometry (px)

Chrome does not scale with `font-size`, as real OS chrome does not. Tuned at `font-size` 16. `--size WxH` is the exception ([spec_mp4.md](spec_mp4.md) → Exact size).

| Constant | macOS | Windows |
|----------|-------|---------|
| Title bar height | 34 | 34 |
| Outer margin (shadow) | 12 | 12 |
| Side padding (controls inset) | 14 | 14 |
| Top padding (controls) | 9 | 9 |
| Outer corner radius | 8 | 8 |
| Control size | circles Ø16, gap 10 | glyphs 10 px (minimize, close) and 9 px (maximize), each in 46 px |
| Tab | — | 8 px in, 6 px down, top corners 6 px. 34 px before the title, 32 after it, at least 120 px |
| New-tab and dropdown | — | centered 20 and 46 px past the tab |

### Window title, background, margin, and padding

These settings shape the canvas around the terminal, like a desktop screenshot. CLI > cast header > default. The scenario path writes its values, with the CLI's on top, into the cast header. An unknown value is an error on the scenario path and the CLI. An invalid cast tag warns once and is left out.

| Setting | Scenario | CLI | Cast tag | Default | Values |
|---|---|---|---|---|---|
| Title | `render.window-title` | `--window-title TEXT` | `st:window-title` | The cast's `title` | No control characters, at most 256. Empty shows none |
| Background | `render.background` | `--background VALUE` | `st:background` (colors only) | None: transparent | One color, 2–4 gradient colors, or a `.png`, `.jpg`, `.gif`, `.webp` file of at most 8 MB |
| Margin | `render.margin` | `--margin N` | `st:margin` | 8 px, 12 with chrome, 32 with a background | 0–200 px |
| Padding | `render.padding` | `--padding N` | `st:padding` | 10 × 4 px at 16 px font | 0–100 px on every side |

**Title**

- Drawn only with chrome.
- Font family: `-apple-system, BlinkMacSystemFont, "SF Pro Text", "Segoe UI", "Helvetica Neue", Helvetica, Arial, "Noto Sans", "DejaVu Sans", sans-serif`. mp4 uses the first installed family.

| | macOS | Windows |
|---|---|---|
| Font | 13 px bold | 12 px |
| Place | centered over the bar | in the tab, 42 px from the left |
| Baseline | 21.5 px down | 24.5 px down |
| Room | 92 px clear on each side | tab fits the title, plus its glyphs, a 10 px gap, and the caption buttons |
| Color, dark / light terminal | `#c8c8c8` / `#4a4a4a` | `#d6d6d6` / `#333333` |

- Cut width: each printable ASCII character counts as its widest bold width in Verdana, Segoe UI, Arial, Tahoma, Trebuchet MS, and Calibri. A letter with a mark counts as its base. Other characters count as W (1.13 em), wide ones as two terminal cells (16.12 px). So SVG and mp4 cut at the same place, clear of the buttons.
- A longer title ends in `…`. Under two terminal cells of room, no title. A window too narrow for the new-tab glyphs or a tab leaves them out. A resize cuts the title again.

**Background**

- Covers the whole canvas. A margin of 0 shows none.
- A gradient runs from the top-left to the bottom-right corner, colors at even steps. Colors are `#rgb` or `#rrggbb`, separated by spaces or commas. `#rgb` is stored as `#rrggbb`, which mp4 needs.
- An image is embedded as a `data:` URI, scaled to cover, centered, and cropped. An `<img>` SVG loads no other files, so a reference would show nothing on GitHub. The 8 MB cap keeps every recording from growing that large.
- An image path is relative to the scenario's folder in `render.background`, and to the current folder on the CLI.
- An image is not stored in the cast, which names no local file ([spec_cast.md](spec_cast.md)). `--format cast` with an image is an error. The playground finds images by file name ([spec_playground.md](spec_playground.md)).

**Margin and padding**

- Margin holds the shadow with chrome. Below 12 px the canvas edge cuts it.
- Padding replaces both inner paddings. The terminal background grows with it.

### Accessible name

The `<svg>` has `role="img"` and an XML-escaped `aria-label`, also for empty recordings and stills:

1. The title bar's text (`window-title`, the scenario's `title` by default), with or without a drawn window.
2. The title, when `window-title` is `""`.
3. `Terminal recording`.

A visible label and the accessible name should match (WCAG "label in name"). The name says what the image shows, not which tool made it. The CLI's `<picture>` snippet uses the `title` as `alt` ([spec_cli.md](spec_cli.md) → Outputs list). The `aria-label` helps where the SVG is opened alone or embedded with `<object>`.

### Translucent window: opacity and blur

A translucent window lets the background show through the terminal, as a transparent desktop terminal does. Only the window's own fill becomes translucent, because the text is the point. CLI > cast header > default.

| Setting | Scenario | CLI | Cast tag | Default | Values |
|---|---|---|---|---|---|
| Opacity | `render.opacity` | `--opacity N` | `st:opacity` | 1 | 0–1, how much of the window's fill covers the background |
| Blur | `render.blur` | `--blur N` | `st:blur` | 0 | 0–50 px, Gaussian standard deviation for the background seen through the window |

- Translucent: the terminal's default background and the title bar. Opaque: text, cursor, border, buttons, title, and every cell background the program set.
- Without a background the window stays opaque, with a warning: the page behind the SVG is unknown. A blur on an opaque window also warns.
- The blur repeats edge pixels outward and works on sRGB values, as mp4 does. An image is embedded once.
- Contrast: the dark theme's text has 9.1:1. Over white it has 5.6:1 at 0.85, 4.8:1 at 0.8, and 3.5:1 at 0.7. WCAG AA asks 4.5:1. So a bright image wants 0.85 or more, and a dark one allows about 0.7.

## Failure Behavior

"Kept if locked" below: a partial `.svg` is deleted, but an earlier one stays while another program holds it open without delete sharing (Windows).

### Scenario path (`--format svg`)

| Phase | On failure |
|---|---|
| Output path a directory, the output is the scenario file, or the output folder missing with no `pre` | Checked before `pre`: error, nothing recorded, exit `1` |
| `pre` | Fail-fast. No cast or SVG ([spec_pre_post.md](spec_pre_post.md)) |
| An output check after `pre` (folder missing, or `pre` put a directory or a link to the scenario where an output goes) | Error before the recording. `post` runs. Exit `1`, or the failing `post` command's code |
| Cast write | Error. No SVG. `post` runs. Exit `1`, or the failing `post` command's code |
| SVG render | Cast kept. Kept if locked. Exit non-zero. `post` runs |
| Written SVG over 10MB | Warning that suggests `--format mp4` or `--max-fps`. Files kept, exit code unchanged |
| `post` | Fail-fast. Written files remain ([spec_pre_post.md](spec_pre_post.md)) |

### `svg` subcommand

The input file is never modified.

| Situation | Behavior |
|---|---|
| The output is the input file | Error before reading. Exit `1` |
| Output folder missing, or output path a directory | Error that names the path. Exit `1` |
| Cast not found | Exit `1`. An earlier `.svg` stays |
| Invalid header, terminal size, or event JSON | Exit non-zero. No SVG. An earlier `.svg` is deleted unless locked |
| Render failure | Exit non-zero. Kept if locked |
| Unsupported event codes, invalid resize | Warning. Continue |
| Written SVG over 10MB | Warning that suggests mp4 or `--max-fps`. File kept, exit `0` |

## Testing

- Text checks decode every layer back to row text, color, and row, so a layer or cursor on the wrong line fails.
- Scenario-path SVG and mp4 output is byte-identical to `scenetake svg` / `scenetake mp4` on the written cast.
- Tests read markup, not pixels. Encoding changes are also checked by eye through `<img>`, as GitHub shows SVG, at several loop times. For a window markup change, look at the SVG itself, because the PNG rasterizer draws the window separately.

## References

- [agg usage](https://docs.asciinema.org/manual/agg/usage/)
- [spec_highlight.md](spec_highlight.md) owns the coloring in cast events. The header `theme` is separate.

## Alternatives Not Chosen

| Idea | Why not |
|---|---|
| SVG for full-screen TUIs | Size grows with changed cells × frames (4K 60fps matrix: about 53MB), X does not accept SVG, and browsers play 200×60 matrix at 1–2 fps. Use mp4 ([spec_mp4.md](spec_mp4.md)) |
| `.svgz` | Renders only with `Content-Encoding: gzip`. Size limits apply to the decompressed SVG anyway |
| `--max-fps` on by default | Typing and bulk output such as curl need full timing. The size warning suggests it |
| One cursor moved by keyframes, or one shared timeline in a custom property | Smaller files, but much more main-thread time or dropped frames |
| Per-cell lifetimes for matrix-like output | Few glyphs carry over unchanged, so it costs more than it saves |
| Soft font glyphs as private-use characters | Nerd Font and Powerline icons use the same range |
| `TERM_PROGRAM=scenetake` to enable soft fonts | Every program would need to know scenetake, and it hides the host's `TERM_PROGRAM`. A program flag keeps the tools independent |
| Soft fonts as a `data:` URI web font | Needs a font writer, and browser rasterizing would not match mp4. Not tried |
| Cell-unit coordinates (`scale(cellWidth)` per row) | Slower playback, and 1.6px text scaled up is unchecked in Firefox and Safari |

## Lessons Learned

- **ConPTY counts a selector after a wide character as a cell.** After ⚡, Windows 11's ConPTY (build 26200) counts U+FE0F or U+FE0E as a third cell, and U+20E3 as one more. scenetake draws what ConPTY sends.
- **Inline SVG renders differently from `<img>`.** Inline, anti-aliasing can change, and rows with no text (soft font glyphs or block elements on a background) can show faint seams in Edge. Rounding row positions would remove them but move every baseline by up to half a pixel, so it is not done.
