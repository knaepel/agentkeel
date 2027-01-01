<div align="center">

<img src="docs/assets/logo.png" width="96" alt="AgentKeel logo: a K whose stem is a keel">

# AgentKeel

**One catalog of MCP servers and agent skills. Every coding agent on every machine stays on course.**

[![CI](https://github.com/knaepel/agentkeel/actions/workflows/ci.yml/badge.svg)](https://github.com/knaepel/agentkeel/actions/workflows/ci.yml)
![Platforms](https://img.shields.io/badge/platforms-Linux%20·%20Windows%20·%20macOS-informational)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)
[![License: MIT](https://img.shields.io/badge/license-MIT-green)](LICENSE)

<img src="docs/assets/screenshot-servers.png" width="880" alt="AgentKeel showing its MCP servers: a list grouped by scope, the selected server's settings, and a bar at the bottom with 25 changes and one conflict waiting for the agents">

</div>

## Why AgentKeel

You use more than one coding agent. Claude Code in the terminal, Codex for a second opinion, OpenCode or pi when a limit runs out, Cursor for a quick edit. Each of them wants the same MCP servers and skills, and each keeps them in its own file, in its own format:

- `~/.claude.json` speaks JSON with `mcpServers`, Codex speaks TOML with `[mcp_servers]`, OpenCode has its own `mcp` block, VS Code another one again.
- Every README tells you to run a different install command, and it only ever configures one agent.
- Your GitHub token ends up in plain text in five files, on every machine you own.
- A server you tweak in one agent silently drifts from the others, and nobody notices until something breaks.

AgentKeel ends that. You describe each server and skill **once**, in a catalog that syncs between your machines. AgentKeel writes it into every agent in that agent's native format, keeps your tokens encrypted, and shows you exactly what will change before it touches a file.

## What it does

- **Add anything a README says.** Paste an install command, a JSON or TOML snippet, a Cursor or VS Code install link, a URL, an npm package or a GitHub repository. AgentKeel recognises it offline, fills in the server and asks only for the tokens it still needs. Or browse Docker's MCP catalog, the MCP Registry and skills.sh in the built-in library.
- **One catalog, every agent.** Claude Code, Claude Desktop, Codex / ChatGPT, OpenCode, pi, Mistral Vibe and Grok CLI are kept in sync; Cursor, VS Code, Gemini CLI, Windsurf, Zed and more join with one click.
- **See drift before it bites.** A matrix of every server × every agent marks what is up to date, what differs and what was edited by hand. Hand edits become conflicts you resolve, never something AgentKeel overwrites silently.
- **Review, then apply.** Edits land in the catalog first. The bar at the bottom says how many changes wait; **Review** shows them per file, **Apply now** writes them, with a backup of every file and **Undo**.
- **Tokens stay out of agent files.** Secrets live in an encrypted vault. Agents start servers through `keel-run`, which adds the secrets at launch.
- **Skills included.** `SKILL.md` skills are linked into every agent and into every repository of a workspace, and updated from their source repository.
- **Your machines, one setup.** The catalog is a plain folder of small TOML files. Put it in Nextcloud, Dropbox or Syncthing, and a new laptop is ready after one folder pick.

| Review every change | Add from a README | Light and dark |
| --- | --- | --- |
| <img src="docs/assets/screenshot-changes.png" alt="The Changes page: per agent file, which servers are new, and a conflict with a diff and two buttons to resolve it"> | <img src="docs/assets/screenshot-add.png" alt="The Add page: one large field to paste an install command, snippet, link or repository, with the formats AgentKeel recognises below"> | <img src="docs/assets/screenshot-overview-day.png" alt="The Overview in the light theme: catalog and vault at a glance, and a to-do list with one conflict"> |

> **Status:** early, used daily on Linux. Windows and macOS build and pass the tests on every commit but have not been run on real machines yet. The app speaks English and German.

## How it works

```mermaid
flowchart LR
  subgraph Synced["Synced folder"]
    C["Catalog<br/>mcp/ · skills/ · vault/"]
  end
  subgraph Machine["Each machine"]
    K["AgentKeel<br/>app · keel CLI"]
  end
  C <--> K
  K -- "native config" --> A["Claude Code · Claude Desktop<br/>Codex / ChatGPT · OpenCode · pi"]
  A -- "start" --> R["keel-run"]
  R -- "secrets from vault" --> S["Real MCP server"]
```

AgentKeel is a config writer, not a gateway: agents talk to their servers directly and keep working when AgentKeel is not running. For every agent file it compares three things: what the catalog says, what the file holds now, and what AgentKeel wrote there last time. That is how it tells "you changed the catalog" from "someone edited the agent by hand".

## Quick start

[Download AgentKeel](#install) and start it. The Overview leads through four steps:

1. **Catalog.** Pick a folder that syncs between your machines. An existing catalog is connected; an empty folder becomes a new one.
2. **Vault.** Create it and write down the recovery code it shows once. From then on tokens go into the vault instead of into files.
3. **Bring in what your agents already have.** Nothing in the agents changes yet; choose whether each agent keeps what it has, every server goes to every agent, or one agent's versions win.
4. **Apply.** The bar at the bottom shows what is not yet in the agents. **Review…** shows each change; **Apply now** writes them, with a backup of every file.

After that, click **Add…** and paste what a server's README says. AgentKeel fills in the rest.

On a second machine, pick the same catalog folder and unlock the vault. That's it.

## The desktop app

| Page | What you do there |
| --- | --- |
| **Overview** | On the first start, four guided steps: catalog folder, vault, bringing in what your agents already have, applying. After that, see what needs attention (conflicts, broken skills, a locked vault, missing `keel-run`, plain-text secrets, likely duplicates), each with the button that fixes it, and test every server. |
| **Add…** | Paste or drop whatever a README says: `mcpServers` or VS Code JSON, Codex TOML, `claude\|codex\|gemini mcp add`, Cursor and VS Code install links, `npx`/`uvx`/`docker` lines, remote URLs, npm packages, MCP Registry entries, GitHub repositories, `npx skills add`, `/plugin` commands, `SKILL.md` text, zip files or folders. AgentKeel offers what the clipboard holds, prefills the server or lists the skills, asks only for placeholders (tokens go to the vault) and checks remote servers for OAuth. A server added directly in an agent is offered for every agent. |
| **MCP servers** | A list with one page per server: the form (secrets go straight into the vault), **Agents** (per agent: up to date, differs, off, not possible, and why; take a version into the catalog or overwrite it), and **Test**. **Matrix** shows every server × every agent; click a cell or drag a server onto an agent. |
| **Skills** | Add skills from a repository and check them for new versions; create, move and delete skills, open their `SKILL.md`, fix problems, take skills that exist only in an agent's folder into the catalog. |
| **Library** | Browse Docker's curated MCP catalog by category and well-known skill repositories, or search them together with the MCP Registry and skills.sh. **Add…** opens the entry prefilled; only its tokens are asked for. |
| **Agents** | Which agents are kept up to date, where their files are, and which servers each one gets. Start syncing further clients such as Cursor, or stop syncing an agent you want to look after yourself. |
| **Secrets** | Create, unlock and lock the vault, change the passphrase, set, replace and delete single secrets, and see which server uses each one. On a machine without a keychain, AgentKeel offers to keep the vault key in a file only you can read. |
| **Chats** | Continue a local conversation in another agent, for example when one has reached its usage limit. |
| **Settings** | Catalog folder, groups (create, rename, delete; every agent, or only the projects in a folder on this machine), automatic apply and linking, the note AgentKeel keeps in your agents' instruction files, language, the installed version and whether to look for a new one, `keel-run`, and removing AgentKeel from the machine. |

Every edit is saved to the catalog right away and can be undone from the bar. Closing the window keeps AgentKeel in the tray; starting it again only brings the window back. From there it follows catalog changes from other machines and links skills and project servers into new repositories and worktrees as they appear. On GNOME the tray needs the AppIndicator extension.

### New versions

Once a day AgentKeel reads the list of releases on GitHub. A newer version shows on the Overview with **What's new…**: the changes since the version you have, and a link to the download. Nothing about your machine or your catalog is sent, and the check can be switched off under **Settings**. AgentKeel does not install the new version itself yet.

## Concepts

### Catalog

```text
AgentKeel/
├── mcp/<scope>/<server>.toml      one file per server
├── skills/<scope>/<skill>/SKILL.md
├── instructions/global.md         optional block for the agents' CLAUDE.md / AGENTS.md
├── keel.toml                      which groups go to every agent
└── vault/                         encrypted secrets
```

A server file is readable and editable by hand, and AgentKeel keeps your comments when it saves:

```toml
transport = "stdio"
command = "npx"
args = ["-y", "@example/files-mcp"]

[env]
FILES_TOKEN = "vault:files/FILES_TOKEN"

[targets]
exclude = ["claude-desktop"]
```

A remote server with `oauth = true` is signed in by the agent itself. Some authorization servers refuse dynamic client registration; name the client registered there instead. Both keys describe a public client, so there is no secret to store:

```toml
transport = "http"
url = "https://mcp.example.com/mcp"
oauth = true
oauth_client_id = "example-mcp-client"
oauth_callback_port = 8975   # optional
```

AgentKeel writes them for Claude Code and Codex; other agents get the server without them. Without `oauth_client_id`, OAuth settings already in an agent's entry stay as they are.

Machine-specific things stay out of the catalog: workspace paths, which agents to sync, the last written state and backups live in `~/.config/agentkeel/` and `~/.local/state/agentkeel/` (on Windows and macOS under the app-data folder). Backups are kept for 30 days.

### Groups and their folders

`common` ("Everywhere" in the app) goes to every agent. Any other folder under `mcp/` or `skills/` is a group. Under **Settings** you choose per group whether it goes to every agent too (it only sorts) or only to the projects in a folder you pick on each machine.

A project-only group's servers then go to every project in that workspace: Claude Code's local scope in `~/.claude.json` (nothing lands in the repository), and `.codex/config.toml`, `.pi/mcp.json` or `opencode.json` inside the project, kept out of git through `.git/info/exclude`. Project files AgentKeel did not create are left alone.

### Vault and keel-run

The vault encrypts each secret separately (AES-256-GCM), with the key protected by your passphrase and a recovery code. A catalog value `vault:<server>/<NAME>` never reaches an agent file: the agent starts `keel-run <server>`, which resolves the secrets and starts the real server, or bridges stdio to a remote HTTP server with the right headers. Changing a token is one **Replace…** under **Secrets**; no agent file needs to be rewritten. Details: [ADR 4](docs/adr/0004-vault-and-launcher.md).

### Skills

Skills follow the [Agent Skills](https://agentskills.io) format. `common` skills are linked into `~/.claude/skills` and `~/.agents/skills` (read by Codex, OpenCode and pi); scoped skills into each repository and worktree of their workspace. AgentKeel checks the front matter, backs up copies it replaces, removes links it no longer needs and maintains a marked block in the agents' global instruction files. On Windows it uses directory junctions, which need no admin rights.

## Supported agents

| Agent | Sync |
| --- | --- |
| Claude Code, Claude Desktop, Codex CLI / ChatGPT desktop app, OpenCode, pi, Mistral Vibe, Grok CLI | always |
| Cursor, VS Code (Copilot), Gemini CLI, JetBrains Junie, Windsurf, Kiro, LM Studio, Zed, Cline, Roo Code, Amp | shown once installed; synced after **Start syncing** under **Agents** |

Claude Desktop takes local servers only; remote ones are added through its Connectors. Connectors in the ChatGPT and claude.ai web apps live in the cloud and are out of reach. Goose and Continue (YAML) are not supported. File locations and how each was verified: [docs/agents.md](docs/agents.md).

## For agents and scripts: `keel`

`keel` is the command line for coding agents and scripts; people use the app. Every command works on the same catalog. An agent previews with `keel plan` before `keel sync`, and never needs the vault passphrase: `keel vault unlock` is for people or for headless machines.

| Command | What it does |
| --- | --- |
| `keel status` | Installed agents, their config files, catalog and `keel-run` location |
| `keel matrix [--drift]` | Every server × every agent |
| `keel init <folder>` | Create or connect the catalog |
| `keel workspace [<scope> <folder>]` | Map a scope to a folder on this machine |
| `keel scope [<scope> global\|local]` | Let a scope go to every agent, or only to the projects in its folder |
| `keel scope <scope> rename <new>` / `delete` | Rename a scope, or delete an empty one |
| `keel add <anything>` | Recognise an install command, snippet, link, URL, package or repository and add the server or skills; `--search <words>` searches the library (Docker's MCP catalog, the MCP Registry, skills.sh, well-known skill repositories), `--source` narrows it and `--pick <n>` adds a hit without asking |
| `keel library servers\|skills\|categories` | Browse Docker's MCP catalog by category, or the well-known skill repositories |
| `keel import [--prefer <agent>] [--everywhere]` | Add what the agents already have to the catalog |
| `keel adopt <agent> <server>` | Take one agent's version into the catalog |
| `keel plan [--force]` | Preview changes and conflicts |
| `keel sync [--force] [--check]` | Write the catalog into every agent; `--check` exits 1 when anything would change |
| `keel skills check\|plan\|apply\|matrix` | Validate and link skills |
| `keel skills new <scope> <name> <description>` | Create a skill with a valid `SKILL.md` |
| `keel skills move <name> <scope>` / `delete <name>` | Move a skill to another scope, or into the backups |
| `keel skills update [--apply]` | Compare skills taken from a repository with their source and take new versions |
| `keel vault init\|unlock\|lock\|status\|set\|get\|delete\|list\|migrate\|passphrase` | Manage the vault |
| `keel doctor [server]` | Start servers and show status, tool count, approximate token cost and response time |
| `keel clients [enable\|disable <id>]` | List every known client; choose which ones to sync. A disabled agent keeps what it has: AgentKeel no longer touches its servers, skills or instruction file |
| `keel uninstall [--yes] [--purge]` | Take AgentKeel off this machine; the catalog stays |
| `keel update [--check]` / `on\|off` | Show whether a newer AgentKeel is released and what changed; `--check` exits 1 when there is one. `on\|off` sets the app's daily check |

## Install

**Linux:** download `AgentKeel-<version>-x86_64.AppImage`, make it executable and start it. On first start it copies `keel` and `keel-run` to `~/.local/share/agentkeel` (agents need a stable path for `keel-run`), links `keel` into `~/.local/bin` and adds a menu entry; Settings can start it in the tray at login. `AgentKeel-….AppImage keel <command>` runs the CLI from the AppImage itself. Build it locally with `build/appimage.sh <version> <output-folder>` (needs `appimagetool`).

**All platforms:** tagged releases also attach one archive per platform (Linux x64, Windows x64, macOS arm64) with `AgentKeel`, `keel` and `keel-run` side by side. Keep the three together: `keel` and the app look for `keel-run` next to themselves, or set its path under Settings. The binaries are not signed, so Gatekeeper and SmartScreen warn on first start.

### Uninstall

**Settings → Remove AgentKeel**, or `keel uninstall`, takes AgentKeel off a machine: its servers, skill links and note leave your agents, and the vault key, the menu entries and AgentKeel's own settings are removed. What you changed by hand in an agent stays, the catalog stays for your other machines, and the backups of your agent files stay until you delete them (`--purge` removes them too). Afterwards delete the program itself.

## Development

Requires a current .NET 10 SDK (pinned in `global.json`). A package with a known vulnerability fails the build, which is what an outdated SDK looks like: update it.

```bash
dotnet build
dotnet test
dotnet run --project src/AgentKeel.Cli -- status
dotnet run --project src/AgentKeel.App
```

Warnings are errors. Tests never touch your real home: path rules for all three platforms run on any platform, and file-system tests use throwaway folders. CI builds and tests on Linux, Windows and macOS.

| Project | Purpose |
| --- | --- |
| `src/AgentKeel.Core` | Agents and formats, catalog, sync planner, skills, vault, doctor |
| `src/AgentKeel.Cli` | `keel` |
| `src/AgentKeel.Run` | `keel-run`, NativeAOT |
| `src/AgentKeel.App` | Avalonia desktop app |
| `tests/AgentKeel.Core.Tests` | Unit and file-system tests |

Read [docs/concept.md](docs/concept.md) for the concept, [docs/design/](docs/design/) for the look and the voice of the app, and [docs/adr/](docs/adr/) for the decisions behind it. [CONTRIBUTING.md](CONTRIBUTING.md) says how to report a bug or send a change; the rules for the code are in [AGENTS.md](AGENTS.md).

## Security

How the vault protects your tokens, what AgentKeel sends over the network (no telemetry, no account) and how to report a vulnerability: [SECURITY.md](SECURITY.md).

## License

[MIT](LICENSE)
