# 13. Library sources for servers and skills

Date: 2026-11-30 · Status: accepted

## Context

People want to find MCP servers and skills without knowing a name. Several directories exist; checked on 2026-11-30:

- The official **MCP Registry** is open and keyless, but its search matches names only and it holds many thousand entries of mixed quality.
- **Docker's MCP catalog** (`catalog.json`, MIT, about 300 curated servers) is one static file with descriptions, categories, secrets and settings.
- **Glama** and **PulseMCP** need an API key; Glama's data licence also requires attribution and a link on every entry shown. **Smithery** answered with errors.
- **skills.sh** answers `GET /api/search?q=` without a key (undocumented; its documented API needs a Vercel token). **SkillsMP** allows 50 anonymous requests a day. claude-plugins.dev is offline.

## Decision

`Core/Intake/Library` searches four sources, each optional:

- **Servers:** Docker's catalog for browsing and full-text search, downloaded at most once a day and cached, so it works offline afterwards; the MCP Registry for name search. Docker entries become ready drafts (`docker run -i --rm …` or the remote URL); registry entries resolve as before.
- **Skills:** skills.sh for search, and a short list of well-known skill repositories shipped with AgentKeel for browsing. Both lead to a git source, which `IntakeResolver` reads as usual.

No source with a required key or attribution duty. A source that cannot be reached is reported by name; the others still answer. The app has a Library page; the CLI has `keel add --search` and `keel library`.

## Consequences

The skills.sh endpoint may change or disappear without notice. It is kept in one method with a test of its format; when it fails, the curated list and pasting a repository still work. Docker images run only where Docker is installed; the Add page shows that per agent like for any `docker` line. Keyed sources can be added later with the key in the vault.
