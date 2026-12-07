# Agent documentation index

Read the documents below before the corresponding work. Follow links explicitly;
this index does not load their contents. Paths are relative to this repository.

## Mandatory rule: no comments in code

**Never write a single comment in source code**: no `//`, `/* */`, `///` XML doc
comments, `#`, `--` or `<!-- -->`. This includes tests, build files, scripts and
SQL.

- If a comment would explain confusing code, fix the code instead in the
  simplest way (rename, extract, simplify).
- If it would record a technical decision that is not obvious from the code,
  add a short ADR in [.agents/decisions/](.agents/decisions/) instead.
- When you change code that carries a comment, remove the comment.
- Why: agents read comments instead of the code, trust them and stop reviewing
  the code critically, so bugs that contradict a comment go unnoticed.

Details: [.agents/general.md](.agents/general.md).

## Topics

| When | Read |
| --- | --- |
| Every task | [.agents/general.md](.agents/general.md) |
| Branching, committing or opening a PR | [.agents/workflow.md](.agents/workflow.md) |
| Changing controllers, logic, data services, DI, rate limiting or errors | [.agents/architecture.md](.agents/architecture.md) |
| Changing the schema, models or `DbContext` | [.agents/database.md](.agents/database.md) |
| Changing login, sessions, tokens or lockout | [.agents/auth.md](.agents/auth.md) |
| Writing C# or project files | [.agents/code-style.md](.agents/code-style.md) |
| Changing behavior or tests | [.agents/testing.md](.agents/testing.md) |
| Building or validating changes, changing CI | [.agents/build-and-validation.md](.agents/build-and-validation.md) |
| Deploying, creating the databases or populating the item catalog | [.agents/deployment.md](.agents/deployment.md) |
| Changing documentation, agent instructions or recording a decision | [.agents/documentation.md](.agents/documentation.md) |

## Product references

| Topic | Read |
| --- | --- |
| Authentication contract (frozen) | [SkinHolderAPI/docs/auth.md](SkinHolderAPI/docs/auth.md) |
| `/stats` endpoints and metrics | [SkinHolderAPI/docs/stats.md](SkinHolderAPI/docs/stats.md) |
| Local PostgreSQL test cluster, catalog import, scaffolding and user-secrets commands | [SkinHolderAPI/commands.md](SkinHolderAPI/commands.md) |
| Technical decisions | [.agents/decisions/](.agents/decisions/) |
