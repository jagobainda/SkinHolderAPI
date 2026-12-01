# Code style

[.editorconfig](../.editorconfig) is authoritative and `dotnet format` enforces it
in CI. These are the parts agents tend to get wrong; for anything else, match the
surrounding code.

- UTF-8, CRLF, 4 spaces, trailing whitespace trimmed, final newline. Keep CRLF
  when creating files.
- File-scoped namespaces.
- Allman braces, including before `else`, `catch` and `finally`.
- `using` directives are not System-first and not group-separated. An unused
  `using` fails the build (`IDE0005` is an error).
- Use `var` everywhere, including built-in types.
- No `this.` qualification.
- Explicit accessibility modifiers always, including on interface members.
- Expression bodies for methods, constructors, properties and accessors when the
  body is a single expression.
- No braces around single-statement bodies (`csharp_prefer_braces = false`).
  Do not add them back.
- No comments of any kind ([general.md](general.md)).
- Nullable reference types and implicit usings are enabled; do not add `!` or
  `#pragma` to silence warnings.
