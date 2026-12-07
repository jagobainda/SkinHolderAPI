# 0002. GamerPay is a historical-only market

## Status

Superseded by [0003](0003-fresh-schema-v2.md), 2026-12-07.

## Context

GamerPay closed in May 2026. Existing records hold its prices.

## Decision

Keep GamerPay as a historical-only market in `/stats`. In stored prices, zero
means missing data, not a real price.

## Consequences

- Do not delete the market or its data.
- Do not treat zero prices as values in statistics.
- Break-even for GamerPay is not available; see
  [stats.md](../../SkinHolderAPI/docs/stats.md).
