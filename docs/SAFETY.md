# Safety requirements

- Windows XInput/HID detection is not proof of UEFI support.
- Graphics output depends on firmware GOP; monitor information may depend on EDID availability.
- Secure Boot is a chain-of-trust problem; MOK is not a universal firmware enrollment mechanism.
- Profile files are stored locally in the current user's application-data directory; they are not synchronized.
- Configuration generation is a text-only operation. Export writes one file chosen by the user and does not install the boot manager.
- Generated refind.conf uses timeout 0 by default to wait for user input. A user-configured non-empty default_selection with a positive timeout may automatically start a matching loader.
- The generator sets use_nvram false for rEFInd's own runtime state. This directs rEFInd-specific variables to a vars subdirectory beside the EFI binary; the eventual package must provide that directory on a writable filesystem. It does not edit EFI BootOrder or Secure Boot variables during generation.
- Never alter NVRAM, format media, write to an ESP, enroll keys, or overwrite Microsoft boot files without a separately reviewed and explicitly confirmed workflow.
- Always provide a backup and recovery path before installation features are enabled.
