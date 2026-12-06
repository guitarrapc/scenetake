# CLI Specification

Status: **Implemented**

## Motivation

scenetake records scenarios, converts casts to SVG, mp4, PNG, or GIF, and creates starter YAML files. This document defines the CLI behavior that the feature specifications share.

## Commands

| Command | Purpose |
|---|---|
| `scenetake [options] <scenario.yaml> [output]` | Run a scenario. Write `.cast`, plus the `--format` file |
| `scenetake [options] <scenario.yaml>... \| <folder/*.yaml>` | Record several scenarios. See Several scenarios |
| `scenetake svg [options] <input.cast> [output]` | Convert a cast to SVG |
| `scenetake mp4 [options] <input.cast> [output]` | Convert a cast to mp4 (needs ffmpeg, [spec_mp4.md](spec_mp4.md)) |
| `scenetake png [options] <input.cast> [output]` | Draw one screen of a cast as a PNG ([spec_png.md](spec_png.md)) |
| `scenetake gif [options] <input.cast> [output]` | Convert a cast to an animated GIF (needs ffmpeg, [spec_gif.md](spec_gif.md)) |
| `scenetake capture [options] -- <command>` | Record one command without a scenario file. See Capture |
| `scenetake init [--shell bash\|pwsh\|powershell] [scenario.yaml]` | Create a commented starter scenario |
| `scenetake --help`, `-h` | Print every command and option, with range and default |
| `scenetake --version` | Print version |

```bash
scenetake [--verbose] [--strict] [--format cast|svg|mp4|png|gif] [--save-keys FILE] [--save-outputs FILE] [--replay FILE] [--at TIME] [--font-size N] [--font-family FAMILIES] [--theme NAME] [--window none|macos|windows] [--max-fps N] [--fps N] [--crf N] [--max-size WxH] [--size WxH|W:H] [--font-file PATH] <scenario.yaml> [output]
scenetake [options] <scenario.yaml> <scenario.yaml>... | <folder/*.yaml>
scenetake svg [--at TIME] [--font-size N] [--font-family FAMILIES] [--theme NAME] [--window none|macos|windows] [--max-fps N] <input.cast> [output]
scenetake mp4 [--font-size N] [--font-family FAMILIES] [--font-file PATH] [--theme NAME] [--window none|macos|windows] [--fps N] [--crf N] [--max-size WxH] [--size WxH|W:H] <input.cast> [output]
scenetake png [--at TIME] [--font-size N] [--font-family FAMILIES] [--size WxH|W:H] [--font-file PATH] [--theme NAME] [--window none|macos|windows] <input.cast> [output]
scenetake gif [--fps N] [--max-size WxH] [--size WxH|W:H] [--no-loop] [--font-size N] [--font-family FAMILIES] [--font-file PATH] [--theme NAME] [--window none|macos|windows] <input.cast> [output]
scenetake capture [options] -- <command>
scenetake init [--shell bash|pwsh|powershell] [scenario.yaml]
```

The other style options in Options apply too. Capture options are in Capture.

**Help.** `--help` writes to stdout and exits `0`, per command. It says whether an option overrides YAML `render` or cast metadata (conversion `--theme` replaces cast colors). After an error, stderr shows short usage. ASCII only. A test checks that help covers every option each parser accepts.

## Parsing

- Options come in any order before the positional arguments.
- An unknown option is an error, so a typo does not become a path-not-found error.
- A value is `--name=value` or `--name value`. A next argument that starts with `--` is not a value: `--font-file --fps 30` is a missing-value error.
- An option that takes a value, `--loop` / `--no-loop`, and capture's `--pipe` and `--interactive` may appear once. A second one is an error. `--size` is one option in both forms. `--verbose`, `--strict`, and `--rerun` may repeat.
- `--format` takes one format, because format options differ (`--at` for a still, `--fps` for a video). A second one is an error that points to `outputs` or the conversion commands.
- An option for another output format is an error that names the format it needs, or why it has no effect.
- Range errors use plain ASCII, for every console code page.

