using System.Text;

using Benday.AzureDevOpsUtil.Api.ServiceConnections;
using Benday.AzureDevOpsUtil.Api.TfvcAssessment;
using Benday.CommandsFramework;

namespace Benday.AzureDevOpsUtil.Api.Commands.Builds;

[Command(
    Category = Constants.Category_Builds,
    Name = Constants.CommandName_CreateAzureServiceConnection,
    Description =
        "Create an Azure Resource Manager service connection that signs in with workload " +
        "identity federation (no secret) as an existing app registration or user-assigned " +
        "managed identity, and optionally allow one pipeline to use it. Prints the issuer " +
        "and subject Azure DevOps assigns to the connection and the Azure CLI command that " +
        "adds the matching federated credential. If the connection already exists, it is " +
        "reused. This command does not call Azure.")]
public class CreateAzureServiceConnectionCommand : AzureDevOpsCommandBase
{
    public AzureServiceConnectionResult? LastResult { get; private set; }

    public CreateAzureServiceConnectionCommand(
        CommandExecutionInfo info, ITextOutputProvider outputProvider) : base(info, outputProvider)
    {
    }

    public override ArgumentCollection GetArguments()
    {
        var arguments = new ArgumentCollection();

        AddCommonArguments(arguments);

        arguments.AddString(Constants.ArgumentNameTeamProjectName)
            .AsRequired()
            .WithDescription("Team project that gets the service connection");

        arguments.AddString(Constants.ArgumentNameServiceConnectionName)
            .AsRequired()
            .WithDescription("Name of the service connection");

        arguments.AddString(Constants.ArgumentNameSubscriptionId)
            .AsRequired()
            .WithDescription("Azure subscription id");

        arguments.AddString(Constants.ArgumentNameSubscriptionName)
            .AsRequired()
            .WithDescription("Azure subscription name");

        arguments.AddString(Constants.ArgumentNameTenantId)
            .AsRequired()
            .WithDescription("Microsoft Entra tenant id");

        arguments.AddString(Constants.ArgumentNameClientId)
            .AsRequired()
            .WithDescription(
                "Client (application) id of the existing app registration or user-assigned " +
                "managed identity the connection signs in as");

        arguments.AddString(Constants.ArgumentNameServiceConnectionDescription)
            .AsNotRequired()
            .WithDescription("Description of the service connection");

        arguments.AddString(Constants.ArgumentNamePipelineName)
            .AsNotRequired()
            .WithDescription(
                "Pipeline to allow to use the connection. Without this, the first run that " +
                "uses the connection stops and asks for permission");

        arguments.AddString(Constants.ArgumentNameIdentityName)
            .AsNotRequired()
            .WithDescription(
                "Managed identity name. Only used to fill in the Azure CLI command that is printed");

        arguments.AddString(Constants.ArgumentNameResourceGroup)
            .AsNotRequired()
            .WithDescription(
                "Managed identity's resource group. Only used to fill in the Azure CLI " +
                "command that is printed");

        return arguments;
    }

    protected override async Task OnExecute(CancellationToken cancellationToken)
    {
        var request = new AzureServiceConnectionRequest
        {
            TeamProjectName = Arguments.GetStringValue(Constants.ArgumentNameTeamProjectName),
            ConnectionName = Arguments.GetStringValue(Constants.ArgumentNameServiceConnectionName),
            SubscriptionId = Arguments.GetStringValue(Constants.ArgumentNameSubscriptionId),
            SubscriptionName = Arguments.GetStringValue(Constants.ArgumentNameSubscriptionName),
            TenantId = Arguments.GetStringValue(Constants.ArgumentNameTenantId),
            ClientId = Arguments.GetStringValue(Constants.ArgumentNameClientId),
            Description = GetOptionalStringValue(Constants.ArgumentNameServiceConnectionDescription),
            PipelineName = GetOptionalStringValue(Constants.ArgumentNamePipelineName)
        };

        var client = new ServiceConnectionApiClient(
            url => GetStringAsync(url, false, false),
            (method, url, body) => SendJsonAsync(method, url, body, cancellationToken));

        var result = await new AzureServiceConnectionService(client).CreateAsync(request);

        LastResult = result;

        if (IsQuietMode == true)
        {
            return;
        }

        foreach (var line in FormatResult(
            request, result,
            GetOptionalStringValue(Constants.ArgumentNameIdentityName),
            GetOptionalStringValue(Constants.ArgumentNameResourceGroup)))
        {
            WriteLine(line);
        }
    }

