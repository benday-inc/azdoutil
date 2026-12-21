namespace Benday.AzureDevOpsUtil.Api.ServiceConnections;

/// <summary>
/// What the caller supplies to create an Azure Resource Manager service
/// connection that signs in with workload identity federation.
/// </summary>
public class AzureServiceConnectionRequest
{
    public string TeamProjectName { get; set; } = string.Empty;
    public string ConnectionName { get; set; } = string.Empty;
    public string SubscriptionId { get; set; } = string.Empty;
    public string SubscriptionName { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;

    /// <summary>
    /// Client (application) id of the app registration or user-assigned
    /// managed identity the connection signs in as.
    /// </summary>
    public string ClientId { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    /// <summary>
    /// Pipeline to authorize for the connection. Empty means none.
    /// </summary>
    public string PipelineName { get; set; } = string.Empty;
}

public class TeamProjectReference
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}

/// <summary>
/// The parts of a service connection this tool reads back.
/// </summary>
public class ServiceConnectionInfo
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public string AuthorizationScheme { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string ClientId { get; set; } = string.Empty;

    /// <summary>
    /// authorization.parameters.workloadIdentityFederationIssuer
    /// </summary>
    public string Issuer { get; set; } = string.Empty;

    /// <summary>
    /// authorization.parameters.workloadIdentityFederationSubject
    /// </summary>
    public string Subject { get; set; } = string.Empty;
}

public class AzureServiceConnectionResult
{
    public ServiceConnectionInfo Connection { get; set; } = new();

    /// <summary>
    /// True when a connection of that name was already there and was reused
    /// rather than created.
    /// </summary>
    public bool AlreadyExisted { get; set; }

    /// <summary>
    /// Name of the pipeline that was authorized, or empty when none was asked for.
    /// </summary>
    public string AuthorizedPipelineName { get; set; } = string.Empty;

    public int? AuthorizedPipelineId { get; set; }

    /// <summary>
    /// Things about a reused connection that differ from what was asked for.
    /// </summary>
    public List<string> Warnings { get; } = new();
}
