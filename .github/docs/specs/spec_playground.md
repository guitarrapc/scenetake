# Playground Specification

Status: **Implemented**

## Motivation

A playground on GitHub Pages lets a reader edit a sample scenario and see the cast and SVG change at once, with no install. Readers are CLI and library authors. They want to know what scenetake can show, and whether it fits a README, X, Zenn, or Reddit.

A browser cannot start processes. Made-up output would make the playground a simulator, which scenetake's README contrasts itself with. So it replays the output that real commands printed at recording, and says so where a command has no recorded output.

## Scope

### In scope

- **Scenario tab.** Edit a sample scenario, or open your own with its outputs file. The playground composes the cast from the recorded outputs, then renders the SVG from that cast. Edits to these keys take effect: prompt, typing, `name` comments, `run-highlight`, `highlight`, `stderr-color`, output timing keys, `render`, `title`, and terminal size.
- **Cast tab.** Convert a local `.cast` file (v2 or v3) to SVG, as `scenetake svg` does.
- Render options that match the CLI flags, downloads of `.yaml`, `.cast`, and `.svg`, and a share URL.
- Static hosting at `https://guitarrapc.github.io/scenetake/`.

### Out of scope

- Running commands, including `pre` and `post`.
- mp4, PNG, and GIF output: they need ffmpeg or system fonts ([spec_mp4.md](spec_mp4.md), [spec_gif.md](spec_gif.md), [spec_png.md](spec_png.md)). The page gives the command for each place to share instead ([UI](#ui)).
- `--strict` and `init`.

## Architecture

The playground is a .NET WebAssembly build of the same source that the CLI compiles, without the parts that start processes.

| Part | In the playground |
|---|---|
| Scenario parsing and warnings, styles, highlights | Same code as the CLI |
| Composition of typing, comments, and output, cast writing, OSC filter | Same code as the CLI |
| Cast reading, VT emulator, SVG renderer | Same code as the CLI |
| Command execution (pipe, PTY, interactive), `pre`, `post`, shell resolution | Replaced by a replay of the outputs file |
| mp4 rasterizer and ffmpeg | Not included |

- **Why shared source.** A JavaScript copy would drift from the CLI. The playground is only worth showing if it renders what the CLI writes. The CLI passes a step runner to the shared recording loop, and the playground passes the replay.
- **Web Worker.** A synchronous WASM call blocks its thread, so the .NET runtime runs in a Web Worker and typing never waits for a render.
- **Privacy.** YAML and cast files are processed in WASM and never leave the browser.
- **Not chosen: Blazor WebAssembly.** `Microsoft.NET.Sdk.WebAssembly` gives a trimmed AOT transfer size of 1–5 MB, against 5–15 MB with Blazor.

## Outputs File

`samples/<name>.outputs.json` holds what each step's command printed during the run that wrote `samples/<name>.cast`.

### Producing

- `--save-outputs FILE`, or `SCENETAKE_OUTPUTS`, makes the scenario path write the file from the same run as the cast, and only when the cast is written. `samples/regenerate.cs` sets the variable for every sample. It reads only `samples/*.yaml`, so it never runs the showcase samples. The CLI's `--replay` reads the same file ([spec_cli.md](spec_cli.md) → Replay).
- **Why the same run.** `curl` headers and `git log` dates change between runs, so files from two runs would not reproduce the committed sample.
- **Samples recorded by hand.** Samples that need a person, Docker, or a clean tree get an outputs file only when someone records them again with the variable set. Until then the playground does not list them.
- **Showcase samples.** `samples/showcase/record.sh` records them on Linux in a container (`samples/showcase/Dockerfile`) with tools at known versions and fixed git commit dates. The container mounts `samples/` read-only, so a showcase scenario can name a file there. The publish puts both sample folders into one and fails when two samples share a name.
- **Masking.** The CLI hides secrets before it writes the file ([spec_scenario.md](spec_scenario.md) → Masking secrets): output is stored as the cast shows it, with `*` for each hidden character. The replay masks again with the scenario's rules, which hides what an edited YAML adds. Only the CLI can hide secret environment variables and personal details ([spec_scenario.md](spec_scenario.md#masking-personal-details) → Masking personal details). The browser has no environment or machine to read.

### Contents

| Field | Holds |
|---|---|
| `version` | Format version, `1` |
| `scenetake` | The scenetake version that recorded the file |
| `os` | `windows`, `linux`, or `macos` |
| `shell` | The resolved shell's file name, as in the cast's `env.SHELL` ([spec_cast.md](spec_cast.md) → Header) |
| `width`, `height` | The terminal size of the recording |
| `endFolder` | Only when the prompt shows `{dir}`: the folder the last step left, masked. Kept without `end-prompt` too ([spec_scenario.md](spec_scenario.md) → Prompt) |
| `endPrompt` | Only with `shell-prompt: true` once the scenario set a prompt: the shell's prompt after the last step, masked ([spec_scenario.md](spec_scenario.md) → Shell prompt) |
| `maskedTitles` | Titles that masking changed. A replay applies the redaction again when the visible text and the hidden widths still match |
| `steps` | One entry for each step that ran, in order |

Each step entry:

| Field | Holds |
|---|---|
| `run` | The command text as typed, not masked. The replay finds steps by it |
| `maskedRun` | Only when masking changed `run`: the masked text. A replay types it, and it names the step in the cast's `st:steps` tag, because a replay may not know the secret ([spec_scenario.md](spec_scenario.md#recording-again) → Recording again) |
| `kind` | `pipe`, `pty`, or `interactive` |
| `exitCode` | The command's exit code |
| `folder` | Only when the prompt shows `{dir}`: the folder name its prompt showed, masked. Without it, the prompt shows `~` |
| `prompt` | Only with `shell-prompt: true` once the scenario set a prompt: the prompt the shell drew before the step, masked. Without it, `settings.prompt` is drawn |
| `cursor` | Non-interactive PTY steps on Windows only: the start cursor reported to ConPTY, as `row` and `column` ([spec_pty.md](spec_pty.md)) |
| `chunks` | Output in arrival order (below) |
| `keyTicks` | PTY steps with `keys` only: the send time of each key used for screen comparison, in ticks since the command started. Nonnegative 64-bit integers, chronological, ties allowed, empty when no such key went out. Older files can omit it. The replay writes `st:steps` from them |
| `end` | Interactive steps only: where the output ends, in seconds since the command started |

| Kind | Chunk fields | Holds |
|---|---|---|
| `pipe` | `ticks`, and `out` or `err` | Time since the command started in 100 ns ticks, and the decoded stdout or stderr text |
| `pty` | `ticks`, `data` | Time in ticks, and the bytes (base64) after the leading terminal setup is removed ([spec_pty.md](spec_pty.md) → Recording behavior) |
| `interactive` | `time`, `data` | The output as timed in the cast, in seconds since the command started, and its bytes (base64) |

- **Exact times.** Times are not rounded, so a replay computes the run's event times.
- **PTY output after the setup filter.** The file never holds the shell or ConPTY setup, which can carry the shell's path as a title. Timing keys such as `execution-duration` still apply in a replay, because they act after that filter.
- **Nothing that the cast leaves out.** In OSC sequences that the cast leaves out ([spec_cast.md](spec_cast.md) → Sequences left out), each character of the text becomes `x`. The introducer, number, and terminator stay. **Why not remove it:** the cast's filter drops an event that it empties but keeps one that was already empty. Same-length text makes the filter drop the same events in a replay as in the run.
- **No typed keys.** An interactive step stores its timed output, not the input log, which on Windows holds keys typed at a password prompt ([spec_pty.md](spec_pty.md) → Interactive PTY).
- Output of `pre` and `post` is not stored, because it is never recorded.

## Replay

The playground composes a cast as the scenario path does, except that each step takes its output from the outputs file.

### Matching steps to recorded outputs

- A step matches a recorded step with the same `run` text and kind: `interactive` with `interactive: true`, `pty` with only `pty: true`, else `pipe`. Edits to other keys never lose a match.
- The n-th step with a text and kind takes the n-th recorded one. Extra steps take the last recorded one. **Why:** commands carry state (`git status` before and after `git commit` differ), and a reader can still duplicate a step.
- `show: none` and `background: true` steps are not recorded. The replay skips them: no output, no time, no step note. A `show: output` step matches as any other. `clear: true` and `card` steps need no recording: the replay writes them as the CLI does ([spec_scenario.md](spec_scenario.md) → `steps`).
- Shell state across steps ([spec_scenario.md](spec_scenario.md) → Shell state across steps) is already in the recorded output.

### Steps without recorded output

A step that matches nothing is typed as usual, followed by one faint line, `# no recorded output in the playground`, with exit code `0`. A note under the preview names the step. **Why:** without the line, a downloaded cast or SVG would show the command as if it printed nothing. The line has 38 characters, so it does not wrap in 40 columns.

### Output recorded under other conditions

PTY output is drawn for the terminal it ran in. The step still replays, with a note, when the scenario's `width` or `height` differs from the recording, or when a Windows recording's start cursor differs from `cursor`. Pipe output replays at any size without a note.

### Keys that have no effect

The UI lists these as not applied, except the two marked "not listed".

| Key | Why |
|---|---|
| `shell` naming another shell than the recording's | The output and `env.SHELL` come from the recording's shell |
| `cwd`, `pre`, `post` | No command runs |
| Timing and typing keys of an interactive step (not listed) | Its output is stored already timed |
| `keys`, `timeout` (not listed) | Nothing runs to type into, wait for, or stop. `type` still draws its typing delays, and `wait` draws none |
| `keep-output`, `rerun: false` | There is no earlier cast, so each step shows its recorded output. The cast's `st:steps` tag is the CLI's ([spec_scenario.md](spec_scenario.md#recording-again) → Recording again) |
| `outputs` | The page shows one SVG with its own render options ([spec_cli.md](spec_cli.md) → Outputs list) |

### Exit codes, warnings, and errors

- A recorded non-zero exit code warns as in the CLI, unless the step sets `continue-on-error: true` ([spec_scenario.md](spec_scenario.md) → Step exit codes).
- Warnings that the CLI writes to stderr go to the warnings list.
- An error that stops the CLI before any command runs also stops the render. Examples: YAML syntax, terminal size, a render option, or a crop that leaves nothing. The preview keeps the last good result.

## Equivalence with the CLI

- For each sample, a replay of `<name>.outputs.json` with the unmodified `<name>.yaml` gives the committed `<name>.cast` and `<name>.svg` byte for byte.
- Typing uses a random sequence seeded by the step, and the timestamp is fixed ([spec_scenario.md](spec_scenario.md) → Determinism). An edit therefore changes the typing the same way in both. The SVG comes from the cast text as written.
- **Why.** This proves that the playground shows scenetake and not an approximation. It also catches an outputs file that a YAML edit made stale.
- **Tests** check this for every sample with an outputs file. They also check a fixture that the CLI records, whose outputs file must hold no OSC text.
- The replay test has only the project's `PlaygroundImage` items, as the page does. A sample that names an image the playground does not publish therefore fails.

## UI

### Render options

A panel under the active tab's preview sets these. Values and errors are the CLI's. `--speed` and `--length` together are an error, as on the CLI, and either one replaces the other from the YAML or the cast ([spec_svg.md](spec_svg.md#length) → Length). Crop is not offered.

| Control | Values |
|---|---|
| `--theme` | from YAML, or a color theme, grouped by dark and light background ([spec_scenario.md](spec_scenario.md#color-themes) → Color themes) |
| `--window` | from YAML, `none`, `macos`, or `windows` |
| `--fit` | from YAML, `none`, `height`, `width`, or `both` |
| `--font-size`, `--font-family`, `--window-title`, `--margin`, `--padding` | A number or text, empty for from YAML |
| `--max-fps` | A number. Neither the YAML nor the cast sets it, so empty is the default, 0 |
| `--background` | Text, with preset swatches: none, Midnight, Ocean, Azure, Sky, Mint, Grape, Sunset, Graphite. One swatch per loaded image, and **Image…** |
| `--opacity`, `--blur` | Numbers. They act only on a background, so they sit after it |
| `--loop` | from YAML, yes, or no |
| `--end-hold`, `--fade-out`, `--speed`, `--length` | Numbers, empty for from YAML |

- An empty control keeps the value that the scenario or the cast sets. It says "from YAML" on the Scenario tab and "from cast" on the Cast tab. On the Scenario tab values go into the cast header, as on the scenario path. On the Cast tab a value overrides the cast header, as with the `svg` command.
- One panel serves both tabs and moves with the tab. Selecting a tab renders it again only when its result is out of date.
- Below 960 px the panel comes after the editor and starts closed, unless a share URL sets an option. **Why:** the options are second to the demo and the YAML.
- **Background format.** A line under the swatches gives the format and the quoted YAML form, because a bare `#` in YAML starts a comment.
- **Background images.** A background finds an image by its file name, so a CLI scenario's `../background.webp` works unchanged. The sample images (`images` in `samples/index.json`) load before the first render, because the default sample or a shared YAML can name one. **Image…** adds a `.png`, `.jpg`, `.gif`, or `.webp` of at most 8 MB. An image stays in the browser tab. A share link that names an image the reader has not loaded is an error that names the loaded images.

### Scenario tab

| Feature | Behavior |
|---|---|
| Sample selector | Samples in `samples/` or `samples/showcase/` with both a `.yaml` and an `.outputs.json` file, each with a short note. `welcome` first, then name order. Reset loads the sample's YAML again |
| Your own files | **Open files…**, or a drop on the editor, opens the reader's YAML and outputs file, told apart by extension or a leading `{`. The selector then shows `your file — <name>.outputs.json`, and Reset loads the opened YAML again. An outputs file alone replays into the editor's YAML. A YAML alone replays the loaded sample's recording, and a note tells the reader to open its outputs file. A file that is not an outputs file is an error. Choosing a sample drops the files. Files are never uploaded. **Why:** the reader tunes the look of their own demo after one run of the commands |
| First screen | `samples/showcase/welcome.yaml`: the scenetake logo and a colored `git log --graph`, in a macOS window on `background.webp` |
| YAML editor | CodeMirror 5 in YAML mode, or a plain text area when the CDN is blocked |
| Live render | 500 ms after the last edit, at once after a paste. A result older than the newest edit is dropped |
| Preview | An `<img>`, as GitHub shows an SVG. Fits the width, but terminal text stays at least 13 px below 600 px and 8 px wider, then scrolls sideways. **Why:** 13 px matches the editor beside it, and no web standard sets a minimum. The status line gives the render time, the sizes, and the play length as `svg` reports it |
| Step notes | Only for steps with no recording, or with another terminal size or cursor position |
| Recording info | The scenetake version, shell, OS, and terminal size of the outputs file |
| Messages | The error, the warnings, and the keys not applied |
| Downloads | `.yaml`, `.cast`, and `.svg` |

### Cast tab

| Feature | Behavior |
|---|---|
| Input | A file picker, a drop, or pasted text, v2 or v3, or a committed sample cast. Keyboard-recorded samples such as `interactive-pty` are only here. With no input, the current sample's cast |
| Output | The SVG preview with **Actual size** and **Full screen**, the warnings, and a `.svg` download |

### Both tabs

| Control | Behavior |
|---|---|
| Header and footer | Follow the [seiton playground](https://guitarrapc.github.io/seiton/)'s. **Why:** the same author, so the same frame. The footer's theme switch cycles system, light, and dark |
| **Copy link** | Copies a share URL |
| **Replay** | Restarts the animation |
| **Actual size** | Shows the SVG at its own width, and the preview scrolls sideways |
| **Full screen** | Opens with the button or a tap on the preview, and closes with a tap, Esc, or Back. Fills the screen with no margin. On an upright phone (portrait, below 600 px) the demo turns a quarter turn clockwise. A phone held sideways is not turned. Below 600 px it replaces **Actual size** |
| Layout below 960 px | One column: preview, editor, notes and warnings, options. **Why:** a reader from a shared link is often on a phone and must see the demo and YAML first |

### Where to share

The page tells how to install scenetake, and which output fits each place:

| Where | What it takes | Command on the page |
|---|---|---|
| GitHub README | Animated SVG | `scenetake --format svg` |
| X, Reddit | mp4 or GIF, not SVG | `scenetake --format mp4`, for X `scenetake mp4 --max-size 1280x1024`, or `scenetake gif` |
| Zenn | PNG, JPEG, GIF, or WebP up to 3 MB, not SVG | `scenetake png scenario.cast` with `--at` for an earlier screen, or `scenetake gif scenario.cast` with a smaller `--font-size` over 3 MB |

Not chosen: agg for GIFs. scenetake makes the GIF itself, so a reader needs one tool.

## Site Layout

| Path | Holds |
|---|---|
| `index.html`, `main.js`, `share.js`, `style.css` | The page |
| `favicon.svg`, `ogp.png` | The icon, and the link preview image |
| `worker.js` | The Web Worker that runs the .NET runtime |
| `_framework/` | The .NET runtime and assemblies |
| `samples/index.json` | `{"scenarios": [...], "casts": [...], "images": [...]}`: samples with an outputs file, sample casts, and background images. Written at publish |
| `samples/<name>.yaml`, `.outputs.json`, `.cast` | Copied from `samples/` and `samples/showcase/` at publish |
| `samples/<image>` | The playground project's `PlaygroundImage` items, listed one by one because `samples/` also holds GIFs |

**Link preview.** `ogp.png` is the page at 1200 × 670, dark theme, `welcome` with its YAML. `src/Scenetake.Playground/take-ogp.mjs` takes it with Playwright. It pauses every SVG animation at one moment (14 s by default) and hides the status line, so every run gives the same image. The meta tags give `summary_large_image`, the image's size, and alt text. The image URL is absolute and has `?v=`, raised when the image changes, because sites cache by URL.

## Interop API

`worker.js` calls these exports. Results are JSON strings. The last cast and SVG come as UTF-8 bytes, so a large SVG is never escaped into JSON.

| Function | Parameters | Returns |
|---|---|---|
| `LoadOutputs` | `(outputsJson)` | The file's `scenetake`, `os`, `shell`, `width`, `height`, and step count, or `error`. Later renders replay this file |
| `RenderScenario` | `(yaml, optionsJson)` | `steps` (`index`, `run`, `kind`, `recorded`, `notices`), `warnings`, `notApplied`, `castBytes`, `svgBytes`, or `error` |
| `RenderCast` | `(castText, optionsJson)` | `warnings`, `svgBytes`, or `error` |
| `SetImage` | `(name, bytes)` | `{}`, or `error` for a name with a folder or without an image extension, an empty image, or one over 8 MB. The same name replaces an image |
| `TakeCast`, `TakeSvg` | none | The last render's cast or SVG as UTF-8 bytes |
| `GetProductVersion` | none | The version string, or `unknown` |

- **No export throws.** An exception that crosses the WASM boundary stops the runtime for the page's life, so errors are values. If the runtime stops anyway, the page asks for a reload.
- The options JSON keys match the CLI flags. A number can also come as a numeric string. A number in the wrong form, such as a fraction for a whole number, is the CLI's error for that flag. Ranges are the CLI's ([spec_cli.md](spec_cli.md) → Options).

| Key | Type | CLI flag |
|---|---|---|
| `theme`, `window`, `fontFamily`, `windowTitle`, `background`, `fit` | string | `--theme`, `--window`, `--font-family`, `--window-title`, `--background`, `--fit` |
| `fontSize`, `maxFps`, `margin`, `padding`, `blur` | whole number | `--font-size`, `--max-fps`, `--margin`, `--padding`, `--blur` |
| `opacity`, `endHold`, `fadeOut`, `speed`, `length` | number | `--opacity`, `--end-hold`, `--fade-out`, `--speed`, `--length` |
| `loop` | boolean, or `"true"` / `"false"` | `--loop` / `--no-loop` |

## Share URL

- The URL hash holds JSON with `v` (`1`), `s` (the sample whose outputs it replays), `y` (the YAML), `t` (`cast` when the Cast tab is active), and `o` (the set render options). It is deflated with zlib (`CompressionStream('deflate')`) and base64url-encoded.
- Only the sample's name goes in the URL, not its outputs file. An unknown sample falls back to the default.
- A hash over 16384 characters is not written. The page suggests downloading the YAML.
- Cast tab input, the reader's own outputs file, and images are not shared, because they can be large or private. With an own outputs file, Copy link copies nothing and says to share the `.yaml` with the `.outputs.json`.

## Deployment

- `.github/workflows/playground.yaml`: a `v*` tag push, or `workflow_dispatch` for a tag, runs the replay tests, then publishes and deploys that tag's version and samples.
- `.github/workflows/build.yaml` builds the playground without AOT on every push and pull request, so a WASM-only break fails before release.
- Pages needs `.nojekyll` for `_framework/`, and has no import map rewriting, so the build emits fingerprinted and plain asset names. The Pages source must be **GitHub Actions**.
- The build is trimmed and AOT-compiled, with invariant globalization.
