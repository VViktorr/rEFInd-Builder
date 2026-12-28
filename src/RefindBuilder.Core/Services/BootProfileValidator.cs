using RefindBuilder.Core.Models;

namespace RefindBuilder.Core.Services;

public sealed class BootProfileValidator
{
    public ProfileValidationResult Validate(BootProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var issues = new List<ProfileValidationIssue>();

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

        if (string.IsNullOrWhiteSpace(profile.ThemeId))
        {
            issues.Add(new("PROFILE_THEME_REQUIRED", "A theme identifier is required."));
        }

        if (profile.Notes.Length > 2_000)
        {
            issues.Add(new("PROFILE_NOTES_TOO_LONG", "Profile notes cannot exceed 2,000 characters."));
        }

        return new ProfileValidationResult(issues);
    }
}
