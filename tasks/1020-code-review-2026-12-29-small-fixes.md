---
type: bug
priority: medium
created: 2026-12-29
---
# Small fixes from the code review of 2026-12-29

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
5. No timeout for the commands that roll back: a rollback cannot be stopped anyway.

## Docs to update
None expected: the docs show the English messages.

## Done when
- [ ] 1: the French and Italian messages of 547 and 2627 give the name of the constraint; unit test
- [ ] 2: a test whose code rolls back and prints fails with the message about the ended transaction; integration test with `print`, `raiserror` of severity 10 and the `NULL` warning
- [ ] 3: the message has `007.test-phones.breaking.sql`, the other two names get theirs, and `007..undo..sql` the advice for an undo script; unit tests
- [ ] 4: the line to paste has no number of the table variable or the temporary table; unit test
- [ ] 5: with `Command Timeout=1` and a rollback that takes longer the migration fails with the message about the open transaction, with `None` and `Migration`
