---
type: bug
priority: medium
created: 2026-12-29
closed: 2026-12-29
---
# Small fixes from the code review of 2026-12-29

## Release note
**SQL Server: a migration with `begin transaction` and no `commit` says so also when its rollback takes long.** DbLive rolls back a transaction that a script left open and fails with `The script left a transaction open: ...`. A rollback longer than `Command Timeout` of the connection string, 30 seconds by default, failed with `Execution Timeout Expired` instead, which reads like a timeout of the migration. Now the error names the open transaction, and says that SQL Server goes on with the rollback and keeps its locks until it ends. Nothing to change on upgrade.

## Problem
Wrong or missing advice in messages. No wrong result by itself, but who follows the advice of 1 or 3 gets one; 3 is why the priority is not low. All verified by running DbLive of the branch `more-test-frameworks`, 1, 2, 4 and 5 on SQL Server 2025.

### 1. A French or Italian login gets a line to paste that matches any constraint (SQL Server)
A test with `expect` and without `message` fails and gives the line to paste, with the name of the violated constraint. `MsSqlDA.GetTextToExpect` takes the first text in quotes, "in other languages too". The messages of these languages begin with an apostrophe:

```text
L'instruction INSERT est en conflit avec la contrainte CHECK "CK_A". ...
```

```sql
select 'error' as expect, 'instruction INSERT est en conflit avec la contrainte CHECK ' as message;
```

Pasted, the test passes for every violated check constraint, not only for `CK_A`. The same for a foreign key. The French message of a primary or unique key has the name in guillemets (`«PK_T»`), so the line has another part of the text and no name.

### 2. A message after a `ROLLBACK` hides what happened (SQL Server)
The code under test rolls back the transaction of the test and does not raise its error again. The test should fail with `The transaction of the test ended before the test did: ...`, which says what to do. When a `print`, a `raiserror` of severity 10 or a warning such as `Null value is eliminated by an aggregate` comes after it, the test fails with the raw error instead:

```text
Transaction count after EXECUTE indicates a mismatching number of BEGIN and COMMIT statements. Previous count = 1, current count = 0.
after
```

`SqlException.Errors` has the informational messages next to Msg 266, so `HasOnlyErrorsToSkip` finds an "error" that is not to skip. Only when the test returned no result set before.

### 3. `007.test.phones.breaking.sql`: the message does not offer the breaking script
The last part is a valid type, so the file is most likely the breaking script. The message offers a test, `007.phones-breaking.test.sql`, and "If the file is the migration, name it '007.test-phones-breaking.sql'". Who takes the second one deploys the script that drops something with the migrations, before the application is replaced. The right name, `007.test-phones.breaking.sql`, is not in the message. For the `Code` folder it is right already: `CodeFileNameParser` takes the first part into the name.

The same for `007.test.phones.migration.sql`, which gets `007.phones-migration.test.sql` and `007.test-phones-migration.sql`, and for `007.test.setup.breaking.sql`, which gets only `007.setup.test.sql`.

`007..undo..sql` gets `the name has an empty part: '007.migration.sql'`: an undo script under this name undoes its own version. `007.phones.undo.sql` fails with the right message.

### 4. A number that changes in the line to paste (SQL Server)
For `declare @t table ( Id int primary key )` the line to paste is `'PK__#B23C578__'`. The part after `#` is a number of the table variable, not a name, so the test can fail when the number changes. In two runs next to each other it was the same, in a run before them another one (`B5BA9DE`).

The same in the text of Msg 2628 for a temporary table: `... would be truncated in table 'tempdb.dbo.#t____...0000000000EE', column 'N'. ...`.

### 5. A long rollback hides that the script left a transaction open (SQL Server)
A migration runs `begin transaction`, changes many rows and has no `commit`. DbLive rolls it back and fails with `The script left a transaction open: ...`. The command with the rollback has the default timeout of SqlClient, 30 seconds, or `Command Timeout` of the connection string. A longer rollback fails with `Execution Timeout Expired. ...`, and nothing says that the `commit` is missing; the user may raise the timeout of the migration, which does not help.

Verified with 1.5 million rows and `Command Timeout=1`, with `TransactionWrapLevel` `None` and `Migration`. The rows were rolled back and the next deployment worked, so only the message is wrong. DbLive 2.0.0 has the same timeout (read in the code).

## Where
- 1: `src/DbLive.MSSQL/MsSqlDA.cs`, `GetTextToExpect` (line 1029), `QuotedNameRegex` (line 1052)
- 2: `src/DbLive.MSSQL/MsSqlDA.cs`, `HasOnlyErrorsToSkip` (line 1155)
- 3: `src/DbLive/Project/MigrationFileNameParser.cs`, `FindProblem` (line 136), `FindTestProblem`; the undo check before them. For comparison: `src/DbLive/Project/CodeFileNameParser.cs:94`
- 4: `src/DbLive.MSSQL/MsSqlDA.cs`, `GeneratedConstraintNameRegex` (line 1063), `GetTextToExpect`
- 5: `src/DbLive.MSSQL/MsSqlDA.cs`, `RollbackOpenTransactionSql` (line 440), which `TryReadStateAsync` runs without a `CommandTimeout`, and the rollback in `EndTransactionGuardAsync` (line 851)

