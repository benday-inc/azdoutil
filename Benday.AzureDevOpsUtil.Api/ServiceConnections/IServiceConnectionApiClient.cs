namespace Benday.AzureDevOpsUtil.Api.ServiceConnections;

/// <summary>
/// The Azure DevOps calls needed to create a service connection and let a
/// pipeline use it.  The service depends on this rather than HTTP so it runs
/// against canned answers in tests.  <see cref="ServiceConnectionApiClient"/>
/// is the real implementation.
/// </summary>
public interface IServiceConnectionApiClient
{
    /// <summary>
    /// The team project's id and name, or null when there is no such project.
    /// </summary>
    Task<TeamProjectReference?> GetProjectAsync(string teamProjectName);

    /// <summary>
    /// The service connection of that name in the project, or null.
    /// </summary>
    Task<ServiceConnectionInfo?> FindConnectionByNameAsync(
        string teamProjectName, string connectionName);

    /// <summary>
    /// Creates the connection and returns it as the server describes it, which
    /// is where the issuer and subject come from.
    /// </summary>
    Task<ServiceConnectionInfo> CreateConnectionAsync(
        AzureServiceConnectionRequest request, TeamProjectReference project);

    /// <summary>
    /// The id of the pipeline of that name, or null.
    /// </summary>
    Task<int?> FindPipelineIdAsync(string teamProjectName, string pipelineName);

    Task AuthorizePipelineAsync(string teamProjectName, string connectionId, int pipelineId);
}
