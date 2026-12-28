# Architecture

The solution is split into three production projects and two test projects:

- **RefindBuilder.Core** — platform-independent domain models, profile validation, hardware probe contracts and rEFInd configuration generation.
- **RefindBuilder.Infrastructure** — Windows-only read-only discovery through WMI/registry and local JSON profile persistence.
- **RefindBuilder.App** — WPF desktop shell, MVVM presentation layer and a SaveFileDialog-based text export adapter.
- **RefindBuilder.Core.Tests** — unit tests for profile validation, preflight assessment and refind.conf generation.
- **RefindBuilder.Infrastructure.Tests** — Windows tests for local profile repository round-tripping and corrupt-file handling.

## Boundaries

The Windows inventory is evidence about what Windows can see. It is not evidence that the UEFI firmware exposes the same device before the operating system starts.

- Controller discovery records a Windows device name and its reported connection identifier. Pre-boot support remains Unverified until tested on the target firmware.
- GPU discovery does not prove that a usable UEFI GOP driver is available.
- Monitor discovery does not prove that EDID and the desired display mode are available in pre-boot.
- Secure Boot state is read as a Windows-reported state. It does not validate the signature or trust chain of an EFI binary.

## Profiles and generated configuration

- Boot profiles are domain records in Core and are validated before save or generation.
- Infrastructure stores one JSON profile per file in the current user's roaming application-data directory.
- Profile saves write a temporary file in the same directory and move it over the destination only after serialization completes.
- refind.conf is generated as text in Core. The WPF layer shows the preview and asks the user where to save it.
- A generated configuration is not a bootable package. Theme identifiers currently remain profile metadata until the package builder stages the referenced theme assets.

## Planned rEFInd integration

The upstream rEFInd source will be integrated as a separately pinned component with its own patch history. The Windows application must not silently fork, copy, or patch the user's existing XInput repository.

The builder will eventually stage a reproducible package containing the rEFInd EFI payload, generated configuration, selected assets and a SHA-256 manifest. The package builder is not enabled in this milestone.
