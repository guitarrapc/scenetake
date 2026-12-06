# Specification Index

Each spec states what scenetake does and why. The code holds how it does it.

## Specs at a Glance

| Spec | Covers |
|---|---|
| [spec_scenario.md](spec_scenario.md) | Scenario YAML: keys, defaults, `steps` forms, command environment, execution order, determinism |
| [spec_cast.md](spec_cast.md) | Cast file: v3 write, v2 and v3 read, header, events, recording boundary, tool compatibility |
| [spec_cli.md](spec_cli.md) | Commands, flags, output paths, logging, exit codes, `init` |
| [spec_install.md](spec_install.md) | Install channels (NuGet, npm, Scoop, GitHub Releases), platform minimums, binary size |
| [spec_highlight.md](spec_highlight.md) | Coloring: `highlight`, `run-highlight`, `stderr-color`, `name` prefix, style strings, `at` ranges |
| [spec_pre_post.md](spec_pre_post.md) | `pre` and `post`: not recorded, fail fast, exit codes |
| [spec_pty.md](spec_pty.md) | Recording with `pty: true`, `keys`, and `interactive` |
| [spec_svg.md](spec_svg.md) | SVG output and the `svg` subcommand |
| [spec_mp4.md](spec_mp4.md) | mp4 output: frames, fonts, ffmpeg encoding, the `mp4` subcommand |
| [spec_png.md](spec_png.md) | PNG output: one screen picked with `--at`, the `png` subcommand |
| [spec_gif.md](spec_gif.md) | GIF output: the mp4 frames with one palette, the `gif` subcommand |
| [spec_playground.md](spec_playground.md) | Browser playground: WASM build, outputs file, replay, deployment |

All specs are **Implemented**.

## How Specs Relate

```
spec_scenario.md          ← YAML input (start here)
    ├── spec_highlight.md     coloring keys on settings and steps
    ├── spec_pre_post.md      pre and post at run time
    ├── spec_pty.md           pty: true recording
    └── render: ───────────────┐
                               ▼
                          spec_cast.md     .cast file (the canonical output)
                               ├── read by external tools (agg, asciinema play, …)
                               ├── read by spec_svg.md (built-in SVG renderer)
                               └── read by spec_mp4.md (frames → ffmpeg)
                                      ├── spec_png.md  one frame
                                      └── spec_gif.md  the frames with one palette
                               ▲
spec_cli.md ───────────────────┘    runs everything above
spec_install.md ─── NuGet, npm, Scoop, GitHub Releases
spec_playground.md ─ the same code in WASM: replays recorded output into a cast, renders it as spec_svg.md does
```

One spec owns each topic. Other specs link to it and do not repeat it.

| Topic | Owner |
|---|---|
| YAML keys, step exit codes | [spec_scenario.md](spec_scenario.md) |
| Cast header and events | [spec_cast.md](spec_cast.md) |
| Style values and ranges for coloring | [spec_highlight.md](spec_highlight.md) |
| CLI flags, messages, exit codes | [spec_cli.md](spec_cli.md) |
| PTY recording behavior | [spec_pty.md](spec_pty.md) |
| VT emulation, timing, layout shared by all renderers | [spec_svg.md](spec_svg.md) |
| Raster frames, fonts, encoding | [spec_mp4.md](spec_mp4.md) |

## Where to Look

| I want to… | Read |
|---|---|
| Write or review a scenario | [spec_scenario.md](spec_scenario.md) |
| Get completion in an editor, or have an AI agent write a scenario | [spec_scenario.md](spec_scenario.md) → Editor schema, Agent skill |
| Tune the replay of a long command (`docker build`, `sleep`) | [spec_scenario.md](spec_scenario.md) → Output timing (pipe and PTY) |
| Add setup or teardown commands | [spec_scenario.md](spec_scenario.md) → `pre` and `post`, then [spec_pre_post.md](spec_pre_post.md) |
| Color output, typed text, or stderr | [spec_highlight.md](spec_highlight.md) |
| Record a TUI, or drive it with keys | [spec_pty.md](spec_pty.md) |
| Operate a TUI by hand during the recording | [spec_pty.md](spec_pty.md) → Interactive PTY |
| Know which environment the commands see | [spec_scenario.md](spec_scenario.md) → Command Environment |
| Hide secrets, names, or paths | [spec_scenario.md](spec_scenario.md) → Masking secrets, Masking personal details, Paths in the recording |
| Understand the `.cast` file or agg compatibility | [spec_cast.md](spec_cast.md) |
| Run scenetake from the command line | [spec_cli.md](spec_cli.md) |
| Install scenetake | [spec_install.md](spec_install.md) |
| Choose between SVG and mp4 | [spec_mp4.md](spec_mp4.md) → Motivation |
| Make a GIF, a PNG, or a still SVG | [spec_gif.md](spec_gif.md), [spec_png.md](spec_png.md), [spec_svg.md](spec_svg.md) → Still SVG |
| Know what happens when `pre`, rendering, or `post` fails | [spec_pre_post.md](spec_pre_post.md) |
| Know why a cast changes, or does not, after an edit | [spec_scenario.md](spec_scenario.md) → Determinism, Recording again |
| Know how the playground shows output without running commands | [spec_playground.md](spec_playground.md) → Outputs File, Replay |
