# Build and validation

Run every command from the repository root, where
[global.json](../global.json) pins the .NET 11 SDK feature band and the
Microsoft.Testing.Platform runner. Running from a subfolder misses that file.

## Full CI gates

The jobs are defined in [ci.yml](../.github/workflows/ci.yml) and run on every PR
to `master`.

```powershell
dotnet restore SkinHolderAPI.sln
dotnet format SkinHolderAPI.sln --verify-no-changes --verbosity diagnostic
dotnet build SkinHolderAPI.sln --no-restore --configuration Release
dotnet test --solution SkinHolderAPI.sln --no-restore --configuration Release
dotnet list SkinHolderAPI.sln package --vulnerable --include-transitive --format json --output-version 1
```

- Formatting is a separate gate. To fix it, run `dotnet format SkinHolderAPI.sln`
  and verify again. CI runs it on Windows because `.editorconfig` requires CRLF.
- Set `SKINHOLDER_TEST_POSTGRES` to run the integration tests
  ([testing.md](testing.md)); otherwise they are skipped.
- The vulnerability command only produces a report. CI parses its JSON and fails
  if any top-level or transitive package has vulnerability entries; inspect it.
- Treat warnings as failures even where the build does not enforce it.
- Report commands you could not run, with their real errors.
