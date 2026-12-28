namespace RefindBuilder.Core.Models;

public sealed record BootProfile(
    Guid Id,
    string Name,
    DateTimeOffset CreatedAtUtc,
    int TimeoutSeconds,
    bool ShowToolsMenu,
    string ThemeId,
    string Notes)
{
    public static BootProfile CreateDefault(string name = "Default profile") =>
        new(
            Guid.NewGuid(),
            name,
            DateTimeOffset.UtcNow,
            TimeoutSeconds: 5,
            ShowToolsMenu: true,
            ThemeId: "default",
            Notes: string.Empty);
}

public sealed record ProfileValidationIssue(
    string Code,
    string Message);

public sealed record ProfileValidationResult(
    IReadOnlyList<ProfileValidationIssue> Issues)
{
    public bool IsValid => Issues.Count == 0;
}
