# 2. Write native agent configuration instead of running a gateway

Date: 2026-11-26 · Status: accepted

## Context

Two approaches exist: write each agent's native config, or give every agent one entry pointing to an aggregating proxy.

## Decision

AgentKeel writes native per-server entries. A gateway may become an optional per-agent mode later.

## Consequences

Agents work when AgentKeel is not running and keep their MCP UI, OAuth and per-project working directory. AgentKeel needs one adapter per agent format, must preserve unknown keys and comments, and must patch files the agent itself rewrites (`~/.claude.json`) atomically.
