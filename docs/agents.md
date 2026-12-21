# Agents and configuration locations

Verification legend: **L** verified on Linux, **D** from official documentation, **C** from community reports. Windows and macOS paths are covered by unit tests but not yet verified on a real machine.

## Core agents

| Agent | User MCP config | Windows | macOS | Project config | Notes |
| --- | --- | --- | --- | --- | --- |
| Claude Code | `~/.claude.json` → `mcpServers` (L) | `%USERPROFILE%\.claude.json` (D) | same as Linux | `.mcp.json`; `projects[<path>].mcpServers` in `~/.claude.json` | `CLAUDE_CONFIG_DIR` overrides. Claude rewrites this file constantly: patch `mcpServers` only, atomically. `${VAR}` and `${VAR:-default}` expand. |
| Claude Desktop | `~/.config/Claude/claude_desktop_config.json` (L) | `%APPDATA%\Claude\` (D); MSIX: `%LOCALAPPDATA%\Packages\Claude_pzs8sxrjxfjjc\LocalCache\Roaming\Claude\` (C) | `~/Library/Application Support/Claude/` (D) | — | stdio only (`command`, `args`, `env`); remote servers via the Connectors UI. Same file holds `preferences`. Skills live in the claude.ai account. |
| Codex CLI / ChatGPT app | `~/.codex/config.toml` → `[mcp_servers.<id>]` (L) | `%USERPROFILE%\.codex\` (D) | same as Linux | `.codex/config.toml`, trusted projects only (D) | `CODEX_HOME` overrides; CLI, IDE extension and desktop app share the file. snake_case keys; `bearer_token_env_var`, `http_headers`, `env_vars`, `enabled`, `enabled_tools`. |
| OpenCode | `$XDG_CONFIG_HOME/opencode/opencode.json(c)` → `mcp.servers` (L) | `%USERPROFILE%\.config\opencode\` (D) | same as Linux | `opencode.json(c)`, `.opencode/` | JSONC. `type: local/remote`, `command` as array, `environment`, `disabled`. `{env:VAR}`, `{file:path}`. Remote OAuth servers get `oauth.client_id` and `oauth.callback_port`. OpenCode 2 creates `opencode.json` only once something is configured, so `~/.config/opencode` counts as installed and the file is created on sync. Servers directly under `mcp` (the v1 shape) are read and moved into `servers`. |
| pi | `~/.pi/agent/mcp.json` → `mcpServers` (L) | `%USERPROFILE%\.pi\agent\` (D) | same as Linux | `.pi/mcp.json`, trusted projects only | `PI_CODING_AGENT_DIR` overrides. No SSE. Names `[A-Za-z0-9_-]`. `${VAR}` and `!command` values. |
| Vibe | `~/.vibe/config.toml` → `[[mcp_servers]]` (L, D) | `%USERPROFILE%\.vibe\` (D) | same as Linux | `.vibe/config.toml`, trusted folders only (D) | `VIBE_HOME` overrides. Array-of-tables: `name`, `transport` (`stdio`/`http`/`streamable-http`), `command`, `args`, `env`, `url`, `headers`, `[mcp_servers.auth]`. No per-server `enabled` key: disabled catalog servers are left out. No `${VAR}` expansion: Bearer references become `[mcp_servers.auth]` static `api_key_env`, and on Linux the session bus address is written literally into `env` so `keel-run` reaches the Secret Service. OAuth servers get `type = "oauth"` (login via `/mcp login`), plus `client_id` and `redirect_port` when the catalog names a pre-registered client. |
| Grok CLI | `~/.grok/config.toml` → `[mcp_servers.<name>]` (L) | `%USERPROFILE%\.grok\config.toml` | same as Linux | `.grok/config.toml` in trusted projects | Verified with Grok 2.0.25 using `grok mcp add` and `grok inspect`. `GROK_HOME` overrides the global folder, including `AGENTS.md`. Local servers use `command`, `args` and `env`. Remote servers use `url` and `headers`, plus `type = "sse"` for SSE. `${VAR}` and `${VAR:-default}` expand at load time. The root `disabled_mcp_servers` list overrides `enabled`. If enabling or removing a server requires editing a multiline list, put the list on one line first. |

A pre-registered OAuth client from the catalog is written for five agents. Grok CLI gets `clientId` and `callbackPort` in `[mcp_servers.<name>.oauth]` (L, Grok 2.0.25). Grok gives a legacy `oauth_client_id` precedence over that table, so AgentKeel refuses conflicting updates. Claude Code gets `oauth.clientId` and `oauth.callbackPort` in the server entry (D). Codex gets `client_id` and `callback_port` in `[mcp_servers.<id>.oauth]` (D; codex-cli 0.162.1 on macOS reads and type-checks `callback_port`); an inline `oauth = { … }` table is refused instead of rewritten. OpenCode gets `client_id` and `callback_port` in the remote entry's `oauth` object. Vibe gets `client_id` and `redirect_port` in `[mcp_servers.auth]`. Other keys in each block stay. Sources (checked 2026-11): code.claude.com/docs/en/mcp, [Codex `mcp_types.rs`](https://github.com/openai/codex/blob/main/codex-rs/config/src/mcp_types.rs).

On Linux, AgentKeel passes the desktop session bus to MCP servers started through `keel-run` for vault access when an agent scrubs its stdio child environment: Codex forwards `DBUS_SESSION_BUS_ADDRESS` via `env_vars`, Grok CLI forwards `DBUS_SESSION_BUS_ADDRESS` and `XDG_RUNTIME_DIR` with `${VAR:-default}` fallbacks, and Vibe writes them literally because it does not expand `${VAR}`. The launcher uses these values to reach the desktop Secret Service.

## Skill locations

| Agent | Global | Project |
| --- | --- | --- |
| Claude Code | `~/.claude/skills` | `.claude/skills` |
| Codex | `~/.agents/skills` | `.agents/skills` |
| OpenCode | `~/.config/opencode/skills`, `~/.claude/skills`, `~/.agents/skills` | `.opencode/skills`, `.claude/skills`, `.agents/skills` |
| pi | `~/.pi/agent/skills`, `~/.agents/skills` | `.pi/skills`, `.agents/skills` |
| Vibe | `~/.vibe/skills`, `~/.agents/skills` | `.vibe/skills`, `.agents/skills` |
| Grok CLI | `~/.grok/skills`, `~/.agents/skills`, `~/.claude/skills` | shared links in `.agents/skills` in trusted projects |
| Claude Desktop | account (upload) | — |

Global skill folders follow `GROK_HOME`, `CLAUDE_CONFIG_DIR`, `CODEX_HOME`, `PI_CODING_AGENT_DIR` and `XDG_CONFIG_HOME` like the MCP files. Skill linking is verified on Linux only; Windows junctions and macOS are covered by path tests.

## Local chats

Open **Chats**, select a conversation and choose another agent to continue it. The list shows the most recently updated chats first. Search by title, project folder or agent, or select **Refresh** to see new chats.

| Agent | Local history | Format |
| --- | --- | --- |
| Claude Code | `~/.claude/projects/<project>/*.jsonl` (L) | JSONL with the working directory, messages and saved session titles. The chat list prefers the latest custom title, then the generated title and the opening message. `CLAUDE_CONFIG_DIR` replaces `~/.claude`. |
| Codex | `~/.codex/sessions/` and `~/.codex/archived_sessions/` (L for active sessions) | Rollout JSONL with a session header and response items. `CODEX_HOME` replaces `~/.codex`. |
| OpenCode | `$XDG_DATA_HOME/opencode/` (defaults to `~/.local/share/opencode/`) | SQLite `opencode*.db` (L for v1, v2 tested with fixtures). `OPENCODE_DB` overrides the path. Older `storage/` JSON files are used when no database is present. |
| pi | `~/.pi/agent/sessions/<project>/*.jsonl` (L, D) | JSONL with a session header and a tree of messages. The handoff follows the current branch. `PI_CODING_AGENT_DIR` replaces `~/.pi/agent`. |

AgentKeel writes the user and assistant text to a Markdown file in `handoffs/` under its local state directory. On Linux this is `$XDG_STATE_HOME/agentkeel/handoffs/`, with `~/.local/state` as the default state home. Markdown files stay there after the handoff. The terminal starts in the source chat's project folder and opens a new session with a prompt pointing to that file.

Continuing chats is supported on Linux. AgentKeel tries `xdg-terminal-exec`, the executable named in `$TERMINAL`, the distribution's `x-terminal-emulator` and then an installed terminal such as Konsole or GNOME Terminal. The target agent's CLI must be installed. Windows and macOS chat discovery are covered by path and format fixtures and have yet to be verified on a real machine.

Sources: [Claude Code CLI](https://code.claude.com/docs/en/cli-reference), [Codex rollout protocol](https://github.com/openai/codex/blob/main/codex-rs/protocol/src/protocol.rs), [OpenCode CLI](https://opencode.ai/docs/cli/), [OpenCode v2 database schema](https://github.com/anomalyco/opencode/blob/dev/packages/core/src/session/sql.ts), [pi session format](https://github.com/earendil-works/pi/blob/main/packages/coding-agent/docs/session-format.md), [XDG terminal execution](https://github.com/Vladimir-csp/xdg-terminal-exec).

## Further clients

Shown and synced only when their file exists (`keel clients` lists them all). Writes touch only the MCP section, keep unknown keys and refuse files with comments. Linux (L) means the file was found and read on a real Linux machine; writing was covered by unit tests only.

| Client | User MCP config | Windows | macOS | Format | Notes |
| --- | --- | --- | --- | --- | --- |
| Cursor | `~/.cursor/mcp.json` → `mcpServers` (L, D) | `%USERPROFILE%\.cursor\` (D) | same as Linux | no `type` needed; `url` for remote | `${env:NAME}` references. |
| VS Code (Copilot) | `~/.config/Code/User/mcp.json` → `servers` (L, D) | `%APPDATA%\Code\User\` (D) | `~/Library/Application Support/Code/User/` (D) | `type` `stdio`/`http`/`sse` | `inputs` and `sandbox` kept; `${env:NAME}`, `${input:id}`. VS Code marks this file deprecated in favour of `~/.copilot/mcp-config.json` (removal announced for February 2027); that file is not handled yet. |
| Gemini CLI | `~/.gemini/settings.json` → `mcpServers` (L, D) | `%USERPROFILE%\.gemini\` (D) | same as Linux | no `type`; `httpUrl` = streamable HTTP, `url` = SSE | Disabling lives in `~/.gemini/mcp-server-enablement.json`, so disabled catalog servers are left out. `trust`, `timeout`, `includeTools` kept. |
| JetBrains Junie | `~/.junie/mcp/mcp.json` → `mcpServers` (L, C) | `%USERPROFILE%\.junie\mcp\` (C) | same as Linux | Claude-style | Official page moved; remote and variable support not confirmed. |
| Windsurf | `~/.codeium/windsurf/mcp_config.json` → `mcpServers` (C) | `%USERPROFILE%\.codeium\windsurf\` (C) | same as Linux | `serverUrl` for remote, `disabled` | Windsurf docs now redirect to Devin Local (`~/.config/devin/mcp_config.json`, `url` + `transport`), which is not handled. `${env:NAME}` references. |
| Kiro | `~/.kiro/settings/mcp.json` → `mcpServers` (D) | `%USERPROFILE%\.kiro\settings\` (D) | same as Linux | `url` for remote, `disabled` | `${NAME}` references, expanded only for approved variables. `autoApprove`, `disabledTools` kept. |
| LM Studio | `~/.lmstudio/mcp.json` → `mcpServers` (C) | `%USERPROFILE%\.lmstudio\` (C) | same as Linux | Cursor notation (D) | Docs give no path; edited through the app. |
| Zed | `$XDG_CONFIG_HOME/zed/settings.json` → `context_servers` (L, D) | `%APPDATA%\Zed\` (C) | `~/.config/zed/` (C) | JSONC; flat `command/args/env`, `url/headers` (D) | Older nested `command: {path, args, env}` is read too and rewritten flat. Entries without `command` or `url` belong to extensions and are ignored. Zed's default file starts with comments, so writing usually needs the comments removed first. |
| Cline | VS Code `globalStorage/saoudrizwan.claude-dev/settings/cline_mcp_settings.json`, then `~/.cline/data/settings/` (CLI) (D) | under `%APPDATA%\Code\User\` | under `~/Library/Application Support/Code/User/` | `type` `streamableHttp`/`sse`, `disabled` | A URL without `type` means SSE to Cline (D). `CLINE_MCP_SETTINGS_PATH` is not followed yet. |
| Roo Code | VS Code `globalStorage/rooveterinaryinc.roo-cline/settings/mcp_settings.json` (C) | under `%APPDATA%\Code\User\` | under `~/Library/Application Support/Code/User/` | `type` `streamable-http`/`sse` required for remote, `disabled` (D) | `alwaysAllow`, `watchPaths` kept. |
| Amp | `~/.config/amp/settings.json` → `amp.mcpServers` (D) | `%USERPROFILE%\.config\amp\` (C) | same as Linux | flat key with a dot; `command/args/env`, `url/headers` | `${NAME}` references. |

Skipped: Goose (`~/.config/goose/config.yaml`, `extensions`) and Continue (`~/.continue/config.yaml`) store YAML; AgentKeel has no YAML writer that keeps comments, so they are not handled.

Sources (checked 2026-11): zed.dev/docs/ai/mcp, geminicli.com/docs/tools/mcp-server, code.visualstudio.com/docs/copilot/reference/mcp-configuration, docs.cline.bot/mcp/configuring-mcp-servers, roocodeinc.github.io/Roo-Code/features/mcp/using-mcp-in-roo, kiro.dev/docs/mcp/configuration, ampcode.com/docs/customize/mcp, lmstudio.ai/docs/app/mcp, docs.devin.ai/desktop/cascade/mcp.

## MCP doctor

`keel doctor` starts each server the way an agent would and reports whether it answers.

- stdio: the command runs without a shell; on Windows a bare name is looked up in `PATH` with `PATHEXT` (so `npx` finds `npx.cmd`). `${NAME}` and `${NAME:-default}` in command, args and env expand from the environment. Messages are newline-delimited JSON-RPC; the process is killed after `tools/list`. The last stderr lines are shown on failure.
- Streamable HTTP: POST with `Accept: application/json, text/event-stream`, JSON or SSE answers, `Mcp-Session-Id` and `MCP-Protocol-Version` sent after `initialize`, `DELETE` at the end. HTTP 401/403 reports "needs auth" (the agent's own OAuth tokens are never read).
- Legacy SSE servers report "unsupported". Servers with `vault:` values report "needs vault" until a vault resolver is passed in.
- `~tokens` is the JSON length of the tool list divided by four: a rough measure of what the tools cost in every prompt.

## Windows pitfalls

- Node-based clients spawn `command` without a shell: it must be an absolute path to a real executable. `.cmd` shims such as `npx.cmd` fail with `spawn ENOENT`; wrapping in `cmd /c` breaks stdio inheritance.
- Set `PYTHONUTF8=1` and `PYTHONUNBUFFERED=1` per server; Codex does not pass its own environment to stdio servers.
- Symlinks need Developer Mode or admin rights: use directory junctions for skills.
