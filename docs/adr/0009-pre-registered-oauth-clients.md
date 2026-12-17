# 9. The catalog can hold a pre-registered OAuth client

Date: 2026-11-30 · Status: accepted

## Context

Some authorization servers reject dynamic client registration, so an agent can only sign in with a client ID registered in advance, sometimes with a fixed callback port. A catalog that only says `oauth = true` produces agent entries that cannot sign in.

## Decision

A server may set `oauth_client_id` and, optionally, `oauth_callback_port`. The ID names a public client and is not a secret. AgentKeel writes both only for agents whose format is supported, keeping the other keys of their OAuth settings. Without a client ID in the catalog, AgentKeel leaves the agent's OAuth settings as they are.

## Consequences

Sign-in stays with the agents, which keep their own tokens. Agents without support get the server without the client and may fail to sign in. Removing the client from the catalog does not remove it from agent files. AgentKeel versions that do not know the fields ignore them and drop them when they save the server.
