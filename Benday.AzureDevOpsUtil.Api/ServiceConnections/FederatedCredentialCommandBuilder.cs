using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Benday.AzureDevOpsUtil.Api.ServiceConnections;

/// <summary>
/// Writes the Azure CLI commands that finish the trust on the Azure side: the
/// federated credential that tells the identity to accept tokens carrying the
/// connection's issuer and subject.  This tool does not talk to Azure, so it
/// hands the commands over instead of running them.
/// </summary>
public static class FederatedCredentialCommandBuilder
{
    public const string Audience = "api://AzureADTokenExchange";
    public const string IdentityNamePlaceholder = "<identity-name>";
    public const string ResourceGroupPlaceholder = "<resource-group>";

    // the default encoder writes characters such as '<' as \u003C, which is correct json
    // and unreadable in a command somebody is about to paste
    private static readonly JsonSerializerOptions s_readableJson = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>
    /// A credential name made from the connection name.  Azure accepts
    /// letters, digits, hyphens and underscores, starting with a letter or
    /// digit, up to 120 characters.
    /// </summary>
    public static string GetCredentialName(string connectionName)
    {
        var builder = new StringBuilder("azure-devops-");

        foreach (var character in connectionName ?? string.Empty)
        {
            var isAllowed =
                (character >= 'a' && character <= 'z') ||
                (character >= 'A' && character <= 'Z') ||
                (character >= '0' && character <= '9') ||
                character == '-' || character == '_';

            builder.Append(isAllowed ? character : '-');
        }

        return builder.Length > 120 ? builder.ToString(0, 120) : builder.ToString();
    }

    /// <summary>
    /// The command for a user-assigned managed identity.
    /// </summary>
    public static string BuildManagedIdentityCommand(
        string connectionName, string issuer, string subject,
        string? identityName = null, string? resourceGroup = null)
    {
        return
            "az identity federated-credential create" +
            $" --identity-name {ValueOrPlaceholder(identityName, IdentityNamePlaceholder)}" +
            $" --resource-group {ValueOrPlaceholder(resourceGroup, ResourceGroupPlaceholder)}" +
            $" --name {GetCredentialName(connectionName)}" +
            $" --issuer \"{issuer}\"" +
            $" --subject \"{subject}\"" +
            $" --audiences {Audience}";
    }

    /// <summary>
    /// The command for an app registration, which takes the credential as JSON.
    /// </summary>
    public static string BuildAppRegistrationCommand(
        string connectionName, string issuer, string subject, string clientId)
    {
        var parameters = new JsonObject
        {
            ["name"] = GetCredentialName(connectionName),
            ["issuer"] = issuer,
            ["subject"] = subject,
            ["audiences"] = new JsonArray(Audience)
        };

        return
            $"az ad app federated-credential create --id {clientId}" +
            $" --parameters '{parameters.ToJsonString(s_readableJson)}'";
    }

    private static string ValueOrPlaceholder(string? value, string placeholder)
    {
        if (string.IsNullOrWhiteSpace(value) == true)
        {
            return placeholder;
        }

        return value.Contains(' ') == true ? $"\"{value}\"" : value;
    }
}
