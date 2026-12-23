using System.Text;
using EzTierList.Core.Models;
using EzTierList.Core.Storage;
using Xunit;

namespace EzTierList.Core.Tests;

public sealed class AssetStoreTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _dataDir;
    private readonly string _sourceDir;

    public AssetStoreTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"ez-tierlist-assets-{Guid.NewGuid():N}");
        _dataDir = Path.Combine(_tempDir, "data");
        _sourceDir = Path.Combine(_tempDir, "src");
        Directory.CreateDirectory(_dataDir);
        Directory.CreateDirectory(_sourceDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Theory]
    [InlineData(".png", AssetKind.Image)]
    [InlineData(".JPG", AssetKind.Image)]
    [InlineData(".webp", AssetKind.Image)]
    [InlineData(".pdf", AssetKind.File)]
    [InlineData(".txt", AssetKind.File)]
    [InlineData("", AssetKind.File)]
    public void ClassifyExtension_ReturnsExpectedKind(string ext, AssetKind expected)
    {
        Assert.Equal(expected, AssetClassifier.ClassifyExtension(ext));
    }

    [Fact]
    public async Task ImportFileAsync_CopiesAndDeduplicatesBySha256()
    {
        var store = new AssetStore(_dataDir);
        var fileA = Path.Combine(_sourceDir, "photo-a.png");
        var fileB = Path.Combine(_sourceDir, "photo-copy.png");
        var bytes = Encoding.UTF8.GetBytes("fake-png-content-12345");
        await File.WriteAllBytesAsync(fileA, bytes);
        await File.WriteAllBytesAsync(fileB, bytes);

        var recA = await store.ImportFileAsync(fileA);
        var recB = await store.ImportFileAsync(fileB);

        Assert.Equal(recA.Id, recB.Id);
        Assert.Equal(AssetKind.Image, recA.Kind);
        Assert.Equal(".png", recA.Extension);
        Assert.Single(store.ListAllRecords());

        var storedPath = store.GetAssetFilePath(recA.Id);
        Assert.NotNull(storedPath);
        Assert.True(File.Exists(storedPath));
        Assert.Equal(bytes, await File.ReadAllBytesAsync(storedPath!));
    }

    [Fact]
    public async Task CleanupOrphanedAssetsAsync_RemovesOnlyUnreferenced()
    {
        var store = new AssetStore(_dataDir);
        var keepFile = Path.Combine(_sourceDir, "keep.txt");
        var orphanFile = Path.Combine(_sourceDir, "orphan.pdf");
        await File.WriteAllTextAsync(keepFile, "keep me");
        await File.WriteAllTextAsync(orphanFile, "remove me please");

        var keepRec = await store.ImportFileAsync(keepFile);
        var orphanRec = await store.ImportFileAsync(orphanFile);

        var (removedCount, bytesReclaimed) = await store.CleanupOrphanedAssetsAsync(
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { keepRec.Id });

        Assert.Equal(1, removedCount);
        Assert.True(bytesReclaimed > 0);
        Assert.NotNull(store.GetAssetFilePath(keepRec.Id));
        Assert.Null(store.GetAssetFilePath(orphanRec.Id));
        Assert.Single(store.ListAllRecords());
    }
}