| Option | Valid output | Other rules |
|---|---|---|
| `--fps`, `--max-size` | mp4, GIF | GIF `--fps` above 50 is an error: a GIF counts delays in hundredths of a second |
| `--size` | mp4, GIF, PNG | `WxH` needs even sides for mp4 and GIF (yuv420p), and is an error with `--max-size`. `W:H` takes `--max-size` |
| `--crf` | mp4 | |
| `--font-file` | mp4, PNG, GIF | |
| `--max-fps` | animated SVG | Error with `--at` |
| `--at` | SVG, PNG | |
| `--loop`, `--no-loop` | SVG, GIF | `mp4` rejects them: the player decides whether an mp4 plays again |
| `--loop`, `--no-loop`, `--end-hold`, `--fade-out`, `--speed`, `--length` | not PNG | Error on `svg --at`: a still does not play. The scenario path stores them in the cast, so they stay allowed there |

`svg` reports mp4 and GIF options as unknown. An unknown `--at` id is an error before anything runs. On a cast, the error lists the ids.

## Options

`S` is the scenario path, and "all four" is `svg`, `mp4`, `png`, and `gif`. Format limits are in Parsing. Details are in [spec_svg.md](spec_svg.md), [spec_mp4.md](spec_mp4.md), and [spec_scenario.md](spec_scenario.md).

