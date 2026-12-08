# Contributing to BydShare

Thank you for your interest! BydShare is an early-release project and **real-device field reports are the most valuable contribution right now**: which phone, which Android version, which car screen / DiLink version, what worked and what did not (the stats overlay screenshot helps a lot).

By participating you agree to follow the [Code of Conduct](CODE_OF_CONDUCT.md). Security issues: see [SECURITY.md](SECURITY.md) (do not open public issues for vulnerabilities).

## Development setup

| Tool | Version |
|---|---|
| .NET SDK | 10.0.404 (pinned in `global.json`, `rollForward: latestPatch`) |
| .NET workload | `maui-android` (`dotnet workload install maui-android`) |
| Android SDK | platform 36 (+ build-tools) |
| JDK | 17 |
| Node.js | 22.22+, 24.15+ or 26+ (Angular 22) |

```bash
git clone https://github.com/Ahmadjarad47/bydShare.git
cd bydShare

dotnet test BydShare.sln                                   # protocol + core tests
dotnet build src/BydShare.Sender -c Debug                  # phone app
dotnet build src/BydShare.Receiver -c Debug                # car screen app

cd web
npm ci
npx ng test --watch=false                                  # web unit + component tests
npx ng build                                               # production build
```

`Directory.Build.props` only sets the Android SDK / JDK locations on Windows when those folders exist and the properties are not already set, so CI and other machines can use `ANDROID_HOME` / `JAVA_HOME` / `-p:AndroidSdkDirectory=...`.

`./build.ps1` (PowerShell) runs everything and produces signed Release APKs in `dist/`. Never commit `signing.props`, `.signing/`, keystores or `dist/` (they are git-ignored).

## Architecture and conventions

- **Thin platform code, pure logic.** Decisions (bitrate control, backoff, gesture building, jitter buffering, touch mapping, key-frame gating, HTTP/WebSocket parsing, ...) live in `src/BydShare.Core` (C#) and `web/src/app/core` (TypeScript) as small, dependency-free classes with unit tests. Android / DOM glue stays as small as possible.
- **One responsibility per class**, explicit seams (interfaces) for platform services; no per-frame allocations in hot paths where avoidable (pooled buffers).
- **The protocol is a contract.** The C# (`BydShare.Protocol`) and TypeScript (`web/src/app/core/protocol`) implementations must stay byte-compatible: change both, regenerate / extend `web/src/app/core/protocol/testdata/protocol-vectors.json`, and bump `ProtocolVersion` for incompatible changes.
- **Tests with every change.** Bug fixes need a regression test when the logic is testable. Android-only code is not unit-tested yet; keep it small and put logic in Core.
- **UI:** Arabic-first (RTL), simple, large touch targets for the car screen; follow the existing raad-ui style (forest green + wheat gold, light/dark).
- **C#:** nullable enabled, file-scoped namespaces, primary constructors where they help, `Log` tag `BydShare`. **TypeScript:** strict, standalone components, signals, `OnPush`.
- **Line endings:** LF (enforced by `.gitattributes`); `.editorconfig` covers indentation.

## Commit style

Short imperative subject (about 72 chars), body explaining *why* when not obvious. Prefer [Conventional Commits](https://www.conventionalcommits.org/) prefixes (`feat:`, `fix:`, `docs:`, `test:`, `refactor:`, `ci:`, `chore:`). One logical change per commit.

## Pull request checklist

- [ ] `dotnet test BydShare.sln` passes
- [ ] `cd web && npx ng test --watch=false && npx ng build` passes (if the web app changed)
- [ ] Both Android apps build in Debug without new warnings (if Android code changed)
- [ ] New logic is covered by tests; protocol changes updated on **both** sides and in the shared vectors
- [ ] Docs updated (README / manuals / CHANGELOG) when behaviour changes
- [ ] No secrets, keystores or personal data added
- [ ] Tested on a real device? Say which one in the PR description (or say it was not)

## Reporting bugs and requesting features

Use the [issue templates](https://github.com/Ahmadjarad47/bydShare/issues/new/choose). For bugs include the phone model and Android version, the car screen / DiLink version, whether you used the native receiver or the web receiver (and which browser), and a screenshot of the stats overlay.
