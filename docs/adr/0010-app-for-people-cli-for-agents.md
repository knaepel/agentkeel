# 10. The app is for people, the CLI for agents

Date: 2026-11-30 · Status: accepted

## Context

Several tasks were only possible through `keel` (setting and deleting single secrets, testing servers, enabling further clients, global or project-only groups), and the README taught the CLI first. People who manage their servers and skills should not need a terminal; coding agents, on the other hand, work best with a command line.

## Decision

Every task a person does is possible in the app. `keel` stays complete and keeps its commands, but it is documented as the interface for coding agents and scripts: its help text says so, and the README leads with the app and lists the commands in a section for agents. New catalog operations land in `AgentKeel.Core` first, so the app and `keel` share them (for example `keel skills new`, `move` and `delete`).

## Consequences

New features need a place in the app, not only a command. The CLI's wording can stay terse and technical; the app's texts are localised and avoid internal terms.
