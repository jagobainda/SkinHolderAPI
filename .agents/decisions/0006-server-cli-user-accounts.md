# 0006. User accounts are managed only through the server CLI

## Status

Accepted, 2026-12-08.

## Context

v2 starts on an empty `users` table ([0003](0003-fresh-schema-v2.md)) and the
frozen [auth contract](../../SkinHolderAPI/docs/auth.md) has no registration or
user administration endpoint. Accounts still have to be created and their
passwords reset by the operator, without widening the HTTP attack surface.

## Decision

- There is no HTTP endpoint to register or administer users. Accounts are
  created and reset only with the `create-user` and `set-password` modes of
  [Program.cs](../../SkinHolderAPI/Program.cs), run on the server with its
  configuration ([deployment.md](../deployment.md#creating-the-first-user)).
- The password is read only from standard input or a terminal without echo,
  never from an argument or environment variable, which other processes and
  shell history can expose.
- What `set-password` revokes and clears is specified in the
  [auth contract](../../SkinHolderAPI/docs/auth.md#caducidad-y-revocación).

## Consequences

- Creating or recovering an account needs shell access to the server.
- A future HTTP endpoint for this would require a new record and a contract
  change.
