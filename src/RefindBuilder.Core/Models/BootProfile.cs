namespace RefindBuilder.Core.Models;

public sealed record BootProfile(
    Guid Id,
    string Name,
    DateTimeOffset CreatedAtUtc,
    int TimeoutSeconds,
    bool ShowToolsMenu,
    string ThemeId,
    string Notes,
    string DefaultSelection = "",
    bool ScanInternal = true,
    bool ScanExternal = true,
    bool ScanOptical = true,
    string SelectedControllerName = "",
    Patriot63Settings? Patriot63 = null)
{
    public static BootProfile CreateDefault(string name = "Default profile") =>
        new(
            Guid.NewGuid(),
            name,
            DateTimeOffset.UtcNow,
            TimeoutSeconds: 0,
            ShowToolsMenu: true,
            ThemeId: "default",
            Notes: string.Empty,
            DefaultSelection: string.Empty,
            ScanInternal: true,
            ScanExternal: true,
            ScanOptical: true,
            Patriot63: Patriot63Settings.CreateDefault());
}

public sealed record ProfileValidationIssue(
    string Code,
    string Message);

public sealed record ProfileValidationResult(
    IReadOnlyList<ProfileValidationIssue> Issues)
{
    public bool IsValid => Issues.Count == 0;
}
