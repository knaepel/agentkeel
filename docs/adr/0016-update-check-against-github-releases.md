# 16. AgentKeel looks for a newer version in its GitHub releases

Date: 2026-12-12 · Status: accepted

## Context

AgentKeel had no way to tell that a newer version exists. People run it from an AppImage, a DMG or a zip, none of which update themselves, so a fix only reached those who looked at the repository. The app also showed no version at all, and a build from source reported a stale `0.1.0`.

Until now AgentKeel made network calls only for the library sources and the OAuth probe of a remote server, both started by the user. A check that runs on its own is a new kind of call and needs a stated rule.

## Decision

- The app asks `api.github.com` for the project's public release list **at most once a day**, at start and while it runs in the tray. The request carries nothing about the machine or the catalog beyond the usual `AgentKeel/<version>` user agent. No account, no token, no telemetry.
- The answer is kept in the local state folder (`update-check.json`). Whether a release is newer is worked out from that copy, so starting the app does not call GitHub again.
- **Settings** has a switch (`check_updates` in `config.toml`, on by default) and **Check now**. `keel update` does the same check for agents and scripts; `keel update on|off` sets the switch.
- A newer release shows as a to-do on the Overview and under Settings, with **What's new…**: the release notes of every version since the installed one, and a button that opens the download page. While the window is hidden, Linux also gets a desktop notification.
- Drafts, pre-releases and tags that are not a plain `v1.2.3` are ignored. A build from source has no version (`0.0.0`) and does not check on its own.
- Release notes are the version's section of `CHANGELOG.md`; the release workflow fails when a tagged version has none.
- AgentKeel **only reports**. It does not download or install anything yet.

## Consequences

The release list is one more host in the network rule in `AGENTS.md`. Unauthenticated calls to the GitHub API are limited per IP address; one call a day stays far below that, and a failed check is silent unless the user asked for it.

Installing the new version stays manual on every platform. Replacing the running app is a separate decision: it depends on the package format per platform, on signed downloads, and on `keel-run`, which sits at a fixed path and may be running while agents have servers open.
