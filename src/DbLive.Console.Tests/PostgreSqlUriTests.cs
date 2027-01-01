using Npgsql;

namespace DbLive.Tool.Tests;

public class PostgreSqlUriTests
{
	[Theory]
	[InlineData("postgresql://user:password@host:5433/db", "Host=host;Port=5433;Database=db;Username=user;Password=password")]
	[InlineData("postgres://user:password@host/db", "Host=host;Database=db;Username=user;Password=password")]
	[InlineData("postgresql+psycopg://user:password@host/db", "Host=host;Database=db;Username=user;Password=password")]
	[InlineData("postgresql+asyncpg://user:password@host/db", "Host=host;Database=db;Username=user;Password=password")]
	[InlineData("PostgreSQL://user:password@host/db", "Host=host;Database=db;Username=user;Password=password")]
	[InlineData("postgresql://user@host/db", "Host=host;Database=db;Username=user")]
	[InlineData("postgresql://host", "Host=host")]
	[InlineData("postgresql://user:password@[::1]:5433/db", "Host=::1;Port=5433;Database=db;Username=user;Password=password")]
	// percent-encoded characters. A + is a +, as in libpq.
	[InlineData("postgresql://us%40er:p%40s%3As%2F%3F%23%25%3B%22+1@host/my%20db", "Host=host;Database=my db;Username=us@er;Password='p@s:s/?#%;\"+1'")]
	[InlineData("postgresql://user:a:b@host/db", "Host=host;Database=db;Username=user;Password=a:b")]
	// upper case stays in the names, which PostgreSQL compares as they are.
	[InlineData("postgresql://User:PassWord@host/Db", "Host=host;Database=Db;Username=User;Password=PassWord")]
	[InlineData("postgresql://user@host/db?sslmode=disable", "Host=host;Database=db;Username=user;SSL Mode=Disable")]
	[InlineData("postgresql://user@host/db?sslmode=require", "Host=host;Database=db;Username=user;SSL Mode=Require")]
	[InlineData("postgresql://user@host/db?sslmode=verify-ca&sslrootcert=/certs/ca.pem", "Host=host;Database=db;Username=user;SSL Mode=VerifyCA;Root Certificate=/certs/ca.pem")]
	[InlineData("postgresql://user@host/db?sslmode=verify-full&sslrootcert=system", "Host=host;Database=db;Username=user;SSL Mode=VerifyFull")]
	// as in libpq, 1051: system without sslmode is verify-full, require with a file is verify-ca.
	[InlineData("postgresql://user@host/db?sslrootcert=system", "Host=host;Database=db;Username=user;SSL Mode=VerifyFull")]
	[InlineData("postgresql://user@host/db?sslmode=require&sslrootcert=/certs/ca.pem", "Host=host;Database=db;Username=user;SSL Mode=VerifyCA;Root Certificate=/certs/ca.pem")]
	[InlineData("postgresql://user@host/db?sslrootcert=/certs/ca.pem&sslmode=require", "Host=host;Database=db;Username=user;SSL Mode=VerifyCA;Root Certificate=/certs/ca.pem")]
	[InlineData("postgresql://user@host/db?sslmode=require&channel_binding=require", "Host=host;Database=db;Username=user;SSL Mode=Require;Channel Binding=Require")]
	[InlineData("postgresql://user@host/db?sslcert=/c.pem&sslkey=/k.pem&sslpassword=x", "Host=host;Database=db;Username=user;SSL Certificate=/c.pem;SSL Key=/k.pem;SSL Password=x")]
	[InlineData("postgresql://user@host/db?application_name=my%20app&connect_timeout=10&options=-c%20search_path%3Dapp", "Host=host;Database=db;Username=user;Application Name=my app;Timeout=10;Options='-c search_path=app'")]
	public void Uri_is_converted_to_the_connection_string_of_Npgsql(string uri, string expected)
	{
		Assert.True(PostgreSqlUri.IsUri(uri));

		NpgsqlConnectionStringBuilder actual = new(PostgreSqlUri.ToConnectionString(uri));

		// EquivalentTo ignores the order of the keys and compares only those that are set.
		Assert.True(actual.EquivalentTo(new NpgsqlConnectionStringBuilder(expected)), $"{actual.ConnectionString} is not {expected}");
	}

	[Theory]
	[InlineData("Host=host;Database=db")]
	[InlineData("mysql://user@host/db")]
	[InlineData("postgresql:host")]
	public void Other_strings_are_not_a_uri(string value)
	{
		Assert.False(PostgreSqlUri.IsUri(value));
	}

