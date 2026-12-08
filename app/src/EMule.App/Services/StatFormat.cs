using System.Globalization;
using System.Reflection;
using System.Text;
using EMule.Ec;

namespace EMule.App.Services;

/// <summary>
/// Italian translations of the core's own strings, read from aMule's po/it.po (embedded at build time).
/// The statistics tree arrives with English labels, exactly as aMule's own GUI receives it.
/// </summary>
public static class Translations
{
    private static readonly Lazy<Dictionary<string, string>> Table = new(Load);

    public static string Get(string english) =>
        Table.Value.TryGetValue(english, out var it) && it.Length > 0 ? it : english;

    private static Dictionary<string, string> Load()
    {
        var map = new Dictionary<string, string>();
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("it.po");
        if (stream is null) return map;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var id = new StringBuilder();
        var str = new StringBuilder();
        StringBuilder? target = null;
        bool haveEntry = false, fuzzy = false;

        void Finish()
        {
            if (haveEntry && !fuzzy && id.Length > 0 && str.Length > 0) map.TryAdd(id.ToString(), str.ToString());
            id.Clear(); str.Clear(); target = null; haveEntry = false; fuzzy = false;
        }

        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (line.StartsWith("msgid "))
            {
                if (haveEntry) Finish();
                haveEntry = true; target = id; id.Append(Unquote(line[6..]));
            }
            else if (line.StartsWith("msgid_plural")) target = null;
            else if (line.StartsWith("msgstr ")) { target = str; str.Append(Unquote(line[7..])); }
            else if (line.StartsWith("msgstr[0] ")) { target = str; str.Append(Unquote(line[10..])); }
            else if (line.StartsWith("msgstr[")) target = null;
            else if (line.StartsWith('"')) target?.Append(Unquote(line));
            else if (line.StartsWith("#,"))
            {
                if (haveEntry) Finish();
                fuzzy = line.Contains("fuzzy");
            }
            else if (line.Length == 0 || line.StartsWith('#'))
            {
                if (haveEntry) { Finish(); }
            }
        }
        Finish();
        return map;
    }

    private static string Unquote(string s)
    {
        s = s.Trim();
        if (s.Length >= 2 && s[0] == '"' && s[^1] == '"') s = s[1..^1];
        var sb = new StringBuilder(s.Length);
        for (var i = 0; i < s.Length; i++)
        {
            if (s[i] == '\\' && i + 1 < s.Length)
            {
                i++;
                sb.Append(s[i] switch { 'n' => '\n', 't' => '\t', _ => s[i] });
            }
            else sb.Append(s[i]);
        }
        return sb.ToString();
    }
}

/// <summary>Formats statistics tree nodes the way aMule's GUI does (CEC_StatTree_Node_Tag::GetDisplayString).</summary>
public static class StatFormat
{
    private static string T(string s) => Translations.Get(s);

    public static string Display(StatNode n)
    {
        var label = T(n.Label);
        if (label == n.Label && n.Label.EndsWith(": %s"))
            label = T(n.Label[..^4]) + ": %s";
        var args = new List<object>();
        foreach (var v in n.Values) args.Add(Value(v));
        return Printf(label, args);
    }

    private static object Value(StatValue v)
    {
        var extra = "";
        if (v.Extra is { } e)
        {
            extra = e.Type switch
            {
                EC_STATTREE_NODE_VALUE_TYPE.EC_VALUE_INTEGER => $" ({e.Int})",
                EC_STATTREE_NODE_VALUE_TYPE.EC_VALUE_DOUBLE => $" ({e.Double.ToString("0.00", CultureInfo.CurrentCulture)}%)",
                _ => $" ({Value(e with { Extra = null })})",
            };
        }
        return v.Type switch
        {
            EC_STATTREE_NODE_VALUE_TYPE.EC_VALUE_INTEGER => v.Int,
            EC_STATTREE_NODE_VALUE_TYPE.EC_VALUE_ISTRING => v.Int + extra,
            EC_STATTREE_NODE_VALUE_TYPE.EC_VALUE_BYTES => Bytes(v.Int) + extra,
            EC_STATTREE_NODE_VALUE_TYPE.EC_VALUE_ISHORT => Short(v.Int) + extra,
            EC_STATTREE_NODE_VALUE_TYPE.EC_VALUE_TIME => Time(v.Int) + extra,
            EC_STATTREE_NODE_VALUE_TYPE.EC_VALUE_SPEED => Speed(v.Int) + extra,
            EC_STATTREE_NODE_VALUE_TYPE.EC_VALUE_STRING => T(v.Text) + extra,
            EC_STATTREE_NODE_VALUE_TYPE.EC_VALUE_DOUBLE => v.Double,
            _ => v.Int,
        };
    }

