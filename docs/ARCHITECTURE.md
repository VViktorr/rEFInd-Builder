# Architecture

The solution is split into three production projects and two test projects:

- **RefindBuilder.Core** — platform-independent domain models, profile validation, hardware probe contracts and rEFInd configuration generation.
- **RefindBuilder.Infrastructure** — Windows-only read-only discovery through WMI/registry, local JSON profile persistence and validated ZIP package staging.
- **RefindBuilder.App** — WPF desktop shell, MVVM presentation layer and user-selected file dialogs.
- **RefindBuilder.Core.Tests** — unit tests for profile validation, preflight assessment and refind.conf generation.
- **RefindBuilder.Infrastructure.Tests** — Windows tests for local profile storage, corrupt-file handling and EFI staging ZIP output.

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
- The generator preserves manual menu entries via scanfor manual and supports a selected theme include. Theme assets must exist in the pinned source.

## Upstream and hardware-specific research

- The canonical upstream rEFInd repository is SourceForge. It is pinned as a Git submodule at third_party/refind and its exact commit is duplicated in third_party/refind.lock.json.
- Windows CI checks out submodules recursively and verifies the checked-out SHA against the lock file.
- A separate Ubuntu CI job builds the x64 EFI application with the upstream GNU-EFI target, validates the PE32+ x86-64 image and the SBAT section, and uploads an unsigned EFI binary with build-info.txt and SHA256SUMS.txt.
- The separate VViktorr/rEFInd-XInput-Pad project is recorded as a commit-pinned research reference only. Patriot 6.4 includes a specific hardware setup and custom installer/MOK workflow; it is not vendored, built, or treated as a general-purpose controller driver.
- Any future controller code port must be reviewed as a patch against the pinned upstream tree, preserve source-file licensing, isolate device-specific assumptions and include hardware validation evidence.

## Offline EFI package staging

The package builder requires the EFI binary and its matching build-info.txt and SHA256SUMS.txt from the same extracted GitHub Actions artifact. It verifies:
- The reported file name, x86_64 architecture, unsigned/non-installed build flags, builder and upstream commits.
- The EFI binary's SHA-256 against both metadata files.
- The PE machine type (AMD64), PE32+ optional header, EFI Application subsystem and section-table bounds.
- Presence of the .sbat section (recorded in the manifest; absence does not imply Secure Boot trust).

The package tree is staged under EFI/refind/ and includes the EFI image, generated configuration, upstream icons and legal notices, an optional theme, and a vars/ directory required by use_nvram false. A manifest records file hashes, profile settings, source pin, EFI metadata and the fact that signature trust was not checked. SHA256SUMS.txt covers the staged files and package manifest but not itself.

The ZIP is file-only output. It does not create firmware entries, modify NVRAM/BootOrder, write to ESP/USB, enroll keys or alter Windows boot files. It is not an installer or a Secure Boot-ready release.
