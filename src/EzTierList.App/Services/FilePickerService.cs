using Microsoft.UI.Xaml;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace EzTierList.App.Services;

public sealed class FilePickerService
{
    private Window? _window;

    public void AttachWindow(Window window) => _window = window;

    private nint GetWindowHandle()
    {
        if (_window is null)
        {
            throw new InvalidOperationException("Main window is not attached to FilePickerService.");
        }

        return WindowNative.GetWindowHandle(_window);
    }

    public async Task<IReadOnlyList<StorageFile>> PickFilesAsync()
    {
        var picker = new FileOpenPicker
        {
            ViewMode = PickerViewMode.Thumbnail,
            SuggestedStartLocation = PickerLocationId.PicturesLibrary
        };
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, GetWindowHandle());

        var files = await picker.PickMultipleFilesAsync();
        return files ?? [];
    }

    public async Task<StorageFile?> PickSingleFileAsync()
    {
        var picker = new FileOpenPicker
        {
            ViewMode = PickerViewMode.List,
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary
        };
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, GetWindowHandle());
        return await picker.PickSingleFileAsync();
    }

    public async Task<StorageFile?> PickImageAsync()
    {
        var picker = new FileOpenPicker
        {
            ViewMode = PickerViewMode.Thumbnail,
            SuggestedStartLocation = PickerLocationId.PicturesLibrary
        };
        picker.FileTypeFilter.Add(".png");
        picker.FileTypeFilter.Add(".jpg");
        picker.FileTypeFilter.Add(".jpeg");
        picker.FileTypeFilter.Add(".webp");
        picker.FileTypeFilter.Add(".bmp");
        picker.FileTypeFilter.Add(".gif");
        picker.FileTypeFilter.Add(".ico");
        InitializeWithWindow.Initialize(picker, GetWindowHandle());
        return await picker.PickSingleFileAsync();
    }

    public async Task<StorageFile?> PickZipToOpenAsync()
    {
        var picker = new FileOpenPicker
        {
            ViewMode = PickerViewMode.List,
            SuggestedStartLocation = PickerLocationId.Downloads
        };
        picker.FileTypeFilter.Add(".zip");
        InitializeWithWindow.Initialize(picker, GetWindowHandle());
        return await picker.PickSingleFileAsync();
    }

    public async Task<StorageFile?> PickZipToSaveAsync(string suggestedFileName)
    {
        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = SanitizeFileName(suggestedFileName)
        };
        picker.FileTypeChoices.Add("Tier List Bundle (ZIP)", [".zip"]);
        InitializeWithWindow.Initialize(picker, GetWindowHandle());
        return await picker.PickSaveFileAsync();
    }

    public async Task<StorageFolder?> PickFolderAsync()
    {
        var picker = new FolderPicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary
        };
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, GetWindowHandle());
        return await picker.PickSingleFolderAsync();
    }

    private static string SanitizeFileName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "tier-list";
        }

        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name.Trim().Select(c => invalid.Contains(c) ? '-' : c).ToArray());
        return string.IsNullOrWhiteSpace(cleaned) ? "tier-list" : cleaned;
    }
}
