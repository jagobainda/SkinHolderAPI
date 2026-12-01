# 0002. GamerPay is a historical-only market

## Status

Accepted, 2026-12-01.

## Context

GamerPay closed in May 2026. Existing records hold its prices.

## Decision

Keep GamerPay as a historical-only market in `/stats`. In stored prices, zero
means missing data, not a real price.

## Consequences

- Do not delete the market or its data.
- Do not treat zero prices as values in statistics.
- Fee, net value and break-even for GamerPay are not available; see
  [stats.md](../../SkinHolderAPI/docs/stats.md).
