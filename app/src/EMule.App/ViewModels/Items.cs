using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using EMule.App.Services;
using EMule.Ec;

namespace EMule.App.ViewModels;

public static class Format
{
    /// <summary>Sizes the way eMule writes them: "700,25 MB".</summary>
    public static string Size(ulong bytes)
    {
        if (bytes < 1024) return $"{bytes} byte";
        string[] units = { "KB", "MB", "GB", "TB" };
        double v = bytes / 1024.0;
        var u = 0;
        while (v >= 1024 && u < units.Length - 1) { v /= 1024; u++; }
        return $"{v:0.00} {units[u]}";
    }

    public static string Speed(ulong bytesPerSecond) => $"{bytesPerSecond / 1024.0:0.0} KB/s";

    /// <summary>Speed in KB/s without unit, as in eMule's status bar.</summary>
    public static string Kb(ulong bytesPerSecond) => $"{bytesPerSecond / 1024.0:0.0}";

    /// <summary>Big counts as eMule's status bar shows them: 1,23 M.</summary>
    public static string Count(ulong n) => n switch
    {
        < 1000 => n.ToString(),
        < 1_000_000 => $"{n / 1000.0:0.##} k",
        < 1_000_000_000 => $"{n / 1_000_000.0:0.##} M",
        _ => $"{n / 1_000_000_000.0:0.##} G",
    };

    public static string Duration(ulong seconds)
    {
        if (seconds < 60) return $"{seconds} s";
        if (seconds < 3600) return $"{seconds / 60}:{seconds % 60:00} min";
        if (seconds < 86400) return $"{seconds / 3600}:{seconds % 3600 / 60:00} h";
        return $"{seconds / 86400} g {seconds % 86400 / 3600} h";
    }

    public static string Date(long unixTime) =>
        unixTime <= 0 ? "Mai" : DateTimeOffset.FromUnixTimeSeconds(unixTime).LocalDateTime.ToString("dd/MM/yyyy HH:mm:ss");

    public static string Priority(FilePriority p, bool auto)
    {
        var name = p switch
        {
            FilePriority.VeryLow => "Molto bassa",
            FilePriority.Low => "Bassa",
            FilePriority.High => "Alta",
            FilePriority.VeryHigh => "Rilascio",
            FilePriority.PowerShare => "PowerShare",
            _ => "Normale",
        };
        return auto ? $"Auto [{name}]" : name;
    }

    /// <summary>File type as eMule's "Tipo" column names it.</summary>
    public static string FileType(string name)
    {
        var ext = Path.GetExtension(name).TrimStart('.').ToLowerInvariant();
        return ext switch
        {
            "mp3" or "ogg" or "flac" or "wav" or "wma" or "aac" or "m4a" or "ape" or "mpc" => "Audio",
            "avi" or "mkv" or "mp4" or "mpg" or "mpeg" or "wmv" or "mov" or "divx" or "xvid" or "ogm"
                or "m4v" or "flv" or "webm" or "vob" or "ts" => "Video",
            "jpg" or "jpeg" or "png" or "gif" or "bmp" or "tif" or "tiff" or "webp" or "psd" => "Immagine",
            "exe" or "msi" or "dmg" or "pkg" or "app" or "com" or "bat" or "apk" => "Programma",
            "iso" or "bin" or "cue" or "nrg" or "img" or "mdf" or "mds" or "ccd" => "Immagine CD",
            "zip" or "rar" or "7z" or "gz" or "tgz" or "bz2" or "xz" or "tar" or "ace" or "cab" => "Archivio",
            "pdf" or "doc" or "docx" or "txt" or "rtf" or "odt" or "epub" or "mobi" or "chm" or "xls"
                or "xlsx" or "ppt" or "pptx" or "nfo" => "Documento",
            "" => "",
            _ => ext.ToUpperInvariant(),
        };
    }

