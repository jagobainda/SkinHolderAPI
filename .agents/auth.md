# Authentication

The contract in [SkinHolderAPI/docs/auth.md](../SkinHolderAPI/docs/auth.md) is
frozen and is the source of truth for tokens, sessions, refresh rotation,
lockout, rate limits and deployment requirements. Its design decisions are
recorded there; do not duplicate them here.

- Read the contract before changing anything under `Application/Auth/`,
  `DataService/Auth/`, `AuthController`, `UserSettingsController` or the
  `login`, `refresh` and `sensitive` rate limit policies.
- A change to behavior, endpoints, claims, error `code` values or limits must
  update the contract in the same change, and the desktop, Android and web
  clients must be kept in sync. Call this out when handing off.
- Do not weaken a control to make a test pass.
- Never log or return passwords, access tokens, refresh tokens or their hashes.
- Signing key and Turnstile secret come from user-secrets or environment
  variables ([commands.md](../SkinHolderAPI/commands.md)).
- Auth tests are described in [testing.md](testing.md).
