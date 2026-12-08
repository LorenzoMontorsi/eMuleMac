using System.Buffers.Binary;
using System.Globalization;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace EMule.Ec;

public sealed class EcAuthException(string message) : Exception(message);

/// <summary>
/// A request/response connection to the aMule core (amuled) over the EC protocol.
/// Requests are serialized: one packet out, one packet back.
/// </summary>
public sealed class EcConnection : IAsyncDisposable
{
    private readonly TcpClient _tcp = new() { NoDelay = true };
    private NetworkStream? _stream;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public string ServerVersion { get; private set; } = "";
    public bool IsConnected => _tcp.Connected;

    /// <summary>Connects and authenticates. <paramref name="password"/> is the plain EC password.</summary>
    public async Task ConnectAsync(string host, int port, string password, string clientName, string clientVersion,
        CancellationToken ct = default)
    {
        await _tcp.ConnectAsync(host, port, ct);
        _stream = _tcp.GetStream();

        // 1. login request -> the core answers with a salt
        var login = new EcPacket(ECOpCodes.EC_OP_AUTH_REQ)
            .Add(EcTag.String(ECTagNames.EC_TAG_CLIENT_NAME, clientName))
            .Add(EcTag.String(ECTagNames.EC_TAG_CLIENT_VERSION, clientVersion))
            .Add(EcTag.Int(ECTagNames.EC_TAG_PROTOCOL_VERSION, ProtocolVersion.EC_CURRENT_PROTOCOL_VERSION));
        var reply = await SendAsync(login, ct);
        if (reply.OpCode != ECOpCodes.EC_OP_AUTH_SALT)
            throw new EcAuthException(ErrorText(reply, "Il motore ha rifiutato la connessione"));
        var salt = reply.Tag(ECTagNames.EC_TAG_PASSWD_SALT)?.GetInt() ?? 0;

        // 2. hash = md5( md5(password) + md5(uppercase-hex(salt)) ), as in RemoteConnect.cpp
        var saltHash = Md5Hex(salt.ToString("X", CultureInfo.InvariantCulture));
        var passHash = Md5Hex(Md5Hex(password) + saltHash);
        var auth = new EcPacket(ECOpCodes.EC_OP_AUTH_PASSWD)
            .Add(EcTag.Hash(ECTagNames.EC_TAG_PASSWD_HASH, Convert.FromHexString(passHash)));
        reply = await SendAsync(auth, ct);
        if (reply.OpCode != ECOpCodes.EC_OP_AUTH_OK)
            throw new EcAuthException(ErrorText(reply, "Password del motore errata"));
        ServerVersion = reply.Tag(ECTagNames.EC_TAG_SERVER_VERSION)?.GetString() ?? "";
    }

    public async Task<EcPacket> SendAsync(EcPacket request, CancellationToken ct = default)
    {
        if (_stream is null) throw new InvalidOperationException("not connected");
        await _lock.WaitAsync(ct);
        try
        {
            await _stream.WriteAsync(request.Serialize(), ct);

            var header = new byte[8];
            await _stream.ReadExactlyAsync(header, ct);
            var flags = BinaryPrimitives.ReadUInt32BigEndian(header);
            var len = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(4));
            if (len > 256 * 1024 * 1024) throw new InvalidDataException("EC packet too big");
            var payload = new byte[len];
            await _stream.ReadExactlyAsync(payload, ct);
            return EcPacket.Parse(flags, payload);
        }
        finally
        {
            _lock.Release();
        }
    }

    private static string ErrorText(EcPacket reply, string fallback) =>
        reply.Tag(ECTagNames.EC_TAG_STRING)?.GetString() is { Length: > 0 } s ? s : fallback;

    public static string Md5Hex(string s) =>
        Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(s))).ToLowerInvariant();

    public ValueTask DisposeAsync()
    {
        _tcp.Dispose();
        _lock.Dispose();
        return ValueTask.CompletedTask;
    }
}
