using System.Text.Json.Nodes;

using Benday.AzureDevOpsUtil.Api.ServiceConnections;

namespace Benday.AzureDevOpsUtil.UnitTests;

[TestClass]
public class ServiceConnectionApiClientFixture
{
    private const string Issuer =
        "https://login.microsoftonline.com/aaaabbbb-0000-cccc-1111-dddd2222eeee/v2.0";

    private const string Subject =
        "/eid1/c/pub/t/u7uqqgAAzMwREd3dIiLu7g/a/AAAAAAAAAAAAAAAAAAAAAA/sc/" +
        "11111111-2222-3333-4444-555555555555/66666666-7777-8888-9999-000000000000";

    /// <summary>
    /// The shape Azure DevOps answers a create with: what was sent, plus an id
    /// and the federation values it worked out.
    /// </summary>
    private const string ConnectionPayload =
        "{\"id\":\"66666666-7777-8888-9999-000000000000\",\"name\":\"ticket-tracker-azure\"," +
        "\"type\":\"azurerm\",\"url\":\"https://management.azure.com/\"," +
        "\"authorization\":{\"parameters\":{" +
        "\"serviceprincipalid\":\"00001111-aaaa-2222-bbbb-3333cccc4444\"," +
        "\"tenantid\":\"aaaabbbb-0000-cccc-1111-dddd2222eeee\"," +
        "\"workloadIdentityFederationIssuer\":\"" + Issuer + "\"," +
        "\"workloadIdentityFederationIssuerType\":\"EntraID\"," +
        "\"workloadIdentityFederationSubject\":\"" + Subject + "\"}," +
        "\"scheme\":\"WorkloadIdentityFederation\"},\"isShared\":false,\"isReady\":true}";

    private readonly List<string> _getUrls = new();
    private readonly List<(HttpMethod Method, string Url, string Body)> _sends = new();
    private readonly Dictionary<string, string?> _getResponsesByUrlFragment = new();
    private string _sendResponse = ConnectionPayload;

    private ServiceConnectionApiClient CreateClient()
    {
        return new ServiceConnectionApiClient(
            url =>
            {
                _getUrls.Add(url);

                var match = _getResponsesByUrlFragment.FirstOrDefault(x => url.Contains(x.Key));

                return Task.FromResult(match.Value);
            },
            (method, url, body) =>
            {
                _sends.Add((method, url, body));

                return Task.FromResult(_sendResponse);
            });
    }

    private static AzureServiceConnectionRequest CreateRequest()
    {
        return new AzureServiceConnectionRequest
        {
            TeamProjectName = "sandbox",
            ConnectionName = "ticket-tracker-azure",
            SubscriptionId = "1ebe5edd-0000-0000-0000-d9978302201c",
            SubscriptionName = "Demo Subscription",
            TenantId = "aaaabbbb-0000-cccc-1111-dddd2222eeee",
            ClientId = "00001111-aaaa-2222-bbbb-3333cccc4444",
            Description = "Signs in to Azure as a managed identity. No secret."
        };
    }

    private static TeamProjectReference CreateProject()
    {
        return new TeamProjectReference
        {
            Id = "c7e5f0b3-71fa-4429-9fb3-3321963a7c06",
            Name = "sandbox"
        };
    }

