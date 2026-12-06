# Coloring Specification

Status: **Implemented**

## Motivation

Without a TTY, many CLI tools write no ANSI colors, so demos look flat. Declarative coloring keeps demos readable and reproducible without each tool's TTY or color options.

## Scope

In scope: the keys in [Coloring Targets](#coloring-targets), one style grammar for all of them, ranges by `at`, `highlight` on `pty: true` steps ([PTY output](#pty-output)), and warn-and-continue for bad values.

Out of scope:

- Defaults for string-form steps (`- echo "foo"`), and `settings` defaults for `highlight` ranges.
- `stderr-color` on `pty: true` and `highlight` on `interactive: true`. Both warn and do nothing ([spec_pty.md](spec_pty.md)).
- Regex selectors and relative indices (`-1`).
- The terminal theme: `render.theme` in [spec_scenario.md](spec_scenario.md), and [spec_cast.md](spec_cast.md).

## Coloring Targets

| Target | Key | Scope | Applies to |
|---|---|---|---|
| Command output | `highlight` | step | stdout and stderr of a map-form `run` step, in capture order |
| Typed command | `run-highlight` | step | Typed characters only, not prompt, output, or comment |
| stderr fallback | `stderr-color` | settings + step | stderr text without ANSI SGR |
| Step comment | `name` with `[style]` prefix | step | `# ...` line before typing |

Placement and defaults: [spec_scenario.md](spec_scenario.md).

## Style Value Formats

All keys take one style string. A colored region opens with its SGR and closes with `\u001b[0m`, so it does not bleed.

| Name | SGR | Name | SGR |
|---|---|---|---|
| `black` | `30` | `bright-black` (`gray`, `grey`) | `90` |
| `red` | `31` | `bright-red` | `91` |
| `green` | `32` | `bright-green` | `92` |
| `yellow` | `33` | `bright-yellow` | `93` |
| `blue` | `34` | `bright-blue` | `94` |
| `magenta` | `35` | `bright-magenta` | `95` |
| `cyan` | `36` | `bright-cyan` | `96` |
| `white` | `37` | `bright-white` | `97` |

A style string is a token list (separated by spaces, commas, or `+`), a raw SGR literal, or an off value:

| Kind | Forms |
|---|---|
| Style token | `bold`, `underline`, `bright` |
| Foreground | `<name>`, `fg:<name>`, `fg:<0-255>`, `fg:#rrggbb`, `fg:#rgb`, `fg:r,g,b` |
| Background | `bg:<name>`, `bg:<0-255>`, `bg:#rrggbb`, `bg:#rgb`, `bg:r,g,b` |
| SGR literal | `1;31`, `38;5;196`, `48;2;40;40;40`, `\e[1;31m`, `\x1b[1;31m` |
| Off | `none`, `off`, `default`, `reset` |

An index `n` (0..255) writes `38;5;n` or `48;5;n`. True color writes `38;2;r;g;b` or `48;2;r;g;b` (0..255 each). `#rgb` doubles each digit (`#f80` → `#ff8800`). SVG: [spec_svg.md](spec_svg.md).

## Keys and Behavior

### `highlight` (output)

| Field | Required | Description |
|---|---|---|
| `color` | yes | Style string. |
| `at` | yes | Range string or list of them. |

Entries apply in list order. On overlap, the later entry wins.

#### PTY output

On a `pty: true` step, `highlight` colors the output as the program writes it:

- **Lines.** A line ends at LF or CR LF. A lone CR stays in its line: `10%\r99%\r\n` is one line (a pipe step makes it a break). A full-screen program moves the cursor, and a highlight follows what it writes, not screen rows.
- **Columns** count escape sequences, as for a pipe step. So a whole line (`at: "3"`) is the dependable range. The Windows PTY rewrites a program's colors in its own form, so columns of colored output differ from Linux.
- **Program colors.** The style opens again after each color sequence in the range, so program resets do not end it. What it does not set stays the program's (`bg:blue` keeps red text red). After the range, the program's colors come back.
- **Reads.** A style does not close and reopen at read boundaries, so recording again keeps the events of a step that printed the same ([spec_scenario.md](spec_scenario.md) → Recording again).
- **Replay.** The outputs file keeps the output uncolored. `--replay` and the playground color it as the scenario says then.
- **Interactive.** `interactive: true` with `highlight` warns and records without it: a person draws that screen.

### `run-highlight` (typed command)

Optional on map-form `run` steps. Colors only typed characters.

### `stderr-color` (stderr fallback)

- Under `settings` or a step. The step wins. Default `red`.
- stderr that has ANSI SGR stays as-is: the tool's colors win.
- Off values use the normal text color. Tools write ordinary messages to stderr (git branch changes, curl progress, `docker build`), and red makes them look like failures. The README and starter template explain `stderr-color: none`.
- A step's own value with `pty: true` warns and does nothing: a terminal gets one stream. The `settings` value does not warn.

### `name` color prefix

- Form `"[style] text"`. One prefix at the start is parsed. More brackets are literal.
- Default `cyan`. An unknown style warns and falls back to `cyan`.
- `card` lines take the same prefix, without `# ` or a default color. A line without one takes the terminal's foreground. An unknown style warns and leaves it plain ([spec_scenario.md](spec_scenario.md) → Card steps).

## Range Grammar (`at`)

Numbers start at 1. Reverse spans are normalized (`9-5` → `5-9`).

| Form | Meaning |
|---|---|
| `L` | Line `L` |
| `L1-L2` | Lines `L1`..`L2` |
| `L-` | Line `L` to end of output |
| `L:C` | One character |
| `L:C1-C2` | Columns `C1`..`C2` |
| `L:C-` | Column `C` to end of line |
| `L1-L2:C1-C2` | Same columns on each line |
| `L1-L2:C-` | Same start column to end of each line |

```text
at        ::= line_part [ ":" col_part ]
line_part ::= positive_integer
            | positive_integer "-" positive_integer
            | positive_integer "-"
col_part  ::= positive_integer
            | positive_integer "-" positive_integer
            | positive_integer "-"
```

- Columns count the output as written, escape sequences included, so committed scenarios keep their ranges.
- One column is one extended grapheme cluster, the unit typing uses for one key: an emoji (skin tone too), a flag, an accented letter, a kanji. Screen cells were not chosen: every range after Japanese text would move.
- A style never starts or ends inside a character or an escape sequence. Such a change waits for the next character. A color inside a sequence would end it early, and the rest, such as a window title, would show as text that secret masking skipped ([spec_scenario.md](spec_scenario.md) → Masking secrets). A sequence ends where the masker ends it, or at the end of output.
- A streamed step's colored text is cut back into reads by the same rules.

## Validation and Warnings

Coloring errors do not fail the step. scenetake warns on stderr ([spec_cli.md](spec_cli.md)) and continues.

| Case | Result |
|---|---|
| Unknown style string | Skip that color |
| Bad `at` syntax | Skip that `at` |
| Start out of range | Skip that `at` |
| End partly out of range | Color what exists. Warn only when lines are missing |
| Empty `name` text after the prefix | Skip the comment line |

## Example

Position ranges break when a command's layout changes. Deterministic fixture output keeps them stable.

```yaml
steps:
  - run: git status
    run-highlight: "bold bright-cyan"
    highlight:
      - color: yellow
        at: "4"
      - color: "underline fg:#ff8c00 bg:#282828"
        at: "6-10:3-"
```
