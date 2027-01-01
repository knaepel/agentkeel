# Changelog

## [Unreleased]

## 0.6.0 - 2027-01-01 18:52

### Added

- AgentKeel can leave a core agent alone. **Stop syncing** on the Agents page, or `keel clients disable <id>`, switches the agent off on this machine: its MCP servers, its own skill folders and its instruction file stay exactly as they are until you start syncing it again. Skills in the shared `.agents/skills` folder are still linked, because several agents read them.

## 0.5.1 - 2026-12-21 11:52

### Fixed

- Grok CLI now uses the registered OAuth client and callback port from the catalog when a server requires them.
- Grok CLI on Linux now receives `DBUS_SESSION_BUS_ADDRESS` and `XDG_RUNTIME_DIR` for vault-backed MCP servers so `keel-run` can reach the desktop Secret Service instead of failing with an X11 D-Bus autolaunch error.

## 0.5.0 - 2026-12-21 11:07

### Added

- AgentKeel detects Grok CLI and syncs MCP servers, skills and instructions. Servers that need vault secrets run through `keel-run`.

## 0.4.1 - 2026-12-17 15:11

### Fixed

- Two servers that run the same program for different accounts or instances, such as one mail server per mailbox, are no longer reported as "look like the same server".

## 0.4.0 - 2026-12-17 14:44

### Added

- AgentKeel tells you when a new version is released. The Overview and Settings show it with **What's new…**: the changes since the version you have, and a link to the download. It reads the list of releases on GitHub once a day, sends nothing about your machine, and can be switched off under Settings. `keel update` does the same check.
- Settings shows the installed version.
- The first start walks through four steps on the Overview, one at a time: choose the catalog folder, create or unlock the vault, bring in the servers your agents already have, and write the catalog into the agents. The vault comes before the servers, so tokens go straight into it. The vault and the import can be skipped.
- Choosing a folder that already holds other files asks whether to create the catalog in a folder of its own inside it.
- On a machine without a keychain the vault can be unlocked all the same: AgentKeel asks whether to keep the key in a file only you can read (`keel vault unlock --key-file`). Before, the app could create a vault there but not unlock it.
- Empty pages say what belongs there: MCP servers, Skills and Secrets explain themselves while the catalog is new.
- Settings has a language choice: system language, English or Deutsch.
- Groups can be renamed and, when empty, deleted under Settings (`keel scope <scope> rename <new>` / `delete`).
- The note AgentKeel keeps in your agents' instruction files can be edited under Settings.
- The Overview says when servers exist only in your agents and leads to them.
- A key or table AgentKeel does not know in a catalog file survives a save, so a newer version on another machine and your own additions are not lost.
- **Remove AgentKeel** under Settings, and `keel uninstall`: takes AgentKeel's servers, skill links and note out of your agents and removes its settings from the machine. The catalog and the backups stay.
- **Quit AgentKeel** under Settings, for desktops that show no tray icon.

### Changed

- `keel skills import-legacy` and the takeover of links from an earlier link script are gone; they served a setup that predates the first release.
- Backups are kept for 30 days. Older ones are removed the next time you apply changes, so copies of agent files with tokens in them do not pile up.
- A build with a package that has a known vulnerability fails instead of only warning. Building needs a current .NET 10 SDK.

### Fixed

- Applying to Codex could damage settings next to a server, such as `[tui]`, and break a value written over several lines. Both stay as they are now, as do comments inside a server's section; the same holds for Vibe.
- An agent file that is a link, for example into a dotfiles repository, stays a link when AgentKeel writes it.
- Tokens inside arguments and addresses (`--api-key=…`, `?token=…`) are masked wherever AgentKeel shows a server, `keel plan` included.
- Bringing in a server whose name has spaces or slashes no longer stops the whole import. A name that cannot be a file name on every platform is refused with a clear message.
- A server with "conflict" in its name is no longer mistaken for a copy made by a sync tool.
- `keel vault set` takes a piped value that spans several lines, such as a private key, whole.
- Renaming or moving a server can no longer lose it when the new file cannot be written; catalog files are written in one step.
- Replacing a skill works when the catalog is on another drive than AgentKeel's own data.
- `keel-run` understands `${NAME:-default}` as the server test does, and refuses to send headers to another host than the configured one.
- Counts of one read correctly ("1 group", "1 server").
- The Secrets page no longer names the keychain when the vault key is kept in a file.
- Saving a server in the app keeps the comments in its catalog file; before, a note written there by hand was lost.
- A catalog or group folder chosen while the app runs is followed right away; before, changes from other machines were only noticed after a restart.
- **Website** in the Library opens the page; before, the button did nothing.
- Creating a vault on a machine without a keychain still shows the recovery code. Before, the vault was created and the code was lost.
- Bringing in servers from your agents asks before it copies tokens as plain text into the catalog folder, and offers to create or unlock the vault first.
- On Windows, a repository folder with `&`, `|` or `^` in its name can no longer run a command when its skills are linked.
- On Linux and macOS, backups and AgentKeel's record of what it wrote are readable only by you.

## 0.3.5 - 2026-12-09 11:18

### Fixed

- The app no longer hangs at start when a workspace is a large folder on a network drive, such as a mounted Nextcloud. Repositories are searched at most four folder levels below a workspace, and the search for new repositories runs in the background.
- When skills cannot be linked, for example because a workspace folder is missing, the changes bar says so instead of "All agents are up to date". Long messages in the bar wrap instead of running under its buttons.

