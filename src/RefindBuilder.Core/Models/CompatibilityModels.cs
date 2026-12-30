namespace RefindBuilder.Core.Models;

public enum IssueSeverity
{
    Info,
    Warning,
    Blocker
}

public sealed record CompatibilityIssue(
    IssueSeverity Severity,
    string Code,
    string Title,
    string Description);

public sealed record CompatibilityAssessment(
    DateTimeOffset AssessedAt,
    IReadOnlyList<CompatibilityIssue> Issues)
{
    public bool HasBlockers => Issues.Any(issue => issue.Severity == IssueSeverity.Blocker);
    public bool CanContinueWithProfile => !HasBlockers;

    // A bootable package is deliberately not advertised until the EFI payload,
    // Secure Boot chain and target firmware path have been validated.
    public bool CanExportBootablePackage => false;
}
