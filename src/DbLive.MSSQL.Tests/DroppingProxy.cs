using System.Net;
using System.Net.Sockets;
using Microsoft.Data.SqlClient;

namespace DbLive.MSSQL.Tests;

/// <summary>
/// A TCP proxy in front of SQL Server that drops the first connections: a short network failure. The connections after them reach
/// the server. SqlClient does not retry a dropped connection on its own, so each one dropped is one <c>SqlConnection.Open</c> that fails.
/// </summary>
internal sealed class DroppingProxy : IDisposable
{
	private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
	private readonly string _host;
	private readonly int _port;
	private readonly int _connectionsToDrop;
	private int _dropped;

	/// <param name="serverCnnString">The connection string of the server, with the port in it.</param>
	/// <param name="connectionsToDrop">How many connections are dropped, from the first one on.</param>
	public DroppingProxy(string serverCnnString, int connectionsToDrop)
	{
		string[] server = new SqlConnectionStringBuilder(serverCnnString).DataSource.Split(',');
		_host = server[0];
		_port = int.Parse(server[1]);
		_connectionsToDrop = connectionsToDrop;

		_listener.Start();
		_ = AcceptAsync();
	}

	/// <summary>The connections dropped so far.</summary>
	public int Dropped => Volatile.Read(ref _dropped);

	/// <summary>The connection string with the proxy as the server.</summary>
	public string Through(string cnnString) => new SqlConnectionStringBuilder(cnnString)
	{
		DataSource = $"127.0.0.1,{((IPEndPoint)_listener.LocalEndpoint).Port}",

		// SqlClient waits this long before it retries error 4060: 10 seconds by default.
		ConnectRetryInterval = 1
	}.ConnectionString;

	public void Dispose() => _listener.Dispose();

	private async Task AcceptAsync()
	{
		try
		{
			while (true)
			{
				TcpClient client = await _listener.AcceptTcpClientAsync().ConfigureAwait(false);

				if (_dropped < _connectionsToDrop)
				{
					_ = Interlocked.Increment(ref _dropped);
					client.LingerState = new LingerOption(true, 0); // a reset
					client.Dispose();
				}
				else
				{
					_ = ForwardAsync(client);
				}
			}
		}
		catch (Exception e) when (e is SocketException or ObjectDisposedException)
		{
			// the end of the test closed the listener.
		}
	}

	private async Task ForwardAsync(TcpClient client)
	{
		using TcpClient server = new();

		try
		{
			await server.ConnectAsync(_host, _port).ConfigureAwait(false);
			_ = await Task.WhenAny(
				client.GetStream().CopyToAsync(server.GetStream()),
				server.GetStream().CopyToAsync(client.GetStream())
			).ConfigureAwait(false);
		}
		catch (Exception e) when (e is SocketException or IOException)
		{
			// SqlClient gets a closed connection.
		}
		finally
		{
			client.Dispose();
		}
	}
}
