# Roadmap

## MVP 0.1 — foundation

- [x] WPF application shell and Polish dark dashboard
- [x] Windows discovery for GPU, monitor and recognizable controller devices
- [x] UEFI boot-mode and Secure Boot registry inspection
- [x] Preliminary compatibility report with explicit unknown states
- [x] Core profile model and profile validation
- [x] Windows CI build workflow
- [ ] English localization and light theme
- [x] CPU identification and USB VID/PID extraction for enumerated USB PnP devices
- [ ] Editable/manual hardware selection
- [x] Core unit tests for profile and firmware preflight validation
- [ ] Verify all tests after profile/config implementation

## MVP 0.2 — profile and configuration

- [x] Save, load and edit hardware/boot profiles locally
- [x] Generate rEFInd configuration preview from a validated profile
- [x] Export standalone refind.conf with a user-selected path
- [ ] Add profile import/export and duplicate/delete workflows
- [ ] Add more rEFInd settings with typed validation
- [ ] Integrate pinned upstream rEFInd source as a separate component
- [ ] Controller database and UEFI capability matrix
- [ ] GOP/EDID diagnostics beyond Windows inventory

## MVP 0.3 — reproducible package

- [ ] Stage EFI payload, configuration and theme assets
- [ ] Generate SHA-256 manifest and package report
- [ ] Export ZIP without writing to a physical disk
- [ ] Secure Boot trust-chain diagnostics

## MVP 0.4 — installation

- [ ] Backup and restore workflow
- [ ] ESP dry-run and explicit target selection
- [ ] Explicitly confirmed ESP installation workflow
- [ ] USB media creation with destructive-operation safeguards
