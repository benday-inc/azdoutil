using System.Net;
using System.Text.Json;

using Benday.AzureDevOpsUtil.Api.CheckinPolicies;
using Benday.AzureDevOpsUtil.Api.Messages;
using Benday.AzureDevOpsUtil.Api.TfvcAssessment;
using Benday.CommandsFramework;

namespace Benday.AzureDevOpsUtil.Api.Commands.VersionControl;

public abstract class LegacyCheckinPoliciesCommandBase : AzureDevOpsCommandBase
{
    protected LegacyCheckinPoliciesCommandBase(
        CommandExecutionInfo info, ITextOutputProvider outputProvider) :
        base(info, outputProvider)
    {
    }

    /// <summary>
    /// The legacy policies that were found.
    /// </summary>
    public CheckinPolicySet? LastResult { get; protected set; }

    protected ICheckinPolicyClient CreatePolicyClient()
    {
        return new CheckinPolicyClient(async (request, cancellationToken) =>
        {
            using var client = GetHttpClientInstanceForAzureDevOps();

            return await client.SendAsync(request, cancellationToken);
        });
    }

    /// <summary>
    /// Confirms that the team project exists and has a TFVC folder, and returns
    /// the project's name as the server spells it. Without this a mistyped name
    /// reads as a project that has no legacy policies.
    /// </summary>
    protected async Task<string> GetValidatedProjectName(CancellationToken cancellationToken)
    {
        var requested = Arguments.GetStringValue(Constants.ArgumentNameTeamProjectName);

        var projectJson = await GetOrThrow(
            $"_apis/projects/{Uri.EscapeDataString(requested)}?api-version=7.0",
            $"Could not find team project '{requested}'.",
            cancellationToken);

        var projectName = JsonUtilities.GetJsonValueAsType<TeamProjectInfo>(projectJson)?.Name;

        if (string.IsNullOrWhiteSpace(projectName) == true)
        {
            throw new KnownException($"Could not read team project '{requested}'.");
        }

        var noTfvcMessage =
            $"Team project '{projectName}' has no TFVC repository that this account can read.";

        var itemsJson = await GetOrThrow(
            $"{Uri.EscapeDataString(projectName)}/_apis/tfvc/items" +
            $"?scopePath={Uri.EscapeDataString($"$/{projectName}")}" +
            $"&recursionLevel=None&api-version={TfvcApiClient.ApiVersion}",
            noTfvcMessage,
            cancellationToken);

        // a Git-only project answers with an empty list rather than an error
        if (HasItems(itemsJson) == false)
        {
            throw new KnownException(noTfvcMessage);
        }

        return projectName;
    }

    /// <summary>
    /// True when a TFVC item listing names at least one item.
    /// </summary>
    public static bool HasItems(string itemsJson)
    {
        using var document = JsonDocument.Parse(itemsJson);

        return document.RootElement.TryGetProperty("value", out var items) == true &&
            items.ValueKind == JsonValueKind.Array &&
            items.GetArrayLength() > 0;
    }

    private async Task<string> GetOrThrow(
        string requestUrl, string notFoundMessage, CancellationToken cancellationToken)
    {
        using var client = GetHttpClientInstanceForAzureDevOps();

        using var response = await client.GetAsync(requestUrl, cancellationToken);

        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        var isJson = response.Content.Headers.ContentType?.MediaType == "application/json";

        // a rejected token can be answered with a sign-in page and a success status
        if (response.StatusCode == HttpStatusCode.Unauthorized ||
            (response.IsSuccessStatusCode == true && isJson == false))
        {
            throw new KnownException(
                $"{Configuration.CollectionUrl} did not accept the credentials in configuration " +
                $"'{Configuration.Name}'. Check that the token has not expired.");
        }

        if (response.IsSuccessStatusCode == false)
        {
            var detail = AzureDevOpsErrorMessageReader.GetMessageOrDefault(
                body, $"{(int)response.StatusCode} {response.ReasonPhrase}");

            throw new KnownException($"{notFoundMessage} The server said: {detail}");
        }

        return body;
    }
}
