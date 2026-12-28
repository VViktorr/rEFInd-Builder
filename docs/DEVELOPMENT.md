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

## Upstream rEFInd source

The canonical source is pinned in third_party/refind. The gitlink commit and third_party/refind.lock.json must always agree. CI checks the actual submodule HEAD against that lock.

Do not advance the upstream pin simply by following master. Review the upstream commit, update the gitlink and lock file together, and keep the change in its own commit.

The XInput/Patriot repository is a separate, commit-pinned research input. Its full binary installer or MOK procedure must not be copied into the generic Builder. Review and port individual source patches against the pinned upstream tree.

## Local profile storage

Boot profiles are JSON documents in:

    %APPDATA%\rEFIndBuilder\Profiles

The JSON repository validates every profile before writing and uses a temporary file followed by an atomic move so an interrupted save does not leave a partially written profile at its final path.

## Configuration generation

The Core project validates a BootProfile before generating refind.conf. The application displays the generated content and exports it only after the user chooses a destination. Exporting the text file does not install rEFInd or write to an EFI System Partition.

## Current MVP scope

The dashboard performs read-only hardware discovery. The profile editor manages local settings and a standalone configuration file. The pinned upstream source is present but not yet compiled into an EFI artifact by the Windows application or CI. No disk, firmware variable, Secure Boot key, or Windows boot file is changed.
