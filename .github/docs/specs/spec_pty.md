# PTY Recording Specification

Status: **Implemented**

## Motivation

Some tools turn off color or animation, or do not run, when stdout is not a TTY. A step can set `pty: true` to run its command in a pseudo-terminal. PTY mode is opt-in, so other steps keep predictable pipe capture and declarative highlighting. YAML keys (`pty`, `width`, `height`): [spec_scenario.md](spec_scenario.md).

## Scope

### In scope

| Layer | Responsibility |
|---|---|
| **MiniPty** / **MiniPty.Capture** | Spawn child in PTY, timestamped byte capture ([MiniPty spec](https://github.com/guitarrapc/MiniPty/blob/main/.github/docs/spec.md)) |
| **MiniPty.Console** | Host-terminal attach for interactive steps ([MiniPty Console spec](https://github.com/guitarrapc/MiniPty/blob/main/.github/docs/spec_console.md)) |
| **scenetake** | Map capture chunks to cast `o` events. Shell launch. Failure handling |

### Out of scope (v1)

- Step-level stdin beyond what the shell command provides and what `keys` writes (non-interactive PTY)
- YAML keys beyond those in [spec_scenario.md](spec_scenario.md)
- MiniPty API details: [MiniPty docs](https://github.com/guitarrapc/MiniPty/blob/main/.github/docs/spec_index.md)

## Recording behavior

When a map-form step has `pty: true` (default `false`):

- **Typing.** scenetake records the prompt, typed command, optional `run-highlight`, and Enter as for pipe steps. Typing is a recording effect, not PTY stdin.
- **Geometry and shell.** The PTY is the scenario `width` × `height`. The `run` string goes to the scenario `shell` as for pipe steps (`bash -lc`, `pwsh -Command`, `cmd /c`).
- **Environment.** The child gets `COLORTERM=truecolor` in place of any host value ([spec_scenario.md](spec_scenario.md) → Command Environment). The child sees scenetake's PTY, so host hints such as `WT_SESSION` say nothing about what the recording can show. On Unix the child gets `TERM=xterm-256color`, also when scenetake has no `TERM`, as in a container.
- **Merged output.** stdout and stderr are one stream, so `stderr-color` warns and does nothing. `highlight` colors by the lines the program writes, over its colors ([spec_highlight.md](spec_highlight.md#pty-output) → PTY output). An `interactive: true` step with `highlight` warns and records without it.
- **Timing.** Output is read while the child runs. With stream emit on, `o` events use `command_start + chunk_time` ([spec_scenario.md](spec_scenario.md) → Output timing). With it off, chunks merge by the startup-offset rules. scenetake can shift all chunk times earlier, so the first output appears no later than in a pipe step (`execution-duration`). Spacing between chunks is not scaled unless stream emit and `max-duration` are set.
- **Raw bytes.** No newline normalization, also with `highlight`. Startup cleanup and cleanup after an alternate-screen exit are filtered, so PTY steps compose with pipe steps.
- **No fallback.** If a PTY cannot be created, the run fails. scenetake does not fall back to pipes.

Rendering is separate: [spec_svg.md](spec_svg.md). OS notes: [MiniPty pty_crossplatform.md](https://github.com/guitarrapc/MiniPty/blob/main/.github/docs/references/pty_crossplatform.md).

### Screen-state continuity

Shell startup must not clear the output of earlier steps. Before the first meaningful output of every PTY step, the first included, scenetake removes:

- Screen erase (`CSI 2 J`, `CSI J`, `CSI 0 J`, `CSI 1 J`; a program's `CSI 2 J` on Windows stays, see "A program's own clear stays" below), cursor home and position (`CSI H`, `CSI row;col H`, `CSI row;col f`), and `CSI 6 n`.
- Cursor visibility changes, SGR reset, and ConPTY, focus, and bracketed-paste private modes.
- OSC title updates. An OSC ends at BEL, CAN, SUB, `ESC \`, or before the ESC of another sequence.
- On Windows, line breaks and tabs, because ConPTY writes some of its own. Off Windows they are the command's and stay, such as the room inline fzf makes for its list.

The cast also drops later non-color OSC sequences ([spec_cast.md](spec_cast.md) → Sequences left out). ConPTY can send the shell's path as a title.

The leading phase ends at printable output, at alternate-screen entry (`?1049`, `?1047`, `?47`), at a program's whole-screen erase in a non-interactive Windows step (below), or after 4096 bytes. Alternate-screen entry and exit stay. Right after the exit, scenetake removes the main-screen cleanup: cursor home, line erase, blank lines, cursor visibility, SGR reset, private modes. The viewer then returns to the earlier history. A private-mode toggle such as `?12h` before the erases does not end this phase. Character sets (`ESC ( 0`, `ESC ( B`, SO, SI) stay in every phase. A designation is three bytes.

**ConPTY starts at the recording's cursor.** Non-interactive Windows steps use `PSEUDOCONSOLE_INHERIT_CURSOR`. Before the child starts, scenetake sends a cursor position report from a replay of the recording so far. Without it, ConPTY starts at row 1 with an empty screen, and its `\r` redraws overwrite earlier output. Unix PTYs have no screen model ([Cursor queries](#cursor-queries)). Interactive steps send no report, because the host terminal's cursor can differ from the recording's.

**A program's own clear stays.** ConPTY that starts at the recording's cursor sends no erase of its own, so in a non-interactive Windows step a whole-screen erase (`CSI 2 J`) before any text is the program's. It ends the leading phase and stays, with what follows. A program that runs its own ConPTY without an inherited cursor, such as a .NET TUI host, starts with one, and its later cursor positions count from row 1 of the cleared screen. When the erase went, the line it printed after its alternate screen landed over the comment and the typed command. ConPTY sends `Clear-Host` as a cursor home and line erases, not as this erase, so it still leaves earlier steps on screen. Interactive steps, whose ConPTY erases the screen when it starts, and Unix PTYs are unchanged.

**ConPTY's redraw.** After any alternate screen, ConPTY draws every row of the main screen again: the text it knows, `CSI K` on each row, and a closing cursor position. Text the program printed after it left the alternate screen comes only there, such as fzf's picked line or Copilot CLI's summary. ConPTY knows only its own step's drawing, so other rows are blank to it. Therefore:

- The text stays, with its colors, where the removed positions and line breaks put it. The closing cursor position stays.
- The erases (`CSI K`, `CSI J`, `CSI X`) and line breaks after the last text go, because they would clear earlier steps' rows.
- Uncolored spaces that start a row become `CSI n C`, so they do not cover text above, such as a `$ ` prompt. A row of such spaces alone goes. A redraw without text goes.
- A read that ends in the text is held until the closing cursor position. If the stream ends first, the held bytes go out when the step ends. The cleanup gives up after 4096 bytes.
- Off Windows nothing redraws. An alternate screen with nothing drawn on it has no cleanup after it: dialog leaves it at once and draws its output on the main screen.

**The next step starts on the line the main screen left.** The next comment line and prompt go on a new line when the output did not end with a line break. After an alternate screen, the main screen's line decides, so `(END)` from `less` gives no blank line. Only the last 4096 characters are read for this.

**Character sets at the step end.** A Windows PTY step ends in ASCII: when its output leaves another set in GL, the step ends with SI. When it leaves a set other than ASCII in G0, the step ends with `ESC ( B`. ConPTY sends SI only before the next plain character, so a program that ends with soft font characters leaves G1 in GL. DEC line drawing does not: ConPTY sends it as Unicode ([spec_svg.md](spec_svg.md) → DEC line drawing). ConPTY also passes the G0 designation of a soft font it dropped, but not the program's `ESC ( B` after it ([spec_svg.md](spec_svg.md) → Soft fonts). Each step has a ConPTY of its own, and scenetake writes the next comment, prompt, and command itself, so without the reset they draw in that set. A terminal that runs one ConPTY for a whole session gets the SI before the shell's prompt.

- What counts follows the renderer: SO, SI, LS2, LS3, designations of G0 (with intermediates, as in `ESC ( SP @`), and RIS. The text of DCS, OSC, SOS, PM, and APC strings is skipped. A string ends at ST, BEL, CAN, SUB, or the ESC of another sequence.
- The outputs file stores the reset with the output, so `--replay` ends the same way.
- Recording again compares the set a step leaves in GL, which later text draws with and its screens do not show. The renderer decides it: SO with ASCII in G1 leaves ASCII, and line drawing, a soft font, and an unloaded font name are each another set. A `keys` step whose screens match but whose set differs is recorded again, and `keep-output` shows the new output with a note. A cast from before this reset has no SI, so such a step takes the new output once. A `rerun: false` step does not run, so it keeps its earlier output, without the reset, until `--rerun`.
- Off Windows the bytes are the program's and stay as they are, as a terminal would get them.

### Lines that wrap on the last row

On Windows, a line that runs past the last column of the last row comes from ConPTY in two parts. Between them are a line break, a cursor move back to the end of the row that scrolled up, and that row's last character again. On 80 × 24, `…abcdef…` arrives as `…abc\r\n ESC[23;80H cdef…`. Above the last row the line is as written.

scenetake joins the line before masking, `cwd-as`, `highlight`, the cast, the outputs file, and `wait` read it. Masking ends a run of text at a line break and at a cursor move. Without the join, a wrapped token or path is not masked.

- The picture is the same. scenetake joins only when, on a screen of the recording's size, the cursor waits to wrap on the last row and a character follows. Colors, hyperlinks, and cursor visibility between the parts stay.
- Ordinary and interactive PTY steps on Windows, main screen only. Not in a replay: the outputs file has the joined line.
- Not chosen: teaching the masker ConPTY's sequence. It fixes masking only, and a shorter stand-in would leave the cursor move pointing at another row.

### Cursor queries

A program that draws below the current line, such as inline fzf (`--height`) or prompt_toolkit, asks for the cursor (`CSI 6 n`). A Unix PTY has no screen to answer, and fzf then takes the step's keys as the answer and loses them.

- **Where.** Off Windows, in a `pty: true` step with `keys` or `timeout`, `show: none` included. A step without either cannot write to the program.
- **What.** `CSI 6 n` gets the row and column of the recording's cursor after the typed command, moved by the output the cast keeps. `CSI 5 n` gets yes. Other queries get no answer, because an answer could claim what the recording cannot draw, or fix a theme that a render changes.
- **Cast.** It keeps no answer.

### Keys and timeout

A TUI often runs until a key ends it, and a demo often needs a menu choice. A non-interactive PTY step can script both, so the recording needs no person and is the same on every run.

```yaml
- run: btop
  pty: true
  timeout: 10          # safety net: stop it if the keys did not
  keys:
    - wait: "CPU"      # let it draw
      key: down
    - sleep: 1
      type: "q"
```

#### `keys` entries

| Entry key | Value | Action |
|---|---|---|
| `sleep` | Seconds, 0 or more | Waits |
| `wait` | Text (a number is text too) | Waits until the output shows the text ([`wait`](#wait)) |
| `type` | Text (a number is text too) | Writes it a character at a time at the step's `typing-speed` and `typing-jitter`. A line break is Enter. |
| `key` | A [key name](#key-names) | Writes that key |

- Entries run in order. Times count from the command's start, and after a `wait` from when its text appeared.
- An entry holds at least one of the four, not both `type` and `key`. In an entry, `sleep` runs first, then `wait`, then `type` or `key`.
- A `wait` right after typed text waits one typing delay.
- Writing stops when the command exits. Keys left over are dropped without a message. A `wait` left over is reported ([Keys that did not play](#keys-that-did-not-play)).

#### Pause before a key

A viewer needs time to see what a key did. Without a pause, a menu shows for milliseconds.

- A `key`, and typed text after a key or a `wait`, waits 0.5 s after the action before it.
- A `sleep` after that action replaces the pause. It can be in the key's entry or in an entry of its own. `sleep: 0` skips the pause.
- A `sleep` before a `wait` comes before the wait, so a key right after the wait still pauses 0.5 s.
- After typed text, the pause adds to one typing delay. Typed text after typed text gets no pause.
- The pause does not change the step's random typing sequence.
- A short `timeout` can expire before a pending key. `--strict` reports that.
- Not chosen: a README note or a warning. Both leave the default wrong for a demo.

#### `wait`

Start-up time differs on each machine. A `wait` goes on as soon as the program shows the text, so no `sleep` must fit the slowest machine.

- **Where it looks.** In the output since the previous key, since the text the previous `wait` matched, or since the command started. Two waits for the same prompt find two prompts. Echoed keys are output too, so wait for text the keys do not type.
- **On the screen too.** A full-screen program draws only what changes: vim writes a typed word a letter at a time between cursor codes. A wait also finds text that the screen shows, when part of it was drawn since the previous match, or since the last key. Text already on the screen at the previous match does not count, also after a scroll.
- **One wait per prompt.** A prompt drawn after the previous wait and answered with no `wait` of its own still counts for the next wait. Give each prompt with the same text its own `wait`.
- **How it compares.** Escape sequences are left out. Line breaks, cursor moves, runs of spaces, and row ends count as one space. Spaces at the ends of the text do not count, because a terminal can draw a space by moving the cursor. Otherwise exact, case included.
- **How long.** Until the `timeout`, or 10 seconds in a step without one. Then stderr shows `Warning: step N keys entry M waited 10 s for "text" and goes on without it`, and the next entry runs. Where the recording is not kept anyway ([Keys that did not play](#keys-that-did-not-play)), the wait that gives up stops the command instead.
- **At the end.** A command can exit before its last line is read, so open waits are judged on the output read to its end.

#### Keys that did not play

A step's exit code does not show that its keys did not play: a timeout stop counts as 0, and a TUI often exits 0.

| What happened | Message, after `step N` |
|---|---|
| A `wait` was open at the timeout | `keys entry M waited for "text" until the timeout (5 s), and the output did not show it` |
| The timeout came before an entry played, such as after a long `sleep` | `keys entry M was not played before the timeout (5 s)` |
| The command ended, and a `wait` did not find its text | `keys entry M waited for "text", and the command ended before its output showed it` |
| A `wait` gave up after its 10 seconds, where that stops the command | `keys entry M waited 10 s for "text", and the output did not show it` |

| Case | Result |
|---|---|
| Default | `Warning: step N ...`. The recording goes on. |
| `--strict` | `Error: --strict stopped at step N: <message>: <command>`, then the screen as it was when the keys stopped, because no cast is written. A non-zero exit is reported by its code instead. |
| `show: none` step | `Error: step N (show: none) <message>: <command>`. Stops the recording, also without `--strict`. |
| `continue-on-error: true` | A warning in both cases. |
| `--replay` | No keys play, so no check. |

Not a problem: keys left over when the command ended by itself, and a timeout after every key played.

#### Key names

Names ignore case. Each sends the bytes xterm sends. After a program turns application cursor mode on (`CSI ? 1 h`), the arrows, `home`, and `end` use the `ESC O` form until it turns the mode off. terminfo programs need that form (`kcud1` of `xterm-256color` is `ESC O B`). On Windows ConPTY passes the keys as written to a program that reads VT input, such as less in Git Bash. `type` writes characters as they are.

| Key name | Bytes sent |
|---|---|
| `enter` (`return`) | CR (`0x0D`) |
| `tab` | HT (`0x09`) |
| `space` | A space (`0x20`) |
| `backspace` | DEL (`0x7F`) |
| `escape` (`esc`) | ESC (`0x1B`) |
| `up`, `down`, `right`, `left` | `ESC [ A`, `ESC [ B`, `ESC [ C`, `ESC [ D`, and `ESC O` with the same letter in application cursor mode |
| `home`, `end` | `ESC [ H`, `ESC [ F`, and `ESC O` with the same letter in application cursor mode |
| `page-up` (`pageup`), `page-down` (`pagedown`) | `ESC [ 5 ~`, `ESC [ 6 ~` |
| `insert`, `delete` | `ESC [ 2 ~`, `ESC [ 3 ~` |
| `f1`–`f4` | `ESC O P`, `ESC O Q`, `ESC O R`, `ESC O S` |
| `f5`–`f12` | `ESC [ 15 ~`, `ESC [ 17 ~`, `ESC [ 18 ~`, `ESC [ 19 ~`, `ESC [ 20 ~`, `ESC [ 21 ~`, `ESC [ 23 ~`, `ESC [ 24 ~` |
| `ctrl+` and a letter | The control character: `ctrl+a` is `0x01`, `ctrl+c` is `0x03`, `ctrl+z` is `0x1A` |
| `alt+` and one printable ASCII character | ESC, then the character |

#### `timeout`

Seconds from the command's start, above 0. When the command still runs then:

| Step | At the timeout | If it still runs |
|---|---|---|
| PTY | Ctrl+C, so a TUI can leave the alternate screen. On Linux the cast keeps the `^C` echo. | SIGTERM after 2 seconds, ended 1 second after that |
| Pipe | Its process tree ends. On Windows a job object also ends a child whose parent exited, such as Git Bash's child under the EXIT trap that shell state sets. | — |

stderr shows `stopped after N s (timeout)`. The author asked for it, so the exit code (130, or a signal's) is recorded as 0 and `--strict` goes on, unless keys did not play.

#### Errors

Each of these stops the run before `pre`, so a typo does not cost a recording.

| Scenario | Error |
|---|---|
| `keys` without `pty: true` | `Step N key 'keys' requires 'pty: true'` |
| `keys` or `timeout` with `interactive: true` | `Step N key 'keys' does not apply to 'interactive: true'` (or `'timeout'`) |
| `timeout` that is not a number above 0 | `Step N key 'timeout' must be a number of seconds above 0` |
| `keys` that is not a list | `Step N key 'keys' must be a list` |
| An entry that is not a mapping | `Step N keys entry M must be a mapping with 'sleep', 'wait', 'type', or 'key'` |
| An entry with none of `sleep`, `wait`, `type`, `key` | `Step N keys entry M needs 'sleep', 'wait', 'type', or 'key'` |
| An entry with both `type` and `key` | `Step N keys entry M has both 'type' and 'key'` |
| A negative or non-numeric `sleep` | `Step N keys entry M 'sleep' must be a number of seconds` |
| A `wait` of only spaces and line breaks, or a list or mapping | `Step N keys entry M 'wait' must be text the program prints` |
| An empty `type`, or a list or mapping | `Step N keys entry M 'type' must be text to type` |
| An unknown key name | `Step N keys entry M has an unknown key 'x'` |

An unknown key in an entry, such as `slep`, is a warning like other unknown keys.

#### Recording, cast, and playground

- A step with `keys` or `timeout` reads the PTY itself while it writes keys. Other PTY steps keep MiniPty.Capture, which joins bursts differently. Startup cleanup, the ConPTY cursor report, and output timing are the same for both.
- Keys are input, so the cast has no event for them.
- The playground plays the outputs file and writes, waits for, and stops nothing. Later steps type as on the CLI, because each step has its own typing sequence ([spec_scenario.md](spec_scenario.md) → Determinism). A `wait` draws no typing delay.

### Interactive PTY (`interactive: true`)

With `pty: true` and `interactive: true`, a person types into the program. `scenetake capture --interactive` records one such step without a file ([spec_cli.md](spec_cli.md) → Capture).

- **Host terminal.** stdin and stdout must not be redirected. scenetake checks this before `pre` when an interactive step will run. A replay does not run it. A `rerun: false` step that the earlier cast has does not run it either, except with `--save-outputs` or `SCENETAKE_OUTPUTS`, which turn the earlier cast off. MiniPty.Console attaches the host console until the child exits. On Windows the output pump must start before console input attaches, or the session can stall.
- **Output.** The prompt and typed command are recorded first. PTY output goes to host stdout live. On Unix scenetake writes `\r\n` after detach, so the shell prompt aligns.
- **Plain VT input on Windows.** scenetake leaves ConPTY's win32-input-mode request (`CSI ? 9001 h`/`l`) out of the host's output. Passed on, the console grants it, and a click or focus report reaches the program as keys that start with Esc: fzf quits. The cast keeps the request.
- **Wall-clock times.** Chunks keep their arrival times, so animations replay at real speed. No startup-offset compress, burst merge, idle collapse, `stream-output`, or `max-duration` applies.
- **Fixed geometry.** The PTY keeps the scenario size, not the host size. At the host size vim addresses rows past the cast height, and the replay breaks.
- **`normalize-typing: true`** (needs `interactive: true`). Each keystroke opens an echo window of about 450 ms. Short printable echoes in it are retimed at `typing-speed`, with raw bytes kept. Chunks with escape sequences, or long ones, pass. Echoes that Backspace later erased are left out, and only then are echoes matched to keys, because echoes can share writes with animation frames. Gaps above `silence-threshold` (`2.0` s) shrink to `max-idle` (`0.2` s). It covers typing at the line end and Backspace, not vim normal-mode edits (`x`, `dd`).
- **Status on stderr.** The attach note and, with `--verbose`, chunk and input counts go to stderr, apart from the PTY output.
- **Input log.** Keys are logged only to match echoes, never put in the cast. On Unix, keys typed with echo off and canonical mode on (a password) are not logged. Echo off alone does not mark a password, because vim and line editors turn off both. Masked prompts that use raw mode are not recognized. Windows reports no input mode and logs every key.

| Condition | Behavior |
|---|---|
| `interactive: true` without `pty: true` | Scenario error before `pre` |
| `normalize-typing: true` without `interactive: true` | Scenario error before `pre` |
| Host stdin or stdout redirected | Error before `pre`, exit 1 |
| PTY not supported | Fatal error |

### Saving the keys of an interactive step (`--save-keys`)

An interactive step needs a person on every recording. `scenetake --save-keys FILE scenario.yaml` writes the typed keys as `keys` entries, so the step can replay with no one there.

```yaml
# Keys typed in the interactive steps of demo.yaml, saved by scenetake --save-keys.
# To replay a step without a person, replace 'interactive: true' in that step with its 'keys'
# below, and remove 'normalize-typing'. Each 'type' replays at the step's typing-speed.
# Where a program takes a varying time, a 'wait' for text it prints is steadier than a 'sleep'.

steps:
  # step 2
  - run: "vim README.md"
    pty: true
    keys:
      - sleep: 1.2
        type: "Go"
      - sleep: 0.8
        type: "Edited with scenetake"
      - key: escape
      - sleep: 0.6
        type: ":wq\n"
```

- **Own file.** scenetake never rewrites a scenario a person wrote: that loses comments and layout, and a flow mapping has no line for `keys`. The author moves the keys into the step. They belong in the scenario, because the playground reads only the scenario and the outputs file.
- **How keys become entries.**

  | Typed | Entry |
  |---|---|
  | Characters with less than 0.5 s between them | One `type`. The replay types it at the step's `typing-speed`, so uneven typing evens out. |
  | Enter right after them | A line break that ends the `type` |
  | A key from the key table, and Enter after a pause | One `key` |
  | A pause | A `sleep` on the next entry, to 0.1 s. After typed text it is one typing delay shorter. A key that came at once, also after typed text, and typed text that came at once after a key get `sleep: 0.0` ([Pause before a key](#pause-before-a-key)). |
  | Input without a key name: mouse reports, and keys with modifiers outside the key table, such as Ctrl+Up or Shift+Tab | A comment `not saved: ...` in its place |
  | Terminal answers to the program's queries, focus events, and bracketed paste markers | Nothing. The person did not type them. |

- **Input forms.** xterm bytes and win32-input-mode records read as the same key names.
- **Passwords.** On Unix, password keys are not saved, and a comment marks them. Add a `type` after a `wait` for the prompt: typed earlier, it arrives before echo is off and shows. On Windows every key is saved, and the header says a password can be in it.
- **Capture.** `capture --interactive --save-scenario FILE` puts the keys in place of `interactive: true` when every operation can be saved. A click, an unsupported key, a paste, or a hidden password keeps the step interactive. Edits to FILE during the session are kept. On Windows it warns that keys can include passwords.
- **When.** After the steps, before the cast. It is written also when `--strict` or a failing step stops the recording, because the person's session is the part that is hard to repeat. A failure to write fails the run (exit 1) after the other outputs.

| Condition | Behavior |
|---|---|
| No interactive step | Error before `pre`: `--save-keys saves the keys typed in 'interactive: true' steps, and this scenario has none.` |
| FILE is the scenario or another output | Error before `pre` |
| `capture` | `unknown option`. With `--interactive --save-scenario`, keys go into that scenario |
| No keys typed in a step | A comment, no `keys` |
| No interactive step ran | No file, a warning |

## Platform support

| OS | Backend | Minimum |
|---|---|---|
| Windows | ConPTY (`CreatePseudoConsole`) | Windows 10 1809+, Windows 11 |
| Linux | `openpty` + `fork` + `execvp` | Common glibc/musl targets |
| macOS | `openpty` + `fork` + `execvp` | Supported runners |
| FreeBSD | `openpty` + `fork` + `execvp` | `libutil` + BSD `TIOCSCTTY` |

A pipe is **not** a PTY. TUI tools (`matrix`, `vim`) require `pty: true` on Windows. ConPTY rewrites soft-font sequences (DECDLD to G1 with SO/SI) and answers device queries with soft-font support, which Unix PTYs do not ([spec_svg.md](spec_svg.md) → Soft fonts).

## Failure behavior

PTY steps follow the pipe-step exit-code rules ([spec_scenario.md](spec_scenario.md) → Step exit codes).

| Condition | Behavior |
|---|---|
| Child non-zero exit | Warning. Recording continues. Exit `0` |
| PTY spawn / ConPTY / `openpty` failure | Fatal error |
| Output drain timeout | Fatal error |
| Interactive step on non-TTY host | Error before `pre`, exit 1 ([Interactive PTY](#interactive-pty-interactive-true)) |
| Cancel during interactive attach | Host terminal restored. Scenario aborts if interrupted |

A fatal error writes no cast, runs `post`, and exits `1`, or with the failing `post` command's code ([spec_pre_post.md](spec_pre_post.md)).

## Verification

Filter tests cut input between any two reads. Integration tests need `SCENETAKE_BIN`. Interactive capture has no CI test, because it needs the host terminal. On Windows MSYS bash echoes keys typed ahead only when `read` reads them. A `wait` fixture therefore reads once before the prompt to catch keys that came too early.
