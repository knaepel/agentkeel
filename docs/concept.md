# Concept

AgentKeel becomes the single place where MCP servers, skills and their secrets are defined. Agents are targets: AgentKeel writes their native configuration, detects when they drift and lets the user decide per item whether to take the agent's change into the catalog or overwrite it.

## Architecture

```mermaid
flowchart LR
  subgraph Shared["Synced folder: AgentKeel/"]
    MCP["mcp/ — one file per server"]
    Skills["skills/ — SKILL.md per skill"]
    Vault["vault/ — encrypted secrets"]
  end
  subgraph Machine["Each machine"]
    App["App + keel CLI"]
    Core["Core: adapters + three-way diff"]
    State["Local state: workspaces, last written, backups"]
  end
  subgraph Agents
    CC[Claude Code]
    CD[Claude Desktop]
    CX[Codex / ChatGPT]
    OC[OpenCode]
    PI[pi]
    MV[Mistral Vibe]
    GK[Grok CLI]
  end
  Shared <--> Core
  Core -- writes --> Agents
  Agents -- start --> Run["keel-run &lt;id&gt;"]
  Vault -. secrets .-> Run
  Run -- env --> Server[Real MCP server]
```

- **Config writer, no gateway.** Agents keep working when AgentKeel is not running and keep their own MCP UI, OAuth and per-project working directory ([ADR 2](adr/0002-config-writer-not-gateway.md)).
- **Adapters** describe what each agent supports (transports, variable references, project scope, enable flag, headers) and read or write only the keys AgentKeel manages.
- **Drift detection** compares the catalog, the last state AgentKeel wrote and the agent's current file (three-way).

## Catalog layout

```text
AgentKeel/
├── keel.toml              which scopes go to every agent
├── mcp/<scope>/<name>.toml
├── skills/<scope>/<name>/SKILL.md
├── instructions/global.md optional text for the managed instruction block
└── vault/                 vault.key.json, <server>/<NAME>.secret
```

Scopes ("groups" in the app) are folders and defined by the user; `common` always exists. One file per object keeps sync conflicts small ([ADR 3](adr/0003-shared-catalog-one-file-per-object.md)). A server's name is its file name. Values may reference environment variables as `${NAME}` or `${NAME:-default}`; they are expanded on the machine that starts the server, so the catalog itself holds no machine-specific path.

Example server:

```toml
description = "Files of the team share"
transport = "stdio"
command = "npx"
args = ["-y", "@example/files-mcp"]

[env]
FILES_ROOT = "${HOME}/share"
FILES_TOKEN = "vault:files/FILES_TOKEN"

[targets]
exclude = ["claude-desktop"]
```

The files are meant to be read and edited by hand as well: AgentKeel keeps the comments in a server file when it saves it.

Local only (`~/.config/agentkeel/` and `~/.local/state/agentkeel/` on Linux, the app-data folder on Windows and macOS): the catalog's location, the folder of each scope on this machine, which further clients are synced and which core agents are switched off, the language, the last-written state per agent file, backups (kept for 30 days) and, on a machine without a keychain, the vault key file.

## Secrets

- Random 256-bit master key; every secret is encrypted with AES-256-GCM, its reference (`<server>/<NAME>`) bound as associated data.
- `vault/vault.key.json` wraps the master key with the passphrase and with a recovery code (PBKDF2-HMAC-SHA256, 600,000 iterations; KDF and parameters stored so they can change). The recovery code is shown once at creation.
- One file per secret, `vault/<server>/<NAME>.secret`, referenced from the catalog as `vault:<server>/<NAME>`.
- `keel vault unlock` caches the master key in the OS keychain (Windows Credential Manager, macOS keychain, Secret Service through `secret-tool`), one entry per catalog. A machine without a keychain can keep the key in a file only its user can read, on the user's explicit choice (`keel vault unlock --key-file`, or the app asks; [ADR 17](adr/0017-vault-key-file-without-keychain.md)). Headless machines can also set `AGENTKEEL_VAULT_KEY` (`keel vault unlock --print-key`).
- `keel vault migrate` moves plain-text secrets from catalog files into the vault; `keel import` and `keel adopt` do it right away when the vault is unlocked.
- Delivery: stdio servers start through `keel-run <id>`, which expands `${VAR}`, resolves vault references and starts the server with stdio inherited. HTTP headers go through each agent's helper mechanism (`headersHelper` → `keel-run --headers <id>`, pi's `!command` → `keel-run --secret <ref>`); otherwise `keel-run <id>` bridges stdio to Streamable HTTP (or legacy HTTP+SSE). OAuth stays with the agent.

## Skills

AgentKeel links skills per scope (never copies) and plans before it changes anything (`keel skills plan`, then `keel skills apply`):

- `common` skills go into `~/.claude/skills` and `~/.agents/skills` (Codex, OpenCode and pi read the latter). Other scopes go into `.claude/skills` and `.agents/skills` of their workspace root and of every repository and worktree found up to four folder levels below it (not inside repositories, hidden folders, dependency or build folders, or linked folders).
- The link paths and `/.claude/worktrees/` are added to the repository's `info/exclude` (for a worktree, the main repository's); `.gitignore` is never touched.
- Only links AgentKeel created are replaced or removed, and only while they still point where AgentKeel left them. Copies of a catalog skill in a global skill folder are backed up and replaced by a link, or removed where no link belongs. Unknown skills, foreign links, `synced/`, `.system/` and a repository's own skills are reported and kept.
- A skill whose `SKILL.md` front matter is invalid is skipped, and its existing links stay as they are until it is fixed.
- A marked block (`<!-- agentkeel:begin -->`) in the global instruction files of installed agents tells them where skills live; the catalog's `instructions/global.md` replaces the default text and is edited under Settings.
- On Windows links are directory junctions. A watcher reports new repositories and worktrees so the tray app can link them.

## User interface

- **Sidebar by task:** Overview, MCP servers, Skills, Library, Agents, Secrets, Chats, Settings ([ADR 11](adr/0011-task-based-navigation-and-changes-bar.md)); the Library searches Docker's MCP catalog, the MCP Registry, skills.sh and well-known skill repositories ([ADR 13](adr/0013-library-sources.md)). The CLI is for coding agents and scripts ([ADR 10](adr/0010-app-for-people-cli-for-agents.md)).
- **Overview:** on the first start four guided steps (catalog, vault, bringing in what the agents have, applying), then everything that needs attention with the button that fixes it, including a newer release ([ADR 16](adr/0016-update-check-against-github-releases.md)).
- **Servers and skills:** a list with a detail pane, the matrix as an alternative view. A server's Agents tab says per agent why it gets the server or not and shows field-by-field differences; its Test tab runs the doctor.
- **Changes bar:** edits save to the catalog at once and can be undone; the bar shows what is not yet in the agents. Review lists every change per file and resolves conflicts one by one; Apply writes servers and skill links together.
- **Add:** paste or drop whatever a README says; AgentKeel prefills the server or lists the skills, asks only for placeholders and sends secrets to the vault ([ADR 12](adr/0012-paste-recognition-without-llm.md)). A server added directly in an agent is offered for every agent.
- **Language:** English and German, authored side by side; the system language decides unless Settings says otherwise.

## Status

Implemented: the matrix; catalog and writing with preview, backups and undo; skill links; vault and `keel-run`; workspace and project scopes; further clients, doctor, the library, chat handoff, release builds and the check for new versions. Open: real-machine verification on Windows and macOS, signed releases and installers, installing a new version from within the app.
