# Scenario Format Specification

Status: **Implemented**

## Motivation

A YAML scenario defines the terminal, environment, timing, look, setup, cleanup, and recorded commands. This file gives each key's type, default, and visible behavior.

## Scope

The YAML keys, their validation, and step behavior. Feature detail is in [spec_pre_post.md](spec_pre_post.md) (`pre`, `post`), [spec_pty.md](spec_pty.md) (`pty`, `interactive`, `keys`, `timeout`), [spec_highlight.md](spec_highlight.md) (styles), [spec_cast.md](spec_cast.md) (cast format), [spec_svg.md](spec_svg.md) (rendering), and [spec_cli.md](spec_cli.md) (flags, `init`, outputs).

## File Structure

Top-level keys use kebab-case. Recommended order: metadata, `settings`, `render`, `pre`, `steps`, `post`. Key order does not change behavior. Only the kebab-case spelling takes effect.

```yaml
title: "Demo"
width: 80
height: 24
cwd: /path/to/dir
shell: bash

settings:
  prompt: "$ "
  typing-speed: 0.05

render:
  font-size: 16
  theme:
    preset: dark

pre:
  - dotnet build

steps:
  - echo "Hello"
  - run: git status
    name: "[cyan] status"
    post-delay: 2.0
  - run: matrix 3
    pty: true

post:
  - git clean -fd
```

### Unknown keys

scenetake warns about unknown keys right after it reads the file. Recording continues and the exit code does not change, so a newer scenario still runs on an older version. The check covers the top level, `settings`, `render`, `render.theme`, map-form steps, `highlight` entries, and `settings.prompt` parts.

| Key | Warning suggests |
|---|---|
| Another spelling of a key of the same map (`typing_speed`, `TypingSpeed`, `Settings`) | `did you mean 'typing-speed'?` |
| A key of another map (`pty` under `settings`, `font-size` at the top level, `cwd` in a step) | `it belongs in a step`, `under render`, `at the top level` |
| A typo (`hightlight`, `ptty`): 1 edit under 5 characters, else 2. A transposition is 1 edit. | `did you mean 'highlight'?` |
| `<<` (YAML merge key) | Not supported, nothing is merged |

Example: `Warning: unknown key 'hightlight' in step 3 (did you mean 'highlight'?)`. No key is exempt, `x-` keys included. An alias to an anchor under an unknown key fails to parse.

### Unquoted colors

YAML reads `#` after a space as a comment, so `background: #1e3c72` has no value. scenetake warns:

| Key | Takes | Hint |
|---|---|---|
| `background`, `fg`, `bg`, `palette` | A color | `background: "#1e3c72"` |
| `stderr-color`, `run-highlight`, `color` (in `highlight`) | A style, `fg:#rrggbb` | `color: "fg:#1e3c72"` |

It warns when the line has the key, a space, `#`, and 3 or 6 hex digits, and the parsed key has no value. `#fff` in a `run: |` block, a quoted color, `key:#1e3c72`, and `palette: # 16 colors` do not warn. The playground shows the warning too.

### Steps without a command

| Step | Warning (recording continues) |
|---|---|
| An empty entry, `run:` with no value, or a command YAML reads as a comment (`- # list`, `run: #!/bin/sh`) | Records nothing. Quote a command that starts with `#`. |
| Empty or blank text (`- ""`) | Empty command, records nothing |

### Value types

A value that does not fit its key's type stops the run before any command. This covers the top level, `settings`, `render`, and `render.theme`. The error names key and value: `'settings.typing-speed' must be a number of seconds, such as 0.5, not '50ms'.` A text `render.theme` gets a hint for `theme: { preset: dracula }`, and an unknown theme the list of themes.

In a step, a timing key that is not a number, or a flag that is not `true` or `false`, warns, and the `settings` value or default applies. `0,05`, `(1)`, and infinity are not numbers.

### Commands that contain `: `

YAML reads `: ` in an unquoted value as a new mapping, so the run stops. scenetake adds the line quoted:

```text
Error: cannot read demo.yaml: Mapping values are not allowed in this context at Line: 5, Col: 43, Idx: 92
  5 |     run: read -p "Deploy? " a; echo "answer: $a"
A command that contains ": " needs quotes. Put it in single quotes, with each ' inside written as '':
      run: 'read -p "Deploy? " a; echo "answer: $a"'
```

