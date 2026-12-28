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

## Upstream and hardware-specific research

- The canonical upstream rEFInd repository is SourceForge. It is pinned as a Git submodule at third_party/refind and its exact commit is duplicated in third_party/refind.lock.json.
- Windows CI checks out submodules recursively and verifies the checked-out SHA against the lock file.
- A separate Ubuntu CI job builds the x64 EFI application with the upstream GNU-EFI target, validates the PE32+ x86-64 image and the SBAT section, and uploads an unsigned EFI binary with a SHA-256 report. This is a build artifact, not a signed release, complete bootable package or hardware-tested image.
- The separate VViktorr/rEFInd-XInput-Pad project is recorded as a commit-pinned research reference only. Patriot 6.4 includes a specific hardware setup and custom installer/MOK workflow; it is not vendored, built, or treated as a general-purpose controller driver.
- Any future controller code port must be reviewed as a patch against the pinned upstream tree, preserve source-file licensing, isolate device-specific assumptions and include hardware validation evidence.

The eventual package builder will stage the rEFInd EFI payload, generated configuration, selected assets, writable vars directory and a package-level SHA-256 manifest. Installation features remain a separate milestone.
