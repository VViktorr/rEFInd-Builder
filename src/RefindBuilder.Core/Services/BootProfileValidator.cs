using System.Text.RegularExpressions;
using RefindBuilder.Core.Models;

namespace RefindBuilder.Core.Services;

public sealed class BootProfileValidator
{
    private static readonly Regex ThemeIdPattern =
        new("^[A-Za-z0-9_-]{1,40}$", RegexOptions.CultureInvariant);

    private static readonly Regex DefaultSelectionPattern =
        new("^[A-Za-z0-9 _.,+\\-]{1,80}$", RegexOptions.CultureInvariant);

    public ProfileValidationResult Validate(BootProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var issues = new List<ProfileValidationIssue>();

        if (profile.Id == Guid.Empty)
        {
            issues.Add(new("PROFILE_ID_REQUIRED", "Profile ID cannot be empty."));
        }

        if (string.IsNullOrWhiteSpace(profile.Name))
        {
            issues.Add(new("PROFILE_NAME_REQUIRED", "Profile name cannot be empty."));
        }
        else if (profile.Name.Length > 80)
        {
            issues.Add(new("PROFILE_NAME_TOO_LONG", "Profile name cannot exceed 80 characters."));
        }

        if (profile.TimeoutSeconds is < 0 or > 60)
        {
            issues.Add(new("PROFILE_TIMEOUT_OUT_OF_RANGE", "Boot timeout must be between 0 and 60 seconds."));
        }

        if (string.IsNullOrWhiteSpace(profile.ThemeId) || !ThemeIdPattern.IsMatch(profile.ThemeId))
        {
            issues.Add(new("PROFILE_THEME_INVALID", "Theme ID must contain only letters, numbers, underscores or hyphens (maximum 40 characters)."));
        }

        if (profile.Notes is null || profile.Notes.Length > 2_000)
        {
            issues.Add(new("PROFILE_NOTES_TOO_LONG", "Profile notes cannot exceed 2,000 characters."));
        }

        if (!string.IsNullOrWhiteSpace(profile.DefaultSelection) &&
            (profile.DefaultSelection.Length > 80 ||
             !DefaultSelectionPattern.IsMatch(profile.DefaultSelection) ||
             !string.Equals(profile.DefaultSelection, profile.DefaultSelection.Trim(), StringComparison.Ordinal)))
        {
            issues.Add(new("PROFILE_DEFAULT_SELECTION_INVALID", "Default selection may contain only letters, numbers, spaces, dots, commas, plus signs and hyphens; quotes and line breaks are not allowed."));
        }

        if (profile.SelectedControllerName is null ||
            profile.SelectedControllerName.Length > 120 ||
            profile.SelectedControllerName.Any(char.IsControl))
        {
            issues.Add(new("PROFILE_CONTROLLER_NAME_INVALID", "Selected controller name cannot exceed 120 characters or contain control characters."));
        }

        if (!profile.ScanInternal && !profile.ScanExternal && !profile.ScanOptical)
        {
            issues.Add(new("PROFILE_SCAN_MODE_EMPTY", "Select at least one boot-loader scan location."));
        }

        if (profile.Patriot63 is not null)
        {
            try
            {
                new Patriot63ConfigGenerator().Validate(profile.Patriot63);
            }
            catch (InvalidDataException exception)
            {
                issues.Add(new("PROFILE_PATRIOT63_INVALID", exception.Message));
            }
        }

        return new ProfileValidationResult(issues);
    }
}