    /// <summary>Updates a list in place, keyed by <paramref name="key"/>, so selection and scrolling survive.</summary>
    public static void Sync<TItem, TData>(ObservableCollection<TItem> list, IEnumerable<TData> fresh,
        Func<TData, string> dataKey, Func<TItem, string> itemKey, Func<TData, TItem> create, Action<TItem, TData> update,
        bool removeMissing = true)
    {
        var byKey = new Dictionary<string, TData>();
        foreach (var d in fresh) byKey.TryAdd(dataKey(d), d);
        if (removeMissing)
            for (var i = list.Count - 1; i >= 0; i--)
                if (!byKey.ContainsKey(itemKey(list[i]))) list.RemoveAt(i);
        var existing = new Dictionary<string, TItem>();
        foreach (var it in list) existing.TryAdd(itemKey(it), it);
        foreach (var (k, d) in byKey)
        {
            if (existing.TryGetValue(k, out var item)) update(item, d);
            else list.Add(create(d));
        }
    }
}

public partial class SearchResultItem : ObservableObject
{
    public SearchResultItem(SearchResult r) => Update(r);

    public SearchResult Result { get; private set; } = null!;
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _sizeText = "";
    [ObservableProperty] private ulong _size;
    [ObservableProperty] private uint _sources;
    [ObservableProperty] private uint _completeSources;
    [ObservableProperty] private string _type = "";
    [ObservableProperty] private string _hashHex = "";
    /// <summary>Already in the download list: eMule paints these red.</summary>
    [ObservableProperty] private bool _queued;
    /// <summary>Already shared (we have the file): eMule paints these green.</summary>
    [ObservableProperty] private bool _known;

    public void Update(SearchResult r)
    {
        Result = r;
        Name = r.Name;
        Size = r.Size;
        SizeText = Format.Size(r.Size);
        Sources = r.Sources;
        CompleteSources = r.CompleteSources;
        Type = Format.FileType(r.Name);
        HashHex = r.HashHex.ToUpperInvariant();
        Queued = Queued || r.AlreadyDownloading;
    }

    public static void Sync(ObservableCollection<SearchResultItem> list, IReadOnlyList<SearchResult> fresh) =>
        Format.Sync(list, fresh, r => r.HashHex, i => i.Result.HashHex, r => new SearchResultItem(r),
            (i, r) => i.Update(r), removeMissing: false);
}

/// <summary>One search tab, like eMule's: the newest one is live, older ones keep their results.</summary>
public partial class SearchTab : ObservableObject
{
    public SearchTab(string text) => Text = text;

    public string Text { get; }
    public ObservableCollection<SearchResultItem> Results { get; } = new();
    [ObservableProperty] private string _header = "";
    [ObservableProperty] private bool _live = true;

    public void RefreshHeader() => Header = $"{Text} ({Results.Count})";
}

public partial class DownloadItem : ObservableObject
{
    public DownloadItem(Download d) => Update(d);

    public Download Download { get; private set; } = null!;
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private ulong _size;
    [ObservableProperty] private string _sizeText = "";
    [ObservableProperty] private ulong _transferred;
    [ObservableProperty] private string _transferredText = "";
    [ObservableProperty] private ulong _speed;
    [ObservableProperty] private string _speedText = "";
    [ObservableProperty] private double _percent;
    [ObservableProperty] private string _sourcesText = "";
    [ObservableProperty] private uint _sources;
    [ObservableProperty] private string _priorityText = "";
    [ObservableProperty] private string _stateText = "";
    [ObservableProperty] private string _remainingText = "";
    [ObservableProperty] private ulong _remainingSeconds;
    [ObservableProperty] private string _lastSeenCompleteText = "";
    [ObservableProperty] private string _lastReceivedText = "";
    [ObservableProperty] private string _type = "";
    /// <summary>Drives the colours of the progress bar.</summary>
    [ObservableProperty] private PartBarState _barState;

