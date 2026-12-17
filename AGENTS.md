# AgentKeel

AgentKeel keeps one catalog of MCP servers, skills and their secrets and writes it into every
coding agent in that agent's own native format. The catalog is the single source of truth and
agents are targets ([ADR 1](docs/adr/0001-catalog-is-the-source-of-truth.md)). AgentKeel writes
configuration instead of proxying traffic, so the agents keep working while it is not running
([ADR 2](docs/adr/0002-config-writer-not-gateway.md)).

This is a public, MIT-licensed project in the making. Everything in this repository — code,
comments, identifiers, docs, commit messages, pull requests, issues — is written in English.

## Ground rules

- Write English that reads as if written in English, not translated. In the app, German is authored
  next to it (`L.T("Save", "Speichern")`), never derived from the English text.
- No personal, employer or machine-specific data in code, tests, docs, fixtures or screenshots:
  no real home paths, host names, user names, tokens, catalog names or company scopes. A scope such
  as a company name exists only in a user's own catalog.
- Never read, print, commit or edit a real secret, a vault file, a keychain entry or an agent's OAuth
  token store. Test fixtures are invented and modelled on the documentation in `docs/agents.md`.
- Do not commit, push, tag or release unless asked. Tags (`v*`) trigger the release workflow.
- Keep changes small and behaviour-preserving. Fix the cause, not the symptom, and do not add an
  abstraction for a single caller.
- A rule that is not testable is not a rule: every platform-specific rule needs a test that runs on
  any platform (see *Path and platform rules*).

## Build, test, run

Requires the .NET 10 SDK, pinned in `global.json` (xunit v3 runs through the Microsoft Testing
Platform). Warnings are errors (`Directory.Build.props`), NuGet's vulnerability warnings included:
keep the SDK current instead of exempting them.

```bash
dotnet build                                  # whole solution, warnings fail the build
dotnet test                                   # tests/AgentKeel.Core.Tests
dotnet run --project src/AgentKeel.Cli -- status
dotnet run --project src/AgentKeel.App
dotnet run --project src/AgentKeel.Run -- --version
```

- Package versions live centrally in `Directory.Packages.props`. Add or update a version there, never
  in a project file.
- The build is green on Linux, Windows and macOS (`.github/workflows/ci.yml`); never leave a
  platform-specific `if` without a test on all three.
- `AgentKeel.Run` publishes with NativeAOT: no reflection-driven serialisation, no plugins, no
  `Assembly.Load`, and keep startup free of heavy dependencies.
- Local packaging: `build/appimage.sh <version> <output-folder>`, `build/macos-app.sh`.
- Screenshots for the docs: `build/screenshots.sh` (invented machine, English); rerun it when a change shows in them.

## Layout

| Project | Purpose |
| --- | --- |
| `src/AgentKeel.Core` | Everything that is not UI: agents and formats, catalog, sync planner, skills, vault, intake, chats, doctor |
| `src/AgentKeel.Cli` | `keel`, the CLI for coding agents and scripts |
| `src/AgentKeel.Run` | `keel-run`, the NativeAOT launcher that resolves secrets and starts servers |
| `src/AgentKeel.App` | Avalonia desktop app (MVVM, CommunityToolkit.Mvvm) |
| `tests/AgentKeel.Core.Tests` | Unit and file-system tests, no UI tests |

Inside `AgentKeel.Core`: `Agents` (definitions, detection, known agents), `Mcp` (one class per config
format plus JSON/TOML helpers that keep unknown keys), `Catalog`, `Sync` (three-way diff, planner,
state, `SafeFile`), `Skills`, `Vault`, `Intake` (paste recognition, library sources), `Chats`,
`Doctor`, `Matrix`, `Environment`, `Launch`.

## Architecture rules

- **Catalog is the source of truth.** Drift is detected three-way: what the catalog says, what
  AgentKeel wrote last time (`SyncState`), and what the file holds now. A hand edit in an agent
  becomes a conflict for the user to resolve; it is never overwritten silently. "Agent X wins" exists
  only as an onboarding default.
- **New catalog operations belong in `AgentKeel.Core` first.** App and `keel` share them. The app is
  for people and must cover every task a person does; the CLI stays complete and is documented as the
  interface for agents and scripts ([ADR 10](docs/adr/0010-app-for-people-cli-for-agents.md)).
- **Touch only the keys AgentKeel manages, keep unknown keys and comments.** Each format class reads
  and rewrites its own nodes and nothing else. Where a format cannot be written without destroying
  comments (YAML clients such as Goose and Continue; commented JSONC), refuse instead of rewriting.
- **Every write is atomic and backed up.** Use `SafeFile.Write`, which copies the previous file,
  writes a temp file, keeps the original permissions and moves it into place. Never `File.WriteAllText`
  on an agent file.
- **Machine-specific data stays local.** Workspace paths, enabled further clients, last written
  state and backups live under the local paths from `KeelPaths`; the catalog uses portable
  placeholders. The catalog is a plain folder of small TOML files, one file per server
  ([ADR 3](docs/adr/0003-shared-catalog-one-file-per-object.md)).