An unquoted list item, `- echo key: value`, parses as a mapping, and the step error names its key ([Forms](#forms)).

## Top-Level Metadata

| Key | Default | Description |
|---|---|---|
| `title` | — | Cast title |
| `width` | `80` | Columns of the cast and the PTY, `1`–`512` |
| `height` | `24` | Rows of the cast and the PTY, `1`–`512` |
| `cwd` | process cwd | Folder for `pre`, `steps`, `post`. Relative to the scenario file. Must exist before `pre`. The error names the resolved folder. |
| `cwd-as` | — | Path the recording shows for the start folder. See [Paths in the recording](#paths-in-the-recording). |
| `shell` | `$SHELL` / `pwsh` | `bash`, `pwsh`, `powershell`, or a path |
| `outputs` | — | Files besides the cast, each with its format and options, used without `--format` ([spec_cli.md](spec_cli.md) → Outputs list) |

80 × 24 is the classic terminal size, and its SVG fits a GitHub README at its own size.

| Shell | Arguments |
|---|---|
| `pwsh`, `powershell` on Linux and macOS (by name, path, or `$SHELL`) | `-NoLogo -NoProfile -Command` |
| Other Unix shells | `-lc` |
| Windows | [Shell resolution](#shell-resolution) |

On Linux and macOS, the shell name or path stays as written, `pre` and `post` included.

Commands get scenetake's `PATH`, so a step runs the caller's tool. Login files can replace `PATH` (Debian) or reorder it (macOS `path_helper`). So in bash, zsh, and the sh family off Windows, the caller's `PATH` comes first after the login files. Folders only they add follow, without an empty entry. A readonly `PATH` stays. The caller's `BASH_ENV` reads after this. Not on Windows (Git Bash scripts need its `find` and `sort` first) or in other shells such as fish.

## `settings`

Defaults for all steps. A map-form step can override each key.

| Key | Default | Description |
|---|---|---|
| `prompt` | `$ ` | Text before typed commands, or colored parts. See [Prompt](#prompt). |
| `typing-speed` | `0.05` | Average seconds per character |
| `typing-jitter` | `0.015` | Random variance (± seconds) per character |
| `pre-delay` | `0.2` | Pause before typing, with the prompt shown |
| `post-delay` | `0.5` | Pause after output |
| `end-prompt` | `false` | `true` ends with a prompt after the last output |
| `shell-prompt` | `false` | `true` shows the shell's own prompt. See [Shell prompt](#shell-prompt). |
| `execution-duration` | `0.05` | Seconds from Enter to the output in the cast. Not the command's run time. |
| `stream-output` | `false` | `true` writes output as timed chunks |
| `max-duration` | — | Turns on stream emit, scales output to this many seconds |
| `silence-threshold` | `2.0` | Stream mode: longer gaps are idle (seconds) |
| `max-idle` | `0.2` | Stream mode: an idle gap shrinks to this (seconds) |
| `stderr-color` | `red` | Color for stderr without SGR ([spec_highlight.md](spec_highlight.md)) |
| `mask` | — | Texts to hide. See [Masking secrets](#masking-secrets). |
| `mask-auto` | `true` | Also hide what looks like a secret |
| `mask-personal` | `true` | Also hide the computer name and git identity. See [Masking personal details](#masking-personal-details). |

`settings` controls recording and `render` presentation, so the cast does not depend on the SVG. The CLI can override each key, the theme only as a preset.

### Pauses

1. The step pauses for its `post-delay` after its output.
2. The next comment line and prompt show, as a shell draws its prompt.
3. That step's `pre-delay` passes. Then it types.

| Case | Pause |
|---|---|
| `show: output` | `pre-delay` after the comment, before the output |
| Clear step, card | `pre-delay`, draw, `post-delay` |
| First shown step | Draws at once, then 0.5 s, then its `pre-delay`. Without `name` and with `show: output`, its `pre-delay` starts at once. |
| End | Ends on the last output, cursor hidden. `end-prompt: true` shows a prompt after `post-delay`. The final screen stays 2 × (`post-delay` + `pre-delay`) of the last step. `end-hold` counts from the final screen ([spec_svg.md](spec_svg.md) → Ending). |

Why: the final screen is watched longest and is the default PNG and `--at end` image, so it shows the result, not `$ █`. A lone cursor under output reads as a command still running. The first frame is an mp4's still and each loop's start, so it is never blank, and the 0.5 s pause follows it.

### Prompt

`prompt` is text or a list of parts. A part is text, or `text` with an optional `color` (a style, [spec_highlight.md](spec_highlight.md)). Each colored part ends with a reset.

```yaml
settings:
  prompt: "{dir} $ "              # text, with the folder's name
  # or parts, each with its own color:
  prompt:
    - text: "demo"
      color: "bold fg:green"
    - " "
    - text: "{dir}"
      color: "fg:blue"
    - " $ "
```

| Topic | Rule |
|---|---|
| `{dir}` | Last name of the step's start folder, `~` for home (`HOME` or the Windows profile), `/` for root, as bash `\W`. With `cwd-as`, the start folder itself shows the last name of `cwd-as`, and a subfolder its own name. |
| Which folder | Follows each `cd` in `pre` and steps when the shell carries the folder. The prompt draws before its step runs, so a step's own `cd` shows from the next prompt. A removed folder gives `cwd`. A shell without state always shows `cwd`. |
| Replay | The outputs file keeps masked folder names (`folder`, `endFolder`, [spec_playground.md](spec_playground.md) → Outputs File). Without them a replay shows `~`. |
| Errors | Before anything runs: a value not text or a list, a part not text or a mapping, no `text`, a non-text `color`. An unknown style warns and draws plain. |
| Masking | Masked, but not counted in the masked-secrets line. A `shell-prompt` prompt is counted. |
| Width | A changing width moves the command's column. A `keep-output` PTY step that would start elsewhere shows new output. |

Why only `{dir}`: it shows `cd` as a terminal does. A user or host name would name the recorder.

### Shell prompt

`shell-prompt: true` shows the shell's own prompt for a demo of a PS1, a theme, or a `prompt` function.

```yaml
shell: bash
settings:
  prompt: "$ "              # until the scenario sets a prompt of its own
  shell-prompt: true
pre:
  - PS1='\[\e[32m\]\w\[\e[0m\] [$?] \$ '
steps:
  - cd src                  # the next prompt shows the folder
  - "false"
  - echo done               # its prompt shows [1]
```

| Shell | Shows its prompt after | Draws at each command end by |
|---|---|---|
| bash | The scenario sets PS1, in a step or from PROMPT_COMMAND | PROMPT_COMMAND (an array from 5.1), then `${PS1@P}` |
| zsh | The scenario sets PS1 or `PROMPT`, in a step or from `precmd`, `precmd_functions` | precmd hooks, then PS1 with the scenario's prompt options |
| PowerShell | The scenario sets a `prompt` function | `Write-Host` text with its colors, then the first output, or `PS>` |
| cmd, fish, sh family | Never: `prompt` shows, with a warning | — |
| bash before 4.4 | Never (no `@P`): one warning names a newer shell | — |

- **Login files** set different prompts per machine (Git Bash `user@host MINGW64 path`, none on Linux and macOS). So bash and zsh drop their PS1, PROMPT_COMMAND, and precmd, except readonly ones. A hook that sets no PS1 draws nothing. The scenario can set the prompt in `pre`, a shown step, or a `show: none` step.
- **State.** `$?` is the step's status, in hooks too. Hook changes carry. `COLUMNS` is `width` when unset or 0. PowerShell's prompt sees the width of the host. A `timeout` stop, a PowerShell `throw`, `exit`, `break`, or `continue`, a background step, and a `rerun: false` step do not change the prompt.
- **PowerShell.** A color equal to the host's draws as default. Console writes go into the step output. A failing function warns once, and `prompt` shows.
- **Output.** bash `\[` `\]` and dropped OSCs are left out. A line break goes to column 1. Other text printed with the prompt is dropped. The prompt is masked and counted (`\h` with `mask-personal`), and `\w` and `%~` forms are found by `cwd-as`, but `\W` shows the real name. The outputs file keeps prompts (`prompt`, `endPrompt`).
- **Not drawn:** right prompts, line-editor prompts (zsh widgets, PSReadLine), late fills from jobs. `PIPESTATUS` holds only the status. Traps and modules do not carry, so a DEBUG-trap timer is empty and oh-my-posh or starship can fail. A clock differs per recording.

Why at each command end: a one-command shell draws no prompt, and there the prompt sees the status, folder, and variables a terminal's prompt sees.

### Output timing (pipe and PTY)

By default a pipe step writes **one** `o` event at `command_start + execution-duration`: stdout, then stderr, so stdout `highlight` lines stay stable. Per-read events made typing hard to see, the SVG and GIF choppy, and broke `\r` progress tools such as `agg`. A NUL is kept and draws nothing.

**Stream emit** (`stream-output: true` or `max-duration`) applies in order:

1. Startup offset: a slow first chunk aligns with `execution-duration` ([spec_pty.md](spec_pty.md))
2. Burst merge: gaps under 50 ms share a timestamp
3. Idle collapse (`silence-threshold`, `max-idle`)
4. Linear compression to `max-duration`

An LF after a read that ended in CR is dropped, so a split CRLF is one break. PTY steps use stream emit only when it is on and the step is not interactive. Interactive steps keep wall-clock times unless `normalize-typing: true` ([spec_pty.md](spec_pty.md) → Interactive PTY). Stream emit suits long commands such as `docker build`.

### Masking secrets

A command can print a secret by accident (`cat .env`, `env`, a log). scenetake hides secrets before it writes the cast, SVG, mp4, PNG, GIF, or outputs file.

```yaml
settings:
  mask:
    - "internal.example.com"   # hidden wherever it appears
  mask-auto: true              # the default
```

With `mask-auto` (on unless `false`), besides each `mask` text:

| Kind | Example | Hidden |
|---|---|---|
| Token formats | `ghp_…`, `github_pat_…`, `glpat-…`, `xoxb-…`, `AKIA…`, `sk-…`, `sk_live_…`, `AIza…`, `npm_…`, `pypi-…`, `hf_…`, `dckr_pat_…` | After the prefix |
| Pair whose key names a secret | `API_KEY=…`, `"password": "…"`, `db.password = '…'`, `--password=…`, `Authorization: Bearer …` | The value, or the credential after `Bearer`, `Basic`, `Token`, `Bot`, `Digest` |
| URL password | `postgres://app:…@db/app` | The password |
| Bearer token | `Bearer eyJ…` (16+ characters) | The token |
| JSON Web Token | `eyJ….eyJ….…` | Payload and signature |
| Private key | `-----BEGIN … PRIVATE KEY-----` | Lines between BEGIN and END |
| Secret environment variable | `GITHUB_TOKEN`, `OPENAI_API_KEY`, `DB_PASSWORD` | Its value (8+ characters) |

| Rule | Detail |
|---|---|
| Secret key names | Last word `password`, `passwd`, `passphrase`, `secret`, `token`, `apikey`, `credential(s)`, `privatekey`, `accesskey`, `secretkey`, `authorization`, or `key` after `api`, `access`, `private`, `secret`, `signing`, `encryption`, `account`, `master`, `client`, `subscription`. Split at `_`, `-`, `.`, camelCase. Not: `token_endpoint`, `PASSWORD_FILE`, `max_tokens`, `PUBLIC_KEY`, `KEY`. |
| Not a secret value | Under 4 characters, digits, stars, `null`, `true`, `false`, `none`, `undefined`, a start of `$`, `%`, `{`, `<`, or a quoted value with spaces |
| Help tables | After a colon and 2+ spaces, letters then one space and a word is a description (`secret:        Manage GitHub secrets`). `password:   letmeinx` and `token:      abcd1234 valid until 2027` still hide. A letters-only password in such a column, with a word after one space, shows. Not chosen: ignoring every value with words after it (`Using token: abc123 for bob` leaks). |
| How | Each character becomes `*` (two for wide), so lines keep their width. Prefix and key stay: `ghp_****`. |
| Where | Step output, typed command, comment, marker, and titles (`title`, `window-title`, `--window-title`, a capture's command line), titles after the steps |
| Console | Lines naming a step show the same stars. `Capturing:` uses only rules that need no scenario. `pre` and `post` output is not masked. |
| Splits | Each stream reads as one text. Colors, `\e[K`, ESC strings, and silent controls are skipped. Line breaks and cursor moves end a run, a move right counts as spaces. A terminal-wrapped line is whole ([spec_pty.md](spec_pty.md#lines-that-wrap-on-the-last-row) → Lines that wrap on the last row), but a program's own line break (`fold`) cuts a secret. `mask` texts match in one piece. |
| Control strings | End where the cast filter, renderer, or player ends them: BEL, CAN, SUB, ST, next ESC, and C1 when the cast keeps the bytes. In a streamed pipe step, the stderr color or the other stream ends an open one. An unended DCS, SOS, PM, APC, or color OSC reads as text. OSCs the cast drops and string data (Sixel) are not searched. `highlight` paints after masking. |
| Count | One line, such as `Masked 3 secrets: 2 key=value secrets, 1 GitHub token`. A run of stars is one secret, once per distinct text. |
| Replay | The outputs file holds masked text. The playground masks again, without environment values. A replay types `maskedRun`, because only the recording knows what `pre` exported. A stored title redaction applies while the text and widths match. |
| Tests | Use a published binary, and build fake tokens at run time so no file holds one. A replay of each sample shows false positives. |

Why on by default: a token in a README cannot be taken back, and a false positive costs only stars. Console2Svg masks by default too. Why no regular expressions: the .NET engine adds hundreds of kilobytes to the AOT binary.

### Masking personal details

`git log`, `hostname`, or a child shell's prompt can name the recording machine. `mask-personal` (on unless `false`, independent of `mask-auto`) hides it as `*`.

```yaml
settings:
  mask-personal: false         # show the computer name and git identity
```

| Kind | From |
|---|---|
| Computer name | The machine name, and on Windows its DNS host name (the other is cut to 15 characters) |
| Git name, email | `user.name`, `user.email` of global, system, and command scope (`GIT_CONFIG_COUNT`, `GIT_CONFIG_PARAMETERS`) read in `cwd`, and `GIT_AUTHOR_*`, `GIT_COMMITTER_*` names and emails |

| Rule | Detail |
|---|---|
| Whole word, any case | Neighbors are not ASCII letters, digits, `_`, `-`: `adas-laptop.local` hides, `annual` for `ann` stays |
| Published names stay | A git name in a web address or after a leading `@` (`github.com/ada/tool`, `git@github.com:ada/tool.git`, `@ada`), often the author's account. An address: the text back to a space, quote, or bracket holds `://` (not `file://`), or starts with a dotted host before `/` or `:`. A path is not an address. Computer names and emails hide everywhere. |
| Not hidden | The user name and home folder (paths name them everywhere, and `cwd-as` and `mask` serve better). Names under 3 characters, digits, or generic: `root`, `admin`, `administrator`, `user`, `guest`, `nobody`, `demo`, `test`, `dev`, `runner`, `runneradmin`, `ubuntu`, `debian`, `vscode`, `node`, `codespace`, `gitpod`, `docker`, `vagrant`, `ec2-user`, `app`, `api`, `web`, `localhost`. A repository's own git identity. |
| Always hidden | Emails. A git name equal to the user name, in paths too. |
| Report | A CLI line names the kinds, never the values |
| Replay | `--replay` uses the replaying machine. The playground has none. |
| Collecting | One `git config` from PATH, never the current folder. No git: nothing. Before 2.26: global only. |

Why: these leak without a sign, and Console2Svg masks the git committer too. Whole words and generic names keep stars out of words that demos print, such as `npm run dev`, and keep CI output equal to local output.

### Paths in the recording

`pwd` and errors print the recording machine's folders. `cwd-as` shows the start folder as the same path everywhere:

```yaml
cwd: ./demo
cwd-as: ~/my-app     # pwd prints ~/my-app here, on every machine
```

| Rule | Detail |
|---|---|
| Value | Applies with `mask-personal: false` too. A trailing separator drops, except on a root (`//src`). Blank or multi-line: error. `{dir}` shows its last name. |
| Spellings | `C:\Users\Ada\demo`, `C:/Users/Ada/demo`, `/c/Users/Ada/demo`, JSON `C:\\...`, 8.3, link-resolved (`/private/var`), and `~/...` or `~\...` under home. Separators follow the spelling. Case ignored. The home folder itself never matches from `~`. |
| Whole path | Nothing of `[A-Za-z0-9_.~/\-]` before, no name after. `/work/demo2`, `file:///work/demo`, `/mnt/c/...`, `\\?\C:\...` are not the folder. A root has no stand-in. |
| Breaks | A path the program breaks or cuts (PowerShell at 120 columns or the PTY width) stays, with a warning to use a shorter `cwd` |
| Colors and reads | A colored path keeps its colors. A path split across two reads is found. |
| Alternate screen | Paths keep their width and show as they are. A path that a cursor move cuts also stays. |
| Replay | The outputs file holds stand-ins. `--replay` finds the replaying machine's folders. A stand-in under the folder's own form does not grow per replay. |
| Typing | From the masked `run`, so a `cwd` path types the same everywhere |

Why a stand-in: a container asks for Docker, and a temp folder names the machine and changes per run. Line output may shrink, because ConPTY passes it as written. A full-screen program redraws by cell, so there the width stays.

## `render`

Cast header display metadata, written on every run ([spec_cast.md](spec_cast.md), [spec_svg.md](spec_svg.md)).

| Key | Default | Description |
|---|---|---|
| `font-size` | `16` | `1`–`128` |
| `font-family` | built-in stack | CSS value, `1`–`16` families, `256` characters. Adds `monospace` when neither `monospace` nor `ui-monospace` is present. |
| `theme.preset` | `dark` | [Color themes](#color-themes) |
| `theme.fg`, `theme.bg` | from preset | `#rgb` or `#rrggbb` |
| `theme.palette` | from preset | 16 colors separated by `:` |
| `window` | omitted (`none`) | `macos` or `windows` |
| `window-title` | `title` | `""` shows none. Only with `window`. |
| `background` | transparent | A color, 2–4 gradient colors, or a `.png`, `.jpg`, `.gif`, `.webp` (SVG and mp4 only) relative to the scenario |
| `margin` | 8, 12 with `window`, 32 with `background` | `0`–`200` px |
| `padding` | from `font-size` | `0`–`100` px |
| `opacity` | `1` | `0`–`1` cover of `background`. Text and colored cells stay opaque. Warns without `background`. |
| `blur` | `0` | `0`–`50` px behind a translucent window |
| `loop` | `true` | `false` plays the SVG once. mp4: the player decides. |
| `end-hold` | pause before the last output | `0`–`60` s on the final screen |
| `fade-out` | `0` | `0`–`10` s fade of the contents after `end-hold`. Warns on a non-looping SVG. |
| `speed` | `1` | `0.25`–`4`. The cast keeps its times ([spec_svg.md](spec_svg.md#playback-speed) → Playback speed). |
| `length` | as recorded | `1`–`600` s at most. Waits, pauses, then typing shrink to floors. Not with `speed` ([spec_svg.md](spec_svg.md#length) → Length). |
| `fit` | `height` | `none`, `height`, `width`, `both`: drop empty rows or columns ([spec_svg.md](spec_svg.md) → Fit and crop) |
| `crop-top`, `crop-bottom`, `crop-left`, `crop-right` | `0` | `0`–`511` cells before `fit`. Nothing left is an error. |

### Color themes

`theme.preset` and `--theme` take these names, any case. `fg`, `bg`, `palette` override colors. The cast header stores the resolved colors.

| Name | Background | Palette source (MIT) |
|---|---|---|
| `dark` | dark | scenetake's own |
| `light` | light | scenetake's own |
| `macos-dark` | dark | mbadolato/iTerm2-Color-Schemes, `windowsterminal/Apple System Colors.json` |
| `macos-light` | light | mbadolato/iTerm2-Color-Schemes, `windowsterminal/Apple System Colors Light.json` |
| `dracula` | dark | dracula/windows-terminal, `dracula.json` |
| `nord` | dark | nordtheme/xresources, `src/nord` |
| `one-dark` | dark | joshdick/onedark.vim, `term/One Dark.Xresources` |
| `gruvbox-dark` | dark | morhetz/gruvbox-contrib, `xresources/gruvbox-dark.xresources` |
| `catppuccin-mocha` | dark | catppuccin/windows-terminal, `mocha.json` |
| `tokyo-night` | dark | folke/tokyonight.nvim, `extras/windows_terminal/tokyonight_night.json` |
| `solarized-dark` | dark | altercation/solarized, `xresources/solarized` |
| `solarized-light` | light | altercation/solarized, `xresources/solarized`, light base tones |
| `github-dark` | dark | @primer/primitives 11.10.0, `--ansi-*`, `fgColor-default`, `bgColor-default` |
| `github-light` | light | @primer/primitives 11.10.0, light tokens |

- `dark` colors except black reach 4.5:1 contrast (WCAG AA), because they color most errors and hints. Other themes keep their published palettes, so `nord` matches the reader's Nord.
- Apple publishes no Terminal.app palette, so the macOS themes use "Apple System Colors". Not chosen: "Terminal Basic", which looks dated next to the `macos` chrome.
- Solarized's bright colors are its gray base tones, and bright black is the `solarized-dark` background.
- The window chrome follows the background's lightness ([spec_svg.md](spec_svg.md) → Window chrome). `samples/theme-presets/` has a preview per theme.

## `pre` and `post`

Top-level string arrays, block scalars allowed. Empty or whitespace-only entries are skipped. Commands are taken as written. Runtime: [spec_pre_post.md](spec_pre_post.md).

## `steps`

Required. Nothing to record (no `steps`, `step:`, only empty steps) is an error before anything runs. Each typed grapheme cluster (emoji, ZWJ sequence, combining marks) is one cast event.

### Forms

| Form | Example | Notes |
|---|---|---|
| String | `- echo "hi"` | `settings` defaults. Quote a command with `: `. |
| Map | `- run: git status` | Keys below |
| List | `- [echo, hi]` | Error |

A YAML boolean or number is that command (`- false`, `run: true`, `- 2048`), and in `name` too. A boolean in any case becomes lower-case text: `- False` runs `false`. Quote `"007"` to keep its spelling.

| Key | Default | Description |
|---|---|---|
| `run` | required | Missing, a list, or a mapping: error. The error lists the step's keys, so `- echo key: value` shows `echo key`. |
| `name` | — | Comment line, optional `[style]` prefix |
| `id` | — | See [Step ids](#step-ids) |
| `typing-speed`, `typing-jitter`, `pre-delay`, `post-delay`, `execution-duration` | `settings` | Override |
| `stream-output`, `max-duration`, `silence-threshold`, `max-idle` | `settings` | Override |
| `run-highlight` | — | Style of the typed command |
| `highlight` | — | `{ color, at }` by output line and column, with `pty` by program line over its colors. Warns with `interactive`. |
| `stderr-color` | `settings` | Warns with `pty` (one stream) |
| `pty` | `false` | PTY capture ([spec_pty.md](spec_pty.md)) |
| `interactive` | `false` | Needs `pty`. A person uses the host terminal ([spec_pty.md](spec_pty.md) → Interactive PTY). |
| `continue-on-error` | `false` | No warning or `--strict` stop on a non-zero exit. Keys that did not play still warn. |
| `normalize-typing` | `false` | Needs `interactive`. Paces host typing at `typing-speed`, drops Backspace fixes. |
| `keys` | — | Needs `pty`, not `interactive`. Entries of `sleep`, `wait`, `type`, or `key` (not `type` with `key`), written in order. `--save-keys` writes them ([spec_pty.md](spec_pty.md#keys-and-timeout) → Keys and timeout). |
| `timeout` | — | Seconds above 0. Stops the command: Ctrl+C in a PTY, the process tree in a pipe, then 2 s more of pipe output. Not a failure unless `keys` were left. Not with `interactive`. |
| `show` | `all` | `all`, `output`, `none` |
| `background` | `false` | See [Background steps](#background-steps) |
| `wait` | — | Needs `background`. Ready text. |
| `wait-timeout` | `30` | Needs `wait`. Seconds above 0. A value above about 24 days waits about 24 days. |
| `keep-output` | `false` | Shows the earlier cast's output. The command runs. |
| `rerun` | `true` | `false` shows the earlier output without running. `--rerun` runs it. See [Recording again](#recording-again). |

| Step | Takes | Error |
|---|---|---|
| `- clear: true` | `name`, `id`, `pre-delay`, `post-delay` | Other keys, `run`, a value other than `true` |
| `- card: ...` | `id`, `pre-delay`, `post-delay` | Other keys, `run`, `clear` |
| `background: true` | `run`, `wait`, `wait-timeout`, `continue-on-error` | Every other key |
| `show: none` | Others | `name`, `run-highlight`, `highlight`, `stderr-color`, `pre-delay`, `post-delay`, `execution-duration`, output-timing keys, `keep-output`, `rerun`, `id` |
| `show: output` | Others | `run-highlight` |

`highlight` values: [spec_highlight.md](spec_highlight.md#pty-output).

### What a step shows

| `show` | Prompt and typing | Output | Time in the cast | For |
|---|---|---|---|---|
| `all` | Yes | Yes | Yes | A command watched while typed |
| `output` | No | Yes | Yes | A banner, or a program already on screen |
| `none` | No | No | None | Preparation: a file, a clone, `cd`, `export` |

A `show: none` step runs as `pre` does, and its state carries. It is not in the cast or outputs file. If it fails without `continue-on-error`, the recording stops even without `--strict`: no cast, `post` runs, the error shows its last lines. The later steps rely on it, and the recording would not show why they fail. A scenario of hidden steps alone is an error.

### Background steps

`background: true` runs a command while the next steps run: a dev server, a watcher, a mock API. Not recorded, no cast time.

```yaml
steps:
  - run: npm run dev
    background: true
    wait: "Local:"          # the next step starts when the output shows this
    wait-timeout: 60        # default 30 seconds
  - curl -s localhost:5173/api/hello
```

| Phase | Behavior |
|---|---|
| Start | As a pipe step with the state so far. Its changes do not carry. stdin closed. |
| Ready | At once, or when stdout or stderr shows `wait`, compared as a `keys` `wait` ([spec_pty.md](spec_pty.md#wait)) |
| Not ready (exits, or `wait-timeout`) | Stops: no cast, `post` runs, exit `1`. With `continue-on-error`, a warning. |
| Stop | After the last step, on an error stop, on Ctrl+C: the whole process tree, before `post`. No graceful stop (a pipe has no Ctrl+C). |
| Exits non-zero | Warning, unless `continue-on-error: true`. With `--strict` after ready, stops before the next step. |

`wait-timeout` defaults to 30 s, not 10, because a server compiles first. A command that ends in `&` warns and names `background: true`. A pipe step waits while the program holds its output: the warning comes after 5 s. A step's `timeout` ends the wait: on Windows it ends the program, elsewhere the program may run on. A PTY closes with its shell and ends the program. With `> log 2>&1 &` it runs on unseen. In cmd, `&` separates commands.

### Clear steps

`- clear: true` writes `ESC [H ESC [2J`, so it works without `TERM`, on every OS, and in the playground. `name` prints a comment at the top. `run: clear` would type, fail without `TERM` in CI, and depend on the host.

### Card steps

A `card` shows text centered on a cleared screen: a title, a heading, an install line.

```yaml
steps:
  - card:
      - "[bold fg:bright-cyan]my-app"
      - "Fast JSON diffs in your terminal"
      - ""
      - "[fg:yellow]npm i -g my-app"
    post-delay: 2.5
  - my-app diff a.json b.json
  - card: "Get it: npm i -g my-app"
```

| Topic | Rule |
|---|---|
| Lines | Text, a list, or a block. Numbers as YAML reads them (`1.10` is `1.1`). `""` or `~` is an empty row. `[style]` prefix, unknown warns. Outer spaces drop. Masked. |
| Window | The shown area: terminal less crop, edges moved by `fit`, plus a blank row or column per side of the largest card. So fit does not grow and crops do not cut it. An outputs entry with its own fit or crop draws as recorded. |
| Still | A bold space in the last cell keeps a PNG or `--at` still centered |
| Time | `post-delay` defaults to 2 s for reading. `pre-delay` first. |
| After | The next shown step starts on a cleared screen. A closing card has no prompt. |
| Errors | Non-text, no text, too wide or too many lines for the terminal or crop, a control character. A `: ` line gets a quoting hint. |

Cards alone make a recording, but clear steps alone are an error. Why a step: a card centers at any size, takes styles, works in every shell, and needs no recording.

### Step ids

`id` names a step for `--at` and an outputs entry's `at`:

```yaml
steps:
  - card: ["[bold]my-app"]
    id: title
  - npm install
  - id: compare
    run: my-app diff a.json b.json
outputs:
  - format: svg              # the demo
  - format: png
    at: compare              # the screen right after the diff, for a preview image
    file: demo-result
```

| Topic | Rule |
|---|---|
| Screen | After a command's output, before `post-delay`. A card or clear step: itself. No cursor. |
| Where | Scenario `--at`, outputs `at`, `--replay`, and `svg` and `png` on a cast via `st:ids` ([spec_cast.md](spec_cast.md)) |
| Syntax | A letter or `_`, then letters, digits, `-`, `_`. Numbers are seconds, `end` (any case) the final screen. Case-sensitive. |
| Errors | Before `pre`: repeats, ids on hidden or background steps, an unknown `at`. On a cast: lists its ids, or asks for seconds without `st:ids`. |

Why not a number or `name`: numbers move and names print text. An id shows nothing.

## Step exit codes

| Outcome | Behavior |
|---|---|
| Exit `0` | Continue |
| Non-zero | Warning, continue |
| Non-zero, `continue-on-error: true` | Continue, with `--strict` too |
| Non-zero with `--strict` | Stop: later steps skip, no cast, `post` runs, exit `1` or the failing `post` code |
| Non-zero `show: none` step | Stop as with `--strict`, with or without it |
| Background step not ready | Stop as with `--strict` |
| Background step exits non-zero after ready | Warning. Stop with `--strict`. |
| `keys` that did not play ([spec_pty.md](spec_pty.md#keys-that-did-not-play)) | Warning. Stop with `--strict` or in a `show: none` step. |
| Fatal error (PTY spawn, output drain timeout) | Stop: no cast, `post` runs, exit `1` or the `post` code ([spec_pty.md](spec_pty.md)) |

`continue-on-error: true` prevents each stop except a fatal error. Without `--strict`, a written cast exits `0`, so one run shows every failure. A `--strict` stop writes no cast, SVG, or mp4, so earlier outputs stay for comparison, and the error shows the step's last lines. A `wait` text and a running background command count like exit codes. Other expected text needs a last `wait` in a PTY step. See [spec_cli.md](spec_cli.md) → Logging and [spec_pre_post.md](spec_pre_post.md).

## Command Environment

Every command gets scenetake's environment with `COLORTERM=truecolor`, which replaces a host value. Tools read hints such as `WT_SESSION` that describe the caller's terminal, so a fixed value keeps the color depth the same. Players and the renderer draw 24-bit color. Override in the command: `COLORTERM= tool` or `$env:COLORTERM = ''; tool`.

**Input.** Pipe steps, `pre`, and `post` have stdin closed, so `read` ends at once, as in CI. A PTY step gets its `keys`, an interactive step the host terminal. Answer a prompt with `pty: true` and `keys`.

## Shell state across steps

Each command runs in its own shell. With bash, zsh, and PowerShell, its state carries to the next command, from the first `pre` to the last `post`. The sh family (sh, dash, ash, ksh, ksh93, mksh) carries the folder and variables:

| Carried | bash | zsh | sh family | PowerShell |
|---|---|---|---|---|
| Folder | `cd`, `pushd` | `cd`, `pushd` | `cd` | `Set-Location` |
| Environment variables, set, changed, or removed | `export`, `unset` | `export`, `unset` | `export`, `unset` | `$env:NAME = ...`, `Remove-Item env:NAME` |
| Shell variables | `NAME=value`, arrays | `NAME=value`, arrays, associative arrays | `NAME=value` | `$name = ...` in the session, and changed `$...Preference` variables |
| Functions | `name() { ...; }`, exported ones stay exported | `name() { ...; }` | not carried | `function Name { ... }` |
| Aliases | `alias name=...` | `alias`, `alias -g`, `alias -s` | not carried | `Set-Alias` |
| Styles | — | `zstyle`, set, changed, or removed | — | — |

So `source .venv/bin/activate`, `nvm use 20`, and `. ./env.ps1` work for later steps.

| Case | Behavior |
|---|---|
| Not carried | Options, traps, jobs, history, directory stack, modules, shell-set variables (`RANDOM`, `SECONDS`, `PIPESTATUS`, `LASTEXITCODE`, `$Matches`). In zsh: login-readonly variables and the other half of a tied pair (bash warns for such a variable). A tied pair made readonly carries without readonly. |
| zsh prompt options | `prompt_subst`, `prompt_bang`, `prompt_percent` carry |
| What carries | The change from a fresh shell (with login files) to the shell at the end, summed. Login-file state never carries. |
| Failed command | Carries (`cd app && false`) |
| Carries nothing | `timeout` stop, `exec`, own EXIT trap, PowerShell terminating error, `exit`, `break` or `continue` outside a loop |
| Background command | Gets the state, returns none |
| Removed folder | Next command starts in `cwd`, with a warning |
| Child shells | Use the caller's `BASH_ENV` and `ZDOTDIR`, see exports only |
| bash aliases | After a step defines one, `expand_aliases` is on and login-file aliases are removed (Git Bash's `node` alias needs a console). zsh always expands. |
| sh family | No functions (dash and ash cannot list them) or aliases (the restore shares line 1). A note says so once. |
| Secrets | Exported secrets mask later output. The state folder is user-only, removed on exit. |
| fish, cmd, nu, tcsh | Fresh shell per command. A note says so once. |

Restore constraints:

- The command text does not change, so error line numbers stay the user's. bash restores through `BASH_ENV`. zsh uses a `ZDOTDIR` whose files read the user's at the top level, because a function makes `typeset` local. A non-login zsh (as on Windows), or a startup file that turns off `rcs`, ends the chain early, and the state is restored there. The sh family, and bash as `sh`, restore on line 1.
- The restore runs after the login files, so macOS `path_helper` cannot move a step's `PATH` back.
- PowerShell runs the command as its own script block, with no `try` or `trap` (either makes `1/0` stop the whole command). The exit code comes from `$?` after the last line. A script of named blocks (`begin`, `process`, `end`) works: `$?` is read at the end of the block that runs last. Errors show the user's lines, except Windows PowerShell `Write-Error` and a cut-off command such as `if (`. `using namespace` works.

### Output encoding on Windows

Each child console has the OEM code page (932 on Japanese Windows). Git and most cross-platform CLIs write UTF-8, while cmd, ping, and PowerShell write the console code page.

| Case | Behavior |
|---|---|
| Pipe, `pre`, `post`, background output | Each line as UTF-8 when valid, else the OEM code page. A leading BOM is skipped. The caller's code page does not matter. |
| `pwsh`, `powershell` | Prefixed with `[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new()`, which keeps emoji. Typing, `running:`, and errors show the original. |
| cmd, Git Bash | No prefix. Characters outside the OEM page are lost. |
| PTY | ConPTY writes UTF-8 |
| Linux, macOS | The .NET default |

## Execution Order

1. Read the YAML, warn on unknown keys, resolve render settings.
2. Validate ([Pre-execution checks](#pre-execution-checks)). Stop on failure.
3. Resolve the shell ([Shell resolution](#shell-resolution)).
4. Run `pre`. State carries from here.
5. Repeat the output checks, the folder included. On failure, run `post` only.
6. Run `steps`: record shown steps, run hidden ones, start background ones, then end background commands.
7. Write the cast with `render` metadata. On failure, skip rendering, run `post`.
8. Render SVG or mp4 ([spec_svg.md](spec_svg.md), [spec_mp4.md](spec_mp4.md)).
9. Run `post`.
10. Report.

### Pre-execution checks

- Value types, terminal size, at least one command, step structure, conflicting step keys.
- Host stdin and stdout for interactive steps ([spec_pty.md](spec_pty.md) → Interactive PTY).
- An existing `cwd` without NUL (the OS cuts at NUL).
- Output paths, with their folder when there is no `pre` ([spec_cli.md](spec_cli.md) → Output Paths).
- ffmpeg, a font, and frame size for mp4 ([spec_mp4.md](spec_mp4.md)).

### Shell resolution

NUL is invalid in shell names and paths.

| Platform | Rule |
|---|---|
| Unix | A missing absolute path without `..` fails early. Names and relative paths stay as written (`$0`) and fail at the first command. A name that matches a file in the current folder is an error, because .NET would start it first. |
| Windows | A missing shell fails early. A path starts that file. pwsh, powershell, cmd, and bash lose trailing dots or spaces. Names search PATH, and bash first searches Git and MSYS in Program Files and local app data. The current folder, relative PATH entries, and ProgramData are skipped, because a cloned repository or another user could plant a shell there that runs before `pre`. WSL bash is never used. |

| Windows file name | Arguments |
|---|---|
| pwsh, powershell | `-Command` |
| cmd | `/c` |
| bash | `-lc` |
| other | `-c` |

## Time per step

After `Written:`, a recording or replay prints where the time goes:

```
Written: basic.cast  (188 events, 16.7s)
   step   time  typing  output  pauses
      1   2.5s     0.5     0.0     2.0  echo "Hello, World!"
      2   2.2s     0.6     0.1     1.5  Name of the step
      3   2.3s     0.7     0.1     1.5  Coloring stdout
      4   2.2s     0.7     0.0     1.5  echo "Wait for 2 seconds..."
      5   2.7s     0.3     1.0     1.4  sleep 2
      6   2.5s     1.0     0.0     1.5  echo "stderr output is red by default" 1>&2
      7   0.9s     0.4     0.0     0.5  echo "Done!"
          1.4s                     1.4  final screen
  total  16.7s     4.2     1.3    11.2
```

| Column | Meaning |
|---|---|
| `step` | Place in `steps` of each shown step. Named by `name`, `run` cut at 60, or a card's first line, masked. |
| `time` | Step start to the next shown step's start. The first step holds the opening pause. |
| `typing` | First character to the command start, Enter included |
| `output` | `execution-duration` for pipes, the command's time for PTY steps |
| `pauses` | The rest: delays, comments, cards, clear steps |
| `total` | The `Written:` length. Parts round down, and leftover tenths go to the largest losses. |

Times are the cast's, before `speed` or `length`. `capture` prints none. A `length` that cannot be kept names the longest steps ([spec_svg.md](spec_svg.md#length)). Why: an author or agent sees what to change.

## Determinism

Each step types from its own random sequence, which `keys` delays also use. The seed is the step as [Recording again](#recording-again) finds it: masked `run`, run mode, `show`, and the count of earlier equal steps. The header `timestamp` is `1700000000` (2023-11-14 UTC).

- Comments, `title`, `render`, `outputs`, non-typing `settings`, `pre`, `post`, quoting, and key order change no typing. One `run` edit changes one step. `typing-speed` and `typing-jitter` scale the same numbers.
- The seed uses masked text, so a guessed secret cannot be checked against the cast. A `run` masked differently per machine types differently. `cwd-as` paths type the same everywhere, home paths do not.
- Instant pipe output is identical for identical output. PTY, interactive, and stream output use wall-clock time, unless recording again keeps them.
- Each step starts on a whole millisecond. Intervals come from rounded absolute times ([spec_cast.md](spec_cast.md) → Event time), so no step shifts later intervals.

## Recording again

PTY timing and changing output (dates, hashes) differ per run. So a recording compares each step with the cast already at its output path:

| The step | What the cast gets |
|---|---|
| Prints the same as in the earlier cast | The earlier events, with their timing |
| Prints something else | This run's events |
| Prints something else, and sets `keep-output: true` | The earlier events, with their timing |
| Is not in the earlier cast (new, or its `run` changed) | This run's events |

An unchanged scenario gives the same cast and SVG, byte for byte.

| Topic | Rule |
|---|---|
| Found by | Masked `run` (any line endings), run mode, and `show`, in order. A moved step keeps its timing. |
| Compared | The output as the cast shows it, masked, colored, joined. New `highlight` or `stderr-color` is a change. `stream-output` pipes compare without colors and CRs, and their `highlight` and `stderr-color` count with the output-timing keys. |
| TUI with `keys` | Same keys and timing compare by screens: before each answered key, on leaving the alternate screen, and at the end. It must also leave the same character sets for later steps ([spec_pty.md](spec_pty.md) → Character sets at the step end). Skipped: a write right after `wait`, 0.5 s after a lone Escape (programs hold it up to 500 ms), and characters typed faster than 0.02 s. Key times go to the outputs file (`keyTicks`, [spec_playground.md](spec_playground.md) → Outputs File). When the earlier cast lacks key times, the new output and its times stay, so a later recording can compare screens. Explicit output reuse still takes precedence. |
| Timing keys | YAML sets prompts, typing, and delays. A changed `execution-duration`, stream key, `normalize-typing`, `timeout`, or keys typing takes this run's timing, as does a keys step once after a version changes key pacing. |
| `keep-output` | The command runs and can fail or stop `--strict`. Earlier colors stay. Instant output takes this run's time. Shows new output, with the reason, for newly masked text, a Windows PTY step that starts elsewhere, or earlier output that leaves other character sets for later steps. |
| `rerun: false` | For slow, paid, or hand-recorded steps. Runs anyway when the cast lacks it, on a new `run`, a first recording, newly masked text, or a ConPTY move. Its `cd`, exports, and files do not happen, and it never fails. `--rerun` runs all (an error with `--replay`). |
| CI | Without a terminal, an interactive step that would run stops the run before `pre`. One kept by `rerun: false` does not. These count as steps that run: a step whose run text holds a secret from `pre`, and one whose earlier output holds newly masked text. |
| Report | `Compared with the earlier cast: 4 of 5 steps printed the same, 1 changed`, then each changed, new, and not-run step |
| Not compared | No cast, no `st:steps`, another terminal size, moved events, or `--save-outputs` / `SCENETAKE_OUTPUTS` (which also turn off `keep-output` and `rerun: false`). Said once. |
| Replay | `--replay` compares and runs nothing. The playground lists `keep-output` and `rerun: false` as not applied. |

The `st:steps` tag ([spec_cast.md](spec_cast.md) → Header), which players ignore:

| Field | Scope |
|---|---|
| Event count, last event position | Cast |
| Hash of the find key, hash of the timing keys | Step |
| Clock-timed output flag | Step |
| First event, event count, start and end ms | Step |
| Send times of compared keys | PTY step with `keys` |

Hashes use masked `run` and `keys`, and typed text only by length, so a hash cannot confirm a guess.

Why:

- **The cast.** It is written and committed every time. The outputs file is optional, holds base64, and is never merged, which would bring back old or unmasked output.
- **`keep-output`, not a pattern.** A pattern needs a regex engine (AOT size) and can change line widths. Fix values at the source when possible: `GIT_AUTHOR_DATE`, `GIT_COMMITTER_DATE`, `TZ`.
- **The author sets `rerun: false`.** Running only changed steps would skip what earlier steps did and print something else without a warning. `--only N` and `--from N` share the gap.
- **Not chosen:** timing PTY output by text (spinners lose speed), rounding to a grid (flips at edges), comparing SVGs (timing looks like change).

## Editor schema

`schema/scenario.schema.json` (JSON Schema draft-07, which editors check in full) lets yaml-language-server editors complete and check scenarios, from this line:

```yaml
# yaml-language-server: $schema=https://raw.githubusercontent.com/guitarrapc/scenetake/v<version>/schema/scenario.schema.json
```

| Topic | Rule |
|---|---|
| Written by | `init`, `capture --save-scenario`, and samples, at the version's tag (a release moves them). The tag gives that version's keys. Comments seed no typing. |
| Marks | Unknown keys, types, ranges, names (theme, window, fit, show, format, key), a step without `run`, keys a special step refuses, `keys` without `pty`, `interactive` without `pty` or with `keys` or `timeout`, `normalize-typing` without `interactive`, `wait` without `background`, `wait-timeout` without `wait`, format-only outputs options (`crf` on GIF, `at` on mp4). |
| Accepts as the binary does | Names in any case, numbers as text, `at` as a number or list, `speed: 2x`, `at: end`, `max-size: 400X300`, `size: 16:9`. Flag conditions apply only when `true`. |
| Stricter | Quoted numbers and booleans everywhere (scenetake refuses them only under `settings` and `render`) |
| Not checked | Files, card width, empty crops, text `speed` above 4, style color names |
| Test | Schema keys and names match the code, each key has a description, all samples, fixtures, and doc blocks pass |

### Agent skill

`skills/scenetake/SKILL.md` tells an AI agent how to make a demo: `init`, record, read warnings, check PNG stills, tune with `--replay`, and pick outputs. An agent cannot watch an SVG, so it uses `png --at`. `npx skills add guitarrapc/scenetake` installs it. It rules out `interactive: true`, which needs a person. The schema and skill are not in the binary.

## Init Template

`scenetake init` writes a UTF-8 starter without a BOM, starting with the schema line. Recorded unchanged, it looks finished:

| Part | Live | Commented out |
|---|---|---|
| `render` | `macos` window with title, gradient `background`, `end-hold` | Theme `fg`, `bg`, font, `fit` |
| `outputs` | An SVG (no ffmpeg) | Light SVG, GIF, mp4 |
| `settings` | Colored `{dir}` prompt | `mask`, `mask-auto` |
| Steps | Title `card`, a named command, stderr example, a `pty: true` step, closing `card` | Highlight, a prompt answered by `keys` and `wait` (live keys could stall the first run), with a note on `interactive` and `--save-keys` |
| `pre`, `post` | — | Examples |

`--shell bash|pwsh|powershell` picks the syntax and writes `shell:`. Without it, pwsh on Windows or `$SHELL` elsewhere, with `shell:` commented. stderr uses `[Console]::Error.WriteLine(...)` or `echo ... 1>&2`, and a comment shows the other.

## Lessons Learned

| Area | Constraint the code does not show |
|---|---|
| Color | Not every Windows Terminal shell has `WT_SESSION`, hence the fixed `COLORTERM` |
| VYaml, AOT | `Dictionary<object, object?>` fails after AOT publish: parse to `object`. Without the kebab-case option, `typing_speed` takes effect. |
| bash 3.2 | `declare -p` without names drops attributes: use `compgen -v` names. Errors of `-c` name one line less. |
| EXIT trap | bash and zsh then wait instead of `exec`. ksh93 errors read `sh[2]:`. |
| sh family | Three quoting styles. Each shell reads its own `set` back. |
| zsh | A tied pair restored with `-r` stops the restore. Bodies need `(qqqq)` quoting (`=command` after a colon). `zstyle` and `typeset -H` must carry. |
| bash | `builtin local name=$value` splits at spaces |
| pwsh | `$null` to a string parameter is `""`: use `[NullString]::Value`. Unix variable names differ by case. |
| Git Bash | Fork emulation orphans children, so pipe stops and background commands use a job object |
