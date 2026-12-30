namespace RefindBuilder.Core.Models;

public sealed record EfiPackageRequest(
    string EfiBinaryPath,
    string OutputZipPath,
    string RefindAssetsDirectory,
    string UpstreamCommit,
    BootProfile Profile);

public sealed record EfiPackageBuildResult(
    string OutputZipPath,
    string PackageSha256,
    string EfiSha256,
    int IncludedFileCount,
    string UpstreamCommit,
    bool HasSbatSection,
    string SignatureStatus);
