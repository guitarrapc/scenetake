[![Build](https://github.com/guitarrapc/scenetake/actions/workflows/build.yaml/badge.svg)](https://github.com/guitarrapc/scenetake/actions/workflows/build.yaml)

[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE.md)
[![NuGet](https://img.shields.io/nuget/v/scenetake.svg?label=scenetake%20nuget)](https://www.nuget.org/packages/scenetake)
[![npm](https://img.shields.io/npm/v/scenetake.svg?label=scenetake%20npm)](https://www.npmjs.com/package/scenetake)

# scenetake

English | [日本語](README-ja.md)

scenetake makes terminal demos and screenshots that you can remake as often as you like. It runs your commands for real and writes SVG, PNG, GIF, or mp4.

![](samples/showcase/welcome.svg)

## Why scenetake?

Terminal demos and screenshots that you make by hand become outdated when your tool changes. To remake them, you must retype every command, wait for the output, and watch for typos. This soon becomes tedious.

scenetake makes demos and screenshots easy to remake. It follows a YAML scenario and types the commands for you. In TUIs and interactive apps, it replays keys that you write in the scenario, or keys that it saved while you used the app.

| You want | Command | You get |
| --- | --- | --- |
| An image of one command | `scenetake capture --format png --window macos -- git log --oneline -5` | PNG |
| A recording of you using an app | `scenetake capture --interactive -- vim` | SVG |
| A demo with automatic typing | `scenetake init`, then `scenetake scenario.yaml` | `scenario.yaml` to edit, and SVG |

## Gallery

| [fastfetch, as a PNG on a gradient](samples/showcase/fetch.yaml) | [bat, git, and jq](samples/showcase/devtools.yaml) |
| --- | --- |
| ![fastfetch in a macOS window](samples/showcase/fetch.png) | ![](samples/showcase/devtools.svg) |
| [figlet, lolcat, and toilet](samples/showcase/logo.yaml) | [sl](samples/showcase/sl.yaml) |
| ![](samples/showcase/logo.svg) | ![](samples/showcase/sl.svg) |
| [vim and git diff, typed by `keys`, on an image background](samples/showcase/vim.yaml) | [Tokens and passwords, masked](samples/showcase/secrets.yaml) |
| ![](samples/showcase/vim.svg) | ![](samples/showcase/secrets.svg) |

![](samples/showcase/nyancat.svg)

## How it works

scenetake runs the commands in your steps for real. It types each one at the speed you set and records the actual output. Steps with `pty: true` run in a pseudo-terminal, so TUIs and progress bars draw just as they do in your terminal.

The recording is an asciinema v3 cast, which you can turn into SVG, PNG, mp4, or GIF. Commit the cast to git, and you can redraw it in another format or theme without running the commands again.

## Example

This scenario, [samples/basic.yaml](samples/basic.yaml), records as below.

```yaml
title: "Basic Demo"
width: 80
height: 24
shell: bash

settings:
  prompt: "$ "
  typing-speed: 0.02 # average seconds per keystroke
  typing-jitter: 0.01 # random variance (±) per keystroke
  pre-delay: 0.4 # pause before typing starts
  post-delay: 1.0 # pause after output before next step

steps:
  - echo "Hello, World!"
  - name: Name of the step
    run: echo "Current directory:"
  - name: Coloring stdout
    run: curl -sI https://google.com
    highlight:
      - color: green
        at:
          - "1"
      - color: gray
        at:
          - "2-12"
  - echo "Wait for 2 seconds..."
  - run: sleep 2
    execution-duration: 1.0
  - echo "stderr output is red by default" 1>&2
  - echo "Done!"
```

| GIF | SVG |
| --- | --- |
| ![](samples/basic.gif) | ![](samples/basic.svg) |

## Getting started

### Install

Download a binary for Linux, macOS, or Windows from [Releases](https://github.com/guitarrapc/scenetake/releases), or install it with one of these. You do not need asciinema or a .NET runtime.

```sh
# dotnet tool
dotnet tool install -g scenetake

# npm
npm install -g scenetake

# scoop
scoop bucket add guitarrapc https://github.com/guitarrapc/scoop-bucket
scoop install scenetake
```

mp4 and GIF need [ffmpeg](https://ffmpeg.org/). A PNG with a background image also needs it. Install ffmpeg for your OS, for example with these commands:

```sh
# Windows
winget install Gyan.FFmpeg
scoop install ffmpeg

# macOS
brew install ffmpeg

# Debian, Ubuntu
sudo apt install ffmpeg
```

### Record a demo

![](samples/quickstart.svg)

Make a starter scenario, scenario.yaml:

```sh
scenetake init
```

Run the scenario and record it. It writes scenario.cast, and scenario.svg as its `outputs` list asks:

```sh
scenetake scenario.yaml
```

Record one command without a scenario, or keep it as a scenario to add steps to. With `--interactive`, the scenario keeps the keys you type too, and later recordings play them back:

```sh
scenetake capture -- git log --oneline -5
scenetake capture --save-scenario help.yaml -- mycli --help
scenetake capture --interactive --save-scenario vim.yaml -- vim
```

Record every scenario in a folder:

```sh
scenetake demos/*.yaml
```

Make an mp4 from the cast, without running the commands again:

```sh
scenetake mp4 scenario.cast
```

See every option:

```sh
scenetake --help
```

### Editors and AI agents

Specify the [scenario schema](schema/scenario.schema.json) for your scenetake version on the first line of the scenario file. In VS Code with the [YAML extension](https://marketplace.visualstudio.com/items?itemName=redhat.vscode-yaml), or another editor that uses yaml-language-server, you get completion for keys and values, a description of each key, and errors for misspelled keys and invalid values.

Install the scenetake skill for coding agents, and the agent can work out how to write a scenario, record it, check the result, and tune it.

```sh
npx skills add guitarrapc/scenetake
```

## CLI reference

The tables below say what each command and option is for. `scenetake --help` and `scenetake <command> --help` show their ranges and defaults.

### Commands

| Command | Use it to |
| --- | --- |
| `scenetake <scenario.yaml> [output]` | Run a scenario and record it. `[output]` names the files: `out` writes out.cast, and `out.gif` a GIF too |
| `scenetake <scenario.yaml>...` | Record several demos in one run, such as `docs/*.yaml` in CI |
| `scenetake svg\|mp4\|png\|gif <input.cast> [output]` | Make another format from a cast without running the commands again |
| `scenetake capture -- <command>` | Record one command without writing a scenario |
| `scenetake init [scenario.yaml]` | Start a scenario from a commented template |
| `scenetake --version` | See which version you have |

### Options

`capture` takes the options of a scenario, except `--save-keys`, `--save-outputs`, `--replay`, and `--rerun`. The svg, mp4, png, and gif commands take the options for the look and for their format.

| Option | Use it to |
| --- | --- |
| **Recording** | |
| `--format cast\|svg\|mp4\|png\|gif` | Set the format of the video or image |
| `--strict` | Stop with an error when a step's command fails or the text a `keys` `wait` expects does not appear |
| `--save-keys FILE` | Save the keys you type in `interactive: true` steps to FILE |
| `--save-outputs FILE` | Save each step's output for `--replay` |
| `--replay FILE` | Change the look, timing, or format without running the commands again |
| `--rerun` | Run every step, including those with `rerun: false` |
| `--verbose` | See the phase that is running, and the details of an error that stops the run |
| **Look** (overrides the scenario's `render` or the values stored in the cast) | |
| `--theme NAME` | Choose a color theme |
| `--font-size N`, `--font-family FAMILIES` | Set the font |
| `--window none\|macos\|windows`, `--window-title TEXT` | Set the window style and title bar |
| `--background VALUE` | Set the color, gradient, or image around the window |
| `--opacity N`, `--blur N` | Make the window's background translucent, and blur what shows through it |
| `--margin N`, `--padding N` | Set the space around the window and around the text |
| `--fit none\|height\|width\|both` | Leave out the empty rows below the output (default). `none` draws the whole terminal |
| `--crop-top N`, `--crop-bottom N`, `--crop-left N`, `--crop-right N` | Cut unwanted rows or columns from an edge |
| **Animation and stills** | |
| `--no-loop`, `--loop` | Play an SVG or GIF once and stop on the final screen, or loop even when the scenario or cast says not to |
| `--end-hold N` | Hold the final screen for N seconds before the animation restarts or ends |
| `--fade-out N` | Fade the text out at the end |
| `--speed N` | Play the SVG, mp4, or GIF faster (`1.5`) or slower (`0.5`) |
| `--length N` | Limit the SVG, mp4, or GIF to N seconds |
| `--max-fps N` | Limit the SVG frame rate. A higher rate tends to make a larger file |
| `--at TIME` | Make a still SVG or PNG of one moment: a time in seconds, `end` for the final screen, or a step's `id` for the screen right after its output |
| **mp4, GIF, and PNG** | |
| `--fps N` | Balance smoothness and file size for mp4 and GIF. The default rises with `--speed` to keep motion smooth |
| `--crf N` | Balance mp4 quality and file size |
| `--max-size WxH` | Stay within a site's upload limit |
| `--size WxH` | Make a video or a PNG of an exact size, such as `1920x1080` or `1200x630`, with the text and the window drawn as large as they fit |
| `--size W:H` | Make a video or a PNG with a set aspect ratio, such as `16:9`, at the terminal's own size |
| `--font-file PATH` | Use a font file that is not installed. mp4, GIF, and PNG draw the text themselves, and an SVG uses the viewer's fonts |
| **capture** | |
| `--width N`, `--height N` | Set the terminal size |
| `--shell NAME` | Run the command in the given shell |
| `--pipe` | Record the output received through a pipe |
| `--interactive` | Type into the interactive command yourself |
| `--timeout N` | Stop a command that does not end by itself |
| `-o, --output NAME` | Name the output files. `demo.gif` writes a GIF |
| `--save-scenario FILE` | Also save the recorded command and the options you gave as a scenario. With `--interactive`, the keys you type too |
| **init** | |
| `--shell bash\|pwsh\|powershell` | Write the template's steps for that shell |

To use an ffmpeg that is not on PATH, set `SCENETAKE_FFMPEG` to its path.

### Output formats

| Format | How | Notes |
| --- | --- | --- |
| `.cast` | `scenetake scenario.yaml` | asciinema v3. Also plays in `asciinema play` and converts with [agg](https://docs.asciinema.org/manual/agg/) |
| `.svg` | `--format svg`, `scenetake svg scenario.cast` | Animated. `--at` makes a still of one screen |
| `.png` | `--format png`, `scenetake png scenario.cast` | A still of one screen. `--size 1200x630` makes a link preview image |
| `.mp4` | `--format mp4`, `scenetake mp4 scenario.cast` | Needs [ffmpeg](https://ffmpeg.org/) |
| `.gif` | `--format gif`, `scenetake gif scenario.cast` | Needs [ffmpeg](https://ffmpeg.org/) |

To write several formats in one run, use the `outputs` key.

```yaml
outputs:
  - format: svg                # demo.svg, for the README
  - format: svg
    theme: github-light
    file: demo-light.svg
  - format: gif                # For Zenn (under 3 MB)
    font-size: 12
    fps: 10
  - format: mp4                # For X
    max-size: 1280x1024
```

### Exit codes

| Code | Meaning |
| --- | --- |
| `0` | Recorded. Without `--strict`, a step's command that fails does not change it |
| `1` | An error in the scenario, an option, or a file, ffmpeg is missing, a step failed with `--strict`, or one of several scenarios was not recorded |
| Other | A `pre` or `post` command failed, and scenetake returns its exit code |

## Scenario format

Only the `steps` key is required. Quote a command that contains `: `, for example `run: 'echo "answer: $a"'`. See [spec_scenario.md](.github/docs/spec_scenario.md) for every key.

| Key | Default | What it sets |
| --- | --- | --- |
| `title` | — | The cast's title, and the title bar's text unless `window-title` sets it |
| `width`, `height` | `80`, `24` | Terminal columns and rows |
| `cwd` | the current folder | The folder the commands run in. A relative path starts at the scenario's folder |
| `shell` | `$SHELL` or bash, `pwsh` on Windows | `bash`, `pwsh`, `powershell`, or a path |
| `render` | — | The look: see [Customize the look](#customize-the-look) |
| `outputs` | — | Files to write besides the cast: see [Output formats](#output-formats) |
| `settings` | — | Defaults for every step: the prompt, typing speed, pauses, and masking |
| `pre`, `post` | — | Commands that run before and after the steps, not recorded |
| `steps` | required | The commands to record |

### Output modes

#### Ordinary output

scenetake records the command and its output. `highlight` adds colors. The output comes through a pipe, so a tool that colors its output only in a terminal shows no colors. `pty: true` ([TUI output](#tui-output)) or `--color=always` keeps those colors.

```yaml
steps:
  - name: comment color is cyan
    run: echo hello
  - name: run color override
    run: date
    run-highlight: "bold underline green"
```

| GIF | SVG |
| --- | --- |
| ![](samples/highlight.gif) | ![](samples/highlight.svg) |

#### Stream output

`stream-output: true` plays the output at its real timing.

```yaml
steps:
  - run: ping -n 4 127.0.0.1
    stream-output: true
```

| GIF | SVG |
| --- | --- |
| ![](samples/stream-output.gif) | ![](samples/stream-output.svg) |

#### TUI output

`pty: true` runs the command in a terminal. It records TUIs, progress bars, and output that a tool colors only in a terminal.

```yaml
steps:
  - run: matrix --duration 5
    pty: true
```

| GIF | SVG |
| --- | --- |
| ![](samples/pty.gif) | ![](samples/pty.svg) |

`highlight` colors the lines of a `pty: true` step too, on top of the program's own colors.

```yaml
steps:
  - run: git log --oneline -5
    pty: true
    highlight:
      - color: "bold bg:blue"
        at: "1"             # the newest commit
```

`keys` sends keystrokes to the TUI, and `timeout` sets when to stop it.

```yaml
steps:
  - run: vim greet.py
    pty: true
    timeout: 30             # Ctrl+C after 30 seconds
    keys:
      - wait: "greet.py"    # Wait until the output shows this text
        type: "/return\n"   # Typed one character at a time. A line break is Enter
      - key: escape         # enter, tab, up, f1, ctrl+c, alt+x...
      - type: ":wq\n"
```

A `key`, and `type` after a key or a `wait`, waits half a second. A `sleep: 0` skips that pause. After typed text, the next action still waits one typing delay.

#### Interactive application output

`interactive: true` records you using the app.

```yaml
steps:
  - run: vim README.md
    pty: true
    interactive: true
```

| GIF | SVG |
| --- | --- |
| ![](samples/interactive-pty.gif) | ![](samples/interactive-pty.svg) |

`--save-keys` saves the keys you type, and later recordings play them back. `capture --interactive --save-scenario` saves them into its scenario in the same way.

> [!WARNING]
> On Windows, saved keys can include passwords that you type.

1. Record with `--save-keys`, and use the app. scenetake saves the keys that you type to keys.yaml.

   ```bash
   scenetake --save-keys keys.yaml demo.yaml
   ```

2. Copy the `keys:` part of keys.yaml into the same step of demo.yaml. Remove `interactive: true` and `normalize-typing` if present.

   ```yaml
   steps:
     - run: vim README.md
       pty: true
       keys:                  # Copied from keys.yaml
         - sleep: 1.2
           type: "Go"
         - sleep: 0.8
           type: "Edited with scenetake"
         - key: escape
         - sleep: 0.6
           type: ":wq\n"
   ```

3. Run `scenetake demo.yaml`. scenetake types the same keys again.

### Across steps

With bash, zsh, or PowerShell, a `cd` or an `export` carries to the steps after it.

```yaml
steps:
  - run: cd app && npm install
    show: none              # Run without recording it
  - run: npm run dev
    background: true        # Keep it running and go on
    wait: "Local:"          # Go on when the output shows this
  - curl -s localhost:5173/api/hello
  - clear: true             # Clear the screen
```

### Title cards and the prompt

A `card` step shows an opening screen, centered in the window. With `{dir}` in `prompt`, each step shows the name of its folder.

```yaml
settings:
  prompt:
    - text: "{dir}"
      color: "fg:cyan"
    - " $ "
steps:
  - card:
      - "[bold fg:bright-cyan]my-app"
      - "Fast JSON diffs in your terminal"
    post-delay: 2.5
  - my-app diff a.json b.json
  - card: "[fg:yellow]npm install -g my-app"
```

To show off a prompt itself, such as a PS1 or a prompt theme, turn on `shell-prompt`. In bash, zsh, and PowerShell, once a step sets a PS1, directly or from PROMPT_COMMAND or a zsh precmd, or a PowerShell `prompt` function, the following steps show the prompt the shell draws, with the exit status and the folder of the step before.

```yaml
shell: bash
settings:
  shell-prompt: true
steps:
  - run: PS1='\[\e[32m\]\w\[\e[0m\] [$?] \$ '
    show: none
  - cd src
  - "false"
  - echo done               # its prompt shows [1]
```

### Customize the look

Set these with a `render` key in the scenario, or with the flag of the same name, such as `--window macos`.

| Key | What it sets |
| --- | --- |
| `window`, `window-title` | A title bar (`macos` / `windows`) and its text |
| `background` | Around the window: a color, a gradient (`"#1e3c72 #2a5298"`), or an image |
| `opacity`, `blur` | Show an image background through the window, and blur it |
| `margin`, `padding` | Space in pixels |
| `loop`, `end-hold`, `fade-out` | Play once (`--no-loop`), seconds on the final screen, seconds to fade the text out |
| `speed` | How many times as fast as recorded the SVG, mp4, and GIF play, `0.25`–`4` |
| `length` | The most seconds the SVG, mp4, and GIF play. Not with `speed` |

`speed` makes typing, pauses, and output faster together.

```yaml
outputs:
  - format: svg              # for the README, as recorded
  - format: mp4              # 1.5 times as fast
    speed: 1.5
```

`end-hold` and `fade-out` stay seconds of the output at any speed, and `--at` names a moment of the recording. To keep motion smooth, the default `--fps` of mp4 and GIF rises with the speed.

| As recorded | `speed: 2` ([speed.yaml](samples/speed.yaml)) |
| --- | --- |
| ![](samples/speed.svg) | ![](samples/speed-2x.svg) |

`length` sets how many seconds an output plays. scenetake fits the demo into that time, so you do not tune typing speed and pauses yourself. It shortens waits in a command's output first, then the pauses between steps, then typing. A demo that is already shorter stays as it is, and when a demo still does not fit, scenetake warns and names the steps that take the longest.

```yaml
outputs:
  - format: svg              # for the README, as recorded
  - format: mp4              # for X, at most 15 seconds
    length: 15
```

Each recording also prints how long each step takes, split into typing, output, and pauses, so you can see which step or which setting makes a demo long.

| macOS | Windows |
| --- | --- |
| ![](samples/theme-macos.svg) | ![](samples/theme-windows.svg) |

By default, empty rows below the output are left out. To keep the video at the full resolution, use `--fit none`. With `--fit none`, the default `80×24` is 820×488 as mp4 and 829.6×504 as SVG. For a 1920×1080 video, use `--size 1920x1080`: the text, the title bar, and the margins are drawn as large as they fit.

Many services take an mp4 up to 3:1, so an mp4 wider than that gets space above and below, with the terminal in the middle. For 16:9, use `--size 16:9`.

Set the color theme with `render.theme.preset` or `--theme`.

| Dark background | |
| --- | --- |
| ![](samples/theme-presets/dark.svg) | ![](samples/theme-presets/macos-dark.svg) |
| ![](samples/theme-presets/dracula.svg) | ![](samples/theme-presets/nord.svg) |
| ![](samples/theme-presets/one-dark.svg) | ![](samples/theme-presets/gruvbox-dark.svg) |
| ![](samples/theme-presets/catppuccin-mocha.svg) | ![](samples/theme-presets/tokyo-night.svg) |
| ![](samples/theme-presets/solarized-dark.svg) | ![](samples/theme-presets/github-dark.svg) |
| Light background | |
| ![](samples/theme-presets/light.svg) | ![](samples/theme-presets/macos-light.svg) |
| ![](samples/theme-presets/solarized-light.svg) | ![](samples/theme-presets/github-light.svg) |

### Full example

A runnable scenario with a comment on each key, [samples/scenario_format.yaml](samples/scenario_format.yaml):

![](samples/scenario_format.svg)

```yaml
# yaml-language-server: $schema=https://raw.githubusercontent.com/guitarrapc/scenetake/v1.5.0/schema/scenario.schema.json
# Scenario format reference — runnable demo (samples/scenario_format.yaml).
# Required: steps only. Everything else is optional.

title: "Scenario Format Demo"  # Optional cast title
width: 80                        # Default: 80
height: 24                       # Default: 24
# cwd: /your/project             # Optional working directory for all commands
shell: bash                      # bash | pwsh | powershell | path. Windows: Git Bash when bash

render:                          # Optional display metadata for cast header and SVG
  font-size: 16
  font-family: ui-monospace, monospace
  theme:
    preset: dark                 # dark, light, macos-dark, macos-light, dracula, nord, one-dark, gruvbox-dark, catppuccin-mocha, tokyo-night, solarized-dark, solarized-light, github-dark, github-light, with optional fg / bg / palette overrides
  window: macos                  # none | macos | windows
  window-title: "scenario_format.yaml"  # title bar text; default: the top-level title, "" for none
  background: "#0f2027 #2c5364"  # one color, 2-4 colors for a gradient, or a .png/.jpg/.gif/.webp file
  margin: 24                     # px around the window (default 8, 12 with a window, 32 with a background)
  padding: 12                    # px between the terminal edge and its text (default from font-size)

# outputs:                       # Files to write besides the cast, when no --format is given
#   - format: svg
#   - format: svg                # A light copy, for a README that follows the reader's light or dark mode
#     theme: light
#     file: scenario_format-light.svg
#   - format: gif                # Needs ffmpeg
#     fps: 10

settings:                        # Defaults for all steps; map-form steps can override per key
  prompt:                        # Text ("$ "), or parts with a color each. {dir} is the folder the step starts in
    - text: "{dir}"
      color: cyan
    - " $ "
  typing-speed: 0.04             # Average seconds per typed character
  typing-jitter: 0.01            # Random variance (+/- seconds) per character
  pre-delay: 0.5                 # Pause before typing each step
  post-delay: 1.0                # Pause after output before the next step
  # end-prompt: false            # When true, end with the prompt after the last output
  # shell-prompt: false          # When true, show the shell's own prompt once a step sets one, such as PS1
  execution-duration: 0.1        # Cast wait after command execution
  stderr-color: red              # When stderr has no ANSI SGR sequences
  # stream-output: false         # When true, replay captured chunk times in the cast
  # max-duration: 15             # Cap step output timeline, and also enables stream emit
  # silence-threshold: 2.0       # Stream mode: collapse idle gaps longer than this (seconds)
  # max-idle: 0.2                # Stream mode: collapsed idle gap duration (seconds)
  # mask:                        # Texts to hide wherever the recording shows them, as *
  #   - "internal.example.com"
  # mask-auto: true              # Also hide tokens, secret KEY=value values, URL passwords, secret env values

# Optional setup; runs before steps, not recorded in cast
pre:
  - echo "environment check (not recorded)"

steps:
  # A card shows centered lines on a cleared screen and runs nothing: a title, or an install line at the end
  - card:
      - "[bold fg:bright-cyan]Scenario Format Demo"
      - "every key, recorded"
    post-delay: 2

  # String form - uses settings defaults
  - echo "Hello, World!"

  # Map form - comment line, per-step timing
  - name: "[cyan]Project status"
    run: printf 'name\tversion\nscenetake\t1.0\n'
    post-delay: 1.5

  - name: "Per-step timing overrides"
    run: printf 'typing slowly...\n'
    typing-speed: 0.12
    pre-delay: 0.8
    post-delay: 1.2

  - name: "execution-duration"
    run: sleep 1
    execution-duration: 0.5

  - name: "instant emit (ping, one blob)"
    run: bash -c 'case "$(uname -s)" in MINGW*|MSYS*|CYGWIN*) ping -n 4 127.0.0.1 ;; *) ping -c 4 127.0.0.1 ;; esac'
    execution-duration: 0.2

  - name: "stream-output (ping, staggered replay)"
    run: bash -c 'case "$(uname -s)" in MINGW*|MSYS*|CYGWIN*) ping -n 4 127.0.0.1 ;; *) ping -c 4 127.0.0.1 ;; esac'
    stream-output: true
    silence-threshold: 2.0
    max-idle: 0.2

  - name: "pty demo"
    run: echo "This command runs in a PTY, so output appears immediately and can include interactive features like colors and progress bars."
    pty: true

  - name: "keys and timeout"
    run: read -r -p "Your name? " name; echo "Hello, $name"
    pty: true                    # keys need a PTY to type into
    timeout: 10                  # seconds; then Ctrl+C, as a person would press it
    keys:                        # sleep (seconds), then type (text) or key (enter, up, esc, ctrl+c, f1...)
      - sleep: 0.5
        type: "scenetake"
      - key: enter

  - name: "run-highlight colors the typed command"
    run: printf 'done\n'
    run-highlight: bright-cyan

  - name: "stdout highlight"
    run: printf 'line1 alpha\nline2 beta gamma\nline3\n'
    highlight:
      - color: yellow
        at: "1"
      - color: red
        at: "2:7-10"
      - color: bright-cyan
        at: "2:12-"
      - color: underline fg:bright-white bg:blue
        at: "3"

  - name: "stderr (default red)"
    run: echo "plain stderr" 1>&2

  - name: "stderr-color override"
    run: echo "bright yellow stderr" 1>&2
    stderr-color: bright-yellow

  - echo "Done!"

# Optional teardown; runs last, not recorded
post:
  - echo "demo complete (not recorded)"
```

## Masking secrets

scenetake replaces tokens, `API_KEY=…` values, passwords in URLs, private keys, and the values of secret environment variables such as `GITHUB_TOKEN` with `*`. Specify other texts to hide with `mask`.

```yaml
settings:
  mask:
    - "internal.example.com"
```

It also masks who recorded the demo: your computer's name, and your git name and email in `git log`. To show them, set `mask-personal: false`. Your git name in a web address, such as `github.com/<name>/tool`, is not masked. Your home folder's path shows as it is, but `cwd-as` replaces it.

```yaml
settings:
  mask-personal: false
```

To show the folder the steps run in as the same path on every machine, CI included, give it with `cwd-as`. `pwd`, errors, and stack traces then print it, and the prompt's `{dir}` shows `my-app`.

```yaml
cwd: ./demo
cwd-as: ~/my-app
```

## Recording again

When the tool changes, record the scenario again. These make that quick, and keep the diff to what changed.

### Change only the look, without running again

Combine `--save-outputs` and `--replay` to reuse the outputs of one recording and change only the theme or the format.

```bash
scenetake --save-outputs demo.outputs.json demo.yaml
scenetake --replay demo.outputs.json --format mp4 --theme dracula demo.yaml
```

### Record again without noise

When you record again, each step whose output did not change reuses its earlier recording. To keep the earlier output of one that changes every run, such as `date`, set `keep-output: true`.

```text
Compared with the earlier cast: 4 of 5 steps printed the same, 1 changed
  changed: step 3: npm test
```

To keep a step from running again, such as a slow build, a deploy, or a command that costs money on every run, set `rerun: false`. The step shows its output from the earlier cast without running, so its `cd` or `export` does not happen either. It runs when the earlier cast does not have it, and `--rerun` runs every step.

```yaml
steps:
  - run: npm run build      # slow, and its files stay
    rerun: false
  - npx my-app --help
```

### CI

Record the demos again in GitHub Actions when your product changes. A demo whose output did not change gives the same files, so only the demos that changed show in the diff.

```yaml
# .github/workflows/demos.yaml
name: Update demos
on:
  workflow_dispatch:
  release:
    types: [published]
permissions:
  contents: write
  pull-requests: write
jobs:
  record:
    runs-on: ubuntu-24.04
    steps:
      - uses: actions/checkout@9c091bb21b7c1c1d1991bb908d89e4e9dddfe3e0 # v7.0.0
        with:
          # A release would check out its tag, which a pull request cannot start from.
          ref: ${{ github.event_name == 'release' && github.event.repository.default_branch || github.ref }}
      # Install the product that the demos show here.
      - run: sudo apt-get update && sudo apt-get install -y ffmpeg # only for gif and mp4 outputs
      - run: npx -y scenetake --strict docs/demos/*.yaml
      # Needs "Allow GitHub Actions to create and approve pull requests" in the repository settings.
      - uses: peter-evans/create-pull-request@3ffccacd46053766916f087ce41d627c0b8cf2d1 # v8.1.3
        with:
          title: Update demos
          branch: update-demos
```

To fail a pull request whose demos are out of date, record them and compare the casts. `git add -N` makes a cast that was never committed show in the diff too:

```bash
npx -y scenetake --strict docs/demos/*.yaml
git add -N docs/demos
git diff --exit-code -- 'docs/demos/*.cast'
```

- Record locally in the shell that CI uses, such as bash on Linux. A demo recorded with pwsh on Windows changes completely on its first CI run.
- Compare the casts, not GIFs or mp4s, whose bytes change with the ffmpeg version.
- Steps with `interactive: true` cannot run in CI. Steps with `keys` can, and so can an interactive step with `rerun: false` that the committed cast has.
- `--strict` makes these errors: a non-zero exit from a step's command, a `wait` whose text does not come, and a background command that fails. Set `continue-on-error: true` on a step that is meant to fail.
- An exit code does not tell whether the output is right. To check it, end a `pty: true` step's `keys` with a `wait` for text the command must show:

  ```yaml
  steps:
    - run: curl -s localhost:8000/hello | jq
      pty: true
      keys:
        - wait: "Hello, world!"
  ```

## Development

Needs the .NET 10 SDK.

```sh
# Build
dotnet build

# Run the tests. Tests of the binary are skipped unless SCENETAKE_BIN names a published one
dotnet test

# Publish a Native AOT binary for this machine
dotnet publish src/Scenetake/Scenetake.csproj -c Release -p:PublishAot=true
```

The specifications are in [.github/docs](.github/docs/spec_index.md).

## License

MIT. See [LICENSE.md](LICENSE.md).
