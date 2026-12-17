# 12. Add servers and skills by pasting what the README says

Date: 2026-11-30 · Status: accepted

## Context

MCP servers and skills document their installation in many shapes: `mcpServers` JSON, VS Code `servers` + `inputs`, Codex TOML, `claude|codex|gemini mcp add` commands, Cursor and VS Code install links, plain `npx`/`uvx`/`docker` lines, bare remote URLs, registry entries, git repositories, `npx skills add` and `/plugin` commands. Typing them into a form by hand is slow and error-prone, and tokens end up in plain text.

## Decision

`Core/Intake` recognises such text deterministically, without an LLM:

- **Offline first.** `Recognizer` turns pasted text into server drafts or a source to look up. It reuses the shape of every client's format, normalises variable syntax to `${VAR}`, splits whole command lines, removes `cmd /c`, turns the `mcp-remote` bridge back into a remote server and derives a name from the package, image or host.
- **Placeholders become fields.** `YOUR_API_KEY`, `<token>`, `${input:id}`, empty secrets and `${VAR}` references become `MissingValue` slots. Secret values go straight into the vault; the filled-in value is never written to an agent file.
- **Lookups are explicit.** Packages, registry names, repositories, archives and skill sources resolve through `IntakeResolver`: the official MCP Registry (and npm `mcpName` / PyPI `mcp-name:`) for variable descriptions and secret flags; git hosts over plain HTTPS (`info/refs` for the ref list, one archive per commit), so GitHub, GitLab, Forgejo and Gitea work without a token or API quota. A remote URL is asked once without credentials to tell OAuth from a token.
- **Skills remember their source.** A skill taken from a repository keeps `.keel-source.toml` next to `SKILL.md` (repository, path, ref, commit, content hash). `keel skills update` compares with upstream and keeps skills that were edited in the catalog.
- **No paste needed.** A server added directly in an agent (following a README) shows up as a question with "roll out everywhere", "only this agent" and "ignore".

The CLI (`keel add`, `keel skills update`) and the app's Add page share this code.

## Consequences

New install shapes need a recogniser and a test, not a model. Recognition is predictable and testable, and works offline for everything that is not a lookup. Unknown or ambiguous text is reported as not recognised instead of guessed. Archives are extracted with size limits, without links and without paths outside the target folder.