## Fix
1. Take the name from the quotes that stand after the word `CHECK`, `FOREIGN KEY`, `REFERENCE`, `PRIMARY KEY` or `UNIQUE KEY`, and accept guillemets. When no name is found, give `code` instead of a text without a name.
2. Skip what has the severity 10 or less (`SqlError.Class`): it is a message, not an error.
3. When the last part is a valid type of a script and the first part is a test word, offer the name with the first part in it, as `CodeFileNameParser` does. Find an undo word among the parts that are not empty.
4. End the text before the number: `PK__#`, or give `code`. For a temporary table end the text before its name.
5. Read the state of the transaction first, and roll back in a command of its own, with the usual timeout. When the rollback does not end in time, fail with the message about the open transaction all the same, say that the rollback goes on, and do not give the session back to the pool. Decision of the maintainer, 2026-12-29, instead of "No timeout for the commands that roll back" (see Notes).

## Docs to update
1 to 4: none, the docs show the English messages. 5:
- `docs/llms/deployment.txt` §10: a long rollback
- `docs/deployment/migrations.md` ("No transaction left open")

## Done when
- [x] 1: the French and Italian messages of 547 and 2627 give the name of the constraint; unit test
- [x] 2: a test whose code rolls back and prints fails with the message about the ended transaction; integration test with `print`, `raiserror` of severity 10 and the `NULL` warning
- [x] 3: the message has `007.test-phones.breaking.sql`, the other two names get theirs, and `007..undo..sql` the advice for an undo script; unit tests
- [x] 4: the line to paste has no number of the table variable or the temporary table; unit test
- [x] 5: with `Command Timeout=1` and a rollback that takes longer the migration fails with the message about the open transaction, with `None` and `Migration`

## Notes
All of 2026-12-29, SQL Server in Linux containers.

- **1: the name is not found by the word before it, as `Fix` says.** Verified in `sys.messages` and with real errors:
  - The name comes before its type in Hungarian and in 2627 in Russian and Japanese: `Нарушено "PK_T" ограничения PRIMARY KEY.`
  - The type can have more words: `FOREIGN KEY SAME TABLE constraint "FK_Self"`.
  - Czech, Dutch, Finnish and Norwegian, and Swedish in 2627, have no quotes around the name. In 547 the first text in quotes was the column there: `'N' as message`.

  In every language the first sentence has the name. So the line has the name when it is in quotes, and the first sentence when it is not: `Příkaz INSERT způsobil konflikt s omezením CHECK s názvem CK_A`. `code` is not needed, and it would be worse: 547 is every `CHECK` and every `FOREIGN KEY`. Checked for all 22 languages of SQL Server 2017.
- 1: 515 (`NULL` into a column) can still give a line without the column in another language: in French the longest part around the name of the database is the one with the table. Not changed.
- 2: `SqlException.Errors` has the errors first and then the messages, so a message never was the error that a test is compared with.
- 3: `007.test.phones.migration.sql` gets `007.test-phones.sql`, without `.migration`, as `005.dbo.Users.migration.sql` does. The message for `007.test.phones.breaking.sql` still has `If the file is the migration, name it '007.test-phones-breaking.sql'` after the right name, as for every breaking script with a dot in its name: DbLive 2 took such a file for a migration, and it may be applied as one.
- 3: the short forms count as the type too, `007.test.phones.b.sql`. `007.test.breaking.sql` got only `007.test-breaking.sql`, a migration; it gets `007.breaking.sql` now, next to the advice for a test.
- 4: a temporary table keeps its name in the line, `... in table 'tempdb.dbo.#orders`: only the underscores and the number after it change.
- 5: 1.5 million rows roll back in about 3 seconds.
- **5: not taken, no timeout for the commands that roll back.** It was done first. The command that reads the state after every script had no timeout then either, so DbLive would wait without end for a server that stopped to answer. Verified with a paused container: with a timeout of 3 seconds an error after 8 seconds, without one still no answer after 15 seconds, when the check ended.
- 5: the timeout hid the cause because the state and the rollback were one command. As two commands the state comes at once (verified).
- 5: after a timeout of the rollback SqlClient 6.1.8 waits 5 more seconds for the server to confirm the cancel. Without an answer it closes the connection, and the pool gives another session next (verified, also in a `TransactionScope`). When the rollback ends in these 5 seconds, the connection stays open, and DbLive ends the session itself. A query of the table waited 10 seconds for the locks of the rollback.
- 5: not covered: a script that runs `EXECUTE AS` without `REVERT` in a long transaction. The error of the check of the user rolls back the transaction, in the command that reads the state, so a rollback longer than the timeout can still fail with `Execution Timeout Expired`. Not tried.
- 1 to 4 concern code that is not released yet (`expect`, the check of the names), so the release note has only 5.

## Result
- `MsSqlDA`: `ConstraintNameRegex` instead of `QuotedNameRegex`, `GeneratedConstraintNameRegex` also for a table variable, the new `TemporaryTableRegex`; `HasOnlyErrorsToSkip` skips what has the severity 10 or less; `TryRollbackLeftOpenAsync` rolls back after the state is read, for every kind of script.
- `MigrationFileNameParser`: a test word first and the type of a script last is a script; an undo word is looked for among the parts that are not empty.
- Tests: `MsSqlDATextToExpectTests`, `SqlTestExpectedErrorTests` (the lines are pasted and pass in another database, also in French, Italian and Czech), `ScriptLeavesTransactionOpenTests`, `ScriptFileNameTests`, `MigrationFileNameParserTests`. The new cases of every point fail without the change.
- A SQL test whose rollback takes longer than the timeout fails with `The test left a transaction open: ...` too, without the sentence about the rollback.