    public void Update(Download d)
    {
        Download = d;
        Name = d.Name;
        Size = d.Size;
        SizeText = Format.Size(d.Size);
        Transferred = d.Transferred;
        TransferredText = Format.Size(d.Transferred);
        Speed = d.Speed;
        SpeedText = d.Speed > 0 ? Format.Speed(d.Speed) : "";
        Percent = d.Progress * 100;
        Sources = d.Sources;
        var available = d.Sources >= d.NotCurrentSources ? d.Sources - d.NotCurrentSources : d.Sources;
        SourcesText = (d.NotCurrentSources > 0 ? $"{available}/{d.Sources}" : $"{d.Sources}")
                      + (d.TransferringSources > 0 ? $" ({d.TransferringSources})" : "")
                      + (d.A4afSources > 0 ? $" +{d.A4afSources}" : "");
        PriorityText = Format.Priority(d.Priority, d.AutoPriority);
        Type = Format.FileType(d.Name);
        var left = d.Size > d.Done ? d.Size - d.Done : 0;
        RemainingSeconds = d.Speed > 0 ? left / d.Speed : ulong.MaxValue;
        RemainingText = d.State == DownloadState.Complete ? ""
            : d.Speed > 0 ? $"{Format.Duration(left / d.Speed)} ({Format.Size(left)})"
            : $"? ({Format.Size(left)})";
        LastSeenCompleteText = Format.Date(d.LastSeenComplete);
        LastReceivedText = Format.Date(d.LastReceived);
        BarState = d.State == DownloadState.Complete ? PartBarState.Complete
            : d.Stopped || d.State == DownloadState.Paused ? PartBarState.Paused
            : d.Speed > 0 ? PartBarState.Downloading
            : d.Sources > 0 ? PartBarState.HasSources
            : PartBarState.NoSources;
        StateText = d.Stopped ? "Fermato" : d.State switch
        {
            DownloadState.Paused => "In pausa",
            DownloadState.Complete => "Completato",
            DownloadState.Completing => "Completamento...",
            DownloadState.Hashing or DownloadState.WaitingForHash => "Hashing",
            DownloadState.Error => "Errore",
            DownloadState.Insufficient => "Spazio su disco insufficiente",
            DownloadState.Allocating => "Allocazione",
            _ => d.Speed > 0 ? "Download in corso" : d.Sources > 0 ? "In attesa" : "In ricerca",
        };
    }

    public static void Sync(ObservableCollection<DownloadItem> list, IReadOnlyList<Download> fresh) =>
        Format.Sync(list, fresh, d => d.HashHex, i => i.Download.HashHex, d => new DownloadItem(d), (i, d) => i.Update(d));
}

public enum PartBarState { NoSources, HasSources, Downloading, Paused, Complete }

public partial class UploadItem : ObservableObject
{
    public UploadItem(UploadClient c) => Update(c);

    public UploadClient Client { get; private set; } = null!;
    [ObservableProperty] private string _userName = "";
    [ObservableProperty] private string _fileName = "";
    [ObservableProperty] private ulong _speed;
    [ObservableProperty] private string _speedText = "";
    [ObservableProperty] private string _sessionText = "";
    [ObservableProperty] private string _totalText = "";
    [ObservableProperty] private string _software = "";
    [ObservableProperty] private string _address = "";

    public void Update(UploadClient c)
    {
        Client = c;
        UserName = c.UserName;
        FileName = c.FileName;
        Speed = c.Speed;
        SpeedText = Format.Speed(c.Speed);
        SessionText = Format.Size(c.SessionUp);
        TotalText = $"{Format.Size(c.UploadTotal)} / {Format.Size(c.DownloadTotal)}";
        Software = c.Software;
        Address = c.Address;
    }

    public static void Sync(ObservableCollection<UploadItem> list, IReadOnlyList<UploadClient> fresh) =>
        Format.Sync(list, fresh, c => c.Id.ToString(), i => i.Client.Id.ToString(), c => new UploadItem(c), (i, c) => i.Update(c));
}

public partial class ServerItem : ObservableObject
{
    public ServerItem(ServerInfo s) => Update(s);

