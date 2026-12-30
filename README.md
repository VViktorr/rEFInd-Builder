# rEFInd Builder

A Windows desktop application for preparing hardware-aware rEFInd boot profiles and reproducible EFI staging packages.

## Current status — MVP foundation

The active development branch is feature/mvp-foundation.

Implemented in this branch:
- WPF dashboard with a Polish-language dark interface.
- Read-only Windows hardware discovery for CPU, graphics adapters, displays, recognizable game controllers and USB VID/PID identifiers.
- Firmware boot-mode and Secure Boot state lookup through Windows registry values.
- Preliminary compatibility assessment with blockers, warnings and informational findings.
- Local JSON boot-profile management: new, load, edit, save, duplicate, delete with confirmation, import and export. Profiles preserve the user's selected controller name; older JSON profiles remain compatible.
- Imported profiles are validated and receive new local IDs to prevent accidental replacement of existing profiles.
- Validated rEFInd configuration preview and export to a standalone refind.conf file.
- Pinned official rEFInd upstream source as a Git submodule, with an explicit commit lock and CI verification.
- Linux CI builds an unsigned x64 rEFInd EFI binary plus x64 filesystem drivers using GNU-EFI, verifies PE architecture/subsystems and SBAT, and publishes build-info.txt plus SHA256SUMS.txt.
- Offline ZIP package staging: validates the selected CI artifact's metadata and SHA-256, then stages EFI/refind, generated configuration, icons, fonts, banners, x64 filesystem drivers, legal notices, an optional selected theme, writable vars/ and a package manifest.
- Commit-pinned Patriot 6.3 reference for the 8BitDo Ultimate 2 XInput receiver. The dashboard recognizes the documented USB identities 2DC8:6013 (idle/docked) and 2DC8:310B (active XInput), while correctly leaving UEFI compatibility unconfirmed.
- UEFI diagnostic workflow: the Diagnostics view auto-discovers the newest `Patriot-log-*.zip` on Desktop/Downloads (or opens a file picker), parses `patriot63.log` and `gop63.log`, surfaces USB/XInput initialization, packet, timeout, async, loss and disconnect findings, and recommends the next test without installing drivers. The report is correlated with the last Windows hardware scan.
- Windows/UEFI dual-source display analysis: Windows WMI inventory reads monitor EDID identity, active state and DP/HDMI output technology; Patriot logs contribute GOP handles, advertised resolutions, EDID IDs and mirror BLT outcomes. The app correlates exact manufacturer/product IDs and only recommends DP↔HDMI auto-switch when at least two displays match across both sources.
- Patriot 6.3 profile editor persists controller mode F1–F6, timeout preset, logging, boot display, TV FHD/UHD preference and pad-activity auto-switch. Neutral/safe defaults are used until matching Windows and UEFI evidence is available. Packaging emits the exact eight-byte `EFI/refind/patriot63.cfg` format documented by Patriot `panel54.h`. The standard clean upstream EFI does not consume this file; a separate experimental Builder-owned EFI variant now reads and validates it.
- Separate Linux CI jobs run the pinned Patriot 6.3 reference build and a Builder-owned experimental x64 EFI variant. The experimental artifact is built from a disposable checkout of the pinned upstream tree, remains unsigned and is never substituted for the standard generic rEFInd or the normal Builder ZIP.
- Managed C# and portable C Patriot 6.3 protocol parsers, stateful button/left-stick mappers and a bounded single-producer/single-consumer async sample queue. Linux CI tests descriptor validation, report framing, signed axes, button priority/edge detection, stick thresholds/re-arming, strict eight-byte config validation, queue overflow/generations/wraparound and a two-thread producer-consumer stress case under AddressSanitizer/UndefinedBehaviorSanitizer. A separate experimental Builder-owned x64 EFI build links this C module, reads `patriot63.cfg`, validates one active 8BitDo receiver and handles F1-F4 via synchronous interrupt transfers plus F5-F6 via callback-queued asynchronous transfers. The callback only queues data; menu input is processed in the main rEFInd loop. The standard upstream EFI and normal ZIP package remain unchanged. No physical UEFI/controller testing has yet been performed. The experimental runtime currently consumes only the controller-mode byte; Patriot timeout, persistent logging, boot display, UHD and auto-switch settings are not applied. Persistent log output is deliberately disabled to avoid writes to USB/ESP.
- Core and infrastructure unit tests, plus Windows GitHub Actions build/test workflow.
- Controller evidence selection now uses an explicit priority; manual selection is rejected as catalog evidence and cannot override hardware-test records.

