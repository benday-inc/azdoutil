using System.Net;
using System.Text;

using Benday.AzureDevOpsUtil.Api.CheckinPolicies;
using Benday.AzureDevOpsUtil.Api.Commands.VersionControl;
using Benday.CommandsFramework;

namespace Benday.AzureDevOpsUtil.UnitTests;

[TestClass]
public class CheckinPolicyFixture
{
    private const string ProjectName = "My Project";
    private const string ServerPath = "$/My Project";

    private static readonly byte[] _BinarySettings = { 0, 1, 0, 0, 0, 255 };

    /// <summary>
    /// Writes a policy the way PolicyEnvelope.Save() does in Microsoft's client.
    /// </summary>
    private static void WritePolicy(
        BinaryWriter writer, string name, string assemblyName, bool enabled, byte[] settings)
    {
        writer.Write(name);
        writer.Write($"{name}.Class");
        writer.Write(assemblyName);
        writer.Write("Install it");
        writer.Write(enabled);
        writer.Write(settings.Length);
        writer.Write(settings);
    }

    private static string CreateStoredValue(Action<BinaryWriter> write)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8);

        write(writer);
        writer.Flush();

        return Convert.ToBase64String(stream.ToArray());
    }

    private static string CreateTwoPolicyValue()
    {
        return CreateStoredValue(writer =>
        {
            WritePolicy(writer, "Builds", "Microsoft.TeamFoundation.Build", true, _BinarySettings);
            WritePolicy(writer, "Contoso Rules", "Contoso.Policies", false, _BinarySettings);
        });
    }

    private static string CreateEnvelope(string body)
    {
        return
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
            "<soap:Envelope xmlns:soap=\"http://www.w3.org/2003/05/soap-envelope\">" +
            $"<soap:Body>{body}</soap:Body></soap:Envelope>";
    }

    private static string CreateQueryResponse(params string[] annotations)
    {
        return CreateEnvelope(
            "<QueryAnnotationResponse xmlns=\"http://schemas.microsoft.com/TeamFoundation/2005/06/" +
            "VersionControl/ClientServices/03\"><QueryAnnotationResult>" +
            string.Concat(annotations) +
            "</QueryAnnotationResult></QueryAnnotationResponse>");
    }

    private static string CreateAnnotation(string name, string item, string value)
    {
        return $"<Annotation item=\"{item}\" name=\"{name}\" value=\"{value}\" v=\"0\" />";
    }

    private static CheckinPolicyClient CreateClient(
        string responseBody,
        HttpStatusCode status = HttpStatusCode.OK,
        Action<HttpRequestMessage, string>? onRequest = null)
    {
        return new CheckinPolicyClient(async (request, cancellationToken) =>
        {
            var body = await request.Content!.ReadAsStringAsync(cancellationToken);

            onRequest?.Invoke(request, body);

            return new HttpResponseMessage(status) { Content = new StringContent(responseBody) };
        });
    }

    [TestMethod]
    public void Read_ReturnsEveryPolicyInTheValue()
    {
        var actual = CheckinPolicyEnvelopeReader.Read(new[] { CreateTwoPolicyValue() });

        Assert.AreEqual(string.Empty, actual.ReadError);
        Assert.AreEqual(2, actual.Policies.Count);
        Assert.AreEqual("Builds", actual.Policies[0].Name);
        Assert.AreEqual("Builds.Class", actual.Policies[0].ClassName);
        Assert.AreEqual("Install it", actual.Policies[0].InstallationInstructions);
        Assert.IsTrue(actual.Policies[0].IsEnabled);
        Assert.IsFalse(actual.Policies[0].IsCustom);
        Assert.AreEqual("Contoso Rules", actual.Policies[1].Name);
        Assert.IsFalse(actual.Policies[1].IsEnabled);
        Assert.IsTrue(actual.Policies[1].IsCustom);
    }

    [TestMethod]
    public void Read_ReturnsSettingsOnlyWhenTheyAreJson()
    {
        var value = CreateStoredValue(writer =>
        {
            WritePolicy(writer, "Old", "Microsoft.X", true, _BinarySettings);
            WritePolicy(writer, "New", "Microsoft.X", true, Encoding.UTF8.GetBytes("{\"a\":1}"));
        });

        var actual = CheckinPolicyEnvelopeReader.Read(new[] { value });

        Assert.AreEqual(string.Empty, actual.Policies[0].SettingsJson);
        Assert.AreEqual("{\"a\":1}", actual.Policies[1].SettingsJson);
    }

    [TestMethod]
    public void Read_KeepsWhatItCouldReadWhenTheValueIsTruncated()
    {
        var bytes = Convert.FromBase64String(CreateTwoPolicyValue());
        var truncated = Convert.ToBase64String(bytes, 0, bytes.Length - 2);

        var actual = CheckinPolicyEnvelopeReader.Read(new[] { truncated });

        Assert.AreEqual(1, actual.Policies.Count);
        Assert.AreNotEqual(string.Empty, actual.ReadError);
        Assert.IsTrue(actual.HasStoredValue, "Unreadable policies still block check-ins.");
    }

    [TestMethod]
    public void Read_ReportsAValueThatIsNotBase64()
    {
        var actual = CheckinPolicyEnvelopeReader.Read(new[] { "not base64!" });

        Assert.AreNotEqual(string.Empty, actual.ReadError);
        Assert.IsTrue(actual.HasStoredValue);
    }

    [TestMethod]
    public async Task GetLegacyPolicies_AsksForTheLegacyAnnotationOnTheProjectFolder()
    {
        var requestBody = string.Empty;
        var contentType = string.Empty;
        var url = string.Empty;

        var client = CreateClient(
            CreateQueryResponse(
                CreateAnnotation("CheckinPolicies", ServerPath, CreateTwoPolicyValue())),
            onRequest: (request, body) =>
            {
                requestBody = body;
                contentType = request.Content!.Headers.ContentType!.ToString();
                url = request.RequestUri!.ToString();
            });

        var actual = await client.GetLegacyPoliciesAsync(ProjectName, CancellationToken.None);

        Assert.AreEqual(2, actual.Policies.Count);
        Assert.AreEqual("VersionControl/v1.0/Repository.asmx", url);
        StringAssert.Contains(requestBody, "<annotationName>CheckinPolicies</annotationName>");
        StringAssert.Contains(requestBody, "<annotatedItem>$/My Project</annotatedItem>");
        StringAssert.Contains(contentType, "application/soap+xml");
        StringAssert.Contains(contentType, "ClientServices/03/QueryAnnotation\"");
    }

    [TestMethod]
    public async Task GetLegacyPolicies_IgnoresAnnotationsForOtherItemsAndNames()
    {
        var client = CreateClient(CreateQueryResponse(
            CreateAnnotation("CheckinPolicies", "$/Other", CreateTwoPolicyValue()),
            CreateAnnotation("CheckinClientPolicies", ServerPath, CreateTwoPolicyValue())));

        var actual = await client.GetLegacyPoliciesAsync(ProjectName, CancellationToken.None);

        Assert.IsFalse(actual.HasStoredValue);
    }

    [TestMethod]
    public async Task DeleteLegacyPolicies_NamesTheLegacyAnnotationAndNeverTheCurrentOne()
    {
        var requestBody = string.Empty;

        var client = CreateClient(
            CreateEnvelope("<DeleteAnnotationResponse />"),
            onRequest: (_, body) => requestBody = body);

        await client.DeleteLegacyPoliciesAsync(ProjectName, CancellationToken.None);

        StringAssert.Contains(requestBody, "<AnnotationName>CheckinPolicies</AnnotationName>");
        StringAssert.Contains(requestBody, "<AnnotatedItem>$/My Project</AnnotatedItem>");
        Assert.IsFalse(requestBody.Contains("CheckinClientPolicies"));
    }

    [TestMethod]
    public async Task DeleteLegacyPolicies_ReportsTheServersFaultMessage()
    {
        var client = CreateClient(
            CreateEnvelope(
                "<soap:Fault><soap:Code><soap:Value>soap:Receiver</soap:Value></soap:Code>" +
                "<soap:Reason><soap:Text xml:lang=\"en\">TF14098: Access Denied</soap:Text>" +
                "</soap:Reason></soap:Fault>"),
            HttpStatusCode.InternalServerError);

        var ex = await Assert.ThrowsExactlyAsync<KnownException>(
            () => client.DeleteLegacyPoliciesAsync(ProjectName, CancellationToken.None));

        StringAssert.Contains(ex.Message, "TF14098: Access Denied");
        StringAssert.Contains(ex.Message, "Project Administrator");
    }

    /// <summary>
    /// The message is the one Azure DevOps Services sends when asked to save a
    /// legacy policy. If it answers a read the same way, the policies must not
    /// look absent and must still be removable.
    /// </summary>
    [TestMethod]
    public async Task GetLegacyPolicies_TreatsADeprecatedPolicyFaultAsPoliciesItCannotRead()
    {
        var client = CreateClient(
            CreateEnvelope(
                "<soap:Fault><soap:Reason><soap:Text>It's not possible to operate with " +
                "deprecated policies, please see Azure DevOps blog for more information. " +
                "https://aka.ms/tfvc-policy-blogpost</soap:Text></soap:Reason></soap:Fault>"),
            HttpStatusCode.InternalServerError);

        var actual = await client.GetLegacyPoliciesAsync(ProjectName, CancellationToken.None);

        Assert.IsTrue(actual.IsReadRefused);
        Assert.IsTrue(actual.HasStoredValue);
        StringAssert.Contains(
            CheckinPolicyReportFormatter.FormatLegacy(ProjectName, actual),
            "can still be removed");
    }

    [TestMethod]
    public async Task GetLegacyPolicies_DoesNotReadASignInPageAsNoPolicies()
    {
        var client = CreateClient("<!DOCTYPE html><html><body>Sign in<br></body></html>");

        await Assert.ThrowsExactlyAsync<KnownException>(
            () => client.GetLegacyPoliciesAsync(ProjectName, CancellationToken.None));
    }

    [TestMethod]
    public async Task Clear_RemovesNothingWhenTheRecordCannotBeSaved()
    {
        var client = new FakeCheckinPolicyClient();

        await Assert.ThrowsExactlyAsync<KnownException>(
            () => new LegacyCheckinPolicyCleaner(client).ClearAsync(
                ProjectName,
                () => throw new KnownException("disk full"),
                CancellationToken.None));

        Assert.AreEqual(0, client.DeleteCount);
    }

    [TestMethod]
    public async Task Clear_SavesTheRecordBeforeRemovingThePolicies()
    {
        var client = new FakeCheckinPolicyClient();
        var deletesWhenSaved = -1;

        await new LegacyCheckinPolicyCleaner(client).ClearAsync(
            ProjectName, () => deletesWhenSaved = client.DeleteCount, CancellationToken.None);

        Assert.AreEqual(0, deletesWhenSaved);
        Assert.AreEqual(1, client.DeleteCount);
    }

    [TestMethod]
    public async Task Clear_ReportsPoliciesThatAreStillThereAfterward()
    {
        var client = new FakeCheckinPolicyClient { IgnoreDelete = true };

        await Assert.ThrowsExactlyAsync<KnownException>(
            () => new LegacyCheckinPolicyCleaner(client).ClearAsync(
                ProjectName, () => { }, CancellationToken.None));
    }

    /// <summary>
    /// The first payload is what Azure DevOps Services really sends for a
    /// Git-only project: a 200 and no items.
    /// </summary>
    [TestMethod]
    [DataRow("{\"value\":[],\"count\":0}", false)]
    [DataRow("{\"value\":[{\"path\":\"$/App\",\"isFolder\":true}],\"count\":1}", true)]
    public void HasItems_IsFalseForAProjectWithoutTfvc(string itemsJson, bool expected)
    {
        Assert.AreEqual(expected, LegacyCheckinPoliciesCommandBase.HasItems(itemsJson));
    }

    [TestMethod]
    public void FormatLegacy_MarksCustomPolicies()
    {
        var policies = CheckinPolicyEnvelopeReader.Read(new[] { CreateTwoPolicyValue() });

        var actual = CheckinPolicyReportFormatter.FormatLegacy(ProjectName, policies);

        StringAssert.Contains(actual, "Contoso Rules [CUSTOM]");
        Assert.IsFalse(actual.Contains("Builds [CUSTOM]"));
    }

    [TestMethod]
    public void FormatRecord_IncludesTheStoredValue()
    {
        var value = CreateTwoPolicyValue();

        var actual = CheckinPolicyReportFormatter.FormatRecord(
            "https://dev.azure.com/org/", ProjectName,
            CheckinPolicyEnvelopeReader.Read(new[] { value }), DateTime.UtcNow);

        using var document = System.Text.Json.JsonDocument.Parse(actual);

        Assert.AreEqual(
            value, document.RootElement.GetProperty("RawValues")[0].GetString());
    }

    private class FakeCheckinPolicyClient : ICheckinPolicyClient
    {
        public int DeleteCount { get; private set; }
        public bool IgnoreDelete { get; set; }

        public Task<CheckinPolicySet> GetLegacyPoliciesAsync(
            string projectName, CancellationToken cancellationToken)
        {
            var isStored = DeleteCount == 0 || IgnoreDelete == true;

            return Task.FromResult(CheckinPolicyEnvelopeReader.Read(
                isStored == true ? new[] { CreateTwoPolicyValue() } : Array.Empty<string>()));
        }

        public Task<CheckinPolicySet> GetCurrentPoliciesAsync(
            string projectName, CancellationToken cancellationToken)
        {
            return Task.FromResult(new CheckinPolicySet());
        }

        public Task DeleteLegacyPoliciesAsync(
            string projectName, CancellationToken cancellationToken)
        {
            DeleteCount++;

            return Task.CompletedTask;
        }
    }
}
