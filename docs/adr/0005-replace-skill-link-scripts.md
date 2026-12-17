# 5. AgentKeel manages skill links

Date: 2026-11-26 · Status: accepted

## Context

Skills were linked by a separate script per scope into agent and repository folders, run by hand after every new repository or skill.

## Decision

AgentKeel takes over skill linking completely: per-skill links into `~/.claude/skills`, `~/.agents/skills`, workspace roots, repositories and worktrees; `.git/info/exclude` entries; a marked instruction block in the agents' global instruction files; backups of replaced native skills; link state for renames. A watcher links new repositories automatically. Windows uses directory junctions. Existing link state is imported, not recreated.

## Consequences

The earlier script can be retired after migration. Skills are never copied, so they cannot drift.
