using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using EMule.App.ViewModels;

namespace EMule.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        // double-click: download a result, connect to a server, open a shared file — as in eMule
        ResultsGrid.DoubleTapped += (_, _) =>
        {
            if (Vm is { SelectedResult: { } item } vm) vm.DownloadSelectedCommand.Execute(item);
        };
        ServersGrid.DoubleTapped += (_, _) =>
        {
            if (Vm is { SelectedServer: { } s } vm) vm.ConnectToServerCommand.Execute(s);
        };
        SharedGrid.DoubleTapped += (_, _) => Vm?.OpenSharedFileCommand.Execute(null);

        // multi-selection, so context-menu actions apply to every selected row
        DownloadsGrid.SelectionChanged += (_, _) =>
        {
            if (Vm is { } vm) vm.SelectedDownloads = DownloadsGrid.SelectedItems.OfType<DownloadItem>().ToList();
        };
        ResultsGrid.SelectionChanged += (_, _) =>
        {
            if (Vm is { } vm) vm.SelectedResults = ResultsGrid.SelectedItems.OfType<SearchResultItem>().ToList();
        };
        DownloadsGrid.KeyDown += (_, e) =>
        {
            if (e.Key is Key.Delete or Key.Back) Vm?.CancelDownloadCommand.Execute(null);
        };
        ResultsGrid.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) Vm?.DownloadSelectedCommand.Execute(null);
        };

        // log windows follow the newest line
        LogBox.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty) LogBox.CaretIndex = LogBox.Text?.Length ?? 0;
        };
        ServerInfoBox.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty) ServerInfoBox.CaretIndex = ServerInfoBox.Text?.Length ?? 0;
        };

        DataContextChanged += (_, _) =>
        {
            if (Vm is not { } vm) return;
            vm.Confirm = ConfirmAsync;
            vm.CopyToClipboard = async text =>
            {
                if (Clipboard is { } cb) await cb.SetTextAsync(text);
            };
            vm.ShowOptions = async options => await new OptionsWindow { DataContext = options }.ShowDialog(this);
        };
    }

    private MainViewModel? Vm => DataContext as MainViewModel;

    /// <summary>eMule's Yes/No question box.</summary>
    private async Task<bool> ConfirmAsync(string question)
    {
        var result = false;
        var dialog = new Window
        {
            Title = "eMule",
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
        };
        var yes = new Button { Content = "Sì", MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center, IsDefault = true };
        var no = new Button { Content = "No", MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center, IsCancel = true };
        yes.Click += (_, _) => { result = true; dialog.Close(); };
        no.Click += (_, _) => dialog.Close();
        dialog.Content = new StackPanel
        {
            Margin = new Avalonia.Thickness(20),
            Spacing = 16,
            MaxWidth = 460,
            Children =
            {
                new TextBlock { Text = question, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { yes, no },
                },
            },
        };
        await dialog.ShowDialog(this);
        return result;
    }
}
