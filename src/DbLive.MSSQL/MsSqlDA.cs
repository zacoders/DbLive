using DbLive.Adapter;
using DbLive.Common;
using DbLive.Project;
using DbLive.Schema;
using System.Data;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace DbLive.MSSQL;

internal partial class MsSqlDA(IDbLiveDbConnection _cnn) : IDbLiveDA
{
	public DbProvider Provider => DbProvider.MsSql;

	public async Task<bool> IsTransactionUsableAsync()
	{
		// a transaction rolled back by the server does not fail the next commands of the scope: they run in autocommit mode.
		// Transaction.Current stays Active then, only the server knows.
		using var cnn = GetConnection();
		return await cnn.ExecuteScalarAsync<int>("select @@trancount").ConfigureAwait(false) > 0;
	}

	// in the deployment transaction no savepoint: an error that does not roll back the whole transaction leaves it usable, and after one
	// that does (XACT_ABORT ON, a failed conversion, a deadlock) there is no savepoint to return to.
	// Outside it the file runs in a transaction of its own: its GO batches would commit one by one, and a batch that fails would leave
	// the batches before it applied. A file with In-Memory OLTP DDL runs without one, as DbLive 1.5 ran every code file.
	public Task ExecuteCodeItemAsync(
		string sqlStatement,
		TranIsolationLevel isolationLevel,
		TimeSpan timeout
	) => ExecuteScriptAsync(
		sqlStatement,
		isolationLevel,
		timeout,
		ownTransaction: Transaction.Current is null && !RunsCodeItemWithoutTransaction(sqlStatement)
	);

	// SQL Server does not allow the DDL of natively compiled modules and of memory-optimized objects in a user transaction: Msg 12331
	// rolls back the whole transaction, so the file could never deploy. The words are matched in the whole text: one in a comment or a
	// string only takes the transaction away from the file. DDL in dynamic SQL, or a drop that names neither word, still fails.
	public bool RunsCodeItemWithoutTransaction(string sqlStatement) => InMemoryOltpDdlRegex().IsMatch(sqlStatement);

