using System.Text.Json.Serialization;

namespace Benday.AzureDevOpsUtil.Api.Messages;

/// <summary>
/// A work item type in a process, from
/// GET _apis/work/processes/{processId}/workitemtypes
/// </summary>
public class ProcessWorkItemTypeInfo
{
    [JsonPropertyName("referenceName")]
    public string RefName { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Reference name of the system work item type this one inherits from.
    /// Empty for a system type that has not been customized in this process.
    /// </summary>
    [JsonPropertyName("inherits")]
    public string? InheritsFromWorkItemRefName { get; set; }
}

public class ProcessWorkItemTypeListResponse
{
    [JsonPropertyName("count")]
    public int Count { get; set; }

    [JsonPropertyName("value")]
    public List<ProcessWorkItemTypeInfo> Value { get; set; } = new();
}

/// <summary>
/// A state of a work item type in a process, from
/// GET _apis/work/processes/{processId}/workitemtypes/{witRefName}/states
/// </summary>
public class ProcessWorkItemStateInfo
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("stateCategory")]
    public string StateCategory { get; set; } = string.Empty;

    [JsonPropertyName("order")]
    public int Order { get; set; }

    [JsonPropertyName("customizationType")]
    public string CustomizationType { get; set; } = string.Empty;

    /// <summary>
    /// The server leaves this out entirely for a state that is not hidden.
    /// </summary>
    [JsonPropertyName("hidden")]
    public bool? Hidden { get; set; }
}

public class ProcessWorkItemStateListResponse
{
    [JsonPropertyName("count")]
    public int Count { get; set; }

    [JsonPropertyName("value")]
    public List<ProcessWorkItemStateInfo> Value { get; set; } = new();
}
