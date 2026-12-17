# 11. Task-based navigation, a changes bar and per-conflict decisions

Date: 2026-11-30 · Status: accepted

## Context

The app's tabs mirrored CLI commands (matrix, plan and sync, skills, vault). Writing to the agents was a separate tab, conflicts could only be overwritten all at once, the matrix did not explain why an agent lacked a server, and servers of project-only groups did not appear in it.

## Decision

- A sidebar with Overview, MCP servers, Skills, Agents, Secrets, Chats and Settings. MCP servers and skills are a list with a detail pane; the matrix is an alternative view.
- Editing the catalog saves immediately and can be undone once. A bar at the bottom always says what is not yet in the agents and offers Review, Apply now and Undo. Applying writes servers and skill links together.
- A conflict is resolved per server and agent file: take the agent's version into the catalog, or overwrite it with the catalog (`KeelService.Plan` and `Apply` take a set of single overwrites).
- `KeelService.Assignment` explains why a server does or does not reach an agent; the matrix shows servers of project-only groups as "in projects".
- The app bundles the Inter font so text renders the same on every platform.

## Consequences

The CLI's `--force` keeps its meaning for all conflicts at once. Undo covers the last catalog change only; deleted servers and skills are recoverable from the backup folder.