- **Secrets go through the vault only.** One encrypted file per secret, AES-256-GCM with the reference
  as associated data, delivered at launch by `keel-run <server>`
  ([ADR 4](docs/adr/0004-vault-and-launcher.md)). Never log, echo or embed a secret value, a master
  key or a recovery code; never write into an agent's OAuth token store; `--print-key` output belongs
  to the user's terminal, not to a log file.
- **`keel-run` speaks MCP over stdio** once the server starts. Diagnostics, usage and errors go to
  stderr only; stdout belongs to the protocol or to the single value an agent asked for.
- **A new agent or format** means: an `AgentDefinition` in `KnownAgents`, a format class implementing
  `IMcpConfigFormat`, project-scope and instruction-block paths, vault delivery for that format, tests,
  and a row in `docs/agents.md` with the verification marker. Further clients stay opt-in until
  `keel clients enable <id>` ([ADR 7](docs/adr/0007-further-clients-opt-in.md)).
- **Paste recognition is deterministic and offline** ([ADR 12](docs/adr/0012-paste-recognition-without-llm.md)).
  No LLM, no guessing, no network call to understand input. Network access is reserved for the
  documented keyless library sources, the remote-server OAuth probe and the daily update check
  ([ADR 16](docs/adr/0016-update-check-against-github-releases.md)).

### Path and platform rules

- Resolve every path through `HostEnvironment` and build it with `HostEnvironment.Combine`: it uses
  the *target* platform's separator, not the running process's. Do not call `Path.Combine`,
  `Environment.GetFolderPath`, `Environment.GetEnvironmentVariable` or `File`/`Directory` inside a
  path rule.
- Windows and macOS paths are as important as Linux ones. Unit tests cover all three on every commit;
  mark in `docs/agents.md` what was actually verified on a real machine (**L** Linux, **D** from
  official documentation, **C** from community reports) and keep the legend honest.

## Code style

- Modern C# with nullable enabled, file-scoped namespaces, one type per file, braces everywhere.
  Prefer records and collection expressions; keep methods short enough to read without comments.
- Comments explain *why*, not *what*; the code says what. XML doc comments on non-obvious core APIs
  and on every rule-bearing helper.
- Services behind interfaces when they have more than one implementation or are replaced in tests.
- 4 spaces in C#, 2 in JSON/YAML/props/csproj/axaml.
- UI: Avalonia MVVM, view models hold state and commands, views hold bindings and styles. No logic in
  code-behind beyond view plumbing. Colours, spacing and fonts come from `AgentKeel.App/Theme` and
  `docs/design/tokens.json`, not from literals in views
  ([ADR 14](docs/adr/0014-design-system.md)).
- User-facing texts: every string is authored in English and German side by side in `L.cs` /
  `AddTexts.cs`, following `docs/design/Voice.md` — factual, short, active, glossary terms only
  (catalog, group, apply, take into catalog, vault, secret). "Übernehmen" is not used at all.

## Tests

- xunit v3, Arrange/Act/Assert, one behaviour per test, named for the behaviour. Cover edge cases and
  negative paths (unparsable file, foreign entry, missing vault, invalid skill front matter), not
  coverage numbers.
- Test data comes from `tests/AgentKeel.Core.Tests/TestData.cs` (a partial class per topic, e.g.
  `TestData.Chats.cs`). Build fixtures there; never copy a real configuration file into a test.
- Tests never touch the real home: use `TestData.Linux()`, `TestData.Mac()` and `TestData.Windows()`
  for path rules and a throwaway folder (`TempMachine`, `VaultFixture`) for file-system tests.
- When you touch a format, a path table, the planner, the vault or skill linking, add the case that
  would have caught the bug — for each platform where it applies.

## Docs and changelog

- `README.md` is the user-facing entry (why, quick start, pages, CLI, install). `docs/concept.md` is
  the architecture and catalog description; `docs/agents.md` is the contract for every agent file and
  skill location; `docs/design/` holds the look, the tokens and the voice.
- Update the docs in the same change when a path, a format, a command or a catalog key changes.
  `docs/concept.md` must describe the catalog as it is today (TOML, one file per server, no
  `keel.yaml`).
- Lasting decisions become short ADRs in `docs/adr/`, next free four-digit number, titled with the
  decision and one date. `0010` exists twice (app/CLI split and Vibe); do not reuse a number.
- `CHANGELOG.md` follows Keep a Changelog: `[Unreleased]` with `Added`, `Changed`, `Fixed`, one entry
  per change a user can notice, written for users and not for the diff.

## Git

Conventional commits with a scope: `feat(app): …`, `fix(sync): …`, `docs(agents): …`,
`chore(release): v0.3.2`. Releases are a tag plus a changelog section, nothing else: the version comes
from the tag, and the section becomes the release notes the app shows as "What's new".

## Checking the app without touching real agents

Never run the app against your own `$HOME`: it would write into your real agent files.

```bash
HOME=$(mktemp -d) dotnet run --project src/AgentKeel.App -- --page 2 --theme dark
```

Use an invented catalog; `--page <n>` opens a sidebar page, `--theme light|dark` overrides the theme,
`--open add|changes` opens a page without a sidebar entry, and `--screenshot <file.png>` renders
once and quits (for the docs). On macOS, wrap the
binary in a throwaway `.app` with its own bundle id so automation cannot reach an installed AgentKeel.
Avalonia switches tabs only on real clicks, not on accessibility presses, so automation has to click
the sidebar for real.
