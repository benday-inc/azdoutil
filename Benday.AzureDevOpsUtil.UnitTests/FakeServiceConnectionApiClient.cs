using Benday.AzureDevOpsUtil.Api.ServiceConnections;

namespace Benday.AzureDevOpsUtil.UnitTests;

/// <summary>
/// In-memory <see cref="IServiceConnectionApiClient"/> so the service can be
/// exercised against a made-up project, and what it would have created and
/// authorized can be inspected.
/// </summary>
public class FakeServiceConnectionApiClient : IServiceConnectionApiClient
{
    public const string Issuer =
        "https://login.microsoftonline.com/aaaabbbb-0000-cccc-1111-dddd2222eeee/v2.0";

    public const string Subject =
        "/eid1/c/pub/t/u7uqqgAAzMwREd3dIiLu7g/a/AAAAAAAAAAAAAAAAAAAAAA/sc/" +
        "11111111-2222-3333-4444-555555555555/66666666-7777-8888-9999-000000000000";

    public TeamProjectReference? Project { get; set; }

    public ServiceConnectionInfo? ExistingConnection { get; set; }

    public Dictionary<string, int> PipelineIdsByName { get; } =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// What the server answers a create with.  Left null, the fake answers the
    /// way the real server does: the request's values plus an id, issuer and subject.
    /// </summary>
    public ServiceConnectionInfo? CreateResponse { get; set; }

    public List<(AzureServiceConnectionRequest Request, TeamProjectReference Project)>
        CreateCalls { get; } = new();

    public List<(string TeamProjectName, string ConnectionId, int PipelineId)>
        AuthorizeCalls { get; } = new();

    public Task<TeamProjectReference?> GetProjectAsync(string teamProjectName)
    {
        return Task.FromResult(Project);
    }

    public Task<ServiceConnectionInfo?> FindConnectionByNameAsync(
        string teamProjectName, string connectionName)
    {
        return Task.FromResult(ExistingConnection);
    }

    public Task<ServiceConnectionInfo> CreateConnectionAsync(
        AzureServiceConnectionRequest request, TeamProjectReference project)
    {
        CreateCalls.Add((request, project));

        return Task.FromResult(CreateResponse ?? new ServiceConnectionInfo
        {
            Id = "66666666-7777-8888-9999-000000000000",
            Name = request.ConnectionName,
            Type = ServiceConnectionApiClient.EndpointTypeAzureResourceManager,
            AuthorizationScheme = ServiceConnectionApiClient.SchemeWorkloadIdentityFederation,
            TenantId = request.TenantId,
            ClientId = request.ClientId,
            Issuer = Issuer,
            Subject = Subject
        });
    }

    public Task<int?> FindPipelineIdAsync(string teamProjectName, string pipelineName)
    {
        if (PipelineIdsByName.TryGetValue(pipelineName, out var id) == true)
        {
            return Task.FromResult<int?>(id);
        }

        return Task.FromResult<int?>(null);
    }

    public Task AuthorizePipelineAsync(string teamProjectName, string connectionId, int pipelineId)
    {
        AuthorizeCalls.Add((teamProjectName, connectionId, pipelineId));

        return Task.CompletedTask;
    }
}
