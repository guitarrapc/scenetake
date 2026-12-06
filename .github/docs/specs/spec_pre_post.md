# Pre/Post Command Specification

Status: **Implemented**

## Motivation

scenetake records the visible command flow described by `steps`. Scenarios often need setup and teardown around that flow—preparing state, starting helpers, cleaning up—without polluting the cast. Top-level `pre` and `post` run those commands outside the recording.

Failed recorded steps can still be legitimate demo content. Setup and teardown failures should instead fail the scenario run.

## Scope

### In scope

- Top-level `pre` (before `steps`) and `post` (last: after the cast write and any render, or as soon as the run stops with an error after `pre` succeeded).
- Same resolved `shell` and `cwd` as `steps`.
- The shell state carries through them, with bash, zsh, PowerShell, and (folder and variables only) the sh family: a `cd` or `export` in `pre` holds for the steps, and `post` starts where the last step left off ([spec_scenario.md](spec_scenario.md) → Shell state across steps).
- `post` runs after every `background: true` command has ended, so it can remove what they used ([spec_scenario.md](spec_scenario.md) → Background steps).
- stdout/stderr visible in the CLI. Command text and output never written to the cast.
- stdin closed, as for a pipe step: a command that asks for input gets the end of input at once ([spec_scenario.md](spec_scenario.md) → Command Environment).
- Fail-fast for `pre` and `post`.

### Out of scope

- Step-level `pre` or `post`. Map/object entries. A step with `show: none` runs between the steps the way a `pre` command runs before them, and stops the recording when it fails ([spec_scenario.md](spec_scenario.md) → What a step shows).
- Coloring, timing, or display metadata on `pre`/`post` commands.
- Recording, retrying, or continuing past a failed `pre`/`post` command.

YAML structure for `pre`/`post`: [spec_scenario.md](spec_scenario.md). CLI logging: [spec_cli.md](spec_cli.md). What is recorded into the cast: [spec_cast.md](spec_cast.md) → Recording boundary.

## Failure Behavior

| Phase | On failure |
|---|---|
| Validation before `pre` | No commands run. Exit `1`. Checks cover input parsing, render settings, terminal size, step structure, conflicting keys, `cwd`, outputs, mp4 requirements, and shell resolution. See [spec_scenario.md](spec_scenario.md) → Execution Order. |
| `pre` | Stop immediately. Skip `steps`, cast writing, and `post`. Return the failed command's exit code. |
| Output validation after `pre` | Skip recording and cast writing. Run `post`. Exit `1`, or return the failed `post` command's code. See [spec_cli.md](spec_cli.md) → Output Paths. |
| Recorded step exit | Normally, warn on non-zero exits and continue. `continue-on-error: true` suppresses the warning. `--strict` stops unexpected failures, keys that did not play, and background commands that failed. See [spec_scenario.md](spec_scenario.md) → Step exit codes. |
| `show: none` step exit | Stop recording, with or without `--strict`, unless the step sets `continue-on-error: true`. Skip cast writing. Run `post`. Exit `1`, or return the failed `post` command's code. |
| `background: true` step not ready | The same: the command exited before its `wait` text, or the text did not come within `wait-timeout`. |
| Fatal recording error | Skip cast writing. Run `post`. Exit `1`, or return the failed `post` command's code. Examples include PTY startup failure or loss of a required terminal. |
| Cast write | Run `post`. Exit `1`, or return the failed `post` command's code. |
| `post` | Stop immediately. Skip remaining `post` commands and retain the cast. Return the failed command's exit code. |

Without `--strict`, scenetake exits `0` despite non-zero recorded step exits, unless another failure occurs.

## Lessons Learned

- Cleanup belongs after cast write so users keep the recording when teardown fails.
- Errors after successful setup previously skipped cleanup. Examples included invalid step keys, PTY startup failure, and an output folder removed by a step. PTY and cast-write failures also produced unhandled exceptions. Step keys now undergo validation before `pre`. Errors after successful setup still run `post`.
