# Third-party source policy

## rEFInd upstream

The canonical rEFInd source is maintained on SourceForge. It is checked out as a Git submodule at `third_party/refind` and pinned by the gitlink commit in this repository.

- Upstream project: https://sourceforge.net/projects/refind/
- Canonical Git URL: https://git.code.sf.net/p/refind/code
- Pinned source commit: `cf542da4459ff18535b0ae3a7910af032834e469`
- Upstream commit: 2026-01-07, "Fix build problems on Debian Testing caused by objcopy changes"

The SHA is also recorded in `refind.lock.json`. Do not replace the pinned gitlink with a moving branch or tag during reproducible builds.

## Controller integration research

The user's separate controller research repository is referenced only as a review source:

- Repository: https://github.com/VViktorr/rEFInd-XInput-Pad
- Reviewed reference: `release/patriot-6.4`
- Pinned commit: `1a95cbf82dcfa789384b18643a5d43e91c163a64`

That branch describes an experimental Patriot 6.4 build for a specific USB stick and a specific hardware setup. Its README documents 8BitDo Ultimate 2 input, an AMD-specific display/GOP experiment and a target-specific MOK/installer procedure. It is not a generally supported controller driver or a safe generic installer.

The Builder must not clone or package this project as if it were the clean upstream bootloader. Porting any code requires:
1. Reviewing the exact diff against the pinned upstream source.
2. Keeping attribution and the license notices from every copied/modified file.
3. Separating general UEFI input support from Patriot-specific device, GOP, EDID and installer assumptions.
4. Adding protocol-level host tests and hardware validation evidence.
5. Never importing its USB installer, MOK flow, firmware settings or device-specific screen routing into the generic installer without separate review and explicit user consent.


## Patriot 6.3 controller reference

The Builder pins rEFInd XInput Pad — Patriot 6.3 at commit
`56b7c1710073f49036509554fd760d68bdc91393`. Its documented 8BitDo Ultimate 2
receiver identities are `2DC8:6013` (idle/docked) and `2DC8:310B`
(active XInput). Patriot 6.3 further checks the active interface descriptor
(class `FF`, subclass `5D`, protocol `01`), an interrupt-IN endpoint and
the XInput report shape before accepting input.

The Builder uses this as a sourced device/protocol reference and keeps its
compatibility result **Unknown** until the target firmware and hardware have
traceable test evidence. The Patriot EFI is built by a separate CI workflow
for comparison; its display switching, Patriot installer, MOK workflow and
hardware-specific configuration are not imported into the generic Builder.
