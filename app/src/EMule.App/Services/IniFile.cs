namespace EMule.App.Services;

/// <summary>Minimal INI editor that keeps unknown sections, keys and order intact (amule.conf).</summary>
public sealed class IniFile
{
    private readonly string _path;
    private readonly List<string> _lines;

    public IniFile(string path)
    {
        _path = path;
        _lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : new List<string>();
    }

    private (int sectionStart, int sectionEnd) FindSection(string section)
    {
        var start = _lines.FindIndex(l => l.Trim().Equals($"[{section}]", StringComparison.OrdinalIgnoreCase));
        if (start < 0) return (-1, -1);
        var end = start + 1;
        while (end < _lines.Count && !_lines[end].TrimStart().StartsWith('[')) end++;
        return (start, end);
    }

    private int FindKey(string section, string key)
    {
        var (s, e) = FindSection(section);
        if (s < 0) return -1;
        for (var i = s + 1; i < e; i++)
        {
            var eq = _lines[i].IndexOf('=');
            if (eq > 0 && _lines[i][..eq].Trim().Equals(key, StringComparison.OrdinalIgnoreCase)) return i;
        }
        return -1;
    }

    public void Set(string section, string key, string value)
    {
        var i = FindKey(section, key);
        if (i >= 0)
        {
            _lines[i] = $"{key}={value}";
            return;
        }
        var (s, e) = FindSection(section);
        if (s < 0)
        {
            if (_lines.Count > 0 && _lines[^1].Length > 0) _lines.Add("");
            _lines.Add($"[{section}]");
            _lines.Add($"{key}={value}");
        }
        else
        {
            _lines.Insert(e, $"{key}={value}");
        }
    }

    public void SetIfMissing(string section, string key, string value)
    {
        if (FindKey(section, key) < 0) Set(section, key, value);
    }

    public void Save() => File.WriteAllLines(_path, _lines);
}
