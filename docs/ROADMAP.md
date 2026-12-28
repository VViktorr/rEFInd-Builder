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
- [x] Verify all tests after profile/config implementation

## MVP 0.2 — profile and source integration

- [x] Save, load and edit hardware/boot profiles locally
- [x] Generate rEFInd configuration preview from a validated profile
- [x] Export standalone refind.conf with a user-selected path
- [x] Pin canonical upstream rEFInd source as a separate Git submodule
- [x] Record exact upstream and controller-research commits in a lock file
- [x] Verify upstream submodule SHA in Windows CI
- [x] Build unsigned x64 rEFInd EFI with GNU-EFI in Linux CI
- [x] Validate PE architecture and SBAT section; upload SHA-256 build report
- [ ] Add profile import/export and duplicate/delete workflows
- [ ] Add more rEFInd settings with typed validation
- [ ] Controller database and UEFI capability matrix
- [ ] Review and port generic controller patches against the pinned upstream source

## MVP 0.3 — reproducible package

- [ ] Stage EFI payload, configuration, theme/icon assets and writable vars directory
- [ ] Generate package-level SHA-256 manifest and package report
- [ ] Export ZIP without writing to a physical disk
- [ ] Secure Boot trust-chain diagnostics and signing policy

## MVP 0.4 — installation

- [ ] Backup and restore workflow
- [ ] ESP dry-run and explicit target selection
- [ ] Explicitly confirmed ESP installation workflow
- [ ] USB media creation with destructive-operation safeguards
