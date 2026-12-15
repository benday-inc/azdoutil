using Benday.CommandsFramework;

namespace Benday.AzureDevOpsUtil.Api.CheckinPolicies;

/// <summary>
/// Clears a team project's legacy policies, making sure there is a record of
/// them first and confirming afterward that they are gone.
/// </summary>
public class LegacyCheckinPolicyCleaner
{
    private readonly ICheckinPolicyClient _Client;

    public LegacyCheckinPolicyCleaner(ICheckinPolicyClient client)
    {
        _Client = client;
    }

    /// <param name="saveRecord">
    /// Writes the record. Runs before anything is removed, and an exception
    /// from it leaves the policies in place.
    /// </param>
    public async Task ClearAsync(
        string projectName, Action saveRecord, CancellationToken cancellationToken)
    {
        saveRecord();

        await _Client.DeleteLegacyPoliciesAsync(projectName, cancellationToken);

        var remaining = await _Client.GetLegacyPoliciesAsync(projectName, cancellationToken);

        if (remaining.HasStoredValue == true)
        {
            throw new KnownException(
                "The server accepted the request to clear the legacy check-in policies, but " +
                $"team project '{projectName}' still has them.");
        }
    }
}
