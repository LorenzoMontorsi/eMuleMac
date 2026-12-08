using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using EMule.App.Services;
using EMule.App.ViewModels;
using EMule.App.Views;

namespace EMule.App;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var core = new CoreHost();
            var vm = new MainViewModel(core);
            desktop.MainWindow = new MainWindow { DataContext = vm };
            desktop.Exit += (_, _) => Task.Run(vm.Shutdown).Wait(TimeSpan.FromSeconds(40));
            _ = vm.StartAsync();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
