# 10. Mistral Vibe CLI is a core agent

Date: 2026-12-03 · Status: accepted

## Context

Vibe (Mistral's coding agent) keeps user-level MCP servers as `[[mcp_servers]]` array-of-tables in `~/.vibe/config.toml` (`VIBE_HOME` overrides the folder), project-level ones in `.vibe/config.toml` of trusted folders, and reads skills from `~/.vibe/skills` and `.vibe/skills`. Like Codex, its config is TOML, but unlike Codex each server is its own array element with a `name` key, not a `[mcp_servers.<name>]` table.

## Decision

Vibe is a core agent (always synced): `VibeFormat` rewrites only the `[[mcp_servers]]` blocks of managed servers on the text, so comments, other tables and unmanaged keys (`startup_timeout_sec`, the `[mcp_servers.auth]` sub-table) survive. Remote servers are written with `transport = "streamable-http"`; Vibe has no per-server `enabled` key, so disabled catalog servers are left out. Skills link into `~/.vibe/skills` and `.vibe/skills`, and the managed instruction block goes to `~/.vibe/AGENTS.md`.

## Consequences

Vibe takes part in `keel sync`, the matrix and skill linking without opt-in. Two Vibe quirks are handled explicitly: it starts stdio servers with a scrubbed environment and does not expand `${VAR}`, so vault servers get the literal `DBUS_SESSION_BUS_ADDRESS`/`XDG_RUNTIME_DIR` in `env` on Linux, and a `Bearer ${VAR}` header becomes `[mcp_servers.auth]` static `api_key_env` (Vibe resolves the variable itself); OAuth catalog servers are written with `type = "oauth"` and need `/mcp login <name>` once. Chat handoff from Vibe sessions (`~/.vibe/logs/session/`) is not implemented yet.
