# Architecture

The solution is split into three projects:

- **RefindBuilder.Core** — platform-independent domain models, hardware probe contracts and compatibility assessment.
- **RefindBuilder.Infrastructure** — Windows-only read-only discovery through WMI and the Windows registry.
- **RefindBuilder.App** — WPF desktop shell and MVVM presentation layer.

## Boundaries

The Windows inventory is evidence about what Windows can see. It is not evidence that the UEFI firmware exposes the same device before the operating system starts.

- Controller discovery records a Windows device name and its reported connection identifier. Pre-boot support remains Unverified until tested on the target firmware.
- GPU discovery does not prove that a usable UEFI GOP driver is available.
- Monitor discovery does not prove that EDID and the desired display mode are available in pre-boot.
- Secure Boot state is read as a Windows-reported state. It does not validate the signature or trust chain of an EFI binary.

## Planned rEFInd integration

The upstream rEFInd source will be integrated as a separately pinned component with its own patch history. The Windows application must not silently fork, copy, or patch the user's existing XInput repository.

The builder will eventually stage a reproducible package containing the rEFInd EFI payload, generated configuration, selected assets and a SHA-256 manifest. The package builder is not enabled in this foundation milestone.
