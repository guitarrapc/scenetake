# Installation Specification

Status: **Implemented**

## Motivation

scenetake ships as a **native binary** (NativeAOT). **GitHub Release assets are the single source of truth** for prebuilt binaries. npm and Scoop repackage or reference those assets. They do not build scenetake.

| Channel | Primary audience | Platform selection | Node.js required |
|---|---|---|---|
| [GitHub Releases](https://github.com/guitarrapc/scenetake/releases) | Anyone | User picks the archive | No |
| NuGet (`dotnet tool install -g scenetake`) | .NET developers | Automatic (install RID) | No |
| npm (`scenetake`) | Node / npm users | Automatic (`optionalDependencies`) | Yes (runtime wrapper only) |
| Scoop | Windows users | Automatic (`architecture` in manifest) | No |

| Channel | Deployment | .NET runtime | Binary source | OS | Update |
|---|---|---|---|---|---|
| GitHub Releases | NativeAOT self-contained | Not required | Prebuilt per-RID archives | Linux, macOS, Windows | Download a new release |
| NuGet | Framework-dependent | Required (.NET 10) | Built from source in CI | Hosts with the .NET 10 runtime | `dotnet tool update -g scenetake` |
| npm | NativeAOT self-contained | Not required | Release archives, repackaged into `@scenetake/*` | Linux, macOS, Windows | `npm update -g scenetake` |
| Scoop | NativeAOT self-contained | Not required | Release zip | Windows only | `scoop update scenetake` |

## GitHub Releases

Each tagged release publishes eight archives plus checksum sidecars. `<arch>` is `amd64` (x64) or `arm64`.

| Platform | Archive | Contents |
|---|---|---|
| Linux, glibc | `scenetake-linux-<arch>.tar.gz` | `scenetake` |
| Linux, musl (Alpine) | `scenetake-linux-musl-<arch>.tar.gz` | `scenetake` |
| macOS | `scenetake-osx-<arch>.tar.gz` | `scenetake`, `minipty_spawn_helper` |
| Windows | `scenetake-win-<arch>.zip` | `scenetake.exe` |

The binary needs nothing installed beside it: no .NET runtime and no ICU.

### Platform minimums

| Platform | Minimum | Held by |
|---|---|---|
| Linux, glibc | glibc 2.28: RHEL 8 and its rebuilds, Debian 10, Ubuntu 20.04, and later | Linked in AlmaLinux 8 (glibc 2.28) |
| Linux, musl | musl 1.2.3: Alpine 3.17 and later | Linked in Alpine 3.17 (musl 1.2.3) |
| macOS | macOS 12.0 | NativeAOT and MiniPty's `minipty_spawn_helper` build for 12.0 |
| Windows | Windows 10 1809 for PTY steps, MiniPty's ConPTY minimum | Not checked here |

The floors come from .NET 10 (oldest glibc 2.28) and MiniPty (glibc 2.27, musl 1.2.3), not from scenetake.

- **Symbol versions follow the link-time glibc.** The linker binds each libc symbol to the newest version that glibc has. Thus the link must see the old glibc.
- **No ICU.** scenetake builds with `InvariantGlobalization`, formats with the invariant culture, and compares ordinally. No output depends on culture data, and the binary starts where libicu is missing (Alpine, minimal images).
- **macOS 12.0 is declared, not run.** Hosted runners go back only to macOS 15. CI runs the macOS binaries built on macOS 26 on macOS 15, and checks their `minos`.
- **CI holds the floors.** It links and smoke-tests each Linux binary in a floor container without ICU. A check fails a binary that needs a glibc above 2.28, links a library outside the C library (Linux) or outside `/usr/lib` and `/System/Library` (macOS), declares a `minos` other than 12.0, or has MiniPty's shim beside it instead of linked in.

### Binary size

Policy: keep the binary small only in ways that do not slow it down. The chosen options are smaller with no measured loss of speed, and outputs stay byte-identical. `src/Scenetake/Scenetake.csproj` sets them for every publish:

| Setting | What it does |
|---|---|
| `OptimizationPreference=Size` | Compiles for size. On Windows it also dehydrates runtime data, which ILCompiler does by default only off Windows. |
| `IlcFoldIdenticalMethodBodies=true` | Folds every set of identical method bodies into one, not only generic instantiations. |

New code costs more than its size suggests when it brings new generic instantiations. Native AOT compiles a generic again for each value type. Thus prefer loops and classes over LINQ on value tuples and record structs.

Nothing serializes YAML: one serialize call keeps VYaml's serializer and emitter in the binary. The unknown-key check reads the schema that VYaml's source generator emits.

| Not chosen | Reason |
|---|---|
| `StackTraceSupport=false` | Exceptions lose method names, and `--verbose` prints the stack of an error that stops the run. |
| `UseSystemResourceKeys=true` | Framework exception messages, printed after `Error:`, become resource keys. |
| `IlcScanReflection=false` | Little gain, and it can drop members that reflection finds. |

## NuGet (dotnet global tool)

A **framework-dependent** global tool, not NativeAOT. Install needs the .NET 10 SDK, and the tool needs the [.NET 10 runtime](https://dotnet.microsoft.com/download). MiniPty native assets resolve at install time for the host RID.

```sh
dotnet tool install -g scenetake
dotnet tool update -g scenetake
```

| Item | Value |
|---|---|
| Package ID | `scenetake` |
| Command | `scenetake` (`ToolCommandName`) |
| Version source | `Directory.Build.props` → MSBuild `Version` |
| Build | `dotnet pack src/Scenetake/Scenetake.csproj -c Release` |

`nuget-publish` runs **after** `release`, so a failed NativeAOT build, smoke test, or release step blocks the push. It pushes at once with [trusted publishing](https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing) for `release.yaml`: an OIDC login gives a short-lived key, then `dotnet nuget push` runs. Before the first automated push, the maintainer reserves the `scenetake` package ID on nuget.org. The secret `SYNCED_NUGET_USER` holds the nuget.org **username** (not email).

```
verify → publish (matrix) → release → nuget-publish
                                    └→ npm-stage
```

## npm

npm cannot run native code at install time in a portable way, and from npm v12 lifecycle scripts such as `postinstall` are **off by default**. scenetake therefore uses the **optionalDependencies + per-platform package** pattern. **No install scripts.**

### Package layout

Nine packages under the [`@scenetake` npm organization](https://www.npmjs.com/org/scenetake). The meta package lists the eight platform packages in `optionalDependencies` at its own version. `<arch>` is `process.arch`: `x64` or `arm64`. Definitions live under `npm/packages/`. Release CI adds the binaries from the GitHub Release assets.

| Package | `process.platform` | C library (`libc`) | Contents |
|---|---|---|---|
| `scenetake` (meta) | any | | `bin/scenetake.js` wrapper only |
| `@scenetake/linux-<arch>` | `linux` | glibc | `scenetake` |
| `@scenetake/linux-<arch>-musl` | `linux` | musl | `scenetake` |
| `@scenetake/darwin-<arch>` | `darwin` | | `scenetake`, `minipty_spawn_helper` |
| `@scenetake/win32-<arch>` | `win32` | | `scenetake.exe` |

After a global install:

```
<npm-global>/lib/node_modules/
  scenetake/                 ← meta (JS wrapper)
  @scenetake/
    win32-x64/                 ← example: only the host match is present
      scenetake.exe
      package.json
```

### Resolution

```mermaid
flowchart TD
  A["npm install -g scenetake"] --> B["Fetch scenetake meta package"]
  B --> C["Try each optionalDependency"]
  C --> D{"@scenetake/* os/cpu/libc\nmatches host?"}
  D -->|yes| E["Install matching platform package"]
  D -->|no| F["Skip without failing"]
  E --> G["Link scenetake → bin/scenetake.js"]
  G --> H["User runs scenetake"]
  H --> I["Read process.platform + process.arch,\nand on Linux the C library"]
  I --> J["Resolve @scenetake/platform-arch[-musl]"]
  J --> K["spawn scenetake(.exe)"]
```

- **Install time.** Only the Linux packages have `libc`. An npm that ignores `libc` installs both Linux packages, and the wrapper picks one.
- **C library at run time.** A glibc Node reports the glibc in `process.report`, and a musl Node reports none. Without a report, the wrapper reads `/usr/bin/ldd`, which names musl on musl systems.
- **Missing package.** The wrapper exits with an error that tells the user to install again for their platform.
- **Same naming rule** at install time and run time, so a good install gives a good first run. CI checks the Linux rule on the runner (glibc) and in Alpine (musl).

### Publishing

On tag push, CI assembles the nine packages from the archives and runs `npm stage publish` for each platform package, then the meta package. The maintainer publishes with `npm stage approve <stage-id>` and 2FA. Trusted publishing on the `@scenetake` org should allow `npm stage publish` from GitHub Actions and keep direct `npm publish` off for automation tokens.

- **Approve the platform packages before the meta package.** Its `optionalDependencies` must point at versions that exist.
- **A first release** needs a manual `npm publish --access public`, because staging expects the package to exist. On a 404 from `npm view`, CI packs it as the `npm-first-publish` artifact and stages the others. Other `npm view` failures stop the run, so an outage cannot drop a package. The maintainer then publishes the tarball, approves the meta package, and sets up trusted publishing.
- **CI packs that tarball** because Windows file systems have no executable bit.

## Scoop

Scoop downloads the **same GitHub Release zip**, verifies its SHA-256 hash, and puts `scenetake.exe` on the PATH with a shim. `checkver: github` and `autoupdate` track new releases.

| Host (`architecture`) | Archive |
|---|---|
| `64bit` | `scenetake-win-amd64.zip` |
| `arm64` | `scenetake-win-arm64.zip` |

Manifest: [`guitarrapc/scoop-bucket` → `bucket/scenetake.json`](https://github.com/guitarrapc/scoop-bucket/blob/master/bucket/scenetake.json)

```powershell
scoop bucket add guitarrapc https://github.com/guitarrapc/scoop-bucket
scoop install scenetake
```

## Version alignment

Release versions must be the same in:

- The Git tag (`v1.4.0`) and the GitHub Release asset URLs (`.../v1.4.0/...`)
- `Directory.Build.props` (`1.4.0`), which also sets the NuGet version
- All `npm/packages/*/package.json` versions and the meta `optionalDependencies` pins
- The Scoop manifest `version`, URLs, and `hash`

The `verify` job enforces the npm and props versions at tag time. The Scoop manifest is updated separately.

## See also

- [README.md](../../../README.md), [npm/README.md](../../../npm/README.md), [release.yaml](../../workflows/release.yaml), [spec_cli.md](spec_cli.md)
