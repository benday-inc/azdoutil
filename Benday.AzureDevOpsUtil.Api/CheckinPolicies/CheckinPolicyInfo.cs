namespace Benday.AzureDevOpsUtil.Api.CheckinPolicies;

/// <summary>
/// One check-in policy as it is stored on a team project. This is what can be
/// read without loading the policy's own assembly.
/// </summary>
public class CheckinPolicyInfo
{
    public string Name { get; set; } = string.Empty;
    public string ClassName { get; set; } = string.Empty;
    public string AssemblyName { get; set; } = string.Empty;
    public string InstallationInstructions { get; set; } = string.Empty;
    public bool IsEnabled { get; set; }

    /// <summary>
    /// The policy's settings when they are stored as JSON. Empty for a legacy
    /// policy, whose settings are a serialized .NET object.
    /// </summary>
    public string SettingsJson { get; set; } = string.Empty;

    /// <summary>
    /// True when the policy does not come from a Microsoft assembly, which
    /// means it needs its own migrated implementation before it can be re-added.
    /// </summary>
    public bool IsCustom =>
        AssemblyName.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase) == false;
}
