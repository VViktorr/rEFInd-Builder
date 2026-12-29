# Patriot 6.3 runtime port — implementation boundary

## Pinned reference

The only active controller reference for this branch is Patriot 6.3 at commit
56b7c1710073f49036509554fd760d68bdc91393, recorded in
third_party/refind.lock.json. Do not mix it with the older/stale Patriot 6.4
notes or move the pin without reviewing the new source diff.

## What this branch can do today

- Detect the Windows USB identities documented by the reference (2DC8:6013
  docked/idle and 2DC8:310B active XInput) without claiming pre-boot support.
- Import and correlate Windows inventory with UEFI diagnostic logs.
- Generate the eight-byte Patriot profile file.
- Parse the reference XInput packet format and map reports to logical menu
  actions in managed C# code. Tests cover packet framing, endpoint bounds,
  button edge detection and priority, signed axes, the 8,500 dead zone, the
  15,500 activation threshold, one-shot stick gestures and neutral re-arming.
- A separate portable C module validates the known USB device identity,
  active interface tuple, unique interrupt-IN endpoint and XInput report,
  maps button/left-stick state to logical menu actions and validates the exact
  eight-byte `patriot63.cfg` format with conservative defaults on malformed or
  unknown-version data. Host tests exercise these pieces under
  AddressSanitizer and UndefinedBehaviorSanitizer.
- A Builder-owned experimental x64 EFI variant now links this C module into the
  pinned rEFInd build. It reads `patriot63.cfg` beside the EFI application,
  rejects missing/invalid settings to the disabled default, discovers exactly
  one active receiver, validates its USB descriptors and performs synchronous
  interrupt-IN polling for controller modes F1-F4. Mapped actions are offered
  to rEFInd's main menu while keyboard and pointer input retain priority.
- The experimental build is a separate CI artifact. The standard clean upstream
  EFI and normal Builder ZIP remain unchanged. The experimental image is
  unsigned and has not been tested on physical UEFI hardware; no hardware
  compatibility is claimed.

## Runtime port work still required

The experimental adapter currently covers synchronous controller modes F1-F4
on rEFInd's main menu only. The following work remains before this feature can
be considered complete or moved into the normal Builder package:

1. Implement asynchronous F5/F6 transfer scheduling with a bounded,
   callback-safe producer/consumer queue, explicit transfer cancellation and
   generation handling. Do not call menu, file or graphics services from the
   USB callback.
2. Strengthen hotplug/reconnect handling and verify that all synchronous USB
   operations have bounded latency across the firmware implementations to be
   supported. The current adapter performs periodic discovery and simple
   connection checks; this is not yet a broad firmware compatibility layer.
3. Add firmware-side diagnostics for device discovery, transfer status,
   timeouts, malformed packets and reconnects, with bounded log writes.
4. Implement GOP/EDID display routing as a separate opt-in subsystem. It must
   require fresh device-path, EDID and GOP evidence at the moment of switching,
   reject ambiguous/multiple matches and never infer clone mode from handle
   count. The current experimental image deliberately ignores the X-button
   display-toggle action and does not change display output.
5. Define safe behavior for the remaining settings fields (timeout, UHD,
   boot-display and auto-switch). Until their runtime behavior is implemented,
   these fields must not cause display or boot changes in firmware.
6. Add tests for the EFI menu path and exercise the experimental image on
   physical firmware/receiver combinations. Hardware support remains UNKNOWN
   until each combination has traceable test evidence.
7. Only after these steps, consider a separate explicit opt-in selector in the
   Builder package UI; never silently replace the clean upstream EFI artifact.

## Current integration limits

- Controller input runs only while rEFInd is displaying its main menu. It does
  not provide input to firmware setup, other EFI applications or the OS.
- F1-F4 use synchronous USB interrupt transfers. F5-F6 are rejected and fall
  back to the disabled controller state; they are not silently downgraded.
- The C code is compiled into the experimental image, not into the clean
  generic upstream image.
- The experimental build is unsigned. PE/SBAT validation does not establish
  Secure Boot trust or prove that a machine will load it.
- Compilation and host protocol tests do not establish that a specific UEFI
  firmware exposes the receiver through USB I/O or that the controller works
  during pre-boot. Physical hardware validation is still required.

## Explicitly out of scope

Do not port Patriot's USB installer, MOK enrollment workflow, target-specific
firmware settings or fixed GPU/display assumptions. Do not write USB/ESP,
modify NVRAM/BootOrder, or change Secure Boot state as part of this port.
