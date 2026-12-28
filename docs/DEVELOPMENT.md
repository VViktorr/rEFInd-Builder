# Development

## Requirements

- Windows 10/11 x64 for running the WPF application.
- .NET 10 SDK.
- Visual Studio 2026 or another editor with .NET 10 and WPF support.
- Git with submodule support.

## Clone, build and test

Clone with submodules enabled:

    git clone --recurse-submodules https://github.com/VViktorr/rEFInd-Builder.git
    cd rEFInd-Builder
    dotnet restore .\RefindBuilder.sln
    dotnet build .\RefindBuilder.sln --configuration Release
    dotnet test .\RefindBuilder.sln --configuration Release
    dotnet run --project .\src\RefindBuilder.App\RefindBuilder.App.csproj

When an existing checkout is missing the rEFInd source:

    git submodule update --init --recursive

The WPF application and Windows infrastructure test project target Windows. The Core project and its unit tests are platform-independent.

## Upstream rEFInd source and CI artifact

The canonical source is pinned in third_party/refind. The gitlink commit and third_party/refind.lock.json must always agree. Windows CI checks the actual submodule HEAD against that lock.

The separate Linux workflow uses the upstream GNU-EFI build target to produce refind_x64.efi. It validates that the output is a PE32+ x86-64 EFI application with an SBAT section and uploads:
- refind_x64.efi
- SHA256SUMS.txt
- build-info.txt with upstream SHA and toolchain details

Download and extract all three files into the same folder. The WPF package builder requires the matching build-info.txt and SHA256SUMS.txt next to refind_x64.efi, checks the reported hashes and source lock, and rejects a different or mismatched binary. This metadata check is useful for reproducibility but is not a cryptographic attestation or signature verification.

The output EFI artifact is unsigned. Do not copy it to a live ESP simply because CI compiled it successfully.

Do not advance the upstream pin simply by following master. Review the upstream commit, update the gitlink and lock file together, and keep the change in its own commit.

The XInput/Patriot repository is a separate, commit-pinned research input. Its full binary installer or MOK procedure must not be copied into the generic Builder. Review and port individual source patches against the pinned upstream tree.

## Local profile storage

Boot profiles are JSON documents in:

    %APPDATA%\rEFIndBuilder\Profiles

The JSON repository validates every profile before writing and uses a temporary file followed by an atomic move so an interrupted save does not leave a partially written profile at its final path.

## Configuration generation

The Core project validates a BootProfile before generating refind.conf. The application displays the generated content and exports it only after the user chooses a destination. Exporting the text file does not install rEFInd or write to an EFI System Partition.

## Offline ZIP staging

The package builder accepts only the matching unsigned x64 CI artifact files. It verifies the PE32+ x86-64 EFI application format, the EFI Application subsystem, upstream lock and SHA-256 metadata, then stages:
- EFI/refind/refind_x64.efi and generated refind.conf
- Upstream icons and their license notices
- An optional selected upstream theme
- vars/ with a note that rEFInd-specific runtime state requires a writable filesystem
- A package manifest and SHA256SUMS.txt

The EFI signature status remains not verified. The ZIP is not an installer. It creates no NVRAM entry and performs no USB/ESP writes.

## Current MVP scope

The dashboard performs read-only hardware discovery. The profile editor manages local settings. The staging exporter produces a reproducible file archive. Secure Boot signing/trust validation, device compatibility testing and any disk/firmware installation operation remain separate milestones.
