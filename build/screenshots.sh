#!/bin/bash
# Renders the screenshots for the docs: an invented machine in a throwaway home, in English.
# Usage: build/screenshots.sh   (from the repository root, after "dotnet build")
# The home is thrown away afterwards, and the PATH holds no keychain tool, so neither your agents
# nor your keychain are touched. The library page reads Docker's public MCP catalog.
set -eu
REPO="$(cd "$(dirname "$0")/.." && pwd)"
S="$(mktemp -d)"; trap 'rm -rf "$S"' EXIT
H="$S/home"; OUT="$REPO/docs/design/screenshots"; mkdir -p "$H" "$S/bin"
DOTNET="$(readlink -f "$(command -v dotnet)")"
for tool in env sh timeout; do ln -s "$(command -v $tool)" "$S/bin/$tool"; done
run() { env -u XDG_STATE_HOME -u XDG_CONFIG_HOME -u XDG_DATA_HOME HOME="$H" PATH="$S/bin" DOTNET_ROOT="$(dirname "$DOTNET")" DOTNET_NOLOGO=1 DOTNET_CLI_HOME="$H" LANG=en_US.UTF-8 LC_ALL=en_US.UTF-8 "$@"; }
keel() { run "$DOTNET" run --no-build --project "$REPO/src/AgentKeel.Cli" -- "$@"; }
shot() { local name="$1"; shift; run timeout 90 "$DOTNET" run --no-build --project "$REPO/src/AgentKeel.App" -- "$@" --screenshot "$OUT/$name.png" >/dev/null 2>&1; echo "$name"; }

# Installed agents, still empty.
mkdir -p "$H/.codex" "$H/.config/opencode" "$H/.pi/agent" "$H/.config/Claude" "$H/.vibe" "$H/.grok" "$H/.claude"
echo '{}' > "$H/.claude.json"; : > "$H/.codex/config.toml"; echo '{}' > "$H/.config/opencode/opencode.json"
echo '{ "mcpServers": {} }' > "$H/.pi/agent/mcp.json"; echo '{ "mcpServers": {} }' > "$H/.config/Claude/claude_desktop_config.json"

C="$H/catalog"; keel init "$C" >/dev/null
mkdir -p "$H/.local/share/agentkeel"; printf '#!/bin/sh
' > "$H/.local/share/agentkeel/keel-run"; chmod +x "$H/.local/share/agentkeel/keel-run"
printf 'keel_run = "%s"
' "$H/.local/share/agentkeel/keel-run" >> "$H/.config/agentkeel/config.toml"
printf 'invented passphrase 1\n' | keel vault init >/dev/null 2>&1
printf 'invented passphrase 1\n' | keel vault unlock --key-file >/dev/null 2>&1
for ref in "github GITHUB_TOKEN" "postgres DATABASE_URL" "linear LINEAR_API_KEY"; do printf 'invented-value\n' | keel vault set $ref >/dev/null 2>&1; done

server() { mkdir -p "$C/mcp/$1"; cat > "$C/mcp/$1/$2.toml"; }
server common context7 <<'T'
description = "Current documentation for libraries"
transport = "http"
url = "https://mcp.context7.com/mcp"
T
server common filesystem <<'T'
description = "Read and write files below the projects folder"
transport = "stdio"
command = "npx"
args = ["-y", "@modelcontextprotocol/server-filesystem", "${HOME}/projects"]
T
server common github <<'T'
description = "Issues, pull requests and code search"
transport = "stdio"
command = "npx"
args = ["-y", "@modelcontextprotocol/server-github"]

[env]
GITHUB_TOKEN = "vault:github/GITHUB_TOKEN"
GITHUB_TOOLSETS = "repos,issues"
T
server common postgres <<'T'
description = "Read-only queries against the development database"
transport = "stdio"
command = "uvx"
args = ["postgres-mcp", "--access-mode=restricted"]

[env]
DATABASE_URL = "vault:postgres/DATABASE_URL"
T
keel sync --force >/dev/null 2>&1

# Someone edits one agent by hand, and the catalog grows: changes and one conflict wait.
sed -i 's#${HOME}/projects#${HOME}/work#' "$H/.codex/config.toml"
server common playwright <<'T'
description = "Drive a browser"
transport = "stdio"
command = "npx"
args = ["-y", "@playwright/mcp@latest"]
T
server common linear <<'T'
description = "Issues and projects"
transport = "http"
url = "https://mcp.linear.app/mcp"

[headers]
Authorization = "vault:linear/LINEAR_API_KEY"
T

keel skills new common code-review "Review a change for bugs, missing tests and unclear names. Use before opening a pull request." >/dev/null
keel skills new common release-notes "Write release notes for users from the merged changes. Use when preparing a release." >/dev/null
keel skills new common commit-messages "Write conventional commit messages with a scope. Use when committing." >/dev/null
keel skills new common postgres-migrations "Write and review database migrations that are safe to run on a live database." >/dev/null

chat() { mkdir -p "$(dirname "$1")"; cat > "$1"; }
chat "$H/.claude/projects/-projects-shop/a.jsonl" <<'T'
{"type":"user","cwd":"/projects/shop","message":{"role":"user","content":"The checkout total is wrong when a voucher and free shipping apply together."}}
{"type":"assistant","message":{"role":"assistant","content":[{"type":"text","text":"The voucher is applied after shipping is added. I moved it before and added a test for the combination."}]}}
{"type":"ai-title","aiTitle":"Fix the checkout total with voucher and free shipping","sessionId":"a"}
T
chat "$H/.claude/projects/-projects-docs/b.jsonl" <<'T'
{"type":"user","cwd":"/projects/docs","message":{"role":"user","content":"Rewrite the getting started page so it fits on one screen."}}
{"type":"assistant","message":{"role":"assistant","content":[{"type":"text","text":"Done: three steps, one command each, and a link to the reference for everything else."}]}}
{"type":"ai-title","aiTitle":"Shorten the getting started page","sessionId":"b"}
T
chat "$H/.codex/sessions/2026/01/04/rollout-c.jsonl" <<'T'
{"type":"session_meta","payload":{"cwd":"/projects/api"}}
{"type":"response_item","payload":{"type":"message","role":"user","content":[{"type":"input_text","text":"Add pagination to the orders endpoint."}]}}
{"type":"response_item","payload":{"type":"message","role":"assistant","content":[{"type":"output_text","text":"The endpoint takes page and limit now; the tests cover the last page."}]}}
T

shot overview-night --page 0 --theme dark
shot overview-day --page 0 --theme light
shot servers-night --page 1 --theme dark
shot servers-day --page 1 --theme light
shot skills-night --page 2 --theme dark
shot library-night --page 3 --theme dark
shot agents-night --page 4 --theme dark
shot secrets-night --page 5 --theme dark
shot chats-night --page 6 --theme dark
shot changes-night --open changes --theme dark
shot add-night --open add --theme dark

# The README shows four of them.
for pair in servers-night:servers changes-night:changes add-night:add overview-day:overview-day; do
  cp "$OUT/${pair%%:*}.png" "$REPO/docs/assets/screenshot-${pair##*:}.png"
done
