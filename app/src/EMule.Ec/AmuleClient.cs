namespace EMule.Ec;

public enum SearchKind : uint
{
    Local = 0,   // EC_SEARCH_LOCAL: current server only
    Global = 1,  // EC_SEARCH_GLOBAL: all servers
    Kad = 2,     // EC_SEARCH_KAD
}

public sealed record ConnectionStatus(
    bool Ed2kConnected, bool Ed2kConnecting, bool KadConnected, bool KadRunning, bool KadFirewalled,
    uint Ed2kId, string ServerName, string ServerAddress, ulong DownloadSpeed, ulong UploadSpeed)
{
    public ulong Ed2kUsers { get; init; }
    public ulong Ed2kFiles { get; init; }
    public ulong KadUsers { get; init; }
    public ulong KadFiles { get; init; }
    public ulong KadNodes { get; init; }
    public ulong UploadQueueLength { get; init; }
    public ulong FoundSources { get; init; }
    public ulong SharedFileCount { get; init; }
    public ulong TotalSent { get; init; }
    public ulong TotalReceived { get; init; }
    public ulong UploadLimit { get; init; }
    public ulong DownloadLimit { get; init; }
    public ulong UpOverhead { get; init; }
    public ulong DownOverhead { get; init; }
    public bool KadFirewalledUdp { get; init; }
    public string KadIp { get; init; } = "";
    public ulong KadIndexedSources { get; init; }
    public ulong KadIndexedKeywords { get; init; }
    /// <summary>Log lines the core produced since the previous status request.</summary>
    public IReadOnlyList<string> NewLogLines { get; init; } = Array.Empty<string>();

    public const uint HighestLowId = 16777216;
    public bool HighId => Ed2kConnected && Ed2kId >= HighestLowId;
}

public sealed record SearchResult(byte[] Hash, string Name, ulong Size, uint Sources, uint CompleteSources,
    bool AlreadyDownloading)
{
    public string HashHex => Convert.ToHexString(Hash).ToLowerInvariant();
}

public enum DownloadState
{
    Ready = 0, Empty = 1, WaitingForHash = 2, Hashing = 3, Error = 4, Insufficient = 5,
    Unknown = 6, Paused = 7, Completing = 8, Complete = 9, Allocating = 10,
}

/// <summary>File priorities as the core numbers them; Auto is reported as priority + 10.</summary>
public enum FilePriority : byte
{
    Low = 0, Normal = 1, High = 2, VeryHigh = 3, VeryLow = 4, Auto = 5, PowerShare = 6,
}

public sealed record Download(byte[] Hash, string Name, ulong Size, ulong Done, ulong Speed,
    uint Sources, uint TransferringSources, DownloadState State, bool Stopped)
{
    public ulong Transferred { get; init; }
    public uint NotCurrentSources { get; init; }
    public uint A4afSources { get; init; }
    public uint AvailableParts { get; init; }
    public byte RawPriority { get; init; }
    public bool AutoPriority => RawPriority >= 10;
    public FilePriority Priority => (FilePriority)(RawPriority >= 10 ? RawPriority - 10 : RawPriority);
    public long LastSeenComplete { get; init; }
    public long LastReceived { get; init; }
    public string Ed2kLink { get; init; } = "";
    public uint PartCount => Size == 0 ? 0 : (uint)((Size + 9728000 - 1) / 9728000);

    public string HashHex => Convert.ToHexString(Hash).ToLowerInvariant();
    public double Progress => Size == 0 ? 0 : (double)Done / Size;
}

public sealed record SharedFile(byte[] Hash, string Name, string Path, ulong Size)
{
    public string HashHex => Convert.ToHexString(Hash).ToLowerInvariant();
    public byte RawPriority { get; init; }
    public bool AutoPriority => RawPriority >= 10;
    public FilePriority Priority => (FilePriority)(RawPriority >= 10 ? RawPriority - 10 : RawPriority);
    public ulong Requests { get; init; }
    public ulong RequestsAll { get; init; }
    public ulong Accepts { get; init; }
    public ulong AcceptsAll { get; init; }
    public ulong Transferred { get; init; }
    public ulong TransferredAll { get; init; }
    public ulong CompleteSources { get; init; }
    public ulong OnQueue { get; init; }
    public string Ed2kLink { get; init; } = "";
}

public sealed record ServerInfo(System.Net.IPEndPoint Address, string Name)
{
    public string Description { get; init; } = "";
    public string Version { get; init; } = "";
    public ulong Ping { get; init; }
    public ulong Users { get; init; }
    public ulong MaxUsers { get; init; }
    public ulong Files { get; init; }
    public ulong Failed { get; init; }
    public bool Static { get; init; }
    /// <summary>0 normal, 1 high, 2 low (Server.h).</summary>
    public ulong Priority { get; init; }
}

