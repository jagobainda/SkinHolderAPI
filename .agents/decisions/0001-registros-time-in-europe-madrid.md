# 0001. registros time stays in Europe/Madrid

## Status

Accepted, 2026-12-01 (decided by the owner).

## Context

`registros.fechahora` is a `DATETIME` without offset and existing rows hold
Madrid wall time. Converting it to UTC would need a data migration.

## Decision

Keep `registros.fechahora` as Europe/Madrid wall time, without a migration.
Write it through `SpainTime`. Return it as ISO 8601 with offset. Servers run
in Madrid time.

## Consequences

- Never write `DateTime.Now` or `DateTime.UtcNow` into `registros.fechahora`.
- The API output is unambiguous because it carries the offset.
- A server running in another time zone corrupts new rows.