## 0.3.4 - 2026-12-04 11:30

### Fixed

- OpenCode 2 is recognised as installed even before it has an `opencode.json`, and sync creates the file: MCP servers go to `mcp.servers` with `disabled` and `oauth.client_id`/`oauth.callback_port`. Servers an older AgentKeel left directly under `mcp` are read and moved into `servers`, so nothing is written twice.

## 0.3.3 - 2026-12-04 10:37

### Fixed

- Sync no longer drops the catalog's pre-registered OAuth client for Vibe and OpenCode: Vibe gets `client_id` and `redirect_port` in `[mcp_servers.auth]`, OpenCode gets `clientId` and `callbackPort` in the remote entry's `oauth` object. Without them the clients fell back to dynamic client registration, which servers that refuse it answer with 403.

## 0.3.2 - 2026-12-04 09:04

### Fix

- AgentKeel macOS Image

## 0.3.1 - 2026-12-04 08:52

### Added

- A macOS installer: every release now includes `AgentKeel-<version>-osx-arm64.dmg` with AgentKeel.app, `keel` and `keel-run` inside. It is not yet Apple-notarized, so macOS asks once whether to open it.
- Sync MCP servers and skills to Mistral Vibe: `[[mcp_servers]]` in `~/.vibe/config.toml`, `.vibe/config.toml` per project, skill links in `~/.vibe/skills` and `.vibe/skills`, and the shared instruction block in `~/.vibe/AGENTS.md`.

## 0.3.0 - 2026-12-01 07:32

### Added

- Add MCP servers and skills by pasting what their README says, on the new Add page or with `keel add`: AgentKeel recognises install commands, config snippets, install links, URLs, packages and repositories, fills in the details and asks only for missing tokens, which go straight into the vault.
- Take skills from GitHub, GitLab or Forgejo repositories and get their new versions later, in the app or with `keel skills update`.
- Get offered to roll out a server everywhere when you add it directly in one agent.
- Browse and search MCP servers and skills on the new Library page, or with `keel library` and `keel add --search`: Docker's curated MCP catalog, the MCP Registry, skills.sh and a list of well-known skill repositories. Adding an entry fills in everything and asks only for its tokens.

### Changed

- A new look for the whole app in a dark and a light theme, with its own fonts and a new logo: calmer pages, clear status labels, and a bar at the bottom that turns coloured only when changes wait for the agents.
- Clearer, consistent texts in English and German, with one word for each thing (for example "take into the catalog" and "apply").

### Fixed

- Starting AgentKeel again while it runs brings its window to the front instead of adding another tray icon.

## 0.2.0 - 2026-11-30 15:04

### Added

- Create, move, delete and take local skills into the catalog, in the app and with `keel skills new`, `move` and `delete`.
- Set, replace and delete single secrets, see which server uses each one, and change the vault passphrase in the app.
- Turn syncing on for further clients, choose whether a group goes to every agent or only to its projects, and switch off automatic linking of new repositories, all in the app.
- The catalog can name a pre-registered OAuth client and its callback port (`oauth_client_id`, `oauth_callback_port`) for sign-in servers that refuse dynamic client registration. AgentKeel writes them for Claude Code and Codex.

### Changed

- The app is reorganised around tasks: a sidebar with Overview, MCP servers, Skills, Agents, Secrets, Chats and Settings, and a bar that always shows what is not yet in the agents, with Review, Apply now and Undo.
- The Overview lists everything that needs attention, such as conflicts, broken skills, a locked vault, a missing keel-run, plain-text secrets and servers that look like duplicates, each with the button that fixes it. A first start guides through choosing the catalog and taking over what the agents have.
- Each MCP server has its own page: a form with secrets that go straight into the vault, an Agents tab that says per agent why it gets the server or not, with field-by-field differences, and a Test tab. The matrix stays one click away.
- Conflicts are resolved one by one, either by taking the agent's version into the catalog or by overwriting it with the catalog.
- `keel` now introduces itself as the command line for coding agents and scripts; people use the app.

### Fixed

- Servers that sign in with OAuth no longer show up as changed in an agent right after syncing.
- Renaming a server no longer leaves the old catalog file behind as a duplicate, and a rename never overwrites another server.
- Servers of a group that goes only to its projects now show up in the matrix, instead of being hidden or shown as going to every agent.
- Deleting a server asks first, names the agents that lose it and keeps a backup of the catalog file.
- The differences shown for an agent now include the OAuth client, so a lost fixed client ID is visible.
- Umlauts in capital letters are no longer drawn without their dots on macOS.
- The German interface shows conflicts and the tray menu in German.

## 0.1.0 - 2026-11-26

### Added

- Share one MCP server catalog across supported coding agents and preview configuration changes before applying them.
- Link catalog skills into your agents and workspace repositories with `keel skills`.
- Store credentials in an encrypted vault and load them when an MCP server starts, including vault-backed servers in Codex on Linux.
- See where each agent stores its MCP configuration and check which servers respond with `keel doctor`.
- Find local chats from Claude Code, Codex, OpenCode and pi, then continue them in another agent from the original project folder on Linux.
- Run AgentKeel from a Linux AppImage with a desktop menu entry and optional autostart.
