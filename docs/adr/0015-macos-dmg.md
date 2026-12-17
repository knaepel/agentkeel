# 15. macOS ships as a DMG with the app bundle

Date: 2026-12-08 · Status: accepted

## Context

macOS releases so far carried only a tar.gz of loose binaries, which people had to wire up by hand. Linux has the AppImage (`build/appimage.sh`); Windows needs no installer yet. `build/macos-app.sh` now builds `AgentKeel.app` with `AgentKeel`, `keel` and `keel-run` together in `Contents/MacOS`, so `keel-run` stays next to its callers as on the other platforms, and packs it into a drag-to-Applications DMG.

## Decision

- The release workflow builds `AgentKeel-<version>-osx-arm64.dmg` next to the tar.gz; the tar.gz stays for agents and CLI-only setups.
- The bundle is **signed ad hoc** (`codesign --sign -`). Real signing with an Apple Developer ID and notarization needs an Apple account and secrets in CI; until then, a downloaded DMG must be approved once in Gatekeeper. This is stated, not hidden.
- DMG instead of `.pkg`: a pkg installer runs with root and edits system state, while the app only needs to be dropped into `/Applications`, where its tools sit at a stable path and no first-start copying step (as on AppImage/Linux) is required.

## Consequences

The DMG is built by one script that only the CI needs to call; it needs the .NET SDK plus macOS built-ins (`sips`, `iconutil`, `codesign`, `hdiutil`). When notarization arrives, only the signing step in the script and two secrets in CI change.
