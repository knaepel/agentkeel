# 7. Further clients are synced only when enabled

Date: 2026-11-26 · Status: accepted

## Context

AgentKeel knows eleven clients beyond the five core agents (editors such as Cursor, VS Code and Zed). Many people have them installed without using MCP in them, and their settings files often hold much more than MCP servers.

## Decision

Further clients are detected and shown in the matrix as soon as their file exists, but they take part in sync only after `keel clients enable <id>` (stored in the machine settings). Core agents always take part.

## Consequences

Installing AgentKeel never rewrites an editor's settings unasked. Enabling is per machine.
