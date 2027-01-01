# 19. Core agents can be switched off per machine

Date: 2027-01-01 · Status: accepted

## Context

Core agents always took part in sync ([ADR 7](0007-further-clients-opt-in.md)). Someone who wants to look after one agent by hand could exclude it from every server, but skill links and the block in its instruction file came back with the next apply, which the app also runs by itself when a new repository appears.

## Decision

`keel clients disable <id>` and **Stop syncing** work for core agents too. The machine settings list them under `disabled_agents`; core agents stay on by default. A disabled agent is left alone completely: servers, its own global and project skill folders, and its instruction file are neither written nor cleaned up.

## Consequences

Switching off changes nothing in the agent: existing entries and links stay, and AgentKeel remembers which ones are its own, so switching on again or uninstalling cleans up correctly. `.agents/skills` belongs to several agents and is still linked, so an agent that reads it keeps seeing those skills.