    /// <summary>
    /// What the command prints: what happened, the issuer and subject, and the
    /// Azure CLI command that finishes the trust on the Azure side.
    /// </summary>
    public static IReadOnlyList<string> FormatResult(
        AzureServiceConnectionRequest request,
        AzureServiceConnectionResult result,
        string? identityName = null,
        string? resourceGroup = null)
    {
        var connection = result.Connection;
        var lines = new List<string>();

        lines.Add(result.AlreadyExisted == true ?
            $"Service connection '{request.ConnectionName}' already exists. Nothing was created." :
            $"Created service connection '{request.ConnectionName}'.");

        foreach (var warning in result.Warnings)
        {
            lines.Add($"Warning: {warning}");
        }

        // the reused connection's own values, since those are what Azure has to trust
        var clientId = string.IsNullOrWhiteSpace(connection.ClientId) == true ?
            request.ClientId : connection.ClientId;

        lines.Add(string.Empty);
        lines.Add($"Service connection: {request.ConnectionName}");
        lines.Add($"Connection id:      {connection.Id}");
        lines.Add($"Team project:       {request.TeamProjectName}");
        lines.Add($"Signs in as:        {clientId}");
        lines.Add($"Issuer:             {connection.Issuer}");
        lines.Add($"Subject:            {connection.Subject}");

        if (result.AuthorizedPipelineId != null)
        {
            lines.Add(
                $"Allowed pipeline:   {result.AuthorizedPipelineName} (id {result.AuthorizedPipelineId})");
        }
        else
        {
            lines.Add("Allowed pipeline:   (none)");
        }

        lines.Add(string.Empty);
        lines.Add(
            "The connection cannot sign in until the identity trusts that issuer and subject. " +
            "Run ONE of these in Azure to add the federated credential.");
        lines.Add(string.Empty);
        lines.Add("If the identity is a user-assigned managed identity:");
        lines.Add(string.Empty);
        lines.Add(FederatedCredentialCommandBuilder.BuildManagedIdentityCommand(
            request.ConnectionName, connection.Issuer, connection.Subject,
            identityName, resourceGroup));
        lines.Add(string.Empty);
        lines.Add("If the identity is an app registration:");
        lines.Add(string.Empty);
        lines.Add(FederatedCredentialCommandBuilder.BuildAppRegistrationCommand(
            request.ConnectionName, connection.Issuer, connection.Subject, clientId));
        lines.Add(string.Empty);
        lines.Add(
            "The identity also needs an Azure role assignment on whatever the pipeline deploys to.");

        return lines;
    }

    private async Task<string> SendJsonAsync(
        HttpMethod method, string requestUrl, string bodyJson, CancellationToken cancellationToken)
    {
        using var client = GetHttpClientInstanceForAzureDevOps();

        using var request = new HttpRequestMessage(method, requestUrl)
        {
            Content = new StringContent(bodyJson, Encoding.UTF8, "application/json")
        };

        using var response = await client.SendAsync(request, cancellationToken);

        var content = await response.Content.ReadAsStringAsync(cancellationToken);

        if (response.IsSuccessStatusCode == false)
        {
            var message = AzureDevOpsErrorMessageReader.GetMessageOrDefault(
                content, $"{(int)response.StatusCode} {response.ReasonPhrase}");

            throw new KnownException(
                $"Azure DevOps refused the {method} to {requestUrl}: {message}");
        }

        return content;
    }
}
