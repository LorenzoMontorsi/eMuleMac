using Avalonia.Media;

namespace EMule.App.ViewModels;

public sealed class GraphSeries(string name, Color color)
{
    public string Name { get; } = name;
    public Color Color { get; } = color;
    public List<double> Values { get; } = new();
}

/// <summary>A rolling history for one of the statistics graphs.</summary>
public sealed class GraphData(string unit, double minScale, int capacity, params GraphSeries[] series)
{
    public string Unit { get; } = unit;
    public double MinScale { get; } = minScale;
    public int Capacity { get; } = capacity;
    public IReadOnlyList<GraphSeries> Series { get; } = series;
    public event Action? Changed;

    public void Add(params double[] values)
    {
        for (var i = 0; i < Series.Count && i < values.Length; i++)
        {
            var v = Series[i].Values;
            v.Add(values[i]);
            if (v.Count > Capacity) v.RemoveAt(0);
        }
        Changed?.Invoke();
    }

    public double Max() => Series.SelectMany(s => s.Values).DefaultIfEmpty(0).Max();
}
