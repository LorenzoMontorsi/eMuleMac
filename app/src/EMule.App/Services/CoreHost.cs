using System.Diagnostics;
using System.Net.Sockets;
using System.Security.Cryptography;
using EMule.Ec;

namespace EMule.App.Services;

/// <summary>
/// Starts, configures and stops the aMule core (amuled) that runs behind the UI.
/// Everything lives in ~/Library/Application Support/eMuleMac; downloads go to ~/Downloads/eMule.
/// </summary>
public sealed class CoreHost
{
    public const int EcPort = 4712;
    private Process? _process;

    public string ConfigDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "eMuleMac");

    public string IncomingDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "eMule");

    public string TempDir => Path.Combine(ConfigDir, "Temp");

    /// <summary>
    /// Whether the core opens its ports on the router with UPnP (on unless turned off in Opzioni).
    /// Kept in our own file: amuled rewrites amule.conf on exit, and EC cannot change this setting.
    /// Takes effect the next time the core starts.
    /// </summary>
    public bool UpnpEnabled
    {
        get
        {
            var f = Path.Combine(ConfigDir, "upnp");
            return !File.Exists(f) || File.ReadAllText(f).Trim() != "0";
        }
        set
        {
            Directory.CreateDirectory(ConfigDir);
            File.WriteAllText(Path.Combine(ConfigDir, "upnp"), value ? "1" : "0");
        }
    }
    public string LogFile => Path.Combine(ConfigDir, "logfile");

    /// <summary>amuled next to our executable (inside eMule.app/Contents/MacOS), or $EMULE_AMULED.</summary>
    public string? FindDaemon()
    {
        var env = Environment.GetEnvironmentVariable("EMULE_AMULED");
        if (!string.IsNullOrEmpty(env) && File.Exists(env)) return env;
        var local = Path.Combine(AppContext.BaseDirectory, "amuled");
        return File.Exists(local) ? local : null;
    }

    /// <summary>Connects to a running core, starting it first if needed.</summary>
    public async Task<AmuleClient> StartAndConnectAsync(IProgress<string> status, CancellationToken ct)
    {
        var password = PrepareConfig();

        // a core may still be running from a previous session: reuse it
        var existing = await TryConnectAsync(password, ct);
        if (existing is not null) return existing;

        var daemon = FindDaemon() ?? throw new FileNotFoundException(
            "Motore aMule (amuled) non trovato accanto all'app.");
        status.Report("Avvio del motore aMule…");
        var psi = new ProcessStartInfo(daemon)
        {
            // no redirection: if the UI goes away the core must not die on a broken pipe;
            // amuled keeps its own log in <ConfigDir>/logfile
            UseShellExecute = false,
            WorkingDirectory = ConfigDir,
        };
        psi.ArgumentList.Add("-c");
        psi.ArgumentList.Add(ConfigDir + Path.DirectorySeparatorChar);
        _process = Process.Start(psi) ?? throw new InvalidOperationException("impossibile avviare amuled");

        for (var i = 0; i < 60; i++)
        {
            ct.ThrowIfCancellationRequested();
            if (_process.HasExited)
                throw new InvalidOperationException(
                    $"Il motore aMule si è chiuso all'avvio (codice {_process.ExitCode}). Dettagli in {LogFile}");
            var client = await TryConnectAsync(password, ct);
            if (client is not null) return client;
            await Task.Delay(500, ct);
        }
        throw new TimeoutException("Il motore aMule non risponde.");
    }

    private static async Task<AmuleClient?> TryConnectAsync(string password, CancellationToken ct)
    {
        var ec = new EcConnection();
        try
        {
            await ec.ConnectAsync("127.0.0.1", EcPort, password, "eMule for Mac", "1.0", ct);
            return new AmuleClient(ec);
        }
        catch (SocketException)
        {
            await ec.DisposeAsync();
            return null;
        }
        catch (IOException)
        {
            await ec.DisposeAsync();
            return null;
        }
    }

    /// <summary>
    /// Stops the core we started (a core we merely reused is left running) and waits for it
    /// to save its state: part files, known files, server list.
    /// </summary>
    public void Stop(AmuleClient? client)
    {
        if (_process is null || _process.HasExited) return;
        try
        {
            client?.ShutdownCoreAsync().Wait(TimeSpan.FromSeconds(3));
        }
        catch { /* fall back to a signal */ }
        if (_process.WaitForExit(20000)) return;
        try { Process.Start("kill", ["-TERM", _process.Id.ToString()])?.WaitForExit(2000); } catch { }
        if (!_process.WaitForExit(10000)) _process.Kill();
    }

    /// <summary>Writes amule.conf (EC on localhost, our folders) and returns the EC password.</summary>
    private string PrepareConfig()
    {
        Directory.CreateDirectory(ConfigDir);
        Directory.CreateDirectory(TempDir);
        Directory.CreateDirectory(IncomingDir);

        var secretFile = Path.Combine(ConfigDir, "ec-password");
        if (!File.Exists(secretFile))
        {
            File.WriteAllText(secretFile, Convert.ToHexString(RandomNumberGenerator.GetBytes(16)));
            File.SetUnixFileMode(secretFile, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        var password = File.ReadAllText(secretFile).Trim();

        var conf = new IniFile(Path.Combine(ConfigDir, "amule.conf"));
        conf.SetIfMissing("eMule", "Nick", "eMule for Mac");
        conf.SetIfMissing("eMule", "Port", "4662");
        conf.SetIfMissing("eMule", "UDPPort", "4672");
        conf.SetIfMissing("eMule", "ConnectToED2K", "1");
        conf.SetIfMissing("eMule", "ConnectToKad", "1");
        conf.SetIfMissing("eMule", "Reconnect", "1");
        conf.Set("eMule", "Autoconnect", "1");
        // like eMule: ask the router to forward our TCP/UDP ports, so we get a High ID without manual setup
        conf.Set("eMule", "UPnPEnabled", UpnpEnabled ? "1" : "0");
        conf.Set("eMule", "TempDir", TempDir);
        conf.Set("eMule", "IncomingDir", IncomingDir);
        conf.Set("ExternalConnect", "AcceptExternalConnections", "1");
        conf.Set("ExternalConnect", "ECAddress", "127.0.0.1");
        conf.Set("ExternalConnect", "ECPort", EcPort.ToString());
        conf.Set("ExternalConnect", "ECPassword", EcConnection.Md5Hex(password));
        conf.Save();
        return password;
    }
}
