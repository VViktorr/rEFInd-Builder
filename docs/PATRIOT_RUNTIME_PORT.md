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
- A separate portable C module now validates the known USB device identity,
  active interface tuple, unique interrupt-IN endpoint and 20-byte XInput
  report, maps button/left-stick state to logical menu actions and validates
  the exact eight-byte `patriot63.cfg` format with conservative defaults on
  malformed or unknown-version data. Host tests exercise these pieces under
  AddressSanitizer and UndefinedBehaviorSanitizer. The C module is not yet
  linked into the EFI image and does not call UEFI USB or file services. Neither
  implementation proves hardware compatibility.

## Runtime port work still required

The current Builder EFI is the clean pinned upstream rEFInd. It does not read
patriot63.cfg and does not contain native XInput or Patriot GOP routing. The
portable C descriptor/report/mapper module is not currently compiled into or
called by the EFI image. Before enabling the profile in a packaged EFI,
implement and review these pieces in the Builder-owned rEFInd source:

1. Bind the UEFI USB I/O protocol and locate only the validated active receiver.
   The portable module validates descriptor bytes, but UEFI handle discovery
   and protocol binding are not implemented yet.
2. Implement synchronous and asynchronous polling with callback-safe queueing,
   cancellation/generation handling, bounded buffers and reconnect handling.
3. Connect the portable parser and input mapper to firmware-side USB reports.
   Preserve button edge priority, signed-axis handling, one-shot gestures and
   neutral re-arming without introducing blocking work.
4. Integrate resulting input events with rEFInd's menu input path without
   blocking firmware callbacks or changing keyboard semantics.
5. Add UEFI file I/O to read exactly eight bytes from `patriot63.cfg`
   beside the EFI application and pass them to the host-tested parser. Missing,
   truncated, oversized, malformed or unknown-version files must leave the
   controller disabled and preserve upstream boot behaviour.
6. Keep GOP/EDID routing as a separate opt-in subsystem. Require fresh
   device-path, EDID and GOP evidence at the moment of switching; reject
   ambiguous/multiple matches and never infer clone mode from handle count.
7. Add EFI-specific build tests and provenance/license checks. Hardware support
   remains UNKNOWN until tested on actual firmware and the target receiver.

## Explicitly out of scope

Do not port Patriot's USB installer, MOK enrollment workflow, target-specific
firmware settings or fixed GPU/display assumptions. Do not write USB/ESP,
modify NVRAM/BootOrder, or change Secure Boot state as part of this port.
