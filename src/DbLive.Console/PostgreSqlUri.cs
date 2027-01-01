using Npgsql;
using System.Text.RegularExpressions;

namespace DbLive.Tool;

/// <summary>
/// The URI of a PostgreSQL database, the usual form outside .NET: <c>postgresql://user:password@host:5432/db?sslmode=require</c>. Npgsql
/// does not read it. Also <c>postgres://</c>, and the form of SQLAlchemy with a driver, <c>postgresql+psycopg://</c>.
/// </summary>
internal static partial class PostgreSqlUri
{
	private const string Variable = CommandLineTool.ConnectionVariable;

	/// <summary>The value of <c>sslrootcert</c> for the certificate store of the system.</summary>
	private const string SystemCertificates = "system";

	private static readonly Dictionary<string, SslMode> SslModes = new(StringComparer.Ordinal)
	{
		["disable"] = SslMode.Disable,
		["allow"] = SslMode.Allow,
		["prefer"] = SslMode.Prefer,
		["require"] = SslMode.Require,
		["verify-ca"] = SslMode.VerifyCA,
		["verify-full"] = SslMode.VerifyFull
	};

	private static readonly Dictionary<string, ChannelBinding> ChannelBindings = new(StringComparer.Ordinal)
	{
		["disable"] = ChannelBinding.Disable,
		["prefer"] = ChannelBinding.Prefer,
		["require"] = ChannelBinding.Require
	};

	/// <summary>The parameters of the URI, with their names in libpq.</summary>
	private static readonly Dictionary<string, Action<NpgsqlConnectionStringBuilder, string>> Parameters = new(StringComparer.Ordinal)
	{
		["application_name"] = (builder, value) => builder.ApplicationName = value,
		["channel_binding"] = (builder, value) => builder.ChannelBinding = OneOf("channel_binding", value, ChannelBindings),
		["connect_timeout"] = (builder, value) => builder.Timeout = Seconds("connect_timeout", value),
		["options"] = (builder, value) => builder.Options = value,
		["sslcert"] = (builder, value) => builder.SslCertificate = value,
		["sslkey"] = (builder, value) => builder.SslKey = value,
		["sslmode"] = (builder, value) => builder.SslMode = OneOf("sslmode", value, SslModes),
		["sslpassword"] = (builder, value) => builder.SslPassword = value,
		["sslrootcert"] = (builder, value) => builder.RootCertificate = value
	};

	public static bool IsUri(string value) => Scheme().IsMatch(value);

	/// <summary>The connection string of Npgsql for the URI.</summary>
	/// <exception cref="UsageException">The URI is not valid, or it has a parameter that is not in <see cref="Parameters"/>.</exception>
	public static string ToConnectionString(string value)
	{
		if (!Uri.TryCreate(value, UriKind.Absolute, out Uri? uri)
			|| uri.Host.Length == 0
			|| uri.Fragment.Length > 0
			// an @ that does not end the user: a character of the password ended the user or the host too early. The rest of the password
			// would be taken for the host, the database or a parameter, and an error would show it.
			|| value.Count(character => character == '@') > (uri.UserInfo.Length > 0 ? 1 : 0))
		{
			throw new UsageException(
				$"{Variable} is not a valid URI. The form is postgresql://user:password@host:5432/database?sslmode=require, with one host. "
				+ "The characters : / ? # [ ] @ % in the user or the password are percent-encoded, @ as %40, and so is an @ in the rest of the URI. "
				+ "The URI is not shown here, because it has the password."
			);
		}

		NpgsqlConnectionStringBuilder builder = new() { Host = uri.IdnHost };

		if (uri.Port > 0) builder.Port = uri.Port;

		string database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/'));
		if (database.Length > 0) builder.Database = database;

		string[] user = uri.UserInfo.Split(':', 2);
		if (user[0].Length > 0) builder.Username = Uri.UnescapeDataString(user[0]);
		if (user.Length == 2) builder.Password = Uri.UnescapeDataString(user[1]);

		foreach (string parameter in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
		{
			string[] pair = parameter.Split('=', 2);
			string name = Uri.UnescapeDataString(pair[0]);

			if (!Parameters.TryGetValue(name, out Action<NpgsqlConnectionStringBuilder, string>? set))
			{
				throw new UsageException(
					$"The parameter '{name}' of the URI in {Variable} is not supported. Supported: {string.Join(", ", Parameters.Keys)}. "
					+ "For another setting use the connection string of Npgsql: Host=...;Database=...;Username=...;Password=..."
				);
			}

			set(builder, pair.Length == 2 ? Uri.UnescapeDataString(pair[1]) : "");
		}

		SetSslModeOfRootCertificate(builder);

		return builder.ConnectionString;
	}

	/// <summary>
	/// The mode that libpq gives to <c>sslrootcert</c>: whoever names the certificates expects the server to be checked against them.
	/// Npgsql checks nothing below <see cref="SslMode.VerifyCA"/>: it ignores the certificates and connects to any server (verified, 1051).
	/// </summary>
	private static void SetSslModeOfRootCertificate(NpgsqlConnectionStringBuilder builder)
	{
		if (builder.RootCertificate != SystemCertificates)
		{
			if (!string.IsNullOrEmpty(builder.RootCertificate) && builder.SslMode == SslMode.Require) builder.SslMode = SslMode.VerifyCA;
			return;
		}

		if (builder.ShouldSerialize("SSL Mode") && builder.SslMode != SslMode.VerifyFull)
		{
			string sslMode = SslModes.Single(mode => mode.Value == builder.SslMode).Key;
			throw new UsageException(
				$"The URI in {Variable} has sslrootcert={SystemCertificates} with sslmode={sslMode}. "
				+ "The certificates of the system go only with sslmode=verify-full: use it, or leave sslmode out."
			);
		}

		builder.SslMode = SslMode.VerifyFull;
		// Npgsql uses the store of the system when no file is named.
		builder.RootCertificate = null;
	}

	private static T OneOf<T>(string parameter, string value, Dictionary<string, T> values) =>
		values.TryGetValue(value, out T? result)
			? result
			: throw new UsageException($"The parameter '{parameter}' of the URI in {Variable} has the value '{value}'. It takes {string.Join(", ", values.Keys)}.");

	private static int Seconds(string parameter, string value) =>
		// the range of Timeout in Npgsql.
		int.TryParse(value, out int seconds) && seconds is >= 0 and <= 1024
			? seconds
			: throw new UsageException($"The parameter '{parameter}' of the URI in {Variable} has the value '{value}'. It takes the seconds, 0 to 1024.");

	[GeneratedRegex(@"^postgres(ql)?(\+\w+)?://", RegexOptions.IgnoreCase)]
	private static partial Regex Scheme();
}
