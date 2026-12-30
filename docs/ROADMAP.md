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
- [x] Duplicate and delete profiles with explicit confirmation
- [x] Validated JSON profile import/export
- [x] Imported profiles receive a new local GUID to avoid replacing existing profiles
- [x] Generate rEFInd configuration preview from a validated profile
- [x] Export standalone refind.conf with a user-selected path
- [x] Pin canonical upstream rEFInd source as a separate Git submodule
- [x] Record exact upstream and controller-research commits in a lock file
- [x] Verify upstream submodule SHA in Windows CI
- [x] Build unsigned x64 rEFInd EFI with GNU-EFI in Linux CI
- [x] Build x64 GNU-EFI filesystem drivers in Linux CI
- [x] Validate PE architecture, subsystem and SBAT metadata for EFI and drivers
- [x] Upload binary, drivers, fonts, banners, provenance report and SHA-256 list
- [x] Stage EFI, generated configuration, icons, fonts, banners, drivers, legal notices and optional upstream theme into ZIP
- [x] Verify build-info.txt, SHA256SUMS.txt, EFI PE headers, driver count and upstream lock before packaging
- [x] Add package manifest and package-level SHA256SUMS.txt
- [ ] Controller database and UEFI capability matrix
- [ ] Review and port generic controller patches against the pinned upstream source

## MVP 0.3 — reproducible package and compatibility

- [ ] Add cross-run artifact provenance/signature attestation
- [ ] Theme preview and custom theme import
- [ ] Stage optional filesystem drivers only after compatibility validation
- [ ] Secure Boot trust-chain diagnostics and signing policy
- [ ] Hardware test matrix for GOP, EDID and controller protocols

## MVP 0.4 — installation

- [ ] Backup and restore workflow
- [ ] ESP dry-run and explicit target selection
- [ ] Explicitly confirmed ESP installation workflow
- [ ] USB media creation with destructive-operation safeguards
