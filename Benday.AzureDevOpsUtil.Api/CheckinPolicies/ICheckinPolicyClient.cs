namespace Benday.AzureDevOpsUtil.Api.CheckinPolicies;

public interface ICheckinPolicyClient
{
    /// <summary>
    /// The policies in the old storage format that blocks check-ins.
    /// </summary>
    Task<CheckinPolicySet> GetLegacyPoliciesAsync(
        string projectName, CancellationToken cancellationToken);

    /// <summary>
    /// The policies in the current storage format.
    /// </summary>
    Task<CheckinPolicySet> GetCurrentPoliciesAsync(
        string projectName, CancellationToken cancellationToken);

    /// <summary>
    /// Removes every legacy policy from the team project. Policies in the
    /// current format are stored separately and are not addressed.
    /// </summary>
    Task DeleteLegacyPoliciesAsync(string projectName, CancellationToken cancellationToken);
}
