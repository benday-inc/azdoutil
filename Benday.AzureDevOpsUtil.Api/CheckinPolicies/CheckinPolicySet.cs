namespace Benday.AzureDevOpsUtil.Api.CheckinPolicies;

/// <summary>
/// The policies stored on a team project under one storage format.
/// </summary>
public class CheckinPolicySet
{
    public List<CheckinPolicyInfo> Policies { get; set; } = new();

    /// <summary>
    /// The stored values exactly as the server returned them. The only complete
    /// copy of a legacy policy's settings, so it goes into the saved record.
    /// </summary>
    public List<string> RawValues { get; set; } = new();

    /// <summary>
    /// Why the stored value could not be read, or empty when it was.
    /// </summary>
    public string ReadError { get; set; } = string.Empty;

    /// <summary>
    /// True when the server would not hand the policies over because they are
    /// in the obsolete format. They can still be removed.
    /// </summary>
    public bool IsReadRefused { get; set; }

    /// <summary>
    /// True when the server holds something, whether or not it could be read.
    /// </summary>
    public bool HasStoredValue => RawValues.Count > 0 || IsReadRefused;
}
