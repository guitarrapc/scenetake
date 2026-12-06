# SVG Output Specification

Status: **Implemented**

## Motivation

For README and documentation embeds, animated SVG is often preferable to GIF: smaller file size, crisp scaling, and easy web embedding without a player.

External tools such as [agg](https://docs.asciinema.org/manual/agg/) (GIF) and [asg](https://github.com/kingsword09/asg) (SVG) can convert cast files, but requiring a second install and a second command adds friction. Built-in SVG output lets users produce `.cast` and `.svg` in one invocation while keeping cast as the canonical artifact defined in [spec_cast.md](spec_cast.md).

Rich TUI recordings (`copilot --banner`, `sl`, `matrix`, etc.) work on the scenario path when a step sets `pty: true` ([spec_pty.md](spec_pty.md)), or from **external asciinema casts** converted via the `svg` subcommand.

## Scope

- SVG output via `--format svg` or the `svg` subcommand. CLI: [spec_cli.md](spec_cli.md). Scenario `render:` keys: [spec_scenario.md](spec_scenario.md).
- Built-in C# SVG renderer (no bundled external binary).
- **Row-diff** animated SVG (changed rows only, each shown and hidden by a CSS `visibility` animation) with optional **`--max-fps`** frame sampling (default **off**).
- VT emulator. (see [VT emulator](#vt-emulator)).
- Named color themes, `dark` by default ([spec_scenario.md](spec_scenario.md) → Color themes), a default `font-size` of `16`, and a default `font-family` stack tuned for programming.
- Block cursor (`theme.fg` at 50% opacity, no blink); DECTCEM visibility (`\e[?25h`, `\e[?25l`).
- Warn-and-continue for unsupported cast event codes.
- Resize cast events (`"r"`) during `svg` conversion.
- **Window chrome** (v2): optional `macos` or `windows` frame. Default is plain terminal (no chrome).

Cast file format (header, versions, written event codes): [spec_cast.md](spec_cast.md).

## `svg` Subcommand — Input and Events

- Accepts cast files defined in [spec_cast.md](spec_cast.md) (asciicast v2 or v3, read-only).
- Render metadata resolution: CLI overrides > cast header > defaults. See [spec_cli.md](spec_cli.md).
- Processes `"o"` (output) and `"r"` (resize) events. Silently skips `"i"`, `"m"`, and `"x"`. Other codes warn once (warn-and-continue).
- Invalid or out-of-range resize sizes warn once and are skipped.
- Canvas size is the maximum terminal dimensions across the header and all valid `"r"` events. On shrink, a per-frame viewport clip shows the current terminal size within the fixed canvas (`preserveAspectRatio` on the root `<svg>`).

## Renderer Requirements

### VT emulator

| Category | Support |
|---|---|
| CSI cursor (`A`–`F`, `G`, `H`, `d`) | Yes |
| Tab (HT) | Yes — moves to the next stop, every 8 columns, and stops at the last column. It writes nothing, so the cells it passes keep what they show |
| Erase (`J`, `K`, `X`), insert/delete (`@`, `P`, `L`, `M`, `S`, `T`) | Yes — erased cells, and the lines a scroll or a line feed at the bottom brings in, take the current background color and nothing else, as xterm's bce. `ED 3` erases the scrollback in a terminal, and scenetake keeps none, so it changes nothing, as an unknown mode does not |
| Scroll region (`r`), save/restore (`s`, `u`, `ESC 7/8`) | Yes |
| Alternate screen (`?1049h/l`), cursor visibility (`?25h/l`) | Yes |
| SGR: bold, faint, italic, underline, strikethrough, overline, reverse, conceal, 16/256/true color | Yes — `;` and `:` forms. A double underline (`21`) is drawn single. Concealed text (`8`) occupies the same cells, including the width selected by an emoji variation selector. The cells show only their background. The cast keeps what the program wrote. The numbers after a colon belong to the code before them: `4:0` ends the underline and `4:1`–`4:5` start one (each drawn single), and `38:2::r:g:b` may name a color space before `r`. The underline color (`58`) is read in both forms and not drawn |
| Unicode wide chars, surrogate pairs, combining marks, VS | Yes — a character takes two cells when its East_Asian_Width is W or F in Unicode 15.1, as glibc's wcwidth and Windows' ConPTY count it: CJK, and emoji that are emoji by default, such as ⚡ and 😀. An emoji that is text by default, such as 🌡 or ☑, takes one cell, and two when U+FE0F follows it. A mark outside the BMP, such as an ideographic variation selector, joins the character before it as one inside it does. A write, erase, insert, or delete that reaches one cell of a wide character leaves both cells blank, keeping its colors |
| OSC, DCS other than soft fonts, SOS, PM, APC | Skipped (not rendered). Each ends at BEL or `ESC \`, or where a terminal cuts it off: CAN, SUB, or the ESC of another sequence. The cast filter and the masker end one at the same bytes. A soft font cut off that way does not load |
| G0–G3 designations, SI/SO, LS2/LS3, SS2/SS3 | Yes. DEC line drawing (`ESC ( 0`) draws its lines and symbols ([DEC line drawing](#dec-line-drawing)), and other sets draw as ASCII |
| Soft fonts (DECDLD) | Yes. Glyphs are drawn from their bitmaps ([Soft fonts](#soft-fonts)) |
| Block elements U+2580–U+259F | Yes — rects covering their exact part of the cell, as in mp4 (see [Row encoding](#row-encoding)) |

Tests: `tests/Scenetake.Core.Tests/TerminalTests.cs`.

### DEC line drawing

A curses program draws its boxes with the VT100's line drawing set: it writes `ESC ( 0`, the letters `lqqqk`, and `ESC ( B`. ncurses does so with `TERM=xterm-256color`, the `TERM` a Unix PTY step gets, so this is how Python's curses, dialog, and other C programs look by default. With some terminals it designates the set into G1 once and switches with SO and SI.

- **Codes.** 0x5F–0x7E draw what a VT100 draws: `j k l m n q t u v w x` the box, `a` ▒, `` ` `` ◆, `f` °, `g` ±, `o p r s` the scan lines, `y z { | } ~` ≤ ≥ π ≠ £ ·, `b c d e h i` the symbols for control codes, and `_` a blank. Other codes and text that is not ASCII stay as they are.
- **Cells.** A cell holds the character it shows, so the SVG, mp4, PNG, GIF, the screen in a `--strict` error, and a `keys` entry's `wait` all see `┌─┐`. The cast keeps the bytes the program wrote.
- **How long.** Until the program designates another set, or RIS. A program that ends without switching back leaves the text after it in lines, as in a terminal. ncurses switches back at the end of every screen update.
- **A soft font named `0`** replaces it, as on DEC terminals.

### Soft fonts

A program can load its own glyphs into the terminal with a DECDLD string and draw them with plain ASCII codes, as `matrix --mode movie` does. Without soft font support the DCS was skipped, so a recording showed the ASCII codes (`#`, `2`, `=`) instead of the glyphs.

- **Loading.** `ESC P Pfn;Pcn;Pe;Pcmw;Pss;Pt;Pcmh;Pcss { name glyph;glyph… ESC \`.
  - Glyphs load from code 0x20 + Pcn, at 0x21 at the lowest for a 94-character set (Pcss 0).
  - The matrix is Pcmw × Pcmh pixels, with Pcmw 2–4 the VT220 widths 5–7. A size given as 0 comes from the data.
  - Pe 0 replaces the font of that name, 1 only the codes loaded, 2 drops every font first.
  - Other DCS strings (Sixel, DECRQSS, tmux passthrough) stay skipped.
- **Selecting.** `ESC (`, `)`, `*`, `+` (94-character sets) and `ESC -`, `.`, `/` (96-character sets) name a set into G0–G3. The name may carry an intermediate, as in `ESC ( SP @`. SI, SO, LS2, and LS3 pick the set for GL, and SS2 and SS3 for one character. A font is used wherever a designation names it, whether the designation comes before or after the font loads. DECSC and DECRC save and restore the designations and GL with the cursor, and RIS drops every font.
- **One font, two byte streams.** Both draw the same cells:

  | Path | Font name | Set | Characters |
  |---|---|---|---|
  | Unix, or the out-of-band ConPTY | as the program wrote it (` @`) | G0 (`ESC ( SP @`), then `ESC ( B` | plain ASCII |
  | The in-box Windows ConPTY | rewritten to `@` | G1 (`ESC ) @`) | each run between SO and SI |

- **Cells.** A cell keeps the glyph it was written with, and the code as its text. A code the font does not define draws blank, as on DEC terminals. Glyphs are compared by bitmap, so the same font loaded twice draws the same.
- **Drawing.** The matrix is stretched to the cell whatever its size, as terminals do: 12×24 becomes 9.92×20 at 16px. The SVG draws each glyph as one path in `<defs>` and each cell as a `<use>` of it ([Row encoding](#row-encoding)). mp4 scales the bitmap ([spec_mp4.md](spec_mp4.md) → Fonts).
- **Whether a program sends a soft font is up to the program.** It sees scenetake's PTY, not the host terminal, so it cannot confirm that the recording draws soft fonts. The in-box ConPTY answers the device attributes query (DA1) itself, and on Unix nothing answers it. The scenario tells the program instead: `run: matrix --mode movie --soft-font`. matrix 1.2.0 has no `--soft-font`, and under scenetake it uses the soft font only on Windows with `WT_SESSION` set.

### Animation and layout (plain terminal)

- Replay follows cast event timestamps. **`--max-fps`** (default **off**) caps sampling when set.
- **The scenario path renders the cast it just wrote**, with its millisecond times, markers dropped, and the header's render settings, plus `--max-fps` from the CLI. `scenetake --format svg` therefore writes the same SVG as `scenetake svg` on the resulting cast.
- Output is self-contained animated SVG (CSS only, no JavaScript).
- Animations **loop indefinitely**; one cycle matches agg GIF timing with `--last-frame-duration 0`: cast playback through the last output event, then hold the final frame for the preceding output-to-output idle gap before restarting at `t = 0`.
- **Ending** ([spec_scenario.md](spec_scenario.md) → `render`, [spec_cli.md](spec_cli.md) → Options):
  - `end-hold` replaces that hold: the loop is the last event's time plus `end-hold`. A recording ends with an event after its final screen, the last output or the closing prompt, that draws nothing and only sets the default hold ([spec_scenario.md](spec_scenario.md) → Pauses). With `end-hold` that event is left out, so the hold starts when the final screen shows, as `end-hold: 0` asks.
  - `fade-out` adds its seconds after the hold. Over them the rows and the cursor fade from opacity 1 to 0, linearly, and the loop starts again at full opacity. They sit in one group, `<g class="fade">`, with one `opacity` animation of the loop's length. The terminal's background, the window, and `background` are outside it and stay, so the end looks like the terminal clearing, also through a translucent window. `fade` is never given to a row, color, or timing class.
  - `speed` plays the recording faster or slower before the end is added (Playback speed below): the loop is the last event's time divided by the speed, plus the default hold divided by it, or plus `end-hold` as set.
  - `loop: false` writes the shared rule with `forwards` in place of `infinite`. The SVG plays once, and each element keeps its value at the end of the loop: the elements of the final screen are visible from then on, and no others. Elements visible to the end use a rule without `animation-name` or keyframes that end visible, and every other window ends hidden, so nothing else changes. There is no fade then: it would fade the final screen for good.
- **Row-diff** animation: only changed rows are emitted as timed layers. Cursor and viewport resize use separate layers. Row encoding: [Row encoding](#row-encoding).
- **Layer timing.**
  - Every animated element has class `l` (`visibility: hidden`, with one shared rule for loop length, step-start timing, and looping) and a timing class for its window. Hidden elements are not painted. Elements kept at opacity 0 were, and playback stuttered (see [Lessons Learned](#lessons-learned)).
  - Show and hide times are whole milliseconds. A window that ends inside the loop is a delay to its start plus keyframes shared by every window of the same length: `.x{animation-delay:4.969s;animation-name:y}` with `@keyframes y{2.76076%{visibility:visible}}`. With step-start timing, a keyframe's value holds up to its offset, so one step is the whole window.
  - Other windows: visible from 0 to the end of the loop is `.x{visibility:visible}`; from a later time to the end of the loop is one keyframe with its own offset. A window that is never visible has no rule.
  - Offsets have enough decimals to resolve 1µs of the loop. Starts are never later and ends never earlier than their millisecond, so a layer and its replacement overlap for under 2µs and never leave a gap.
  - Windows with identical show and hide times share one class, so a full-screen redraw costs one rule.
  - **Class names are short and lowercase.** Rows, colors, and timing draw from one pool, so names never collide. The first 959 names are one or two characters. Rows and colors take names as they first appear. Timing classes and shared keyframes are named last, most used first. A window that starts at 0 takes its keyframes' name as its class. Timing nothing refers to is not written.
  - Names are lowercase because HTML in quirks mode matches class selectors case-insensitively, so `.a` and `.A` would collide in an SVG inlined in such a page.
  - **Screens replaced at the same cast time are dropped.** Without `--max-fps`, when several screens share one cast time, only the last is drawn. The others would be shown and hidden at the same offset, so they are never visible.
- Trailing blank frames after alternate-screen restore are trimmed when the event stream indicates a screen clear.
- Background from `theme.bg`; monospace font at resolved `font-size` and `font-family`.
- Cell metrics in units of `font-size`: cell width 0.62, row height 1.25, and the text's baseline 0.95 below the row's top.
- Padding when `window` is `none`:
  - **Outer:** 8px transparent margin.
  - **Inner:** horizontal `font-size × 10/16`, vertical `font-size × 4/16`, clamped (horizontal 4–16px, vertical 2–8px).
- Block cursor at the emulator position when visible; hidden by `\e[?25l`.

### Row encoding

Each row layer is one line. It holds the row's background rects, then its block elements, then its soft font glyphs, then its text. Lines end with `\n` on every OS.

- **Background.** One `<rect>` covers each run of cells with the same non-theme background, whatever the foreground or style. A single CSS rule gives these rects crisp edges.
- **Block elements** (U+2580–U+259F) are rects covering their exact part of the cell, as the mp4 rasterizer draws them:
  - halves, eighths, and quadrants;
  - shades (░ ▒ ▓) as 25%, 50%, and 75% `fill-opacity`;
  - parts of one color and height that touch along the row merge into one rect.
- **Soft font glyphs** ([Soft fonts](#soft-fonts)) are one `<use href="#id" x>` per cell, at the text baseline like a `<text>`, so row-local content needs no `y`. The color is a fill class, or inherited for the theme's foreground.
  - Each glyph is one `<path>` in `<defs>`: its pixels as rects in the glyph's own pixels, scaled to the cell and moved up by the baseline offset. One path per glyph keeps anti-aliased rects free of seams.
  - Ids are given on first use. They skip `c` (the cursor) and names starting with `r` (reused rows are `r0`, `r1`, …).
- **Text.** Each row uses whichever of two encodings is shorter:
  - **Run form:** one `<text>` per run of identical style, spread to the run's cells with `textLength`. This is small for prose and typing.
  - **Glyph-list form:** one `<text>` per foreground and weight/slant, with an `x` for each glyph and spaces left out. This is small for sparse colored output such as matrix rain, gauges, and TUI chrome.
- **Rows with underlined, struck through, or overlined cells** always use the run form, because the line also runs on over spaces between words. Such spaces are drawn with their line up to the row's last such character that is not a space, as in mp4. Spaces after it are left out like any other trailing spaces. A block element or soft font glyph with a line puts a space with it in the run over its cell, so the line also runs there, as in mp4. Several lines on one run share one `text-decoration`.
- **Colors.** Text in the theme's foreground has no fill of its own; it inherits one from the group around all rows. Any other text color is a class with one CSS rule. Rects keep `fill` attributes, so that the crisp-edge rule still matches them.
- **Row-local coordinates.** A row layer may draw its content with the baseline at y=0, so its `<text>` elements carry no `y`. A per-row class (`transform: translate(0, Ypx)`) then moves the layer to its row.
  - Each layer keeps whichever form is shorter.
  - A row gets its class once the bytes its layers would have saved pay for its CSS rule.
- **A layer of one `<text>`** carries the layer's classes on the `<text>` itself, without a `<g>`.
- **Empty layers** (a row that went blank) draw nothing and are left out.
- **Multi-unit cells.** In the glyph-list form, a cell whose text is more than one UTF-16 unit (surrogate pair, combining mark) gets its own `<text>`. SVG gives one `x` per addressable character, and browsers count those differently. The run form needs no split, because its `textLength` is the width of the run's cells, not its length in UTF-16 units.
- **Characters XML forbids.** U+FFFE and U+FFFF are written as U+FFFD, because one of them makes the whole SVG unreadable.
- **No default attributes** (`font-weight="normal"`, `lengthAdjust="spacing"`) are written.
- **Scrolled rows are reused.** When a row's content already appeared in an earlier layer on another line (output scrolled), the layer is a `<use>` of that earlier content instead of a copy.
  - The first copy gets an `id`.
  - Row-local content is compared byte for byte as it is, and the `<use>` takes the new row's class.
  - Absolute content is re-encoded at the earlier line, compared, and shifted with `y="dy"`.
  - Rows shorter than a `<use>` are written out.
- **The cursor** is one `<rect id="c">` in `<defs>`, and each position is a `<use href="#c" x y>` of it.
  - A position shown and hidden together with a row layer on its own row goes last inside that layer, with no timing of its own.
  - Other positions carry their own timing class.

The glyph-list form puts each glyph at its cell's left edge. The run form lets the browser spread glyphs with `textLength`, which can place them up to "cell width − font advance" apart. That is a sub-pixel shift for the default fonts (about 0.3px with Cascadia Mono at 16px), so rows look the same either way.

| Cast (`svg` subcommand) | 1.4.2 | Row encoding | + timing and reuse | + classes, block rects, row-local | + unseen frames dropped, lowercase names | + visibility, shared keyframes |
|---|---|---|---|---|---|---|
| `samples/basic.cast` (typing) | 130KB | 108KB | 56KB | 46KB | 46KB | 42KB (−68% overall) |
| `samples/scenario_format.cast` (typing) | 433KB | 362KB | 183KB | 147KB | 147KB | 132KB (−70%) |
| `samples/interactive-pty.cast` (TUI) | 1.31MB | 0.96MB | 0.53MB | 0.23MB | 0.23MB | 0.22MB (−83%) |
| `samples/pty.cast` (small matrix) | 2.39MB | 0.61MB | 0.56MB | 0.43MB | 0.41MB | 0.41MB (−83%) |
| `matrix --fps 60`, 200×60, 7.5s | 117MB | 26.9MB | 26.4MB | 19.7MB | 17.0MB | 17.0MB (−85%) |
| Same, `--max-fps 20` | 25.6MB | 5.9MB | 5.8MB | 4.3MB | 4.35MB | 4.35MB (−83%) |

Every sample got smaller at each step except the last, where lowercase names cost typing samples, interactive-pty, and matrix with `--max-fps 20` a little.

- **Timing and reuse** took 41–50% off typing and TUI samples, where CSS was about 40% of the file and scrolled rows 7–36%. It took 2–8% off matrix output, where glyphs dominate.
- **Classes, block rects, and row-local coordinates** took another:
  - 13–20% off typing samples;
  - 56% off interactive-pty, half of which was block elements as stretched glyphs;
  - 23–26% off matrix output, from fill classes and row-local `y`.
- **Dropping frames that are never visible** took 5% off pty and 14% off matrix 200×60 (25% at 384×108). **Lowercase names** fit fewer names in one character, which added 0.3–0.9% to typing samples and 0.3% to interactive-pty and to matrix with `--max-fps 20`. With class names masked, the typing samples and that matrix file are byte-identical. In interactive-pty the longer names also moved 3 rows from row-local to absolute coordinates.
- **Visibility with keyframes shared by window length** took 1–10% off typing samples (8% off basic, 10% off scenario_format) and 4% off interactive-pty (5% with `--max-fps 20`). pty and matrix output, dominated by glyphs, changed by 1% or less. The smallest SVGs, with few layers and few shared lengths, grew by up to 56 bytes, because `visibility` keywords are longer than opacity values (`resize.cast`, 2.0KB, +2.6%).

Sizes are of LF files.

### Memory

- Rendering memory stays near the output size, not events × screen size. The replay timeline holds no screen contents, and each row layer is encoded as soon as it is created.
- Rows scrolled off the top are dropped, because nothing renders scrollback.
- Measured with a full-screen `matrix --fps 60` recording on Windows 11:

  | Terminal | SVG | Peak memory |
  |---|---|---|
  | 200×60 | 17.0MB | 116MB (was 4.8GB) |
  | 384×108 | 53.2MB | 272MB (did not finish before: over 43GB) |

### Still SVG

`--at TIME` (`svg` subcommand, or `--format svg` on the scenario path) writes one screen instead of the animation: the screen the animated SVG shows `TIME` seconds into the recording, with `end` the final screen it holds before it loops, or with a step's `id` the screen right after that step's output ([spec_cli.md](spec_cli.md) → `--at`, [spec_scenario.md](spec_scenario.md) → Step ids).

- The screen is the last frame of the animation's timeline shown by then, from the same frames, after the trailing blank alternate-screen restore is trimmed. So `end` is the final screen of the animated SVG, not the shell's screen after a full-screen program exits and clears.
- The still has the window, title, background, opacity, and blur of the animated SVG. It has no `.l` rule, no timing rules, and no fade, so every element shows without CSS animation, also in an image converter that ignores `@keyframes`. `--max-fps`, `loop`, `end-hold`, `fade-out`, and `speed` do not apply.
- Before the first output the still is the empty terminal, as the animation shows it then. After the end it is the final screen, with a warning. At a step's `id` it has no cursor ([spec_scenario.md](spec_scenario.md) → Step ids).
- **Why a still SVG.** A page or a slide that shows the result of a command does not need it typed out, and some places show an SVG without running its CSS animation. A still of a typing demo is also about a tenth of its animated size: `basic` is 3.3KB against 42KB.

### Playback speed

`render.speed`, `--speed`, or an `outputs` entry's `speed` plays the SVG, the mp4, and the GIF that many times as fast as recorded, from `0.25` to `4` ([spec_scenario.md](spec_scenario.md) → `render`, [spec_cli.md](spec_cli.md) → Options).

- **What changes.** Every event's time is divided by the speed before the frames are built, and so is the default hold at the end. Typing, the pauses before and after steps, and output all go faster together, so the demo keeps its rhythm. At 2x a screen the recording shows at 10 s shows at 5 s.
- **What does not.** `end-hold` and `fade-out` are seconds of the output, added after the sped-up recording: they say how long a viewer sees the final screen, which a speed should not cut. `--at` names a moment of the recording, as the cast's line and its times give it, because a still is not played. A PNG has no speed.
- **The cast keeps the recorded times.** The speed is the `st:speed` tag ([spec_cast.md](spec_cast.md)), as the other render settings are. So each output can have its own speed: the README's SVG as recorded and a shorter mp4 for X from one recording. asciinema and other players that do not read the tag play the recording as it was.
- **Lengths on stderr.** Each `Written:` line of an SVG, mp4, or GIF gives how long it plays and the speed, such as `3.2s at 2x`. The cast's line keeps the recorded length and adds the length at the speed: `5.7s, 2.8s at 2x`.
- **Frame rates follow the speed.** A video at speed s and f fps shows the recording as f / s fps would: at 2x and 30fps, as 15fps. Typing then shows two or three characters a frame, and a full-screen program loses screens. `sl` (about 25 screens a second) kept 99% of its screens at 1x and 30fps, and 60% at 2x, moving one or two screens a frame unevenly. So without `--fps`, mp4's default 30 and GIF's default 20 are multiplied by a speed above 1, rounded up, to at most 60 and 50. At 2x the mp4 at 60fps and the GIF at 40fps have the frames of 1x at 30 and 20: `sl`'s GIF showed 130 screen changes at both speeds, at the same 653.9KB, and its mp4 went from 34.9KB to 34.1KB. Above 2x for mp4 and 2.5x for GIF the cap leaves fewer frames per screen. A slower speed keeps the default: slowing down is for seeing more of a fast program. An SVG needs nothing: it has no frame rate, and the browser draws each change at its display's refresh. A given `--fps` is kept.
- **Why one factor.** A demo that feels slow is slow everywhere: the typing, the pauses, and the output. Tuning `typing-speed`, `post-delay`, and each step's timing one by one changes its rhythm, needs a new recording or a `--replay`, and still leaves the length of a PTY step's output. A factor applies to all of it at once, and per output, without running anything again.
- **Why from 0.25 to 4.** At 4x typing is already a blur, and 0.25x is enough to follow a full-screen program that redraws fast.

### Length

`render.length`, `--length`, or an `outputs` entry's `length` plays the SVG, the mp4, and the GIF in at most that many seconds, from `1` to `600` ([spec_scenario.md](spec_scenario.md) → `render`, [spec_cli.md](spec_cli.md) → Options). The author says how long the demo may be, and scenetake decides where the time goes, instead of the author tuning `typing-speed`, `pre-delay`, and `post-delay` step by step. It is not with `speed`, which decides the same thing: setting both is an error, and a command-line option replaces the other one from the scenario or the cast.

- **What shrinks, in turn.** Each gap between two events of the cast is one kind of time. The kinds give up time in this order, each down to a floor, all gaps of a kind by the same factor:

  | Order | Kind | What it is | Floor |
  |---|---|---|---|
  | 1 | Wait | A gap inside a command's output longer than 0.5 s, with nothing drawn: a build's silence, `sleep`, a person thinking in an interactive step | 0.3 s |
  | 2 | Pause | The still screen after a step's output, up to the next typed character: the time to read it. The step's `post-delay`, the next comment and prompt, and the next step's `pre-delay` are in it and shrink together, and so are the escape codes at the end of the output that draw nothing, such as a program showing the cursor again as it exits | 0.6 s + 0.08 s per line of its output (at most 3 s), and 0.15 s before the next command |
  | 2 | Pause | The gap after a card | 1.0 s + 0.25 s per line |
  | 2 | Pause | The screen before the first command: the prompt, the opening pause, and the first `pre-delay` | 0.45 s |
  | 2 | Pause | A prompt's `pre-delay` with no output before it, such as after a card or a clear step | 0.15 s |
  | 2 | Pause | The default hold on the final screen, and other gaps over 0.2 s | 1 s for the hold, 0.3 s for the others |
  | 3 | Typing | The gaps between a command's typed characters | 0.025 s a character |
  | — | Motion | Gaps inside output up to 0.5 s: a progress bar, a TUI redrawing, keys echoed | Never shrinks |
  | — | Structure | Gaps up to 0.2 s outside output: the prompt, Enter, a comment line | Never shrinks |

- **What never changes.** A recording that is already within the length plays as recorded: nothing is stretched. An explicit `end-hold` and the `fade-out` are seconds of the output and count toward the length as they are.
- **When it cannot fit.** With every kind at its floor, the output plays at its shortest, and stderr warns with the three steps that take longest then: `length 8s is too short for this recording, which takes at least 12.3s. Longest steps then: 3 (2.1s), 4 (1.8s), 6 (1.7s). Leave out steps or output, or set speed instead`. A uniform speed-up past the floors would make the text unreadable, which defeats the demo, so it is left to the author.
- **Which steps it names.** Each gap at its shortest goes to the step whose time holds it, as the time per step splits the cast ([spec_scenario.md](spec_scenario.md) → Time per step), and a gap across two steps is shared by its seconds in each. So no step takes longer at its shortest than the table says it took. A recording, a replay, and the playground name the steps by their numbers in the table, which is printed just above, cards and clear steps too. A cast alone, which `svg --length` converts, has no table and only its `st:steps` tag, which holds the commands: each begins with the event after the output of the one before it, a card's time on the screen is no step's, and each is named by what it types, such as `"npm test" (2.1s)`, or by its time in the cast. A recording of one step names none.
- **Why so short** (2026-11-24). The first wording, `is shorter than this recording can play: 12.3s with every wait, pause, and typed character at its shortest. At their shortest, step 3 (Coloring stdout) takes 2.1s, ...`, ran past 300 characters with three step names, and the user found it wordy. The floors are described here, and the table above the warning names the steps.
- **Where the steps are.** The kinds come from the cast's `st:steps` tag ([spec_scenario.md](spec_scenario.md) → Recording again): which events are each step's output. The typed characters are the events before a step's Enter, back to its prompt. A prompt of one character looks typed, and the closing prompt of `end-prompt: true` tells it apart. Without one, its `pre-delay` shrinks as typing, and the still screen before it ends at the prompt. A cast without the tag, written by another tool or an earlier scenetake, plays as recorded with a warning.
- **The cast keeps the recorded times.** The length is the `st:length` tag ([spec_cast.md](spec_cast.md)), as speed is `st:speed`, so each output can have its own length from one recording: the README's SVG as recorded, and a 15 s mp4 for X. The same cast always gives the same timing, and a re-recording that keeps every step's output keeps the output too.
- **Lengths on stderr.** Each `Written:` line of an SVG, mp4, or GIF gives how long it plays and the length: `15.0s, length 15s`.
- **Frame rates.** Without `--fps`, mp4 and GIF raise their default rate as for speed, by the recorded length over the played one.
- **Why at render time.** The cast stays as recorded, so the length can differ per output, and the outputs are known in full: a reading pause needs the number of lines a step printed, which a recording knows only after it typed the step. A first prototype on 2026-11-22 set the timing keys before recording from a target. It needed a second pass for the line counts, and wall-clock output times moved the typing speed from run to run.
- **Why at most, and no stretching.** The same prototype stretched short demos up to the target: a three-command demo reached 30 s only with 5 s pauses, and looked sluggish. Demos have upper limits in practice (X's 140 s, a reader's patience), not lower ones.
- **Why this order.** A wait shows nothing, so it costs the viewer least. A pause is reading time, kept above what its output needs. Typing is the demo itself, and at 0.025 s a character it still reads as typing. One factor for all of them, as the prototype had, shrank the reading pauses as much as a build's silence.
- **A card's lines are its cursor moves, less the corner mark** (2026-11-26). A card writes one cursor move per line, and with fit one more for the bold space that marks its corner. The count always took one off, so with `render.fit: none`, which writes no mark, a card of three lines read for two.
- **Why the steps are split by where they begin** (2026-11-23). The first version split the cast by its `st:steps` tag. The moment before the first prompt and a title card's `pre-delay` went to the first command, which then took 1.6 s at its shortest against 1.2 s in the time per step. The recording knows where every shown step begins, so the warning splits by those times.
- **Why the still screen shrinks as one** (2026-11-22). The reading floor first applied only to the gap after a step's output, and the gap from the prompt to the first character never shrank. Once `pre-delay` passed after the prompt ([spec_scenario.md](spec_scenario.md) → Pauses), a demo with `post-delay: 0` had nothing to shrink there and kept all of its `pre-delay`. The viewer reads the output for the whole still screen, whichever pause the time comes from. The welcome sample's logo also showed the cursor again 0.25 s after its last line. That gap counted as motion and never shrank, though nothing moved.

### Fit and crop

A render draws a window of the terminal instead of all of it: `render.crop-top`, `crop-bottom`, `crop-left`, and `crop-right` (`--crop-*`) cut cells from each edge, and then `render.fit` (`--fit`) moves the bottom edge (`height`), the right edge (`width`), or both in to the content. SVG, still SVG, mp4, PNG, and GIF draw the same window.

- **The default is `height`.** A scenario without `render.fit` and a cast without `st:fit` leave out the rows below the content, and keep the terminal's width. `none` draws the whole terminal, and the cast then stores `st:fit=none`. A cast that an earlier scenetake wrote has no `st:fit`, so it is drawn with the default too.
- **Why height and not both.** Empty rows below a short demo are the common waste, and removing them changes nothing that fills the screen: a full-screen program, or output that scrolls. A fitted width would make each demo as wide as its longest line, so demos shown side by side in a README would differ in width, and a short command would make a narrow image.

- **What fit keeps.** The last row and the last column that any screen of the recording shows inside the cropped window: a cell that is not a blank in the default style, or the visible cursor. A screen that a later one clears still counts, so text never runs off the edge while it plays. A still image (`--at`, PNG) looks at its own screen only, and so does the size its `Written:` line prints, which until 2026-11-26 was the animation's. The top and left edges stay where the crop puts them. A recording that shows nothing keeps one row and one column.
- **The cast keeps the terminal.** `width` and `height` stay the recording's size, and the window is applied when a cast is drawn, from `st:fit` and `st:crop-*` ([spec_cast.md](spec_cast.md)). A PTY step runs at its full size, and a player that does not know these tags shows the whole terminal.
- **Drawn as a smaller terminal.** The window's cells, cursor, and viewport are those of a terminal of the window's size: a recording whose text fits inside a window draws the same SVG as one made in a terminal that size. A cursor outside the window is not drawn. A wide character that the window's left or right edge cuts in half is drawn as a blank cell.
- **Errors.** A crop that leaves no row or no column is an error: on the scenario path before anything runs, from the scenario's `width` and `height`, and on a cast before the render, from the largest size its resize events reach.
- **Why.** A short demo in the default 80 × 24 terminal draws mostly empty rows, and the right size was found by trying: the showcase samples set `height` by hand for each tool. Fit measures the recording instead. Crop shows part of a screen, such as a full-screen program's top rows or a command's output without the line that typed it.
- **Why in the render, not the recording.** A PTY step needs its size before it starts, and a full-screen program draws for that size. Measuring after the recording keeps the recording correct and leaves the choice to each render.
- **Cost.** Fit replays the recording once more to measure it, without copying screens, and stops as soon as the content reaches the edges it moves: a full-screen program's first screen ends the pass, and so does the first screen of output that fills the terminal. With `none` and no crop a render does no extra work.

### Window chrome

Optional OS-style frame for README embeds. Configured via `render.window` in scenario YAML, `st:window` in v3 cast `tags`, or `--window` on CLI. Default: **`none`** (plain terminal above).

| Source | Key / flag | Values |
|--------|------------|--------|
| Scenario | `render.window` | `macos`, `windows` (omit = `none`) |
| Cast header (v3) | `st:window=…` in `tags` | Written when not `none`; omitted otherwise |
| CLI | `--window` | `none`, `macos`, `windows` |

Priority: **CLI > cast header > default `none`**. Unknown values error on scenario path and CLI; invalid cast tag warns once and falls back to `none`.

#### Visual behavior

- Replaces the plain 8px outer margin with a title bar, border, rounded outer frame, and drop shadow.
- **macOS title bar:** three traffic-light circles at the left and the title centered, as Terminal.app draws it, with a line under the bar.
- **Windows tab row:** the tab row of Windows Terminal, the terminal Windows 11 opens. The active tab, in the terminal's background color so that it runs into the terminal, holds a terminal icon, the title, and a close glyph; the new-tab (+) and dropdown (∨) glyphs follow it, and the minimize, maximize, and close glyphs sit at the right, each centered in 46 px. The row is darker than the tab in dark mode (`#1c1c1c`) and lighter in light mode (`#ebebeb`); glyphs take the title's color. The earlier Windows chrome, a flat bar with the title at the left and three filled gray squares, looked like no Windows window.
- **The icon** is an outlined 15 × 12 window with a `>_` prompt, the generic sign for a terminal. Windows Terminal shows the profile's icon there, but a recording does not say which shell or profile made it, and PowerShell's logo, a filled slanted tile with `>_`, belongs to PowerShell; an outline with no fill or slant reads as "a terminal", not as that logo.
- **Shadow:** without a background, the faint shadow of the 1-pixel frame (2 px down, deviation 4, 22%). On a background, the window's whole shape casts a desktop window's shadow: 10 px down, a Gaussian deviation of 14, 45% black, filtered over the whole canvas so that a small window's shadow is not cut short. A window without a background stands on whatever page shows the SVG, and its 12 px margin has no room for a deep shadow, so it keeps the faint one. A translucent window keeps the shadow outside itself with a mask; an opaque one covers it.
- **Edge line:** a dark macOS window has a white 1-pixel line at 16% opacity just inside its edge, over the title bar and the terminal, as a dark-mode macOS window has. On a dark background the dark border alone disappears, and the line keeps the window's edge in view. Light macOS windows and Windows windows have none.
- **Title bar shape:** top corners rounded; bottom edge straight (flush with terminal viewport — avoids a gap between bar and terminal). Windows 11 rounds a window's corners by 8 px, as macOS does.
- **Bottom corners:** the mask that keeps the rows inside the terminal has the window's rounded bottom corners, so the terminal's background, a cell's background, and the cursor stay inside the border, whether the window is opaque or translucent, and at any padding.
- **Chrome colors:** derived from terminal `theme.bg` luminance (light vs dark chrome palette). `theme.preset` and resolved header colors drive this; per-key `theme.fg` / `theme.bg` overrides affect **terminal content only**, not chrome palette selection beyond bg luminance.
- **Resize:** chrome width/height follow viewport `"r"` events; chrome elements share `viewport-*` layer animation timing with the terminal background mask.
- **Inner terminal padding** (around cell content) is unchanged from plain mode.
- **mp4** draws the same title bar and controls. Without a background it leaves out the outer margin, shadow, rounded corners, and border, because video has no transparency; on a background it draws them all. See [spec_mp4.md](spec_mp4.md) → Window chrome.

#### Fixed chrome geometry (px)

Does **not** scale with `font-size` (matches real OS window chrome). Tuned at default `font-size` 16.

| Constant | macOS | Windows |
|----------|-------|---------|
| Title bar height | 34 | 34 |
| Outer margin (shadow) | 12 | 12 |
| Side padding (controls inset) | 14 | 14 |
| Top padding (controls) | 9 | 9 |
| Outer corner radius | 8 | 8 |
| Control size | circles Ø16, gap 10 | glyphs 10 px (minimize, close) and 9 px (maximize), each in 46 px |
| Tab | — | 8 px in, 6 px down, top corners 6 px; 34 px before the title, 32 after it, at least 120 px |
| New-tab and dropdown | — | centered 20 and 46 px past the tab |

#### Samples

- `samples/theme.yaml` — color demo, no chrome, `preset: light` on a light gradient.
- `samples/theme-macos.yaml` — `window: macos`, `preset: dark`, on a gradient that tints the window through `opacity: 0.85`.
- `samples/theme-windows.yaml` — `window: windows`, `preset: dark`, on a gradient.
- `samples/showcase/fetch.yaml` — `window: macos` on a three-color gradient, with the scenario's title in the bar.
- `samples/showcase/vim.yaml` — `window: macos` on an image, `../background.webp` (`samples/background.webp`), with `margin: 64`, and a translucent window over it: `opacity: 0.8`, `blur: 8`.
- `samples/translucent.yaml` — `window: macos` on the same image, with `opacity: 0.7` and `blur: 6`, and output badges that stay opaque.
- `samples/scenario_format.yaml` — every setting below except opacity and blur.

### Window title, background, margin, and padding

A demo for a README or a post often sits better in a titled window on a background, as a screenshot of a desktop would. These four settings shape the canvas around the terminal. They follow the other render settings: **CLI > cast header > default**. The scenario path writes the scenario's values, with the CLI's on top, into the cast header.

| Setting | Scenario | CLI | Cast header (v3 `tags`) | Default | Values |
|---|---|---|---|---|---|
| Title | `render.window-title` | `--window-title TEXT` | `st:window-title=TEXT` | The cast's `title` (the scenario's `title`) | Text without control characters, at most 256 characters. Empty shows no title. |
| Background | `render.background` | `--background VALUE` | `st:background=#rrggbb …`, colors only | None: the canvas outside the terminal is transparent | One color, 2–4 colors for a gradient, or a `.png`, `.jpg`, `.gif`, or `.webp` file of at most 8 MB |
| Margin | `render.margin` | `--margin N` | `st:margin=N` | 8 px; 12 px with chrome; 32 px with a background | 0–200 px around the terminal or window |
| Padding | `render.padding` | `--padding N` | `st:padding=N` | From the font size: 10 × 4 px at 16 px | 0–100 px between the terminal's edge and its text, on every side |

An unknown value is an error on the scenario path and the CLI. An invalid cast tag warns once and is left out.

#### Title

- **Only with chrome.** Without `window`, the title is not drawn.
- **Font:** the viewer's system sans-serif, 13 px bold on macOS as the system draws it, and 12 px in a Windows Terminal tab: `-apple-system, BlinkMacSystemFont, "SF Pro Text", "Segoe UI", "Helvetica Neue", Helvetica, Arial, "Noto Sans", "DejaVu Sans", sans-serif`. The mp4 uses the first of those families that is installed where it renders. The title used to be in the terminal's monospace font; next to a system sans-serif it was what looked least like a real window.
- **Measure:** where to cut a title is decided by widths that no common sans-serif exceeds, so the SVG and the mp4 cut a title at the same place whatever font draws it. Each printable ASCII character has the width that the widest of Verdana, Segoe UI, Arial, Tahoma, Trebuchet MS, and Calibri in bold gives it: Verdana nearly always, and DejaVu Sans on Linux has nearly Verdana's widths. A letter with a mark counts as its base letter, any other character as W (1.13 em), and a wide character as two cells of the terminal's font (16.12 px), more than CJK in any sans-serif. The drawn title is no wider, so a cut title stays clear of the buttons.
- **Place:** macOS centers it over the whole bar, as Terminal.app does, with its baseline 21.5 px below the window's top edge. Windows starts it in the tab, 42 px from the window's left edge, with its baseline 24.5 px down.
- **Room:** macOS keeps the buttons' width and a 10 px gap clear on both sides (92 px each), so a centered title never meets the buttons. On Windows the tab fits its title, as measured to cut it, and leaves room for the new-tab and dropdown glyphs, a 10 px gap, and the caption buttons; the SVG and the mp4 therefore draw the same tab. A longer title is cut between characters and ends in `…`. With room for less than two cells of the terminal's font at the title's size, there is no title. A window too narrow for the new-tab and dropdown glyphs leaves them out, and one too narrow for a tab leaves the tab out.
- **Colors** follow the chrome palette:

| Chrome | Dark terminal | Light terminal |
|---|---|---|
| macOS | `#c8c8c8` | `#4a4a4a` |
| Windows | `#d6d6d6` | `#333333` |

- **Default from the cast's title.** A scenario names itself in `title`, and a window shows a title. Chrome used to show none, so every committed sample with chrome and a title changed when the title came.
- **Resizing:** the title belongs to each chrome layer, so a window that a resize event narrows cuts it again.

#### Background

- **Covers the whole canvas**, behind the window and its margin. A margin of 0 leaves no background in view.
- **A gradient** runs from the canvas's top-left corner to its bottom-right one (`x1=0 y1=0 x2=1 y2=1` in bounding-box units), with the colors at even steps.
- **Colors** are `#rgb` or `#rrggbb`, separated by spaces or commas. `#rgb` is stored as `#rrggbb`: the mp4 renderer reads only the long form.
- **An image** is embedded in the SVG as a `data:` URI, scaled to cover the canvas and cropped to it, centered (`preserveAspectRatio="xMidYMid slice"`). A browser shows an `<img>` SVG without loading anything else, so a file reference would show nothing on GitHub. The 8 MB limit keeps one photo from making every recording that large.
- **An image path** is relative to the scenario file's folder in `render.background`, as `cwd` is, and to the current folder on the CLI.
- **An image is not stored in the cast**, which names no file of the computer it was recorded on ([spec_cast.md](spec_cast.md)). The scenario path passes it to the SVG and mp4 it renders from the cast. `--format cast` with an image is an error, because the cast alone would lose it.
- **The playground** reads no files. The page gives it each image with a name, and a background finds an image by its file name, so a scenario's `../background.webp` works unchanged ([spec_playground.md](spec_playground.md)).

#### Margin and padding

- **Margin** sets the outer margin, which with chrome also holds the shadow. Below 12 px with chrome, the shadow is cut at the canvas edge.
- **Padding** replaces both inner paddings with one value. The terminal background and the mask grow with it, so text keeps its distance from the window's edge.

### Accessible name

The `<svg>` element has `role="img"` and an `aria-label`, which a screen reader says for the image:

1. The title bar's text: `window-title`, which is the scenario's `title` unless it gives another text. It is the name with and without a drawn window, so the name matches the text the image shows.
2. The title, when `window-title` is `""`.
3. `Terminal recording`, for a recording with neither.

It is XML-escaped. An empty recording, which the renderer draws as an empty terminal, has it too, and so does a still SVG.

- **Why not the tool's name.** Every SVG was named `scenetake output`, which says what made the image and nothing of what it shows. A README image of a demo is named after the demo.
- **Why the title bar's text first.** A visible label and the accessible name should match (WCAG's "label in name"). The theme previews show it: their cast's title is `theme presets`, and each bar shows the theme's name, which is the name each preview gets.
- The `<picture>` that the CLI prints for a light and a dark SVG takes the scenario's `title` as its `alt` ([spec_cli.md](spec_cli.md) → Outputs list). A README's own `![alt](...)` names the `<img>`, and an `<img>` does not expose the SVG's own name, so the attribute helps where the SVG is opened by itself or embedded with `<object>`.

### Translucent window: opacity and blur

A background shows only around the window. A translucent window lets it show through the terminal too, as a desktop terminal with a transparent background does. The text is what a recording is for, so only the window's own fill becomes translucent. These settings follow the others: **CLI > cast header > default**.

| Setting | Scenario | CLI | Cast header (v3 `tags`) | Default | Values |
|---|---|---|---|---|---|
| Opacity | `render.opacity` | `--opacity N` | `st:opacity=N` | 1: opaque | 0–1, how much of the window's fill covers the background |
| Blur | `render.blur` | `--blur N` | `st:blur=N` | 0: none | 0–50 px, the standard deviation of a Gaussian blur on the background seen through the window |

- **What becomes translucent:** the terminal's default background and the title bar. Text, the cursor, the border, the buttons, the title, and every cell whose background the program set stay opaque, so highlighted lines, status bars, and selections keep their colors.
- **Needs a background.** Without one, the window stays opaque, and a warning says so. The canvas outside the terminal is transparent, so a translucent window would show whatever page the SVG is on, which scenetake cannot know. A blur on an opaque window warns too: nothing shows through to blur.
- **Blur** draws the background twice: sharp over the canvas, and blurred and cut to the window's shape under the window's fill. The background is defined once and referenced, so an image is embedded once. The blur repeats the canvas's edge pixels outward (`edgeMode="duplicate"`), so a window near the edge does not blur in transparent black, and it works on sRGB values, as the mp4 renderer does.
- **Contrast.** The text keeps its color, but what is behind it changes. The dark theme's text (`#d0d0d0` on `#282c34`) has 9.1:1. Over white it has 5.6:1 at 0.85, 4.8:1 at 0.8, and 3.5:1 at 0.7, below the 4.5:1 that WCAG AA asks of body text. Over mid gray (`#808080`) it keeps 6.2:1 at 0.7. So a bright image wants 0.85 or more, and a dark one allows about 0.7. A blur also takes the image's detail away from behind the text.

## Failure Behavior

### Scenario path (`--format svg`)

| Phase | On failure |
|---|---|
| Output path a directory, the output is the scenario file, or the output folder missing when there is no `pre` | Checked before `pre`: error, nothing recorded, exit `1`. |
| `pre` | Fail-fast; no cast or SVG. See [spec_pre_post.md](spec_pre_post.md). |
| An output check fails after `pre` (folder missing, or `pre` put a directory or a link to the scenario where an output goes) | Error before the recording; `post` runs; exit `1`, or the failing `post` command's code. |
| Cast write | Error; SVG not attempted; `post` runs; exit `1`, or the failing `post` command's code. |
| SVG render | Cast retained; partial `.svg` deleted, or an earlier one kept while another program holds it open without delete sharing (Windows); exit non-zero; `post` still runs. |
| Written SVG over 10MB | Warning suggesting `--format mp4` or `--max-fps` ([spec_cli.md](spec_cli.md) → Logging); files kept, exit code unchanged. |
| `post` | Fail-fast; cast (and SVG if written) remain. See [spec_pre_post.md](spec_pre_post.md). |

### `svg` subcommand

| Situation | Behavior |
|---|---|
| The output is the input file (for example `scenetake svg image.svg`) | Error before the input is read; the input is untouched; exit `1` |
| Output folder missing, or output path is a directory | Error naming the path; exit `1` |
| Cast not found | Exit `1`; an earlier `.svg` of the same name is kept |
| Invalid header, missing/out-of-range terminal size, invalid event JSON | Exit non-zero; no SVG written; an earlier `.svg` of the same name is deleted, unless another program holds it open without delete sharing (Windows) |
| SVG render failure | Exit non-zero; partial `.svg` deleted, or an earlier one kept while another program holds it open without delete sharing (Windows) |
| Unsupported event codes, invalid resize | Warning only; continue |
| Written SVG over 10MB | Warning suggesting mp4 or `--max-fps` ([spec_cli.md](spec_cli.md) → Logging); file kept, exit `0` |

The input file is never modified by the `svg` subcommand.

## Testing

| Suite | Coverage |
|-------|----------|
| `tests/Scenetake.Core.Tests/TerminalTests.cs` | VT emulator (CSI, Unicode, alt screen, region scrolls by count, insert/delete lines, tabs, `ED 3`, colon sub-parameters, lines through and over text, concealed text, marks outside the BMP, widths at both ends of every wide range and against characters that Unicode makes wide or not, text after an emoji where ConPTY put it, wide characters cut by a write, erase, insert, or delete, the erase and scroll background, strings cut off by CAN, SUB, or ESC). Replay timeline: same-time writes keep the last screen, and a blank final screen gives the same frames either way. Soft fonts: both byte streams, a DECDLD split across chunks, a designation before the load, undefined codes, the matrix size from the data, erase control, other DCS strings and SOS, PM, APC skipped, glyph cells against text cells, DECSC/DECRC, RIS, single shifts |
| `tests/Scenetake.Core.Tests/SvgRenderTests.cs` | Row-diff smoke, marker timing, `--max-fps`, colors that stay in their cells beside green text in every theme, streamed file output matches in-memory render, row encoding choice (glyph list vs run, underline, strikethrough and overline, no concealed text, multi-unit cells, background spans, shared keyframe rules), combining marks, block and shade rects, LF line endings, inherited foreground and fill classes, single-text layers, row-local content in every layer form, short lowercase class names, unused timing left out, keyframes shared by window length, no gap where a layer replaces another, dropped zero-length frames, run `textLength` in cells, underlined spaces and block elements, plain block elements kept out of run text, block-only rows decoded to their row, XML-invalid characters, scenario theme color validation, cast warning prefix, soft font glyphs as `<use>`s of `<defs>` paths (path pixels, scale, position, color), both soft font byte streams giving the same SVG, underlined glyphs, glyph ids. Text checks decode every layer form back to row text, color, and row, and cursor checks cover cursors inside row layers and with their own timing, so a layer or cursor drawn on the wrong line fails. |
| `tests/Scenetake.Core.Tests/SvgRenderTests.cs` (speed) | `SpeedScalesTheTimelineNotTheHold`: at 2x the SVG shows at t what 1x shows at 2t, its loop is half, an explicit end hold and fade-out are not halved, 1x is the recording, and a still is the same at any speed. `SpeedValues`: the range, a trailing `x`, and the errors |
| `tests/Scenetake.Tests/SpeedTests.cs` | Through the binary: `render.speed` becomes `st:speed` while the events keep the recorded times, `svg --speed 1` undoes it, an outputs entry's `speed`, capture's saved `render.speed`, the errors, and the `Written:` lines. `DefaultFpsFollowsSpeed`: the default frame rates at each speed, and a given `--fps` kept. With ffmpeg, an mp4 and a GIF at 2x and a given `--fps` have half the frames, and at the default rate (60 and 40) the frames of 1x. Needs `SCENETAKE_BIN` |
| `tests/Scenetake.Core.Tests/StepTimesTests.cs` | The time per step and the steps a length warning names: each shown step's start, typing, output, and end, labels after masking, the final screen with and without `end-prompt`, parts that add up to each line and to the cast over random times, the three longest steps at their shortest by name and by what a cast alone types, none for one step, and no step longer at its shortest than in the table for a scenario with cards, a clear step, and hidden steps. |
| `tests/Scenetake.Tests/LengthTests.cs` | Through the binary: `render.length`, `st:length`, `svg --length`, an outputs entry, capture, the errors. `TimePerStep`: the table after the cast's `Written:` line, the same in a replay, none for capture, and the warning's step names. Needs `SCENETAKE_BIN` |
| `tests/Scenetake.Tests/ScenarioRenderTests.cs` | Scenario path (`--format svg` / `--format mp4`) output is byte-identical to `scenetake svg` / `scenetake mp4` on the written cast (default, `--max-fps`, render overrides). Needs `SCENETAKE_BIN`; mp4 also needs ffmpeg. |
| `tests/Scenetake.Core.Tests/WindowChromeTests.cs` | `render.window` / cast tag / CLI resolution; chrome SVG structure; the Windows Terminal tab row and the tab's width for short, long, and cut titles and narrow windows; title, background, margin, padding, opacity, and blur: parsing, cast tags, the warnings without a background or on an opaque window, and the translucent and blurred SVG markup (image embedded once); the shadow with and without a background, masked for a translucent window; the dark macOS edge line; the title's font and the widths that cut it |

Run: `dotnet test` from the repository root runs every test project. CI runs all four.

**Encoding changes are also checked by hand**, because tests read markup, not pixels.

- **Look.** Render every sample and fixture with the old and new code. Screenshot both through `<img>` in headless Chromium, at 5 points of the loop. Pin the time inside the SVG's own `<style>` (`animation-delay: -Ts; animation-play-state: paused` on `.l`, and every delay rule moved back by T), then compare pixels.
- **Timing.** When only the timing encoding changes, the markup with timing classes masked must be identical. Each element's show and hide times can then be compared directly, including whether a layer and its replacement still switch together.
- **Playback cost.** Play each SVG for a few seconds through `<img>` and read the requestAnimationFrame intervals and the main-thread time over the DevTools protocol.

## Cross-Document Notes

- [spec_mp4.md](spec_mp4.md) — mp4 output for full-screen TUIs and sharing; reuses this emulator, the cell color rules, the cell metrics, and the loop timing.
- [spec_cast.md](spec_cast.md) — cast header, `st:window` tag, v2 header rules.
- [spec_scenario.md](spec_scenario.md) — `render.window`.
- [spec_cli.md](spec_cli.md) — `--window`.
- [spec_highlight.md](spec_highlight.md) — cast-event coloring (header `theme` is separate).

## References

- [agg usage](https://docs.asciinema.org/manual/agg/usage/)
- [asg](https://github.com/kingsword09/asg)

## Alternatives Not Chosen

| Idea | Why not |
|---|---|
| Competing with video for full-screen TUIs | SVG is lossless and symbolic, so its size grows with changed cells × frames. Even compact, 4K 60fps matrix is about 53MB, and X does not accept SVG. Those recordings go to mp4 ([spec_mp4.md](spec_mp4.md)). |
| `.svgz` | It renders only when the server sends `Content-Encoding: gzip`. File-size limits and viewer memory apply to the decompressed SVG anyway. |
| `--max-fps` on by default | Full timing matters for typing and bulk output such as curl. The size warning suggests it instead. |
| One cursor element moved by keyframes | 14–24% smaller typing SVGs. But moving one element with `translate`, `transform`, or CSS `x`/`y` added 50–70% main-thread time on busy recordings in headless Edge. Many cursor elements that only switch on and off cost nothing extra. |
| One shared timeline (an animated custom property `--f`, each layer's show and hide as numbers) | 13–20% smaller typing SVGs. Animated on every layer, it tripled main-thread time (basic: about 110 → 335 ms/s). Animated once on the root, it was cheaper for typing, but it dropped frames on pty and interactive-pty (p95 33–50ms). |
| `visibility` with one keyframes rule per window | It removed the stutter, but main-thread time on scenario_format and interactive-pty rose from 205–214 to 281–315 ms/s, partly because twice as many frames ran. Keyframes shared by window length brought it to 108–144 ms/s. |
| Shared keyframes with step-end timing | Each shared rule then needs two steps, visible at 0% and hidden at the end. git and stream-output, whose windows rarely share a length, grew 2.6% and 5.9%. With step-start one step is enough. |
| Per-cell lifetimes for matrix-like output | Only 14% of matrix 200×60 glyphs (5% for pty) carry over unchanged, glyph and color, into the next layer of their row. Per-cell timing would cost more than it saves. |
| Soft font glyphs as private-use characters in the cell text | No renderer would need to change, but Nerd Font icons and Powerline symbols use the same range and would be drawn as soft font glyphs. |
| scenetake naming itself to commands (`TERM_PROGRAM=scenetake`) so they use their soft font | It worked for matrix on Windows and in WSL. But each program would have to know scenetake by name, and it would replace the host's `TERM_PROGRAM` for every command. A program flag such as matrix's `--soft-font` keeps both tools independent. |
| Soft font glyphs as a web font in a `data:` URI | It would keep the compact glyph-list form for matrix rain. But it needs a font writer, and the browser's font rasterizer would not match the mp4's bitmap scaling. Not tried. |
| Cell-unit coordinates (`scale(cellWidth)` per row, integer `x`) | Another 8 points off matrix output. But matrix 200×60 played about 1.5× slower per frame, and text drawn at 1.6px and scaled up is unchecked in Firefox and Safari. Chromium does not apply its minimum font size to SVG inside `<img>`. |

## Lessons Learned

- **Line drawing was out of scope, and curses programs need it** (2026-12-01). Other sets than soft fonts drew as ASCII, because the Windows ConPTY turns line drawing into Unicode before scenetake reads it, and the tools recorded for the samples write Unicode. A TUI author on Linux got `lqqqk` for every box of a Python curses program, and worked around it with `NCURSES_NO_UTF8_ACS=1`, which only a curses author knows. With `TERM=tmux-256color` ncurses writes Unicode by itself, and the same program now gives the same PNG, byte for byte, with both.
- **A renderer must not guess colors** (2026-12-01). A "matrix rain tint" drew white text next to green as bright green, for the heads of `cmatrix` columns. The emulator keeps a cell's color, not whether the program set it, so every theme whose foreground is also its white (`dark`, the default, `dracula`, and `github-dark`) tinted default-color text too, also across the space after a green sign: the `g` of `❯ git`, the first letter after `✔`, the `/` of `+12/-3`. Two of the five personas of a usability evaluation saw it and changed their theme. A terminal draws no such tint, and no sample needed it, so it is gone rather than limited to white that a program sets, which would still color white text in a diff or a prompt.
- **The baseline was too high** (2026-12-01). At 0.8 the letters sat about 0.15 of the font size above the middle of their row. In a row with a background color, the top of `Å` was cut and the space was below, the cursor and progress bars hung under their line, and the first line stood close to the title bar. The letters of Cascadia Mono, Consolas, Courier New, and Lucida Console reach at most 0.93 above the baseline and 0.30 below it, and BIZ UDGothic 0.88 and 0.12. Fonts center their letters in a row of 1.25 at a baseline between 0.87 (Consolas) and 1.0 (BIZ UDGothic). 0.95 keeps them all in their row, within the half pixel that the mp4's whole pixels may take. `dominant-baseline: central` would follow the viewer's font, but the mp4 and the SVG would then differ, and each row-local layer would need it.
- **Square corners under a round border** (2026-12-01). Only a translucent window's background was cut to the rounded corners, so an opaque window showed the terminal's dark corners outside its border. Four of the five personas saw it. The tests compared markup, and the PNGs that showed the look to us come from the rasterizer, which has round corners. Look at the SVG itself when the window's markup changes.
- **The old window shadow was the shadow of a line.** The filter sat on the frame, a rectangle with a 1-pixel stroke and no fill, so it shadowed the stroke alone, and at 22% it barely showed. That is also why the mp4 left it out. Seen next to a whole window's shadow on 2026-11-16, it was the main thing that kept a window on a background from looking like a desktop screenshot.

- **One more element per chrome layer renamed timing classes.** Short class names go to the most-used timing first, and the title adds a use to each chrome layer's timing. Re-rendering the committed samples on 2026-11-16 changed only the title line in `theme-macos`, `devtools`, and `vim`. In `demo`, `quickstart`, `theme-windows`, and `sl`, it also swapped the names of some timing classes, with the same drawing. A sample's SVG is compared byte for byte with the playground's replay, so all of them were rendered again from their casts.
- Row-diff layers keep typing-heavy casts small (46KB for `basic.cast`). Full-screen redraws emit one layer per changed row.
- **Where the bytes went.** Before the row encoding change, a full-screen matrix SVG spent about 113 bytes per `<text>` for 1.26 characters on average. Because matrix paints its own black background, it also had a background `<rect>` per text run. Those two were 57% and 40% of the file.
- **Choose the encoding per row.** A glyph-list encoding applied to every row made the typing demo 19% larger, because prose is cheaper as runs. Choosing per row made every sample smaller.
- **Grouped animation rules.** With one animation rule per row layer, the `<style>` block of the 200×60 matrix SVG was 1.19MB. Grouping row layers by keyframe cut it to 0.36MB. (Later replaced by one class per keyframe; see below.)
- **Combining marks.** A cell holding a combining mark (for example a decomposed `é`) crashed rendering in 1.4.x, because the block-element check assumed a second UTF-16 unit was a low surrogate.
- **The last column keeps its character** (2026-11-26). After a write to the last column the cursor stays there until the next character wraps. A character outside the BMP (an emoji, a Nerd Font icon) skipped that wrap and wrote over the last column, a combining mark went on the character before it, and a backspace kept the wrap, so the next character went to a new line. All of SVG, mp4, PNG, and GIF showed it.
- **What no terminal draws** (2026-11-27). A code audit found places where the emulator drew a screen that no terminal shows. Each was seen by rendering a hand-written cast to PNG:
  - An OSC or DCS that a program left open hid all later output, to the end of the recording.
  - A tab wrote spaces over the cells it passed. Near the right edge of a terminal whose width is not a multiple of 8, it went on to the next line.
  - `ED 3` erased the screen below the cursor.
  - A colon was read as a semicolon: `4:0` reset every attribute, and `4:3` made the text italic. `58;2;r;g;b` lost the underline, because its numbers were read as codes of their own.
  - An ideographic variation selector took a cell and drew a missing glyph, which moved the rest of the line.
  - Writing over one half of a wide character left the other half, and the two were drawn over each other.
- **A finished todo item looked like an open one** (2026-12-02). Strikethrough (SGR `9`), overline (`53`), and double underline (`21`) were not read, and concealed text (`8`) showed. The recording gave no warning, since the cast held the codes, and only the image was wrong. The mp4, PNG, and GIF draw them as the SVG does.
- **Erases and scrolls fill with the background color alone** (2026-11-27). An erase filled with the whole current style, reverse and underline included, and a scroll with the default style. Both now take the current background color alone, as xterm's bce does. Of the committed samples, only nyancat looks different: its first scroll comes while its dark blue is set, and the line it brings in is now blue, not the default gray. interactive-pty draws the same, with one row written inline instead of shared.
- **Render from the cast, not from memory.** The scenario path used to render the in-memory events, whose times are not rounded to milliseconds and which still include markers. The same recording then gave a different SVG than `scenetake svg` on its cast. For a matrix recording that was 8,402 keyframes against 719, and 118MB against 117MB before the row encoding change. Reading the written cast back makes the cast the single source for every derived output.
- Frame sampling is optional (`--max-fps`); default off keeps full timing for typing and bulk output (e.g. curl).
- Trailing blank alternate-screen restore frames should be trimmed when the event stream contains screen-clear sequences.
- Window chrome should stay **fixed px** like a real desktop window; scaling chrome with `font-size` looked wrong in README embeds. A video of a set size is different: `--size WxH` enlarges the chrome with the text ([spec_mp4.md](spec_mp4.md) → Exact size).
- Title bar corners must be rounded on the **top only**; a fully rounded title-bar rect leaves visible gaps where it meets the terminal viewport.
- Chrome control layout (button size, padding, title bar height) needed visual iteration; fixed constants are preferable to formula-based scaling.
- Snapshotting the whole screen (both main and alternate grids) on every changed event made memory grow with events × screen size: 4.8GB for a 200×60 full-screen TUI, and more than 43GB at 384×108.
  - Replaying the events twice, once to build the timeline and once to draw the selected frames, costs less than keeping snapshots.
  - It also cut render time from 5.8s to 2.6s at 200×60.
- **Animation CSS dominated typing demos.** After the row encoding change, about 40% of a typing SVG was CSS: one keyframe per layer with 6-decimal ranges and a millisecond fade, plus one `animation:` rule per layer and per cursor move. Step-end keyframes with only switch points, ms-level precision, one shared `.l` rule, and a class per keyframe halved typing and TUI SVGs. (Later replaced by delays and keyframes shared by window length; see below.)
- **Scrolling repeats rows.** Output that scrolls rewrites every row it moves. Reusing the first copy with `<use>` removed 7–36% of typing and TUI samples (interactive-pty most). It needs a byte-exact check, because the matrix-rain tint of that time depended on neighbors. It also needs a CSS selector that still matches inside `<use>` content (`rect:not([class])`, not `g.layer>rect`).
- **A CSS rule on `text` overrides `fill` attributes.** Setting the default color with `text{fill:…}` turned every colored line into the default color. The default has to be inherited from an ancestor instead.
- **Block elements: rects, done properly.**
  - Before #38, blocks were already rects, but only the halves and the full block had their own shape. Every other block glyph, including ▘ and ▔, filled the whole cell. #38 switched to font glyphs stretched with `textLength` and `lengthAdjust`.
  - Font glyphs keep the font's height, so input boxes in TUIs showed seams between rows and cells. They also cost about 100 bytes per cell, half of interactive-pty.
  - Rects sized per glyph, as mp4 draws them, fix both.
- **Choosing row-local coordinates layer by layer did not work at first.** Charging the row's CSS rule to each layer meant typing layers, which save about 10 bytes each, never paid for it. Adding up the savings per row until they pay for the rule fixed it.
- **Check rendering through `<img>`.**
  - Screenshots of an SVG inlined in HTML changed text anti-aliasing with some animation setups, presumably because of separate compositing. Through `<img>`, as GitHub shows it, the same files were pixel-identical.
  - The run/glyph-list choice can flip when attribute lengths change. That shifts glyphs by under a pixel, with no visible change.
- **A literal `<` in `<style>` is an XML error**, for example `@property` `syntax: "<integer>"`. Inlined in HTML, the stylesheet is silently dropped instead. Escape it as `&lt;`.
- **TUIs write one screen several times within a millisecond.** In matrix 200×60, 2,711 layers had a zero-length keyframe, 2.7MB of a 19.7MB SVG that was never visible.
- **Scrollback that nothing reads still costs memory.** The screen kept every row scrolled off the top. A cast that scrolls 300,000 lines peaked at 1,050MB for a 2KB SVG. Dropping those rows brought it to 144MB, with the same output.
- **Render time.** Two changes took matrix 200×60 from 3.3s to 2.3s and 384×108 from 23s to 14.8s, with byte-identical output. First, each changed row is encoded row-local, and that pass also measures the absolute form. The absolute form is then encoded only when it is kept or when the reuse check compares it with an earlier absolute layer, instead of for every row. Second, the drawing pass no longer hashes every screen again. With unseen frames dropped, they take 1.7s and 10.1s (Windows 11).
- **Hashing the screen after every event dominated the first pass.** It was 43% of the render at 200×60 and 67% at 384×108, where 10,166 of 10,875 events share their millisecond with the next one. Without `--max-fps` only the last screen of such a run is drawn, so the screen is now hashed only after the run's last event. The SVGs are byte-identical, and in one session 200×60 went from 2.0s to 1.3s and 384×108 from 17.1s to 5.0s. A blank final screen still takes the full pass, because trimming a trailing restore looks at frames inside same-time runs.
- **Scrolls moved one cell at a time.** Every line feed at the bottom copied each cell of the scroll region, so a cast that scrolls 300,000 lines took 6.1s for a 2KB SVG. Rows are contiguous in the screen array, so one block copy now moves the region for scrolls and for inserted and deleted lines: 1.5s, with the same output.
- **Copies and number texts dominated a fitted render** (2026-11-26). With `fit: height`, the default, the canvas is often smaller than the terminal. Each replay then made a canvas-sized copy of the screen for every frame, with a blank main and alternate grid that the copy overwrote. Encoding also made the same texts again and again:
  - each glyph's `x` and each run's `textLength` formatted a number;
  - each glyph looked for its color group by walking the row's groups, about 190 for matrix rain;
  - each bold or faint cell made its `#rrggbb` color again.

  Now the copy for a frame goes into the copy of the frame before, an alternate grid exists only while a program is on it, the number texts are made once per column, groups are found by color, and bold and faint colors are cached. A 120×40 matrix cast of 150 frames went from 427ms to 270ms, and its allocations from 181MB to 48MB. nyancat took 22% less time and logo 34% less (AOT, Windows 11, median of 5). The SVGs of every sample checked were byte-identical. A cast whose canvas is the whole terminal made no copies, and its time stayed within the noise.
- **A record struct is never the same reference** (2026-11-26). The first version reused a copy only when its theme was the same object. The theme is a record struct, so `ReferenceEquals` compared two boxes and was always false, and every frame still allocated a copy. A test now checks that the second frame gets the first frame's copy.
- **The absolute form was encoded again** (2026-11-26). A row is encoded row-local first, and that pass measures the absolute form. When the absolute form was kept, the row was encoded a second time, and a scrolled row checked against an absolute layer a third time, each resolving every cell's colors and writing every glyph again. The row-local pass now notes where each element takes its `y`, and the absolute forms are copies with the `y` put in, with only the rects drawn again. nyancat, where most rows stay absolute and many are scrolled, went from 87ms to 68ms. Other samples keep most rows row-local and changed less. The class names stay as they were, because a name is given on first use, in the row-local pass.
- **The fit pass hashed every screen** (2026-11-26). Finding how far fit moves the edges looked at each screen after hashing it to skip one seen before. Looking at the screen costs less than the hash, and a screen seen again gives the same edges, so the hash is gone. With the encoding change above, matrix went from 271ms to 250ms as SVG and from 985ms to 895ms as GIF.
- **Each 256-color code made its color text again** (2026-11-27). `38;5;n` and `48;5;n` made a new `#rrggbb` string every time. Colors 16-255 are the same in every theme, so each one's text is now made once, and 0-15 still come from the theme. Replaying nyancat's cast, which sets a 256 color in most of its sequences, allocated 132KB instead of 600KB and took 13.6ms instead of 14.2ms (in process, median of 7).
- **Hidden layers at opacity 0 still cost paint time.** scenario_format and interactive-pty played at 46–64 fps, with bursts of frames near 100ms whenever typing changed a layer (headless Edge, `<img>`, 120Hz). SVGs from before #54 did the same or worse. Switching `visibility` instead removed every long frame. With keyframes shared by window length, main-thread time also fell: basic from 106 to 56 ms/s, scenario_format from 218 to 108, interactive-pty from 189 to 144, pty from 207 to 185. Firefox and Safari are not checked.
- **A delay is exact, a percentage of the loop is not.** An end offset rounded to 1ms of the loop could hide a layer up to 0.5ms before its replacement shows, which a frame can land in. Offsets that resolve 1µs and round toward overlap kept every sample and matrix 200×60 at no gap and at most 1.3µs of overlap, with show and hide times within 0.5ms of the old ones.
- **The in-box ConPTY re-encodes soft fonts.** matrix writes its font as ` @` and designates it into G0. Through the in-box ConPTY of Windows 11 (build 26200), the same font arrived renamed to `@`, designated into G1, with every run of its codes between SO and SI, and the host answered DA1 itself. Through the out-of-band ConPTY 1.25, the bytes arrived as written, as on Unix. Handling designations and shifts in general covers both.
- **`ESC ( SP @` left an `@` on screen.** A designation was read as exactly one byte after `(`, so a set name with an intermediate printed its final byte.
- **Rows with no text can show seams outside `<img>`.** Row-local layers move to fractional baselines, 27.2px at 16px.
  - A layer with no `<text>`, such as a row of soft font glyphs or block elements on a black background, showed a faint line between rows when the SVG was opened directly or inlined in HTML in Edge. Through `<img>` the same file showed none.
  - Rounding the row translates removed the lines in the inlined test. It would also move every text baseline by up to half a pixel, so it is not done.
- **Soft font SVGs are larger.** A 60×16, 3s matrix recording was 420KB with the soft font, against 273KB with `--mode kana`. A glyph costs a `<use>` of about 30 bytes, where the glyph-list form spends one character and an `x`. The one-cell glyphs also give matrix twice as many columns.
- **matrix 200×60 is past what a browser can play.** It plays at 1–2 frames per second in headless Edge, with or without GPU. Shrinking it matters for file-size limits, not for playback.
- **Widths came from a hand-made list** (2026-12-03). The list gave one cell to 185 emoji that are emoji by default, such as ⚡, ✨, ⌚, and ⭐, and to some scripts, such as Tangut. It gave two cells to about 340 characters that Unicode makes narrow, such as 🌡, 🖥, ☑, and the Yijing hexagrams. A program puts the text after a character where its own count says, so each difference moved that text by a cell. Windows 11's ConPTY padded `a🌡🌡🌡` to column 8 with `CSI 3 C`, which scenetake put at column 11, and sent `a⚡⚡⚡Z` with Z at column 8, which scenetake put at column 5. The table is now Unicode 15.1's East_Asian_Width, the one ConPTY and glibc follow, and all 25 sample casts render as before. It added 1KB to the AOT binary.
- **ConPTY counts a selector after a wide character as a cell.** After ⚡ (two cells), Windows 11's ConPTY (build 26200) counted U+FE0F or U+FE0E as a third cell, and the keycap mark U+20E3 as one more. Its own screen then lost the third of `⚡️⚡️⚡️` under a Z written at column 8. scenetake draws what ConPTY sends, and a selector after a narrow character still makes it two cells, which agrees with ConPTY.
