using EzTierList.Core.Models;
using EzTierList.Core.Storage;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage;
using Windows.Storage.FileProperties;

namespace EzTierList.App.Services;

public sealed class AssetVisualService
{
    private readonly Dictionary<string, ImageSource> _cache = new(StringComparer.OrdinalIgnoreCase);
    private AssetStore _assetStore;

    public AssetVisualService(AssetStore assetStore)
    {
        _assetStore = assetStore;
    }

    public void UpdateAssetStore(AssetStore assetStore)
    {
        _assetStore = assetStore;
        _cache.Clear();
    }

    public void ClearCache() => _cache.Clear();

    public async Task<ImageSource?> GetThumbnailAsync(string? assetId)
    {
        if (string.IsNullOrWhiteSpace(assetId))
        {
            return null;
        }

        if (_cache.TryGetValue(assetId, out var cached))
        {
            return cached;
        }

        var record = _assetStore.TryGetRecord(assetId);
        var path = _assetStore.GetAssetFilePath(assetId);
        if (record is null || path is null)
        {
            return null;
        }

        try
        {
            if (record.Kind == AssetKind.Image)
            {
                var bitmap = new BitmapImage
                {
                    DecodePixelWidth = 256
                };

                var bytes = await File.ReadAllBytesAsync(path);
                using var ms = new MemoryStream(bytes);
                using var ras = ms.AsRandomAccessStream();
                await bitmap.SetSourceAsync(ras);

                _cache[assetId] = bitmap;
                return bitmap;
            }
            else
            {
                var storageFile = await StorageFile.GetFileFromPathAsync(path);
                using var thumb = await storageFile.GetThumbnailAsync(
                    ThumbnailMode.SingleItem,
                    192,
                    ThumbnailOptions.ResizeThumbnail);

                if (thumb is not null)
                {
                    var bitmap = new BitmapImage();
                    await bitmap.SetSourceAsync(thumb);
                    _cache[assetId] = bitmap;
                    return bitmap;
                }
            }
        }
        catch
        {
            // Fallback to glyph + extension badge when decoding fails.
        }

        return null;
    }
}
