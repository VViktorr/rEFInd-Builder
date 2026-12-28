# rEFInd Builder

A Windows desktop application for preparing hardware-aware rEFInd boot profiles and reproducible EFI packages.

## Current status — MVP foundation

The active development branch is feature/mvp-foundation.

Implemented in this branch:
- WPF dashboard with a Polish-language dark interface.
- Read-only Windows hardware discovery for CPU, graphics adapters, displays, recognizable game controllers and USB VID/PID identifiers.
- Firmware boot-mode and Secure Boot state lookup through Windows registry values.
- Preliminary compatibility assessment with blockers, warnings and informational findings.
- Locally stored JSON boot profiles with load, edit, save and new-profile workflows.
- Validated rEFInd configuration preview and export to a standalone refind.conf file.
- Pinned official rEFInd upstream source as a Git submodule under third_party/refind, with an explicit commit lock and CI verification.
- Linux CI builds an unsigned x64 rEFInd EFI binary with GNU-EFI, checks the PE architecture and SBAT section, and uploads the binary with a SHA-256 report.
- Separate, commit-pinned reference to the experimental Patriot controller project; its hardware-specific EFI code is not automatically included.
- Core and infrastructure unit tests, plus Windows GitHub Actions build/test workflow.

Not implemented yet:
- English/localization and light theme.
- Manual hardware selection and broader device-class inventory.
- Reproducible EFI package staging with refind.conf, icons/themes, drivers and writable vars directory.
- ZIP packaging and package-level SHA-256 manifest.
- Secure Boot signing/trust-chain workflow.
- USB writing, ESP installation, backup/restore or firmware-variable management.

## Architecture

- src/RefindBuilder.Core — domain models, validation and rEFInd config generation.
- src/RefindBuilder.Infrastructure — Windows hardware discovery and local JSON profile storage.
- src/RefindBuilder.App — WPF/MVVM desktop application and user-selected text export.
- third_party/refind — canonical rEFInd source pinned to an upstream commit.
- third_party/refind.lock.json — pinned upstream and controller research references.

See docs/ARCHITECTURE.md, docs/ROADMAP.md, docs/SAFETY.md, docs/DEVELOPMENT.md and third_party/README.md.

## Build and test

Requirements: Windows 10/11 x64 and .NET 10 SDK.

    git clone --recurse-submodules https://github.com/VViktorr/rEFInd-Builder.git
    dotnet restore .\RefindBuilder.sln
    dotnet build .\RefindBuilder.sln --configuration Release
    dotnet test .\RefindBuilder.sln --configuration Release
    dotnet run --project .\src\RefindBuilder.App\RefindBuilder.App.csproj

The rEFInd EFI binary is built separately on Ubuntu using GNU-EFI. It is uploaded as an unsigned CI artifact and is not installed or included in a package yet.

## Profile data

Profiles are stored locally under %APPDATA%\rEFIndBuilder\Profiles as JSON files. They are not uploaded or synchronized.

## Safety

The application only reads system information and writes profile files or a user-selected refind.conf export. It does not write to USB/ESP media, modify EFI BootOrder/NVRAM, enroll Secure Boot keys, or overwrite Windows boot files.

Generated configuration uses timeout 0 by default, so the rEFInd menu waits for user input instead of automatically starting a selected OS. Selecting a non-empty default target together with a positive timeout can change that behaviour.

The CI-generated EFI binary is unsigned. Building it, including an SBAT section, does not make it trusted by Secure Boot or prove it works on a target machine.

Windows device visibility is not proof of UEFI pre-boot support. GPU GOP, monitor EDID and controller operation must be verified separately on the target firmware.
