using Benday.AzureDevOpsUtil.Api;
using Benday.AzureDevOpsUtil.Api.Commands.Builds;
using Benday.AzureDevOpsUtil.Api.ServiceConnections;
using Benday.CommandsFramework;

namespace Benday.AzureDevOpsUtil.UnitTests;

[TestClass]
public class CreateAzureServiceConnectionCommandFixture
{
    private const string ClientId = "00001111-aaaa-2222-bbbb-3333cccc4444";

    private static CreateAzureServiceConnectionCommand CreateCommand(params string[] args)
    {
        var argv = new List<string> { Constants.CommandName_CreateAzureServiceConnection };
        argv.AddRange(args);

        var executionInfo = new ArgumentCollectionFactory().Parse(argv.ToArray());

        executionInfo.Options = new DefaultProgramOptions
        {
            StrictArgumentValidation = true
        };

        return new CreateAzureServiceConnectionCommand(
            executionInfo, new StringBuilderTextOutputProvider());
    }

    private static AzureServiceConnectionRequest CreateRequest()
    {
        return new AzureServiceConnectionRequest
        {
            TeamProjectName = "sandbox",
            ConnectionName = "ticket-tracker-azure",
            ClientId = ClientId
        };
    }

    private static AzureServiceConnectionResult CreateResult()
    {
        return new AzureServiceConnectionResult
        {
            Connection = new ServiceConnectionInfo
            {
                Id = "66666666-7777-8888-9999-000000000000",
                ClientId = ClientId,
                Issuer = FakeServiceConnectionApiClient.Issuer,
                Subject = FakeServiceConnectionApiClient.Subject
            }
        };
    }

    [TestMethod]
    public void Arguments_AllRequiredValuesSupplied_AreValid()
    {
        var command = CreateCommand(
            "--teamproject", "sandbox",
            "--name", "ticket-tracker-azure",
            "--subscription-id", "1ebe5edd-0000-0000-0000-d9978302201c",
            "--subscription-name", "Demo Subscription",
            "--tenant-id", "aaaabbbb-0000-cccc-1111-dddd2222eeee",
            "--client-id", ClientId);

        var actual = command.ValidateArguments();

        Assert.AreEqual(0, actual.Count, string.Join(Environment.NewLine, actual));
    }

    [TestMethod]
    public void Arguments_OptionalValuesSupplied_AreValid()
    {
        var command = CreateCommand(
            "--teamproject", "sandbox",
            "--name", "ticket-tracker-azure",
            "--subscription-id", "1ebe5edd-0000-0000-0000-d9978302201c",
            "--subscription-name", "Demo Subscription",
            "--tenant-id", "aaaabbbb-0000-cccc-1111-dddd2222eeee",
            "--client-id", ClientId,
            "--description", "No secret.",
            "--pipeline", "ticket-tracker",
            "--identity-name", "id-ticket-tracker-pipeline",
            "--resource-group", "rg-ticket-tracker");

        var actual = command.ValidateArguments();

        Assert.AreEqual(0, actual.Count, string.Join(Environment.NewLine, actual));
    }

    [TestMethod]
    public void Arguments_MissingClientId_IsNotValid()
    {
        var command = CreateCommand(
            "--teamproject", "sandbox",
            "--name", "ticket-tracker-azure",
            "--subscription-id", "1ebe5edd-0000-0000-0000-d9978302201c",
            "--subscription-name", "Demo Subscription",
            "--tenant-id", "aaaabbbb-0000-cccc-1111-dddd2222eeee");

        var actual = command.ValidateArguments();

        Assert.AreNotEqual(0, actual.Count, "The client id is required.");
    }

    [TestMethod]
    public void FormatResult_PrintsIssuerSubjectAndBothAzureCommands()
    {
        // act
        var text = string.Join("\n", CreateAzureServiceConnectionCommand.FormatResult(
            CreateRequest(), CreateResult()));

        // assert
        StringAssert.Contains(text, "Created service connection 'ticket-tracker-azure'.");
        StringAssert.Contains(text, $"Issuer:             {FakeServiceConnectionApiClient.Issuer}");
        StringAssert.Contains(text, $"Subject:            {FakeServiceConnectionApiClient.Subject}");
        StringAssert.Contains(text, "Allowed pipeline:   (none)");
        StringAssert.Contains(text, "az identity federated-credential create --identity-name <identity-name>");
        StringAssert.Contains(text, $"az ad app federated-credential create --id {ClientId}");
    }

    [TestMethod]
    public void FormatResult_ExistingConnection_SaysNothingWasCreatedAndShowsWarnings()
    {
        // arrange
        var result = CreateResult();
        result.AlreadyExisted = true;
        result.Warnings.Add("The existing connection's client id is 'x', not 'y'.");

        // act
        var text = string.Join("\n", CreateAzureServiceConnectionCommand.FormatResult(
            CreateRequest(), result));

        // assert
        StringAssert.Contains(text, "already exists. Nothing was created.");
        StringAssert.Contains(text, "Warning: The existing connection's client id is 'x', not 'y'.");
    }

    [TestMethod]
    public void FormatResult_AuthorizedPipelineAndIdentityDetails_AreShown()
    {
        // arrange
        var result = CreateResult();
        result.AuthorizedPipelineId = 42;
        result.AuthorizedPipelineName = "ticket-tracker";

        // act
        var text = string.Join("\n", CreateAzureServiceConnectionCommand.FormatResult(
            CreateRequest(), result, "id-ticket-tracker-pipeline", "rg-ticket-tracker"));

        // assert
        StringAssert.Contains(text, "Allowed pipeline:   ticket-tracker (id 42)");
        StringAssert.Contains(
            text,
            "--identity-name id-ticket-tracker-pipeline --resource-group rg-ticket-tracker");
    }
}
