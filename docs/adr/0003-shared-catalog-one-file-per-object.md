# 3. Share the catalog through a synced folder, one file per object

Date: 2026-11-26 · Status: accepted

## Context

The same servers and skills are used on several machines. A file-sync service (e.g. Nextcloud) is already in place for skills.

## Decision

The catalog lives in a user-chosen synced folder. Scopes are folders; every server, skill, instruction block and secret is its own file. Machine-specific data (workspace paths, overrides, last written state, backups) stays local and is never synced. The catalog uses portable placeholders instead of absolute paths.

## Consequences

Sync conflicts affect a single object; AgentKeel detects conflict copies and offers a merge. Changes arriving from another machine are applied by the tray app or `keel sync`.
