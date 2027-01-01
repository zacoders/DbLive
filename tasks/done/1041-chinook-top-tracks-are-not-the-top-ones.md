---
type: bug
priority: low
created: 2026-12-30
closed: 2026-12-31
---
# Demo Chinook: `get_top_tracks_by_genre` returns the first tracks, not the top ones

## Release note
None. Demo project only.

## Problem
Found while working on 1040.

The function sorts by `track_id` and then takes `limit p_limit`. So it returns the sold tracks of the genre with the lowest ids, whatever was sold. Verified on PostgreSQL 19 with the sample data, `get_top_tracks_by_genre(1, 3)`:

| | Tracks | Sold |
| --- | --- | --- |
| Today | 1, 2, 3 | 1, 2, 1 |
| The top ones | 2, 8, 9 | 2, 2, 2 |

With the default limit of 10 the result is wrong for 13 of the 24 genres.

The SQL test expects the wrong rows, so it passes. It is a demo, but it is an example of a function with its test, and here the test keeps the bug.

## Where
- `src/Demo/Demo.PostgreSQL.Chinook/Scripts/Code/get_top_tracks_by_genre.sql:28`
- `src/Demo/Demo.PostgreSQL.Chinook/Scripts/Code/get_top_tracks_by_genre.test.sql`

## Fix
```sql
order by sum(il.quantity) desc, t.track_id
```

`track_id` stays as the second column: no track was sold more than twice, so many are equal, and without it their order is not fixed.

The test calls the function with genre 8 and limit 3 instead of genre 1. In genre 1 the top 90 tracks were all sold twice, so the test would not show that a track sold once comes after them. Genre 8 has two tracks sold twice, and their ids are higher than those of others. Verified on PostgreSQL 19 with the fix:

| track_id | track_name | total_quantity | total_amount |
| --- | --- | --- | --- |
| 298 | A Cor Do Sol | 2 | 1.98 |
| 3048 | C'est La Vie | 2 | 1.98 |
| 285 | Soldado Da Paz | 1 | 0.99 |

- The assert stays `rows`: the function promises an order.
- The expected rows of the test keep that order. Today the test sorts them by `track_id`.

## Docs to update
None. No page shows the function.

## Done when
- [x] The function returns the most sold tracks first
- [x] The test expects the rows above, and fails with the old `order by`
- [x] The tests of `Demo.PostgreSQL.Chinook.Tests` pass

## Notes
- 1040 gives the test its new layout, and 1031 changes the `drop function` of the function file.
- 2026-12-31, verified on PostgreSQL 19: with the old `order by` the new test fails, the function returns 285, 286, 287. With the fix it passes.

## Result
- `get_top_tracks_by_genre` sorts by the sold quantity, the highest first, then by `track_id`.
- Its test asks for the top 3 of genre 8, Reggae, and expects two tracks sold twice before a track with a lower id sold once. The expected rows have the order of the function.
- Tests: all 11 of `Demo.PostgreSQL.Chinook.Tests` pass, without the `LocalOnly` one, which needs a local server.
