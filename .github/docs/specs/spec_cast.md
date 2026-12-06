# Cast Output Specification

Status: **Implemented**

## Motivation

The `.cast` file is the canonical artifact: README embeds, agg GIFs, the built-in SVG, and `asciinema play` all use it. [asciicast v3](https://docs.asciinema.org/manual/asciicast/v3/) keeps it compatible with current asciinema tools.

## Scope

The header, the events, and what the cast records. Rendering, YAML keys, coloring, and `pre` / `post` are in [spec_svg.md](spec_svg.md), [spec_scenario.md](spec_scenario.md), [spec_highlight.md](spec_highlight.md), and [spec_pre_post.md](spec_pre_post.md).

## Version Policy

| Direction | Versions | Notes |
|---|---|---|
| Write (scenario path) | v3 only | No v2 output. |
| Read (`svg` subcommand) | v2, v3 | v1 and unknown versions are rejected. |

## Header

Every cast from the scenario path has the render metadata, also without SVG output. Values come from scenario `render:` with CLI overrides ([spec_scenario.md](spec_scenario.md) → `render`).

```json
{
  "version": 3,
  "term": {
    "cols": 80,
    "rows": 24,
    "type": "xterm-256color",
    "theme": { "fg": "#d0d0d0", "bg": "#282c34", "palette": "..." }
  },
  "timestamp": 1700000000,
  "title": "My Demo",
  "env": { "SHELL": "bash" },
  "tags": ["st:font-size=16", "st:font-family=ui-monospace, \"Cascadia Mono\", monospace"]
}
```

| Field | Value |
|---|---|
| `version` | `3` |
| `term.cols`, `term.rows` | scenario `width`, `height`, each `1`–`512`. |
| `term.type` | `xterm-256color`, for `TERM`. |
| `term.theme` | Resolved hex, from `render.theme` or the CLI preset. |
| `timestamp` | Always `1700000000`, so an edit never changes it ([spec_scenario.md](spec_scenario.md) → Determinism). |
| `title` | scenario `title`. May be empty. |
| `env.SHELL` | The shell's file name without folder and `.exe` (`bash`, `pwsh`), also for a path. The folder is often under the user's home. |
| `tags` | `st:` tags below. Other tools ignore them. |

| Tag | Written |
|---|---|
| `st:font-size=N`, `st:font-family=…` | Always. `st:font-family` accepts up to 16 families. A test checks that the default stack (11) passes. |
| `st:window=macos\|windows` | With window chrome. |
| `st:window-title=…` | When set. Without it, the title bar shows `title`. |
| `st:background=#rrggbb …` | When set. Colors only, never an image file. |
| `st:margin=N`, `st:padding=N`, `st:opacity=N`, `st:blur=N`, `st:loop=true\|false`, `st:end-hold=N`, `st:fade-out=N`, `st:length=N` | When set. |
| `st:speed=N` | When set and not 1. |
| `st:fit=height\|width\|both` | When set and not `height`. |
| `st:crop-top=N`, `st:crop-bottom=N`, `st:crop-left=N`, `st:crop-right=N` | When set and above 0. |
| `st:steps=…` | Every scenario recording. Not render metadata. See below. |
| `st:ids=…` | When steps have an `id`. See below. |

Events keep the recorded times at any `st:speed` or `st:length`, so a player that ignores the tags plays the recording as it was.

| Tag | Holds | Read by |
|---|---|---|
| `st:steps` | The event count and where the last event is. Per step: a hash of the masked `run` text and kind, a hash of the output-timing keys, `c` or `d` (clock-timed output or not), first event and event count, start and end in milliseconds. A PTY step with `keys` adds the key times from its start at which screens are compared (`:512,1530`, or `:` for none). | The next recording to the same file ([spec_scenario.md](spec_scenario.md#recording-again) → Recording again). Rendering ignores it. |
| `st:ids` | Each id and its moment in whole ms: `st:ids=title:700 compare:4560`. The moment is where the output ends, a card shows, or a clear step clears. It is rounded up, so never before the step's last event. | `--at` with an id, also on a cast alone ([spec_scenario.md](spec_scenario.md) → Step ids). |

Wherever a cast is read: a v2 header gives only `width`, `height`, and `theme`. An invalid `st:` render tag warns once and uses its default. An invalid `theme` color, or a palette that is not 16 colors, uses the defaults without a warning. A missing or out-of-range terminal size is an error.

## Event Stream

| Code | When | Notes |
|---|---|---|
| `o` | Output | Prompt, typed text, command output, styled comments. |
| `r` | Resize | From scenario content. Data `"{cols}x{rows}"`. |
| `m` | Step marker | Before the `name` comment of a step with `name`. Plain label. |
| `x` | Session end | Always last. Data `"0"`, whatever the step exit codes. |
| `i` | Never written | |

On read, a JSON escape that spells a code (such as `o`) is an unknown code.

### Event time

| Direction | Event time |
|---|---|
| v3 write | Seconds since the previous event, rounded to 1ms. The rounding error carries forward, so the intervals sum to the absolute time rounded to 1ms. A fractional-ms shift can change an interval by 1ms. |
| v2 read | Absolute seconds from session start. |
| v3 read | The sum of intervals. Comment lines (`# ...`) are ignored. |

### Sequences left out

`o` events leave out every OSC except color OSCs (`4`, `5`, `10`–`19`, `104`, `105`, `110`–`119`). An OSC runs from `ESC ]` to `BEL` or `ESC \`, or to CAN, SUB, or another ESC. OSCs draw no text, but some show details of the machine:

| OSC | Carries |
|---|---|
| `0`, `1`, `2` (titles) | ConPTY sets the title to the shell's full path. Vim puts the edited file's folder in it. |
| `7`, `9;9` (working directory) | Host name and folder, from shells set up for Windows Terminal, VS Code, and others. |
| `133`, `633` (shell integration) | Prompt marks, and in VS Code's form the working directory. |
| `8` (hyperlinks) | The link target, such as `file://host/home/user/…` from `ls --hyperlink`. The link text stays. |
| `52` (clipboard) | Clipboard content. |

An OSC can span events. One still open at the step end is removed up to there. Empty events go, except the final one, which keeps the length. Only 7-bit sequences count. Visible output, also `pwd` and paths in prompts, stays.

### Recording boundary

| Phase | In cast? |
|---|---|
| `pre` | No. Output shows in the CLI only. |
| `steps` | Yes: typing, command output, markers, comments. |
| `post` | No. It runs last. |

## External Tool Compatibility

- [agg](https://docs.asciinema.org/manual/agg/) needs **1.6.0 or later** for v3. Older releases and the `kayvan/agg` image (1.4.0) read only v2, so use `ghcr.io/asciinema/agg`. v2 fields (`width`, `height`) on a v3 file do not help: old agg still misreads the intervals.
- Docker Desktop with WSL2 can corrupt a GIF that agg writes to a Windows bind mount. Write it in the container and use `docker cp`.
