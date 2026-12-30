# Product direction and competitive boundary

## Decision

rEFInd Builder is an independent Windows-first hardware-aware preparation tool. It is not intended to be a visual clone, reimplementation or UI port of rEFInd_GUI.

The product owns its interaction model, information architecture, visual design and application architecture. No rEFInd_GUI screens, layouts, navigation flows or presentation code are to be copied.

## Why this project exists

A generic rEFInd configuration editor is not a sufficient product distinction. The Builder focuses on the gap between what Windows detects and what the target machine can actually use before the operating system starts.

The product should help users answer four separate questions:

1. What hardware does Windows currently enumerate?
2. What can the firmware expose before OS startup (GOP, display/EDID, input protocols, storage/filesystem drivers)?
3. What evidence supports each compatibility claim, and how strong/current is that evidence?
4. What reproducible, reviewable EFI package can be prepared without silently changing the machine?

Windows device discovery, USB VID/PID, user selection and generic community reports must never be presented as proof of UEFI support. A confirmed status requires a documented hardware test on an identified firmware/device configuration.

## Competitive reference: rEFInd_GUI

Reference project: https://github.com/jlobue10/rEFInd_GUI

It is a mature, MIT-licensed rEFInd setup/customization utility with Windows support, theme/configuration tooling, installation workflows, firmware-entry management, controller/touchscreen driver integrations and Secure Boot-related functionality.

We acknowledge those capabilities and do not claim them as unique to rEFInd Builder. We may study general technical approaches and public hardware findings, but any implementation must be independently designed, reviewed against upstream source, and accompanied by correct attribution/license notices if code is ever reused. The GUI and its interaction design are explicitly out of scope for copying.

## Product differentiators

- **Hardware evidence model:** inventory records are separate from pre-boot capability assessments.
- **Traceable compatibility catalog:** each claim records the exact device identity, capability, evidence class, source/reference, tested firmware/device context, date and limitations.
- **Conservative conclusions:** unknown is a valid result; detection is not compatibility; conflicting evidence is surfaced rather than hidden.
- **Reproducible output:** pinned upstream source, artifact provenance, hashes, PE/SBAT validation and reviewable package manifest.
- **Safe preparation first:** package generation remains separate from installation. No implicit ESP/USB writes, NVRAM changes, BootOrder changes, key enrollment or Windows boot-file replacement.
- **Purpose-built Windows UX:** a coherent workflow designed around hardware assessment, profile building, package review and diagnostics—not a port of another application's screens.

## Rules for adopting external technical ideas

Before adopting a driver, patch, detection method or Secure Boot workflow:

1. Identify the original upstream project and exact source revision.
2. Read its license and any per-file licensing/attribution requirements.
3. Determine whether the implementation is generic or device/firmware-specific.
4. Review the patch against our pinned rEFInd revision; do not import an entire application or installer workflow.
5. Record supported hardware, firmware assumptions, architecture, known limitations and test evidence.
6. Keep unverified findings in an experimental state; never promote them to confirmed compatibility from code inspection alone.
7. Add tests for parsing, selection and packaging behavior, and hardware validation before claiming real-world support.

## Explicit non-goals

- Cloning rEFInd_GUI's GUI, navigation, screen layouts or application structure.
- Treating a long device-name/VID-PID list as a compatibility database.
- Automatically installing experimental controller drivers on all machines.
- Claiming Secure Boot readiness based only on PE validity, SBAT presence or successful signing with an arbitrary key.
- Making firmware or disk changes as a side effect of profile generation.

## Current implementation priorities

1. Strengthen compatibility evidence types and validation.
2. Design a versioned controller/GOP/display capability catalog with provenance and test context.
3. Improve hardware identity and manual-selection persistence without conflating identity with compatibility.
4. Add diagnostics that explain missing or weak evidence.
5. Continue package reproducibility and security validation before considering any installation workflow.
