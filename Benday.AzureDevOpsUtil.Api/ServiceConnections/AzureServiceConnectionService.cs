using Benday.CommandsFramework;

namespace Benday.AzureDevOpsUtil.Api.ServiceConnections;

/// <summary>
/// Creates an Azure Resource Manager service connection that uses workload
/// identity federation, or reuses the one already there, and optionally
/// allows one pipeline to use it.
///
/// Everything is looked up before anything is created, so a mistyped project
/// or pipeline name does not leave a connection behind.
/// </summary>
public class AzureServiceConnectionService
{
    private readonly IServiceConnectionApiClient _client;

    public AzureServiceConnectionService(IServiceConnectionApiClient client)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
    }

    public async Task<AzureServiceConnectionResult> CreateAsync(AzureServiceConnectionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var project = await _client.GetProjectAsync(request.TeamProjectName);

        if (project == null)
        {
            throw new KnownException($"Team project '{request.TeamProjectName}' was not found.");
        }

        int? pipelineId = null;

        if (string.IsNullOrWhiteSpace(request.PipelineName) == false)
        {
            pipelineId = await _client.FindPipelineIdAsync(project.Name, request.PipelineName);

            if (pipelineId == null)
            {
                throw new KnownException(
                    $"Pipeline '{request.PipelineName}' was not found in team project " +
                    $"'{project.Name}'. Nothing was created.");
            }
        }

        var result = new AzureServiceConnectionResult();

        var existing = await _client.FindConnectionByNameAsync(project.Name, request.ConnectionName);

        if (existing != null)
        {
            if (string.Equals(
                existing.AuthorizationScheme,
                ServiceConnectionApiClient.SchemeWorkloadIdentityFederation,
                StringComparison.OrdinalIgnoreCase) == false)
            {
                throw new KnownException(
                    $"A service connection named '{request.ConnectionName}' already exists in " +
                    $"team project '{project.Name}', and it is a '{existing.Type}' connection that " +
                    $"uses '{existing.AuthorizationScheme}' rather than workload identity " +
                    $"federation, so it has no issuer and subject. Use a different name.");
            }

            result.AlreadyExisted = true;
            result.Connection = existing;

            AddWarningIfDifferent(result, "client id", existing.ClientId, request.ClientId);
            AddWarningIfDifferent(result, "tenant id", existing.TenantId, request.TenantId);
        }
        else
        {
            result.Connection = await _client.CreateConnectionAsync(request, project);
        }

        if (string.IsNullOrWhiteSpace(result.Connection.Issuer) == true ||
            string.IsNullOrWhiteSpace(result.Connection.Subject) == true)
        {
            throw new KnownException(
                $"Azure DevOps did not return an issuer and subject for service connection " +
                $"'{request.ConnectionName}'.");
        }

        if (pipelineId != null)
        {
            await _client.AuthorizePipelineAsync(
                project.Name, result.Connection.Id, pipelineId.Value);

            result.AuthorizedPipelineId = pipelineId;
            result.AuthorizedPipelineName = request.PipelineName;
        }

        return result;
    }

    private static void AddWarningIfDifferent(
        AzureServiceConnectionResult result, string label, string existing, string requested)
    {
        if (string.Equals(existing, requested, StringComparison.OrdinalIgnoreCase) == false)
        {
            result.Warnings.Add(
                $"The existing connection's {label} is '{existing}', not '{requested}'. " +
                $"It was left as it is.");
        }
    }
}
