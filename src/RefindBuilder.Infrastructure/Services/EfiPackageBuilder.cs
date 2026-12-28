using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using RefindBuilder.Core.Models;
using RefindBuilder.Core.Services;

namespace RefindBuilder.Infrastructure.Services;

public sealed class EfiPackageBuilder : IEfiPackageBuilder
{
    private const string PackageFolderName = "rEFInd-Builder-Package";
    private const int MinimumEfiSize = 4 * 1024;
    private const long MaximumEfiSize = 64 * 1024 * 1024;
    private static readonly Regex CommitPattern = new("^[0-9a-f]{40}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private readonly RefindConfigGenerator _configGenerator;
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    public EfiPackageBuilder(RefindConfigGenerator configGenerator)
    {
        _configGenerator = configGenerator ?? throw new ArgumentNullException(nameof(configGenerator));
    }

    public Task<EfiPackageBuildResult> BuildAsync(
        EfiPackageRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Task.Run(() => Build(request, cancellationToken), cancellationToken);
    }

    private EfiPackageBuildResult Build(EfiPackageRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var efiPath = Path.GetFullPath(request.EfiBinaryPath);
        var outputPath = Path.GetFullPath(request.OutputZipPath);
        var assetsPath = Path.GetFullPath(request.RefindAssetsDirectory);

        if (!File.Exists(efiPath))
        {
            throw new FileNotFoundException("Wybrany plik EFI nie istnieje.", efiPath);
        }

        if (!string.Equals(Path.GetExtension(efiPath), ".efi", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Wybierz plik z rozszerzeniem .efi.");
        }

        if (string.Equals(efiPath, outputPath, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Plik ZIP nie może nadpisać źródłowego pliku EFI.");
        }

        if (!string.Equals(Path.GetExtension(outputPath), ".zip", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Plik docelowy musi mieć rozszerzenie .zip.");
        }

        var outputDirectory = Path.GetDirectoryName(outputPath);
        if (string.IsNullOrWhiteSpace(outputDirectory) || !Directory.Exists(outputDirectory))
        {
            throw new DirectoryNotFoundException("Folder docelowy dla pakietu ZIP nie istnieje.");
        }

        if (!Directory.Exists(assetsPath))
        {
            throw new DirectoryNotFoundException("Nie znaleziono lokalnych zasobów przypiętego rEFInd. Zbuduj aplikację z pobranym submodułem.");
        }

        if (!CommitPattern.IsMatch(request.UpstreamCommit))
        {
            throw new InvalidDataException("Commit upstream rEFInd musi być pełnym 40-znakowym SHA-1.");
        }

        var lockedCommit = ReadLockedUpstreamCommit(assetsPath);
        if (!string.Equals(lockedCommit, request.UpstreamCommit, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                $"Commit upstream w żądaniu ({request.UpstreamCommit}) nie zgadza się z lock file ({lockedCommit}).");
        }

        var configText = _configGenerator.Generate(request.Profile);
        var efiInfo = InspectEfiImage(efiPath);
        var efiSha256 = CalculateSha256(efiPath);
        var provenance = VerifyBuildArtifactProvenance(efiPath, efiSha256, lockedCommit);

        var iconsSource = Path.Combine(assetsPath, "icons");
        var fontsSource = Path.Combine(assetsPath, "fonts");
        var bannersSource = Path.Combine(assetsPath, "banners");
        var driversSource = Path.Combine(Path.GetDirectoryName(efiPath)!, "drivers_x64");
        EnsureRequiredAssets(assetsPath, iconsSource, fontsSource, bannersSource, driversSource);
        var filesystemDrivers = VerifyFilesystemDriverArtifacts(
            driversSource,
            Path.Combine(Path.GetDirectoryName(efiPath)!, "SHA256SUMS.txt"),
            provenance.FilesystemDriverCount);

        ThemePackageSource? themeSource = null;
        if (!string.Equals(request.Profile.ThemeId, "default", StringComparison.OrdinalIgnoreCase))
        {
            themeSource = ResolveThemePackage(assetsPath, request.Profile.ThemeId);
        }

        var stagingRoot = Path.Combine(Path.GetTempPath(), $"RefindBuilder-{Guid.NewGuid():N}");
        var packageRoot = Path.Combine(stagingRoot, PackageFolderName);
        var temporaryZipPath = Path.Combine(outputDirectory, $".{Path.GetFileName(outputPath)}.{Guid.NewGuid():N}.tmp");

        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            var efiDirectory = Path.Combine(packageRoot, "EFI", "refind");
            Directory.CreateDirectory(efiDirectory);

            File.Copy(efiPath, Path.Combine(efiDirectory, "refind_x64.efi"), overwrite: false);
            File.WriteAllText(
                Path.Combine(efiDirectory, "refind.conf"),
                configText,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            File.WriteAllBytes(
                Path.Combine(efiDirectory, "patriot63.cfg"),
                new Patriot63ConfigGenerator().Generate(request.Profile.Patriot63));

            CopyDirectorySafely(iconsSource, Path.Combine(efiDirectory, "icons"), cancellationToken);
            CopyDirectorySafely(fontsSource, Path.Combine(efiDirectory, "fonts"), cancellationToken);
            CopyDirectorySafely(bannersSource, Path.Combine(efiDirectory, "banners"), cancellationToken);
            CopyDirectorySafely(driversSource, Path.Combine(efiDirectory, "drivers_x64"), cancellationToken);

            foreach (var legalFile in new[] { "COPYING.txt", "LICENSE.txt", "CREDITS.txt", "README.txt" })
            {
                cancellationToken.ThrowIfCancellationRequested();
                File.Copy(
                    Path.Combine(assetsPath, legalFile),
                    Path.Combine(efiDirectory, legalFile),
                    overwrite: false);
            }

            if (themeSource is not null)
            {
                if (themeSource.CopyAssetsToRefindRoot)
                {
                    File.Copy(
                        themeSource.ConfigFilePath!,
                        Path.Combine(efiDirectory, Path.GetFileName(themeSource.ConfigFilePath!)),
                        overwrite: false);
                    CopyDirectorySafely(
                        themeSource.ThemeAssetsDirectory!,
                        Path.Combine(efiDirectory, themeSource.ThemeId),
                        cancellationToken);
                }
                else
                {
                    CopyDirectorySafely(
                        themeSource.ThemeDirectory,
                        Path.Combine(efiDirectory, "themes", themeSource.ThemeId),
                        cancellationToken);
                }
            }

            var varsDirectory = Path.Combine(efiDirectory, "vars");
            Directory.CreateDirectory(varsDirectory);
            File.WriteAllText(
                Path.Combine(varsDirectory, "README.txt"),
                "rEFInd-specific runtime state is configured to use this directory (use_nvram false). " +
                "Keep this directory on a writable filesystem. It is intentionally empty in this exported package.\n",
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            var lockDestination = Path.Combine(packageRoot, "third_party", "refind.lock.json");
            Directory.CreateDirectory(Path.GetDirectoryName(lockDestination)!);
            File.Copy(Path.Combine(assetsPath, "refind.lock.json"), lockDestination, overwrite: false);

            var provenanceDirectory = Path.Combine(packageRoot, "provenance");
            Directory.CreateDirectory(provenanceDirectory);
            File.Copy(provenance.BuildInfoPath, Path.Combine(provenanceDirectory, "build-info.txt"), overwrite: false);
            File.Copy(provenance.ChecksumsPath, Path.Combine(provenanceDirectory, "SHA256SUMS.txt"), overwrite: false);

            File.WriteAllText(
                Path.Combine(packageRoot, "PACKAGE-NOTES.txt"),
                BuildPackageNotes(request.Profile, request.UpstreamCommit, efiInfo),
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            cancellationToken.ThrowIfCancellationRequested();

            var manifest = CreateManifest(
                packageRoot,
                request.Profile,
                request.UpstreamCommit,
                efiSha256,
                efiInfo,
                filesystemDrivers.Count,
                provenance,
                cancellationToken);

            File.WriteAllText(
                Path.Combine(packageRoot, "package-manifest.json"),
                JsonSerializer.Serialize(manifest, _jsonOptions),
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            var checksumLines = new List<string>();
            foreach (var file in EnumerateFilesSafely(packageRoot, cancellationToken)
                         .OrderBy(file => GetRelativePath(packageRoot, file), StringComparer.Ordinal))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var relativePath = GetRelativePath(packageRoot, file);
                var hash = CalculateSha256(file);
                checksumLines.Add($"{hash}  {relativePath}");
            }

            File.WriteAllText(
                Path.Combine(packageRoot, "SHA256SUMS.txt"),
                string.Join("\n", checksumLines) + "\n",
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            cancellationToken.ThrowIfCancellationRequested();
            using (var archive = ZipFile.Open(temporaryZipPath, ZipArchiveMode.Create))
            {
                foreach (var file in EnumerateFilesSafely(packageRoot, cancellationToken)
                             .OrderBy(file => GetRelativePath(packageRoot, file), StringComparer.Ordinal))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var relativePath = GetRelativePath(packageRoot, file);
                    var entryName = $"{PackageFolderName}/{relativePath}";
                    archive.CreateEntryFromFile(file, entryName, CompressionLevel.Optimal);
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryZipPath, outputPath, overwrite: true);

            var includedFileCount = EnumerateFilesSafely(packageRoot, cancellationToken).Count();
            return new EfiPackageBuildResult(
                outputPath,
                CalculateSha256(outputPath),
                efiSha256,
                includedFileCount,
                request.UpstreamCommit,
                efiInfo.HasSbatSection,
                "NotVerified");
        }
        finally
        {
            if (File.Exists(temporaryZipPath))
            {
                File.Delete(temporaryZipPath);
            }

            if (Directory.Exists(stagingRoot))
            {
                Directory.Delete(stagingRoot, recursive: true);
            }
        }
    }

    private static string ReadLockedUpstreamCommit(string assetsDirectory)
    {
        var lockPath = Path.Combine(assetsDirectory, "refind.lock.json");
        if (!File.Exists(lockPath))
        {
            throw new FileNotFoundException("Brak refind.lock.json w katalogu zasobów.", lockPath);
        }

        using var document = JsonDocument.Parse(File.ReadAllText(lockPath));
        if (!document.RootElement.TryGetProperty("components", out var components) ||
            !components.TryGetProperty("refind", out var refind) ||
            !refind.TryGetProperty("commit", out var commitElement))
        {
            throw new InvalidDataException("refind.lock.json nie zawiera components.refind.commit.");
        }

        var commit = commitElement.GetString();
        if (string.IsNullOrWhiteSpace(commit) || !CommitPattern.IsMatch(commit))
        {
            throw new InvalidDataException("refind.lock.json zawiera nieprawidłowy commit upstream.");
        }

        return commit;
    }

    private static EfiBuildProvenance VerifyBuildArtifactProvenance(
        string efiPath,
        string actualEfiSha256,
        string expectedUpstreamCommit)
    {
        var artifactDirectory = Path.GetDirectoryName(efiPath)
            ?? throw new InvalidDataException("Nie można ustalić katalogu artefaktu EFI.");
        var buildInfoPath = Path.Combine(artifactDirectory, "build-info.txt");
        var checksumsPath = Path.Combine(artifactDirectory, "SHA256SUMS.txt");

        if (!File.Exists(buildInfoPath) || !File.Exists(checksumsPath))
        {
            throw new FileNotFoundException(
                "Wybierz refind_x64.efi rozpakowany razem z build-info.txt i SHA256SUMS.txt z artefaktu GitHub Actions.");
        }

        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in File.ReadLines(buildInfoPath))
        {
            var separator = line.IndexOf('=');
            if (separator <= 0)
            {
                continue;
            }

            var key = line[..separator].Trim();
            var value = line[(separator + 1)..].Trim();
            if (!values.TryAdd(key, value))
            {
                throw new InvalidDataException($"build-info.txt zawiera powtórzony klucz '{key}'.");
            }
        }

        string Required(string key) =>
            values.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
                ? value
                : throw new InvalidDataException($"build-info.txt nie zawiera pola '{key}'.");

        if (!string.Equals(Required("artifact"), "refind_x64.efi", StringComparison.Ordinal))
        {
            throw new InvalidDataException("Artefakt nie został oznaczony jako refind_x64.efi.");
        }

        if (!string.Equals(Required("architecture"), "x86_64", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Raport builda nie potwierdza architektury x86_64.");
        }

        if (!string.Equals(Required("installed"), "false", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Raport builda nie może wskazywać operacji instalacyjnej.");
        }

        if (!string.Equals(Required("signed"), "false", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Ten etap obsługuje wyłącznie niepodpisany artefakt CI; podpisywanie ma osobny proces.");
        }

        var reportedUpstreamCommit = Required("upstream_commit");
        if (!string.Equals(reportedUpstreamCommit, expectedUpstreamCommit, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Commit upstream w build-info.txt nie zgadza się z refind.lock.json.");
        }

        var builderCommit = Required("builder_commit");
        if (!CommitPattern.IsMatch(builderCommit))
        {
            throw new InvalidDataException("build-info.txt zawiera nieprawidłowy builder_commit.");
        }

        var reportedSha256 = Required("sha256");
        if (!string.Equals(reportedSha256, actualEfiSha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("SHA-256 pliku EFI nie zgadza się z build-info.txt.");
        }

        var checksumMatched = File.ReadLines(checksumsPath).Any(line =>
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length >= 2 &&
                   parts[^1].Replace('\\', '/').EndsWith("refind_x64.efi", StringComparison.OrdinalIgnoreCase) &&
                   string.Equals(parts[0], actualEfiSha256, StringComparison.OrdinalIgnoreCase);
        });

        if (!checksumMatched)
        {
            throw new InvalidDataException("SHA256SUMS.txt nie potwierdza wybranego pliku refind_x64.efi.");
        }

        if (!int.TryParse(Required("filesystem_driver_count"), out var filesystemDriverCount) ||
            filesystemDriverCount <= 0)
        {
            throw new InvalidDataException("build-info.txt nie zawiera prawidłowej liczby sterowników systemów plików x86-64.");
        }

        return new EfiBuildProvenance(
            buildInfoPath,
            checksumsPath,
            builderCommit,
            filesystemDriverCount);
    }

    private static ThemePackageSource ResolveThemePackage(string assetsPath, string themeId)
    {
        var themeDirectory = Path.Combine(assetsPath, "themes", themeId);
        if (!Directory.Exists(themeDirectory))
        {
            throw new DirectoryNotFoundException($"Motyw '{themeId}' nie istnieje w przypiętym źródle rEFInd.");
        }

        // The upstream Snowy theme ships a refind-snowy.conf file and a sibling
        // snowy/ asset directory that must both live beside refind.conf.
        if (string.Equals(themeId, "snowy", StringComparison.OrdinalIgnoreCase))
        {
            var configFile = Path.Combine(themeDirectory, "refind-snowy.conf");
            var assetsDirectory = Path.Combine(themeDirectory, "snowy");
            if (!File.Exists(configFile) || !Directory.Exists(assetsDirectory))
            {
                throw new InvalidDataException("Motyw Snowy w przypiętym upstream nie ma oczekiwanych plików.");
            }

            return new ThemePackageSource(themeId, themeDirectory, configFile, assetsDirectory, true);
        }

        if (File.Exists(Path.Combine(themeDirectory, "theme.conf")))
        {
            return new ThemePackageSource(themeId, themeDirectory, null, null, false);
        }

        throw new InvalidDataException(
            $"Motyw '{themeId}' nie ma obsługiwanego pliku theme.conf. Dla tej wersji Buildera dostępny jest także upstreamowy układ motywu Snowy.");
    }

    private static IReadOnlyList<string> VerifyFilesystemDriverArtifacts(
        string driversDirectory,
        string checksumsPath,
        int expectedDriverCount)
    {
        if (!File.Exists(checksumsPath))
        {
            throw new FileNotFoundException("Brak SHA256SUMS.txt w artefakcie EFI.", checksumsPath);
        }

        var checksumLines = File.ReadLines(checksumsPath)
            .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(parts => parts.Length >= 2)
            .ToArray();

        var driverFiles = Directory.EnumerateFiles(
                driversDirectory,
                "*_x64.efi",
                SearchOption.TopDirectoryOnly)
            .OrderBy(Path.GetFileName, StringComparer.Ordinal)
            .ToArray();

        if (driverFiles.Length == 0 || driverFiles.Length != expectedDriverCount)
        {
            throw new InvalidDataException(
                $"Liczba sterowników w artefakcie ({driverFiles.Length}) nie zgadza się z build-info.txt ({expectedDriverCount}).");
        }

        foreach (var driverPath in driverFiles)
        {
            var name = Path.GetFileName(driverPath);
            var expected = checksumLines.FirstOrDefault(parts =>
                parts[^1].Replace('\\', '/').EndsWith(
                    $"drivers_x64/{name}",
                    StringComparison.OrdinalIgnoreCase));

            if (expected is null)
            {
                throw new InvalidDataException($"SHA256SUMS.txt nie zawiera sterownika {name}.");
            }

            var actual = CalculateSha256(driverPath);
            if (!string.Equals(expected[0], actual, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"SHA-256 sterownika {name} nie zgadza się z SHA256SUMS.txt.");
            }

            var driverImage = InspectEfiImage(driverPath, expectedSubsystem: 11);
            if (!driverImage.HasSbatSection)
            {
                throw new InvalidDataException($"Sterownik {name} nie zawiera sekcji .sbat.");
            }
        }

        return driverFiles.Select(Path.GetFileName).Where(name => name is not null).Cast<string>().ToArray();
    }

    private static void EnsureRequiredAssets(
        string assetsPath,
        string iconsSource,
        string fontsSource,
        string bannersSource,
        string driversSource)
    {
        if (!Directory.Exists(iconsSource) ||
            !Directory.EnumerateFiles(iconsSource, "*.png", SearchOption.TopDirectoryOnly).Any())
        {
            throw new DirectoryNotFoundException("Katalog ikon rEFInd jest niekompletny.");
        }

        foreach (var item in new[]
        {
            (Path: fontsSource, Pattern: "*.png", Message: "Nie znaleziono fontów PNG upstream rEFInd."),
            (Path: bannersSource, Pattern: "*.png", Message: "Nie znaleziono banerów PNG upstream rEFInd.")
        })
        {
            if (!Directory.Exists(item.Path) ||
                !Directory.EnumerateFiles(item.Path, item.Pattern, SearchOption.TopDirectoryOnly).Any())
            {
                throw new DirectoryNotFoundException(item.Message);
            }
        }

        if (!Directory.Exists(driversSource) ||
            !Directory.EnumerateFiles(driversSource, "*_x64.efi", SearchOption.TopDirectoryOnly).Any())
        {
            throw new DirectoryNotFoundException(
                "Brak zbudowanych sterowników systemów plików x86-64. Pobierz pełny artefakt z workflow Build rEFInd EFI.");
        }

        foreach (var fileName in new[] { "COPYING.txt", "LICENSE.txt", "CREDITS.txt", "README.txt", "refind.lock.json" })
        {
            if (!File.Exists(Path.Combine(assetsPath, fileName)))
            {
                throw new FileNotFoundException($"Brak wymaganego pliku upstream: {fileName}");
            }
        }
    }

    private static EfiImageInfo InspectEfiImage(string path, ushort expectedSubsystem = 10)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length is < MinimumEfiSize or > MaximumEfiSize)
        {
            throw new InvalidDataException($"Rozmiar pliku EFI musi mieścić się w zakresie {MinimumEfiSize}–{MaximumEfiSize} bajtów.");
        }

        Span<byte> dosHeader = stackalloc byte[64];
        stream.ReadExactly(dosHeader);
        if (dosHeader[0] != (byte)'M' || dosHeader[1] != (byte)'Z')
        {
            throw new InvalidDataException("Wybrany plik nie ma nagłówka DOS/PE.");
        }

        var peOffset = BinaryPrimitives.ReadUInt32LittleEndian(dosHeader[0x3C..0x40]);
        if (peOffset > stream.Length - 24)
        {
            throw new InvalidDataException("Nieprawidłowy offset nagłówka PE.");
        }

        stream.Position = peOffset;
        Span<byte> peHeader = stackalloc byte[24];
        stream.ReadExactly(peHeader);

        if (peHeader[0] != (byte)'P' || peHeader[1] != (byte)'E' || peHeader[2] != 0 || peHeader[3] != 0)
        {
            throw new InvalidDataException("Brak sygnatury PE.");
        }

        var machine = BinaryPrimitives.ReadUInt16LittleEndian(peHeader[4..6]);
        if (machine != 0x8664)
        {
            throw new InvalidDataException("Pakiet wymaga obrazu EFI dla architektury x86-64 (AMD64).");
        }

        var sectionCount = BinaryPrimitives.ReadUInt16LittleEndian(peHeader[6..8]);
        var optionalHeaderSize = BinaryPrimitives.ReadUInt16LittleEndian(peHeader[20..22]);
        if (sectionCount == 0 || sectionCount > 96 || optionalHeaderSize < 70)
        {
            throw new InvalidDataException("Nieprawidłowe wymiary nagłówka PE.");
        }

        var optionalHeaderOffset = checked((long)peOffset + 24);
        if (optionalHeaderOffset + optionalHeaderSize > stream.Length)
        {
            throw new InvalidDataException("Nagłówek opcjonalny PE wychodzi poza plik.");
        }

        stream.Position = optionalHeaderOffset;
        var optionalHeader = new byte[optionalHeaderSize];
        stream.ReadExactly(optionalHeader);

        var magic = BinaryPrimitives.ReadUInt16LittleEndian(optionalHeader.AsSpan(0, 2));
        if (magic != 0x20B)
        {
            throw new InvalidDataException("Obraz EFI x86-64 musi używać nagłówka PE32+.");
        }

        var subsystem = BinaryPrimitives.ReadUInt16LittleEndian(optionalHeader.AsSpan(68, 2));
        if (subsystem != expectedSubsystem)
        {
            var expectedType = expectedSubsystem == 11 ? "EFI Boot Service Driver" : "EFI Application";
            throw new InvalidDataException($"Plik PE ma nieprawidłowy subsystem. Oczekiwano {expectedType} ({expectedSubsystem}).");
        }

        var sectionTableOffset = checked(optionalHeaderOffset + optionalHeaderSize);
        if (sectionTableOffset + (long)sectionCount * 40 > stream.Length)
        {
            throw new InvalidDataException("Tabela sekcji PE wychodzi poza plik.");
        }

        var hasSbat = false;
        stream.Position = sectionTableOffset;
        Span<byte> sectionHeader = stackalloc byte[40];
        for (var index = 0; index < sectionCount; index++)
        {
            stream.ReadExactly(sectionHeader);
            var name = Encoding.ASCII.GetString(sectionHeader[..8]).TrimEnd('\0');
            var rawSize = BinaryPrimitives.ReadUInt32LittleEndian(sectionHeader[16..20]);
            var rawPointer = BinaryPrimitives.ReadUInt32LittleEndian(sectionHeader[20..24]);

            if (name.Equals(".sbat", StringComparison.OrdinalIgnoreCase))
            {
                if (rawSize == 0 || (long)rawPointer + rawSize > stream.Length)
                {
                    throw new InvalidDataException("Sekcja .sbat ma nieprawidłowe granice w pliku PE.");
                }

                hasSbat = true;
            }
        }

        return new EfiImageInfo(hasSbat);
    }

    private static object CreateManifest(
        string packageRoot,
        BootProfile profile,
        string upstreamCommit,
        string efiSha256,
        EfiImageInfo efiInfo,
        int filesystemDriverCount,
        EfiBuildProvenance provenance,
        CancellationToken cancellationToken)
    {
        var files = new List<object>();
        foreach (var file in EnumerateFilesSafely(packageRoot, cancellationToken)
                     .OrderBy(file => GetRelativePath(packageRoot, file), StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            files.Add(new
            {
                path = GetRelativePath(packageRoot, file),
                sha256 = CalculateSha256(file),
                sizeBytes = new FileInfo(file).Length
            });
        }

        return new
        {
            schemaVersion = 1,
            packageType = "manual-efi-staging",
            createdAtUtc = DateTimeOffset.UtcNow,
            profile = new
            {
                profile.Id,
                profile.Name,
                profile.TimeoutSeconds,
                profile.ShowToolsMenu,
                profile.ThemeId,
                profile.DefaultSelection,
                profile.ScanInternal,
                profile.ScanExternal,
                profile.ScanOptical
            },
            upstream = new
            {
                repository = "https://git.code.sf.net/p/refind/code",
                commit = upstreamCommit
            },
            buildProvenance = new
            {
                builderCommit = provenance.BuilderCommit,
                sha256ManifestMatched = true,
                buildInfoMatched = true,
                sourceArtifactSigned = false
            },
            efiBinary = new
            {
                path = "EFI/refind/refind_x64.efi",
                architecture = "x86_64",
                peFormat = "PE32+",
                subsystem = "EFI Application",
                sha256 = efiSha256,
                sbatSectionPresent = efiInfo.HasSbatSection,
                signatureStatus = "not-verified",
                filesystemDriverCount,
                filesystemDriversSigned = false
            },
            installation = new
            {
                installed = false,
                firmwareBootEntryCreated = false,
                secureBootKeysChanged = false,
                nvramModified = false,
                requiresManualReview = true
            },
            files
        };
    }

    private static string BuildPackageNotes(BootProfile profile, string upstreamCommit, EfiImageInfo efiInfo)
    {
        var sbatStatus = efiInfo.HasSbatSection ? "present" : "not present";
        return $"""
            rEFInd Builder — manual EFI staging package

            Layout:
              EFI/refind/refind_x64.efi
              EFI/refind/refind.conf
              EFI/refind/patriot63.cfg (Patriot 6.3 eight-byte settings)
              EFI/refind/icons/
              EFI/refind/vars/
              EFI/refind/themes/ (only when a non-default theme was selected)

            Profile: {profile.Name}
            Upstream source commit: {upstreamCommit}
            SBAT section: {sbatStatus}
            EFI signature status: NOT VERIFIED

            This archive only stages files. It does NOT install rEFInd, create a firmware
            boot entry, change EFI BootOrder/NVRAM, enrol Secure Boot keys, format a disk,
            write to an EFI System Partition, or modify Windows boot files.

            Review your firmware's Secure Boot state and the EFI binary's trust/signature
            status before attempting to boot it. A PE32+ x86-64 image and an SBAT section
            do not prove that firmware trusts the image or that the target hardware works.

            The configuration uses use_nvram false. Keep EFI/refind/vars on a writable
            filesystem; rEFInd stores its own runtime variables there.

            EFI/refind/patriot63.cfg is generated in the exact eight-byte format used by
            Patriot 6.3 (panel54.h): controller polling mode, timeout preset, logging,
            TV resolution, boot display and automatic display switching on controller
            activity. The pinned upstream rEFInd image in this package does not yet read
            this Patriot-specific file; it becomes active only with the Builder's Patriot
            runtime port. No display switching or XInput support is implied by this file alone.

            The ZIP includes the upstream font and banner resources plus the x64 filesystem
            drivers produced by the matching CI build. Firmware registration or removable
            media fallback-path setup is a separate, manual step.
            """;
    }

    private static void CopyDirectorySafely(
        string sourceDirectory,
        string destinationDirectory,
        CancellationToken cancellationToken)
    {
        var sourceAttributes = File.GetAttributes(sourceDirectory);
        if ((sourceAttributes & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidDataException($"Nie można kopiować katalogu będącego punktem ponownej analizy: {sourceDirectory}");
        }

        Directory.CreateDirectory(destinationDirectory);

        foreach (var directory in Directory.EnumerateDirectories(sourceDirectory))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var attributes = File.GetAttributes(directory);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidDataException($"Zasoby nie mogą zawierać dowiązań ani punktów ponownej analizy: {directory}");
            }

            CopyDirectorySafely(
                directory,
                Path.Combine(destinationDirectory, Path.GetFileName(directory)),
                cancellationToken);
        }

        foreach (var file in Directory.EnumerateFiles(sourceDirectory))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var attributes = File.GetAttributes(file);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidDataException($"Zasoby nie mogą zawierać dowiązań ani punktów ponownej analizy: {file}");
            }

            File.Copy(file, Path.Combine(destinationDirectory, Path.GetFileName(file)), overwrite: false);
        }
    }

    private static IEnumerable<string> EnumerateFilesSafely(
        string directory,
        CancellationToken cancellationToken)
    {
        foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var attributes = File.GetAttributes(file);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidDataException($"Pakiet nie może zawierać dowiązań ani punktów ponownej analizy: {file}");
            }

            yield return file;
        }
    }

    private static string GetRelativePath(string root, string file) =>
        Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/');

    private static string CalculateSha256(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    private sealed record EfiImageInfo(bool HasSbatSection);

    private sealed record ThemePackageSource(
        string ThemeId,
        string ThemeDirectory,
        string? ConfigFilePath,
        string? ThemeAssetsDirectory,
        bool CopyAssetsToRefindRoot);

    private sealed record EfiBuildProvenance(
        string BuildInfoPath,
        string ChecksumsPath,
        string BuilderCommit,
        int FilesystemDriverCount);
}
