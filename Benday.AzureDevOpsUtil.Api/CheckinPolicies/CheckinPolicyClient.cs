using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Xml.Linq;

using Benday.CommandsFramework;

namespace Benday.AzureDevOpsUtil.Api.CheckinPolicies;

/// <summary>
/// Reads and removes check-in policies through the TFVC SOAP service. These are
/// the calls that TeamProject.GetCheckinPolicies() and SetCheckinPolicies(null)
/// make in Microsoft's .NET Framework client library, issued directly so that
/// the library and Windows are not needed.
/// </summary>
public class CheckinPolicyClient : ICheckinPolicyClient
{
    /// <summary>
    /// Where the legacy (BinaryFormatter) policies are stored.
    /// </summary>
    public const string LegacyAnnotationName = "CheckinPolicies";

    /// <summary>
    /// Where the current (JSON) policies are stored.
    /// </summary>
    public const string CurrentAnnotationName = "CheckinClientPolicies";

    /// <summary>
    /// Relative to the collection url.
    /// </summary>
    public const string ServiceUrl = "VersionControl/v1.0/Repository.asmx";

    private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _Send;

    public CheckinPolicyClient(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
    {
        _Send = send;
    }

    public async Task<CheckinPolicySet> GetLegacyPoliciesAsync(
        string projectName, CancellationToken cancellationToken)
    {
        try
        {
            return await GetPoliciesAsync(LegacyAnnotationName, projectName, cancellationToken);
        }
        catch (DeprecatedPolicyException ex)
        {
            // the server still accepts the delete, so this must not stop a clear
            return new CheckinPolicySet { IsReadRefused = true, ReadError = ex.Message };
        }
    }

    public Task<CheckinPolicySet> GetCurrentPoliciesAsync(
        string projectName, CancellationToken cancellationToken)
    {
        return GetPoliciesAsync(CurrentAnnotationName, projectName, cancellationToken);
    }

    public async Task DeleteLegacyPoliciesAsync(
        string projectName, CancellationToken cancellationToken)
    {
        await CallAsync(
            TfvcAnnotationMessages.DeleteOperation,
            TfvcAnnotationMessages.BuildDelete(LegacyAnnotationName, GetServerPath(projectName)),
            "Could not clear the legacy check-in policies. This needs Project Administrator " +
            "permission on the team project.",
            cancellationToken);
    }

    private async Task<CheckinPolicySet> GetPoliciesAsync(
        string annotationName, string projectName, CancellationToken cancellationToken)
    {
        var serverPath = GetServerPath(projectName);

        var response = await CallAsync(
            TfvcAnnotationMessages.QueryOperation,
            TfvcAnnotationMessages.BuildQuery(annotationName, serverPath),
            "Could not read the check-in policies.",
            cancellationToken);

        return CheckinPolicyEnvelopeReader.Read(
            TfvcAnnotationMessages.ReadValues(response, annotationName, serverPath));
    }

    private static string GetServerPath(string projectName)
    {
        return $"$/{projectName}";
    }

    private async Task<XElement> CallAsync(
        string operation, string envelope, string failureMessage,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, ServiceUrl)
        {
            Content = new StringContent(envelope, Encoding.UTF8)
        };

        var action = $"\"{TfvcAnnotationMessages.GetSoapAction(operation)}\"";

        request.Content.Headers.ContentType =
            MediaTypeHeaderValue.Parse($"application/soap+xml; charset=utf-8; action={action}");

        using var response = await _Send(request, cancellationToken);

        var text = await response.Content.ReadAsStringAsync(cancellationToken);

        var fault = TfvcAnnotationMessages.FindFaultMessage(text);

        if (TfvcAnnotationMessages.IsDeprecatedPolicyFault(fault) == true)
        {
            throw new DeprecatedPolicyException(fault!);
        }

        if (fault != null)
        {
            throw new KnownException($"{failureMessage} The server said: {fault}");
        }

        if (response.StatusCode == HttpStatusCode.Unauthorized ||
            response.StatusCode == HttpStatusCode.Forbidden)
        {
            throw new KnownException(
                $"{failureMessage} The server refused the credentials " +
                $"({(int)response.StatusCode} {response.ReasonPhrase}). Check that the token " +
                "has not expired and that its scopes cover TFVC.");
        }

        // A successful status is not enough: a rejected token can come back as
        // a 200 holding a sign-in page, which must not read as "no policies".
        var result = TfvcAnnotationMessages.FindResponse(text, operation);

        if (response.IsSuccessStatusCode == false || result == null)
        {
            throw new KnownException(
                $"{failureMessage} The server sent an unexpected response to {operation} " +
                $"({(int)response.StatusCode} {response.ReasonPhrase}).");
        }

        return result;
    }
}
