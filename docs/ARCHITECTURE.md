# Architecture

The solution is split into three production projects and two test projects:

- **RefindBuilder.Core** — platform-independent domain models, profile validation, hardware probe contracts and rEFInd configuration generation.
- **RefindBuilder.Infrastructure** — Windows-only read-only discovery through WMI/registry, local JSON profile persistence and validated ZIP package staging.
- **RefindBuilder.App** — WPF desktop shell, MVVM presentation layer and user-selected file dialogs.
- **RefindBuilder.Core.Tests** — unit tests for profile validation, preflight assessment and refind.conf generation.
- **RefindBuilder.Infrastructure.Tests** — Windows tests for local profile storage, import/export identity isolation, corrupt-file handling and EFI staging ZIP output.

## Boundaries

The Windows inventory is evidence about what Windows can see. It is not evidence that the UEFI firmware exposes the same device before the operating system starts.

- Controller discovery records a Windows device name and its reported connection identifier. Pre-boot support remains Unverified until tested on the target firmware.
- GPU discovery does not prove that a usable UEFI GOP driver is available.
- Monitor discovery does not prove that EDID and the desired display mode are available in pre-boot.
- Secure Boot state is read as a Windows-reported state. It does not validate the signature or trust chain of an EFI binary.

## Profiles and generated configuration

- Boot profiles are domain records in Core and are validated before save, import, export or generation.
- Infrastructure stores one JSON profile per file in the current user's roaming application-data directory.
- Profile saves and exports write a temporary file in the destination directory and replace the target only after serialization completes.
- Profile import rejects malformed, oversized or invalid JSON documents. Every imported profile receives a new local GUID and creation timestamp, so an imported ID cannot overwrite an existing local profile.
- Profile duplication copies the selected saved profile into a new profile with its own GUID. JSON export also targets the selected saved profile; unsaved editor changes must be saved first. Deletion requires explicit confirmation in the WPF UI.
- refind.conf is generated as text in Core. The WPF layer shows the preview and asks the user where to save it.
- The generator preserves manual menu entries via scanfor manual and supports the default and upstream Snowy theme layouts. Snowy's refind-snowy.conf is included at the end of generated refind.conf as the upstream instructions require.

## Upstream and hardware-specific research

- The canonical upstream rEFInd repository is SourceForge. It is pinned as a Git submodule at third_party/refind and its exact commit is duplicated in third_party/refind.lock.json.
- Windows CI checks out submodules recursively and verifies the checked-out SHA against the lock file.
- A separate Ubuntu CI job builds the x64 EFI application and six x64 filesystem drivers with GNU-EFI, checks PE architecture/subsystems and SBAT sections, and publishes the files with build-info.txt and SHA256SUMS.txt. It also publishes the pinned upstream fonts and banners.
- The separate VViktorr/rEFInd-XInput-Pad project is recorded as a commit-pinned research reference only. Patriot 6.4 includes a specific hardware setup and custom installer/MOK workflow; it is not vendored, built, or treated as a general-purpose controller driver.
- Any future controller code port must be reviewed as a patch against the pinned upstream tree, preserve source-file licensing, isolate device-specific assumptions and include hardware validation evidence.

## Offline EFI package staging

The package builder requires the entire EFI artifact extracted together: refind_x64.efi, build-info.txt, SHA256SUMS.txt and drivers_x64/. It verifies:
- The reported file name, x86_64 architecture, unsigned/non-installed build flags, builder and upstream commits, and driver count.
- The EFI binary's SHA-256 against both metadata files.
- Each filesystem driver's SHA-256, PE machine type (AMD64), PE32+ header, EFI Boot Service Driver subsystem and .sbat section.
- The main binary's PE machine type (AMD64), PE32+ header, EFI Application subsystem and section-table bounds.

The package tree is staged under EFI/refind/ and includes the EFI image, generated configuration, upstream icons, fonts, banners, x64 filesystem drivers and legal notices, an optional theme, and a vars/ directory required by use_nvram false. A manifest records file hashes, profile settings, source pin, binary metadata and the fact that signature trust was not checked. SHA256SUMS.txt covers staged files and package manifest but not itself.

The ZIP is file-only output. It does not create firmware entries, modify NVRAM/BootOrder, write to ESP/USB, enroll keys or alter Windows boot files. It is not an installer or a Secure Boot-ready release.
