using System.Text;
using System.Text.Json;

namespace Benday.AzureDevOpsUtil.Api.CheckinPolicies;

/// <summary>
/// Formats check-in policies for the console and for the saved record.
/// </summary>
public static class CheckinPolicyReportFormatter
{
    private static readonly JsonSerializerOptions _JsonOptions = new() { WriteIndented = true };

    public static string FormatLegacy(string projectName, CheckinPolicySet policies)
    {
        if (policies.HasStoredValue == false)
        {
            return $"Team project '{projectName}' has no legacy check-in policies.";
        }

        if (policies.IsReadRefused == true)
        {
            return
                $"The server would not list the legacy check-in policies on team project " +
                $"'{projectName}'. It said: {policies.ReadError}{Environment.NewLine}" +
                "They can still be removed, but there is no way to record what they were.";
        }

        var builder = new StringBuilder();

        builder.AppendLine($"Legacy check-in policies on team project '{projectName}':");

        AppendPolicies(builder, policies);

        if (policies.Policies.Any(x => x.IsCustom) == true)
        {
            builder.AppendLine();
            builder.AppendLine(
                "Policies marked CUSTOM do not come from Microsoft. Each one needs a new " +
                "implementation based on CheckinPolicyBase before it can be added again.");
        }

        return builder.ToString().TrimEnd();
    }

    public static string FormatCurrent(CheckinPolicySet policies)
    {
        if (policies.HasStoredValue == false)
        {
            return "There are no check-in policies in the current format.";
        }

        var builder = new StringBuilder();

        builder.AppendLine("Check-in policies already in the current format:");

        AppendPolicies(builder, policies);

        return builder.ToString().TrimEnd();
    }

    private static void AppendPolicies(StringBuilder builder, CheckinPolicySet policies)
    {
        foreach (var policy in policies.Policies)
        {
            builder.AppendLine();
            builder.AppendLine(
                $"{policy.Name}{(policy.IsCustom == true ? " [CUSTOM]" : string.Empty)}");
            builder.AppendLine($"  Enabled:      {(policy.IsEnabled == true ? "yes" : "no")}");
            builder.AppendLine($"  Class:        {policy.ClassName}");
            builder.AppendLine($"  Assembly:     {policy.AssemblyName}");

            if (string.IsNullOrWhiteSpace(policy.InstallationInstructions) == false)
            {
                builder.AppendLine($"  Installation: {policy.InstallationInstructions}");
            }
        }

        if (policies.ReadError.Length > 0)
        {
            builder.AppendLine();
            builder.AppendLine(
                "The server holds policy data that could not be fully read, so this list may " +
                $"be incomplete: {policies.ReadError}");
        }
    }

    /// <summary>
    /// The saved record. It includes the stored value as the server returned it
    /// because that is the only copy of the legacy policies' settings.
    /// </summary>
    public static string FormatRecord(
        string collectionUrl, string projectName, CheckinPolicySet policies, DateTime recordedUtc)
    {
        return JsonSerializer.Serialize(new
        {
            CollectionUrl = collectionUrl,
            TeamProject = projectName,
            RecordedUtc = recordedUtc,
            policies.Policies,
            policies.ReadError,
            AnnotationName = CheckinPolicyClient.LegacyAnnotationName,
            policies.RawValues
        }, _JsonOptions);
    }
}
