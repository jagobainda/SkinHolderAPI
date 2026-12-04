# Maintaining documentation

- Keep the root [AGENTS.md](../AGENTS.md) as the only agent index: reading
  conditions and links, plus the no-comments rule. Do not add other indexes.
- One coherent topic per file in `.agents/`. Link instead of copying; the code,
  `.editorconfig`, csproj files and CI are the source of truth.
- Keep actionable rules in `.agents/`. Put API contracts and behavior in
  [SkinHolderAPI/docs/](../SkinHolderAPI/docs/), such as
  [auth.md](../SkinHolderAPI/docs/auth.md) and
  [stats.md](../SkinHolderAPI/docs/stats.md).
- Verify claims against the source. Avoid test counts and package versions;
  link the file that holds them.
- When moving or deleting a document, update inbound links and check that every
  relative link resolves.
- Agent docs are in English.

## Decision records

Record a technical decision in [decisions/](decisions/) only when it is not
obvious from the code, and only instead of a code comment. Do not record what the
code already says.

- File: `NNNN-kebab-title.md`, numbered in sequence, never renumbered.
- Format: `# NNNN. Title`, then `Status`, `Context`, `Decision` and
  `Consequences` sections of a few lines each. Status is `Accepted` or
  `Superseded by NNNN`.
- Do not edit an accepted record to change the decision; add a new one that
  supersedes it.
- Authentication design decisions live in the frozen
  [auth contract](../SkinHolderAPI/docs/auth.md); do not duplicate them.

## Existing XML doc comments

The API currently has `///` comments that Swagger consumes through
`GenerateDocumentationFile` and `IncludeXmlComments` in
[Program.cs](../SkinHolderAPI/Program.cs). They conflict with the no-comments
rule. `AuthController` already uses `[EndpointSummary]` instead; the other
controllers have not been migrated. Do not add new ones. Migrating them to
attributes is a separate, explicitly requested change, not part of other tasks.
