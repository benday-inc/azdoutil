using Benday.AzureDevOpsUtil.Api.ServiceConnections;
using Benday.CommandsFramework;

namespace Benday.AzureDevOpsUtil.UnitTests;

[TestClass]
public class AzureServiceConnectionServiceFixture
{
    private const string TenantId = "aaaabbbb-0000-cccc-1111-dddd2222eeee";
    private const string ClientId = "00001111-aaaa-2222-bbbb-3333cccc4444";

    private FakeServiceConnectionApiClient _client = null!;
    private AzureServiceConnectionService _sut = null!;

    [TestInitialize]
    public void OnTestInitialize()
    {
        _client = new FakeServiceConnectionApiClient
        {
            Project = new TeamProjectReference
            {
                Id = "c7e5f0b3-71fa-4429-9fb3-3321963a7c06",
                Name = "sandbox"
            }
        };

        _client.PipelineIdsByName["ticket-tracker"] = 42;

        _sut = new AzureServiceConnectionService(_client);
    }

    private static AzureServiceConnectionRequest CreateRequest(string pipelineName = "")
    {
        return new AzureServiceConnectionRequest
        {
            TeamProjectName = "sandbox",
            ConnectionName = "ticket-tracker-azure",
            SubscriptionId = "1ebe5edd-0000-0000-0000-d9978302201c",
            SubscriptionName = "Demo Subscription",
            TenantId = TenantId,
            ClientId = ClientId,
            PipelineName = pipelineName
        };
    }

    private ServiceConnectionInfo SeedExistingConnection()
    {
        var existing = new ServiceConnectionInfo
        {
            Id = "existing-id",
            Name = "ticket-tracker-azure",
            Type = ServiceConnectionApiClient.EndpointTypeAzureResourceManager,
            AuthorizationScheme = ServiceConnectionApiClient.SchemeWorkloadIdentityFederation,
            TenantId = TenantId,
            ClientId = ClientId,
            Issuer = FakeServiceConnectionApiClient.Issuer,
            Subject = FakeServiceConnectionApiClient.Subject
        };

        _client.ExistingConnection = existing;

        return existing;
    }

    [TestMethod]
    public async Task Create_CreatesTheConnectionAndReturnsIssuerAndSubject()
    {
        // act
        var actual = await _sut.CreateAsync(CreateRequest());

        // assert
        Assert.AreEqual(1, _client.CreateCalls.Count, "The connection should have been created.");
        Assert.AreEqual("c7e5f0b3-71fa-4429-9fb3-3321963a7c06", _client.CreateCalls[0].Project.Id);
        Assert.IsFalse(actual.AlreadyExisted);
        Assert.AreEqual(FakeServiceConnectionApiClient.Issuer, actual.Connection.Issuer);
        Assert.AreEqual(FakeServiceConnectionApiClient.Subject, actual.Connection.Subject);
        Assert.AreEqual(0, _client.AuthorizeCalls.Count, "No pipeline was asked for.");
        Assert.IsNull(actual.AuthorizedPipelineId);
    }

    [TestMethod]
    public async Task Create_ExistingConnection_IsReusedRatherThanCreated()
    {
        // arrange
        SeedExistingConnection();

        // act
        var actual = await _sut.CreateAsync(CreateRequest());

        // assert
        Assert.AreEqual(0, _client.CreateCalls.Count, "An existing connection is not created again.");
        Assert.IsTrue(actual.AlreadyExisted);
        Assert.AreEqual("existing-id", actual.Connection.Id);
        Assert.AreEqual(FakeServiceConnectionApiClient.Issuer, actual.Connection.Issuer);
        Assert.AreEqual(FakeServiceConnectionApiClient.Subject, actual.Connection.Subject);
        Assert.AreEqual(0, actual.Warnings.Count);
    }

