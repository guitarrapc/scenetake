# Pre/Post Command Specification

Status: **Implemented**

## Motivation

Scenarios often need setup and teardown around the recorded `steps`. Top-level `pre` and `post` run these commands outside the recording. A failed recorded step can be legitimate demo content, but a failed setup or teardown fails the run.

## Scope

### In scope

- `pre` runs before `steps`. `post` runs last: after the cast write and any render, or when the run stops with an error after `pre` succeeded.
- They use the `shell` and `cwd` of `steps`. Shell state carries through them as between steps ([spec_scenario.md](spec_scenario.md) → Shell state across steps).
- `post` runs after every `background: true` command has ended ([spec_scenario.md](spec_scenario.md) → Background steps).
- stdout and stderr show in the CLI, never in the cast ([spec_cast.md](spec_cast.md) → Recording boundary).
- stdin is closed, as for a pipe step ([spec_scenario.md](spec_scenario.md) → Command Environment).

### Out of scope

- Step-level `pre` or `post`, and map entries. A `show: none` step runs between steps as `pre` does ([spec_scenario.md](spec_scenario.md) → What a step shows).
- Coloring, timing, or display metadata on these commands.
- Recording, retrying, or continuing past a failed `pre` or `post` command.

## Failure Behavior

| Phase | On failure |
|---|---|
| Validation before `pre` | No commands run. Exit `1`. It checks input parsing, render settings, terminal size, step structure, conflicting keys, `cwd`, outputs, mp4 requirements, and shell resolution ([spec_scenario.md](spec_scenario.md) → Execution Order). |
| `pre` | Stop at once. Skip `steps`, cast writing, and `post`. Return the failed command's exit code. |
| Output validation after `pre` | Skip recording and cast writing. Run `post`. ([spec_cli.md](spec_cli.md) → Output Paths) |
| Recorded step exit | Warn on a non-zero exit and continue. `continue-on-error: true` removes the warning. `--strict` stops at unexpected failures, keys that did not play, and failed background commands ([spec_scenario.md](spec_scenario.md) → Step exit codes). |
| `show: none` step exit | Stop recording, also without `--strict`, unless the step sets `continue-on-error: true`. Skip cast writing. Run `post`. |
| `background: true` step not ready | The same. The command exited before its `wait` text, or the text did not come within `wait-timeout`. |
| Fatal recording error | Skip cast writing. Run `post`. Examples: PTY startup failure, loss of a required terminal. |
| Cast write | Run `post`. |
| `post` | Stop at once. Skip the other `post` commands and keep the cast. Return the failed command's exit code. |

Where a row runs `post`, the exit code is `1`, or the failed `post` command's code. Every error after a successful `pre` runs `post`, and `post` comes after the cast write, so a failed teardown keeps the recording.

Without `--strict`, scenetake exits `0` despite non-zero recorded step exits, unless another failure occurs.
