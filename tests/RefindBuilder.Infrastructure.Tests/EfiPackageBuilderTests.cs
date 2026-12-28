using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using RefindBuilder.Core.Models;
using RefindBuilder.Core.Services;
using RefindBuilder.Infrastructure.Services;
using Xunit;

namespace RefindBuilder.Infrastructure.Tests;

public sealed class EfiPackageBuilderTests
{
    private static readonly string UpstreamCommit = new('a', 40);

    [Fact]
    public async Task BuildAsync_CreatesStagingZipWithConfigAssetsAndHashes()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var assets = CreateAssets(root);
            var efiPath = Path.Combine(root, "refind_x64.efi");
            var outputPath = Path.Combine(root, "rEFInd-profile.zip");
            CreateMinimalEfiImage(efiPath);
            CreateArtifactProvenance(root, efiPath);

            var validator = new BootProfileValidator();
            var builder = new EfiPackageBuilder(new RefindConfigGenerator(validator));
            var profile = BootProfile.CreateDefault("Test profile") with { ThemeId = "snowy" };

            var result = await builder.BuildAsync(new EfiPackageRequest(
                efiPath,
                outputPath,
                assets,
                UpstreamCommit,
                profile));

            Assert.True(File.Exists(outputPath));
            Assert.True(result.HasSbatSection);
            Assert.Equal(UpstreamCommit, result.UpstreamCommit);
            Assert.Equal("NotVerified", result.SignatureStatus);
            Assert.True(result.IncludedFileCount > 5);
            Assert.Equal(Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(outputPath))).ToLowerInvariant(), result.PackageSha256);

            using var archive = ZipFile.OpenRead(outputPath);
            Assert.Contains(archive.Entries, entry => entry.FullName == "rEFInd-Builder-Package/EFI/refind/refind_x64.efi");
            Assert.Contains(archive.Entries, entry => entry.FullName == "rEFInd-Builder-Package/EFI/refind/refind.conf");
            var patriotEntry = archive.GetEntry("rEFInd-Builder-Package/EFI/refind/patriot63.cfg");
            Assert.NotNull(patriotEntry);
            using (var patriotStream = patriotEntry!.Open())
            {
                var patriotBytes = new byte[Patriot63ConfigGenerator.FileLength];
                await patriotStream.ReadExactlyAsync(patriotBytes);
                Assert.Equal(new byte[] { 0x50, 60, 6, 0, 1, 1, 1, 1 }, patriotBytes);
            }
            Assert.Contains(archive.Entries, entry => entry.FullName == "rEFInd-Builder-Package/EFI/refind/icons/boot_win.png");
            Assert.Contains(archive.Entries, entry => entry.FullName == "rEFInd-Builder-Package/EFI/refind/fonts/liberation-mono-regular-14.png");
            Assert.Contains(archive.Entries, entry => entry.FullName == "rEFInd-Builder-Package/EFI/refind/banners/refind_banner.png");
            Assert.Contains(archive.Entries, entry => entry.FullName == "rEFInd-Builder-Package/EFI/refind/drivers_x64/ext4_x64.efi");
            Assert.Contains(archive.Entries, entry => entry.FullName == "rEFInd-Builder-Package/EFI/refind/refind-snowy.conf");
            Assert.Contains(archive.Entries, entry => entry.FullName == "rEFInd-Builder-Package/EFI/refind/snowy/banner-snowy.png");
            Assert.Contains(archive.Entries, entry => entry.FullName == "rEFInd-Builder-Package/EFI/refind/vars/README.txt");
            Assert.Contains(archive.Entries, entry => entry.FullName == "rEFInd-Builder-Package/package-manifest.json");
            Assert.Contains(archive.Entries, entry => entry.FullName == "rEFInd-Builder-Package/SHA256SUMS.txt");
            Assert.Contains(archive.Entries, entry => entry.FullName == "rEFInd-Builder-Package/provenance/build-info.txt");
            Assert.Contains(archive.Entries, entry => entry.FullName == "rEFInd-Builder-Package/provenance/SHA256SUMS.txt");
            Assert.DoesNotContain(archive.Entries, entry => entry.FullName.EndsWith("/BOOTX64.EFI", StringComparison.OrdinalIgnoreCase));

            var configEntry = archive.GetEntry("rEFInd-Builder-Package/EFI/refind/refind.conf")!;
            using var configReader = new StreamReader(configEntry.Open());
            var config = await configReader.ReadToEndAsync();
            Assert.Contains("timeout 0", config);
            Assert.Contains("use_nvram false", config);
            Assert.Contains("scanfor internal,external,optical,manual", config);
            Assert.Contains("include refind-snowy.conf", config);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task BuildAsync_RejectsNonEfiImage()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var assets = CreateAssets(root);
            var efiPath = Path.Combine(root, "not-an-efi.efi");
            var outputPath = Path.Combine(root, "out.zip");
            await File.WriteAllBytesAsync(efiPath, new byte[4096]);

            var validator = new BootProfileValidator();
            var builder = new EfiPackageBuilder(new RefindConfigGenerator(validator));

            await Assert.ThrowsAsync<InvalidDataException>(() => builder.BuildAsync(new EfiPackageRequest(
                efiPath,
                outputPath,
                assets,
                UpstreamCommit,
                BootProfile.CreateDefault())));

            Assert.False(File.Exists(outputPath));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task BuildAsync_RejectsAnUpstreamCommitThatDoesNotMatchLockFile()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var assets = CreateAssets(root);
            var efiPath = Path.Combine(root, "refind_x64.efi");
            var outputPath = Path.Combine(root, "out.zip");
            CreateMinimalEfiImage(efiPath);

            var validator = new BootProfileValidator();
            var builder = new EfiPackageBuilder(new RefindConfigGenerator(validator));

            await Assert.ThrowsAsync<InvalidDataException>(() => builder.BuildAsync(new EfiPackageRequest(
                efiPath,
                outputPath,
                assets,
                new string('b', 40),
                BootProfile.CreateDefault())));

            Assert.False(File.Exists(outputPath));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task BuildAsync_RejectsFilesystemDriverHashMismatch()
    {
        var root = CreateTemporaryDirectory();
        try
        {
            var assets = CreateAssets(root);
            var efiPath = Path.Combine(root, "refind_x64.efi");
            var outputPath = Path.Combine(root, "out.zip");
            CreateMinimalEfiImage(efiPath);
            CreateArtifactProvenance(root, efiPath);

            var driverPath = Path.Combine(root, "drivers_x64", "ext4_x64.efi");
            var driverBytes = await File.ReadAllBytesAsync(driverPath);
            driverBytes[^1] ^= 0x5A;
            await File.WriteAllBytesAsync(driverPath, driverBytes);

            var validator = new BootProfileValidator();
            var builder = new EfiPackageBuilder(new RefindConfigGenerator(validator));

            await Assert.ThrowsAsync<InvalidDataException>(() => builder.BuildAsync(new EfiPackageRequest(
                efiPath,
                outputPath,
                assets,
                UpstreamCommit,
                BootProfile.CreateDefault())));

            Assert.False(File.Exists(outputPath));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static void CreateArtifactProvenance(string directory, string efiPath)
    {
        var sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(efiPath))).ToLowerInvariant();
        var driversDirectory = Path.Combine(directory, "drivers_x64");
        Directory.CreateDirectory(driversDirectory);
        var driverPath = Path.Combine(driversDirectory, "ext4_x64.efi");
        CreateMinimalEfiImage(driverPath, subsystem: 11);
        var driverSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(driverPath))).ToLowerInvariant();
        var buildInfo = string.Join("\n", new[]
        {
            "artifact=refind_x64.efi",
            "signed=false",
            "installed=false",
            $"upstream_commit={UpstreamCommit}",
            $"builder_commit={new string('c', 40)}",
            "architecture=x86_64",
            $"sha256={sha256}",
            "filesystem_driver_count=1",
            "toolchain=test",
            "gnu_efi=test"
        }) + "\n";

        File.WriteAllText(Path.Combine(directory, "build-info.txt"), buildInfo);
        File.WriteAllText(
            Path.Combine(directory, "SHA256SUMS.txt"),
            $"{sha256}  artifacts/refind_x64.efi\n{driverSha256}  artifacts/drivers_x64/ext4_x64.efi\n");
    }

    private static string CreateAssets(string root)
    {
        var assets = Path.Combine(root, "refind-assets");
        var icons = Path.Combine(assets, "icons");
        var theme = Path.Combine(assets, "themes", "snowy");
        var themeAssets = Path.Combine(theme, "snowy");
        var fonts = Path.Combine(assets, "fonts");
        var banners = Path.Combine(assets, "banners");
        Directory.CreateDirectory(icons);
        Directory.CreateDirectory(themeAssets);
        Directory.CreateDirectory(fonts);
        Directory.CreateDirectory(banners);

        File.WriteAllBytes(Path.Combine(icons, "boot_win.png"), [1, 2, 3, 4]);
        File.WriteAllText(Path.Combine(icons, "README"), "Icon attribution.");
        File.WriteAllBytes(Path.Combine(fonts, "liberation-mono-regular-14.png"), [9, 8, 7, 6]);
        File.WriteAllBytes(Path.Combine(banners, "refind_banner.png"), [6, 7, 8, 9]);
        File.WriteAllText(Path.Combine(assets, "COPYING.txt"), "Copying notice.");
        File.WriteAllText(Path.Combine(assets, "LICENSE.txt"), "License notice.");
        File.WriteAllText(Path.Combine(assets, "CREDITS.txt"), "Credits.");
        File.WriteAllText(Path.Combine(assets, "README.txt"), "Upstream README.");
        var lockJson = JsonSerializer.Serialize(new
        {
            schemaVersion = 1,
            components = new { refind = new { commit = UpstreamCommit } }
        });
        File.WriteAllText(Path.Combine(assets, "refind.lock.json"), lockJson);
        File.WriteAllText(Path.Combine(theme, "refind-snowy.conf"), "icons_dir snowy\\nbanner snowy\\\\banner-snowy.png\\n");
        File.WriteAllBytes(Path.Combine(themeAssets, "banner-snowy.png"), [5, 6, 7, 8]);

        return assets;
    }

    private static void CreateMinimalEfiImage(string path, ushort subsystem = 10)
    {
        var image = new byte[4096];
        image[0] = (byte)'M';
        image[1] = (byte)'Z';

        const int peOffset = 0x80;
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(0x3C, 4), peOffset);
        image[peOffset] = (byte)'P';
        image[peOffset + 1] = (byte)'E';

        var coff = image.AsSpan(peOffset + 4, 20);
        BinaryPrimitives.WriteUInt16LittleEndian(coff[..2], 0x8664);
        BinaryPrimitives.WriteUInt16LittleEndian(coff[2..4], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(coff[16..18], 0xF0);

        var optional = image.AsSpan(peOffset + 24, 0xF0);
        BinaryPrimitives.WriteUInt16LittleEndian(optional[..2], 0x20B);
        BinaryPrimitives.WriteUInt16LittleEndian(optional[68..70], subsystem);

        var sectionTableOffset = peOffset + 24 + 0xF0;
        var section = image.AsSpan(sectionTableOffset, 40);
        ".sbat"u8.CopyTo(section[..5]);
        BinaryPrimitives.WriteUInt32LittleEndian(section[16..20], 16);
        BinaryPrimitives.WriteUInt32LittleEndian(section[20..24], 0x400);
        "test-sbat-content"u8[..16].CopyTo(image.AsSpan(0x400, 16));

        File.WriteAllBytes(path, image);
    }

    private static string CreateTemporaryDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), $"RefindBuilderPackageTests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }
}
