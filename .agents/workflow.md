# Workflow

Read this before branching, committing or opening a PR. Shared task rules are in
[general.md](general.md).

- The default branch is `master`. Branch off it and open PRs against it.
- Name branches `<type>/<kebab-description>` in English, using the most specific
  type: `feat`, `fix`, `security`, `chore`, `docs`, `refactor`, `perf`, `test`,
  `ci`, `build`. Example: `fix/refresh-token-reuse-revocation`.
- Write conventional commit messages in English (`type: summary`, same types),
  describing the change and why it was needed.
- One logical change per PR. Do not bundle unrelated refactors, reformatting of
  untouched files or dependency bumps.
- Dependabot owns dependency updates
  ([dependabot.yml](../.github/dependabot.yml)); do not bump versions by hand
  unless asked. [CODEOWNERS](../.github/CODEOWNERS) assigns the reviewer.
- A PR must pass every gate in [CI](../.github/workflows/ci.yml); see
  [build-and-validation.md](build-and-validation.md).
- Never rewrite published history or force-push a shared branch.
- Do not commit, push, open a PR or merge unless explicitly asked.
