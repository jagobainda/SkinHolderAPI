# General rules

## No comments in code

Never write a comment of any kind: `//`, `/* */`, `///` XML doc comments, `#`,
`--`, `<!-- -->`. It applies to C#, tests, `.csproj`, `.editorconfig`, workflow
YAML, scripts, SQL and `.http` files.

- If a comment would excuse or explain confusing code, fix the code instead in
  the simplest way (rename, extract, simplify), following the minimal-change and
  DRY rules below.
- If it would record a technical decision, add a short ADR in
  [decisions/](decisions/) instead, only when the decision is not obvious from
  the code. Do not document what the code already says.
- When you change code that carries an existing comment, remove the comment.
  Do not strip comments from code you are not otherwise touching.
- Why: agents tend to read comments instead of the code, trust them and stop
  reviewing the code critically, so bugs that contradict a comment go unnoticed.
- Markdown documentation is not source code; this rule does not apply to it.
- Do not use `///` to feed Swagger. See [documentation.md](documentation.md) for
  how existing `///` is handled.

## Scope and quality

- Write code, documentation, commits, branch names and PR text in English.
  Existing user-facing API messages and older docs are partly Spanish; keep the
  language of the text you edit unless asked to change it.
- Keep changes within the requested scope. Make the smallest change that solves
  the task; do not refactor or rename unrelated code.
- Do not duplicate logic. Reuse existing helpers (`Utils/`, `BaseLogic`) before
  adding new ones, and extract repeated code instead of copying it.
- Follow the project architecture ([architecture.md](architecture.md)) and the
  syntax patterns of the surrounding code ([code-style.md](code-style.md)).
- Treat warnings as failures. Do not add suppressions, disable tests, skip
  tests or widen visibility to make a change pass.

## Security and data

- Never log passwords, tokens, refresh tokens, hashes or other secrets, and never
  put them in exceptions or responses.
- Secrets live only in user-secrets or environment variables, never in
  `appsettings*.json`, code, tests, docs or commit messages. Local setup:
  [commands.md](../SkinHolderAPI/commands.md).
- Never connect to, query or migrate the production database. Use a local PostgreSQL
  or the test database ([testing.md](testing.md)).

## Hand-off

- Do not commit, push, open a PR or merge unless explicitly asked. Git actions
  follow [workflow.md](workflow.md).
- Before handing off, run every CI gate from
  [build-and-validation.md](build-and-validation.md). Report commands that could
  not run and their actual errors; do not claim success from an earlier run.
- Report conflicting instructions instead of silently choosing a weaker rule.
