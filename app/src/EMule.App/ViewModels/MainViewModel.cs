using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Net;
using Avalonia.Collections;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EMule.App.Services;
using EMule.Ec;

namespace EMule.App.ViewModels;

public sealed record SearchTypeOption(string Label, string CoreType);

public sealed record SearchNetworkOption(string Label, SearchKind Kind);

public sealed record SharedFilterOption(string Label, string? Folder, bool PartFiles = false)
{
    public override string ToString() => Label;
}

public enum Page { Kad, Servers, Transfers, Search, Shared, Statistics }

public enum NetState { Disconnected, Connecting, Connected }

public partial class MainViewModel : ObservableObject
{
    private readonly CoreHost _core;
    private AmuleClient? _client;
    private readonly CancellationTokenSource _cts = new();
    private int _tick;
    private bool _searching;
    private int _searchIdleTicks;
    private uint _lastSearchProgress;
    private SearchTab? _liveTab;
    private readonly HashSet<string> _sharedHashes = new();
    private readonly Queue<(ulong down, ulong up)> _speedWindow = new();

    public MainViewModel(CoreHost core)
    {
        _core = core;
        SharedView = new DataGridCollectionView(SharedFiles) { Filter = o => SharedFilterMatch((SharedFileItem)o) };
        SelectedSearchType = SearchTypes[0];
        SelectedNetwork = SearchNetworks[0];
        SelectedSharedFilter = SharedFilters[0];
    }

    /// <summary>Hooks the window provides: questions, clipboard, the options dialog.</summary>
    public Func<string, Task<bool>>? Confirm { get; set; }
    public Func<string, Task>? CopyToClipboard { get; set; }
    public Func<OptionsViewModel, Task>? ShowOptions { get; set; }