    [TestMethod]
    public void BuildCreateBody_MatchesWhatAzureDevOpsExpects()
    {
        // act
        var body = ServiceConnectionApiClient.BuildCreateBody(CreateRequest(), CreateProject());

        // assert
        Assert.AreEqual("ticket-tracker-azure", (string?)body["name"]);
        Assert.AreEqual("AzureRM", (string?)body["type"]);
        Assert.AreEqual("https://management.azure.com/", (string?)body["url"]);
        Assert.AreEqual(
            "Signs in to Azure as a managed identity. No secret.", (string?)body["description"]);
        Assert.IsFalse((bool)body["isShared"]!);
        Assert.IsTrue((bool)body["isReady"]!);

        var data = body["data"]!;

        Assert.AreEqual("1ebe5edd-0000-0000-0000-d9978302201c", (string?)data["subscriptionId"]);
        Assert.AreEqual("Demo Subscription", (string?)data["subscriptionName"]);
        Assert.AreEqual("AzureCloud", (string?)data["environment"]);
        Assert.AreEqual("Subscription", (string?)data["scopeLevel"]);
        Assert.AreEqual("Manual", (string?)data["creationMode"]);

        var authorization = body["authorization"]!;

        Assert.AreEqual("WorkloadIdentityFederation", (string?)authorization["scheme"]);
        Assert.AreEqual(
            "aaaabbbb-0000-cccc-1111-dddd2222eeee", (string?)authorization["parameters"]!["tenantid"]);
        Assert.AreEqual(
            "00001111-aaaa-2222-bbbb-3333cccc4444",
            (string?)authorization["parameters"]!["serviceprincipalid"]);
        Assert.AreEqual(2, authorization["parameters"]!.AsObject().Count,
            "No secret of any kind goes into a federated connection.");

        var references = body["serviceEndpointProjectReferences"]!.AsArray();

        Assert.AreEqual(1, references.Count);
        Assert.AreEqual("ticket-tracker-azure", (string?)references[0]!["name"]);
        Assert.AreEqual(
            "c7e5f0b3-71fa-4429-9fb3-3321963a7c06",
            (string?)references[0]!["projectReference"]!["id"]);
        Assert.AreEqual("sandbox", (string?)references[0]!["projectReference"]!["name"]);
    }

    [TestMethod]
    public void BuildCreateBody_NoDescription_LeavesItOut()
    {
        // arrange
        var request = CreateRequest();
        request.Description = string.Empty;

        // act
        var body = ServiceConnectionApiClient.BuildCreateBody(request, CreateProject());

        // assert
        Assert.IsFalse(body.ContainsKey("description"));
    }

    [TestMethod]
    public void BuildPipelinePermissionBody_SendsTheIdAsANumber()
    {
        // act
        var json = ServiceConnectionApiClient.BuildPipelinePermissionBody(42).ToJsonString();

        // assert
        Assert.AreEqual("{\"pipelines\":[{\"id\":42,\"authorized\":true}]}", json);
    }

    [TestMethod]
    public async Task CreateConnection_PostsToTheCollectionAndReadsIssuerAndSubject()
    {
        // arrange
        var client = CreateClient();

        // act
        var actual = await client.CreateConnectionAsync(CreateRequest(), CreateProject());

        // assert
        Assert.AreEqual(1, _sends.Count);
        Assert.AreEqual(HttpMethod.Post, _sends[0].Method);
        Assert.AreEqual("_apis/serviceendpoint/endpoints?api-version=7.1", _sends[0].Url);
        Assert.AreEqual(
            "ticket-tracker-azure", (string?)JsonNode.Parse(_sends[0].Body)!["name"]);

        Assert.AreEqual("66666666-7777-8888-9999-000000000000", actual.Id);
        Assert.AreEqual("WorkloadIdentityFederation", actual.AuthorizationScheme);
        Assert.AreEqual("00001111-aaaa-2222-bbbb-3333cccc4444", actual.ClientId);
        Assert.AreEqual(Issuer, actual.Issuer);
        Assert.AreEqual(Subject, actual.Subject);
    }

    [TestMethod]
    public async Task FindConnectionByName_ReadsTheMatchOutOfTheList()
    {
        // arrange
        _getResponsesByUrlFragment["endpointNames="] =
            "{\"count\":1,\"value\":[" + ConnectionPayload + "]}";

        var client = CreateClient();

        // act
        var actual = await client.FindConnectionByNameAsync("my project", "ticket-tracker-azure");

        // assert
        Assert.IsNotNull(actual);
        Assert.AreEqual(Subject, actual.Subject);
        Assert.AreEqual(1, _getUrls.Count, "The list carried everything, so one call is enough.");
        Assert.AreEqual(
            "my%20project/_apis/serviceendpoint/endpoints" +
            "?endpointNames=ticket-tracker-azure&api-version=7.1",
            _getUrls[0]);
    }

