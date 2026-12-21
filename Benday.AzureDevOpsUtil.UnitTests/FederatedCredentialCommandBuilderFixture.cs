using Benday.AzureDevOpsUtil.Api.ServiceConnections;

namespace Benday.AzureDevOpsUtil.UnitTests;

[TestClass]
public class FederatedCredentialCommandBuilderFixture
{
    private const string Issuer = FakeServiceConnectionApiClient.Issuer;
    private const string Subject = FakeServiceConnectionApiClient.Subject;

    [TestMethod]
    public void ManagedIdentityCommand_WithIdentityDetails_IsReadyToRun()
    {
        var actual = FederatedCredentialCommandBuilder.BuildManagedIdentityCommand(
            "ticket-tracker-azure", Issuer, Subject,
            "id-ticket-tracker-pipeline", "rg-ticket-tracker");

        Assert.AreEqual(
            "az identity federated-credential create" +
            " --identity-name id-ticket-tracker-pipeline" +
            " --resource-group rg-ticket-tracker" +
            " --name azure-devops-ticket-tracker-azure" +
            $" --issuer \"{Issuer}\"" +
            $" --subject \"{Subject}\"" +
            " --audiences api://AzureADTokenExchange",
            actual);
    }

    [TestMethod]
    public void ManagedIdentityCommand_WithoutIdentityDetails_LeavesPlaceholders()
    {
        var actual = FederatedCredentialCommandBuilder.BuildManagedIdentityCommand(
            "ticket-tracker-azure", Issuer, Subject);

        StringAssert.Contains(actual, "--identity-name <identity-name>");
        StringAssert.Contains(actual, "--resource-group <resource-group>");
    }

    [TestMethod]
    public void AppRegistrationCommand_CarriesTheCredentialAsJson()
    {
        var actual = FederatedCredentialCommandBuilder.BuildAppRegistrationCommand(
            "ticket-tracker-azure", Issuer, Subject, "00001111-aaaa-2222-bbbb-3333cccc4444");

        Assert.AreEqual(
            "az ad app federated-credential create --id 00001111-aaaa-2222-bbbb-3333cccc4444" +
            " --parameters '{\"name\":\"azure-devops-ticket-tracker-azure\"," +
            $"\"issuer\":\"{Issuer}\"," +
            $"\"subject\":\"{Subject}\"," +
            "\"audiences\":[\"api://AzureADTokenExchange\"]}'",
            actual);
    }

    [TestMethod]
    public void CredentialName_ReplacesWhatAzureDoesNotAccept()
    {
        var actual = FederatedCredentialCommandBuilder.GetCredentialName("My Azure (prod)");

        Assert.AreEqual("azure-devops-My-Azure--prod-", actual);
    }

    [TestMethod]
    public void CredentialName_IsCappedAtAzuresLimit()
    {
        var actual = FederatedCredentialCommandBuilder.GetCredentialName(new string('a', 200));

        Assert.AreEqual(120, actual.Length);
    }
}
