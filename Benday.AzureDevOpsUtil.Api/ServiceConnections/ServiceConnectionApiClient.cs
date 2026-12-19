using System.Text.Json;
using System.Text.Json.Nodes;

using Benday.CommandsFramework;

namespace Benday.AzureDevOpsUtil.Api.ServiceConnections;

/// <summary>
/// Builds the service connection request urls and bodies and reads the
/// responses.  HTTP is supplied as delegates so the command can hand over its
/// authenticated client and tests can hand over canned JSON — the same
/// arrangement as <see cref="TfvcAssessment.TfvcApiClient"/>.
/// </summary>
public class ServiceConnectionApiClient : IServiceConnectionApiClient
{
    public const string ApiVersion = "7.1";

    /// <summary>
    /// Pipeline permissions never left preview in the 7.1 wave.
    /// </summary>
    public const string PipelinePermissionsApiVersion = "7.1-preview.1";

    public const string SchemeWorkloadIdentityFederation = "WorkloadIdentityFederation";
    public const string EndpointTypeAzureResourceManager = "AzureRM";

    private readonly Func<string, Task<string?>> _getJsonAsync;
    private readonly Func<HttpMethod, string, string, Task<string>> _sendJsonAsync;

    /// <param name="getJsonAsync">Issues a GET and returns the body, or null when the
    /// server answered with a failure status.</param>
    /// <param name="sendJsonAsync">Sends a JSON body with the given method and returns
    /// the response body.  Throws when the server answers with a failure status.</param>
    public ServiceConnectionApiClient(
        Func<string, Task<string?>> getJsonAsync,
        Func<HttpMethod, string, string, Task<string>> sendJsonAsync)
    {
        _getJsonAsync = getJsonAsync ?? throw new ArgumentNullException(nameof(getJsonAsync));
        _sendJsonAsync = sendJsonAsync ?? throw new ArgumentNullException(nameof(sendJsonAsync));
    }

    public async Task<TeamProjectReference?> GetProjectAsync(string teamProjectName)
    {
        var json = await _getJsonAsync(
            $"_apis/projects/{Uri.EscapeDataString(teamProjectName)}?api-version={ApiVersion}");

        var node = ParseObject(json);

        var id = GetString(node, "id");

        if (string.IsNullOrWhiteSpace(id) == true)
        {
            return null;
        }

        return new TeamProjectReference
        {
            Id = id,
            Name = GetString(node, "name")
        };
    }

    public async Task<ServiceConnectionInfo?> FindConnectionByNameAsync(
        string teamProjectName, string connectionName)
    {
        var project = Uri.EscapeDataString(teamProjectName);

        var json = await _getJsonAsync(
            $"{project}/_apis/serviceendpoint/endpoints" +
            $"?endpointNames={Uri.EscapeDataString(connectionName)}&api-version={ApiVersion}");

        if (ParseObject(json)?["value"] is not JsonArray values)
        {
            return null;
        }

        var match = values
            .Select(x => ReadConnection(x))
            .FirstOrDefault(x => string.Equals(
                x.Name, connectionName, StringComparison.OrdinalIgnoreCase));

        if (match == null)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(match.Issuer) == false &&
            string.IsNullOrWhiteSpace(match.Subject) == false)
        {
            return match;
        }

        // the list did not carry the federation values, so ask for the connection itself
        var detailJson = await _getJsonAsync(
            $"{project}/_apis/serviceendpoint/endpoints/{match.Id}?api-version={ApiVersion}");

        var detail = ParseObject(detailJson);