    [TestMethod]
    public async Task FindConnectionByName_ListWithoutFederationValues_AsksForTheConnection()
    {
        // arrange
        _getResponsesByUrlFragment["endpointNames="] =
            "{\"count\":1,\"value\":[{\"id\":\"66666666-7777-8888-9999-000000000000\"," +
            "\"name\":\"ticket-tracker-azure\",\"type\":\"azurerm\"," +
            "\"authorization\":{\"scheme\":\"WorkloadIdentityFederation\"}}]}";
        _getResponsesByUrlFragment["endpoints/66666666-7777-8888-9999-000000000000"] =
            ConnectionPayload;

        var client = CreateClient();

        // act
        var actual = await client.FindConnectionByNameAsync("sandbox", "ticket-tracker-azure");

        // assert
        Assert.IsNotNull(actual);
        Assert.AreEqual(Issuer, actual.Issuer);
        Assert.AreEqual(Subject, actual.Subject);
        Assert.AreEqual(2, _getUrls.Count);
    }

    [TestMethod]
    public async Task FindConnectionByName_NoMatch_ReturnsNull()
    {
        // arrange
        _getResponsesByUrlFragment["endpointNames="] = "{\"count\":0,\"value\":[]}";

        var client = CreateClient();

        // act
        var actual = await client.FindConnectionByNameAsync("sandbox", "ticket-tracker-azure");

        // assert
        Assert.IsNull(actual);
    }

    [TestMethod]
    public async Task GetProject_ReadsIdAndName()
    {
        // arrange
        _getResponsesByUrlFragment["_apis/projects/"] =
            "{\"id\":\"c7e5f0b3-71fa-4429-9fb3-3321963a7c06\",\"name\":\"Sandbox\"}";

        var client = CreateClient();

        // act
        var actual = await client.GetProjectAsync("sandbox");

        // assert
        Assert.IsNotNull(actual);
        Assert.AreEqual("c7e5f0b3-71fa-4429-9fb3-3321963a7c06", actual.Id);
        Assert.AreEqual("Sandbox", actual.Name, "The server's spelling of the name is the one to send back.");
    }

    [TestMethod]
    public async Task GetProject_FailedCall_ReturnsNull()
    {
        // arrange -- the GET delegate answers null for a failure status
        var client = CreateClient();

        // act
        var actual = await client.GetProjectAsync("no-such-project");

        // assert
        Assert.IsNull(actual);
    }

    [TestMethod]
    public async Task FindPipelineId_MatchesTheNameExactly()
    {
        // arrange -- the name filter can answer with more than was asked for
        _getResponsesByUrlFragment["_apis/build/definitions"] =
            "{\"count\":2,\"value\":[" +
            "{\"id\":7,\"name\":\"ticket-tracker-nightly\"}," +
            "{\"id\":42,\"name\":\"ticket-tracker\"}]}";

        var client = CreateClient();

        // act
        var actual = await client.FindPipelineIdAsync("sandbox", "ticket-tracker");

        // assert
        Assert.AreEqual(42, actual);
    }

    [TestMethod]
    public async Task AuthorizePipeline_PatchesThePipelinePermissionsOfTheEndpoint()
    {
        // arrange
        var client = CreateClient();

        // act
        await client.AuthorizePipelineAsync("sandbox", "66666666-7777-8888-9999-000000000000", 42);

        // assert
        Assert.AreEqual(1, _sends.Count);
        Assert.AreEqual(HttpMethod.Patch, _sends[0].Method);
        Assert.AreEqual(
            "sandbox/_apis/pipelines/pipelinePermissions/endpoint/" +
            "66666666-7777-8888-9999-000000000000?api-version=7.1-preview.1",
            _sends[0].Url);
        Assert.AreEqual("{\"pipelines\":[{\"id\":42,\"authorized\":true}]}", _sends[0].Body);
    }
}
