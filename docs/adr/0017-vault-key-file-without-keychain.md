# 17. Without a keychain, the vault key may live in an owner-only file

Date: 2026-12-12 · Status: accepted

## Context

[ADR 4](0004-vault-and-launcher.md) caches the unwrapped master key in the OS keychain and names `AGENTKEEL_VAULT_KEY` for headless machines. Many Linux desktops have no Secret Service or no `secret-tool`. There the app could create a vault but never unlock it, and the only way forward was a terminal: print the key, put it into an environment variable, and make sure GUI agents inherit it, which they usually do not. For a first-time user that is a dead end right in the setup.

`keel-run` starts servers unattended, so the key has to be readable without a prompt somewhere. The environment variable route in practice ends in a shell profile, a plain file with default permissions.

## Decision

- When no keychain can be used, AgentKeel offers to keep the key in a file: `keys/<account>.key` in the local state folder, created for the owner only (`0600` in a `0700` folder). It is never in the catalog and never synced.
- It happens only on the user's explicit choice: a dialog in the app that names the trade-off, or `keel vault unlock --key-file`. A failed keychain never falls back to the file on its own, and a machine with a working keychain is not offered it in the app.
- Reading looks at the file first, then the keychain; `AGENTKEEL_VAULT_KEY` still comes before both. Locking removes the file and the keychain entry. `keel vault status` shows when the key is in a file.

## Consequences

Any program running as the user can read the key file, as it can read an SSH key without a passphrase; a keychain that asks per application protects better, and the dialog says so. On Windows the file relies on the profile folder's permissions, but Credential Manager is always there, so the offer does not come up.

The setup works end to end on a machine without a keychain, and `keel-run` needs no environment variable there.
