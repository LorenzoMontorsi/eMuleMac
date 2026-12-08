using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EMule.Ec;

namespace EMule.App.ViewModels;

/// <summary>eMule's "Opzioni" dialog: a page list on the left, OK / Annulla / Applica at the bottom.</summary>
public partial class OptionsViewModel : ObservableObject
{
    private readonly Preferences _prefs;
    private readonly Func<Preferences, bool, Task> _apply;

    public OptionsViewModel(Preferences prefs, string incomingDir, bool upnp, Func<Preferences, bool, Task> apply)
    {
        _prefs = prefs;
        _apply = apply;
        Nick = prefs.Nick;
        Upnp = upnp;
        DownloadCapacity = prefs.DownloadCapacity.ToString();
        UploadCapacity = prefs.UploadCapacity.ToString();
        MaxDownload = prefs.MaxDownload.ToString();
        MaxUpload = prefs.MaxUpload.ToString();
        SlotAllocation = prefs.SlotAllocation.ToString();
        TcpPort = prefs.TcpPort.ToString();
        UdpPort = prefs.UdpPort.ToString();
        UdpEnabled = !prefs.UdpDisabled;
        MaxSources = prefs.MaxSourcesPerFile.ToString();
        MaxConnections = prefs.MaxConnections.ToString();
        AutoConnect = prefs.AutoConnect;
        Reconnect = prefs.Reconnect;
        Ed2k = prefs.Ed2k;
        Kad = prefs.Kad;
        IncomingDir = string.IsNullOrEmpty(prefs.IncomingDir) ? incomingDir : prefs.IncomingDir;
        TempDir = prefs.TempDir;
        foreach (var d in prefs.SharedDirs) SharedDirs.Add(d);
    }

    public IReadOnlyList<string> Pages { get; } = new[] { "Generale", "Connessione", "Cartelle" };
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsGeneral), nameof(IsConnection), nameof(IsDirectories))]
    private int _pageIndex;
    public bool IsGeneral => PageIndex == 0;
    public bool IsConnection => PageIndex == 1;
    public bool IsDirectories => PageIndex == 2;

    [ObservableProperty] private string _nick = "";
    [ObservableProperty] private string _downloadCapacity = "";
    [ObservableProperty] private string _uploadCapacity = "";
    [ObservableProperty] private string _maxDownload = "";
    [ObservableProperty] private string _maxUpload = "";
    [ObservableProperty] private string _slotAllocation = "";
    [ObservableProperty] private string _tcpPort = "";
    [ObservableProperty] private string _udpPort = "";
    [ObservableProperty] private bool _udpEnabled;
    [ObservableProperty] private string _maxSources = "";
    [ObservableProperty] private string _maxConnections = "";
    [ObservableProperty] private bool _upnp;
    [ObservableProperty] private bool _autoConnect;
    [ObservableProperty] private bool _reconnect;
    [ObservableProperty] private bool _ed2k;
    [ObservableProperty] private bool _kad;
    [ObservableProperty] private string _incomingDir = "";
    [ObservableProperty] private string _tempDir = "";
    [ObservableProperty] private string? _selectedSharedDir;
    [ObservableProperty] private string _error = "";
    public ObservableCollection<string> SharedDirs { get; } = new();

    /// <summary>Set by the dialog: closes it.</summary>
    public Action? Close { get; set; }
    /// <summary>Set by the dialog: asks the user for a folder.</summary>
    public Func<Task<string?>>? PickFolder { get; set; }

    [RelayCommand]
    private async Task AddSharedDirAsync()
    {
        if (PickFolder is null) return;
        var dir = await PickFolder();
        if (!string.IsNullOrEmpty(dir) && !SharedDirs.Contains(dir)) SharedDirs.Add(dir);
    }

    [RelayCommand]
    private void RemoveSharedDir()
    {
        if (SelectedSharedDir is { } d) SharedDirs.Remove(d);
    }

    private bool TryBuild()
    {
        static bool Num(string s, out ulong v) => ulong.TryParse(s.Trim(), out v);
        if (!Num(DownloadCapacity, out var dc) || !Num(UploadCapacity, out var uc) || !Num(MaxDownload, out var md)
            || !Num(MaxUpload, out var mu) || !Num(SlotAllocation, out var sa) || !Num(TcpPort, out var tp)
            || !Num(UdpPort, out var up) || !Num(MaxSources, out var ms) || !Num(MaxConnections, out var mc)
            || tp is 0 or > 65535 || up is 0 or > 65535)
        {
            Error = "Controlla i valori: devono essere numeri interi (porte tra 1 e 65535).";
            return false;
        }
        if (string.IsNullOrWhiteSpace(Nick))
        {
            Error = "Il nome utente non può essere vuoto.";
            return false;
        }
        _prefs.Nick = Nick.Trim();
        _prefs.DownloadCapacity = dc;
        _prefs.UploadCapacity = uc;
        _prefs.MaxDownload = md;
        _prefs.MaxUpload = mu;
        _prefs.SlotAllocation = sa;
        _prefs.TcpPort = tp;
        _prefs.UdpPort = up;
        _prefs.UdpDisabled = !UdpEnabled;
        _prefs.MaxSourcesPerFile = ms;
        _prefs.MaxConnections = mc;
        _prefs.AutoConnect = AutoConnect;
        _prefs.Reconnect = Reconnect;
        _prefs.Ed2k = Ed2k;
        _prefs.Kad = Kad;
        _prefs.SharedDirs = SharedDirs.ToList();
        Error = "";
        return true;
    }

    [RelayCommand]
    private async Task ApplyAsync()
    {
        if (TryBuild()) await _apply(_prefs, Upnp);
    }

    [RelayCommand]
    private async Task OkAsync()
    {
        if (!TryBuild()) return;
        await _apply(_prefs, Upnp);
        Close?.Invoke();
    }

    [RelayCommand]
    private void Cancel() => Close?.Invoke();
}
