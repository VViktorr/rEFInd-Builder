# Patriot 6.3 protocol implementation notice

The portable C protocol and input-state module in this directory is a new
implementation informed by the reviewed behavior of the following reference:

- Project: https://github.com/VViktorr/rEFInd-XInput-Pad
- Reviewed reference: Patriot 6.3
- Exact source commit: `56b7c1710073f49036509554fd760d68bdc91393`
- Relevant files reviewed: `patriot54.h`, `panel54.h` and the associated
  input handling in `menu.c`.

The reference files declare SPDX license
`GPL-3.0-or-later`. The Builder's portable Patriot 6.3 protocol module is
also distributed under `GPL-3.0-or-later`. This module does not copy the
reference's USB installer, MOK workflow, custom GPU routing or fixed display
selection logic.

The Builder module currently implements host-testable descriptor validation,
report decoding and button/left-stick state mapping. It does not yet call UEFI
USB I/O services, schedule asynchronous transfers, cancel callbacks, discover
or reconnect devices in firmware, read `patriot63.cfg` inside rEFInd, or feed
events into the live rEFInd menu.
