# rEFInd Builder

A Windows desktop application for preparing hardware-aware rEFInd boot profiles and, in later milestones, reproducible EFI packages.

## Current status — MVP foundation

The active development branch is feature/mvp-foundation.

Implemented in this branch:
- WPF dashboard with a Polish-language dark interface.
- Read-only Windows hardware discovery for CPU, graphics adapters, displays, recognizable game controllers and USB VID/PID identifiers.
- Firmware boot-mode and Secure Boot state lookup through Windows registry values.
- Preliminary compatibility assessment with blockers, warnings and informational findings.
- Core domain models and validation for basic boot profiles.
- Windows GitHub Actions build workflow.

Not implemented yet:
- English/localization and light theme.
- Manual hardware selection and broader device-class inventory.
- rEFInd EFI payload integration and configuration generation.
- ZIP packaging, checksum manifest, USB writing or ESP installation.

## Architecture

- src/RefindBuilder.Core — domain models, validation and service contracts.
- src/RefindBuilder.Infrastructure — Windows WMI/registry discovery.
- src/RefindBuilder.App — WPF/MVVM desktop application.

See docs/ARCHITECTURE.md, docs/ROADMAP.md, docs/SAFETY.md and docs/DEVELOPMENT.md.

## Build

Requirements: Windows 10/11 x64 and .NET 10 SDK.

    dotnet restore .\RefindBuilder.sln
    dotnet build .\RefindBuilder.sln --configuration Release
    dotnet run --project .\src\RefindBuilder.App\RefindBuilder.App.csproj

## Safety

The current application only reads system information. It does not write to USB/ESP media, modify NVRAM or boot order, enroll Secure Boot keys, or overwrite Windows boot files.

Windows device visibility is not proof of UEFI pre-boot support. GPU GOP, monitor EDID and controller operation must be verified separately on the target firmware.