Not implemented yet:
- English/localization and light theme.
- Manual GPU selection, explicit per-monitor role assignment and a guided visual confirmation step for each DP/HDMI output. Windows EDID/connector inventory and UEFI GOP/EDID correlation are now present, but output-to-physical-screen mapping still requires the Patriot pattern test and user confirmation.
- Completing and validating the experimental Patriot 6.3 runtime: more resilient disconnect/reconnect handling and firmware-side diagnostics, physical validation of the optional LED endpoint `0x05`, and evidence-gated GOP/EDID DP↔HDMI switching. LED feedback is now ported for modes F2, F3, F4 and F6 when the receiver exposes the validated endpoint. F1-F4 input is synchronous and F5-F6 input is callback-queued asynchronous, but neither path has been tested on physical UEFI hardware. The X-button display toggle, auto-switch and TV UHD routing are not active in firmware. This experimental EFI is not yet selectable in the normal ZIP package UI.
- Curated controller database and experimentally verified UEFI input compatibility matrix (Windows detection, USB identity or manual selection alone never marks UEFI support as confirmed).
- Secure Boot signing and trust-chain verification.
- USB writing, ESP installation, backup/restore or firmware-variable management.

## Product direction

rEFInd Builder is an independent Windows-first hardware-aware preparation tool. Its UI, information architecture and interaction model are developed independently; rEFInd_GUI is a technical reference only, not a GUI template. Our differentiation is traceable hardware/UEFI evidence, conservative compatibility conclusions, reproducible package provenance and safe preparation without implicit firmware or disk changes.

See [docs/PRODUCT_DIRECTION.md](docs/PRODUCT_DIRECTION.md) for the competitive boundary, rules for evaluating external technical ideas and implementation priorities.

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
    dotnet restore .\\RefindBuilder.sln
    dotnet build .\\RefindBuilder.sln --configuration Release
    dotnet test .\\RefindBuilder.sln --configuration Release
    dotnet run --project .\\src\\RefindBuilder.App\\RefindBuilder.App.csproj

The rEFInd EFI and filesystem drivers are built separately on Ubuntu using GNU-EFI. Download and extract the entire Linux CI artifact; keep refind_x64.efi, build-info.txt, SHA256SUMS.txt and the drivers_x64/ directory together. The artifact also includes fonts/ and banners/. The Builder verifies the binary and every filesystem driver against the metadata before packaging.

## Profile data

Profiles are stored locally under %APPDATA%\\rEFIndBuilder\\Profiles as JSON files. They are not uploaded or synchronized. Import validates the file and assigns a new local ID; export writes the selected saved profile. Profiles may store a manually selected controller name (not a compatibility claim); older files without this field load with an empty selection. Save editor changes before exporting.

## Package output

The ZIP contains a manually reviewable directory tree under EFI/refind/ with refind_x64.efi, refind.conf, icons/, fonts/, banners/, drivers_x64/, legal notices, vars/ and an optional selected upstream theme. It also contains a package manifest, a provenance copy of the build report and SHA256SUMS.txt. The main binary must be x86-64 PE32+ EFI Application; filesystem drivers must be x86-64 PE32+ EFI Boot Service Drivers. The EFI signatures are not verified.

Currently supported theme choices in the UI are default and the upstream Snowy theme.

## Safety

The application only reads system information and writes local profile files, a user-selected refind.conf, or a ZIP archive. It does not write to USB/ESP media, modify EFI BootOrder/NVRAM, enroll Secure Boot keys, or overwrite Windows boot files.

Generated configuration uses timeout 0 by default, so the rEFInd menu waits for user input instead of automatically starting a selected OS. Selecting a non-empty default target together with a positive timeout can change that behaviour.

The ZIP is a staging archive, not an installer or Secure Boot-ready release. The EFI signatures are not verified; PE format and SBAT metadata do not prove that firmware trusts the binaries or that the target hardware works.
