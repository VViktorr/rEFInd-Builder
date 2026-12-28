# Development

## Requirements

- Windows 10/11 x64 for running the WPF application.
- .NET 10 SDK.
- Visual Studio 2026 or another editor with .NET 10 and WPF support.

## Build

From the repository root, run:

    dotnet restore .\RefindBuilder.sln
    dotnet build .\RefindBuilder.sln --configuration Release
    dotnet run --project .\src\RefindBuilder.App\RefindBuilder.App.csproj

The WPF application is Windows-specific. The Core project is platform-independent and can be tested separately.

## Current MVP scope

The current dashboard runs read-only hardware discovery and displays a preliminary compatibility assessment. It does not stage a bootable EFI package or modify disks, firmware variables, Secure Boot keys, or Windows boot files.