| Option | Where | Behavior |
|---|---|---|
| `--verbose` | S | Show successful `pre`/`post` labels, phase markers, and a fatal exception's type and stack ([spec_pre_post.md](spec_pre_post.md)) |
| `--strict` | S | For CI. Stop at the first failure that Exit Codes lists for `--strict`. Skip later steps, keep old outputs, write only `--save-keys`, run `post`. The four subcommands report it as unknown |
| `--save-keys FILE` | S | Write keys typed in `interactive: true` steps as `keys` entries, also when the run stops later. No interactive step: error before `pre`. Saves a typed password on Windows ([spec_pty.md](spec_pty.md)) |
| `--save-outputs FILE` | S | Write the outputs file (JSON, masked as the cast) when the cast is written. See Replay |
| `--replay FILE` | S | Compose the cast from an outputs file. See Replay |
| `--rerun` | S | Also run `rerun: false` steps ([spec_scenario.md](spec_scenario.md) → Recording again). Error with `--replay` |
| `--format cast\|svg\|mp4\|png\|gif` | S | Default `cast`. Another value also writes that file |
| `--at TIME` | S, `svg`, `png` | Seconds (`0` or more), `end`, or a step `id` (screen after that step, no cursor). Past the end: final screen, warning. Before the first output: empty. Makes a still SVG. PNG default: final screen. Not stored in the cast |
| `--font-size N` | S, all four | `1`–`128`, default `16` |
| `--font-family FAMILIES` | S, all four | CSS `font-family`, `1`–`16` families, max `256` characters |
| `--theme NAME` | S, all four | Default `dark`. Unknown name: error with the names. On S, YAML `fg`/`bg`/`palette` still merge, the cast stores hex |
| `--window none\|macos\|windows` | S, all four | Default `none` |
| `--window-title TEXT` | S, all four | Title bar text, `""` for none. On a cast: overrides `st:window-title`, then `title` |
| `--background VALUE` | S, all four | A color, 2–4 gradient colors, or a `.png`/`.jpg`/`.gif`/`.webp` file from the current folder (an `outputs` entry: the scenario's folder). The cast stores no image, so an image with cast-only output is an error |
| `--margin N` | S, all four | `0`–`200` px. Default 8, 12 with a window, 32 with a background. mp4: only with a background |
| `--padding N` | S, all four | `0`–`100` px. Default from the font size |
| `--opacity N` | S, all four | `0`–`1`, default `1`. Below 1 without a background: warning, stays opaque |
| `--blur N` | S, all four | `0`–`50` px, default `0`. Without opacity below 1: warning, no blur |
| `--no-loop`, `--loop` | S, `svg`, `gif` | Play once and stop on the final screen, or loop also when `render.loop` or `st:loop` is false. One of them, once |
| `--end-hold N` | S, `svg`, `mp4`, `gif` | `0`–`60` s on the final screen. Default: the pause before the last output, as agg `--last-frame-duration 0` |
| `--fit none\|height\|width\|both` | S, all four | Cut empty rows or columns after the content and cursor. Default `height`. The cast keeps its size |
| `--crop-top/bottom/left/right N` | S, all four | `0`–`511` cells, before `--fit`. Nothing left: error before running or rendering |
| `--fade-out N` | S, `svg`, `mp4`, `gif` | `0`–`10` s after the end hold, default `0`. An SVG or GIF that does not loop: no fade, warning |
| `--speed N` | S, `svg`, `mp4`, `gif` | `0.25`–`4`, `1.5x` accepted, default `1`. Stored as `st:speed` |
| `--length N` | S, `svg`, `mp4`, `gif` | At most `1`–`600` s, `15s` accepted. Stored as `st:length`. Error with `--speed` or `svg --at`. On a subcommand, it and `--speed` replace each other. Cannot fit: warning |
| `--max-fps N` | S, `svg` | SVG frame cap `1`–`120`. `0` (default) is off |
| `--fps N` | S, `mp4`, `gif` | mp4 `1`–`60`, default `30`. GIF `1`–`50`, default `20`. A speed above 1 raises the default by that factor, rounded up, to at most 60 and 50 |
| `--crf N` | S, `mp4` | `1`–`51`, default `23`, higher is smaller. No `0`: lossless x264 is High 4:4:4, which X and many players reject |
| `--max-size WxH` | S, `mp4`, `gif` | Scale down to fit (sides `16`–`16384`), never up. `1280x1024` fits X. A scaled GIF blurs and can grow |
| `--size WxH` | S, `mp4`, `gif`, `png` | Exact size (sides `16`–`16384`): draw as large as fits, pad, scale down if larger. Columns and rows do not change. Without it, mp4 beyond 3:1 or 1:3 is padded to that |
| `--size W:H` | S, `mp4`, `gif`, `png` | Pad to that shape (sides `1`–`16384`) at the terminal's own size. Unquoted `size: 16:9` in YAML is text |
| `--font-file PATH` | S, `mp4`, `png`, `gif` | TTF, OTF, or TTC, before the `font-family` lookup |

On S, a style option overrides its `render` key and goes into the cast header. On a subcommand it is render-only: CLI > cast header > default ([spec_cast.md](spec_cast.md)). On mp4, `--window` has no SVG margin or shadow ([spec_mp4.md](spec_mp4.md) → Window chrome).

| Environment variable | Behavior |
|---|---|
| `SCENETAKE_FFMPEG` | ffmpeg binary, else `ffmpeg` on `PATH`. mp4 needs libx264, GIF any build, PNG none unless it has a background image |
| `SCENETAKE_OUTPUTS` | For maintainers, not in `--help`. S also writes the outputs file there, relative to the current folder. A failed write is an error, `post` runs. `--save-outputs` wins |

## Output Paths

### Output name

The extension of `[output]` or capture's `-o` selects the format. Case does not matter, and the file gets it in lower case.

| Name | Scenario path and `capture` | Subcommands |
|---|---|---|
| `out` | Stem | Stem |
| `out.svg`, `.mp4`, `.png`, `.gif` | Stem and format, as `--format`: its options and checks apply, `outputs` is not written. Another `--format`: error | Own format, else error |
| `out.cast` | Stem, with any format and with `outputs` | Error |
| `.webm`, `.webp`, `.apng`, `.avif`, `.jpg`, `.jpeg`, `.mov`, `.mkv` | Error | Error |
| Other, such as `release-1.5` | Part of the name: `release-1.5.cast` | Same |

Why: converters take the format from the name. The `outputs` list gives way, because it would miss the file that the name asks for. `.webm` and the like are errors, because as part of the name `-o demo.webm` would write `demo.webm.svg`.

| Path | Default | With `[output]` |
|---|---|---|
| Scenario path | Scenario path without extension | Its stem |
| `outputs` entry | `<stem>.<format>` | `file`, relative to the stem's folder |
| Subcommand | Next to the input, `<stem>.<ext>` | Its stem and folder |

**Checks.** An output that is a directory or the input file is an error before commands run (before `pre`). Otherwise `scenetake mp4 clip.mp4` overwrites its input, and a failed render deletes it. Comparison ignores case on every OS.

| Platform | Same-file checks and limits |
|---|---|
| Windows | Volume serial and file index, also while another process holds the file. Detects symbolic links, junctions, hard links, mapped and subst drives, device and UNC paths (`\\?\`, `\??\`) |
| Windows serial `0`, such as WSL shares | Final paths of opened files. `wsl$` = `wsl.localhost`. Same index in one folder is a hard link when both report several links. Not across folders |
| Unix | Follow symbolic links, also inside targets, and apply `..` after the links before it. Hard links not detected |

Constraints: resolve a Unix link target fully (macOS `/var` is `/private/var`), with one limit of 40 links for the whole path. On Windows, open with no access rights, so denied read sharing does not break the check. WSL indices are Linux inodes, so two Linux file systems can match. Keep a device path's prefix. Let Windows resolve links: a relative junction target resolves against the opened path.

**Output folder.** It must exist for the cast, every rendered output, and the `--save-keys` and `--save-outputs` files. With `pre`, which may create it, all path checks run again after `pre`. A failure stops before recording, and `post` runs. ffmpeg, fonts, and frame size are checked before `pre`, so a long recording does not fail at the end. As a result, `pre` cannot install them.

## Logging

Progress goes to stderr. Paths use `/`, relative to the current directory where possible. On Linux and macOS the shorter form with or without followed links shows, because the system gives the current directory with links followed.

| Line | When |
|---|---|
| `Loading:`, `Written:`, `Done:` | Each run |
| `running:`, `running (show: none):` | Each step |
| `starting (background):`, `ready after N s: "text"`, `stopped (background):` | A background step starts, shows its `wait` text, ends |
| `Note:` after `Using shell:` | The shell carries no or partial state ([spec_scenario.md](spec_scenario.md) → Shell state across steps) |
| `Replaying:` with version, OS, shell, size | A replay, which has no `Using shell:` or `running:` |
| Time per step table | After the cast's `Written:`, not for `capture` ([spec_scenario.md](spec_scenario.md) → Time per step) |
| `Warning: …` / `Error: …` | The run continues / exits non-zero |

`Written:` gives pixel sizes, because the size decides where a demo fits (a README shows about 830 px, a player expects 16:9):

```
Written: basic.cast  (185 events, 18.1s, as SVG 830x504 px, as mp4 820x488)
Written: basic.svg  (830x504 px, 18.1s)
Written: basic.mp4  (820x488, 30fps, 543 frames, 62.7KB, font: Cascadia Mono)
```

The SVG size is its width and height, rounded. The mp4 size is its encoded frame: no margin or shadow, even sides, `--size` or `--max-size` applied. The cast line has the SVG and mp4 sizes only when the cast is the only output, without an mp4 too large to encode. A still names its moment (`still, at 2.5s`, `still, final screen`, `still, at compare (4.56s)`). With `--speed` or `--length` the line gives the length (`3.2s at 2x`, `15.0s, length 15s`). Sizes use decimal units (1MB = 1,000,000 bytes).

- **`pre` / `post`.** Output shows after each command exits (no live streaming in v1). A failure always prints phase, command, and exit code ([spec_pre_post.md](spec_pre_post.md)).
- **Steps.** A non-zero exit warns with code, `name`, and `run`, unless `continue-on-error: true`. Keys that did not play ([spec_pty.md](spec_pty.md#keys-that-did-not-play)) and a failed background command warn too. With `--strict` each is an error with the last output (20 lines, or the screen for keys), escapes removed.
- **Large SVG.** Over 10MB (GitHub's image limit, slow in browsers): a warning, the file kept, exit unchanged. It suggests mp4 (`--format mp4`, or `scenetake mp4 <cast>` from `svg`) or `--max-fps 20` (a lower value when set).
- **Cast read errors.** `invalid JSON at line <n>: <reason>`, without the parser's position inside the line.
- **A scenario given to `svg`, `mp4`, `png`, or `gif`.** `.yaml`/`.yml` input that does not start with `{` is an error before parsing, ffmpeg, or any output change. A cast named `.yaml` converts. Example: `Error: demo.yaml is a scenario, and svg converts a cast file. To record the scenario with an SVG, run: scenetake --format svg demo.yaml`

## Exit Codes

| Outcome | Code |
|---|---|
| Success | `0` |
| Parse / validation error, missing file, cast/SVG/mp4/PNG/GIF write failure, ffmpeg missing or without libx264 | `1` (or command-specific for `pre`/`post`) |
| An output failed to render (the `--format` file or an `outputs` entry) | `1`, after the other outputs and `post` (a failing `post` returns its own code) |
| Failed `pre` or `post` command | That command's exit code |
| `--strict`: a step exited non-zero, its keys did not play, or a background command failed, without `continue-on-error: true` | `1`, nothing written but `--save-keys`, after `post` (a failing `post` returns its own code) |
| `--save-keys` file not written | `1`, after the other outputs |
| Several scenarios, one not recorded (failed, or Ctrl+C) | `1`, after the others |

Without `--strict`, step exit codes do not change the exit code ([spec_scenario.md](spec_scenario.md) → Step exit codes).

## Outputs list

Top-level `outputs` lists files to write besides the cast, one per place a demo goes:

```yaml
outputs:
  - format: svg  # demo.svg, for the README
  - format: svg
    theme: github-light
    file: demo-light.svg  # with the dark one, the CLI prints a <picture>
  - format: gif  # for Zenn, under 3 MB
    font-size: 12
    fps: 10
  - format: mp4  # for X
    max-size: 1280x1024
  - format: png
    file: demo-title.png
    at: 1  # one screen, for a page's preview image
```

| Key | Rule |
|---|---|
| `format` | Required: `svg`, `mp4`, `gif`, or `png`. `cast` is an error |
| `file` | Relative to the stem's folder. Extension optional, another format's is an error, other dots are part of the name. Default `<stem>.<format>`, so two entries of one format need a `file` each |
| Look: `theme`, `window`, `window-title`, `background`, `margin`, `padding`, `opacity`, `blur`, `fit`, `crop-*`, `font-size`, `font-family`, `loop`, `end-hold`, `fade-out`, `speed`, `length` | As the option without `--`. `loop` is `true`/`false`. `theme` replaces the scenario's theme with its `fg`, `bg`, `palette` |
| Format: `at`, `max-fps`, `fps`, `crf`, `max-size`, `size`, `font-file` | As the option. Numeric `at` may be `1E-05`. `font-file` and an image `background` are found from the scenario's folder |
| Other | Unknown-key warning |

- **When.** Without `--format`, the scenario path and `--replay` write every entry. `--format` wins, writes only its file, and prints a `Note:`. The playground does not apply `outputs`.
- **Look.** Each file is drawn from the written cast with the entry's keys on top, as `svg` does.
- **Checks first.** An entry is read as `--format FORMAT` plus its options, so it follows its format's rules, and an error names the entry's keys. Two entries for one file are an error. An output may not overwrite a background image that a render uses, also for `--format` and the `png` and `gif` commands.
- **Writing.** In order. A failed entry deletes its file and says why, and the others are written. The run exits `1`. `Done:` lists the cast and every file.
- **Light and dark.** A dark and a light animated SVG make stderr end with a README `<picture>`, `alt` from `title`.
- **Why YAML.** Each place needs its own format options, and the command line takes one format.

## Several scenarios

```bash
scenetake docs/demos/*.yaml
scenetake --strict --format svg intro.yaml usage.yaml
```

- **Scenarios.** The first positional argument, then each one that ends with `.yaml`/`.yml` or holds `*` or `?`. Another argument is the output name, which only one scenario takes.
- **Wildcards.** scenetake expands `*` and `?` in the file name, as PowerShell and cmd do not. Folder wildcards, `**`, no match, and an unlistable folder are errors. Ordinal order. Dot names only for a dot pattern. Windows ignores case. A file named twice is recorded once. A file that exists by the given name is that file, so `a?.yaml` cannot restart the batch without end.
- **Paths are compared as written**, without device prefixes, so a link records again. Comparing files failed for links, case-sensitive NTFS, and names that end in a dot.
- **Checks first.** `--save-keys`, `--save-outputs`, `--replay`, `SCENETAKE_OUTPUTS`, and an output name are errors. Two scenarios that write one cast (`demo.yaml`, `demo.yml`) are an error. A failed check records nothing.
- **Recording.** In order, each as alone. A failure does not stop the others.
- **Last line.** `Recorded 4 scenarios.` or `Recorded 3 of 4 scenarios. Failed: docs/demos/b.yaml`. Ctrl+C reaches the current scenario, and no other starts: `Stopped by Ctrl+C: recorded 1 of 4 scenarios. Not recorded: ...`.
- **Why.** A process each: a recording has state (shell state, background steps, fonts from `pre`). In sequence: typing uses real delays. No skip: unchanged YAML can show a changed product, and unchanged demos record the same bytes, so a git diff shows changes.

## Capture

`scenetake capture [options] -- <command>` (or `"<command>"`) records a one-step scenario: `title` and `run` are the command, style options go under `render`, and the format and its options go in an `outputs` entry. Scenario path options apply too, except `--save-keys`, `--save-outputs`, `--replay`, and `--rerun`, which are unknown options there. Why: one recording path keeps options, masking, and cast the same.

| Option | Behavior |
|---|---|
| `--width N`, `--height N` | `1`–`512`, default 80x24 |
| `--shell NAME` | The scenario's top-level `shell` |
| `--pipe` | Pipe step. Default `pty: true`: most tools print colors only to a terminal |
| `--interactive` | Attach the terminal until the command ends ([spec_pty.md](spec_pty.md) → Interactive PTY). Needs a real terminal. Error with `--pipe` or `--timeout`. Not the default, so a capture records the same at a terminal and in CI |
| `--timeout N` | Seconds above 0 |
| `-o`, `--output NAME` | As `[output]` (Output name) |
| `--save-scenario FILE` | Write the scenario first. See below |
| `--strict` | A non-zero exit writes only the `--save-scenario` file and exits `1` |

- **Defaults.** SVG and cast in the current folder, named after the command (`git status` → `git.*`, `./build.sh` → `build.*`, else `capture.*`).
- **Quoting.** After `--`, each word is quoted again for the running shell: single quotes for POSIX and PowerShell, double for cmd. `@name` and `--%` are quoted for PowerShell only, `^` for cmd, a leading `=` for zsh. Without `--`, one argument is the command as typed. Both forms, or more arguments: error.
- **`--save-scenario FILE`.** Opt-in, as a capture is often a throwaway. Written before the command runs, as `init` writes. Outputs go next to FILE, so `scenetake FILE` records the same and compares. `-o` becomes the entry's `file` (the cast name with `--format cast`). Paths are relative to FILE's folder, made if missing. `--at` keeps its precision. An existing FILE is an error. A fully saved interactive session becomes `keys`, with passwords on Windows.
- **Waiting for keys.** A PTY command without `--timeout` that runs past 5 s gets a note that names `--interactive`, `--timeout`, and `keys`. The capture goes on: a program that waits for a key looks like a silent build.

## Replay

`--save-outputs demo.outputs.json` saves what each step printed. `--replay demo.outputs.json` writes the outputs from that file, and no command runs. Why: tuning the look took a full run each time, with slow builds and changing output.

- **Matching.** As in the [playground](spec_playground.md): by `run` text and kind, in order. Unchanged YAML gives the same cast bytes. The header names the recorded shell.
- **Applies.** Every key that changes how or when a step shows, and every render option. A PTY step recorded at another size warns.
- **Does not run.** `pre`, `post` (a `Note:` says so), `show: none` and `background` steps. `cwd` is not checked. Another `shell` warns. `--strict` checks recorded exit codes only.
- **A step without a recording** is an error that lists each such step, and nothing is written: a shared file must not hold made-up output.
- **Masking.** The replay masks again with the scenario's rules and this machine's details ([Masking personal details](spec_scenario.md#masking-personal-details)).
- **Errors.** An unreadable outputs file, an output over it, and `--save-outputs` or `--save-keys` with `--replay`.

## Init

- Default path `scenario.yaml`. An existing file is an error. `--shell` once, an optional path, nothing else. Another shell value, a missing value, or a second `--shell` is an error that writes nothing.
- UTF-8 without BOM, schema line of this version first, per [spec_scenario.md](spec_scenario.md) → Init Template.
- `--shell` sets the steps' shell and `shell:`. Without it, steps use the OS default shell (pwsh on Windows, `$SHELL` elsewhere), and `shell:` is commented out.
