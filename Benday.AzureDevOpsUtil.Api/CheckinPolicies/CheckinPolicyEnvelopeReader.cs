using System.Text;

namespace Benday.AzureDevOpsUtil.Api.CheckinPolicies;

/// <summary>
/// Reads the value TFVC stores for a team project's check-in policies.
///
/// The value is base64 around a run of records written by .NET's BinaryWriter:
/// policy name, class name, assembly name, installation instructions, enabled
/// flag, then a length-prefixed block of settings. Both storage formats share
/// that outer layout and differ only in the settings block: a BinaryFormatter
/// payload (first byte 0) for a legacy policy, JSON for a current one.
///
/// The settings block of a legacy policy is never deserialized. That would need
/// the policy's assembly, and BinaryFormatter is unsafe on data from a server.
/// </summary>
public static class CheckinPolicyEnvelopeReader
{
    public static CheckinPolicySet Read(IEnumerable<string> storedValues)
    {
        var result = new CheckinPolicySet();

        foreach (var value in storedValues)
        {
            result.RawValues.Add(value);

            try
            {
                ReadValue(value, result.Policies);
            }
            catch (Exception ex) when (
                ex is IOException || ex is FormatException || ex is ArgumentException)
            {
                result.ReadError = ex.Message;
            }
        }

        return result;
    }

    private static void ReadValue(string value, List<CheckinPolicyInfo> policies)
    {
        using var stream = new MemoryStream(Convert.FromBase64String(value));
        using var reader = new BinaryReader(stream, Encoding.UTF8);

        while (stream.Position < stream.Length)
        {
            var policy = new CheckinPolicyInfo
            {
                Name = reader.ReadString(),
                ClassName = reader.ReadString(),
                AssemblyName = reader.ReadString(),
                InstallationInstructions = reader.ReadString(),
                IsEnabled = reader.ReadBoolean()
            };

            var length = reader.ReadInt32();

            // ReadBytes quietly returns fewer bytes than it was asked for
            if (length < 0 || length > stream.Length - stream.Position)
            {
                throw new EndOfStreamException(
                    $"The settings for policy '{policy.Name}' are truncated.");
            }

            var settings = reader.ReadBytes(length);

            if (settings.Length > 0 && settings[0] != 0)
            {
                policy.SettingsJson = Encoding.UTF8.GetString(settings);
            }

            policies.Add(policy);
        }
    }
}