	[Theory]
	[InlineData("postgresql://user@host/db?sslmod=require", "The parameter 'sslmod' of the URI in DBLIVE_CONNECTION is not supported. Supported: application_name,")]
	[InlineData("postgresql://user@host/db?target_session_attrs=read-write", "'target_session_attrs'")]
	// libpq compares the names as they are.
	[InlineData("postgresql://user@host/db?SSLMODE=require", "'SSLMODE'")]
	[InlineData("postgresql://user@host/db?sslmode", "The parameter 'sslmode' of the URI in DBLIVE_CONNECTION has the value ''. It takes disable, allow, prefer, require, verify-ca, verify-full.")]
	[InlineData("postgresql://user@host/db?sslmode=on", "has the value 'on'")]
	[InlineData("postgresql://user@host/db?channel_binding=on", "It takes disable, prefer, require.")]
	[InlineData("postgresql://user@host/db?connect_timeout=5s", "The parameter 'connect_timeout' of the URI in DBLIVE_CONNECTION has the value '5s'.")]
	[InlineData("postgresql://user@host/db?connect_timeout=2000", "0 to 1024")]
	public void Unknown_parameter_or_value_is_an_error_that_names_it(string uri, string message)
	{
		UsageException ex = Assert.Throws<UsageException>(() => PostgreSqlUri.ToConnectionString(uri));

		Assert.Contains(message, ex.Message);
	}

	/// <summary>
	/// 1051: an error in libpq too. With a mode below verify-ca Npgsql checks no certificate, and verify-ca accepts the certificate of any
	/// host from a known authority.
	/// </summary>
	[Theory]
	[InlineData("sslmode=disable&sslrootcert=system", "disable")]
	[InlineData("sslmode=allow&sslrootcert=system", "allow")]
	[InlineData("sslmode=prefer&sslrootcert=system", "prefer")]
	[InlineData("sslmode=require&sslrootcert=system", "require")]
	[InlineData("sslmode=verify-ca&sslrootcert=system", "verify-ca")]
	[InlineData("sslrootcert=system&sslmode=require", "require")]
	public void System_certificates_with_a_weaker_sslmode_are_an_error(string parameters, string sslMode)
	{
		UsageException ex = Assert.Throws<UsageException>(() => PostgreSqlUri.ToConnectionString($"postgresql://user@host/db?{parameters}"));

		Assert.Equal(
			$"The URI in DBLIVE_CONNECTION has sslrootcert=system with sslmode={sslMode}. "
			+ "The certificates of the system go only with sslmode=verify-full: use it, or leave sslmode out.",
			ex.Message
		);
	}

	/// <summary>
	/// A reserved character of the password that is not percent-encoded ends the user, so the rest of the password is read as the host,
	/// the database or a parameter. No error shows it.
	/// </summary>
	[Theory]
	[InlineData("postgresql://user:secret@secret@host/db")]
	[InlineData("postgresql://user:secret/secret@host/db")]
	[InlineData("postgresql://user:12/secret@host/db")]
	[InlineData("postgresql://user:secret?secret=1@host/db")]
	[InlineData("postgresql://user:12?secret=1@host/db")]
	[InlineData("postgresql://user:secret#secret@host/db")]
	[InlineData("postgresql://user:12#secret@host/db")]
	// 1053: the first @ ends the user, so the rest of the password is a parameter, the database or the host.
	[InlineData("postgresql://user:p@ss?secret@host:5432/db")]
	[InlineData("postgresql://user:p@ss?sslmode=secret@host:5432/db")]
	[InlineData("postgresql://user:p@ss/secret@host:5432/db")]
	[InlineData("postgresql://user:p@secret/ss@host:5432/db")]
	[InlineData("postgresql://user:p@ss:secret@host:5432/db")]
	[InlineData("postgresql://user:secret@host1:5432,host2:5432/db")]
	[InlineData("postgresql://user:secret@/db")]
	[InlineData("postgresql:///db")]
	public void Invalid_uri_is_an_error_without_the_password(string uri)
	{
		UsageException ex = Assert.Throws<UsageException>(() => PostgreSqlUri.ToConnectionString(uri));

		Assert.StartsWith("DBLIVE_CONNECTION is not a valid URI.", ex.Message);
		Assert.DoesNotContain("secret", ex.Message);
	}
}
