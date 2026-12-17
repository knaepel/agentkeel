# 1. The catalog is the single source of truth

Date: 2026-11-26 · Status: accepted

## Context

Agents store MCP servers and skills in different formats. Earlier tooling treated one agent (Claude Code) as leading and copied its configuration to the others. Automatic two-way sync between agents produces ping-pong updates and unclear winners.

## Decision

AgentKeel keeps its own catalog as the only source of truth; agents are targets. A change made directly in an agent is detected as drift by comparing catalog, last written state and the agent's current file. The user decides per item: adopt into the catalog or overwrite the agent. "Agent X wins everything" exists only as an onboarding default.

## Consequences

AgentKeel must store the last written state per agent file and machine. No silent overwrites; every write is previewed and backed up.