        return detail == null ? match : ReadConnection(detail);
    }

    public async Task<ServiceConnectionInfo> CreateConnectionAsync(
        AzureServiceConnectionRequest request, TeamProjectReference project)
    {
        var body = BuildCreateBody(request, project).ToJsonString();

        var json = await _sendJsonAsync(
            HttpMethod.Post,
            $"_apis/serviceendpoint/endpoints?api-version={ApiVersion}",
            body);

        var node = ParseObject(json);

        if (node == null)
        {
            throw new KnownException(
                "Azure DevOps did not return a description of the service connection it created.");
        }

        return ReadConnection(node);
    }

    public async Task<int?> FindPipelineIdAsync(string teamProjectName, string pipelineName)
    {
        // a pipeline's id is its build definition's id
        var json = await _getJsonAsync(
            $"{Uri.EscapeDataString(teamProjectName)}/_apis/build/definitions" +
            $"?name={Uri.EscapeDataString(pipelineName)}&api-version={ApiVersion}");

        if (ParseObject(json)?["value"] is not JsonArray values)
        {
            return null;
        }

        foreach (var value in values)
        {
            if (string.Equals(
                GetString(value, "name"), pipelineName, StringComparison.OrdinalIgnoreCase) == true &&
                value?["id"] is JsonValue id && id.TryGetValue<int>(out var pipelineId) == true)
            {
                return pipelineId;
            }
        }

        return null;
    }

    public async Task AuthorizePipelineAsync(
        string teamProjectName, string connectionId, int pipelineId)
    {
        await _sendJsonAsync(
            HttpMethod.Patch,
            $"{Uri.EscapeDataString(teamProjectName)}/_apis/pipelines/pipelinePermissions/endpoint/" +
            $"{connectionId}?api-version={PipelinePermissionsApiVersion}",
            BuildPipelinePermissionBody(pipelineId).ToJsonString());
    }

    /// <summary>
    /// The body for creating the connection.  <c>creationMode: Manual</c> says
    /// the identity already exists; Azure DevOps creating it on the caller's
    /// behalf needs Microsoft Entra privileges an automated caller rarely has.
    /// </summary>
    public static JsonObject BuildCreateBody(
        AzureServiceConnectionRequest request, TeamProjectReference project)
    {
        var body = new JsonObject
        {
            ["name"] = request.ConnectionName,
            ["type"] = EndpointTypeAzureResourceManager,
            ["url"] = "https://management.azure.com/",
            ["data"] = new JsonObject
            {
                ["subscriptionId"] = request.SubscriptionId,
                ["subscriptionName"] = request.SubscriptionName,
                ["environment"] = "AzureCloud",
                ["scopeLevel"] = "Subscription",
                ["creationMode"] = "Manual"
            },
            ["authorization"] = new JsonObject
            {
                ["scheme"] = SchemeWorkloadIdentityFederation,
                ["parameters"] = new JsonObject
                {
                    ["tenantid"] = request.TenantId,
                    ["serviceprincipalid"] = request.ClientId
                }
            },
            ["isShared"] = false,
            ["isReady"] = true
        };

        var projectReference = new JsonObject
        {
            ["name"] = request.ConnectionName,
            ["projectReference"] = new JsonObject
            {
                ["id"] = project.Id,
                ["name"] = project.Name
            }
        };

        if (string.IsNullOrWhiteSpace(request.Description) == false)
        {
            body["description"] = request.Description;
            projectReference["description"] = request.Description;
        }

        body["serviceEndpointProjectReferences"] = new JsonArray(projectReference);

        return body;
    }

    public static JsonObject BuildPipelinePermissionBody(int pipelineId)
    {
        return new JsonObject
        {
            ["pipelines"] = new JsonArray(
                new JsonObject
                {
                    ["id"] = pipelineId,
                    ["authorized"] = true
                })
        };
    }

    private static ServiceConnectionInfo ReadConnection(JsonNode? node)
    {
        var authorization = node?["authorization"];
        var parameters = authorization?["parameters"];

        return new ServiceConnectionInfo
        {
            Id = GetString(node, "id"),
            Name = GetString(node, "name"),
            Type = GetString(node, "type"),
            AuthorizationScheme = GetString(authorization, "scheme"),
            TenantId = GetString(parameters, "tenantid"),
            ClientId = GetString(parameters, "serviceprincipalid"),
            Issuer = GetString(parameters, "workloadIdentityFederationIssuer"),
            Subject = GetString(parameters, "workloadIdentityFederationSubject")
        };
    }

    private static JsonObject? ParseObject(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) == true)
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(json) as JsonObject;
        }
        catch (JsonException)
        {
            // a sign-in page or other html answer is not a result
            return null;
        }
    }

    private static string GetString(JsonNode? node, string propertyName)
    {
        if (node is JsonObject obj &&
            obj[propertyName] is JsonValue value &&
            value.TryGetValue<string>(out var text) == true)
        {
            return text ?? string.Empty;
        }

        return string.Empty;
    }
}