    /// <summary>CastItoXBytes.</summary>
    public static string Bytes(ulong n)
    {
        if (n < 1024) return $"{n} {(n == 1 ? T("byte") : T("bytes"))}";
        double v = n / 1024.0;
        string[] units = { "KB", "MB", "GB", "TB" };
        var u = 0;
        while (v >= 1024 && u < units.Length - 1) { v /= 1024; u++; }
        return $"{v.ToString("0.00", CultureInfo.CurrentCulture)} {units[u]}";
    }

    /// <summary>CastItoIShort.</summary>
    private static string Short(ulong n) => n switch
    {
        < 1000 => n.ToString(),
        < 1_000_000 => (n / 1000.0).ToString("0", CultureInfo.CurrentCulture) + T("k"),
        < 1_000_000_000 => (n / 1e6).ToString("0.00", CultureInfo.CurrentCulture) + T("M"),
        < 1_000_000_000_000 => (n / 1e9).ToString("0.00", CultureInfo.CurrentCulture) + T("G"),
        _ => (n / 1e12).ToString("0.00", CultureInfo.CurrentCulture) + T("T"),
    };

    /// <summary>CastSecondsToHM.</summary>
    private static string Time(ulong s)
    {
        if (s < 60) return $"{s:00} {T("secs")}";
        if (s < 3600) return $"{s / 60}:{s % 60:00} {T("mins")}";
        if (s < 86400) return $"{s / 3600}:{s % 3600 / 60:00} {T("hours")}";
        return $"{s / 86400} {T("Days")} {s % 86400 / 3600:00}:{s % 3600 / 60:00} {T("hours")}";
    }

    /// <summary>CastItoSpeed.</summary>
    private static string Speed(ulong b)
    {
        if (b < 1024) return $"{b} {(b == 1 ? T("byte/sec") : T("bytes/sec"))}";
        if (b < 1048576) return (b / 1024.0).ToString("0.00", CultureInfo.CurrentCulture) + " " + T("kB/s");
        return (b / 1048576.0).ToString("0.00", CultureInfo.CurrentCulture) + " " + T("MB/s");
    }

    /// <summary>A small printf: %s %u %d %i %llu %lu %f %.Nf %g %%, each slot taking the next argument.</summary>
    public static string Printf(string fmt, IReadOnlyList<object> args)
    {
        var sb = new StringBuilder();
        var next = 0;
        for (var i = 0; i < fmt.Length; i++)
        {
            if (fmt[i] != '%' || i + 1 >= fmt.Length) { sb.Append(fmt[i]); continue; }
            if (fmt[i + 1] == '%') { sb.Append('%'); i++; continue; }
            var j = i + 1;
            while (j < fmt.Length && "0123456789.-+ #l".Contains(fmt[j])) j++;
            if (j >= fmt.Length) { sb.Append(fmt[i..]); break; }
            var spec = fmt[(i + 1)..j];
            var conv = fmt[j];
            var arg = next < args.Count ? args[next++] : "";
            var prec = spec.Contains('.') && int.TryParse(spec[(spec.IndexOf('.') + 1)..].TrimEnd('l'), out var p) ? p : -1;
            sb.Append(conv switch
            {
                'f' or 'g' or 'e' => Convert.ToDouble(arg is string ? 0 : arg).ToString(prec >= 0 ? "F" + prec : "F6", CultureInfo.CurrentCulture),
                _ => Convert.ToString(arg, CultureInfo.CurrentCulture),
            });
            i = j;
        }
        return sb.ToString();
    }
}
