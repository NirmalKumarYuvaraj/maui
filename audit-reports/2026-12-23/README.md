# Correctness audit — 2026-12-23

- **Audited chunk:** 15: `src/Controls/src/BindingSourceGen` (day 357 % 18 = 15)
- **Upstream commit:** `0041e256c9f30d045a053a27ba9e5e145063dbe0` (dotnet/maui `main`, checked out as local branch `audit/2026-12-23`)
- **Test project:** `src/Controls/tests/BindingSourceGen.UnitTests`, run with the repo-local SDK `12.0.100-alpha.1.26523.103` (provisioned by `./build.sh -restore`; the global SDK 11.0.101 can't target net12.0)

## Confirmed findings

| # | File:Method | Bug class | Summary | Test | Duplicate? | Report |
|---|---|---|---|---|---|---|
| 1 | AccessExpressionBuilder.cs:`FormatIndexAccess` | Boundary input / type check | Positional `char`/`long`/`bool`/`double` constant indexer keys throw `NotSupportedException`, and CS8785 drops all generated bindings | `IntegrationTests.AuditIndexerWithNonIntOrStringConstantKey` (4/4 fail) | None found | [001](001-bindingsourcegen-indexer-constant-key-crash.md) |
| 2 | PathParser.cs:`CreateIndexAccess` (`EnumIndex.NotificationValue`) | Formatting / round-trip loss | Enum index notifications use the underlying number (`Item[0]`), not the member name (`Item[Child]`) that reflection bindings use, so updates are missed | `MethodCallTests.AuditEnumIndexerNotificationMatchesReflectionBinding` (fails: "initial" vs "updated") | None found | [002](002-bindingsourcegen-enum-indexer-notification.md) |
| 3 | EquatableArray.cs:`Equals(object)` | Equals contract | `Equals(this, array)` binds to static `object.Equals`, which recurses into a stack overflow | `EquatableArrayTests.AuditObjectEqualsComparesBoxedArrays` (host crash, exit 134) | None found | [003](003-bindingsourcegen-equatablearray-equals-object-recursion.md) |

## Discarded candidates

- `Cast.Equals` ignores `IsExplicit` (which changes the generated getter): any source edit also changes the interceptable-location checksum in `BindingInvocationDescription`, so no stale incremental output is observable.
- `MemberAccess`/`IndexAccess` `Equals(IPathPart)` is lax while the record `GetHashCode` is strict: documented as intentional in `PathPart.cs` for test matching.
- `BindablePropertyDefaultBindingMode.ToName` returns null for `BindingMode.Default` and for a missing `defaultBindingMode` argument: conservative "unknown" result, not a wrong mode. The enum value mapping (1–4) was verified against `BindingMode.cs`.
- `SlimStringFormat.TryCompile` (brace escaping, alignment, format-clause validation, literal escaping): reviewed; it already rejects unsafe inputs and falls back to `TypedBinding`. No failing input found.

## Local test changes (uncommitted)

- `src/Controls/tests/BindingSourceGen.UnitTests/IntegrationTests.cs`: `AuditIndexerWithNonIntOrStringConstantKey`
- `src/Controls/tests/BindingSourceGen.UnitTests/MethodCallTests.cs`: `AuditEnumIndexerNotificationMatchesReflectionBinding`
- `src/Controls/tests/BindingSourceGen.UnitTests/EquatableArrayTests.cs`: `AuditObjectEqualsComparesBoxedArrays` (crashes the test host; run it only in isolation)

_Prepared with AI assistance._
