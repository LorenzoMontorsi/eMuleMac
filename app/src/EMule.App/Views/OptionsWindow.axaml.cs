using Avalonia.Controls;
using Avalonia.Platform.Storage;
using EMule.App.ViewModels;

namespace EMule.App.Views;

public partial class OptionsWindow : Window
{
    public OptionsWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is not OptionsViewModel vm) return;
            vm.Close = Close;
            vm.PickFolder = async () =>
            {
                var picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
                {
                    Title = "Scegli una cartella da condividere",
                    AllowMultiple = false,
                });
                return picked.Count > 0 ? picked[0].TryGetLocalPath() : null;
            };
        };
    }
}
