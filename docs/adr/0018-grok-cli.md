# 18. Grok CLI is a core agent

Date: 2026-12-21 · Status: accepted

## Context

Grok and Codex both store MCP servers in named TOML tables. Grok uses different
header fields, supports SSE and can disable servers in a separate list.

## Decision

Detect Grok by its home folder and include it in sync by default. Share the
TOML table writer with Codex, keeping each format's server fields separate.

## Consequences

Grok reads catalog skills through the existing shared links. AgentKeel also
scans Grok's own skills and writes the managed block in its global AGENTS.md.
Grok decides whether to trust project configuration.
