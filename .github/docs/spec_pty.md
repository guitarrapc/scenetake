# PTY Recording Specification

Status: **Implemented**

## Motivation

Some tools disable color or animation, or refuse to run, when stdout is not a TTY. A scenario step can enable pseudo-terminal capture for commands that need a terminal session. Other steps retain pipe capture.

PTY mode stays opt-in so ordinary steps keep predictable pipe-based stdout/stderr capture and declarative highlighting. YAML keys (`pty`, `width`, `height`): [spec_scenario.md](spec_scenario.md).

## Scope

### In scope

| Layer | Responsibility |
|---|---|
| **MiniPty** / **MiniPty.Capture** | Spawn child in PTY, timestamped byte capture ([MiniPty spec](https://github.com/guitarrapc/MiniPty/blob/main/.github/docs/spec.md)) |
| **MiniPty.Console** | Host-terminal attach for interactive `pty: true` steps ([MiniPty Console spec](https://github.com/guitarrapc/MiniPty/blob/main/.github/docs/spec_console.md)) |
| **scenetake** | Map capture chunks to cast `o` events. Shell launch. Failure handling |

### Out of scope (v1)

- Step-level stdin beyond what the shell command provides and what `keys` writes (non-interactive PTY)
- Waiting for output before a key, as `expect` does. `keys` waits for time only.
- YAML keys beyond those defined in [spec_scenario.md](spec_scenario.md)
- MiniPty library API details — [MiniPty docs](https://github.com/guitarrapc/MiniPty/blob/main/.github/docs/spec_index.md)

## Recording behavior

When a map-form step has `pty: true` (default `false`):

- **Simulated typing** — scenetake emits the same prompt, per-character typed command, optional `run-highlight`, and synthetic Enter used by non-PTY steps before the PTY output begins. The command is still executed as a PTY shell command. Typing is a recording effect, not PTY stdin.
- **PTY geometry** — uses scenario `width` × `height` (same as cast header terminal size).
- **Shell interpretation** — the `run` string is passed to the scenario `shell` the same way as non-PTY execution (`pwsh -Command`, `cmd /c`, `bash -lc`, etc.). PTY does not bypass the shell.
- **Color environment** — the PTY child gets `COLORTERM=truecolor` like every scenario command, replacing any host value ([spec_scenario.md](spec_scenario.md) → Command Environment). The child sees scenetake's PTY, not the host terminal, so host hints such as `WT_SESSION` say nothing about what the recording can show. On Unix MiniPty sets `TERM=xterm-256color` for the child, also when scenetake's own environment has no `TERM`, as in a container: curses tools such as `sl` start there without one.
- **Merged output** — stdout and stderr are one byte stream, so a step's `stderr-color` warns and does nothing. `highlight` colors the output by the lines the program writes, over its own colors, and keeps its carriage returns ([spec_highlight.md](spec_highlight.md#pty-output) → PTY output). An `interactive: true` step takes no `highlight`: it warns and records the step without it.
- **Timestamped chunks** — output is read while the child runs. Cast `o` events use `command_start + chunk_time` on the scenario timeline when stream emit is enabled (see [spec_scenario.md](spec_scenario.md) → Output timing). When stream emit is off, PTY bytes are still timestamped internally but merged according to the existing startup-offset rules before write.
- **Startup timing** — after `PtyLeadingInitFilter` produces the first cast `o` event, scenetake may shift all chunk times earlier so that output appears no later than non-PTY steps (`execution-duration` after `command_start`). When the first emitted chunk is already faster than that threshold, times are unchanged. Inter-chunk spacing (for example TUI frame intervals) is not scaled unless stream emit and `max-duration` are set.
- **Raw byte stream with startup cleanup** — no newline normalization, also with `highlight`. ANSI sequences may span chunk boundaries. Shell-startup cleanup and immediate alternate-screen exit cleanup are filtered before cast events are written so PTY steps compose with surrounding pipe-recorded steps.
- **No PTY fallback** — if a PTY cannot be created, the run fails fatally. Scenetake does not fall back to pipe redirect execution.

### Screen-state continuity

scenetake removes leading shell initialization controls from every `pty: true` capture before writing cast events. This prevents shell startup from clearing output recorded by earlier steps. It applies to ordinary PTY commands and alternate-screen TUIs, which should restore the previous main-screen history. It also applies to the first step, even without earlier output.

Before the first meaningful output, the filter removes these shell startup controls:

- Screen erase: `CSI 2 J`, `CSI J`, `CSI 0 J`, and `CSI 1 J`.
- Cursor home and position: `CSI H`, `CSI row;col H`, and `CSI row;col f`.
- Cursor position queries: `CSI 6 n`.
- Cursor visibility changes and SGR reset.
- OSC title updates. An OSC ends where the cast filter ends it: at BEL, CAN, SUB, or `ESC \`, or before the ESC of another sequence. Until 2026-11-26 the filter ended one only at BEL or `ESC \`, so an OSC that another sequence cut short took the text after it along: removed with it at the start of a step, and held until the step ended once output had begun.
- ConPTY, focus, and bracketed-paste private modes.
- On Windows, line breaks and tabs: ConPTY writes some of its own before the command's output. Off Windows they are the command's, and stay: blank lines before its text, and the room that inline fzf makes for its list.

Cast writing also removes later non-color OSC sequences, including in interactive steps ([spec_cast.md](spec_cast.md) → Sequences left out). ConPTY can send the shell's full path as a title after the first output.

**ConPTY starts at the recording's cursor.** Non-interactive Windows PTY steps use `PSEUDOCONSOLE_INHERIT_CURSOR` (MiniPty `InheritCursor`). Before the child starts, scenetake sends a cursor position report (`ESC[row;colR`). The position comes from replaying existing events with the same terminal model used by SVG and mp4.

ConPTY then preserves preceding rows, redraws lines with `\r`, and scrolls with the recording. Without this position, ConPTY starts at row 1 and can overwrite earlier output. ConPTY consumes the report before the child reads input. Its `CSI 6 n` query is removed during startup filtering.

Unix PTYs have no screen model, so nothing sets their cursor, and scenetake answers a program that asks for it ([Cursor queries](#cursor-queries)). Interactive startup is also unchanged because output uses the host terminal, whose cursor can differ from the recording's.

The leading phase ends at printable output, alternate-screen entry (`?1049`, `?1047`, or `?47`), or the 4096-byte safety limit. Alternate-screen entry and exit remain intact. Immediately after exit, the filter removes main-screen cleanup controls to preserve restored history. These include cursor home, line erase, blank-line advancement, cursor visibility, SGR reset, and private-mode changes. Other bytes remain unchanged, and so does the text of ConPTY's redraw (below).

- **Character sets** (`ESC ( 0`, `ESC ( B`, SO, SI) are kept in every phase: they draw nothing, and the text after them is drawn with them.
- **An alternate screen that nothing was drawn on**, off Windows, has no cleanup after it. dialog enters it, leaves it at once, and draws the main screen, which is its output. ConPTY draws the main screen again after any alternate screen, so there the cleanup is removed as before.
- **Text in ConPTY's redraw stays.** ConPTY draws every row of the main screen again after an alternate screen: the rows it knows with their text, an erase (`CSI K`) on each row, and a cursor position at the end. Text that the program printed after it left the alternate screen comes in that redraw, such as the line fzf prints for the picked entry, or Copilot CLI's summary. The text stays, at the row and column where the removed positions and line breaks put it, with its colors, and the cursor position at the end stays. The erases (`CSI K`, `CSI J`, `CSI X`) and the line breaks after the last text are removed. The spaces that start a row, while no colors are set, become a cursor move (`CSI n C`), and a row of such spaces alone goes with its erase. A redraw without text, or with such spaces alone, is removed as before.
  - **Why the erases go.** ConPTY knows only what its own step drew. Rows that earlier steps or scenetake's typed command filled are blank to it, and its erases would clear them in the recording.
  - **Why the spaces that start a row go.** They are blank cells to ConPTY for the same reason, but its redraw can still write them out. After Copilot CLI, the redraw's first row was two spaces on the row of the typed command, and they covered the `$ ` prompt. Spaces in colors draw something, so they stay.
  - **Why the text goes where the cleanup put it.** Written where the cursor is after the alternate screen, the text would land on the row the cursor was on before it, which is right for fzf but not for a redraw that starts higher up.
  - **A read that ends in the text** can hold it for the closing cursor position when the cleanup has already positioned the cursor. If the stream ends first, the held bytes go out when the step ends. The cleanup can give up after 4096 bytes.
- **The next step starts on the line the main screen left.** A step's comment line and prompt go on a new line when its output did not end with a line break. After a program that left the alternate screen, the main screen's line decides, not the program's last bytes: `less` draws `(END)` with no line break before it leaves, and the recording showed a blank line before the next step until 2026-12-05. Only the last 4096 characters of output are read for this, so a long TUI session whose start is further back counts its leaving as a line ended: a TUI starts after the typed command's line break.

When `pty: false` (default):

- stdout and stderr are captured separately via pipe redirect.
- Typing animation and prompt are simulated in the cast.
- Coloring keys apply per [spec_highlight.md](spec_highlight.md).

PTY capture records bytes from the child session. Terminal rendering (ANSI parsing, SVG) is separate: [spec_svg.md](spec_svg.md). OS implementation notes: [MiniPty references/pty_crossplatform.md](https://github.com/guitarrapc/MiniPty/blob/main/.github/docs/references/pty_crossplatform.md).

### Lines that wrap on the last row

On Windows a line that reaches the last column of the terminal's last row and goes on comes from ConPTY in two parts: a line break, a cursor move back to the end of the row that just scrolled up, and that row's last character again. On 80 × 24 the program's `…abcdef…` arrives as `…abc\r\n ESC[23;80H cdef…`. Above the last row ConPTY passes the line on as it was written.

scenetake puts the line back in one part before anything reads it, so masking, `cwd-as`, `highlight`, the cast, and the outputs file have it as the program wrote it. A `keys` `wait` reads it that way too.

- **The picture is the same.** A terminal that plays the cast wraps and scrolls at the same character. This is checked on a screen of the recording's size: the cursor must be waiting to wrap on the last row, and a character must follow. Every other sequence stays.
- **What ConPTY writes between** (colors that it resets and sets again, a hyperlink, the cursor's visibility) stays. A wide character that does not fit in the last column leaves the space that ConPTY puts there.
- **Where.** Ordinary and interactive PTY steps on Windows, on the main screen. Not in a replay: the outputs file has the line in one part already.

### Cursor queries

A program that draws below the current line, such as inline fzf (`--height`) or a prompt_toolkit prompt, asks the terminal where the cursor is (`CSI 6 n`) and reads the answer from its input. A terminal emulator answers, and so does ConPTY. A Unix PTY has no screen, so a program in a step waited for an answer that never came, and read the step's `keys` as if they were it.

- **Where.** Off Windows, in a `pty: true` step with `keys` or `timeout`, `show: none` included. A step without either keeps MiniPty.Capture, which reads the output without a way to write to the program, and a program that needs an answer needs keys too.
- **What.** `CSI 6 n` gets the cursor's row and column. `CSI 5 n` (is the terminal there) gets yes. Nothing else is answered, such as the device attributes or the colors: an answer would claim what the recording may not draw, or fix a theme that a render changes.
- **Which position.** The recording's cursor as the command starts, after the typed command, moved by the output the cast keeps up to the query. Startup cursor moves that the cast drops do not change the reply.
- **The cast** keeps no answer. It removes `CSI 6 n` with the startup controls. Queries in the recorded program output can stay.

### Keys and timeout

A TUI often runs until a key ends it, and a demo often needs a menu choice or a typed answer. A non-interactive PTY step can script both, so the recording needs no person at the keyboard and comes out the same on every run.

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

| Entry key | Value | What scenetake does |
|---|---|---|
| `sleep` | Seconds, 0 or more | Waits, then goes on to the rest of the entry, or to the next entry |
| `wait` | Text (a number is text too) | Waits until the output shows the text ([`wait`](#wait) below), then goes on |
| `type` | Text (a number is text too) | Writes it one character at a time, each after a typing delay drawn from the step's `typing-speed` and `typing-jitter`, as for a typed command. A line break is Enter. After a key or a `wait` it starts half a second later, as a key does ([Pause before a key](#pause-before-a-key)). |
| `key` | A key name (table below) | Writes that key, half a second after the action before it unless a `sleep` sets the time ([Pause before a key](#pause-before-a-key)) |

- Entries run in order. Times count from the command's start, and after a `wait` from when its text appeared.
- An entry holds at least one of the four, and not both `type` and `key`. Within an entry, `sleep` comes first, then `wait`, then `type` or `key`.
- A `wait` right after typed text waits one typing delay. A key right after typed text waits that delay and then its half second.
- Writing stops when the command exits. Keys left over are dropped without a message. A `wait` left over is not ([Keys that did not play](#keys-that-did-not-play)).

#### Pause before a key

A person looks at what a key did before pressing the next one, and a viewer needs that time too. Keys without a `sleep` went out as fast as the program read them: `wait: "menu"`, `key: down`, `key: down`, `key: enter` showed the menu for 12 ms, and the recording had only the program's start and its result.

- **Half a second.** A `key` waits 0.5 s after the action before it: a key, typed text, a `wait` that found its text, or the command's start.
- **A `sleep` sets the time instead.** When a `sleep` comes between the action before and the key, in the key's entry or in an entry of its own, the key waits only that long. `sleep: 0` writes it at once. A `sleep` before a `wait` in the same entry comes before the wait, so the key after the wait still waits 0.5 s.
- **Right after typed text**, a key waits the 0.5 s too, on top of one typing delay, as a `sleep` there adds to that delay. So `sleep: 0` leaves the typing delay alone, and a line break at the end of the `type` text is Enter after one typing delay as well.
- **Typed text after a key or a `wait`** waits 0.5 s before its first character too, and a `sleep` sets that time as for a key. Its characters then show one by one at `typing-speed`, which a viewer can follow. Typed text right after typed text gets no pause.
- **The pause is fixed.** It draws nothing from the step's random sequence, so the typing of later steps and the playground stay the same.
- **Recordings change once.** A scenario with a key that had no `sleep` before it records more slowly than before, by half a second for each such key. A step whose `timeout` was short may then stop before its last keys, which `--strict` reports. `--save-keys` writes `sleep: 0.0` before a key that came at once, and before typed text that came at once after a key, so saved keys replay as they were typed ([Saving the keys of an interactive step](#saving-the-keys-of-an-interactive-step---save-keys)).
- **Typed text paused from 2026-12-05.** It went at once after a key or a `wait`: the page that less showed before a typed `G` was on the screen for 1 ms, and the list fzf showed when a `wait` found it for one typing delay. A viewer could not see them, and recording again could not compare them ([spec_scenario.md](spec_scenario.md#recording-again) → Recording again). Each step with keys takes this run's timing once after the change, also where its output is the same.
- **A key after typed text paused from 2026-12-05 too.** It waited one typing delay, as Enter after a typed command does. In a usability check, a TUI author wrote `type: "main"` and `key: enter` for fzf, the first thing such a demo does: the filtered list was on the screen for 53 ms, and the demo showed only the picked line. The README said that a key waits half a second, and the author read it as every key. Enter at once after a typed line is still there as a line break in the `type` text. Each step with keys takes this run's timing once more.

#### `wait`

A program's start-up or a command it runs takes a different time on each machine, and a `sleep` long enough for the slowest wastes time on the others. A `wait` goes on as soon as the program shows what the next key answers, such as a prompt.

- **Where it looks.** In the output after the previous key was written, or after the text the previous `wait` matched, or since the command started. So a prompt drawn before a key does not count for a wait after it, and two waits for the same prompt find two prompts, as in expect. Keys typed into a terminal that echoes them come back as output too, so a wait should look for text the keys do not type.
- **And on the screen.** A wait also finds its text where the screen shows it, when the program drew part of it after the previous `wait` found its text. Before any `wait` has, that is after the last key. A full-screen program draws only what changes: vim writes a word typed in insert mode a letter at a time, with cursor codes between the letters, and writes nothing on that line after Escape. So `type: "ciwfeature"`, `key: escape`, `wait: "the feature"` finds the line `fix the feature`, which the output never has in one piece. A text that was all on the screen when the previous wait found its text does not count, also after a scroll moved it, so two waits for the same prompt still find two prompts. A prompt that was drawn after the previous wait and answered with no `wait` for it still counts for the next wait, so give each prompt that has the same text a `wait` of its own.
- **How it compares.** The output is read as text without escape sequences. Line breaks, cursor moves, and runs of spaces all count as one space, in the output and in the text. The screen is read in the same way: row by row, with the end of each row as one space. Spaces at the ends of the text do not count, so `wait: "Name? "` also finds a prompt drawn without its trailing space. The comparison is exact otherwise, case included.
- **How long.** In a step with `timeout`, until the timeout stops the command. In a step without one, 10 seconds. Then stderr shows `Warning: step N keys entry M waited 10 s for "text" and goes on without it`, and the next entry runs. A text that never appears does not hold the recording up. Where the recording is not kept anyway (below), the wait that gives up stops the command instead, so the keys after it are not typed into something else than the author meant.
- **At the end of the command.** A `wait` that is open when the command ends, and each one after it, is looked for in the output to its end. So a last `wait` checks what the command showed, such as a result that it prints just before it exits.

#### Keys that did not play

A step whose `keys` did not play as written recorded something else than the author wrote, and its exit code does not tell: a step that its timeout stopped counts as 0, and a TUI often exits 0 whatever it was sent.

| What happened | Message, after `step N` |
|---|---|
| A `wait` was open at the timeout | `keys entry M waited for "text" until the timeout (5 s), and the output did not show it` |
| The timeout came before an entry was played, such as after a long `sleep` | `keys entry M was not played before the timeout (5 s)` |
| The command ended, and a `wait` did not find its text | `keys entry M waited for "text", and the command ended before its output showed it` |
| A `wait` gave up after its 10 seconds, where that stops the command | `keys entry M waited 10 s for "text", and the output did not show it` |

- **A warning by default.** The recording goes on, as after a command that fails.
- **`--strict` stops at the step:** `Error: --strict stopped at step 2: keys entry 1 waited for "Name?" until the timeout (5 s), and the output did not show it: mycli init`. The screen the step showed follows, as it was when the keys stopped playing, because no cast is written. A command that also exits non-zero is reported by its exit code.
- **A `show: none` step stops the recording** with or without `--strict`: what its keys were to prepare is not there.
- **`continue-on-error: true`** keeps it a warning in both cases.
- **What is no problem.** Keys left over when the command ended by itself, as a person stops typing into a closed program: a `key: ctrl+c` after a `sleep` is there in case the command is still running, and a `q` that ends a TUI leaves the Enter after it. A timeout after every key was played is how a program that does not end by itself is stopped.
- **In a replay** (`--replay`) no keys are played, so there is nothing to check.

#### Key names

Names ignore case. Each sends the bytes xterm sends. A program that turns application cursor mode on (`CSI ? 1 h`), as every curses program, less, and dialog do, gets the arrows, `home`, and `end` in the form of that mode until it turns the mode off, as from a terminal emulator. On Windows ConPTY passes the mode change on, gives a program that reads VT input, such as less in Git Bash or Node in raw mode, the keys as they are written, and reads either form as a key press for other programs. Keys that `--save-keys` wrote replay the same way, since they are names. `type` writes its characters as they are.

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
| `ctrl+` and a letter, such as `ctrl+c` | The control character: `ctrl+a` is `0x01`, `ctrl+c` is `0x03`, `ctrl+z` is `0x1A` |
| `alt+` and one printable ASCII character, such as `alt+x` | ESC, then the character |

#### `timeout`

Seconds from the command's start, above 0. When the command is still running then:

| Step | At the timeout | If it is still running |
|---|---|---|
| PTY | Ctrl+C, as a person would press it, so a TUI can leave the alternate screen and restore the terminal. The recording shows that. | SIGTERM after 2 seconds. Ended 1 second after that. |
| Pipe | Its process tree ends. On Windows every process it started ends, through a job object, including one whose parent has exited. What it printed so far is its output. | — |

- stderr shows `stopped after N s (timeout)`.
- **Why a job object on Windows.** Git Bash runs a command in a child whose parent then exits, once the shell has an EXIT trap, which the shell state sets ([spec_scenario.md](spec_scenario.md) → Shell state across steps). Ending the process tree missed that child, which held the pipes open: a step stopped after 1 second waited 30 for its `sleep 30`.
- **A stop is no failure.** The author asked for it, so its exit code (130, or a signal's) is recorded as 0: no warning, and `--strict` goes on. A stop before the step's `keys` were all played is one ([Keys that did not play](#keys-that-did-not-play)).

#### Errors

Each of these stops the run before `pre`, so a typo does not cost a recording. The message names the step and the entry.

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
| A `wait` with only spaces and line breaks, which match nothing, or a list or mapping under it | `Step N keys entry M 'wait' must be text the program prints` |
| An empty `type`, or a list or mapping under it | `Step N keys entry M 'type' must be text to type` |
| An unknown key name | `Step N keys entry M has an unknown key 'x'` |

An unknown key inside an entry, such as `slep`, is a warning like other unknown keys.

#### Recording, cast, and playground

- **Recording path.** A PTY step with `keys` or `timeout` reads the PTY itself while it writes the keys, timing each chunk on arrival, as interactive steps do: writing keys needs the session while output is read, which MiniPty.Capture does not expose. Other PTY steps keep MiniPty.Capture, which joins bursts differently, so their recordings stay as they were. Startup cleanup, the ConPTY cursor report, and output timing are the same for both.
- **Cast.** Keys are input, so the cast has no event for them. The recording shows what the program echoes or draws in answer.
- **Playground.** The outputs file holds the output the keys produced. The playground writes nothing, waits for nothing, and stops nothing, and later steps still type as on the CLI, because each step types from a sequence of its own ([spec_scenario.md](spec_scenario.md) → Determinism) ([spec_playground.md](spec_playground.md) → Keys that have no effect). A `wait` draws no typing delay.

### Interactive PTY (`interactive: true`)

When a map-form step has `pty: true` and `interactive: true` (default `false`):

- **In a capture** — `scenetake capture --interactive` records one such step without a file ([spec_cli.md](spec_cli.md) → Capture).
- **Host terminal required** — stdin and stdout on the scenetake process must not be redirected. Scenetake checks this before `pre` runs when any step is interactive, so `pre` and the steps before it do not run only to be thrown away. Scenetake attaches the host console to the PTY child via **MiniPty.Console** until the child exits.
- **Simulated typing first** — scenetake records the prompt, typed command, and synthetic Enter before the interactive session, as with other steps. Typing is a recording effect. Keystrokes during the session go to the PTY through the host terminal, not through the pre-recorded typing.
- **Live output on host** — PTY output is pumped to the host stdout while the session runs so the author can see the TUI.
- **Plain VT input on Windows** — ConPTY asks its terminal for win32-input-mode (`CSI ? 9001 h`, reset with `l`). The host sees the output without that request, so the console scenetake runs in keeps sending plain VT input, which ConPTY reads too. The cast keeps the output as the program wrote it. With the request passed on, a click or a focus change reached the program as an Esc key (Lessons Learned).
- **Wall-clock cast times (default)** — buffered PTY chunks keep measured arrival times. Cast `o` events use `command_start + chunk_time`. **No** startup-offset compress, burst merge, idle collapse, or `stream-output` pipeline for interactive steps.
- **`normalize-typing: true` (opt-in)** — requires `interactive: true`. Each host keystroke opens a short **echo window** (~450ms). PTY output **outside** those windows (banner, streamed AI, redraws) stays wall-clock. **Inside** echo windows: chunks with ANSI/ESC pass through unchanged. Multi-byte or long chunks pass through (banner box-drawing). Short printable echo bytes are **retimed** at `typing-speed` while preserving raw PTY bytes (cursor layout intact). Input log filters out echo for characters later erased by Backspace before they reach the cast. The log is read as the keys it types: on Windows, ConPTY's win32-input-mode records are read as the character each press types, also when a read cuts a record. An echo may show several keys at once, and an echo that passes through with escape sequences counts for the keys its text starts with. Echoes are matched, and left out, only when the log has an erased key: with none, every echo stays. After normalization, idle gaps use the original wall-clock times. Gaps exceeding `silence-threshold` (default `2.0`s) shrink to `max-idle` (default `0.2`s). Banner frame intervals below the threshold retain their timing. Think-time pauses shrink.
- **Parallel input log** — host keystrokes are recorded as `PtyInputChunks` via `IPtyConsoleInputObserver` (required for `normalize-typing`). The log only times and matches echo. The cast holds PTY output, never typed keys.
- **Password keys are not logged** — Unix excludes keys when terminal echo is off and canonical mode is on. `PtySession.InputMode` reports the mode when each key is forwarded. These keys open no echo window, so normalization does not wait for absent echoes. Masked prompts that use raw mode are not recognized. Windows reports no input mode and logs every key.
- **Startup cleanup only** — `PtyLeadingInitFilter` applies the same screen continuity rules as non-interactive PTY steps.
- **Fixed PTY geometry** — `SyncHostSize = false` keeps scenario `width` × `height`.
- **Step ends on child exit** — for example, `:wq` in vim or command completion.
- **Status on stderr** — attach progress and verbose output/input counts use stderr, separate from the Unix PTY stream.
- **`normalize-typing` scope** — supports insert-mode typing at line end and Backspace corrections. Normal-mode cursor motion (`hjkl`) adds no cast events. Destructive normal-mode edits (`x`, `dd`, `dw`) are not normalized.
- **No interactive duration limit** — `stream-output`, `max-duration`, and per-step compression do not apply. `max-duration` does not terminate an interactive session.

| Condition | Behavior |
|---|---|
| `interactive: true` without `pty: true` | Scenario error, reported before `pre` runs |
| `normalize-typing: true` without `interactive: true` | Scenario error, reported before `pre` runs |
| Host stdin or stdout redirected | Scenario error, reported before `pre` runs |
| `Pty.IsSupported` false | Fatal error (same as other PTY steps) |

Non-interactive `pty: true` behavior is unchanged. See cast timing contrast in [spec_scenario.md](spec_scenario.md) → Output timing.

### Saving the keys of an interactive step (`--save-keys`)

An interactive step needs a person at the keyboard on every recording. `scenetake --save-keys FILE scenario.yaml` writes what the person typed as `keys` entries, so the step can become one that replays the session with no one there.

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

- **Where the keys go.** To a file of their own, a `steps` list with each interactive step's `run` and `keys`, so it is valid YAML and each block reads like its step. scenetake never writes a scenario that a person wrote: rewriting a hand-written file would lose its comments and layout, and a flow mapping such as `- {run: vim, pty: true, interactive: true}` has no line to put `keys` on. The author moves the `keys` into the step. They belong in the scenario, not in a file it names, because the playground reads only the scenario and the outputs file, and it needs the `type` entries to draw the same typing delays.
- **How keys become entries.**

  | Typed | Entry |
  |---|---|
  | Characters with less than 0.5 s between them | One `type`. The replay types it at the step's `typing-speed`, so uneven typing evens out. |
  | Enter right after them | A line break that ends the `type`. What the person typed next came after the program's answer. |
  | A key from the key table, and Enter after a pause | One `key` |
  | A pause | A `sleep` on the next entry, to 0.1 s. After typed text it is one typing delay shorter, because the replay waits that long by itself. A key that came at once gets `sleep: 0.0`, after typed text too, and so does typed text that came at once after a key, because both wait half a second without a `sleep` ([Pause before a key](#pause-before-a-key)). |
  | Input without a key name: mouse reports, and keys with modifiers outside the key table, such as Ctrl+Up or Shift+Tab | A comment `not saved: ...` where it was |
  | Answers the host terminal sends to the program's queries (cursor position, device attributes, modes, colors), focus events, and bracketed paste markers | Nothing. The person did not type them. |

- **Input forms.** On Unix the host terminal sends xterm bytes. On Windows the console sends them too, since ConPTY's request for win32-input-mode is not passed on ([Interactive PTY](#interactive-pty-interactive-true)). Records of that mode, each key press and release with its virtual key and character, still come from a console that is in the mode already. Both read as the same key names.
- **Passwords.** On Unix, keys typed while the program reads a password (echo off, canonical mode on) are never recorded ([Interactive PTY](#interactive-pty-interactive-true)), so the file has a comment `not saved: keys typed while the program read a password` where they were. A replay stops at that prompt until a `type` with the password is added. It goes after a `wait` for the prompt: typed earlier, it reaches the terminal before the program turns echo off, and the terminal shows it. Windows reports no input mode, so it saves every key, and the file's header says that a password is in it too.
- **A capture's own scenario.** `capture --interactive --save-scenario FILE` replaces `interactive: true` with `keys` when the session contains replayable input and every operation can be saved. A mouse click, unsupported key, bracketed paste, or hidden password input keeps the step interactive because replay may need the original operation. Edits made to FILE during the session are preserved. On Windows the CLI and the saved scenario warn that saved keys can include passwords.
- **When it is written.** Right after the steps run, before the cast, and also when `--strict` or a failing step stops the recording: the person's session is the part that is hard to repeat. A failure to write it fails the run (exit 1) after the other outputs are written.

| Condition | Behavior |
|---|---|
| The scenario has no interactive step | Error before `pre`: `--save-keys saves the keys typed in 'interactive: true' steps, and this scenario has none.` |
| FILE is the scenario or another output of the run | Error before `pre` |
| `capture` | Not taken (`unknown option`). With `--interactive --save-scenario`, the keys go into the saved scenario (A capture's own scenario above) |
| An interactive step with no keys typed | Its block has the comment `no keys were typed in this step` and no `keys` |
| The recording stops before an interactive step runs | No file. stderr shows `Warning: --save-keys wrote nothing: no interactive step ran.` |

## Platform support

| OS | Backend | Minimum |
|---|---|---|
| Windows | ConPTY (`CreatePseudoConsole`) | Windows 10 1809+, Windows 11 |
| Linux | `openpty` + `fork` + `execvp` | Common glibc/musl targets |
| macOS | `openpty` + `fork` + `execvp` | Supported runners |
| FreeBSD | `openpty` + `fork` + `execvp` | `libutil` + BSD `TIOCSCTTY` |

Pipe redirect without ConPTY is **not** a PTY. TUI tools (`matrix`, `vim`, etc.) require `pty: true` on Windows.

## Failure behavior

PTY steps follow the same **recorded step** exit-code rules as pipe steps. See [spec_scenario.md](spec_scenario.md) → Step exit codes.

| Condition | Behavior |
|---|---|
| Child non-zero exit | Warning on stderr. Recording continues. Scenetake exits `0` (same as pipe `steps`) |
| PTY spawn / ConPTY / `openpty` failure | Fatal error. The recording stops |
| Output drain timeout | Fatal error (`TimeoutException` from capture) |
| Interactive step on non-TTY host | Fatal error at step entry |
| Cancel during interactive attach | Host terminal restored on dispose. Scenario aborts if the run is interrupted |

Each fatal error stops the recording: no cast is written, `post` runs, and scenetake exits `1`, or with the failing `post` command's code ([spec_pre_post.md](spec_pre_post.md)).

## Verification

| Test | Location |
|---|---|
| MiniPty core + Capture | [MiniPty/tests](https://github.com/guitarrapc/MiniPty) |
| PTY layer | `scenetake/tests/Scenetake.Tests/PtyTests.cs` |
| Lines that wrap on the last row: what ConPTY wrote for colors, backgrounds, wide characters, emoji, hyperlinks, and concealed text, cut between any two reads, with the same screen, and what is left as it is. With `SCENETAKE_BIN`: a token and a `wait` across such a wrap | `scenetake/tests/Scenetake.Core.Tests/ConPtyWrapsTests.cs`, `StepInputTests.cs`, fixture `scenetake/tests/fixtures/pty-wrap-last-row.yaml` |
| PTY startup cleanup filter, and the cleanup after an alternate screen: ConPTY's redraw keeps its text at its place without its erases, cut between any two reads, the spaces that start a row move the cursor unless colors are set, and a redraw without text or with such spaces alone and the cleanup off Windows go as before | `scenetake/tests/Scenetake.Core.Tests/PtyContinueTests.cs` |
| Interactive PTY validation | `scenetake/tests/Scenetake.Tests/InteractivePtyTests.cs` |
| `keys` and `timeout`: key names, errors, timing, `wait` timing, and the playground. With `SCENETAKE_BIN`: typed input, Ctrl+C, the grace kill, a pipe timeout, a `wait` that types after its prompt, a `wait` that gives up, cursor queries, arrow keys in both cursor modes, keys that did not play (a warning, a `--strict` stop with the screen, a `show: none` stop, and waits that find their text in the last output), and `--save-keys` without an interactive step | `scenetake/tests/Scenetake.Core.Tests/StepInputTests.cs`, fixtures `scenetake/tests/fixtures/step-input-*.yaml` |
| Which entry a timeout or the command's end came before, and the waits looked for in the last output | `scenetake/tests/Scenetake.Tests/KeysPlayTests.cs` |
| Application cursor mode in a program's output: on, off, and reset, cut between any two reads, and the keys it changes | `scenetake/tests/Scenetake.Tests/CursorKeyModeTests.cs` |
| `--save-keys`: xterm and win32-input-mode input to key names, terminal answers left out, entries and pauses, password notes, and the file read back as keys. `wait` text matching | `scenetake/tests/Scenetake.Tests/KeyRecordingTests.cs` |
| Keys in a capture's own scenario: in place of `interactive: true`, read back as the typed bytes, and none for a session of clicks | `scenetake/tests/Scenetake.Tests/CaptureTests.cs` (`InteractiveStepTakesTheTypedKeys`) |
| Interactive input recorder | `scenetake/tests/Scenetake.Tests/InteractivePtyInputTests.cs` |
| The win32-input-mode request left out of the host's output: set and reset, cut between any two reads, and other modes kept | `scenetake/tests/Scenetake.Tests/HostInputModeFilterTests.cs` |
| Command environment (`COLORTERM`) for pipe and PTY steps | `scenetake/tests/Scenetake.Tests/PtyTests.cs` (`IntegrationChildEnvironmentFixture`) |
| Fixture scenarios | `scenetake/tests/fixtures/pty-*.yaml`, `scenetake/tests/fixtures/child-env*.yaml` |

Integration tests require `SCENETAKE_BIN` pointing at a published scenetake binary.

## Cross-Document Notes

- [spec_scenario.md](spec_scenario.md) — `pty`, `interactive`, `width`, `height` keys and defaults
- [spec_cast.md](spec_cast.md) — cast event format
- [spec_cli.md](spec_cli.md) — stderr warnings for non-zero step exits
- [spec_pre_post.md](spec_pre_post.md) — contrast with `pre`/`post` fail-fast

## Lessons Learned

- Pipe redirect is not a PTY. ConPTY is required on Windows for TUI tools.
- Keeping `pty` opt-in preserves simpler pipe behavior for ordinary commands.
- PTY startup should preserve earlier output. `pty: true` requests a terminal, so shell initialization should not clear the recording.
- PTY command typing should be emitted by default for visual continuity with pipe steps, but it remains a recording effect. The command still runs through the configured shell in the PTY. Scenetake does not inject the typed characters into PTY stdin.
- Alternate-screen TUI tools may restore the main screen and then emit extra cleanup controls. Preserving the alternate-screen enter/exit while filtering that immediate main-screen cleanup keeps the TUI behavior intact and returns the viewer to the previous history. The cleanup phase must not end early on private-mode toggles such as `?12h` (cursor blink) between `?1049l` and the erase-to-end-of-line / cursor-home sequences. Copilot CLI exhibits this pattern.
- Interactive PTY steps need the output pump running **before** `PtyConsoleInput.Attach` on Windows ConPTY. Reversing that order can stall the session.
- Interactive steps record wall-clock chunk times so TUI motion (banner animations, spinner frames) replays at real speed in cast/SVG. Startup-offset compress applies only to non-interactive PTY.
- **Host resize sync breaks vim/svg replay**: `PtyConsoleInput.Attach` defaults to resizing the PTY to the host console. Vim then emits cursor addresses for the larger height (for example row 44 on a 44-row host) while the cast header stays at scenario `height` (24). SVG replay clamps out-of-range rows and corrupts the session. Scenetake uses `PtyConsoleAttachOptions.SyncHostSize = false` so the PTY keeps scenario geometry.
- On Unix, scenetake writes `\r\n` to host stdout after detach so the parent shell prompt realigns after raw-mode interactive output.
- **Password keys blocked later echo matching.** Normalization matches output to logged keys in order. Unix password input disables echo but keeps canonical mode, so those keys never appear in output. With password keys logged, matching discarded later echoes. A Linux PTY test on 2026-11-13 used `read -s`, then `read -p '> '` with `ls`. It recorded `> s` because `s` matched the password's first letter. Excluding password keys produced `> ls` in all three repeats. MiniPty 1.6.0 reports the input mode before forwarding each key, including the Enter that ends password entry. Echo alone cannot identify passwords: vim and shell editors disable echo and canonical mode, then draw characters themselves.
- **On Windows, normalize-typing dropped every typed character.** The input log there holds win32-input-mode records (`ESC [ Vk ; Sc ; Uc ; Kd ; Cs ; Rc _`), which the matching skipped as escape sequences, so it had no keys to match, and each plain echo was taken for a key typed and erased. The copilot sample showed only the first letter of `hello, how are you?`, which copilot drew with color codes and so passed through. On 2026-11-20, with keys written by `WriteConsoleInput` into `Read-Host` in pwsh, the old build recorded `Name:` and the fixed one `Name: hello world`. The matching now reads the records as characters, takes an echo of several keys at once, and moves past the keys that an echo with escape sequences shows. A recording made the same day still lost most of the question: typed soon after copilot was ready, its echoes came in the same writes as frames of its logo animation (`▘▝ ` then `e`), so the matching lost its place and dropped every plain echo after it. Nothing had been erased, so there was nothing to leave out: matching is now done only when the log has an erased key, and a step typed without Backspace keeps every echo.
- **ConPTY redraws overwrote earlier output.** Windows progress bars using `\r` became cursor-home sequences because ConPTY started with an empty screen at row 1. This overwrote preceding steps and disrupted later output. The same Linux scenario retained `\r` and rendered correctly. Tests on Windows 11 26200 (2026-11-13) confirmed that `InheritCursor` plus an initial position report preserved `\r` and removed startup clears. The child received no extra input, and runtime did not increase. ConPTY already had the report when it needed it. Starting at row 29 of 30 scrolled correctly, and `matrix` rendering was unchanged. The ConPTY title also arrived before the first output, where startup filtering removed it.
- **A click closed fzf in an interactive step on Windows (2026-12-04).** scenetake passed ConPTY's output to the host as it was, with ConPTY's request for win32-input-mode. The console scenetake runs in grants such a request from its own program: a probe saw `ESC a` before it and `ESC[27;0;27;1;0;1_ESC[65;0;97;1;0;1_` after it. The Claude desktop app's terminal reports a click or a focus change with a sequence that the console took as typed keys, so in that mode each character became a key press of its own, and fzf read the first one as Esc and quit. fzf quits only at Esc, Ctrl+C, Ctrl+G, and Ctrl+Q, never at a click. With the sequences written into the console as keys, focus-in, clicks inside and outside the 80 × 24 screen, and a mouse move each closed fzf, and none did once the request was left out. An Esc key alone still closed it. vim would have read the same Esc and the rest as commands.
- **A captured scenario did not keep the keys typed (2026-12-04).** After `capture --interactive --save-scenario demo.yaml` of `git log --oneline | fzf`, with `fix` typed into fzf, demo.yaml held `interactive: true` and nothing of `fix`. `--save-keys` is not a capture option, so the keys needed a second session at the keyboard and a hand edit. Keys written by `WriteConsoleInput` into the same capture on Windows now give a step with `type: "fix"`, `key: down`, and `key: enter`, and `scenetake demo.yaml` types them and fzf exits 0. An interactive step needs the host's terminal, so this path has no CI test.
- **The line fzf picked was not in the recording on Windows (2026-12-04).** In a `keys` step and in an interactive one, `git log --oneline | fzf` recorded fzf leaving the alternate screen and nothing after it, while `fzf --height 10`, `fzf | ForEach-Object { ... }`, and `fzf > file` kept what came after. ConPTY was not the cause: a program that starts pwsh in a pseudo-console as MiniPty does, with no library between, read the line in ConPTY's redraw of the main screen 8 ms after fzf left the alternate screen. The cleanup after an alternate screen removed text that a cursor position followed, as part of the redraw, so the line went with the erases. A test of that rule (Copilot CLI's summary) had kept it since 2026-07. Two things looked like the cause first and were not: `InheritCursor` (the line was missing without it too), and fzf's library tcell, whose exit steps copied into a script lost the line only in some runs. In a raw test without `STARTF_USESTDHANDLES`, fzf printed the line to the test program's own stdout, which also looked like a lost line. Recording `samples/interactive-pty.yaml` again the same day showed what keeping the text missed: the spaces that start a row covered the `$ ` prompt above Copilot CLI's summary.
- **Interactive terminal checks must precede `pre`.** Previously, redirected stdin or stdout failed only when the interactive step began. Setup and earlier steps ran before the recording was discarded. Redirection does not change during a run, so validation now checks it before `pre`.
- Recorded failures normally remain demo content. `--strict` stops unexpected non-zero exits. See [spec_scenario.md](spec_scenario.md) → Step exit codes.
- **Ctrl+C from a timeout reaches the program through both PTYs.** On 2026-11-16 a test whose trap leaves the alternate screen on SIGINT showed its message in the cast on Linux, and on Windows through ConPTY and Git Bash. A command that ignores SIGINT was ended by the later SIGTERM and kill within the timeout plus about 3 seconds. On Linux the terminal echoes `^C`, which the cast keeps. nyancat clears its screen when it gets Ctrl+C.
- **A container needs no `TERM`.** With `TERM` removed from scenetake's environment, a Linux PTY step still saw `TERM=xterm-256color`, which MiniPty sets.
- ConPTY cannot identify Windows Terminal directly. Inherited `WT_SESSION` caused `matrix` to select 16 colors when absent, despite renderer support for 24-bit color. Setting `COLORTERM=truecolor` removes this dependency ([spec_scenario.md](spec_scenario.md) → Lessons Learned).
- **ConPTY transforms soft-font sequences.** The Windows ConPTY renames DECDLD fonts, assigns them to G1, and surrounds characters with SO/SI. It answers device queries with soft-font support. Unix PTYs do not answer those queries. The renderer accepts both streams, but application detection controls whether a font is sent ([spec_svg.md](spec_svg.md) → Soft fonts).
- **Inline fzf waited for a terminal** (2026-12-01). With `--height`, fzf 0.44 asks for the cursor, waits up to 2 seconds, and takes whatever it reads as the answer, so the keys typed meanwhile were lost: it picked the first line, not the one the keys searched for, without a message. It then makes room for its list with line breaks and moves back up. The startup filter removed the line breaks as ConPTY's, so the list was drawn over the lines above it, the typed command included.
- **A token on the last row was not masked** (2026-12-02). On Windows, once a demo had filled the screen, a token that wrapped showed in full over two rows, with no warning: the masker ends a run of text at a line break and at a cursor move, and ConPTY writes both there, with a character twice. `cwd-as` missed a path the same way, and a `wait` for text across the wrap ran into its timeout. It was found from PowerShell's broken lines, which looked like the same thing and are not: those are the program's own. Teaching the masker the sequence was the other way. It would have fixed masking alone, and a stand-in shorter than its path would have left ConPTY's cursor move pointing at another row.
- **The arrow keys did nothing in curses programs** (2026-12-02). Each arrow went out as `ESC [ B`, on the assumption that a program in application cursor mode reads it too. vim and fzf do. A program that takes its keys from terminfo does not, because the `kcud1` of `xterm-256color` is `ESC O B`: a Python curses menu read three keys, less rang its bell, and dialog took the ESC for Cancel and exited 255. Without a `wait` for what the key should show, the recording passed `--strict` with the wrong item open. In a usability evaluation two of five runs stopped there, and one almost reported the menu as broken. The mode is now followed in the program's output. Checked on Debian with Python curses (arrows, Home, End), dialog, less, htop, vim, and fzf. The first fix left Windows out, in the belief that ConPTY turns every key into the form the program asked for. It does not for a program that reads VT input: less in Git Bash rang its bell for `down` there too.
- **A wait after a key that was not written** (2026-12-01). When a command ended before a key, a later `wait` counted as not found, because it would look for the answer to the key. A prompt_toolkit prompt that took one Enter where the author wrote two then stopped `--strict` with `waited for "hello, alice"`, above a screen that showed it. Such a `wait` is now looked for in the output like the others.
- **Cleanup after an alternate screen took a program's output** (2026-12-01). dialog leaves the alternate screen as it starts, and its box was then read as ConPTY's redraw of the main screen: text before a cursor move. All of it was removed (`stripped 1279 bytes` with `--verbose`), and the step recorded two empty lines, with exit 0. The removal had no reason off Windows, where nothing draws the main screen but the program.
- **A designation is three bytes** (2026-12-01). The startup filter took `ESC (` as a whole sequence. The `B` of an `ESC ( B` after an alternate screen, which `tput sgr0` writes, showed as text.
- **A wait that found nothing passed CI** (2026-12-01). In a step with `timeout`, a `wait` for text that never came said only `stopped after 5 s (timeout)`, with exit 0 and a cast whose program was never driven, `--strict` included. Without `timeout` it warned and went on, also under `--strict`. In a usability evaluation a TUI author hit the first with inline fzf, and found it by looking at the recording. The timeout is documented as the safety net of a step with keys, so the step that needed it most was the silent one. It stays no failure by itself, because a program that does not end by itself is stopped the same way. Whether the keys had been played tells the two apart.
- **Text that comes with the exit.** A command that prints its last line and exits at once ends before that line is read from the terminal. A wait is therefore judged after the output is read to its end. On 2026-12-01, `echo hello world` with a wait for it, 3,000 lines and then the text, and a prompt answered and then checked recorded 15 times on Windows and 45 times on Linux, 15 of them with every CPU busy, without a false message.
- **A wait test passed without the wait.** On Windows, MSYS bash echoes keys typed ahead only when `read` reads them, so typing the answer at once and typing it after the prompt left the same cast on 2026-11-17. The fixture now reads once with a short timeout before the prompt. That read takes keys typed too early, so only a `wait` gets the answer to the prompt.
- **A wait searched all of the output for every read** (2026-11-26). While a `wait` was pending, each read made a string of the text kept so far, up to 65,536 characters, and searched it from the start: 10,000 reads of a progress line allocated 948MB. A read can only complete a match that ends in it, so the search now starts the text's length before the end of what was searched, and a new wait searches from the start again. The same reads took 15MB and 15ms instead of 115ms (in process).
- **ConPTY sent a prompt's trailing space.** On Windows 11 26200, with the ConPTY that MiniPty ships, `printf 'Name? '` arrived as `Name? ` with its space. `wait` still ignores spaces at the ends of its text and counts cursor moves as spaces, because a terminal can draw spaces by moving the cursor, and a prompt's last space prints nothing visible.
- **`--save-keys` end to end on Windows and Linux.** On 2026-11-17, on Windows, keys written with `WriteConsoleInput` into the console that scenetake ran in came back as `type: "abc\n"`, `key: up`, `key: backspace`, and `type: "xy\n"`, with the pauses between them. A replay of those keys in place of `interactive: true` printed the same `done abc y` as the interactive run. In a Debian 13 container, keys fed through script(1) as a terminal sends them, with a password read by `read -s` between, came back the same way, with the password note in its place. With `wait: "password?"` and the password added there, the replay printed the same `done abc 6 y` as the interactive run, and neither cast held the password. A password typed without the wait would have arrived before `read -s` turned echo off, and the terminal would have shown it.
- **Keys went out faster than anyone could see** (2026-12-03). In an audit with personas, a CI demo author wrote `wait`, `key: down`, `key: down`, `key: enter` for a menu, and the mp4 showed only the command and the program's last line: the menu was on the screen for 12 ms. The README's TUI example had no `sleep` between keys, so the author found the cause only in the reference, and every author who scripts a menu would meet it. A key now waits half a second unless a `sleep` sets its time ([Pause before a key](#pause-before-a-key)). A README note or a warning was rejected because each leaves the default wrong for a demo, which is made to be watched.
- **vim's edit was on the screen, not in the output** (2026-12-03). In an audit with personas, a TUI how-to author typed `ciwfeature` and Escape in vim, then waited for `the feature`, and `--strict` stopped with the screen `fix the feature` under the error. vim wrote `bu$`, three backspaces, and each letter between `?25l` and `?25h`, and nothing after Escape, so the text was never in the output after a key, nor in one piece. Reading the screen alone would break the rule that a prompt from before a key does not count. A second copy of the screen, whose cells are marked when a wait finds its text and lose the mark when the program writes them, tells what was drawn since, and moves with scrolls as the text does ([`wait`](#wait) → And on the screen). Keys before the first wait mark them too, so keys typed at a prompt that no wait looked for do not let the next wait find it.
