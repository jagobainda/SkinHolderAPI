# 0007. SkinHolderCLI has its own session lifetime

## Status

Accepted, 2026-12-21.

## Context

The operator signs in once from the SkinHolderCLI terminal UI. The service
runs scheduled price captures unattended and persists only the refresh token.

## Decision

Accept `cli` as a native login client with 30 days of idle validity and 365 days
of absolute validity. Require Turnstile for password changes made from a `cli`
session. SkinHolderCLI uses login and refresh for scheduled work and has no
password change flow. See the [auth contract](../../SkinHolderAPI/docs/auth.md).

## Consequences

- The operator signs in again when the idle or absolute deadline is reached.
- The deployment must add `cli` with both durations to `Auth:Clients` in the
  server configuration, which is maintained outside this repository.