    // ==== toolbar / pages ===================================================================

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsKadPage), nameof(IsServersPage), nameof(IsTransfersPage),
        nameof(IsSearchPage), nameof(IsSharedPage), nameof(IsStatsPage))]
    private Page _page = Page.Transfers;

    public bool IsKadPage { get => Page == Page.Kad; set { if (value) Page = Page.Kad; } }
    public bool IsServersPage { get => Page == Page.Servers; set { if (value) Page = Page.Servers; } }
    public bool IsTransfersPage { get => Page == Page.Transfers; set { if (value) Page = Page.Transfers; } }
    public bool IsSearchPage { get => Page == Page.Search; set { if (value) Page = Page.Search; } }
    public bool IsSharedPage { get => Page == Page.Shared; set { if (value) Page = Page.Shared; } }
    public bool IsStatsPage { get => Page == Page.Statistics; set { if (value) Page = Page.Statistics; } }

    partial void OnPageChanged(Page value)
    {
        // show fresh data at once instead of waiting for the next slow refresh
        if (_client is null) return;
        _ = value switch
        {
            Page.Servers => SafeAsync(RefreshServersAsync),
            Page.Shared => SafeAsync(RefreshSharedAsync),
            Page.Statistics => SafeAsync(RefreshStatsTreeAsync),
            _ => Task.CompletedTask,
        };
    }

    // ==== connection + status bar ===========================================================

    [ObservableProperty] private bool _coreReady;
    [ObservableProperty] private string _statusText = "Avvio…";
    [ObservableProperty] private NetState _connectState;
    [ObservableProperty] private string _connectButtonText = "Connetti";
    [ObservableProperty] private NetState _ed2kState;
    [ObservableProperty] private NetState _kadState;
    [ObservableProperty] private string _usersText = "Utenti: 0 | File: 0";
    [ObservableProperty] private string _upDownText = "Up: 0.0 | Down: 0.0";
    [ObservableProperty] private string _networkText = "eD2K: Disconnesso | Kad: Disconnesso";
    [ObservableProperty] private string _windowTitle = "eMule";

    // ==== Kad ===================================================================================

    [ObservableProperty] private string _kadStatusText = "Disconnesso";
    [ObservableProperty] private string _kadFirewalledText = "";
    [ObservableProperty] private string _kadIpText = "";
    [ObservableProperty] private string _kadUsersText = "";
    [ObservableProperty] private string _kadFilesText = "";
    [ObservableProperty] private string _kadNodesText = "";
    [ObservableProperty] private string _kadIndexedText = "";
    [ObservableProperty] private string _kadButtonText = "Connetti";
    [ObservableProperty] private string _bootstrapIp = "";
    [ObservableProperty] private string _bootstrapPort = "";
    [ObservableProperty] private string _nodesUrl = "http://upd.emule-security.org/nodes.dat";
    public GraphData KadGraph { get; } = new("contatti", 10, 300,
        new GraphSeries("Contatti", Color.FromRgb(0, 200, 255)));

    // ==== servers ===============================================================================

    public ObservableCollection<ServerItem> Servers { get; } = new();
    [ObservableProperty] private ServerItem? _selectedServer;
    [ObservableProperty] private string _serversHeader = "Server (0)";
    [ObservableProperty] private string _newServerAddress = "";
    [ObservableProperty] private string _newServerPort = "4661";
    [ObservableProperty] private string _newServerName = "";
    [ObservableProperty] private string _serverMetUrl = "http://upd.emule-security.org/server.met";
    [ObservableProperty] private string _logText = "";
    [ObservableProperty] private string _serverInfoText = "";
    [ObservableProperty] private string _myInfoText = "";
    private readonly List<string> _logLines = new();

    // ==== transfers =============================================================================

    public ObservableCollection<DownloadItem> Downloads { get; } = new();
    public ObservableCollection<UploadItem> Uploads { get; } = new();
    [ObservableProperty] private DownloadItem? _selectedDownload;
    /// <summary>All selected rows (eMule lets you act on many at once); kept by the view.</summary>
    public IReadOnlyList<DownloadItem> SelectedDownloads { get; set; } = Array.Empty<DownloadItem>();
    [ObservableProperty] private string _downloadsHeader = "Download (0)";
    [ObservableProperty] private string _uploadsHeader = "Upload (0)";

    // ==== search ================================================================================

    public IReadOnlyList<SearchTypeOption> SearchTypes { get; } = new[]
    {
        new SearchTypeOption("Qualsiasi", ""),
        new SearchTypeOption("Archivio", "Arc"),
        new SearchTypeOption("Audio", "Audio"),
        new SearchTypeOption("Immagine CD/DVD", "Iso"),
        new SearchTypeOption("Documento", "Doc"),
        new SearchTypeOption("Immagine", "Image"),
        new SearchTypeOption("Programma", "Program"),
        new SearchTypeOption("Video", "Video"),
    };

    public IReadOnlyList<SearchNetworkOption> SearchNetworks { get; } = new[]
    {
        new SearchNetworkOption("Globale (Server)", SearchKind.Global),
        new SearchNetworkOption("Server", SearchKind.Local),
        new SearchNetworkOption("Kad", SearchKind.Kad),
    };

    [ObservableProperty] private string _searchText = "";
    [ObservableProperty] private SearchTypeOption? _selectedSearchType;
    [ObservableProperty] private SearchNetworkOption? _selectedNetwork;
    [ObservableProperty] private string _minSizeText = "";
    [ObservableProperty] private string _maxSizeText = "";
    [ObservableProperty] private string _availabilityText = "";
    [ObservableProperty] private string _extensionText = "";
    [ObservableProperty] private bool _searchInProgress;
    [ObservableProperty] private string _searchStatus = "";
    [ObservableProperty] private SearchTab? _selectedTab;
    [ObservableProperty] private SearchResultItem? _selectedResult;
    [ObservableProperty] private string _ed2kLink = "";
    public ObservableCollection<SearchTab> SearchTabs { get; } = new();
    public IReadOnlyList<SearchResultItem> SelectedResults { get; set; } = Array.Empty<SearchResultItem>();

    // ==== shared files ==========================================================================

    public ObservableCollection<SharedFileItem> SharedFiles { get; } = new();
    public DataGridCollectionView SharedView { get; }
    public ObservableCollection<SharedFilterOption> SharedFilters { get; } = new()
    {
        new SharedFilterOption("Tutti i file condivisi", null),
        new SharedFilterOption("File in download", null, PartFiles: true),
    };
    [ObservableProperty] private SharedFilterOption? _selectedSharedFilter;
    [ObservableProperty] private SharedFileItem? _selectedShared;
    [ObservableProperty] private string _sharedHeader = "File condivisi (0)";

    partial void OnSelectedSharedFilterChanged(SharedFilterOption? value) => SharedView.Refresh();

    private bool SharedFilterMatch(SharedFileItem f) => SelectedSharedFilter switch
    {
        null or { Folder: null, PartFiles: false } => true,
        { PartFiles: true } => f.IsPartFile,
        { Folder: { } folder } => !f.IsPartFile && f.Folder == folder,
    };

    // ==== statistics ============================================================================

    public ObservableCollection<StatRow> StatsTree { get; } = new();
    public GraphData DownloadGraph { get; } = new("KB/s", 10, 300,
        new GraphSeries("Attuale", Color.FromRgb(0, 255, 0)),
        new GraphSeries("Media (5 min)", Color.FromRgb(255, 255, 0)));
    public GraphData UploadGraph { get; } = new("KB/s", 10, 300,
        new GraphSeries("Attuale", Color.FromRgb(255, 64, 64)),
        new GraphSeries("Media (5 min)", Color.FromRgb(255, 255, 0)));
    public GraphData ConnectionsGraph { get; } = new("client", 10, 300,
        new GraphSeries("Upload attivi", Color.FromRgb(0, 200, 255)),
        new GraphSeries("In coda", Color.FromRgb(255, 160, 0)));

    // ==== lifecycle =============================================================================

    public async Task StartAsync()
    {
        try
        {
            var progress = new Progress<string>(s => StatusText = s);
            _client = await _core.StartAndConnectAsync(progress, _cts.Token);
            CoreReady = true;
            StatusText = $"Pronto — motore aMule {_client.Connection.ServerVersion}";

            if (await _client.GetServerCountAsync(_cts.Token) == 0)
            {
                StatusText = "Scarico la lista dei server e dei nodi Kad…";
                await _client.UpdateServerListAsync(ServerMetUrl, _cts.Token);
                await _client.UpdateKadNodesAsync(NodesUrl, _cts.Token);
            }
            try
            {
                var prefs = await _client.GetPreferencesAsync(_cts.Token);
                WindowTitle = $"eMule — {prefs.Nick}";
            }
            catch (Exception) { /* cosmetic */ }
            await SafeAsync(RefreshServersAsync);
            await SafeAsync(RefreshSharedAsync);
            _ = PollLoopAsync();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            StatusText = "Errore: " + ex.Message;
        }
    }

    /// <summary>Called on quit, on a worker thread: blocks until the core has saved and exited.</summary>
    public void Shutdown()
    {
        _cts.Cancel();
        _core.Stop(_client);
    }

    private async Task SafeAsync(Func<Task> action)
    {
        try { await action(); }
        catch (OperationCanceledException) { }
        catch (Exception ex) { StatusText = "Errore: " + ex.Message; }
    }

    private async Task PollLoopAsync()
    {
        while (!_cts.IsCancellationRequested && _client is not null)
        {
            try
            {
                await RefreshAsync();
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                StatusText = "Collegamento col motore perso: " + ex.Message;
                CoreReady = false;
                break;
            }
            await Task.Delay(1000);
            _tick++;
        }
    }

    private async Task RefreshAsync()
    {
        var c = _client!;
        var ct = _cts.Token;
        var st = await c.GetStatusAsync(ct);
        var downloads = await c.GetDownloadsAsync(ct);
        var uploads = await c.GetUploadsAsync(ct);
        IReadOnlyList<SearchResult>? results = null;
        uint progress = 0;
        if (_searching)
        {
            results = await c.GetSearchResultsAsync(ct);
            progress = await c.GetSearchProgressAsync(ct);
        }

        Dispatcher.UIThread.Post(() =>
        {
            ApplyStatus(st);
            DownloadItem.Sync(Downloads, downloads);
            UploadItem.Sync(Uploads, uploads);
            DownloadsHeader = $"Download ({Downloads.Count})";
            UploadsHeader = $"Upload ({Uploads.Count})   In coda: {st.UploadQueueLength}";
            if (results is not null) ApplySearch(results, progress);
            ConnectionsGraph.Add(uploads.Count, st.UploadQueueLength);
        });

        if (_tick % 5 == 0 && Page == Page.Servers) await RefreshServersAsync();
        if (_tick % 5 == 0 && Page == Page.Shared) await RefreshSharedAsync();
        if (_tick % 3 == 0 && Page == Page.Statistics) await RefreshStatsTreeAsync();
    }

    private void ApplyStatus(ConnectionStatus st)
    {
        Ed2kState = st.Ed2kConnected ? NetState.Connected : st.Ed2kConnecting ? NetState.Connecting : NetState.Disconnected;
        KadState = st.KadConnected ? NetState.Connected : st.KadRunning ? NetState.Connecting : NetState.Disconnected;
        ConnectState = Ed2kState == NetState.Connected || KadState == NetState.Connected ? NetState.Connected
            : Ed2kState == NetState.Connecting || KadState == NetState.Connecting ? NetState.Connecting
            : NetState.Disconnected;
        // like eMule: "Connetti", "Annulla" while connecting, "Disconnetti" once connected
        ConnectButtonText = ConnectState switch
        {
            NetState.Connected => "Disconnetti",
            NetState.Connecting => "Annulla",
            _ => "Connetti",
        };

        var ed2k = Ed2kState switch
        {
            NetState.Connected => st.HighId ? "Connesso" : "Connesso (ID basso)",
            NetState.Connecting => "Connessione…",
            _ => "Disconnesso",
        };
        var kad = KadState switch
        {
            NetState.Connected => st.KadFirewalled ? "Firewalled" : "Connesso",
            NetState.Connecting => "Connessione…",
            _ => "Disconnesso",
        };
        NetworkText = $"eD2K: {ed2k} | Kad: {kad}";
        UsersText = $"Utenti: {Format.Count(st.Ed2kUsers)} ({Format.Count(st.KadUsers)}) | " +
                    $"File: {Format.Count(st.Ed2kFiles)} ({Format.Count(st.KadFiles)})";
        UpDownText = $"Up: {Format.Kb(st.UploadSpeed)} ({Format.Kb(st.UpOverhead)}) | " +
                     $"Down: {Format.Kb(st.DownloadSpeed)} ({Format.Kb(st.DownOverhead)})";

        foreach (var line in st.NewLogLines) AppendLog(line);

        // Kad window
        KadStatusText = kad;
        KadButtonText = KadState == NetState.Disconnected ? "Connetti" : "Disconnetti";
        KadFirewalledText = KadState != NetState.Connected ? "" : st.KadFirewalled ? "Sì" : "No";
        KadIpText = st.KadIp;
        KadUsersText = st.KadUsers.ToString("N0");
        KadFilesText = st.KadFiles.ToString("N0");
        KadNodesText = st.KadNodes.ToString("N0");
        KadIndexedText = $"Fonti: {st.KadIndexedSources:N0}, parole chiave: {st.KadIndexedKeywords:N0}";
        KadGraph.Add(st.KadNodes);

        // "Mie info" on the server window
        MyInfoText =
            $"eD2K: {ed2k}\n" +
            (st.Ed2kConnected
                ? $"Server: {st.ServerName} ({st.ServerAddress})\nID: {st.Ed2kId} ({(st.HighId ? "alto" : "basso")})\n"
                : "") +
            $"\nKad: {kad}\n" +
            (st.KadConnected ? $"IP: {st.KadIp}\nUDP firewalled: {(st.KadFirewalledUdp ? "Sì" : "No")}\n" : "");

        foreach (var s in Servers) s.Current = st.Ed2kConnected && s.Key == st.ServerAddress;

        // statistics graphs, with a five-minute moving average like eMule's
        _speedWindow.Enqueue((st.DownloadSpeed, st.UploadSpeed));
        while (_speedWindow.Count > 300) _speedWindow.Dequeue();
        var avgDown = _speedWindow.Average(x => (double)x.down) / 1024;
        var avgUp = _speedWindow.Average(x => (double)x.up) / 1024;
        DownloadGraph.Add(st.DownloadSpeed / 1024.0, avgDown);
        UploadGraph.Add(st.UploadSpeed / 1024.0, avgUp);
    }

    private void AppendLog(string line)
    {
        line = line.TrimEnd('\n', '\r');
        if (line.Length == 0) return;
        _logLines.Add(line);
        if (_logLines.Count > 2000) _logLines.RemoveRange(0, _logLines.Count - 2000);
        LogText = string.Join('\n', _logLines);
        // the last message also goes to the status bar, as in eMule
        var colon = line.IndexOf(": ", StringComparison.Ordinal);
        StatusText = colon is > 0 and < 25 ? line[(colon + 2)..] : line;
    }

    // ==== toolbar commands ======================================================================

    [RelayCommand]
    private async Task ToggleConnectAsync()
    {
        if (_client is null) return;
        if (ConnectState == NetState.Disconnected)
        {
            await _client.ConnectAsync();
            StatusText = "Connessione a eD2K e Kad…";
        }
        else
        {
            await _client.DisconnectAsync();
            StatusText = "Disconnesso";
        }
    }

    [RelayCommand]
    private async Task OpenOptionsAsync()
    {
        if (_client is null || ShowOptions is null) return;
        var prefs = await _client.GetPreferencesAsync();
        var vm = new OptionsViewModel(prefs, _core.IncomingDir, _core.UpnpEnabled, async (p, upnp) =>
        {
            _core.UpnpEnabled = upnp;
            await _client.SetPreferencesAsync(p);
            await _client.ReloadSharedFilesAsync();
            WindowTitle = $"eMule — {p.Nick}";
            await SafeAsync(RefreshSharedAsync);
        });
        await ShowOptions(vm);
    }

    // ==== Kad commands ==========================================================================

    [RelayCommand]
    private async Task ToggleKadAsync()
    {
        if (_client is null) return;
        if (KadState == NetState.Disconnected) await _client.StartKadAsync();
        else await _client.StopKadAsync();
    }

    [RelayCommand]
    private async Task BootstrapAsync()
    {
        if (_client is null) return;
        if (!IPAddress.TryParse(BootstrapIp.Trim(), out var ip) || !ushort.TryParse(BootstrapPort.Trim(), out var port))
        {
            StatusText = "Indirizzo IP o porta non validi";
            return;
        }
        await _client.BootstrapKadAsync(ip, port);
        StatusText = $"Bootstrap Kad da {ip}:{port}…";
    }

    [RelayCommand]
    private async Task UpdateNodesAsync()
    {
        if (_client is null || string.IsNullOrWhiteSpace(NodesUrl)) return;
        await _client.UpdateKadNodesAsync(NodesUrl.Trim());
        StatusText = "Scarico nodes.dat…";
    }

    // ==== server commands =======================================================================

    private async Task RefreshServersAsync()
    {
        if (_client is null) return;
        var list = await _client.GetServersAsync(_cts.Token);
        var info = await _client.GetServerInfoAsync(_cts.Token);
        Dispatcher.UIThread.Post(() =>
        {
            ServerItem.Sync(Servers, list);
            ServersHeader = $"Server ({Servers.Count})";
            ServerInfoText = info.TrimEnd('\n');
        });
    }

    [RelayCommand]
    private async Task ConnectToServerAsync(ServerItem? s)
    {
        s ??= SelectedServer;
        if (_client is null || s is null) return;
        await _client.ConnectToServerAsync(s.Server);
        StatusText = $"Connessione a {s.Name} ({s.Address})…";
    }

    [RelayCommand]
    private async Task RemoveServerAsync()
    {
        if (_client is null || SelectedServer is not { } s) return;
        await _client.RemoveServerAsync(s.Server);
        Servers.Remove(s);
        ServersHeader = $"Server ({Servers.Count})";
    }

    [RelayCommand]
    private async Task AddServerAsync()
    {
        if (_client is null || string.IsNullOrWhiteSpace(NewServerAddress)) return;
        var address = NewServerAddress.Trim();
        var port = NewServerPort.Trim();
        // also accept ed2k://|server|ip|port|/ links pasted in the address box
        if (address.StartsWith("ed2k://|server|", StringComparison.OrdinalIgnoreCase))
        {
            var parts = address.Split('|');
            if (parts.Length >= 4) { address = parts[2]; port = parts[3]; }
        }
        var error = await _client.AddServerAsync($"{address}:{port}", NewServerName.Trim());
        StatusText = error ?? $"Server {address}:{port} aggiunto alla lista";
        if (error is null)
        {
            NewServerAddress = NewServerName = "";
            await RefreshServersAsync();
        }
    }

    [RelayCommand]
    private async Task UpdateServerMetAsync()
    {
        if (_client is null || string.IsNullOrWhiteSpace(ServerMetUrl)) return;
        await _client.UpdateServerListAsync(ServerMetUrl.Trim());
        StatusText = "Aggiornamento di server.met…";
    }

    [RelayCommand]
    private async Task CopyServerLinkAsync()
    {
        if (SelectedServer is { } s && CopyToClipboard is not null)
            await CopyToClipboard($"ed2k://|server|{s.Server.Address.Address}|{s.Server.Address.Port}|/");
    }

    [RelayCommand]
    private async Task ClearLogAsync()
    {
        _logLines.Clear();
        LogText = "";
        if (_client is not null) await _client.ResetLogAsync();
    }

    [RelayCommand]
    private async Task ClearServerInfoAsync()
    {
        ServerInfoText = "";
        if (_client is not null) await _client.ClearServerInfoAsync();
    }

    // ==== transfer commands =====================================================================

    private IReadOnlyList<DownloadItem> Targets() =>
        SelectedDownloads.Count > 0 ? SelectedDownloads : SelectedDownload is { } d ? new[] { d } : Array.Empty<DownloadItem>();

    [RelayCommand]
    private async Task PauseAsync()
    {
        if (_client is null) return;
        foreach (var d in Targets()) await _client.PauseAsync(d.Download);
    }

    [RelayCommand]
    private async Task ResumeAsync()
    {
        if (_client is null) return;
        foreach (var d in Targets()) await _client.ResumeAsync(d.Download);
    }

    [RelayCommand]
    private async Task StopAsync()
    {
        if (_client is null) return;
        foreach (var d in Targets()) await _client.StopAsync(d.Download);
    }

    [RelayCommand]
    private async Task CancelDownloadAsync()
    {
        var targets = Targets().Where(d => d.Download.State != DownloadState.Complete).ToList();
        if (_client is null || targets.Count == 0) return;
        var question = targets.Count == 1
            ? $"Sei sicuro di voler annullare e cancellare questo file?\n\n{targets[0].Name}"
            : $"Sei sicuro di voler annullare e cancellare questi {targets.Count} file?";
        if (Confirm is not null && !await Confirm(question)) return;
        foreach (var d in targets) await _client.CancelAsync(d.Download);
    }

    [RelayCommand]
    private async Task SetPriorityAsync(string prio)
    {
        if (_client is null || !byte.TryParse(prio, out var p)) return;
        foreach (var d in Targets()) await _client.SetPriorityAsync(d.Download, (FilePriority)p);
    }

    [RelayCommand]
    private async Task ClearCompletedAsync()
    {
        if (_client is not null) await _client.ClearCompletedAsync();
    }

    [RelayCommand]
    private void OpenDownloadedFile()
    {
        if (SelectedDownload is not { } d) return;
        var path = Path.Combine(_core.IncomingDir, d.Name);
        if (File.Exists(path)) Open(path);
        else StatusText = "Il file non è ancora completo";
    }

    [RelayCommand]
    private void RevealDownloadedFile()
    {
        if (SelectedDownload is { } d && File.Exists(Path.Combine(_core.IncomingDir, d.Name)))
            Process.Start(new ProcessStartInfo("open") { ArgumentList = { "-R", Path.Combine(_core.IncomingDir, d.Name) } });
        else OpenDownloadsFolder();
    }

    [RelayCommand]
    private async Task CopyDownloadLinkAsync()
    {
        var links = Targets().Select(d => d.Download.Ed2kLink).Where(l => l.Length > 0).ToList();
        if (links.Count > 0 && CopyToClipboard is not null) await CopyToClipboard(string.Join('\n', links));
    }

    [RelayCommand]
    private void OpenDownloadsFolder() => Open(_core.IncomingDir);

    private static void Open(string path) =>
        Process.Start(new ProcessStartInfo("open") { ArgumentList = { path } });

    // ==== search ================================================================================

    private void ApplySearch(IReadOnlyList<SearchResult> results, uint progress)
    {
        if (_liveTab is not null)
        {
            SearchResultItem.Sync(_liveTab.Results, results);
            foreach (var r in _liveTab.Results) r.Known = _sharedHashes.Contains(r.Result.HashHex);
            _liveTab.RefreshHeader();
        }
        var count = _liveTab?.Results.Count ?? 0;
        // aMule reports progress while a global/Kad search runs and drops back to 0 when it ends;
        // a local search never reports progress, so it ends after ~15 quiet seconds
        var done = (_lastSearchProgress > 0 && (progress == 0 || progress >= 100))
                   || (_lastSearchProgress == 0 && ++_searchIdleTicks > 15);
        if (progress > 0 && progress < 100) _searchIdleTicks = 0;
        _lastSearchProgress = progress >= 100 ? 0 : progress;
        if (done)
        {
            _searching = SearchInProgress = false;
            if (_liveTab is not null) _liveTab.Live = false;
            SearchStatus = $"Ricerca completata: {count} risultati";
        }
        else
        {
            SearchStatus = progress is > 0 and < 100
                ? $"Ricerca in corso… {progress}% — {count} risultati"
                : $"Ricerca in corso… — {count} risultati";
        }
    }

    private static ulong ParseMb(string s) =>
        double.TryParse(s.Trim().Replace(',', '.'), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var mb) && mb > 0
            ? (ulong)(mb * 1024 * 1024) : 0;

    [RelayCommand]
    private async Task SearchAsync()
    {
        if (_client is null || string.IsNullOrWhiteSpace(SearchText)) return;
        var text = SearchText.Trim();
        var error = await _client.StartSearchAsync(text,
            SelectedNetwork?.Kind ?? SearchKind.Global, SelectedSearchType?.CoreType ?? "",
            ExtensionText.Trim().TrimStart('.'), ParseMb(MinSizeText), ParseMb(MaxSizeText),
            uint.TryParse(AvailabilityText.Trim(), out var avail) ? avail : 0);
        if (error is not null)
        {
            SearchStatus = error;
            return;
        }
        if (_liveTab is not null) _liveTab.Live = false;
        _liveTab = new SearchTab(text);
        _liveTab.RefreshHeader();
        SearchTabs.Add(_liveTab);
        SelectedTab = _liveTab;
        _searchIdleTicks = 0;
        _lastSearchProgress = 0;
        _searching = SearchInProgress = true;
        SearchStatus = "Ricerca in corso…";
    }

    [RelayCommand]
    private async Task StopSearchAsync()
    {
        if (_client is null) return;
        await _client.StopSearchAsync();
        _searching = SearchInProgress = false;
        if (_liveTab is not null) _liveTab.Live = false;
        SearchStatus = $"Ricerca interrotta: {_liveTab?.Results.Count ?? 0} risultati";
    }

    [RelayCommand]
    private void ResetSearch()
    {
        SearchText = MinSizeText = MaxSizeText = AvailabilityText = ExtensionText = "";
        SelectedSearchType = SearchTypes[0];
        SelectedNetwork = SearchNetworks[0];
    }

    [RelayCommand]
    private async Task CloseTabAsync(SearchTab? tab)
    {
        tab ??= SelectedTab;
        if (tab is null) return;
        if (tab == _liveTab && _searching) await StopSearchAsync();
        if (tab == _liveTab) _liveTab = null;
        SearchTabs.Remove(tab);
        SelectedTab = SearchTabs.LastOrDefault();
    }

    [RelayCommand]
    private void CloseAllTabs()
    {
        foreach (var t in SearchTabs.ToList()) _ = CloseTabAsync(t);
    }

    [RelayCommand]
    private async Task DownloadSelectedAsync(SearchResultItem? item)
    {
        if (_client is null) return;
        var items = item is not null ? new[] { item }
            : SelectedResults.Count > 0 ? SelectedResults.ToArray()
            : SelectedResult is { } s ? new[] { s } : Array.Empty<SearchResultItem>();
        foreach (var i in items)
        {
            await _client.DownloadAsync(i.Result);
            i.Queued = true;
        }
        if (items.Length == 1) StatusText = $"Aggiunto ai download: {items[0].Name}";
        else if (items.Length > 1) StatusText = $"{items.Length} file aggiunti ai download";
    }

    [RelayCommand]
    private async Task CopyResultLinkAsync()
    {
        var items = SelectedResults.Count > 0 ? SelectedResults : SelectedResult is { } s ? new[] { s } : Array.Empty<SearchResultItem>();
        var links = items.Select(i => $"ed2k://|file|{Uri.EscapeDataString(i.Name)}|{i.Size}|{i.HashHex}|/").ToList();
        if (links.Count > 0 && CopyToClipboard is not null) await CopyToClipboard(string.Join('\n', links));
    }

    [RelayCommand]
    private async Task AddLinkAsync()
    {
        if (_client is null || string.IsNullOrWhiteSpace(Ed2kLink)) return;
        var links = Ed2kLink.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string? error = null;
        foreach (var l in links) error ??= await _client.AddLinkAsync(l);
        StatusText = error ?? (links.Length == 1 ? "Link aggiunto ai download" : $"{links.Length} link aggiunti ai download");
        if (error is null) Ed2kLink = "";
    }

    // ==== shared files ==========================================================================

    private async Task RefreshSharedAsync()
    {
        if (_client is null) return;
        var files = await _client.GetSharedFilesAsync(_cts.Token);
        Dispatcher.UIThread.Post(() =>
        {
            SharedFileItem.Sync(SharedFiles, files);
            _sharedHashes.Clear();
            foreach (var f in files) _sharedHashes.Add(f.HashHex);
            SharedHeader = $"File condivisi ({SharedFiles.Count})";
            var folders = SharedFiles.Where(f => !f.IsPartFile).Select(f => f.Folder).Distinct().OrderBy(f => f).ToList();
            for (var i = SharedFilters.Count - 1; i >= 2; i--)
                if (!folders.Contains(SharedFilters[i].Folder!)) SharedFilters.RemoveAt(i);
            foreach (var f in folders)
                if (SharedFilters.All(o => o.Folder != f)) SharedFilters.Add(new SharedFilterOption(f, f));
        });
    }

    [RelayCommand]
    private async Task ReloadSharedAsync()
    {
        if (_client is null) return;
        await _client.ReloadSharedFilesAsync();
        await Task.Delay(500);
        await RefreshSharedAsync();
    }

    [RelayCommand]
    private async Task SetSharedPriorityAsync(string prio)
    {
        if (_client is null || SelectedShared is not { } f || !byte.TryParse(prio, out var p)) return;
        await _client.SetSharedPriorityAsync(f.File, (FilePriority)p);
        await RefreshSharedAsync();
    }

    [RelayCommand]
    private void OpenSharedFile()
    {
        if (SelectedShared is { IsPartFile: false } f && File.Exists(f.File.Path)) Open(f.File.Path);
    }

    [RelayCommand]
    private void RevealSharedFile()
    {
        if (SelectedShared is { IsPartFile: false } f && File.Exists(f.File.Path))
            Process.Start(new ProcessStartInfo("open") { ArgumentList = { "-R", f.File.Path } });
    }

    [RelayCommand]
    private async Task CopySharedLinkAsync()
    {
        if (SelectedShared is { } f && CopyToClipboard is not null)
            await CopyToClipboard(f.File.Ed2kLink.Length > 0 ? f.File.Ed2kLink
                : $"ed2k://|file|{Uri.EscapeDataString(f.Name)}|{f.Size}|{f.HashHex}|/");
    }

    // ==== statistics ============================================================================

    private async Task RefreshStatsTreeAsync()
    {
        if (_client is null) return;
        var root = await _client.GetStatsTreeAsync(15, _cts.Token);
        if (root is null) return;
        Dispatcher.UIThread.Post(() => StatRow.Sync(StatsTree, root.Children, expandNew: true));
    }
}

/// <summary>A row of the statistics tree; updated in place so expanded branches stay open.</summary>
public partial class StatRow : ObservableObject
{
    public StatRow(string key) => Key = key;

    public string Key { get; }
    [ObservableProperty] private string _text = "";
    [ObservableProperty] private bool _isExpanded;
    public ObservableCollection<StatRow> Children { get; } = new();

    public static void Sync(ObservableCollection<StatRow> rows, IReadOnlyList<StatNode> nodes, bool expandNew)
    {
        for (var i = 0; i < nodes.Count; i++)
        {
            var n = nodes[i];
            var key = n.Label;
            StatRow row;
            if (i < rows.Count && rows[i].Key == key) row = rows[i];
            else
            {
                var existing = rows.Skip(i).FirstOrDefault(r => r.Key == key);
                if (existing is not null)
                {
                    rows.Move(rows.IndexOf(existing), i);
                    row = existing;
                }
                else
                {
                    row = new StatRow(key) { IsExpanded = expandNew };
                    rows.Insert(i, row);
                }
            }
            row.Text = StatFormat.Display(n);
            Sync(row.Children, n.Children, expandNew: false);
        }
        while (rows.Count > nodes.Count) rows.RemoveAt(rows.Count - 1);
    }
}