    public ServerInfo Server { get; private set; } = null!;
    public string Key => Server.Address.ToString();
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _address = "";
    [ObservableProperty] private string _description = "";
    [ObservableProperty] private ulong _ping;
    [ObservableProperty] private string _pingText = "";
    [ObservableProperty] private ulong _users;
    [ObservableProperty] private string _usersText = "";
    [ObservableProperty] private ulong _maxUsers;
    [ObservableProperty] private string _maxUsersText = "";
    [ObservableProperty] private ulong _files;
    [ObservableProperty] private string _filesText = "";
    [ObservableProperty] private string _priorityText = "";
    [ObservableProperty] private ulong _failed;
    [ObservableProperty] private string _staticText = "";
    [ObservableProperty] private string _version = "";
    /// <summary>The server we are connected to: shown in bold, like eMule.</summary>
    [ObservableProperty] private bool _current;

    public void Update(ServerInfo s)
    {
        Server = s;
        Name = s.Name;
        Address = $"{s.Address.Address} : {s.Address.Port}";
        Description = s.Description;
        Ping = s.Ping;
        PingText = s.Ping > 0 ? s.Ping.ToString() : "";
        Users = s.Users;
        UsersText = s.Users > 0 ? s.Users.ToString("N0") : "";
        MaxUsers = s.MaxUsers;
        MaxUsersText = s.MaxUsers > 0 ? s.MaxUsers.ToString("N0") : "";
        Files = s.Files;
        FilesText = s.Files > 0 ? s.Files.ToString("N0") : "";
        PriorityText = s.Priority switch { 1 => "Alta", 2 => "Bassa", _ => "Normale" };
        Failed = s.Failed;
        StaticText = s.Static ? "Sì" : "No";
        Version = s.Version;
    }

    public static void Sync(ObservableCollection<ServerItem> list, IReadOnlyList<ServerInfo> fresh) =>
        Format.Sync(list, fresh, s => s.Address.ToString(), i => i.Key, s => new ServerItem(s), (i, s) => i.Update(s));
}

public partial class SharedFileItem : ObservableObject
{
    public SharedFileItem(SharedFile f) => Update(f);

    public SharedFile File { get; private set; } = null!;
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private ulong _size;
    [ObservableProperty] private string _sizeText = "";
    [ObservableProperty] private string _type = "";
    [ObservableProperty] private string _priorityText = "";
    [ObservableProperty] private string _hashHex = "";
    [ObservableProperty] private string _requestsText = "";
    [ObservableProperty] private string _acceptsText = "";
    [ObservableProperty] private string _transferredText = "";
    [ObservableProperty] private ulong _transferredAll;
    [ObservableProperty] private ulong _completeSources;
    [ObservableProperty] private string _folder = "";
    [ObservableProperty] private bool _isPartFile;

    public void Update(SharedFile f)
    {
        File = f;
        Name = f.Name;
        Size = f.Size;
        SizeText = Format.Size(f.Size);
        Type = Format.FileType(f.Name);
        PriorityText = Format.Priority(f.Priority, f.AutoPriority);
        HashHex = f.HashHex.ToUpperInvariant();
        RequestsText = $"{f.Requests} ({f.RequestsAll})";
        AcceptsText = $"{f.Accepts} ({f.AcceptsAll})";
        TransferredText = $"{Format.Size(f.Transferred)} ({Format.Size(f.TransferredAll)})";
        TransferredAll = f.TransferredAll;
        CompleteSources = f.CompleteSources;
        // part files report their .part.met base name, complete files their full path
        IsPartFile = !f.Path.Contains('/');
        Folder = IsPartFile ? "File in download" : System.IO.Path.GetDirectoryName(f.Path) ?? "";
    }

    public static void Sync(ObservableCollection<SharedFileItem> list, IReadOnlyList<SharedFile> fresh) =>
        Format.Sync(list, fresh, f => f.HashHex, i => i.File.HashHex, f => new SharedFileItem(f), (i, f) => i.Update(f));
}