    [TestMethod]
    public async Task Create_ExistingConnectionForAnotherIdentity_WarnsAndStillReturnsIt()
    {
        // arrange
        SeedExistingConnection().ClientId = "99999999-9999-9999-9999-999999999999";

        // act
        var actual = await _sut.CreateAsync(CreateRequest());

        // assert
        Assert.IsTrue(actual.AlreadyExisted);
        Assert.AreEqual(1, actual.Warnings.Count);
        StringAssert.Contains(actual.Warnings[0], "client id");
        StringAssert.Contains(actual.Warnings[0], "99999999-9999-9999-9999-999999999999");
    }

    [TestMethod]
    public async Task Create_ExistingConnectionThatIsNotFederated_SaysSo()
    {
        // arrange -- a secret-based connection has no issuer and subject to hand back
        var existing = SeedExistingConnection();
        existing.AuthorizationScheme = "ServicePrincipal";
        existing.Issuer = string.Empty;
        existing.Subject = string.Empty;

        // act
        var ex = await Assert.ThrowsExactlyAsync<KnownException>(
            () => _sut.CreateAsync(CreateRequest()));

        // assert
        StringAssert.Contains(ex.Message, "ServicePrincipal");
        Assert.AreEqual(0, _client.CreateCalls.Count);
    }

    [TestMethod]
    public async Task Create_WithPipeline_AuthorizesIt()
    {
        // act
        var actual = await _sut.CreateAsync(CreateRequest("ticket-tracker"));

        // assert
        Assert.AreEqual(1, _client.AuthorizeCalls.Count);
        Assert.AreEqual("sandbox", _client.AuthorizeCalls[0].TeamProjectName);
        Assert.AreEqual(actual.Connection.Id, _client.AuthorizeCalls[0].ConnectionId);
        Assert.AreEqual(42, _client.AuthorizeCalls[0].PipelineId);
        Assert.AreEqual(42, actual.AuthorizedPipelineId);
        Assert.AreEqual("ticket-tracker", actual.AuthorizedPipelineName);
    }

    [TestMethod]
    public async Task Create_ExistingConnectionWithPipeline_StillAuthorizesIt()
    {
        // arrange
        SeedExistingConnection();

        // act
        await _sut.CreateAsync(CreateRequest("ticket-tracker"));

        // assert
        Assert.AreEqual(0, _client.CreateCalls.Count);
        Assert.AreEqual(1, _client.AuthorizeCalls.Count);
        Assert.AreEqual("existing-id", _client.AuthorizeCalls[0].ConnectionId);
    }

    [TestMethod]
    public async Task Create_UnknownPipeline_FailsBeforeAnythingIsCreated()
    {
        // act
        var ex = await Assert.ThrowsExactlyAsync<KnownException>(
            () => _sut.CreateAsync(CreateRequest("no-such-pipeline")));

        // assert
        StringAssert.Contains(ex.Message, "no-such-pipeline");
        Assert.AreEqual(0, _client.CreateCalls.Count,
            "A mistyped pipeline name should not leave a connection behind.");
    }

    [TestMethod]
    public async Task Create_UnknownProject_Fails()
    {
        // arrange
        _client.Project = null;

        // act
        var ex = await Assert.ThrowsExactlyAsync<KnownException>(
            () => _sut.CreateAsync(CreateRequest()));

        // assert
        StringAssert.Contains(ex.Message, "sandbox");
        Assert.AreEqual(0, _client.CreateCalls.Count);
    }

    [TestMethod]
    public async Task Create_ServerReturnsNoIssuerAndSubject_Fails()
    {
        // arrange
        _client.CreateResponse = new ServiceConnectionInfo
        {
            Id = "new-id",
            AuthorizationScheme = ServiceConnectionApiClient.SchemeWorkloadIdentityFederation
        };

        // act
        var ex = await Assert.ThrowsExactlyAsync<KnownException>(
            () => _sut.CreateAsync(CreateRequest("ticket-tracker")));

        // assert
        StringAssert.Contains(ex.Message, "issuer and subject");
        Assert.AreEqual(0, _client.AuthorizeCalls.Count);
    }
}