public sealed record UploadClient(uint Id, string UserName, string FileName)
{
    public string Software { get; init; } = "";
    public string Address { get; init; } = "";
    public ulong Speed { get; init; }
    public ulong SessionUp { get; init; }
    public ulong UploadTotal { get; init; }
    public ulong DownloadTotal { get; init; }
    public ulong Score { get; init; }
}

/// <summary>One node of the core's statistics tree: an English label with printf-style slots.</summary>
public sealed record StatNode(string Label, IReadOnlyList<StatValue> Values, IReadOnlyList<StatNode> Children);

/// <summary>A value for one slot of a stat label; <see cref="Extra"/> is the "(…)" that follows it.</summary>
public sealed record StatValue(uint Type, ulong Int, double Double, string Text, StatValue? Extra);

public sealed record Preferences
{
    public string Nick { get; set; } = "";
    public ulong MaxUpload { get; set; }
    public ulong MaxDownload { get; set; }
    public ulong UploadCapacity { get; set; }
    public ulong DownloadCapacity { get; set; }
    public ulong SlotAllocation { get; set; }
    public ulong TcpPort { get; set; }
    public ulong UdpPort { get; set; }
    public bool UdpDisabled { get; set; }
    public ulong MaxSourcesPerFile { get; set; }
    public ulong MaxConnections { get; set; }
    public bool AutoConnect { get; set; }
    public bool Reconnect { get; set; }
    public bool Ed2k { get; set; }
    public bool Kad { get; set; }
    public string IncomingDir { get; set; } = "";
    public string TempDir { get; set; } = "";
    public List<string> SharedDirs { get; set; } = new();
}

/// <summary>High level operations on the aMule core: the handful an eMule user needs.</summary>
public sealed class AmuleClient(EcConnection ec)
{
    public EcConnection Connection => ec;

    // ---- network ---------------------------------------------------------------------

