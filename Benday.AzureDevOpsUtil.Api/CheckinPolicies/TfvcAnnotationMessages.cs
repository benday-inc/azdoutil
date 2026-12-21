using System.Xml;
using System.Xml.Linq;

namespace Benday.AzureDevOpsUtil.Api.CheckinPolicies;

/// <summary>
/// Builds and reads the SOAP messages for TFVC annotations, which is where
/// check-in policies are stored. There is no REST equivalent.
/// </summary>
public static class TfvcAnnotationMessages
{
    private static readonly XNamespace _Soap = "http://www.w3.org/2003/05/soap-envelope";

    private static readonly XNamespace _VersionControl =
        "http://schemas.microsoft.com/TeamFoundation/2005/06/VersionControl/ClientServices/03";

    public const string QueryOperation = "QueryAnnotation";
    public const string DeleteOperation = "DeleteAnnotation";

    public static string GetSoapAction(string operation)
    {
        return $"{_VersionControl.NamespaceName}/{operation}";
    }

    // The two operations really do case their parameter names differently.

    public static string BuildQuery(string annotationName, string serverPath)
    {
        return BuildEnvelope(
            QueryOperation,
            new XElement(_VersionControl + "annotationName", annotationName),
            new XElement(_VersionControl + "annotatedItem", serverPath));
    }

    public static string BuildDelete(string annotationName, string serverPath)
    {
        return BuildEnvelope(
            DeleteOperation,
            new XElement(_VersionControl + "AnnotationName", annotationName),
            new XElement(_VersionControl + "AnnotatedItem", serverPath));
    }

    private static string BuildEnvelope(string operation, params XElement[] parameters)
    {
        return new XElement(_Soap + "Envelope",
            new XElement(_Soap + "Body",
                new XElement(_VersionControl + operation, parameters)))
            .ToString(SaveOptions.DisableFormatting);
    }

    /// <summary>
    /// Returns the operation's response element, or null when the text is not a
    /// response to it. A sign-in page is the usual reason for that.
    /// </summary>
    public static XElement? FindResponse(string text, string operation)
    {
        return TryParse(text)?
            .Descendants()
            .FirstOrDefault(x => x.Name.LocalName == $"{operation}Response");
    }

    /// <summary>
    /// Returns the stored values for one annotation on one server path.
    /// </summary>
    public static List<string> ReadValues(
        XElement response, string annotationName, string serverPath)
    {
        return response
            .Descendants()
            .Where(x => x.Name.LocalName == "Annotation")
            .Where(x => IsMatch(x, "name", annotationName) && IsMatch(x, "item", serverPath))
            .Select(x => (string?)x.Attribute("value") ?? string.Empty)
            .Where(x => x.Length > 0)
            .ToList();
    }

    private static bool IsMatch(XElement element, string attributeName, string expected)
    {
        return string.Equals(
            ((string?)element.Attribute(attributeName))?.TrimEnd('/'),
            expected,
            StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Returns the server's message from a SOAP fault, or null when the text
    /// does not hold one.
    /// </summary>
    public static string? FindFaultMessage(string text)
    {
        var fault = TryParse(text)?
            .Descendants()
            .FirstOrDefault(x => x.Name.LocalName == "Fault");

        // SOAP 1.2 puts the message in Reason/Text and SOAP 1.1 in faultstring
        var message = fault?
            .Descendants()
            .FirstOrDefault(x => x.Name.LocalName is "Text" or "faultstring")?
            .Value;

        return string.IsNullOrWhiteSpace(message) == true ? null : message.Trim();
    }

    /// <summary>
    /// True for the fault "It's not possible to operate with deprecated
    /// policies". The link is checked too because it is not translated.
    /// </summary>
    public static bool IsDeprecatedPolicyFault(string? faultMessage)
    {
        return faultMessage != null &&
            (faultMessage.Contains("deprecated policies", StringComparison.OrdinalIgnoreCase) ||
            faultMessage.Contains("tfvc-policy-blogpost", StringComparison.OrdinalIgnoreCase));
    }

    private static XDocument? TryParse(string text)
    {
        try
        {
            return XDocument.Parse(text);
        }
        catch (XmlException)
        {
            return null;
        }
    }
}