	// whole words: not is_memory_optimized and uses_native_compilation of the catalog views, not memory_optimized_data of a filegroup.
	[GeneratedRegex(@"\b(?:native_compilation|memory_optimized)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex InMemoryOltpDdlRegex();

	// the relative path is the clustered primary key of dblive.code, and of dblive.folder_items after folder_type, and a clustered
	// index key holds at most 900 bytes: two per character of nvarchar, one per character of folder_type (varchar, the name of
	// ProjectFolder, BeforeDeploy at the longest). A longer path fails with Msg 1946 after its file ran.
	private const int MaxClusteredKeyBytes = 900;

	public int? MaxCodePathLength => MaxClusteredKeyBytes / 2;

	public int? MaxFolderItemPathLength => (MaxClusteredKeyBytes - Enum.GetNames<ProjectFolder>().Max(name => name.Length)) / 2;

	public void CheckConnectionString()
	{
		SqlConnectionStringBuilder builder = new(_cnn.ConnectionString);

		if (!builder.Pooling) throw ConnectionStringNotSupported.Pooling();
		if (!builder.Enlist) throw ConnectionStringNotSupported.Enlist();
		if (builder.MultipleActiveResultSets) throw ConnectionStringNotSupported.MultipleActiveResultSets();
	}

	private SqlConnection GetConnection() => new(_cnn.ConnectionString);

	// nothing to update: SqlClient keeps no types of the database, it takes the types of a result set from the server with each
	// result set (an alias type comes as its base type).
	public Task OnDeployedAsync() => Task.CompletedTask;

	// nothing to close: each call opens a connection and closes it, and the pool of SqlClient keeps the session of the transaction for the
	// next one.
	public void OnTransactionEnded(Transaction transaction) { }

	/// <summary>
	/// The parameters of a query from the properties of <paramref name="values"/>, a <see cref="DateTime"/> as <c>datetime2</c>: Dapper
	/// sends it as <c>datetime</c>, rounded to 1/300 of a second, and the dates of the dblive tables are <c>datetime2(7)</c>. Every query
	/// with a <see cref="DateTime"/> parameter takes its parameters from here.
	/// Not <c>SqlMapper.AddTypeMap</c>: the settings of Dapper are global for the process, also for PostgreSQL and for the queries of the
	/// application.
	/// </summary>
	private static DynamicParameters Parameters(object values)
	{
		DynamicParameters parameters = new();
		foreach (PropertyInfo property in values.GetType().GetProperties())
		{
			Type type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
			parameters.Add(property.Name, property.GetValue(values), type == typeof(DateTime) ? DbType.DateTime2 : null);
		}
		return parameters;
	}

	public async Task<IReadOnlyCollection<MigrationItemDto>> GetMigrationsAsync()
	{
		const string query = @"
			select version
				 , name
				 , item_type as ItemType
				 , relative_path as RelativePath
				 , status
				 , content_hash as ContentHash
				 , created_utc as CreatedUtc
				 , applied_utc as AppliedUtc
				 , execution_time_ms as ExecutionTimeMs
			from dblive.migration
		";

		using var cnn = GetConnection();
		return (await cnn.QueryAsync<MigrationItemRow>(query).ConfigureAwait(false)).Select(r => r.ToDto()).ToList();
	}

	public async Task<bool> DbLiveInstalledAsync()
	{
		const string query = @"
			select iif(object_id('dblive.version', 'U') is null, 0, 1)
		";

		using var cnn = GetConnection();
		return await cnn.ExecuteScalarAsync<bool>(query).ConfigureAwait(false);
	}

	public async Task<IReadOnlyCollection<long>> GetAppliedMigrationVersionsAsync()
	{
		const string query = @"
			select version
			from dblive.migration
			where item_type = 'migration'
			  and status = 'applied'
		";
		using var cnn = GetConnection();
		return (await cnn.QueryAsync<long>(query).ConfigureAwait(false)).ToList();
	}

	public async Task<long> GetSelfMigrationVersionAsync()
	{
		const string query = @"
			select version
			from dblive.version
		";
		using var cnn = GetConnection();
		return await cnn.ExecuteScalarAsync<long?>(query).ConfigureAwait(false) ?? 0;
	}

	public async Task SetSelfMigrationVersionAsync(long version, DateTime migrationDateTime)
	{
		const string query = @"
			update dblive.version
			set version = @version
			  , applied_utc = @applied_utc;
		";
		using var cnn = GetConnection();
		_ = await cnn.ExecuteAsync(query, Parameters(new { version, applied_utc = migrationDateTime })).ConfigureAwait(false);
	}

	// the column comes with self-migration 12: a database deployed before it has none, and a batch that names
	// a missing column does not compile. Without the column the batch returns no result set, and the value is null.
	public async Task<Version?> GetMinDbLiveLibVersionAsync()
	{
		const string query = @"
			if col_length('dblive.version', 'min_dblive_lib_version') is not null
				exec sys.sp_executesql N'select min_dblive_lib_version from dblive.version';
		";
		using var cnn = GetConnection();
		string? version = await cnn.ExecuteScalarAsync<string?>(query).ConfigureAwait(false);
		return version is null ? null : Version.Parse(version);
	}

	public async Task SetMinDbLiveLibVersionAsync(Version version)
	{
		const string query = @"
			update dblive.version
			set min_dblive_lib_version = @min_dblive_lib_version;
		";
		using var cnn = GetConnection();
		_ = await cnn.ExecuteAsync(query, new { min_dblive_lib_version = version.ToString() }).ConfigureAwait(false);
	}

	// the column comes with self-migration 6, and the ProjectId is checked before the self-deployment: a database deployed
	// before it has none. Without the column the batch returns no result set, and the value is null.
	public async Task<string?> GetProjectIdAsync()
	{
		const string query = @"
			if col_length('dblive.version', 'project_id') is not null
				exec sys.sp_executesql N'select project_id from dblive.version';
		";
		using var cnn = GetConnection();
		return await cnn.ExecuteScalarAsync<string?>(query).ConfigureAwait(false);
	}

	public async Task SetProjectIdAsync(string projectId)
	{
		const string query = @"
			update dblive.version
			set project_id = @project_id;
		";
		using var cnn = GetConnection();
		_ = await cnn.ExecuteAsync(query, new { project_id = ProjectIdTools.Normalize(projectId) }).ConfigureAwait(false);
	}

	public Task ExecuteNonQueryAsync(
		string sqlStatement,
		TranIsolationLevel isolationLevel,
		TimeSpan timeout
	) => ExecuteScriptAsync(sqlStatement, isolationLevel, timeout, ownTransaction: false);

	public Task ExecuteTestSetupAsync(
		string sqlStatement,
		TranIsolationLevel isolationLevel,
		TimeSpan timeout
	) => ExecuteScriptAsync(sqlStatement, isolationLevel, timeout, ownTransaction: false, isTestSetup: true);

	private async Task ExecuteScriptAsync(
		string sqlStatement,
		TranIsolationLevel isolationLevel,
		TimeSpan timeout,
		bool ownTransaction,
		bool isTestSetup = false
	)
	{
		try
		{
			// before the connection: a syntax error of a GO line fails the file before any batch runs, as it did when SMO ran the file.
			IReadOnlyList<ScriptBatch> batches = SplitIntoBatches(sqlStatement);

			using SqlConnection sqlConnection = GetConnection();
			await sqlConnection.OpenAsync().ConfigureAwait(false);
			await SetScriptIsolationLevelAsync(sqlConnection, isolationLevel).ConfigureAwait(false);
			if (ownTransaction)
			{
				await ExecuteInOwnTransactionAsync(sqlConnection, batches, timeout).ConfigureAwait(false);
			}
			else if (Transaction.Current is not null)
			{
				await ExecuteGuardedAsync(
					sqlConnection,
					() => ExecuteBatchesAsync(sqlConnection, batches, timeout, isTestSetup),
					isTestSetup
				).ConfigureAwait(false);
			}
			else
			{
				await ExecuteWithoutTransactionAsync(sqlConnection, batches, timeout, isTestSetup).ConfigureAwait(false);
			}
		}
		catch (Exception e) when (e is not DbLiveSqlException)
		{
			// not an error of a batch: begin or commit of the transaction of the file, the isolation level, the connection.
			// It has no line of the file.
			SqlException? sqlException = e.Get<SqlException>();
			throw new DbLiveSqlException(sqlException?.Message ?? e.Message, GetSqlServerError(sqlException), e);
		}
	}

	/// <summary>
	/// A <c>GO</c> batch of a script: its text, and the line of the file where it starts, from 1.
	/// </summary>
	internal sealed record ScriptBatch(string Text, int StartLine);

	/// <summary>
	/// The <c>GO</c> batches of a script, split by SMO in its capture mode: it splits the script as its <c>ExecuteNonQuery</c> does,
	/// runs nothing and needs no connection. <c>GO</c> alone on its line, in any case, with an optional count and <c>-- comment</c>;
	/// not inside comments, strings and brackets. The batch before <c>GO &lt;count&gt;</c> is in the list count times; <c>GO</c> on the
	/// first line and two <c>GO</c> in a row give an empty batch. A comment without its end and a <c>GO</c> line with anything else
	/// throw <c>BatchParserException</c>. The text of a batch is the piece of the file up to the line end before its <c>GO</c> line.
	/// <para>
	/// SMO gives the texts, not the lines where they start: the next batch starts after the line ends of the text and the <c>GO</c>
	/// line. The count of <c>GO &lt;count&gt;</c> is not read, it is rare: each repetition counts as a batch of its own, and the
	/// batches after it get lines further down than they are.
	/// </para>
	/// </summary>
	internal static IReadOnlyList<ScriptBatch> SplitIntoBatches(string script)
	{
		ServerConnection splitter = new() { SqlExecutionModes = SqlExecutionModes.CaptureSql };
		_ = splitter.ExecuteNonQuery(script);

		List<ScriptBatch> batches = [];
		int startLine = 1;

		foreach (string text in splitter.CapturedSql.Text.Cast<string>())
		{
			batches.Add(new ScriptBatch(text, startLine));
			startLine += CountLineEnds(text) + 1;
		}

		return batches;
	}

	// LF, CRLF and CR alone: SMO ends a line at CR alone too, as editors do.
	private static int CountLineEnds(string text)
	{
		int count = 0;

		for (int i = 0; i < text.Length; i++)
		{
			if (text[i] == '\n' || (text[i] == '\r' && (i + 1 == text.Length || text[i + 1] != '\n')))
			{
				count++;
			}
		}

		return count;
	}

	// each batch is a command of its own, and gets the time left of the file as its command timeout: the timeout is the timeout of the
	// file, not of each batch.
	// An error of a batch names the line of the file where the batch starts: SQL Server counts the line of an error from the start of
	// its batch, or of the procedure or the dynamic SQL where it is, and does not say which batch failed.
	// The result sets of setup.test.sql are ignored, also an assert: it is not deployed.
	private static async Task ExecuteBatchesAsync(
		SqlConnection sqlConnection,
		IReadOnlyList<ScriptBatch> batches,
		TimeSpan timeout,
		bool isTestSetup = false
	)
	{
		ScriptTimeout scriptTimeout = ScriptTimeout.Start(timeout);

		foreach (ScriptBatch batch in batches)
		{
			// SqlCommand fails on an empty text, and SMO did not run one either; a batch of white space does nothing.
			if (string.IsNullOrWhiteSpace(batch.Text))
			{
				continue;
			}

			using SqlCommand cmd = sqlConnection.CreateCommand();
			cmd.CommandText = batch.Text;
			cmd.CommandTimeout = scriptTimeout.GetCommandTimeoutSeconds();

			try
			{
				if (!isTestSetup && SqlTestColumn.CanBeIn(batch.Text))
				{
					await ExecuteUnlessTestAsync(cmd, scriptTimeout).ConfigureAwait(false);
				}
				else
				{
					_ = await cmd.ExecuteNonQueryAsync().ConfigureAwait(false);
				}
			}
			catch (SqlException e) when (IsCommandTimeout(e))
			{
				throw scriptTimeout.Expired(e);
			}
			catch (SqlException e)
			{
				throw new DbLiveSqlException(e.Message, GetSqlServerError(e, batch.StartLine), e)
				{
					CaughtUncommittableError = IsCaughtUncommittableError(e)
				};
			}
		}
	}

	/// <summary>
	/// Runs a batch and fails when it returns the result set of a SQL test. The batch runs to its end first, as with
	/// <c>ExecuteNonQueryAsync</c>: the server does not wait for the reader.
	/// <para>
	/// Not for every batch: a reader is not the same as <c>ExecuteNonQueryAsync</c> (verified with Microsoft.Data.SqlClient 6.1.8, 1002).
	/// It throws at the first error after a result set, without the errors after it. And its command timeout starts again on every result
	/// set, so the token limits the batch to the time of the script.
	/// </para>
	/// </summary>
	/// <exception cref="DbLiveTestDeployedException">The batch returned the result set of a test, with or without an error after it.</exception>
	/// <exception cref="ExecutionTimeoutException">The time of the script ran out.</exception>
	private static async Task ExecuteUnlessTestAsync(SqlCommand cmd, ScriptTimeout scriptTimeout)
	{
		using CancellationTokenSource cancellation = scriptTimeout.CreateCancellation();
		string? testColumn = null;

		try
		{
			using SqlDataReader reader = await cmd.ExecuteReaderAsync(cancellation.Token).ConfigureAwait(false);

			do
			{
				if (reader.FieldCount > 0 && SqlTestColumn.IsName(reader.GetName(0)))
				{
					testColumn ??= reader.GetName(0);
				}
			}
			while (await reader.NextResultAsync(cancellation.Token).ConfigureAwait(false));
		}
		// SqlClient throws a SqlException or an OperationCanceledException, depending on where the cancel finds it.
		catch (Exception e) when (cancellation.IsCancellationRequested)
		{
			throw scriptTimeout.Expired(e);
		}
		catch (SqlException e) when (testColumn is not null && !IsCommandTimeout(e))
		{
			throw new DbLiveTestDeployedException(testColumn, e);
		}

		if (testColumn is not null)
		{
			throw new DbLiveTestDeployedException(testColumn);
		}
	}

	// "Execution Timeout Expired". A connection timeout has the same number, so only the commands of a script are checked for it.
	private const int TimeoutExpiredError = -2;

	private static bool IsCommandTimeout(SqlException e) => e.Errors.Cast<SqlError>().Any(err => err.Number == TimeoutExpiredError);

	// a transaction of T-SQL on the connection, not a TransactionScope: it has no timeout of its own, and the isolation level set on the
	// connection applies to it. Under MARS it would end with its first batch (Msg 3997): CheckConnectionString rejects MARS.
	private static async Task ExecuteInOwnTransactionAsync(SqlConnection sqlConnection, IReadOnlyList<ScriptBatch> batches, TimeSpan timeout)
	{
		_ = await sqlConnection.ExecuteAsync("begin transaction;").ConfigureAwait(false);
		try
		{
			await ExecuteGuardedAsync(sqlConnection, () => ExecuteBatchesAsync(sqlConnection, batches, timeout)).ConfigureAwait(false);
			_ = await sqlConnection.ExecuteAsync("commit transaction;").ConfigureAwait(false);
		}
		catch
		{
			await TryRollbackAsync(sqlConnection).ConfigureAwait(false);
			throw;
		}
	}

	internal const string TransactionEndedExample = "for example 'if @@trancount > 0 rollback' in a CATCH block that does not rethrow the error";

	internal const string LeftOpenCause = "it ran BEGIN TRANSACTION without COMMIT, by itself or in a procedure it called";

	internal const string LeftOpenInTransaction = "DbLive rolled back the transaction that it runs the script in: nothing of the script stays.";

	internal const string LeftOpenWithoutTransaction =
		"DbLive rolled it back: what the script ran after BEGIN TRANSACTION is gone, what it ran before stays.";

	internal const string ShowPlanWithoutTransaction = "What the script committed before it stays: it ran without a transaction of DbLive.";

	internal const string UserNotRevertedWithoutTransaction = "What the script did stays: it ran without a transaction of DbLive.";

	internal const string RollbackGoesOn =
		"The rollback took longer than the command timeout, and DbLive did not wait for its end: "
		+ "SQL Server goes on with it, and what the script locked stays locked until then.";

	// the state after a script without a transaction of DbLive. Opens no transaction when the script turned IMPLICIT_TRANSACTIONS on: a
	// select without a table does not.
	private const string ReadTransactionStateSql = "select current_transaction_id() as Id, @@trancount as TranCount;";

	/// <summary>
	/// Rolls back a transaction that the script left open. It would go back to the pool with the connection: SQL Server rolls it back when
	/// the session is reused (<c>sp_reset_connection</c>), and until then it keeps its locks.
	/// <para>
	/// A command of its own, after the read of the state, and it does not throw: the rollback of a long script can take longer than the
	/// command timeout, and what the script did wrong is known already. In one command with the read a timeout hid it (verified, 1020). Not
	/// without a timeout either: DbLive would wait for a server that does not answer without end.
	/// </para>
	/// </summary>
	/// <returns>False when the rollback failed, most likely by the command timeout. SQL Server ends it all the same.</returns>
	private static async Task<bool> TryRollbackLeftOpenAsync(SqlConnection sqlConnection)
	{
		// closed: the session is gone, and its transaction with it (RevertUserAsync). Dapper would open the connection again.
		if (sqlConnection.State != ConnectionState.Open) return true;

		try
		{
			_ = await sqlConnection.ExecuteAsync("if @@trancount > 0 rollback transaction;").ConfigureAwait(false);
			return true;
		}
		catch (Exception)
		{
			// SqlClient closes the connection when the server does not confirm the cancel in 5 seconds. Otherwise it stays open, and the
			// session must not go back to the pool: its transaction may be open.
			if (sqlConnection.State == ConnectionState.Open)
			{
				await EndSessionAsync(sqlConnection).ConfigureAwait(false);
			}
			return false;
		}
	}

	private static DbLiveTransactionLeftOpenException LeftOpen(string rolledBack, bool rollbackEnded, DbLiveSqlException? scriptError = null) =>
		new(LeftOpenCause, rollbackEnded ? rolledBack : $"{rolledBack} {RollbackGoesOn}", scriptError);

	/// <summary>
	/// Runs a script without a transaction of DbLive, and fails when the script left a transaction of its own open: <c>BEGIN TRANSACTION</c>
	/// without <c>COMMIT</c>, or <c>IMPLICIT_TRANSACTIONS ON</c>. The transaction is rolled back, also after an error of the script, which
	/// is the error to throw then: what the script ran before it began the transaction stays, committed in autocommit mode.
	/// </summary>
	/// <exception cref="DbLiveTransactionLeftOpenException">The script left a transaction open.</exception>
	/// <exception cref="DbLiveShowPlanLeftOnException">The script left SHOWPLAN on.</exception>
	/// <exception cref="DbLiveUserNotRevertedException">The script did not go back from EXECUTE AS.</exception>
	private static async Task ExecuteWithoutTransactionAsync(
		SqlConnection sqlConnection,
		IReadOnlyList<ScriptBatch> batches,
		TimeSpan timeout,
		bool isTestSetup
	)
	{
		try
		{
			await ExecuteBatchesAsync(sqlConnection, batches, timeout, isTestSetup).ConfigureAwait(false);
		}
		catch
		{
			await TryRollbackAsync(sqlConnection).ConfigureAwait(false);
			throw;
		}

		(TransactionGuardState end, bool showPlanLeftOn) = await ReadStateAfterScriptAsync(
			sqlConnection,
			ReadTransactionStateSql,
			afterError: false
		).ConfigureAwait(false);
		bool rollbackEnded = end.TranCount == 0 || await TryRollbackLeftOpenAsync(sqlConnection).ConfigureAwait(false);

		// first: SQL Server did not run a COMMIT after SHOWPLAN, so it is the cause of the open transaction too.
		if (showPlanLeftOn)
		{
			throw new DbLiveShowPlanLeftOnException(ShowPlanWithoutTransaction);
		}

		if (end.TranCount > 0)
		{
			throw LeftOpen(LeftOpenWithoutTransaction, rollbackEnded);
		}

		if (end.UserNotReverted)
		{
			throw new DbLiveUserNotRevertedException(UserNotRevertedWithoutTransaction);
		}
	}

	// the last statement of DbLive after a script that did not fail: an error when the script ran EXECUTE AS and did not go back. SQL Server
	// has no function for it: after 'execute as login = 'sa'' of sa itself all names and tokens are the same, and the session is killed all
	// the same. REVERT with a cookie that no EXECUTE AS gave does nothing for the user of the connection, and fails for another one
	// (verified on 2017, 2025 and Azure SQL, 1011). The error rolls back the transaction, so nothing may come after it, and the script
	// fails. In the same command as the read of the state: a command of its own costs one more trip to the server.
	// The cookie is as long as a real one, 50 bytes. Do not shorten it: after EXECUTE AS ... WITH COOKIE INTO the cookie 0x00, of one byte,
	// crashes the whole server, SQL Server 2022 and 2025, after some 15 to 200 times. This one did not in thousands (verified, 1018).
	private const string CheckUserSql =
		" declare @dblive_cookie varbinary(8000) = cast(0x00 as binary(50)); revert with cookie = @dblive_cookie;";

	// goes back to the user of the connection. EXECUTE AS can be nested, up to 32 levels, and REVERT goes back one of them; without one it
	// does nothing. After an error of the script it comes instead of the check: the error may have skipped the REVERT of the script, and the
	// transaction must stay as it is, a code file is retried in it.
	private const string RevertUserSql =
		" declare @dblive_level int = 0; while @dblive_level < 32 begin revert; set @dblive_level += 1; end;";

	// Msg 15591: REVERT WITH COOKIE after an EXECUTE AS without a cookie. Msg 15589: after EXECUTE AS ... WITH COOKIE INTO, which gave
	// another one. Msg 15199: the script ran USE after EXECUTE AS, and REVERT works only in the database of the EXECUTE AS. Msg 15196:
	// EXECUTE AS ... WITH NO REVERT.
	private static bool IsUserNotRevertedError(SqlException e) =>
		e.Errors.Cast<SqlError>().Any(err => err.Number is 15591 or 15589 or 15199 or 15196);

	// "The server principal "S-1-9-3-..." is not able to access the database "..." under the current security context."
	private const int NoAccessToDatabaseError = 916;

	// the script left a user that does not exist any more: it created the user in the transaction that it rolled back. Every statement that
	// checks the user fails, REVERT does not, and after it the session is as good as before the script (verified on 2017 and 2025, 1018).
	private static bool IsUserGoneError(SqlException e) =>
		e.Errors.Cast<SqlError>().Any(err => err.Number == NoAccessToDatabaseError);

	/// <summary>
	/// Makes the session fit for the next script after one that did not go back from <c>EXECUTE AS</c>. When <c>REVERT</c> cannot do it,
	/// this ends the session, its transaction with it, and the connection is closed: do not run anything on it then.
	/// </summary>
	private static async Task RevertUserAsync(SqlConnection sqlConnection)
	{
		try
		{
			_ = await sqlConnection.ExecuteAsync(RevertUserSql).ConfigureAwait(false);
		}
		catch (SqlException)
		{
			await EndSessionAsync(sqlConnection).ConfigureAwait(false);
		}
	}

	/// <summary>
	/// Ends a session that is under another user for good, or whose state after a script cannot be read, so that the pool does not give it
	/// to the next script. The reset that SqlClient asks for when it takes a session from the pool makes SQL Server kill a session under
	/// another user (Msg 596, on Azure SQL another error), so it runs here: the connection breaks, and SqlClient does not put it back.
	/// Nothing can go back to the user later: the reset comes before the first statement of the next script (1018).
	/// <para>
	/// Not <c>SqlConnection.ClearPool</c>: it also drops the sessions that the transactions of other tests keep in the pool, and a test that
	/// runs in parallel then fails with <c>Implicit distributed transactions have not been enabled</c>, on Azure SQL it goes on in a slower
	/// distributed transaction (1017). Microsoft does not document a call of <c>sp_reset_connection</c>, so the pool is cleared after all
	/// when the connection is still open after it.
	/// </para>
	/// </summary>
	private static async Task EndSessionAsync(SqlConnection sqlConnection)
	{
		try
		{
			// as a stored procedure: in the text of a batch SQL Server does not find it.
			using SqlCommand reset = new("sp_reset_connection", sqlConnection) { CommandType = CommandType.StoredProcedure };
			_ = await reset.ExecuteNonQueryAsync().ConfigureAwait(false);
		}
		catch (Exception)
		{
			// the error that breaks the connection.
		}

		if (sqlConnection.State == ConnectionState.Open)
		{
			SqlConnection.ClearPool(sqlConnection);
		}
	}

	// SHOWPLAN first: with it on SQL Server does not run the other SET statements. SET SHOWPLAN must be the only statement of its batch.
	private static readonly string[] RunStatementsAgainSql =
	[
		"set showplan_xml off;",
		"set showplan_all off;",
		"set showplan_text off;",
		"set noexec off; set parseonly off; set fmtonly off;"
	];

	private static async Task RunStatementsAgainAsync(SqlConnection sqlConnection)
	{
		foreach (string statement in RunStatementsAgainSql)
		{
			_ = await sqlConnection.ExecuteAsync(statement).ConfigureAwait(false);
		}
	}

	/// <summary>
	/// Runs the first statements of DbLive after a script, which read the state of the transaction. A script can leave a setting on with
	/// which SQL Server does not run statements, and raises no error: <c>NOEXEC</c>, <c>PARSEONLY</c> and <c>FMTONLY</c> give no row,
	/// <c>SHOWPLAN_*</c> gives a query plan instead of it. Then this turns the settings off and runs the SQL again: nothing of it ran
	/// before, a rollback in it neither (verified, 0099-22). The statements after it run too, so every statement of DbLive after a script
	/// comes after this one. An answer with the row costs nothing more.
	/// <para>
	/// It also goes back to the user of the connection when the script did not (<c>EXECUTE AS</c> without <c>REVERT</c>): SQL Server kills
	/// the session of another user when the pool gives it to the next script, which fails with <c>Cannot continue the execution because the
	/// session is in the kill state.</c> When the state cannot be read at all, this ends the session: nobody knows what the script left.
	/// </para>
	/// <para>
	/// <c>NOEXEC</c> is a known way to skip the rest of a script (<c>if &lt;condition&gt; set noexec on</c>), so the script goes on as if
	/// it had turned it off. PARSEONLY and FMTONLY give the same answer.
	/// </para>
	/// </summary>
	/// <param name="sqlConnection">The connection that the script ran on.</param>
	/// <param name="sql">Its first result set is the row of <see cref="TransactionGuardState"/>. Without parameters: with them SqlClient
	/// runs it through sp_executesql.</param>
	/// <param name="afterError">The script failed. Then the user that it left is no error of its own.</param>
	/// <returns>The row, and whether the script left <c>SHOWPLAN_*</c> on, which is the error of the script.</returns>
	private static async Task<(TransactionGuardState State, bool ShowPlanLeftOn)> ReadStateAfterScriptAsync(
		SqlConnection sqlConnection,
		string sql,
		bool afterError
	)
	{
		sql += afterError ? RevertUserSql : CheckUserSql;

		try
		{
			(TransactionGuardState? state, bool isPlan) = await TryReadStateAsync(sqlConnection, sql, afterError).ConfigureAwait(false);

			if (state is null)
			{
				await RunStatementsAgainAsync(sqlConnection).ConfigureAwait(false);
				(state, _) = await TryReadStateAsync(sqlConnection, sql, afterError).ConfigureAwait(false);
			}

			if (state is null)
			{
				throw new InvalidOperationException("SQL Server does not run the statements of DbLive after the script.");
			}

			// closed: the session is gone already. Dapper would open the connection again.
			if (state.UserNotReverted && sqlConnection.State == ConnectionState.Open)
			{
				await RevertUserAsync(sqlConnection).ConfigureAwait(false);
			}

			return (state, isPlan);
		}
		catch (Exception) when (sqlConnection.State == ConnectionState.Open)
		{
			await EndSessionAsync(sqlConnection).ConfigureAwait(false);
			throw;
		}
	}

	/// <summary>
	/// Reads the state, also when the user that the script left is gone (<see cref="IsUserGoneError"/>): then nothing of the SQL ran, so
	/// this goes back to the user of the connection and runs it again. Null as in <see cref="ReadStateAsync"/>.
	/// </summary>
	private static async Task<(TransactionGuardState? State, bool IsPlan)> TryReadStateAsync(
		SqlConnection sqlConnection,
		string sql,
		bool afterError
	)
	{
		try
		{
			return await ReadStateAsync(sqlConnection, sql).ConfigureAwait(false);
		}
		catch (SqlException e) when (IsUserGoneError(e))
		{
			// SQL Server checks the user also when the script left NOEXEC on, but does not run the REVERT then.
			await RunStatementsAgainAsync(sqlConnection).ConfigureAwait(false);
			await RevertUserAsync(sqlConnection).ConfigureAwait(false);
		}

		// REVERT could not go back (WITH NO REVERT), and the session is gone. So is the transaction of the script: the user was created in it,
		// and exists no more. No transaction has the ID 0.
		if (sqlConnection.State != ConnectionState.Open)
		{
			return (new TransactionGuardState(Id: 0, TranCount: 0) { UserNotReverted = true }, false);
		}

		// fails again when it is the user of the connection that lost its access: the error is right then.
		(TransactionGuardState? state, bool isPlan) = await ReadStateAsync(sqlConnection, sql).ConfigureAwait(false);
		return (state is null ? null : state with { UserNotReverted = !afterError }, isPlan);
	}

	// null when SQL Server did not run the SQL. A plan comes as a result set with columns of its own.
	private static async Task<(TransactionGuardState? State, bool IsPlan)> ReadStateAsync(SqlConnection sqlConnection, string sql)
	{
		using SqlCommand cmd = sqlConnection.CreateCommand();
		cmd.CommandText = sql;
		using SqlDataReader reader = await cmd.ExecuteReaderAsync().ConfigureAwait(false);

		if (!await reader.ReadAsync().ConfigureAwait(false))
		{
			return (null, false);
		}

		if (reader.GetName(0) != nameof(TransactionGuardState.Id))
		{
			return (null, true);
		}

		TransactionGuardState state = new(reader.GetInt64(0), reader.GetInt32(1))
		{
			// only EndTestGuardSql reads it.
			MarkerExists = reader.FieldCount > 2 && reader.GetInt32(2) == 1
		};

		// an error of the statements after the select comes when they are read.
		try
		{
			while (await reader.NextResultAsync().ConfigureAwait(false)) { }
		}
		catch (SqlException e) when (IsUserNotRevertedError(e))
		{
			return (state with { UserNotReverted = true }, false);
		}

		return (state, false);
	}

	// the ID and the count of open transactions before the script, then IMPLICIT_TRANSACTIONS: with the setting on, the read itself
	// would open a transaction when the one of DbLive is gone already, and the script would run in it unnoticed.
	private const string StartTransactionGuardSql = "select current_transaction_id() as Id, @@trancount as TranCount; set implicit_transactions on;";

	// the same after the script. Neither statement opens a transaction when the one of DbLive is gone: a select without a table does not.
	private const string EndTransactionGuardSql = "select current_transaction_id() as Id, @@trancount as TranCount; set implicit_transactions off;";

	// a table that tells a commit from a rollback after an error of a test: SQL Server has no function for it, and the ID of the
	// transaction differs after both. Created in the transaction of the test, so a rollback removes it and a commit keeps it. It is in
	// tempdb, needs no permission and belongs to the session: each test has one of its own, and the reset of the session drops the one
	// of setup.test.sql before the test, and a table that a commit kept. In the same command as the read of the ID: about 0.6 ms for a
	// script, 1.4 ms as a command of its own (measured).
	private const string CreateCommitMarkerSql = "create table #dblive_transaction ( Id int );";

	// a SQL test runs without IMPLICIT_TRANSACTIONS: the code under test can roll back the transaction of DbLive, which a test with 'expect'
	// passes, and with the setting on every statement after that would open a transaction that the application does not have. A COMMIT
	// without a transaction would not fail then, and the test would hide the bug (1009).
	private const string StartTestGuardSql = CreateCommitMarkerSql + "select current_transaction_id() as Id, @@trancount as TranCount;";

	// after a test, and after an error of setup.test.sql.
	// The setting is off for the session of the pool: setup.test.sql runs with it on, and a test can turn it on.
	private const string EndTestGuardSql = """
		select current_transaction_id() as Id, @@trancount as TranCount, iif(object_id('tempdb..#dblive_transaction') is null, 0, 1) as MarkerExists;
		set implicit_transactions off;
		""";

	private sealed record TransactionGuardState(long Id, int TranCount)
	{
		/// <summary>Whether the table of <see cref="CreateCommitMarkerSql"/> is there. Read only after a test.</summary>
		public bool MarkerExists { get; init; }

		/// <summary>
		/// The script did not go back from <c>EXECUTE AS</c>. After an error of the script only when <c>REVERT</c> could not do it.
		/// </summary>
		public bool UserNotReverted { get; init; }
	}

	private enum TransactionGuardResult
	{
		Kept,
		Ended,
		LeftOpen
	}

	/// <param name="Result">What the script did with the transaction of DbLive.</param>
	/// <param name="Committed">The script ended the transaction with a commit. Known only after a test (<see cref="EndTestGuardSql"/>).</param>
	/// <param name="ShowPlanLeftOn">The script left SHOWPLAN on.</param>
	/// <param name="UserNotReverted">The script did not go back from EXECUTE AS.</param>
	/// <param name="RollbackEnded">False when DbLive did not wait for the end of the rollback (<see cref="TryRollbackLeftOpenAsync"/>).</param>
	private sealed record TransactionGuardEnd(
		TransactionGuardResult Result,
		bool Committed,
		bool ShowPlanLeftOn,
		bool UserNotReverted,
		bool RollbackEnded
	);

	/// <summary>
	/// Runs a script in the transaction of DbLive, the ambient one or the own transaction of a code file, and fails when the script ended
	/// it: <c>COMMIT</c> or <c>ROLLBACK</c> in the script. SQL Server does not tell: the statements after the end run in autocommit mode, and
	/// a script that begins a transaction of its own after it leaves <c>@@trancount</c> as it was, so the ID of the transaction is compared.
	/// With <c>IMPLICIT_TRANSACTIONS ON</c> the statements after the end open a new transaction instead, which is rolled back: what the
	/// script committed with its <c>COMMIT</c> stays, nothing else. While the transaction of DbLive is open, the setting changes nothing.
	/// Only for a script in a transaction: without one, every statement would open a transaction that nothing commits. And only for a script
	/// that always fails when it ended the transaction, so not for a SQL test (<see cref="ExecuteTestGuardedAsync"/>).
	/// It also fails when the script left a transaction of its own open (<c>BEGIN TRANSACTION</c> without <c>COMMIT</c>), by
	/// <c>@@trancount</c>: SQL Server raises no Msg 266 for a procedure that does it while <c>IMPLICIT_TRANSACTIONS</c> is on.
	/// </summary>
	/// <param name="sqlConnection">The connection in the transaction.</param>
	/// <param name="script">Runs the script on the connection.</param>
	/// <param name="isTestSetup">For <c>setup.test.sql</c>: fail it also when it committed the transaction and then raised an error.
	/// Without it the error of the script is thrown whatever happened to the transaction.</param>
	/// <exception cref="DbLiveTransactionEndedException">The script ended the transaction.</exception>
	/// <exception cref="DbLiveTransactionLeftOpenException">The script left a transaction open.</exception>
	/// <exception cref="DbLiveShowPlanLeftOnException">The script left SHOWPLAN on. The caller rolls back the transaction.</exception>
	/// <exception cref="DbLiveUserNotRevertedException">The script did not go back from EXECUTE AS.</exception>
	private static async Task ExecuteGuardedAsync(SqlConnection sqlConnection, Func<Task> script, bool isTestSetup = false)
	{
		TransactionGuardState start = await sqlConnection.QuerySingleAsync<TransactionGuardState>(
			isTestSetup ? CreateCommitMarkerSql + StartTransactionGuardSql : StartTransactionGuardSql
		).ConfigureAwait(false);

		try
		{
			await script().ConfigureAwait(false);
		}
		catch (Exception e)
		{
			// the error of the script is the one to throw, also when the script ended the transaction before it: an error can end it too
			// (XACT_ABORT ON, a failed conversion, a deadlock), and the ID does not tell the two apart. Only a test and its setup
			// file look further: a commit before the error leaves rows to the other tests, and a test that expects the error would pass.
			// A transaction that the script left open is rolled back with the transaction of DbLive: a code file is not retried in it then.
			// The error says so, or the caller finds no transaction and reads it as one that the error ended.
			TransactionGuardEnd? end = await TryEndTransactionGuardAfterErrorAsync(sqlConnection, start, isTest: isTestSetup).ConfigureAwait(false);

			if (e is DbLiveSqlException sqlException)
			{
				if (end?.Result == TransactionGuardResult.LeftOpen)
				{
					sqlException.RolledBackWithTransactionLeftOpen = true;
				}

				if (end is { Committed: true })
				{
					throw new DbLiveTransactionEndedException(TransactionEndedExample, sqlException);
				}
			}

			throw;
		}

		ThrowUnlessKept(await EndTransactionGuardAsync(sqlConnection, start, isTest: false, afterError: false).ConfigureAwait(false));
	}

	/// <summary>
	/// Runs a SQL test in the transaction of DbLive, and fails it as <see cref="ExecuteGuardedAsync"/> does, with two differences:
	/// <list type="bullet">
	/// <item>The test runs as the application runs the code, without <c>IMPLICIT_TRANSACTIONS</c> (<see cref="StartTestGuardSql"/>). What it
	/// writes after the end of the transaction is committed at once and stays in the database.</item>
	/// <item>A test can expect an error, so after one it is still checked for a commit of the transaction, and for Msg 266 of a transaction
	/// left open. A rollback before the error is not a failure: the usual handler does it, and so do <c>XACT_ABORT ON</c> and a failed
	/// conversion.</item>
	/// </list>
	/// </summary>
	/// <param name="sqlConnection">The connection in the transaction.</param>
	/// <param name="script">Runs the test on the connection. Gets <c>@@trancount</c> before the test.</param>
	/// <exception cref="DbLiveTransactionEndedException">The test ended the transaction, or committed it and then raised an error.</exception>
	/// <exception cref="DbLiveTransactionLeftOpenException">The test left a transaction open.</exception>
	/// <exception cref="DbLiveShowPlanLeftOnException">The test left SHOWPLAN on.</exception>
	/// <exception cref="DbLiveUserNotRevertedException">The test did not go back from EXECUTE AS, and raised no error.</exception>
	private static async Task ExecuteTestGuardedAsync(SqlConnection sqlConnection, Func<int, Task> script)
	{
		TransactionGuardState start = await sqlConnection.QuerySingleAsync<TransactionGuardState>(StartTestGuardSql).ConfigureAwait(false);

		try
		{
			await script(start.TranCount).ConfigureAwait(false);
		}
		catch (Exception e)
		{
			TransactionGuardEnd? end = await TryEndTransactionGuardAfterErrorAsync(sqlConnection, start, isTest: true).ConfigureAwait(false);

			if (e is DbLiveSqlException sqlException)
			{
				if (end is { Committed: true })
				{
					throw new DbLiveTransactionEndedException(TransactionEndedExample, sqlException);
				}

				// a procedure that returned with its transaction open. After another error an open transaction is no failure of its own: the
				// error skipped the COMMIT.
				if (end?.Result == TransactionGuardResult.LeftOpen && sqlException.TestError?.Code == TransactionCountErrorCode)
				{
					throw LeftOpen(LeftOpenInTransaction, end.RollbackEnded, sqlException);
				}
			}

			throw;
		}

		ThrowUnlessKept(await EndTransactionGuardAsync(sqlConnection, start, isTest: true, afterError: false).ConfigureAwait(false));
	}

	// the end of the transaction first: what a COMMIT of the script committed stays. SHOWPLAN before a transaction left open: SQL
	// Server did not run a COMMIT after it, so it is the cause of both.
	private static void ThrowUnlessKept(TransactionGuardEnd end)
	{
		if (end.Result == TransactionGuardResult.Ended) throw new DbLiveTransactionEndedException(TransactionEndedExample);
		if (end.ShowPlanLeftOn) throw new DbLiveShowPlanLeftOnException(LeftOpenInTransaction);
		if (end.Result == TransactionGuardResult.LeftOpen) throw LeftOpen(LeftOpenInTransaction, end.RollbackEnded);
		if (end.UserNotReverted) throw new DbLiveUserNotRevertedException(LeftOpenInTransaction);
	}

	// another ID: the script ended the transaction of DbLive, and what is open now is a transaction that it began after that, with
	// IMPLICIT_TRANSACTIONS also without BEGIN TRANSACTION. The same ID and more open transactions: the script began one and did not commit
	// it, and the commit of DbLive would only lower the count. Either is rolled back, the whole transaction: SQL Server cannot roll back a
	// nested one alone. So nothing of it stays, and the caller finds no transaction on the connection. Not the one of DbLive when the script
	// kept it: the caller ends it.
	// The states are compared here and not in SQL: with parameters SqlClient runs the SQL through sp_executesql, where a rollback raises
	// Msg 266 and the SET ends with the call.
	// isTest: after a test, and after an error of setup.test.sql, nothing runs in the transaction any more (EndTestGuardSql).
	private static async Task<TransactionGuardEnd> EndTransactionGuardAsync(
		SqlConnection sqlConnection,
		TransactionGuardState start,
		bool isTest,
		bool afterError
	)
	{
		(TransactionGuardState end, bool showPlanLeftOn) = await ReadStateAfterScriptAsync(
			sqlConnection,
			isTest ? EndTestGuardSql : EndTransactionGuardSql,
			afterError
		).ConfigureAwait(false);

		TransactionGuardResult result =
			end.Id != start.Id ? TransactionGuardResult.Ended
			: end.TranCount > start.TranCount ? TransactionGuardResult.LeftOpen
			: TransactionGuardResult.Kept;

		bool isLeftOpen = end.TranCount > 0 && (result != TransactionGuardResult.Kept || end.UserNotReverted);
		bool rollbackEnded = !isLeftOpen || await TryRollbackLeftOpenAsync(sqlConnection).ConfigureAwait(false);

		return new TransactionGuardEnd(
			result,
			Committed: result == TransactionGuardResult.Ended && end.MarkerExists,
			showPlanLeftOn,
			end.UserNotReverted,
			rollbackEnded
		);
	}

	// the connection may be broken by the error of the script, which is the error to throw: null then.
	private static async Task<TransactionGuardEnd?> TryEndTransactionGuardAfterErrorAsync(
		SqlConnection sqlConnection,
		TransactionGuardState start,
		bool isTest
	)
	{
		try
		{
			return await EndTransactionGuardAsync(sqlConnection, start, isTest, afterError: true).ConfigureAwait(false);
		}
		catch (Exception)
		{
			return null;
		}
	}

	// the error may have rolled the transaction back already (XACT_ABORT ON, a failed conversion, a deadlock) or broken the connection,
	// and it is the error to throw. A connection that went back to the pool with an open transaction would keep its locks.
	private static async Task TryRollbackAsync(SqlConnection sqlConnection)
	{
		try
		{
			(TransactionGuardState end, _) = await ReadStateAfterScriptAsync(sqlConnection, ReadTransactionStateSql, afterError: true).ConfigureAwait(false);
			if (end.TranCount > 0)
			{
				_ = await TryRollbackLeftOpenAsync(sqlConnection).ConfigureAwait(false);
			}
		}
		catch (Exception)
		{
		}
	}

	/// <summary>
	/// Sets the isolation level before a script: in a transaction the level of the transaction, without one <paramref name="isolationLevel"/>.
	/// SQL Server keeps the level of a session when a pooled connection is reused (<c>sp_reset_connection</c> resets the <c>SET</c> options
	/// and the temporary tables, not the level), also when the next connection of a <c>TransactionScope</c> gets the session of its
	/// transaction back: without it a script would run at the level a script before it set, <c>setup.test.sql</c> for its test.
	/// A transaction that began in snapshot goes back to it after a script changed the level.
	/// </summary>
	private static async Task SetScriptIsolationLevelAsync(SqlConnection cnn, TranIsolationLevel isolationLevel)
	{
		TranIsolationLevel level = Transaction.Current is { } transaction
			? TranIsolationLevelMapper.FromSystemTransaction(transaction.IsolationLevel)
			: isolationLevel;

		string isolationLevelSql = TranIsolationLevelMapper.ToSql(level, DbProvider.MsSql);
		_ = await cnn.ExecuteAsync($"SET TRANSACTION ISOLATION LEVEL {isolationLevelSql};").ConfigureAwait(false);
	}

	public async Task<List<SqlResult>> ExecuteQueryMultipleAsync(
		string sqlStatement,
		TranIsolationLevel isolationLevel,
		TimeSpan timeout
	)
	{
		// filled while the script runs, so that the error of the script has the result sets before it.
		List<SqlResult> results = [];
		try
		{
			using SqlConnection cnn = GetConnection();
			await cnn.OpenAsync().ConfigureAwait(false);
			await SetScriptIsolationLevelAsync(cnn, isolationLevel).ConfigureAwait(false);

			// a SQL test runs in a transaction of DbLive, which it must not end.
			if (Transaction.Current is null)
			{
				await QueryMultipleAsync(cnn, sqlStatement, timeout, results).ConfigureAwait(false);
			}
			else
			{
				await ExecuteTestGuardedAsync(
					cnn,
					tranCount => QueryMultipleAsync(cnn, sqlStatement, timeout, results, tranCount)
				).ConfigureAwait(false);
			}

			return results;
		}
		catch (Exception e) when (e is not DbLiveSqlException)
		{
			// not an error of the script (QueryMultipleAsync): the connection, the isolation level.
			SqlException? sqlException = e.Get<SqlException>();
			throw new DbLiveSqlException(sqlException?.Message ?? e.Message, GetSqlServerError(sqlException), e);
		}
	}

	// Three errors of a transaction that an earlier error left uncommittable. None of them comes when nobody caught that error (verified,
	// 0099-03, 1026), and none is an error of the code: whatever error it caught, the number and the text are the same.
	// "Uncommittable transaction is detected at the end of the batch. The transaction is rolled back."
	private const int UncommittableTransactionError = 3998;
	// "The current transaction cannot be committed and cannot support operations that write to the log file. Roll back the transaction."
	// The code went on in the transaction: an insert into a table with a log of errors, DDL, COMMIT, SAVE TRANSACTION.
	private const int CannotWriteInUncommittableTransactionError = 3930;
	// "The current transaction cannot be committed and cannot be rolled back to a savepoint. Roll back the entire transaction."
	private const int CannotRollBackToSavepointError = 3931;

	private static bool IsErrorOfUncommittableTransaction(SqlError error) =>
		error.Number is UncommittableTransactionError or CannotWriteInUncommittableTransactionError or CannotRollBackToSavepointError;

	private static bool IsCaughtUncommittableError(SqlException e) =>
		e.Errors.Cast<SqlError>().Any(IsErrorOfUncommittableTransaction);

	// "Transaction count after EXECUTE indicates a mismatching number of BEGIN and COMMIT statements. Previous count = 1, current count = 0."
	// SQL Server raises it when a procedure returns with another @@trancount than it was called with, and the caller goes on.
	private const int TransactionCountError = 266;
	private const string TransactionCountErrorCode = "266";

	/// <summary>
	/// Whether an error is a Msg 266 that only a test gets: a procedure rolled back the transaction of DbLive and did not rethrow its error,
	/// so the count went from <paramref name="tranCount"/>, the one of DbLive alone, to 0. The application calls the procedure without a
	/// transaction, where the count is 0 before and after. Every other Msg 266 the application gets too: a procedure that leaves a
	/// transaction open (1, then 2), one that ends a transaction of its caller in the code under test (2, then 1 or 0). No property of the
	/// error has the counts, only its text: the first number is the count before in all languages of the server (verified, 1009).
	/// </summary>
	/// <param name="number">The number of the error.</param>
	/// <param name="message">The text of the error.</param>
	/// <param name="tranCount"><c>@@trancount</c> before the test, null for a script without a transaction of DbLive.</param>
	internal static bool IsTransactionCountErrorOfTest(int number, string message, int? tranCount)
	{
		if (number != TransactionCountError || tranCount is null) return false;

		int[] counts = [.. NumberRegex().Matches(message).Select(m => int.Parse(m.Value, CultureInfo.InvariantCulture))];
		return counts is [int before, int after] && before == tranCount && after < before;
	}

	[GeneratedRegex("[0-9]+")]
	private static partial Regex NumberRegex();

	// up to this severity it is a message and not an error.
	private const int MaxMessageSeverity = 10;

	// SQL Server ends the session after an error of this severity, SqlClient gives a broken connection the same: not an error to expect.
	private const int ConnectionBrokenSeverity = 20;

	/// <summary>
	/// The error of a test that it can expect, or null: a timeout, a broken connection, or no error of the code under test but only the one
	/// of its transaction, because the code caught its own (<see cref="IsErrorOfUncommittableTransaction"/>). The first error of the code: a Msg 266
	/// that only a test gets does not count (<see cref="IsTransactionCountErrorOfTest"/>).
	/// </summary>
	private static SqlTestError? GetTestError(SqlException e, string database, IReadOnlyList<SqlResult> resultsBeforeError, int? tranCount)
	{
		// Message of the exception joins all errors.
		SqlError error = e.Errors.Cast<SqlError>().FirstOrDefault(err => !IsTransactionCountErrorOfTest(err.Number, err.Message, tranCount)) ?? e.Errors[0];

		if (IsCommandTimeout(e)
			|| e.Errors.Cast<SqlError>().Any(err => err.Class >= ConnectionBrokenSeverity)
			|| IsErrorOfUncommittableTransaction(error))
		{
			return null;
		}

		return new SqlTestError
		{
			Message = error.Message,
			Code = error.Number.ToString(CultureInfo.InvariantCulture),
			TextToExpect = GetTextToExpect(error.Number, error.Message, database),
			IsErrorOfCall = IsErrorOfCall(error),
			ResultsBeforeError = resultsBeforeError
		};
	}

	/// <summary>
	/// Whether the error comes from the call in the test, before the code under test ran. A wrong parameter (a missing one 201, too many 8144,
	/// a value of a wrong type 8114, 206) names the procedure and has no line in it. An error of the test itself names no procedure, so its
	/// number tells: a wrong name of a procedure (2812), a table (208) or a function (4121), and a value of a wrong type, which for a function
	/// is an error of the statement that calls it (241, 242, 245, 8114, 8115). An error in dynamic SQL and in an inlined function names no
	/// procedure either and is taken for one of the call (all verified on SQL Server 2025).
	/// </summary>
	private static bool IsErrorOfCall(SqlError error) =>
		string.IsNullOrEmpty(error.Procedure)
			? error.Number is 2812 or 208 or 4121 or 241 or 242 or 245 or 8114 or 8115
			: error.LineNumber == 0;

	/// <summary>
	/// The part of the text of an error that is the same in every test database (<see cref="SqlTestError.TextToExpect"/>). A test database
	/// has a random name, and the texts of some errors have it: <c>The conflict occurred in database "DbLive--1f0c", table ...</c>. SQL Server
	/// gives the name of a violated constraint only in the text: <c>constraint "CK_Users_Name"</c>, <c>constraint 'PK_Users'</c>,
	/// <c>unique index 'IX_Users_Name'</c>. The number that SQL Server gives a temporary table or a table variable changes too.
	/// </summary>
	internal static string GetTextToExpect(int number, string message, string database)
	{
		Match match = number switch
		{
			// CHECK, FOREIGN KEY and REFERENCE; PRIMARY KEY and UNIQUE KEY.
			547 or 2627 => ConstraintNameRegex().Match(message),
			2601 => UniqueIndexRegex().Match(message),
			// Cannot insert the value NULL into column 'Name', table '<database>.dbo.Users'; ...
			515 => UpToColumnRegex().Match(message),
			_ => Match.Empty
		};

		if (match.Success)
		{
			string text = match.Groups["text"].Value;
			Match generated = GeneratedConstraintNameRegex().Match(text);
			return generated.Success ? generated.Groups["text"].Value : text;
		}

		Match temporaryTable = TemporaryTableRegex().Match(message);
		return SqlTestError.WithoutDatabaseName(temporaryTable.Success ? temporaryTable.Groups["text"].Value : message, database);
	}

	// the first sentence has the name of the constraint in every language of the server (sys.messages of SQL Server 2025, 1020), before or
	// after its type. Most languages put it in quotes, each in its own: "CK_A", 'CK_A', « CK_A », „CK_A”, “CK_A”. An apostrophe after a letter
	// is no quote: L'instruction INSERT, L'istruzione INSERT. Czech, Dutch, Finnish, Norwegian and Swedish (2627) have no quotes around the
	// name, but some have them around the column in the next sentence: the text is the whole first sentence then.
	[GeneratedRegex("""
		^[^.]*? (?: "(?<text>[^"]+)" | (?<!\p{L})'(?<text>[^']+)' | «\s*(?<text>[^»]+?)\s*» | [„“](?<text>[^”]+)” )
		| ^(?<text>.+?)\.\s
		""", RegexOptions.IgnorePatternWhitespace)]
	private static partial Regex ConstraintNameRegex();

	[GeneratedRegex("unique index '(?<text>[^']+)'")]
	private static partial Regex UniqueIndexRegex();

	[GeneratedRegex("^(?<text>[^']*'[^']+'), ")]
	private static partial Regex UpToColumnRegex();

	// CK__Users__Name__4BAC3F29, PK__Users__3214EC073C3D6219: the name of a constraint without one in the script ends with a number that
	// is another one in every database (verified). PK__#A2DC6CD__3214EC07954F3F76, CK__#A6ACFDB8__Id__A7A121F1: a constraint of a table
	// variable, which has a number instead of a name, another one in every run. Not at the start in a sentence (ConstraintNameRegex).
	[GeneratedRegex("""
		^(?<text>.*?\b(CK|FK|PK|UQ)__ ( \#(?=[0-9A-F]{7,8}__) | .*__(?=([0-9A-F]{8}|[0-9A-F]{16})\b) ))
		""", RegexOptions.IgnorePatternWhitespace | RegexOptions.ExplicitCapture)]
	private static partial Regex GeneratedConstraintNameRegex();

	// table 'tempdb.dbo.#orders____...____000000000003': the name of a temporary table is filled up with underscores and ends with a number.
	// table 'tempdb.dbo.#B312D49D': a table variable has only a number. Both are other numbers in the next run. The text ends before the number.
	[GeneratedRegex("""
		^(?<text>.*? tempdb\.dbo\.\# ( (?=[0-9A-F]{8}\b) | [^'"”]+?(?=_*[0-9A-F]{12}\b) ))
		""", RegexOptions.IgnorePatternWhitespace | RegexOptions.ExplicitCapture)]
	private static partial Regex TemporaryTableRegex();

	// adds each result set to results when it is read. The reader is closed when it returns: the connection takes no other command while
	// a reader is open.
	// Every call of the reader takes the token, which limits the script to its time: SqlClient starts the command timeout again in every
	// call, so for every result set and every row (verified with Microsoft.Data.SqlClient 6.1.8, 1003). The end of the transaction of the
	// test does not stop the script either. The command timeout stays as a second limit, if the cancel does not end the command.
	// tranCount: @@trancount before a test, null without a transaction of DbLive. A Msg 266 that only the test gets is skipped, and the
	// reading goes on to the next error (IsTransactionCountErrorOfTest). Without another one the script ends without an error, and the
	// guard of the test finds that its transaction ended.
	private static async Task QueryMultipleAsync(SqlConnection cnn, string sqlStatement, TimeSpan timeout, List<SqlResult> results, int? tranCount = null)
	{
		// SqlCommand fails on an empty text, as in ExecuteBatchesAsync: a test of white space returns no result sets, as on PostgreSQL,
		// and fails because it has no assert.
		if (string.IsNullOrWhiteSpace(sqlStatement))
		{
			return;
		}

		// before the script, which can change it with USE.
		string database = cnn.Database;
		ScriptTimeout scriptTimeout = ScriptTimeout.Start(timeout);
		using CancellationTokenSource cancellation = scriptTimeout.CreateCancellation();

		using SqlCommand cmd = cnn.CreateCommand();
		cmd.CommandTimeout = scriptTimeout.GetCommandTimeoutSeconds();
		cmd.CommandText = sqlStatement;

		try
		{
			// no CommandBehavior.KeyInfo: it turns on browse mode, and SQL Server adds the key columns of the base table as hidden columns.
			using SqlDataReader? reader = await ExecuteReaderAsync().ConfigureAwait(false);
			if (reader is null) return;

			do
			{
				SqlResult? sqlResult = await ReadResultAsync(reader, results.Count + 1, cancellation.Token).ConfigureAwait(false);
				if (sqlResult is not null)
				{
					results.Add(sqlResult);
				}
			}
			while (await NextResultAsync(reader).ConfigureAwait(false));
		}
		// as in ExecuteUnlessTestAsync: a SqlException or an OperationCanceledException.
		catch (Exception e) when (cancellation.IsCancellationRequested)
		{
			throw scriptTimeout.Expired(e);
		}
		catch (SqlException e) when (IsCommandTimeout(e))
		{
			throw scriptTimeout.Expired(e);
		}
		catch (SqlException e)
		{
			throw new DbLiveSqlException(e.Message, GetSqlServerError(e), e)
			{
				TestError = GetTestError(e, database, results, tranCount),
				CaughtUncommittableError = IsCaughtUncommittableError(e)
			};
		}

		// an error before the first result set: SqlClient reads the script to its end, gives all errors in one exception and no reader. Null
		// when each of them is to skip: the transaction of the test ended, so the result sets do not matter.
		async Task<SqlDataReader?> ExecuteReaderAsync()
		{
			try
			{
				return await cmd.ExecuteReaderAsync(cancellation.Token).ConfigureAwait(false);
			}
			catch (SqlException e) when (HasOnlyErrorsToSkip(e))
			{
				return null;
			}
		}

		// an error after a result set: the exception has this error alone, and the reader goes on after it (verified with
		// Microsoft.Data.SqlClient 6.1.8, 1009).
		async Task<bool> NextResultAsync(SqlDataReader reader)
		{
			while (true)
			{
				try
				{
					return await reader.NextResultAsync(cancellation.Token).ConfigureAwait(false);
				}
				catch (SqlException e) when (HasOnlyErrorsToSkip(e))
				{
				}
			}
		}

		// Errors has the messages of the script too, after its errors: PRINT, a raiserror of a low severity, a warning (verified, 1020).
		bool HasOnlyErrorsToSkip(SqlException e) =>
			e.Errors.Cast<SqlError>().All(err =>
				err.Class <= MaxMessageSeverity || IsTransactionCountErrorOfTest(err.Number, err.Message, tranCount)
			);
	}

	// resultSetNumber: the number of the result set among those of the script, from 1, for the error of a value.
	private static async Task<SqlResult?> ReadResultAsync(SqlDataReader reader, int resultSetNumber, CancellationToken cancellationToken)
	{
		DataTable? schemaTable = await reader.GetSchemaTableAsync(cancellationToken).ConfigureAwait(false);

		List<SqlColumn> sqlColumns = [];
		if (schemaTable != null)
		{
			foreach (DataRow row in schemaTable.Rows)
			{
				sqlColumns.Add(GetSqlColumn(row));
			}
		}

		if (sqlColumns.Count == 0) return null;

		List<SqlRow> rows = [];
		while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
		{
			SqlRow row = [];
			for (int i = 0; i < reader.FieldCount; i++)
			{
				row.Add(ReadValue(reader, i, sqlColumns[i], rows.Count + 1, resultSetNumber));
			}
			rows.Add(row);
		}

		return new SqlResult(sqlColumns, rows);
	}

	// ReadAsync reads the row whole before its values (no CommandBehavior.SequentialAccess): GetValue of a varchar(max) of 50 MB returned
	// it after the session was killed, and failed with a SqlException with SequentialAccess or after a synchronous Read (verified with
	// Microsoft.Data.SqlClient 6.1.4, 0096-170). So an error here is one of the value: a CLR type (geography, geometry, hierarchyid, a type
	// of the user) whose assembly the process cannot load (FileNotFoundException), a decimal beyond the .NET decimal, also in a sql_variant
	// (OverflowException). The error of SqlClient names neither the column nor what to do.
	private static object ReadValue(SqlDataReader reader, int ordinal, SqlColumn column, int rowNumber, int resultSetNumber)
	{
		try
		{
			return reader.GetValue(ordinal);
		}
		catch (Exception e) when (e is not SqlException)
		{
			throw DbLiveSqlException.CannotReadValue(column, rowNumber, resultSetNumber, e);
		}
	}

	private static SqlColumn GetSqlColumn(DataRow row)
	{
		return new SqlColumn(
			columnName: GetValue<string>(row["ColumnName"]),
			dataType: GetSqlTypeName(
				providerType: GetValue<int>(row["ProviderType"]),
				dataTypeName: GetValue<string>(row["DataTypeName"]),
				numericPrecision: GetValueN<short?>(row["NumericPrecision"]),
				numericScale: GetValue<short?>(row["NumericScale"]),
				columnSize: GetValue<int>(row["ColumnSize"])
			)
		);
	}

	// The ColumnSize that SqlClient gives the max types: nvarchar(max), varchar(max), varbinary(max).
	private const int MaxColumnSize = int.MaxValue;

	// The type of a column for rows-with-schema, as T-SQL writes it, with its length, precision or scale: columns of different types
	// never get the same name. A type without a case here (json and vector of SQL Server 2025, a type of a later version) gets the name
	// SqlClient gives, without its length. A CLR type (geography, geometry, hierarchyid, a type of the user) gets its own name: SqlClient
	// gives it with the current database and the schema, mydb.sys.geography.
	private static string GetSqlTypeName(int providerType, string dataTypeName, short? numericPrecision, short? numericScale, int columnSize)
	{
		SqlDbType dbType = (SqlDbType)providerType;

		return dbType switch
		{
			SqlDbType.BigInt => "bigint",
			SqlDbType.Binary => $"binary({columnSize})",
			SqlDbType.Bit => "bit",
			SqlDbType.Char => $"char({columnSize})",
			SqlDbType.Date => "date",
			SqlDbType.DateTime => "datetime",
			SqlDbType.DateTime2 => $"datetime2({numericScale ?? 7})",
			SqlDbType.DateTimeOffset => $"datetimeoffset({numericScale ?? 7})",
			SqlDbType.Decimal => $"decimal({numericPrecision ?? 18}, {numericScale ?? 0})",
			SqlDbType.Float => "float",
			SqlDbType.Image => "image",
			SqlDbType.Int => "int",
			SqlDbType.Money => "money",
			SqlDbType.NChar => $"nchar({columnSize})",
			SqlDbType.NText => "ntext",
			SqlDbType.NVarChar => columnSize == MaxColumnSize ? "nvarchar(max)" : $"nvarchar({columnSize})",
			SqlDbType.Real => "real",
			SqlDbType.UniqueIdentifier => "uniqueidentifier",
			SqlDbType.SmallDateTime => "smalldatetime",
			SqlDbType.SmallInt => "smallint",
			SqlDbType.SmallMoney => "smallmoney",
			SqlDbType.Text => "text",
			SqlDbType.Time => $"time({numericScale ?? 7})",
			SqlDbType.Timestamp => "timestamp",
			SqlDbType.TinyInt => "tinyint",
			SqlDbType.Udt => dataTypeName[(dataTypeName.LastIndexOf('.') + 1)..],
			SqlDbType.VarBinary => columnSize == MaxColumnSize ? "varbinary(max)" : $"varbinary({columnSize})",
			SqlDbType.VarChar => columnSize == MaxColumnSize ? "varchar(max)" : $"varchar({columnSize})",
			SqlDbType.Variant => "sql_variant",
			SqlDbType.Xml => "xml",
			_ => dataTypeName
		};
	}

	private static T? GetValueN<T>(object objectValue)
	{
		if (objectValue == DBNull.Value) return default;
		return (T?)objectValue;
	}

	private static T GetValue<T>(object objectValue)
	{
		if (objectValue == DBNull.Value) throw new InvalidOperationException("Expected non null value, but NULL received.");
		return (T)objectValue;
	}

	public async Task CreateDBAsync(bool skipIfExists = true)
	{
		SqlConnectionStringBuilder builder = new(_cnn.ConnectionString);
		string databaseToCreate = builder.InitialCatalog;

		// the database before master: a user of the database alone (a contained user, the usual one on Azure SQL) cannot connect to
		// master, and master does not show the database to every login. Without a name this would open the default database of the login.
		if (skipIfExists && databaseToCreate.Length > 0 && await GetCannotOpenDatabaseErrorAsync(builder).ConfigureAwait(false) is null) return;

		builder.InitialCatalog = "master";

		using SqlConnection cnn = new(builder.ConnectionString);
		await cnn.OpenAsync().ConfigureAwait(false);

		// waits while another session creates the database, then finds it (verified).
		if (skipIfExists && await DbExistsAsync(cnn, databaseToCreate).ConfigureAwait(false)) return;

		try
		{
			_ = await cnn.ExecuteAsync($"create database {QuoteDbName(databaseToCreate)};", commandTimeout: CreateDropTimeoutSeconds).ConfigureAwait(false);
		}
		// another deployment created the database after the check: two deployments of a new database. The create waits for the other
		// one, then fails with 1801 "Database ... already exists", or with "A severe error occurred on the current command" without an
		// error number (both verified, the second more often). The database exists, as skipIfExists asks, and the deployment goes on to
		// the deployment lock: DeploymentInProgressException, or a deployment after the other one. Checked again instead of by the
		// error: whatever failed the create, the database exists. An error that closed the connection is not checked.
		catch (SqlException) when (skipIfExists && cnn.State == ConnectionState.Open)
		{
			if (!await DbExistsAsync(cnn, databaseToCreate).ConfigureAwait(false)) throw;
		}
	}

	private static async Task<bool> DbExistsAsync(SqlConnection cnn, string dbName)
	{
		using SqlCommand cmd = cnn.CreateCommand();
		cmd.CommandText = "select 1 from sys.databases where name = @name";
		_ = cmd.Parameters.AddWithValue("name", dbName);
		return (int?)(await cmd.ExecuteScalarAsync().ConfigureAwait(false)) == 1;
	}

	// the name in brackets, with ']' doubled: a database name may have any character, also a ']'.
	private static string QuoteDbName(string name)
	{
		using SqlCommandBuilder builder = new();
		return builder.QuoteIdentifier(name);
	}

	// the timeout of SMO, which ran the create and the drop before: both wait for the files, and the drop for the rollback of the
	// transactions of the sessions it ends.
	private const int CreateDropTimeoutSeconds = 600;

	// Cannot open database "..." requested by the login. The login failed.
	private const int CannotOpenDatabaseError = 4060;

	public async Task CheckDatabaseExistsAsync()
	{
		SqlConnectionStringBuilder builder = new(_cnn.ConnectionString);

		// a login without access to an existing database gets the same error: master tells the two apart.
		if (await GetCannotOpenDatabaseErrorAsync(builder).ConfigureAwait(false) is SqlException e
			&& await DatabaseIsMissingAsync(builder).ConfigureAwait(false))
		{
			throw new DatabaseNotFoundException(builder.InitialCatalog, builder.DataSource, e);
		}
	}

	/// <summary>
	/// Connects to the database of the connection string. The error 4060 when it does not exist or the login has no access to it, null
	/// when the connection opens. Any other error does not tell whether the database exists, so DbLive connects once more, with the
	/// retries of the connection string (a dropped connection, a database on Azure SQL coming online). An error of that one is thrown.
	/// </summary>
	private static async Task<SqlException?> GetCannotOpenDatabaseErrorAsync(SqlConnectionStringBuilder builder)
	{
		// not pooled: the pool would keep a session in the database, and after a failure it gives the same error for some seconds, also
		// when the database is created in the meantime.
		SqlConnectionStringBuilder checkBuilder = new(builder.ConnectionString) { Pooling = false };

		// without retries: SqlClient retries error 4060 for 10 seconds.
		SqlConnectionStringBuilder firstBuilder = new(checkBuilder.ConnectionString) { ConnectRetryCount = 0 };

		try
		{
			return await OpenAsync(firstBuilder).ConfigureAwait(false);
		}
		catch (SqlException)
		{
			return await OpenAsync(checkBuilder).ConfigureAwait(false);
		}

		static async Task<SqlException?> OpenAsync(SqlConnectionStringBuilder builder)
		{
			try
			{
				using SqlConnection cnn = new(builder.ConnectionString);
				await cnn.OpenAsync().ConfigureAwait(false);
				return null;
			}
			catch (SqlException e) when (e.Number == CannotOpenDatabaseError)
			{
				return e;
			}
		}
	}

	/// <summary>
	/// True only when master shows that the database does not exist. False when it exists, and when master cannot tell:
	/// the login cannot connect to master, or sees only its own databases (no VIEW ANY DATABASE permission).
	/// </summary>
	private static async Task<bool> DatabaseIsMissingAsync(SqlConnectionStringBuilder builder)
	{
		const string query = @"
			select case
				when exists (select 1 from sys.databases where name = @name) then 0
				when has_perms_by_name(null, null, 'VIEW ANY DATABASE') = 1 then 1
				else 0
			end
		";

		// without retries: a login without access to master gets error 4060 too, which SqlClient retries for 10 seconds.
		SqlConnectionStringBuilder masterBuilder = new(builder.ConnectionString) { InitialCatalog = "master", ConnectRetryCount = 0 };

		try
		{
			using SqlConnection cnn = new(masterBuilder.ConnectionString);
			return await cnn.ExecuteScalarAsync<bool>(query, new { name = builder.InitialCatalog }).ConfigureAwait(false);
		}
		catch (SqlException)
		{
			return false;
		}
	}

	/// <summary>
	/// The resource of the deployment lock. An application lock is local to the database.
	/// </summary>
	internal const string DeploymentLockResource = "dblive.deployment";

	public async Task<IAsyncDisposable> AcquireDeploymentLockAsync()
	{
		SqlConnectionStringBuilder builder = new(_cnn.ConnectionString) { Pooling = false, Enlist = false };
		SqlConnection cnn = new(builder.ConnectionString);

		try
		{
			await cnn.OpenAsync().ConfigureAwait(false);

			// 0: granted. -1: another session holds the lock, and @LockTimeout = 0 does not wait for it. Below -1: an error of the call.
			int result = await cnn.ExecuteScalarAsync<int>("""
				declare @result int;
				exec @result = sp_getapplock @Resource = @resource, @LockMode = 'Exclusive', @LockOwner = 'Session', @LockTimeout = 0;
				select @result;
				""",
				new { resource = DeploymentLockResource }
			).ConfigureAwait(false);

			if (result == -1)
			{
				throw new DeploymentInProgressException(builder.InitialCatalog, builder.DataSource);
			}

			if (result < 0)
			{
				throw new InternalException($"sp_getapplock returned {result} for the deployment lock.");
			}

			return new DeploymentLock(
				cnn,
				c => c.ExecuteAsync(
					"exec sp_releaseapplock @Resource = @resource, @LockOwner = 'Session';",
					new { resource = DeploymentLockResource }
				)
			);
		}
		catch
		{
			await cnn.DisposeAsync().ConfigureAwait(false);
			throw;
		}
	}

	public async Task DropDbAsync(bool skipIfNotExists = true)
	{
		SqlConnectionStringBuilder builder = new(_cnn.ConnectionString);
		string databaseToDrop = builder.InitialCatalog;
		builder.InitialCatalog = "master";

		using SqlConnection cnn = new(builder.ConnectionString);
		await cnn.OpenAsync().ConfigureAwait(false);

		using SqlCommand cmd = cnn.CreateCommand();
		cmd.CommandText = "select 1 from sys.databases where name = @name";
		_ = cmd.Parameters.AddWithValue("name", databaseToDrop);
		bool dbExists = (int?)await cmd.ExecuteScalarAsync().ConfigureAwait(false) == 1;

		if (!dbExists)
		{
			if (skipIfNotExists)
			{
				return;
			}
			else
			{
				throw new InvalidOperationException($"Database '{databaseToDrop}' does not exist.");
			}
		}

		int engineEdition = await cnn.ExecuteScalarAsync<int>("select cast(serverproperty('EngineEdition') as int);").ConfigureAwait(false);

		// the drop of Azure SQL Database ends the sessions of the database itself.
		if (engineEdition != AzureSqlDatabaseEngineEdition)
		{
			await KillSessionsAsync(cnn, databaseToDrop).ConfigureAwait(false);
		}

		_ = await cnn.ExecuteAsync(
			GetDropDbSql(QuoteDbName(databaseToDrop), engineEdition),
			commandTimeout: CreateDropTimeoutSeconds
		).ConfigureAwait(false);
	}

	// SERVERPROPERTY('EngineEdition') of Azure SQL Database. Azure SQL Managed Instance is 8, and takes single_user as SQL Server does.
	internal const int AzureSqlDatabaseEngineEdition = 5;

	/// <summary>
	/// The batch that drops the database. Azure SQL Database has no <c>single_user</c> (its <c>ALTER DATABASE ... SET</c> takes only
	/// <c>RESTRICTED_USER</c> and <c>MULTI_USER</c>), and its drop ends the sessions itself: <c>drop database</c> alone.
	/// </summary>
	internal static string GetDropDbSql(string quotedName, int engineEdition)
	{
		if (engineEdition == AzureSqlDatabaseEngineEdition)
		{
			return $"drop database {quotedName};";
		}

		// single_user ends the sessions that are left: of a login that may not kill them, or opened after the kill.
		// One batch: between two, another connection could take the single user of the database, and the drop would fail.
		return $"""
			alter database {quotedName} set single_user with rollback immediate;
			drop database {quotedName};
			""";
	}

	// a killed session that takes longer to end, a long rollback, is left to single_user.
	private static readonly TimeSpan KilledSessionsEndTimeout = TimeSpan.FromSeconds(2);

	/// <summary>
	/// Kills the sessions of the database and waits until they end, so that <c>single_user with rollback immediate</c> finds none: for
	/// any session it has to end, also an idle one of a connection pool or one of a connection closed just before, it waits about
	/// 3 seconds. Without the permissions (<c>VIEW SERVER STATE</c>, <c>ALTER ANY CONNECTION</c>) the login sees or kills nothing, and
	/// single_user ends the sessions, slower.
	/// </summary>
	private static async Task KillSessionsAsync(SqlConnection cnn, string database)
	{
		try
		{
			IEnumerable<short> sessions = await cnn.QueryAsync<short>("""
				select session_id
				from sys.dm_exec_sessions
				where database_id = db_id(@name) and is_user_process = 1 and session_id <> @@spid
				""",
				new { name = database }
			).ConfigureAwait(false);

			foreach (short session in sessions)
			{
				try
				{
					await KillSessionAsync(cnn, session, database).ConfigureAwait(false);
				}
				catch (SqlException ex) when (ex.Number == SessionNotActiveErrorNumber)
				{
					// the session ended between the check and its kill. The other sessions are still killed, and the wait below still runs.
				}
			}

			// a killed session ends asynchronously, as does the session of a connection closed just before the drop.
			DateTime deadline = DateTime.UtcNow + KilledSessionsEndTimeout;
			while (DateTime.UtcNow < deadline && await cnn.ExecuteScalarAsync<bool>("""
				select case when exists (
					select 1
					from sys.dm_tran_locks
					where resource_type = 'DATABASE' and resource_database_id = db_id(@name) and request_session_id <> @@spid
				) then 1 else 0 end
				""",
				new { name = database }
			).ConfigureAwait(false))
			{
				await Task.Delay(20).ConfigureAwait(false);
			}
		}
		catch (SqlException)
		{
			// no permission: to kill (6102), to read sys.dm_tran_locks (300).
		}
	}

	// Msg 6106: "Process ID %d is not an active process ID."
	private const int SessionNotActiveErrorNumber = 6106;

	/// <summary>
	/// Kills the session when it is still a session of the database. SQL Server gives the ID of an ended session to the next new one: a
	/// session found in the database can end before its kill (the connection of the deployment lock, closed just before the drop), and
	/// a <c>kill</c> of its ID alone would end a session of another database, such as the connection of a test of another class that runs
	/// at the same time. The check and the kill are one batch, so the ID can change hands only between two statements on the server.
	/// </summary>
	internal static Task KillSessionAsync(SqlConnection cnn, short session, string database) =>
		cnn.ExecuteAsync("""
			if exists (select 1 from sys.dm_exec_sessions where session_id = @session and database_id = db_id(@name) and is_user_process = 1)
			begin
				declare @kill nvarchar(30) = concat(N'kill ', @session, N';');
				exec (@kill);
			end
			""",
			new { session, name = database }
		);

	// relative_path is stored in lower case (ToStoredPath), so a file is identified ignoring case, the same way it is found in the project.
	public async Task SaveCodeItemAsync(CodeItemDto item)
	{
		using var cnn = GetConnection();
		_ = await cnn.ExecuteAsync("""
			merge into dblive.code as t
			using ( select 1 ) s(c) on t.relative_path = @relative_path
			when matched then update
				set item_type = @item_type
					, status = @status
					, content_hash = @content_hash
					, applied_utc = @applied_utc
					, execution_time_ms = @execution_time_ms
			when not matched then
				insert (
					relative_path
					, item_type
					, status
					, content_hash
					, applied_utc
					, execution_time_ms
					, created_utc
				)
				values (
					@relative_path
					, @item_type
					, @status
					, @content_hash
					, @applied_utc
					, @execution_time_ms
					, @created_utc
				);
			""",
			Parameters(new
			{
				relative_path = item.RelativePath.ToStoredPath(),
				item_type = item.ItemType.ToString().ToLowerInvariant(),
				status = item.Status.ToString().ToLowerInvariant(),
				content_hash = item.ContentHash,
				applied_utc = item.AppliedUtc,
				execution_time_ms = item.ExecutionTimeMs,
				created_utc = item.CreatedUtc
			})
		).ConfigureAwait(false);
	}

	/// <summary>
	/// The paths as one xml parameter <c>@paths</c>, whatever their number: a command takes at most 2100 parameters.
	/// <see cref="PathsTableSql"/> reads them into the temporary table <c>#paths</c>.
	/// </summary>
	private static XElement ToPathList(IEnumerable<string> relativePaths) =>
		new("paths", relativePaths.Select(p => new XElement("p", p.ToStoredPath())));

	/// <summary>
	/// <c>#paths</c> from the xml of <see cref="ToPathList"/>, with an index and its statistics: the plan of the query that follows
	/// does not depend on a guess of the number of xml nodes. The table is dropped when the command ends (sp_executesql).
	/// <list type="bullet">
	/// <item>No user-defined table type: a login needs EXECUTE on the type, which db_ddladmin, db_datareader and db_datawriter
	/// do not give when the schema dblive belongs to dbo. A temporary table and xml need no permission and work with any
	/// compatibility level (openjson needs 130).</item>
	/// <item><c>collate database_default</c>: a temporary table takes the collation of tempdb, and the comparison with
	/// <c>dblive.code.relative_path</c> would fail with a collation conflict. The queries compare with
	/// <c>c.relative_path collate database_default</c> too: after <c>alter database ... collate</c> the column keeps the collation
	/// it was created with. Both indexes are scanned with or without it (verified); the paths are in lower case, so a change from a
	/// case-insensitive collation to a case-sensitive one changes nothing.</item>
	/// <item>The index is not unique: paths that differ only by accent or width are different files for DbLive and equal
	/// for an accent- or width-insensitive collation.</item>
	/// <item>The index is part of <c>create table</c>: with <c>TransactionWrapLevel</c> <c>Deployment</c> and
	/// <c>TransactionIsolationLevel</c> <c>Snapshot</c> the command runs in a snapshot transaction, where SQL Server does not allow
	/// <c>create index</c> (Msg 3964), also on a temporary table. An index inside <c>create table</c> is allowed there (verified).</item>
	/// <item><c>nvarchar(450)</c>: a clustered key holds at most 900 bytes, so <c>dblive.code</c> never stores a longer path
	/// (<see cref="MaxCodePathLength"/>).</item>
	/// </list>
	/// </summary>
	private const string PathsTableSql = """
		create table #paths (
			value nvarchar(450) collate database_default not null,
			index ix_paths clustered ( value )
		);

		insert into #paths ( value )
		select x.p.value('text()[1]', 'nvarchar(450)')
		from @paths.nodes('/paths/p') as x(p);

		""";

	public async Task MarkCodeAsVerifiedAsync(IReadOnlyCollection<string> relativePaths, DateTime verifiedUtc)
	{
		using var cnn = GetConnection();
		_ = await cnn.ExecuteAsync(
			PathsTableSql + """
			update c
			set verified_utc = @verified_utc
			from dblive.code as c
			join #paths as p on p.value = c.relative_path collate database_default;
			""",
			Parameters(new { paths = ToPathList(relativePaths), verified_utc = verifiedUtc })
		).ConfigureAwait(false);
	}

	public async Task MarkCodeAsApplyingAsync(IReadOnlyCollection<string> relativePaths)
	{
		using var cnn = GetConnection();
		_ = await cnn.ExecuteAsync(
			PathsTableSql + """
			update c
			set status = 'applying'
			from dblive.code as c
			join #paths as p on p.value = c.relative_path collate database_default
			where c.status = 'applied';
			""",
			Parameters(new { paths = ToPathList(relativePaths) })
		).ConfigureAwait(false);
	}

	public async Task<IReadOnlyCollection<string>> MarkMissingCodeAsRemovedAsync(IReadOnlyCollection<string> projectRelativePaths, DateTime verifiedUtc)
	{
		using var cnn = GetConnection();
		return (await cnn.QueryAsync<string>(
			PathsTableSql + """
			update c
			set status = 'removed'
			  , verified_utc = @verified_utc
			output inserted.relative_path
			from dblive.code as c
			where c.status <> 'removed'
			  and not exists ( select 1 from #paths as p where p.value = c.relative_path collate database_default );
			""",
			Parameters(new { paths = ToPathList(projectRelativePaths), verified_utc = verifiedUtc })
		).ConfigureAwait(false)).ToList();
	}

	public async Task<IReadOnlyCollection<CodeItemDto>> GetCodeItemsAsync()
	{
		using var cnn = GetConnection();
		return (await cnn.QueryAsync<CodeItemDto>(
			"""
			select relative_path as RelativePath
				 , item_type as ItemType
				 , content_hash as ContentHash
				 , applied_utc as AppliedUtc
				 , created_utc as CreatedUtc
				 , execution_time_ms as ExecutionTimeMs
				 , verified_utc as VerifiedUtc
				 , status
			from dblive.code
			"""
		).ConfigureAwait(false)).ToList();
	}

	public async Task SaveMigrationItemAsync(MigrationItemSaveDto item)
	{
		using var cnn = GetConnection();
		_ = await cnn.ExecuteAsync("""
			merge into dblive.migration as t
			using ( select 1 ) s(c) on t.version = @version and t.item_type = @item_type
			when matched then update 
			set status = @status
				, content_hash = @content_hash
				, relative_path = @relative_path
			when not matched then
			insert (
				version
				, name
				, item_type
				, relative_path
				, status
				, content_hash
				, created_utc
			)
			values (
				@version
				, @name
				, @item_type
				, @relative_path
				, @status
				, @content_hash
				, @created_utc
			);
			""",
			Parameters(new
			{
				version = item.Version,
				name = item.Name,
				item_type = MigrationItemTypeMapper.ToDbValue(item.ItemType),
				relative_path = item.RelativePath.ToStoredPath(),
				content_hash = item.ContentHash,
				status = item.Status.ToString().ToLowerInvariant(),
				created_utc = item.CreatedUtc
			})
		).ConfigureAwait(false);
	}

	public async Task RepairMigrationChecksumAsync(MigrationChecksumRepairDto item)
	{
		using var cnn = GetConnection();
		int rowsAffected = await cnn.ExecuteAsync("""
			update dblive.migration
			set content_hash = @content_hash
			  , relative_path = @relative_path
			where version = @version
			  and item_type = @item_type
			  and status = 'applied'
			""",
			new
			{
				version = item.Version,
				item_type = MigrationItemTypeMapper.ToDbValue(item.ItemType),
				content_hash = item.ContentHash,
				relative_path = item.RelativePath.ToStoredPath()
			}
		).ConfigureAwait(false);

		if (rowsAffected == 0)
		{
			throw new DbLiveMigrationItemMissedSqlException(
				$"Applied migration item not found for checksum repair. Version: {item.Version}, Type: {item.ItemType}");
		}
	}

	public async Task UpdateMigrationStateAsync(MigrationItemStateDto item)
	{
		using var cnn = GetConnection();
		long? ver = await cnn.QueryFirstOrDefaultAsync<long?>("""
			update dblive.migration
			set status = @status
			  , applied_utc = @applied_utc
			  , execution_time_ms = @execution_time_ms
			output inserted.version
			where version = @version
			  and item_type = @item_type
			""",
			Parameters(new
			{
				version = item.Version,
				item_type = MigrationItemTypeMapper.ToDbValue(item.ItemType),
				status = item.Status.ToString().ToLowerInvariant(),
				applied_utc = item.AppliedUtc,
				execution_time_ms = item.ExecutionTimeMs
			})
		).ConfigureAwait(false);

		if (ver is null)
		{
			throw new DbLiveMigrationItemMissedSqlException($"Migration item not found. Version: {item.Version}, Type: {item.ItemType}");
		}
	}

	public async Task<SchemaSnapshot> GetSchemaSnapshotAsync()
	{
		using var cnn = GetConnection();
		IEnumerable<SchemaObjectRow> rows = await cnn.QueryAsync<SchemaObjectRow>(MsSqlSchemaSnapshot.Query).ConfigureAwait(false);
		return new SchemaSnapshot(rows.Select(r => MsSqlSchemaSnapshot.Normalize(r.ToSchemaObject())));
	}

	public async Task MarkItemAsAppliedAsync(ProjectFolder projectFolder, string relativePath, DateTime startedUtc, DateTime completedUtc, long executionTimeMs, long contentHash)
	{
		using var cnn = GetConnection();
		_ = await cnn.ExecuteAsync(
			"""
			merge into dblive.folder_items as t
			using ( select 1 ) s(c) on t.folder_type = @folder_type and t.relative_path = @relative_path
			when matched then 
				update set 
					started_utc = @started_utc,
					completed_utc = @completed_utc,
					execution_time_ms = @execution_time_ms,
					content_hash = @content_hash
			when not matched then 
				insert (
					  folder_type
					, relative_path
					, created_utc
					, started_utc
					, completed_utc
					, execution_time_ms
					, content_hash
				)
				values (
					  @folder_type
					, @relative_path
					, sysutcdatetime()
					, @started_utc
					, @completed_utc
					, @execution_time_ms
					, @content_hash
				);
			""",
			Parameters(new
			{
				folder_type = projectFolder.ToString(),
				relative_path = relativePath.ToStoredPath(),
				started_utc = startedUtc,
				completed_utc = completedUtc,
				execution_time_ms = executionTimeMs,
				content_hash = contentHash
			})
		).ConfigureAwait(false);
	}

	/// <summary>
	/// The errors of SQL Server as it gives them. An error of a <c>GO</c> batch names the line of the file where the batch starts above
	/// them: the line of an error in the batch itself is its line in the batch, and its line in the file is <c>start + Line - 1</c>.
	/// </summary>
	private static string GetSqlServerError(SqlException? sqlEx, int? batchStartLine = null)
	{
		if (sqlEx == null)
			return "";

		var sb = new System.Text.StringBuilder();

		_ = sb.AppendLine("SQL Server error:");

		if (batchStartLine is not null)
		{
			_ = sb.AppendLine(CultureInfo.InvariantCulture, $"The batch starts at line {batchStartLine} of the file.");
		}

		foreach (SqlError err in sqlEx.Errors)
		{
			_ = sb.AppendLine($"""
			Msg {err.Number}, Level {err.Class}, State {err.State}, Line {err.LineNumber}
			{err.Message}
			""");

			if (!string.IsNullOrEmpty(err.Procedure))
			{
				_ = sb.AppendLine($"Procedure: {err.Procedure}");
			}
		}

		return sb.ToString();
	}
}