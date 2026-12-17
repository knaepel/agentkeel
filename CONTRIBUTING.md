# Contributing

Thanks for looking into AgentKeel. Bug reports, agents that are missing or changed their file format, and fixes are all welcome.

## Reporting a bug

Open an issue with the AgentKeel version (`keel --version`), the platform, and the agent the problem shows in. The output of `keel status` and `keel plan` usually explains a sync problem. Remove tokens, real paths and host names first. Security problems go through [SECURITY.md](SECURITY.md), not through an issue.

## An agent's file format changed, or an agent is missing

[docs/agents.md](docs/agents.md) is the contract for every file AgentKeel reads and writes, and says how each entry was verified. A link to the agent's documentation, or a redacted example of its file, is enough to start. Paths verified on a real Windows or macOS machine are especially useful.

## Changing code

You need the .NET 10 SDK pinned in `global.json`.

```bash
dotnet build
dotnet test
```

Warnings are errors, and CI builds and tests on Linux, Windows and macOS. To look at the app, never run it against your own home, because it would write into your real agent files:

```bash
HOME=$(mktemp -d) dotnet run --project src/AgentKeel.App
```

[AGENTS.md](AGENTS.md) holds the rules for the code, for people and for coding agents alike. The ones that matter most for a pull request:

- Keep the change small, and add the test that would have caught the bug, for each platform it applies to.
- New catalog operations go into `AgentKeel.Core` first; the app and `keel` share them.
- Every text in the app is written in English and German side by side.
- No personal or machine-specific data in code, tests, docs or screenshots, and no real secret anywhere.
- Update the docs and add a line to `CHANGELOG.md` under `[Unreleased]` when a user can notice the change.
- Commit messages follow Conventional Commits with a scope, for example `fix(sync): keep unknown keys in the Codex file`.

For anything larger than a fix, open an issue first so the direction is clear before you spend time on it.

## License

Contributions are licensed under the [MIT License](LICENSE) of the project.
