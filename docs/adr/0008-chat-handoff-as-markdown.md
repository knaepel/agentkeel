# 8. Continue local chats through a Markdown transcript

Date: 2026-11-26 · Status: accepted

## Context

When an agent reaches its usage limit, a user needs to continue the same work with another agent. The agents save their conversations in different formats.

## Decision

Use read-only readers for local Claude Code, Codex, OpenCode and pi histories. The **Chats** tab exports the complete user and assistant text from the selected conversation to a private Markdown file in AgentKeel's local state. The Linux launcher starts a new interactive session in the saved working directory and passes the absolute transcript path in its initial prompt.

## Consequences

The source history stays intact and the target agent handles the new session in its usual way. The transcript stays on the machine and includes conversation text. Tool calls, tool output and attachments stay in the source history. AgentKeel depends on each agent's persisted message format and interactive CLI. See [local chat locations](../agents.md#local-chats) for the supported formats.
