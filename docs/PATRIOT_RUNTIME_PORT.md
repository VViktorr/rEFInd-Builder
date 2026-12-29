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
- Parse the reference XInput packet format in managed code for deterministic
  host-side tests. The parser checks the 00 14 packet header, endpoint capacity,
  buttons, triggers and signed little-endian axes. This is a protocol test
  utility, not a UEFI driver and not proof of hardware compatibility.

## Runtime port work still required

The current Builder EFI is the clean pinned upstream rEFInd. It does not read
patriot63.cfg and does not contain native XInput or Patriot GOP routing.
Before enabling the profile in a packaged EFI, implement and review these
pieces in the Builder-owned rEFInd source:

1. Discover the USB I/O protocol and validate VID/PID, active interface
   descriptor (FF/5D/01), interrupt-IN endpoint and packet capacity.
2. Implement synchronous and asynchronous polling with callback-safe queueing,
   cancellation/generation handling, bounded buffers and reconnect handling.
3. Validate packet framing before decoding buttons, triggers and signed axes;
   keep neutral/re-arm and repeat behaviour explicit and testable.
4. Integrate the resulting input events with rEFInd's menu input path without
   blocking firmware callbacks or changing keyboard semantics.
5. Read and validate patriot63.cfg from the package location. Missing,
   malformed or unknown-version files must fall back to upstream behaviour.
6. Keep GOP/EDID routing as a separate opt-in subsystem. Require fresh
   device-path, EDID and GOP evidence at the moment of switching; reject
   ambiguous/multiple matches and never infer clone mode from handle count.
7. Add host protocol tests, EFI build tests and provenance/license checks.
   Hardware support remains UNKNOWN until tested on actual firmware and the
   target receiver/display combination.

## Explicitly out of scope

Do not port Patriot's USB installer, MOK enrollment workflow, target-specific
firmware settings or fixed GPU/display assumptions. Do not write USB/ESP,
modify NVRAM/BootOrder, or change Secure Boot state as part of this port.
