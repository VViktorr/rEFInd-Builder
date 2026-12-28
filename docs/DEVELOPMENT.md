# Development

## Requirements

- Windows 10/11 x64 for running the WPF application.
- .NET 10 SDK.
- Visual Studio 2026 or another editor with .NET 10 and WPF support.

## Build and test

From the repository root, run:

    dotnet restore .\RefindBuilder.sln
    dotnet build .\RefindBuilder.sln --configuration Release
    dotnet test .\RefindBuilder.sln --configuration Release
    dotnet run --project .\src\RefindBuilder.App\RefindBuilder.App.csproj

The WPF application and Windows infrastructure test project target Windows. The Core project and its unit tests are platform-independent.

## Local profile storage

Boot profiles are JSON documents in:

    %APPDATA%\rEFIndBuilder\Profiles

The JSON repository validates every profile before writing and uses a temporary file followed by an atomic move so an interrupted save does not leave a partially written profile at its final path.

## Configuration generation

The Core project validates a BootProfile before generating refind.conf. The application displays the generated content and exports it only after the user chooses a destination. Exporting the text file does not install rEFInd or write to an EFI System Partition.

## Current MVP scope

The dashboard performs read-only hardware discovery. The profile editor manages local settings and a standalone configuration file. No EFI payload is packaged yet, and no disk, firmware variable, Secure Boot key, or Windows boot file is changed.
