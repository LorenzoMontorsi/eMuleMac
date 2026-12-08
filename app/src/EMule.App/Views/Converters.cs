using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;
using EMule.App.ViewModels;

namespace EMule.App.Views;

public static class Conv
{
    private static IImage? Res(string key) =>
        Application.Current!.TryGetResource(key, null, out var v) ? v as IImage : null;

    /// <summary>The globe on the Connect button.</summary>
    public static readonly FuncValueConverter<NetState, IImage?> Globe = new(s => Res(s switch
    {
        NetState.Connected => "IconConnected",
        NetState.Connecting => "IconConnecting",
        _ => "IconDisconnected",
    }));

    /// <summary>The small lights in the status bar.</summary>
    public static readonly FuncValueConverter<NetState, IImage?> Led = new(s => Res(s switch
    {
        NetState.Connected => "LedGreen",
        NetState.Connecting => "LedYellow",
        _ => "LedRed",
    }));
}
