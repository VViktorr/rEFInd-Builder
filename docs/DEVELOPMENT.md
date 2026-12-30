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

The separate Linux workflow uses the upstream GNU-EFI targets to produce:
- refind_x64.efi — PE32+ x86-64 EFI Application
- drivers_x64/*_x64.efi — x86-64 EFI Boot Service Drivers for supported filesystems
- fonts/ and banners/ — upstream visual resources
- SHA256SUMS.txt and build-info.txt — hashes, upstream/builder commits and toolchain details

Download and extract the whole artifact into one folder. Do not separate the EFI binary, metadata and drivers. The WPF package builder requires matching build-info.txt and SHA256SUMS.txt next to refind_x64.efi and the drivers_x64/ directory. It checks the main EFI image, each driver hash, driver count and upstream lock before staging the package.

The output EFI files are unsigned. The presence of PE headers and SBAT sections does not make them trusted by Secure Boot or prove hardware compatibility.

Do not advance the upstream pin simply by following master. Review the upstream commit, update the gitlink and lock file together, and keep the change in its own commit.

The XInput/Patriot repository is a separate, commit-pinned research input. Its full binary installer or MOK procedure must not be copied into the generic Builder. Review and port individual source patches against the pinned upstream tree.

## Patriot 6.3 portable firmware protocol tests

The portable C protocol module is kept outside the upstream rEFInd submodule
until its UEFI service integration and menu hooks are reviewed. It can be
compiled and exercised on Ubuntu without running firmware:

    bash tests/patriot63/run.sh

The runner enables strict compiler warnings plus AddressSanitizer and
UndefinedBehaviorSanitizer. It tests the documented receiver identities,
active interface and endpoint descriptor checks, packet framing and field
decoding, button mapping, stick thresholds, one-shot gestures, neutral
re-arming and strict parsing of the eight-byte `patriot63.cfg` file with safe
fallbacks. Additional tests exercise the async sample queue's overflow,
generation handling, wraparound and concurrent producer/consumer ordering.
These host tests validate portable C logic only. A separate workflow compiles
the module into an experimental x64 EFI with synchronous F1-F4 and
callback-queued asynchronous F5-F6 USB input, plus the read-only settings
loader; neither host tests nor a successful EFI link prove that the target
firmware/receiver cancellation behavior works.

## Experimental Patriot 6.3 EFI

The experimental workflow is separate from the standard clean upstream EFI:

    .github/workflows/build-patriot63-runtime.yml

It verifies the pinned rEFInd submodule, applies
`tools/apply_patriot63_uefi_port.py` to the disposable CI checkout, then builds
and uploads `refind_x64_patriot63_experimental.efi`. The patcher refuses an
unexpected upstream commit or source layout. It does not update the submodule
gitlink, the upstream repository or the standard EFI artifact.

The experimental image is unsigned and supports synchronous controller
modes F1-F4 plus callback-queued asynchronous F5-F6 input on the main menu.
The callback only places samples in a bounded queue; it does not call menu,
file or graphics services. Cancellation failure blocks further controller
use. Only the controller-mode byte is consumed from `patriot63.cfg`;
timeout, persistent logging, boot-display, UHD and auto-switch fields are not
applied. Persistent logging is disabled to avoid USB/ESP writes. DP/HDMI
display switching remains disabled. It is not selected by the normal ZIP
package builder and has not been tested on physical UEFI hardware.
Do not treat successful compilation as compatibility or Secure Boot validation.

## Local profile storage and transfer

Boot profiles are JSON documents in:

    %APPDATA%\rEFIndBuilder\Profiles

The JSON repository validates every profile before writing and uses a temporary file followed by an atomic move so an interrupted save does not leave a partially written profile at its final path.

The profile panel supports:
- Create, load, edit and save.
- Duplicate the current editor settings as a new GUID.
- Delete a selected local profile after a confirmation prompt.
- Export the selected saved profile to JSON; unsaved changes should be saved first.
- Import JSON up to 1 MB; invalid data is rejected and a fresh local GUID/timestamp is assigned to avoid overwriting an existing profile.

Imported and exported profiles are plain JSON and are not synchronized automatically.

## Configuration generation

The Core project validates a BootProfile before generating refind.conf. The application displays the generated content and exports it only after the user chooses a destination. Exporting the text file does not install rEFInd or write to an EFI System Partition.

## Offline ZIP staging

The package builder accepts only the matching unsigned x64 CI artifact. It verifies the PE32+ x86-64 application, x64 EFI Boot Service Drivers, driver hashes/count, upstream lock and SHA-256 metadata, then stages:
- EFI/refind/refind_x64.efi and generated refind.conf
- Upstream icons, fonts and banners
- x64 filesystem drivers and their license notices
- An optional supported upstream theme (default or Snowy)
- vars/ with a note that rEFInd-specific runtime state requires a writable filesystem
- A package manifest, provenance copies and SHA256SUMS.txt

The EFI signatures remain not verified. The ZIP is not an installer. It creates no NVRAM entry and performs no USB/ESP writes.

## Current MVP scope

The dashboard performs read-only hardware discovery. The profile editor manages and transfers local settings. The staging exporter produces a reproducible file archive. Secure Boot signing/trust validation, device compatibility testing and any disk/firmware installation operation remain separate milestones.
