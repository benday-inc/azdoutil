using Benday.CommandsFramework;

namespace Benday.AzureDevOpsUtil.Api.CheckinPolicies;

/// <summary>
/// The server refused a call because it concerns policies in the obsolete
/// format. The message is the server's own.
/// </summary>
public class DeprecatedPolicyException : KnownException
{
    public DeprecatedPolicyException(string message) : base(message)
    {
    }
}
