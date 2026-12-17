# Security

AgentKeel writes the configuration files of your coding agents and keeps the tokens of your MCP servers. A flaw here can leak a secret or change what an agent runs, so reports are welcome and handled first.

## Reporting a vulnerability

Report it privately through GitHub: **Security → Report a vulnerability** on [knaepel/agentkeel](https://github.com/knaepel/agentkeel/security/advisories/new). Do not open a public issue for it.

Please include the AgentKeel version (`keel --version`), the platform, what you did and what happened. Never include a real token, a vault file, a passphrase or a recovery code; an invented value shows the problem just as well.

This is a project maintained in spare time. Expect a first answer within a week. A confirmed vulnerability is fixed in the next release and credited in its notes, unless you prefer otherwise.

## Supported versions

Only the latest release gets fixes. AgentKeel tells you when a newer one exists.

## What AgentKeel protects, and what it does not

- **Secrets at rest.** Each secret is its own file, encrypted with AES-256-GCM under a random 256-bit master key, with its reference as associated data. The master key is wrapped with your passphrase and with a recovery code (PBKDF2-HMAC-SHA256, 600,000 iterations). The catalog folder can therefore live in a synced folder; whoever gets the folder without the passphrase or the recovery code gets no secret.
- **Secrets on your machine.** After unlocking, the master key sits in the operating system's keychain, or, only if you choose so on a machine without one, in a file only your user can read. Anything that runs as your user can use it, exactly like the agents do. AgentKeel does not protect against other software running under your account.
- **Secrets in agent files.** A value kept in the vault never reaches an agent's configuration file: the agent starts `keel-run`, which resolves the secret at launch. A token you leave as plain text in the catalog is written into the agent files as it is; the Overview points such values out.
- **MCP servers are code you run.** AgentKeel configures servers; it does not review, sandbox or restrict them. Add only servers you trust, from the library as much as from a README.
- **Agent files.** Every write is atomic and backed up, and a change made by hand in an agent is shown as a conflict instead of being overwritten.

## Network access

AgentKeel runs offline except for these requests, none of which carries data about your machine or your catalog:

- the library sources you search or browse (Docker's MCP catalog, the MCP Registry, skills.sh, GitHub for skill repositories),
- one request to a remote server's address when you add it, to see whether it asks for OAuth,
- the list of releases on GitHub, once a day, which can be switched off under Settings.

There is no telemetry and no account.
