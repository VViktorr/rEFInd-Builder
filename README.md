# rEFInd Builder

A Windows desktop application for creating hardware-aware rEFInd boot packages.

## Project goals
- Detect Windows hardware and let users correct/select devices manually.
- Generate reproducible rEFInd configurations and ZIP packages.
- Distinguish Windows driver visibility from actual UEFI pre-boot support.
- Support Polish and English, dark and light themes.
- Provide diagnostics, profiles, backup/restore, and a carefully gated installer.

## Safety
The initial milestone is non-destructive: no ESP writes, USB formatting, NVRAM changes, Secure Boot key enrollment, or overwriting Microsoft boot files.

## Technology
- .NET 10 / C# / WPF / MVVM
- Separate rEFInd bootloader integration from the Windows builder.
