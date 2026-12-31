using Windows.Storage.Pickers;
using WinRT.Interop;

namespace SingAlong.Mobile.Services;

internal static class WindowsFolderPicker
{
    public static async Task<string?> PickAsync()
    {
        var picker = new FolderPicker();
        picker.FileTypeFilter.Add("*");
        var window = (Microsoft.UI.Xaml.Window)Microsoft.Maui.Controls.Application.Current!.Windows[0].Handler!.PlatformView!;
        InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(window));
        return (await picker.PickSingleFolderAsync())?.Path;
    }
}
