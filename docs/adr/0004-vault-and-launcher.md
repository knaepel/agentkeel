# 4. Encrypted vault in the catalog, delivered by keel-run

Date: 2026-11-26 · Status: accepted

## Context

Tokens sit in plain text in many agent files. GUI agents do not inherit shell environment variables, and agents differ in how (or whether) they expand variable references.

## Decision

Secrets are stored encrypted in the synced catalog, one file per secret: `vault/<server>/<NAME>.secret`, referenced as `vault:<server>/<NAME>`. A random 256-bit master key encrypts every secret with AES-256-GCM; the reference is the associated data, so a file copied to another name does not decrypt. `vault/vault.key.json` holds the master key wrapped twice, with keys derived from the passphrase and from a recovery code shown once at creation. Once unlocked, the master key is cached in the OS keychain per machine and catalog (Windows Credential Manager, macOS keychain, Secret Service via `secret-tool`); headless machines set `AGENTKEEL_VAULT_KEY` instead.

Agents start stdio servers through `keel-run <id>`, which resolves secrets and starts the real server with stdio inherited. HTTP headers use each agent's helper mechanism (`keel-run --headers <id>`, `keel-run --secret <ref>`), otherwise `keel-run` bridges stdio to HTTP. OAuth tokens stay with the agents.

### Format: AES-256-GCM and PBKDF2 instead of age and Argon2id

The first plan was the age format with an Argon2id-wrapped key, so `age -d` would work without AgentKeel. Neither is in the .NET base class library, and `keel-run` is NativeAOT with no third-party crypto dependency. The vault therefore uses AES-256-GCM and PBKDF2-HMAC-SHA256 with 600,000 iterations and a 16-byte salt (OWASP's recommendation for PBKDF2-SHA256). Every file carries a format version, and every wrapped key names its KDF and parameters, so a later version can switch to Argon2id by rewrapping the master key without re-encrypting any secret. The files are plain JSON with base64 fields and decrypt with any AES-GCM implementation.

## Consequences

Rotating a secret needs no config rewrite. Uninstalling AgentKeel breaks servers that use `keel-run`, so an export back to plain configuration is required. The vault is as strong as its passphrase; PBKDF2 resists GPU guessing less than Argon2id would. Anyone with the cached key (keychain access or `AGENTKEEL_VAULT_KEY`) can read every secret of that catalog.
