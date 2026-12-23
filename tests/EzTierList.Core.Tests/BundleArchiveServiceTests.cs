using System.IO.Compression;
using System.Text;
using EzTierList.Core.Models;
using EzTierList.Core.Storage;
using Xunit;

namespace EzTierList.Core.Tests;

public sealed class BundleArchiveServiceTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _sourceDataDir;
    private readonly string _targetDataDir;
    private readonly string _filesDir;

    public BundleArchiveServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"ez-tierlist-bundle-{Guid.NewGuid():N}");
        _sourceDataDir = Path.Combine(_tempDir, "source-data");
        _targetDataDir = Path.Combine(_tempDir, "target-data");
        _filesDir = Path.Combine(_tempDir, "files");
        Directory.CreateDirectory(_sourceDataDir);
        Directory.CreateDirectory(_targetDataDir);
        Directory.CreateDirectory(_filesDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task ExportAndImportTierList_RoundTripsAssetsAndStructure()
    {
        var sourceStore = new AssetStore(_sourceDataDir);
        var sourceBundle = new BundleArchiveService(sourceStore);

        var imgPath = Path.Combine(_filesDir, "cover.png");
        var docPath = Path.Combine(_filesDir, "notes.txt");
        var imgBytes = Encoding.UTF8.GetBytes("binary-image-data-xyz");
        var docBytes = Encoding.UTF8.GetBytes("some attached document content");
        await File.WriteAllBytesAsync(imgPath, imgBytes);
        await File.WriteAllBytesAsync(docPath, docBytes);

        var imgRec = await sourceStore.ImportFileAsync(imgPath);
        var docRec = await sourceStore.ImportFileAsync(docPath);

        var tierS = new TierRow { Name = "S", ColorHex = "#E06C75" };
        var tierA = new TierRow { Name = "A", ColorHex = "#E59A6B" };
        var original = new TierListDocument
        {
            Title = "Portable Tier List",
            Description = "Testing full zip round trip",
            IconAssetId = imgRec.Id,
            Tiers = [tierS, tierA]
        };
        original.AddItem(new TierItem { Label = "Image Item", AssetId = imgRec.Id }, tierS.Id);
        original.AddItem(new TierItem { Label = "File With Cover", AssetId = docRec.Id, CoverAssetId = imgRec.Id }, tierA.Id);
        original.AddItem(new TierItem { Label = "Text Only" });

        var zipPath = Path.Combine(_tempDir, "export-list.zip");
        await sourceBundle.ExportTierListAsync(original, zipPath);
        Assert.True(File.Exists(zipPath));

        // Import into a completely separate AssetStore.
        var targetStore = new AssetStore(_targetDataDir);
        var targetBundle = new BundleArchiveService(targetStore);
        var firstImport = await targetBundle.ImportBundleAsync(zipPath);
        var secondImport = await targetBundle.ImportBundleAsync(zipPath);

        Assert.Equal(BundleKind.TierList, firstImport.Kind);
        Assert.NotNull(firstImport.TierList);
        Assert.NotNull(secondImport.TierList);
        Assert.Empty(firstImport.Warnings);
        Assert.Equal(2, firstImport.ImportedAssetCount);

        var imported = firstImport.TierList!;
        Assert.NotEqual(original.Id, imported.Id);
        Assert.NotEqual(imported.Id, secondImport.TierList!.Id);
        Assert.Equal("Portable Tier List", imported.Title);
        Assert.Equal(2, imported.Tiers.Count);
        Assert.Single(imported.Tiers[0].ItemIds);
        Assert.Single(imported.Tiers[1].ItemIds);
        Assert.Single(imported.UnrankedItemIds);

        var importedFileItem = imported.Items[imported.Tiers[1].ItemIds[0]];
        var importedDocPath = targetStore.GetAssetFilePath(importedFileItem.AssetId);
        var importedCoverPath = targetStore.GetAssetFilePath(importedFileItem.CoverAssetId);
        var importedIconPath = targetStore.GetAssetFilePath(imported.IconAssetId);
        Assert.NotNull(importedDocPath);
        Assert.NotNull(importedCoverPath);
        Assert.NotNull(importedIconPath);
        Assert.Equal(docBytes, await File.ReadAllBytesAsync(importedDocPath!));
        Assert.Equal(imgBytes, await File.ReadAllBytesAsync(importedCoverPath!));
        Assert.Equal(imgBytes, await File.ReadAllBytesAsync(importedIconPath!));
    }

    [Fact]
    public async Task ExportAndImportTemplate_RoundTripsStarterItemAssets()
    {
        var sourceStore = new AssetStore(_sourceDataDir);
        var sourceBundle = new BundleArchiveService(sourceStore);

        var filePath = Path.Combine(_filesDir, "sample.webp");
        var bytes = Encoding.UTF8.GetBytes("webp-bytes");
        await File.WriteAllBytesAsync(filePath, bytes);
        var rec = await sourceStore.ImportFileAsync(filePath);

        var template = new TierTemplate
        {
            Name = "Starter Kit",
            Description = "Reusable kit",
            IconAssetId = rec.Id,
            Tiers = [new TierDefinition { Name = "S", Color = "#E06C75" }],
            StarterItems = [new TierItem { Label = "Starter 1", AssetId = rec.Id }]
        };

        var zipPath = Path.Combine(_tempDir, "export-template.zip");
        await sourceBundle.ExportTemplateAsync(template, zipPath);

        var targetStore = new AssetStore(_targetDataDir);
        var targetBundle = new BundleArchiveService(targetStore);
        var result = await targetBundle.ImportBundleAsync(zipPath);

        Assert.Equal(BundleKind.Template, result.Kind);
        Assert.NotNull(result.Template);
        Assert.NotEqual(template.Id, result.Template!.Id);
        Assert.Equal("Starter Kit", result.Template.Name);
        Assert.Single(result.Template.StarterItems);
        var importedPath = targetStore.GetAssetFilePath(result.Template.StarterItems[0].AssetId);
        var importedTemplateIconPath = targetStore.GetAssetFilePath(result.Template.IconAssetId);
        Assert.NotNull(importedPath);
        Assert.NotNull(importedTemplateIconPath);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(importedPath!));
        Assert.Equal(bytes, await File.ReadAllBytesAsync(importedTemplateIconPath!));
    }

    [Fact]
    public async Task ImportBundleAsync_RejectsZipSlipPathTraversal()
    {
        var badZipPath = Path.Combine(_tempDir, "malicious.zip");
        using (var fs = File.Create(badZipPath))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            var evilEntry = zip.CreateEntry("../evil.txt");
            await using var writer = new StreamWriter(evilEntry.Open());
            await writer.WriteAsync("nope");
        }

        var store = new AssetStore(_targetDataDir);
        var service = new BundleArchiveService(store);

        await Assert.ThrowsAsync<InvalidDataException>(() => service.ImportBundleAsync(badZipPath));
    }
}
