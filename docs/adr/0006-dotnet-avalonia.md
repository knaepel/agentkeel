# 6. .NET 10 and Avalonia

Date: 2026-11-26 · Status: accepted

## Context

The app must run on Windows, Linux and macOS, offer drag and drop and a tray icon, and ship a tiny launcher.

## Decision

.NET 10 (LTS) with Avalonia for the UI, a shared `AgentKeel.Core`, the `keel` CLI and a NativeAOT `keel-run`. Distribution via Velopack and AppImage/deb; no Flatpak or MSIX, whose sandboxes block or redirect access to the agents' configuration folders.

## Consequences

MAUI (no Linux) and web-view shells are ruled out. CI builds and tests on all three platforms.
