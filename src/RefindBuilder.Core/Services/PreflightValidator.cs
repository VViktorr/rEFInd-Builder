using RefindBuilder.Core.Models;

namespace RefindBuilder.Core.Services;

public sealed class PreflightValidator
{
    public CompatibilityAssessment Assess(HardwareSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        var issues = new List<CompatibilityIssue>();

        if (snapshot.Firmware.BootMode == FirmwareBootMode.LegacyBios)
        {
            issues.Add(new(
                IssueSeverity.Blocker,
                "FIRMWARE_LEGACY_BIOS",
                "System uruchomiono w trybie Legacy BIOS",
                "rEFInd Builder wymaga uruchomienia systemu w trybie UEFI. Uruchom Windows w trybie UEFI, aby kontynuować."));
        }
        else if (snapshot.Firmware.BootMode == FirmwareBootMode.Unknown)
        {
            issues.Add(new(
                IssueSeverity.Warning,
                "FIRMWARE_MODE_UNKNOWN",
                "Nie udało się potwierdzić trybu firmware",
                "Przed przygotowaniem nośnika sprawdź ręcznie, czy komputer uruchamia system w trybie UEFI."));
        }

        if (snapshot.Firmware.SecureBoot == SecureBootState.Enabled)
        {
            issues.Add(new(
                IssueSeverity.Warning,
                "SECURE_BOOT_CHAIN_UNVERIFIED",
                "Secure Boot jest włączony",
                "Wykrycie Secure Boot nie potwierdza, że przyszły łańcuch EFI jest podpisany i zaufany. Nie zmieniaj kluczy ani ustawień Secure Boot automatycznie."));
        }
        else if (snapshot.Firmware.SecureBoot == SecureBootState.Unknown)
        {
            issues.Add(new(
                IssueSeverity.Warning,
                "SECURE_BOOT_UNKNOWN",
                "Stan Secure Boot jest nieznany",
                "Builder nie może obecnie potwierdzić stanu Secure Boot. Sprawdź go w ustawieniach firmware."));
        }

        if (snapshot.GraphicsAdapters.Count > 0)
        {
            issues.Add(new(
                IssueSeverity.Info,
                "GPU_GOP_NOT_VERIFIED",
                "Wykryto kartę graficzną",
                "Informacje o sterowniku Windows nie potwierdzają dostępności UEFI GOP ani poprawnego obrazu przed startem systemu."));
        }

        if (snapshot.Displays.Count > 0)
        {
            issues.Add(new(
                IssueSeverity.Info,
                "DISPLAY_EDID_NOT_VERIFIED",
                "Wykryto wyświetlacz",
                "Wykrycie monitora w Windows nie potwierdza, że firmware udostępni jego EDID i tryb obrazu w środowisku pre-boot."));
        }

        foreach (var controller in snapshot.Controllers)
        {
            issues.Add(new(
                IssueSeverity.Warning,
                "CONTROLLER_PREBOOT_UNVERIFIED",
                $"Kontroler: {controller.Name}",
                "Urządzenie wykryto w Windows, ale obsługa w pre-boot/UEFI nie została potwierdzona. Nie traktuj XInput ani HID w Windows jako dowodu działania kontrolera przed startem systemu."));
        }

        foreach (var warning in snapshot.DetectionWarnings)
        {
            issues.Add(new(
                IssueSeverity.Warning,
                "HARDWARE_PROBE_WARNING",
                "Niepełne wykrywanie sprzętu",
                warning));
        }

        return new CompatibilityAssessment(DateTimeOffset.UtcNow, issues);
    }
}
