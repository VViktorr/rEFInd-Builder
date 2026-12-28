# rEFInd Builder

A Windows desktop application for preparing hardware-aware rEFInd boot profiles and reproducible EFI staging packages.

## Current status — MVP foundation

The active development branch is feature/mvp-foundation.

Implemented in this branch:
- WPF dashboard with a Polish-language dark interface.
- Read-only Windows hardware discovery for CPU, graphics adapters, displays, recognizable game controllers and USB VID/PID identifiers.
- Firmware boot-mode and Secure Boot state lookup through Windows registry values.
- Preliminary compatibility assessment with blockers, warnings and informational findings.
- Locally stored JSON boot profiles with load, edit, save and new-profile workflows.
- Validated rEFInd configuration preview and export to a standalone refind.conf file.
- Pinned official rEFInd upstream source as a Git submodule, with an explicit commit lock and CI verification.
- Linux CI builds an unsigned x64 rEFInd EFI binary, verifies PE32+ x86-64 and SBAT, and publishes build-info.txt plus SHA256SUMS.txt.
- Offline ZIP package staging: validates the selected CI artifact's metadata and SHA-256, then stages EFI/refind, generated configuration, upstream icons and notices, an optional selected theme, vars/ and a package manifest.
- Separate, commit-pinned reference to the experimental Patriot controller project; its hardware-specific EFI code is not automatically included.
- Core and infrastructure unit tests, plus Windows GitHub Actions build/test workflow.

Not implemented yet:
- English/localization and light theme.
- Manual hardware selection and broader device-class inventory.
- Controller database and experimentally verified UEFI input compatibility matrix.
- Secure Boot signing and trust-chain verification.
- USB writing, ESP installation, backup/restore or firmware-variable management.

## Architecture

- src/RefindBuilder.Core — domain models, validation and rEFInd config generation.
- src/RefindBuilder.Infrastructure — Windows hardware discovery, JSON profiles and safe ZIP staging.
- src/RefindBuilder.App — WPF/MVVM desktop application and user-selected file dialogs.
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

The rEFInd EFI binary is built separately on Ubuntu using GNU-EFI. Download and extract the CI artifact so that refind_x64.efi, build-info.txt and SHA256SUMS.txt are in the same folder. The Builder verifies these files and the pinned upstream commit before packaging.

## Profile data

Profiles are stored locally under %APPDATA%\rEFIndBuilder\Profiles as JSON files. They are not uploaded or synchronized.

## Package output

The ZIP contains a manually reviewable directory tree under EFI/refind/ with refind_x64.efi, refind.conf, icons, legal notices, vars/ and an optional selected upstream theme. It also contains a package manifest and SHA256SUMS.txt. The PE image must be x86-64 PE32+ with the EFI Application subsystem. EFI signature trust is not checked.

## Safety

The application only reads system information and writes local profile files, a user-selected refind.conf, or a ZIP archive. It does not write to USB/ESP media, modify EFI BootOrder/NVRAM, enroll Secure Boot keys, or overwrite Windows boot files.

Generated configuration uses timeout 0 by default, so the rEFInd menu waits for user input instead of automatically starting a selected OS. Selecting a non-empty default target together with a positive timeout can change that behaviour.

The ZIP is a staging archive, not an installer or Secure Boot-ready release. The EFI signature is not verified; a PE32+ image and an SBAT section do not prove that firmware trusts it or that the target hardware works.
