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
  one active receiver and validates its USB descriptors. F1-F4 use synchronous
  interrupt-IN transfers. F5-F6 use the UEFI async transfer callback and a
  bounded SPSC sample queue; the callback copies samples only, while menu input
  mapping runs in the main rEFInd loop. Generation tokens reject stale callback
  data; cancellation waits up to a bounded interval for in-flight callbacks,
  and failure to confirm cancellation blocks further controller use.
- The experimental reader currently consumes only the controller-mode byte.
  Timeout presets, logging, boot display, TV UHD and auto-switch values remain
  reserved profile settings and are not applied. Persistent log output is
  disabled so the EFI never writes to USB/ESP.
- The async queue host tests cover overflow, generation changes, wraparound
  and concurrent producer/consumer ordering. The experimental EFI compiles
  successfully in CI. The standard clean upstream EFI and normal Builder ZIP
  remain unchanged. The experimental image is unsigned and has not been tested
  on physical UEFI hardware; no hardware compatibility is claimed.

## Runtime port work still required

The experimental adapter now supports synchronous F1-F4 and callback-queued
asynchronous F5-F6 input on the rEFInd main menu. The remaining work before
this feature is complete or moved into the normal Builder package is:

1. Validate async start/cancel/reconnect behavior on multiple real UEFI USB
   stacks. Cancellation failure deliberately blocks further controller use;
   reconnect recovery is conservative and not yet proven across firmware.
2. Add bounded firmware diagnostics for device discovery, callback transfer
   status, queue overflow, malformed packets, cancellation and reconnects.
   Callback code must remain free of file, menu and graphics operations.
3. Port the Patriot F6 LED feedback behavior if the physical receiver requires
   it; the current F5/F6 implementation handles input reports only.
4. Implement GOP/EDID display routing as a separate opt-in subsystem. It must
   require fresh device-path, EDID and GOP evidence at the moment of switching,
   reject ambiguous/multiple matches and never infer clone mode from handle
   count. The current experimental image deliberately ignores the X-button
   display-toggle action and does not change display output.
5. Define safe behavior for the remaining settings fields (timeout, UHD,
   boot-display and auto-switch). Until their runtime behavior is implemented,
   these fields must not cause display or boot changes in firmware.
6. Exercise the experimental image on physical firmware/receiver combinations,
   including disconnect and re-connect while the asynchronous transfer is
   active. Hardware support remains UNKNOWN until each combination has
   traceable test evidence.
7. Only after these steps, consider a separate explicit opt-in selector in the
   Builder package UI; never silently replace the clean upstream EFI artifact.

## Current integration limits

- Controller input runs only while rEFInd is displaying its main menu. It does
  not provide input to firmware setup, other EFI applications or the OS.
- F1-F4 use synchronous USB interrupt transfers; F5-F6 use a UEFI async
  callback feeding a bounded SPSC queue. The callback does no menu/file/graphics
  work. Queue overflow discards stale samples and requires a neutral input
  before the mapper can emit another action.
- Only the controller-mode setting is active. Timeout, logging, boot-display,
  UHD and auto-switch fields are parsed but not applied. The runtime does not
  persist logs because it must not write to the EFI/USB volume.
- Cancellation invalidates the callback generation, requests transfer stop
  and waits a bounded time for callbacks already in flight. If cancellation
  or quiescence cannot be confirmed, controller use is blocked rather than
  reusing queue memory unsafely.
- Optional LED feedback is sent through the separately validated
  interrupt-OUT endpoint 0x05 using the Patriot three-byte report in modes F2,
  F3, F4 and F6. If the endpoint is absent, controller input remains enabled
  and LED feedback is skipped. This path is build-tested only; physical output
  behavior remains unverified. The X-button display toggle, GOP routing,
  auto-switch and UHD preference are not active in firmware.
- The C code is compiled into the experimental image, not into the clean
  generic upstream image. The experimental build is unsigned.
- Compilation and host queue/protocol tests do not establish that a specific
  UEFI firmware exposes the receiver through USB I/O or that cancellation
  behaves correctly on that firmware. Physical hardware validation is still
  required.

## Explicitly out of scope

Do not port Patriot's USB installer, MOK enrollment workflow, target-specific
firmware settings or fixed GPU/display assumptions. Do not write USB/ESP,
modify NVRAM/BootOrder, or change Secure Boot state as part of this port.
