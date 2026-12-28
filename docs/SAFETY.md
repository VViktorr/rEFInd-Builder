# Safety requirements

- Windows XInput/HID detection is not proof of UEFI support.
- Graphics output depends on firmware GOP; monitor information may depend on EDID availability.
- Secure Boot is a chain-of-trust problem; MOK is not a universal firmware enrollment mechanism.
- Never alter NVRAM, format media, write to an ESP, enroll keys, or overwrite Microsoft boot files without a separately reviewed and explicitly confirmed workflow.
- Always provide a backup and recovery path before installation features are enabled.