    public async Task<ConnectionStatus> GetStatusAsync(CancellationToken ct = default)
    {
        var reply = await ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_STAT_REQ)
            .Add(EcTag.Int(ECTagNames.EC_TAG_DETAIL_LEVEL, EC_DETAIL_LEVEL.EC_DETAIL_FULL)), ct);

        var conn = reply.Tag(ECTagNames.EC_TAG_CONNSTATE);
        var flags = conn?.GetInt() ?? 0;
        var server = conn?.Child(ECTagNames.EC_TAG_SERVER);
        return new ConnectionStatus(
            Ed2kConnected: (flags & 0x01) != 0,
            Ed2kConnecting: (flags & 0x02) != 0,
            KadConnected: (flags & 0x04) != 0,
            KadFirewalled: (flags & 0x08) != 0,
            KadRunning: (flags & 0x10) != 0,
            Ed2kId: (uint)(conn?.ChildInt(ECTagNames.EC_TAG_ED2K_ID) ?? 0),
            ServerName: server?.ChildString(ECTagNames.EC_TAG_SERVER_NAME) ?? "",
            ServerAddress: server?.GetIPv4()?.ToString() ?? "",
            DownloadSpeed: reply.Tag(ECTagNames.EC_TAG_STATS_DL_SPEED)?.GetInt() ?? 0,
            UploadSpeed: reply.Tag(ECTagNames.EC_TAG_STATS_UL_SPEED)?.GetInt() ?? 0)
        {
            Ed2kUsers = Int(ECTagNames.EC_TAG_STATS_ED2K_USERS),
            Ed2kFiles = Int(ECTagNames.EC_TAG_STATS_ED2K_FILES),
            KadUsers = Int(ECTagNames.EC_TAG_STATS_KAD_USERS),
            KadFiles = Int(ECTagNames.EC_TAG_STATS_KAD_FILES),
            KadNodes = Int(ECTagNames.EC_TAG_STATS_KAD_NODES),
            UploadQueueLength = Int(ECTagNames.EC_TAG_STATS_UL_QUEUE_LEN),
            FoundSources = Int(ECTagNames.EC_TAG_STATS_TOTAL_SRC_COUNT),
            SharedFileCount = Int(ECTagNames.EC_TAG_STATS_SHARED_FILE_COUNT),
            TotalSent = Int(ECTagNames.EC_TAG_STATS_TOTAL_SENT_BYTES),
            TotalReceived = Int(ECTagNames.EC_TAG_STATS_TOTAL_RECEIVED_BYTES),
            UploadLimit = Int(ECTagNames.EC_TAG_STATS_UL_SPEED_LIMIT),
            DownloadLimit = Int(ECTagNames.EC_TAG_STATS_DL_SPEED_LIMIT),
            UpOverhead = Int(ECTagNames.EC_TAG_STATS_UP_OVERHEAD),
            DownOverhead = Int(ECTagNames.EC_TAG_STATS_DOWN_OVERHEAD),
            KadFirewalledUdp = Int(ECTagNames.EC_TAG_STATS_KAD_FIREWALLED_UDP) != 0,
            KadIp = reply.Tag(ECTagNames.EC_TAG_STATS_KAD_IP_ADDRESS) is { } ip
                ? new System.Net.IPAddress(BitConverter.GetBytes((uint)ip.GetInt())).ToString() : "",
            KadIndexedSources = Int(ECTagNames.EC_TAG_STATS_KAD_INDEXED_SOURCES),
            KadIndexedKeywords = Int(ECTagNames.EC_TAG_STATS_KAD_INDEXED_KEYWORDS),
            NewLogLines = reply.Tag(ECTagNames.EC_TAG_STATS_LOGGER_MESSAGE)?.Children
                .Select(c => c.GetString()).ToList() ?? (IReadOnlyList<string>)Array.Empty<string>(),
        };

        ulong Int(ushort name) => reply.Tag(name)?.GetInt() ?? 0;
    }

    public async Task<IReadOnlyList<ServerInfo>> GetServersAsync(CancellationToken ct = default)
    {
        var reply = await ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_GET_SERVER_LIST)
            .Add(EcTag.Int(ECTagNames.EC_TAG_DETAIL_LEVEL, EC_DETAIL_LEVEL.EC_DETAIL_FULL)), ct);
        return reply.TagsNamed(ECTagNames.EC_TAG_SERVER)
            .Where(t => t.GetIPv4() is not null)
            .Select(t => new ServerInfo(t.GetIPv4()!, t.ChildString(ECTagNames.EC_TAG_SERVER_NAME))
            {
                Description = t.ChildString(ECTagNames.EC_TAG_SERVER_DESC),
                Version = t.ChildString(ECTagNames.EC_TAG_SERVER_VERSION),
                Ping = t.ChildInt(ECTagNames.EC_TAG_SERVER_PING),
                Users = t.ChildInt(ECTagNames.EC_TAG_SERVER_USERS),
                MaxUsers = t.ChildInt(ECTagNames.EC_TAG_SERVER_USERS_MAX),
                Files = t.ChildInt(ECTagNames.EC_TAG_SERVER_FILES),
                Failed = t.ChildInt(ECTagNames.EC_TAG_SERVER_FAILED),
                Static = t.ChildInt(ECTagNames.EC_TAG_SERVER_STATIC) != 0,
                Priority = t.ChildInt(ECTagNames.EC_TAG_SERVER_PRIO),
            })
            .ToList();
    }

    private static EcTag ServerTag(System.Net.IPEndPoint ep)
    {
        var data = new byte[6];
        ep.Address.MapToIPv4().GetAddressBytes().CopyTo(data, 0);
        data[4] = (byte)(ep.Port >> 8);
        data[5] = (byte)ep.Port;
        return new EcTag(ECTagNames.EC_TAG_SERVER, EcTagType.IPv4, data);
    }

    public Task ConnectToServerAsync(ServerInfo s, CancellationToken ct = default) =>
        ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_SERVER_CONNECT).Add(ServerTag(s.Address)), ct);

    public Task ConnectEd2kAsync(CancellationToken ct = default) =>
        ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_SERVER_CONNECT), ct);

    public Task DisconnectEd2kAsync(CancellationToken ct = default) =>
        ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_SERVER_DISCONNECT), ct);

    public Task RemoveServerAsync(ServerInfo s, CancellationToken ct = default) =>
        ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_SERVER_REMOVE).Add(ServerTag(s.Address)), ct);

    /// <summary>Adds a server ("ip:port"). Returns null on success, otherwise the error.</summary>
    public async Task<string?> AddServerAsync(string address, string name, CancellationToken ct = default)
    {
        var reply = await ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_SERVER_ADD)
            .Add(EcTag.String(ECTagNames.EC_TAG_SERVER_ADDRESS, address))
            .Add(EcTag.String(ECTagNames.EC_TAG_SERVER_NAME, name)), ct);
        return reply.OpCode == ECOpCodes.EC_OP_FAILED
            ? reply.Tag(ECTagNames.EC_TAG_STRING)?.GetString() ?? "Server non aggiunto"
            : null;
    }

    public Task StartKadAsync(CancellationToken ct = default) =>
        ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_KAD_START), ct);

    public Task StopKadAsync(CancellationToken ct = default) =>
        ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_KAD_STOP), ct);

    public Task BootstrapKadAsync(System.Net.IPAddress ip, ushort port, CancellationToken ct = default)
    {
        var b = ip.MapToIPv4().GetAddressBytes();
        // the core takes the address as a host-order integer, first octet in the high byte
        var value = ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
        return ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_KAD_BOOTSTRAP_FROM_IP)
            .Add(new EcTag(ECTagNames.EC_TAG_BOOTSTRAP_IP, EcTagType.UInt32,
                [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value]))
            .Add(EcTag.Int(ECTagNames.EC_TAG_BOOTSTRAP_PORT, port)), ct);
    }

    // ---- log -------------------------------------------------------------------------

    public async Task<string> GetLogAsync(CancellationToken ct = default) =>
        (await ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_GET_LOG), ct)).Tag(ECTagNames.EC_TAG_STRING)?.GetString() ?? "";

    public async Task<string> GetServerInfoAsync(CancellationToken ct = default) =>
        (await ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_GET_SERVERINFO), ct)).Tag(ECTagNames.EC_TAG_STRING)?.GetString() ?? "";

    public Task ResetLogAsync(CancellationToken ct = default) =>
        ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_RESET_LOG), ct);

    public Task ClearServerInfoAsync(CancellationToken ct = default) =>
        ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_CLEAR_SERVERINFO), ct);

    // ---- statistics ------------------------------------------------------------------

    public async Task<StatNode?> GetStatsTreeAsync(uint maxChildren = 15, CancellationToken ct = default)
    {
        var reply = await ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_GET_STATSTREE)
            .Add(EcTag.Int(ECTagNames.EC_TAG_STATTREE_CAPPING, maxChildren)), ct);
        var root = reply.Tag(ECTagNames.EC_TAG_STATTREE_NODE);
        return root is null ? null : ParseStatNode(root);
    }

    private static StatNode ParseStatNode(EcTag t) => new(
        t.GetString(),
        t.ChildrenNamed(ECTagNames.EC_TAG_STAT_NODE_VALUE).Select(ParseStatValue).ToList(),
        t.ChildrenNamed(ECTagNames.EC_TAG_STATTREE_NODE).Select(ParseStatNode).ToList());

    private static StatValue ParseStatValue(EcTag t)
    {
        var type = (uint)t.ChildInt(ECTagNames.EC_TAG_STAT_VALUE_TYPE, EC_STATTREE_NODE_VALUE_TYPE.EC_VALUE_INTEGER);
        var extra = t.Child(ECTagNames.EC_TAG_STAT_NODE_VALUE);
        var isText = t.Type is EcTagType.String or EcTagType.Double;
        return new StatValue(type, isText ? 0 : t.GetInt(), isText ? t.GetDouble() : t.GetInt(),
            isText ? t.GetString() : "", extra is null ? null : ParseStatValue(extra));
    }

    // ---- preferences -----------------------------------------------------------------

    public async Task<Preferences> GetPreferencesAsync(CancellationToken ct = default)
    {
        var reply = await ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_GET_PREFERENCES)
            .Add(EcTag.Int(ECTagNames.EC_TAG_SELECT_PREFS,
                EcPrefs.EC_PREFS_GENERAL | EcPrefs.EC_PREFS_CONNECTIONS | EcPrefs.EC_PREFS_DIRECTORIES)), ct);
        var p = new Preferences();
        if (reply.Tag(ECTagNames.EC_TAG_PREFS_GENERAL) is { } g)
            p.Nick = g.ChildString(ECTagNames.EC_TAG_USER_NICK);
        if (reply.Tag(ECTagNames.EC_TAG_PREFS_CONNECTIONS) is { } c)
        {
            p.UploadCapacity = c.ChildInt(ECTagNames.EC_TAG_CONN_UL_CAP);
            p.DownloadCapacity = c.ChildInt(ECTagNames.EC_TAG_CONN_DL_CAP);
            p.MaxUpload = c.ChildInt(ECTagNames.EC_TAG_CONN_MAX_UL);
            p.MaxDownload = c.ChildInt(ECTagNames.EC_TAG_CONN_MAX_DL);
            p.SlotAllocation = c.ChildInt(ECTagNames.EC_TAG_CONN_SLOT_ALLOCATION);
            p.TcpPort = c.ChildInt(ECTagNames.EC_TAG_CONN_TCP_PORT);
            p.UdpPort = c.ChildInt(ECTagNames.EC_TAG_CONN_UDP_PORT);
            p.UdpDisabled = c.Child(ECTagNames.EC_TAG_CONN_UDP_DISABLE) is not null;
            p.MaxSourcesPerFile = c.ChildInt(ECTagNames.EC_TAG_CONN_MAX_FILE_SOURCES);
            p.MaxConnections = c.ChildInt(ECTagNames.EC_TAG_CONN_MAX_CONN);
            p.AutoConnect = c.Child(ECTagNames.EC_TAG_CONN_AUTOCONNECT) is not null;
            p.Reconnect = c.Child(ECTagNames.EC_TAG_CONN_RECONNECT) is not null;
            p.Ed2k = c.Child(ECTagNames.EC_TAG_NETWORK_ED2K) is not null;
            p.Kad = c.Child(ECTagNames.EC_TAG_NETWORK_KADEMLIA) is not null;
        }
        if (reply.Tag(ECTagNames.EC_TAG_PREFS_DIRECTORIES) is { } d)
        {
            p.IncomingDir = d.ChildString(ECTagNames.EC_TAG_DIRECTORIES_INCOMING);
            p.TempDir = d.ChildString(ECTagNames.EC_TAG_DIRECTORIES_TEMP);
            p.SharedDirs = d.Child(ECTagNames.EC_TAG_DIRECTORIES_SHARED)?.Children
                .Select(s => s.GetString()).ToList() ?? new();
        }
        return p;
    }

    /// <summary>
    /// Saves preferences. Sent below EC_DETAIL_FULL, so for every boolean the core reads
    /// "tag present" as true and "tag absent" as false (ApplyBoolean in ECSpecialMuleTags.cpp).
    /// </summary>
    public Task SetPreferencesAsync(Preferences p, CancellationToken ct = default)
    {
        var general = EcTag.Empty(ECTagNames.EC_TAG_PREFS_GENERAL)
            .Add(EcTag.String(ECTagNames.EC_TAG_USER_NICK, p.Nick));
        var conn = EcTag.Empty(ECTagNames.EC_TAG_PREFS_CONNECTIONS)
            .Add(EcTag.Int(ECTagNames.EC_TAG_CONN_UL_CAP, p.UploadCapacity))
            .Add(EcTag.Int(ECTagNames.EC_TAG_CONN_DL_CAP, p.DownloadCapacity))
            .Add(EcTag.Int(ECTagNames.EC_TAG_CONN_MAX_UL, p.MaxUpload))
            .Add(EcTag.Int(ECTagNames.EC_TAG_CONN_MAX_DL, p.MaxDownload))
            .Add(EcTag.Int(ECTagNames.EC_TAG_CONN_SLOT_ALLOCATION, p.SlotAllocation))
            .Add(EcTag.Int(ECTagNames.EC_TAG_CONN_TCP_PORT, p.TcpPort))
            .Add(EcTag.Int(ECTagNames.EC_TAG_CONN_UDP_PORT, p.UdpPort))
            .Add(EcTag.Int(ECTagNames.EC_TAG_CONN_MAX_FILE_SOURCES, p.MaxSourcesPerFile))
            .Add(EcTag.Int(ECTagNames.EC_TAG_CONN_MAX_CONN, p.MaxConnections));
        if (p.UdpDisabled) conn.Add(EcTag.Empty(ECTagNames.EC_TAG_CONN_UDP_DISABLE));
        if (p.AutoConnect) conn.Add(EcTag.Empty(ECTagNames.EC_TAG_CONN_AUTOCONNECT));
        if (p.Reconnect) conn.Add(EcTag.Empty(ECTagNames.EC_TAG_CONN_RECONNECT));
        if (p.Ed2k) conn.Add(EcTag.Empty(ECTagNames.EC_TAG_NETWORK_ED2K));
        if (p.Kad) conn.Add(EcTag.Empty(ECTagNames.EC_TAG_NETWORK_KADEMLIA));
        var shared = EcTag.Int(ECTagNames.EC_TAG_DIRECTORIES_SHARED, (ulong)p.SharedDirs.Count);
        foreach (var dir in p.SharedDirs) shared.Add(EcTag.String(ECTagNames.EC_TAG_STRING, dir));
        var dirs = EcTag.Empty(ECTagNames.EC_TAG_PREFS_DIRECTORIES).Add(shared);
        return ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_SET_PREFERENCES)
            .Add(EcTag.Int(ECTagNames.EC_TAG_DETAIL_LEVEL, EC_DETAIL_LEVEL.EC_DETAIL_CMD))
            .Add(general).Add(conn).Add(dirs), ct);
    }

    /// <summary>Connects to eD2k (any server) and Kad, like eMule's "Connect" button.</summary>
    public Task ConnectAsync(CancellationToken ct = default) =>
        ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_CONNECT), ct);

    public Task DisconnectAsync(CancellationToken ct = default) =>
        ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_DISCONNECT), ct);

    public Task UpdateServerListAsync(string url, CancellationToken ct = default) =>
        ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_SERVER_UPDATE_FROM_URL)
            .Add(EcTag.String(ECTagNames.EC_TAG_SERVERS_UPDATE_URL, url)), ct);

    public Task UpdateKadNodesAsync(string url, CancellationToken ct = default) =>
        ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_KAD_UPDATE_FROM_URL)
            .Add(EcTag.String(ECTagNames.EC_TAG_KADEMLIA_UPDATE_URL, url)), ct);

    public async Task<int> GetServerCountAsync(CancellationToken ct = default)
    {
        var reply = await ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_GET_SERVER_LIST)
            .Add(EcTag.Int(ECTagNames.EC_TAG_DETAIL_LEVEL, EC_DETAIL_LEVEL.EC_DETAIL_CMD)), ct);
        return reply.TagsNamed(ECTagNames.EC_TAG_SERVER).Count();
    }

    // ---- search ----------------------------------------------------------------------

    /// <summary>Starts a search. Returns null on success, otherwise the core's error message.</summary>
    public async Task<string?> StartSearchAsync(string text, SearchKind kind, string fileType = "",
        string extension = "", ulong minSize = 0, ulong maxSize = 0, uint availability = 0,
        CancellationToken ct = default)
    {
        // the core reads the search type with GetInt(), which accepts any integer width
        var search = EcTag.Int(ECTagNames.EC_TAG_SEARCH_TYPE, (uint)kind)
            .Add(EcTag.String(ECTagNames.EC_TAG_SEARCH_NAME, text))
            .Add(EcTag.String(ECTagNames.EC_TAG_SEARCH_FILE_TYPE, fileType));
        if (extension.Length > 0) search.Children.Add(EcTag.String(ECTagNames.EC_TAG_SEARCH_EXTENSION, extension));
        if (minSize > 0) search.Children.Add(EcTag.Int(ECTagNames.EC_TAG_SEARCH_MIN_SIZE, minSize));
        if (maxSize > 0) search.Children.Add(EcTag.Int(ECTagNames.EC_TAG_SEARCH_MAX_SIZE, maxSize));
        if (availability > 0) search.Children.Add(EcTag.Int(ECTagNames.EC_TAG_SEARCH_AVAILABILITY, availability));

        var reply = await ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_SEARCH_START).Add(search), ct);
        return reply.OpCode == ECOpCodes.EC_OP_STRINGS
            ? null
            : reply.Tag(ECTagNames.EC_TAG_STRING)?.GetString() ?? "Ricerca non riuscita";
    }

    public Task StopSearchAsync(CancellationToken ct = default) =>
        ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_SEARCH_STOP), ct);

    /// <summary>Search progress in percent (0–100); Kad/global searches report progress, local ones 0xFFFF when done.</summary>
    public async Task<uint> GetSearchProgressAsync(CancellationToken ct = default)
    {
        var reply = await ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_SEARCH_PROGRESS), ct);
        return (uint)(reply.Tag(ECTagNames.EC_TAG_SEARCH_STATUS)?.GetInt() ?? 0);
    }

    public async Task<IReadOnlyList<SearchResult>> GetSearchResultsAsync(CancellationToken ct = default)
    {
        var reply = await ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_SEARCH_RESULTS)
            .Add(EcTag.Int(ECTagNames.EC_TAG_DETAIL_LEVEL, EC_DETAIL_LEVEL.EC_DETAIL_FULL)), ct);
        return reply.TagsNamed(ECTagNames.EC_TAG_SEARCHFILE)
            .Where(t => t.Child(ECTagNames.EC_TAG_SEARCH_PARENT) is null) // only top-level results
            .Select(t => new SearchResult(
                Hash: t.Child(ECTagNames.EC_TAG_PARTFILE_HASH)?.GetHash() ?? new byte[16],
                Name: t.ChildString(ECTagNames.EC_TAG_PARTFILE_NAME),
                Size: t.ChildInt(ECTagNames.EC_TAG_PARTFILE_SIZE_FULL),
                Sources: (uint)t.ChildInt(ECTagNames.EC_TAG_PARTFILE_SOURCE_COUNT),
                CompleteSources: (uint)t.ChildInt(ECTagNames.EC_TAG_PARTFILE_SOURCE_COUNT_XFER),
                AlreadyDownloading: t.ChildInt(ECTagNames.EC_TAG_PARTFILE_STATUS) != 0))
            .ToList();
    }

    public Task DownloadAsync(SearchResult result, CancellationToken ct = default) =>
        ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_DOWNLOAD_SEARCH_RESULT)
            .Add(EcTag.Hash(ECTagNames.EC_TAG_PARTFILE, result.Hash)
                .Add(EcTag.Int(ECTagNames.EC_TAG_PARTFILE_CAT, 0))), ct);

    /// <summary>Adds an ed2k:// link. Returns null on success, otherwise the error.</summary>
    public async Task<string?> AddLinkAsync(string link, CancellationToken ct = default)
    {
        var reply = await ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_ADD_LINK)
            .Add(EcTag.String(ECTagNames.EC_TAG_STRING, link.Trim())), ct);
        return reply.OpCode == ECOpCodes.EC_OP_FAILED
            ? reply.Tag(ECTagNames.EC_TAG_STRING)?.GetString() ?? "Link non valido"
            : null;
    }

    // ---- transfers -----------------------------------------------------------------------

    public async Task<IReadOnlyList<Download>> GetDownloadsAsync(CancellationToken ct = default)
    {
        var reply = await ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_GET_DLOAD_QUEUE)
            .Add(EcTag.Int(ECTagNames.EC_TAG_DETAIL_LEVEL, EC_DETAIL_LEVEL.EC_DETAIL_FULL)), ct);
        return reply.TagsNamed(ECTagNames.EC_TAG_PARTFILE)
            .Select(t => new Download(
                Hash: t.Child(ECTagNames.EC_TAG_PARTFILE_HASH)?.GetHash() ?? new byte[16],
                Name: t.ChildString(ECTagNames.EC_TAG_PARTFILE_NAME),
                Size: t.ChildInt(ECTagNames.EC_TAG_PARTFILE_SIZE_FULL),
                Done: t.ChildInt(ECTagNames.EC_TAG_PARTFILE_SIZE_DONE),
                Speed: t.ChildInt(ECTagNames.EC_TAG_PARTFILE_SPEED),
                Sources: (uint)t.ChildInt(ECTagNames.EC_TAG_PARTFILE_SOURCE_COUNT),
                TransferringSources: (uint)t.ChildInt(ECTagNames.EC_TAG_PARTFILE_SOURCE_COUNT_XFER),
                State: (DownloadState)t.ChildInt(ECTagNames.EC_TAG_PARTFILE_STATUS),
                Stopped: t.ChildInt(ECTagNames.EC_TAG_PARTFILE_STOPPED) != 0)
            {
                Transferred = t.ChildInt(ECTagNames.EC_TAG_PARTFILE_SIZE_XFER),
                NotCurrentSources = (uint)t.ChildInt(ECTagNames.EC_TAG_PARTFILE_SOURCE_COUNT_NOT_CURRENT),
                A4afSources = (uint)t.ChildInt(ECTagNames.EC_TAG_PARTFILE_SOURCE_COUNT_A4AF),
                AvailableParts = (uint)t.ChildInt(ECTagNames.EC_TAG_PARTFILE_AVAILABLE_PARTS),
                RawPriority = (byte)t.ChildInt(ECTagNames.EC_TAG_PARTFILE_PRIO, 1),
                LastSeenComplete = (long)t.ChildInt(ECTagNames.EC_TAG_PARTFILE_LAST_SEEN_COMP),
                LastReceived = (long)t.ChildInt(ECTagNames.EC_TAG_PARTFILE_LAST_RECV),
                Ed2kLink = t.ChildString(ECTagNames.EC_TAG_PARTFILE_ED2K_LINK),
            })
            .ToList();
    }

    public async Task<IReadOnlyList<SharedFile>> GetSharedFilesAsync(CancellationToken ct = default)
    {
        var reply = await ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_GET_SHARED_FILES)
            .Add(EcTag.Int(ECTagNames.EC_TAG_DETAIL_LEVEL, EC_DETAIL_LEVEL.EC_DETAIL_FULL)), ct);
        return reply.TagsNamed(ECTagNames.EC_TAG_KNOWNFILE)
            .Select(t => new SharedFile(
                Hash: t.Child(ECTagNames.EC_TAG_PARTFILE_HASH)?.GetHash() ?? new byte[16],
                Name: t.ChildString(ECTagNames.EC_TAG_PARTFILE_NAME),
                Path: t.ChildString(ECTagNames.EC_TAG_KNOWNFILE_FILENAME),
                Size: t.ChildInt(ECTagNames.EC_TAG_PARTFILE_SIZE_FULL))
            {
                RawPriority = (byte)t.ChildInt(ECTagNames.EC_TAG_KNOWNFILE_PRIO, 1),
                Requests = t.ChildInt(ECTagNames.EC_TAG_KNOWNFILE_REQ_COUNT),
                RequestsAll = t.ChildInt(ECTagNames.EC_TAG_KNOWNFILE_REQ_COUNT_ALL),
                Accepts = t.ChildInt(ECTagNames.EC_TAG_KNOWNFILE_ACCEPT_COUNT),
                AcceptsAll = t.ChildInt(ECTagNames.EC_TAG_KNOWNFILE_ACCEPT_COUNT_ALL),
                Transferred = t.ChildInt(ECTagNames.EC_TAG_KNOWNFILE_XFERRED),
                TransferredAll = t.ChildInt(ECTagNames.EC_TAG_KNOWNFILE_XFERRED_ALL),
                CompleteSources = t.ChildInt(ECTagNames.EC_TAG_KNOWNFILE_COMPLETE_SOURCES),
                OnQueue = t.ChildInt(ECTagNames.EC_TAG_KNOWNFILE_ON_QUEUE),
                Ed2kLink = t.ChildString(ECTagNames.EC_TAG_PARTFILE_ED2K_LINK),
            })
            .ToList();
    }

    public Task ReloadSharedFilesAsync(CancellationToken ct = default) =>
        ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_SHAREDFILES_RELOAD), ct);

    public Task SetSharedPriorityAsync(SharedFile f, FilePriority prio, CancellationToken ct = default) =>
        ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_SHARED_SET_PRIO)
            .Add(EcTag.Hash(ECTagNames.EC_TAG_KNOWNFILE, f.Hash).Add(EcTag.Int(ECTagNames.EC_TAG_KNOWNFILE_PRIO, (ulong)prio))), ct);

    public async Task<IReadOnlyList<UploadClient>> GetUploadsAsync(CancellationToken ct = default)
    {
        var reply = await ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_GET_ULOAD_QUEUE)
            .Add(EcTag.Int(ECTagNames.EC_TAG_DETAIL_LEVEL, EC_DETAIL_LEVEL.EC_DETAIL_FULL)), ct);
        return reply.TagsNamed(ECTagNames.EC_TAG_CLIENT)
            .Select(t =>
            {
                var ip = (uint)t.ChildInt(ECTagNames.EC_TAG_CLIENT_USER_IP);
                var soft = t.ChildString(ECTagNames.EC_TAG_CLIENT_SOFT_VER_STR);
                return new UploadClient((uint)t.GetInt(), t.ChildString(ECTagNames.EC_TAG_CLIENT_NAME),
                    t.ChildString(ECTagNames.EC_TAG_PARTFILE_NAME))
                {
                    Software = soft,
                    // the core keeps client IPs in network byte order inside a uint32
                    Address = $"{ip & 0xFF}.{(ip >> 8) & 0xFF}.{(ip >> 16) & 0xFF}.{ip >> 24}",
                    Speed = t.ChildInt(ECTagNames.EC_TAG_CLIENT_UP_SPEED),
                    SessionUp = t.ChildInt(ECTagNames.EC_TAG_CLIENT_UPLOAD_SESSION),
                    UploadTotal = t.ChildInt(ECTagNames.EC_TAG_CLIENT_UPLOAD_TOTAL),
                    DownloadTotal = t.ChildInt(ECTagNames.EC_TAG_CLIENT_DOWNLOAD_TOTAL),
                    Score = t.ChildInt(ECTagNames.EC_TAG_CLIENT_SCORE),
                };
            })
            .ToList();
    }

    private Task PartFileCommandAsync(byte op, Download d, CancellationToken ct) =>
        ec.SendAsync(new EcPacket(op).Add(EcTag.Hash(ECTagNames.EC_TAG_PARTFILE, d.Hash)), ct);

    public Task PauseAsync(Download d, CancellationToken ct = default) =>
        PartFileCommandAsync(ECOpCodes.EC_OP_PARTFILE_PAUSE, d, ct);

    public Task ResumeAsync(Download d, CancellationToken ct = default) =>
        PartFileCommandAsync(ECOpCodes.EC_OP_PARTFILE_RESUME, d, ct);

    public Task StopAsync(Download d, CancellationToken ct = default) =>
        PartFileCommandAsync(ECOpCodes.EC_OP_PARTFILE_STOP, d, ct);

    /// <summary>Sets a download's priority; <see cref="FilePriority.Auto"/> lets the core decide.</summary>
    public Task SetPriorityAsync(Download d, FilePriority prio, CancellationToken ct = default) =>
        ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_PARTFILE_PRIO_SET)
            .Add(EcTag.Hash(ECTagNames.EC_TAG_PARTFILE, d.Hash).Add(EcTag.Int(ECTagNames.EC_TAG_PARTFILE_PRIO, (ulong)prio))), ct);

    public Task CancelAsync(Download d, CancellationToken ct = default) =>
        PartFileCommandAsync(ECOpCodes.EC_OP_PARTFILE_DELETE, d, ct);

    public Task ClearCompletedAsync(CancellationToken ct = default) =>
        ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_CLEAR_COMPLETED), ct);

    public Task ShutdownCoreAsync(CancellationToken ct = default) =>
        ec.SendAsync(new EcPacket(ECOpCodes.EC_OP_SHUTDOWN), ct);
}
