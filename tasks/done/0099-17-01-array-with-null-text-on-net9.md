---
type: bug
priority: medium
created: 2026-12-25
closed: 2026-12-25
breaking: true
---
# PostgreSQL: on .NET 9 and later `rows` misses a difference in an array of ranges with a NULL element

## Release note
**PostgreSQL: `rows` sees the fraction of a second in an array of `tsrange` or `tstzrange` with a NULL element, also on .NET 9 and later.** Before, on .NET 9 and later, two such arrays that differed only in the fraction of a second were equal, so a test could pass by mistake. On .NET 8 they were compared correctly.

To upgrade, run the tests. A test that fails now compared different values before: correct the expected value or the code. The message of a failed test also prints an array of ranges, points or `cidr` with a NULL element as it prints one without: `[{"X":1,"Y":2},null]`, not `["(1,2)",null]`.

## Problem
On .NET 9 and later the elements of an array with a NULL element have another text in `rows` than on .NET 8, and than in an array without NULL: the .NET text (`ToString()`) instead of the JSON. For `tsrange[]` and `tstzrange[]` that text has no fraction of a second, so two different values are equal and **the test passes by mistake**:

```sql
select array['[2026-01-01 10:00:00,2026-01-02)'::tsrange, null] as v;
select 'rows' as assert;
select array['[2026-01-01 10:00:00.5,2026-01-02)'::tsrange, null] as v;
```

Verified on 2026-12-25 with Npgsql 10.0.1 and PostgreSQL in Docker: this test passes on .NET 10.0.16 and fails on .NET 8.0.34, as it should. The same for `tstzrange`. Without the NULL element it fails on both.

2.0.0 has the same code, and the template creates projects on `net10.0`, so its users have the bug.

The text differs for `point`, `lseg`, `box`, `line`, `circle`, `int4range`, `int8range`, `numrange`, `daterange`, `tsrange`, `tstzrange` and `cidr` (verified on .NET 9 and .NET 10; `tstzrange` only by the test above, on .NET 10). A lost difference was seen only for `tsrange` and `tstzrange`; for the others the failure message prints another text:

| Element | .NET 8, and an array without NULL | .NET 9 and later, with NULL |
| --- | --- | --- |
| `point` | `[{"X":1,"Y":2},null]` | `["(1,2)",null]` |
| `tsrange` | `[{"LowerBound":"2026-01-01T10:00:00.5",...},null]` | `["[1/1/2026 10:00:00 AM,...]",null]` |

## Where
`src/DbLive/Deployers/Testing/RowValueText.cs`, `TextConverterFactory.HasNoProperties`. It finds the types without public properties, which are written by `ToString()`, with `JsonTypeInfo.Properties.Count == 0`. For `Nullable<T>` of a struct `System.Text.Json` gives the properties of `T` on .NET 8 and none on .NET 9 and later (verified: `NpgsqlPoint?` has 2 on 8.0.34, 0 on 9.0.23, 10.0.16 and 11.0.1). So `NpgsqlPoint?` looks like a type without properties. Only the elements of an array come as `T?`: `PostgreSqlDA.NullableArrayReaders` reads an array with NULL as `T?[]` (0096-169).

## Fix
`HasNoProperties` is false for a `Nullable<T>`: `System.Text.Json` then writes `null` itself and asks the factory about `T`.

`docs/llms-full.txt` §8.3 already says that the elements have the same text as in an array without NULL, so the docs do not change.

## Done when
- [x] Fixed
- [x] A test in `DbLive.PostgreSQL.Tests`: `tsrange[]` and `tstzrange[]` with a NULL element that differ in a fraction of a second fail `rows`
- [x] The tests of the fix ran on .NET 10: the test projects target `net8.0` until 0099-17, and there they pass without the fix too

## Notes
- Found while checking 0099-17: with the test projects on `net10.0`, `SqlTestResultSetTests.Nullable_array_readers_read_the_element_types_of_GetValue` fails (`Expected: "[{"X":1,"Y":2}]"`, `Actual: "["(1,2)"]"`). It is the only test that fails there, so this task goes before 0099-17 or with it.
- Breaking by `docs/versioning.md`: a test that passed only because of the bug fails after the fix. So it goes to 3.0.0.

## Result
- `RowValueText.TextConverterFactory.HasNoProperties` returns false for a `Nullable<T>`, so an element of an array with NULL has the text of the same element in an array without NULL, on every .NET version.
- Test: `SqlTestResultSetTests.Rows_test_compares_arrays_with_a_NULL_element` has two more SQL tests, `tsrange[]` and `tstzrange[]` that differ in a fraction of a second.
- Verified on 2026-12-25. The repository as it is, on .NET 8: all test projects of the solution pass, without the tests of the category `LocalOnly`, as in CI. In a copy with the test projects on `net10.0`: `DbLive.Tests` and `DbLive.PostgreSQL.Tests` pass on .NET 10.0.16 and 11.0.1; without the fix two tests fail on .NET 10, the new check and `Nullable_array_readers_read_the_element_types_of_GetValue`.
- CI runs the tests on .NET 8 until 0099-17, so until then it does not catch this bug.
