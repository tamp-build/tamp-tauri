# Changelog

All notable changes to **Tamp.Tauri.V2** are recorded here.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/);
versions follow [SemVer](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.4.0] - 2026-12-28 - `tauri signer` works, and `--ci` only where it exists

**Did you make an updater key with `Tauri.Signer.Generate(...).SetPassword(...)` on 0.2.0 to 0.3.0? That key has an empty password.** Anyone who gets the key file can sign updates with it. Make a new key pair. An installed app accepts only updates signed for the public key it was built with, so first ship one update that is signed with the old key and contains the new public key. To sign with the old key, give an empty password, `new Secret("old key", "")`: with your real one the CLI says "Wrong password for that key".

Everything below was checked with `@tauri-apps/cli` 2.13.1 and 2.0.0.

### Fixed

- **`Tauri.Info`, `Tauri.Icon`, `Tauri.Migrate`, `Tauri.Signer.Sign` and most `Tauri.Raw` calls failed with `unexpected argument '--ci'`** ([#19](https://github.com/tamp-build/tamp-tauri/issues/19)). `--ci` was added to every verb; of the typed ones only `build` and `signer generate` have it. The 0.1.0 entry below, which says every verb gets it, was wrong. You can remove a `.SetCi(false)` that you added to get past the error.
  - `Tauri.Raw` now passes exactly the arguments you give it. **If you call a verb that has `--ci` through `Raw`** (`init`, `bundle`, `build`, `signer generate`, the mobile verbs), add `"--ci"` to the arguments yourself, or the CLI can stop and ask a question. It also reads the `CI` variable, which most build servers set.
  - `SetConfigPath` on a verb without `--config` now throws and names the verb. The CLI refused such a call before.

- **`Tauri.Signer.Generate` ignored the password** ([#20](https://github.com/tamp-build/tamp-tauri/issues/20)). It was put in an environment variable that `tauri signer generate` does not read. It is now passed with `--password`, the only way the CLI accepts it.
  - The password is therefore on the command line of that one command. Tamp masks it in its own output, but the operating system's process list shows it while the command runs. The 0.2.0 entry below, which says it never is, no longer holds for `Generate`.
  - `SetPassword` with a null or empty secret throws, instead of making a key without a password. So does a password with one of `" % & | < > ^` when the CLI is a batch file, as it is for an npm install on Windows: `cmd.exe` would change it.
  - `SetNoPassword()` failed, because it emitted a `--no-password` flag that does not exist. It now makes a key without a password.

- **`Tauri.Signer.Sign` could not use a key file** ([#21](https://github.com/tamp-build/tamp-tauri/issues/21)). The path went to `-k`, which takes the key itself. A key given as text did work, but was on the command line and was not masked. If you signed that way and your build logs or process lists are open to others, replace the key.
  - The key and its password now reach the CLI in environment variables only. Both the current names and the ones tauri-cli 2.0 to 2.9 reads are set, so the password also works on those versions.
  - `SetForce()` emitted `-f`, which is the key path option, so the call failed.

### Added

- `TauriSignerSignSettings.SetPrivateKeyPath(string)` for a key file and `SetPrivateKey(Secret)` for the key itself, with the properties `PrivateKeyPath` and `PrivateKeySecret`. Set exactly one.

### Deprecated

- `SetPrivateKey(string)` and `PrivateKey` on the sign settings. They still work: text that is a key is treated as a secret, anything else as a path.
- `SetForce()` and `Force` on the sign settings. They do nothing: the CLI always replaces an existing `.sig`.

## [0.3.0] - 2026-11-20 - .NET 11 in, .NET 8 and .NET 9 out

### Changed

- **Multi-targets `net10.0;net11.0`** instead of `net8.0;net9.0;net10.0` ([ADR 0015](https://github.com/tamp-build/tamp/blob/main/docs/adr/0015-target-framework-strategy.md)). .NET 11 shipped 2026-11-10 and .NET 8 and .NET 9 reached end of support the same day; the rule is to add a TFM the day a release ships and drop one the day Microsoft ends its support. `global.json` pins SDK 11.0.100.

  **If you target `net8.0` or `net9.0`, stay on the previous version** — this one carries no assets your project can resolve.

- **`Tamp.*` pinned to 1.21.0**, which carries a SARIF fix worth knowing about if this project's output is read as evidence: before 1.21.0, a SARIF result whose scanner omitted `level` was read as `none` — the least severe value — instead of the declared `warning`, on every runtime before net11 ([tamp#166](https://github.com/tamp-build/tamp/issues/166)).

- **Publishing moved to nuget.org trusted publishing (OIDC).** The `tamp_nuget_api_key` org secret expired 2026-11-01 along with every other pre-2026-08-17 nuget.org key. The publish job now mints a short-lived key from its own OIDC token, so there is no long-lived credential to rotate or leak.

## [0.2.2] — 2026-09-27

### Added

- Package now ships XML documentation files (`.xml`) alongside the assembly, so consumers get IntelliSense and API docs. (Mirrors [tamp-build/tamp#3](https://github.com/tamp-build/tamp/pull/50).)


## [0.2.1] — pending — `CargoBuildSettings.AsTauriShell()` cargo-side helper (TAM-205)

### Added

- **`CargoBuildSettings.AsTauriShell()`** — cross-package extension method
  (defined in `Tamp.Tauri.V2`, extends `Tamp.Cargo.CargoBuildSettings`) that
  idempotently adds the workspace-qualified `tauri/custom-protocol` cargo
  feature. Closes the loop for adopters who bypass `Tauri.Build(...)` to
  access cargo-only knobs (custom profiles, linker overrides) that
  tauri-cli doesn't surface to its inner cargo invocation.

  ```csharp
  Cargo.Build(CargoBin, s => s
      .SetWorkingDirectory(SrcTauri)
      .SetProfile("fast-release")     // tauri-cli doesn't expose --profile
      .AsTauriShell()                  // adds tauri/custom-protocol idempotently
      .SetLocked());
  ```

  Without `tauri/custom-protocol`, the release-built Tauri shell silently
  runs in dev mode at runtime — a notoriously expensive bug class because
  compile / sign / package all succeed but the distributed binary fails
  to launch correctly. `AsTauriShell` is the cargo-side mirror of
  `TauriBuildSettings.EnableCustomProtocol()` (from 0.2.0).

### Dependencies

- `Tamp.Tauri.V2` now depends on `Tamp.Cargo` (>= 0.2.0). Adopters using
  `Tamp.Tauri.V2` will pick up `Tamp.Cargo` transitively. The cross-package
  reference is justified — adopters using Tauri almost always pair it with
  Cargo, and the `AsTauriShell` extension is intrinsically Tauri-flavored
  even though it operates on a Cargo type.

### Why

DasBook canary friction batch #3 #8 (2026-05-13). DasBook needed
`--profile fast-release` because of an MSVC 14.50 fat-LTO crash; tauri-cli
doesn't surface `--profile` for its inner cargo invocation, so they
bypassed `Tauri.Build()` and went straight to `Cargo.Build(CargoBin, s =>
...)`. The bypass lost access to the `EnableCustomProtocol()` we shipped
in 0.2.0 specifically for them.

### Tests

- 7 new tests in `TauriCargoExtensionsTests` covering: feature added,
  idempotency (multiple calls = single feature entry), composition with
  adopter-added features (order preserved), no duplication when feature
  was added manually first, return-same-instance for chaining, null guard,
  full DasBook-style pipeline composition.

## [0.2.0] — pending — typed `tauri signer` verbs (TAM-190) + `EnableCustomProtocol()` (TAM-201)

### Added — `EnableCustomProtocol()` convenience (TAM-201)

- **`TauriBuildSettings.EnableCustomProtocol()`** — adds the canonical
  workspace-qualified Tauri cargo feature `tauri/custom-protocol`. Idempotent
  (re-calling does not duplicate). Without this feature, a release-built Tauri
  shell silently runs in dev mode at runtime — an expensive bug class to
  diagnose because compile/sign/package all succeed.

  ```csharp
  Tauri.Build(TauriCli, s => s
      .SetTarget("x86_64-pc-windows-msvc")
      .AddBundles("msi", "nsis")
      .EnableCustomProtocol());        // formerly: .AddFeature("tauri/custom-protocol")
  ```

  Filed from the DasBook canary (2026-05-13). The functional surface always
  existed via `AddFeature(...)` / `AddFeatures(...)`; this method is
  ergonomics + typo-avoidance + documents the bug class in xmldoc.

  4 new unit tests in `TauriTests`: feature added correctly, idempotence,
  composition with other features, `Same`-instance return for chaining.

### Added — typed `tauri signer` verbs (TAM-190)

- **`Tauri.Signer.Generate(...)`** — `tauri signer generate -w <path>`. Produces
  a minisign key pair for use with Tauri's updater. `SetWriteKeysPath(path)`
  required. `SetForce()` for overwrite. `SetPassword(Secret)` routes the key
  password via the `TAURI_SIGNING_PRIVATE_KEY_PASSWORD` environment variable —
  never via CLI flag, never on the process arg table. `SetNoPassword()` for
  unprotected key flows; mutually exclusive with `SetPassword`.

- **`Tauri.Signer.Sign(...)`** — `tauri signer sign -k <key> <file>`. Signs an
  artifact and writes `<file>.sig` next to it. `SetFile(path)` and
  `SetPrivateKey(keyOrPath)` required. `SetPassword(Secret)` routed via env var
  the same way. `SetForce()` to overwrite an existing signature.

Both verbs originally deferred from 0.1.0 because `Secret.Reveal()` required
`InternalsVisibleTo` on Tamp.Core. Tamp.Core 1.6.0 made `Reveal()` public +
TAMP004-analyzer-gated; the `*Settings` class-name suffix here is the canonical
approved context, so no IVT entry was ever needed. The deferral became a no-op
once 1.6.0 shipped — TAM-190 picked it up cleanly.

### Tests

- 11 new unit tests in `TauriTests`: WriteKeysPath required, force flag,
  password → env routing (and never argv), Password ⊕ NoPassword mutual
  exclusion, NoPassword standalone, sign requires File + PrivateKey, sign
  emits `-k` + positional file, sign force flag, sign password → env routing.

## [0.1.0] - 2026-05-13

### Added

- Initial release. Wraps the Tauri 2.x CLI (`@tauri-apps/cli`). Verb surface:
  `Build`, `Info`, `Icon`, `Migrate`, `Raw`. Filed under TAM-188.

- **`Tauri.ExternalBinPath(srcTauriDir, name, targetTriple, isWindows?)`** — load-bearing
  helper that computes the absolute path Tauri expects for an external binary sidecar:
  `<srcTauri>/binaries/<name>-<target-triple>[.exe]`. Makes the sidecar staging path a
  typed value flowing through the build graph instead of a memo. Addresses the live class
  of bug DasBook's brief flagged where a Rust binary lands at the wrong staging directory
  because the file-copy step lives in human memory.

- **`Tauri.HostTargetTriple()`** — convenience for the "build for current platform" case.
  Returns `x86_64-pc-windows-msvc` / `x86_64-unknown-linux-gnu` / `aarch64-pc-windows-msvc`
  etc. based on `RuntimeInformation`.

- `--ci` flag defaults to ON for every verb (turn off via `.SetCi(false)` for interactive
  invocations).

- `TauriBuildSettings` covers `--bundles` (comma-joined), `--target`, `--no-bundle`,
  `--debug`, `--features` (comma-joined), `--bin`, `--runner`.

- `Raw` escape hatch covers verbs not yet typed (`plugin`, `init`, `signer`, etc.).

### Deferred

- **`tauri signer generate` / `tauri signer sign`** intentionally NOT typed in 0.1.0.
  Both pass a signing-key password to the spawned process, which needs `Tamp.Tauri.V2` on
  `Tamp.Core`'s `InternalsVisibleTo` list to `Reveal()` the password safely into
  `TAURI_SIGNING_PRIVATE_KEY_PASSWORD`. Filed as **TAM-190** for the 0.2.0 wave.
  DasBook (the 0.1.0 canary) doesn't sign updater artifacts so this isn't blocking.
  Adopters who need signing now can use `Tauri.Raw(tool, "signer", "generate", ...)` and
  manage `TAURI_SIGNING_PRIVATE_KEY_PASSWORD` on their own env.

### Notes

- Second non-.NET satellite after `Tamp.Cargo`. Continues the toolchain-wrapper pattern
  established there (settings classes derive from `TauriSettingsBase`, fluent setters
  return `this`, object-init overloads parallel each fluent overload, `Raw` escape hatch).

- Tool resolution typically via `[FromNodeModules("tauri")]` since adopters install via
  npm's `@tauri-apps/cli`. Alternative paths (`[FromPath("tauri")]` for global installs,
  `npx tauri` for npx-mediated invocations) work with the same wrapper.

- 19 unit tests cover positive + negative cases including the `ExternalBinPath` contract
  (Windows `.exe` suffix inference, Linux/macOS no-suffix, explicit `isWindows` override,
  empty-arg rejection) and the `HostTargetTriple` runtime detection.
