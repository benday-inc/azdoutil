using System.Text.Json.Serialization;

namespace Benday.AzureDevOpsUtil.Api.ScriptGenerator;

/// <summary>
/// The area setup for one generated team. See
/// <see cref="CreatePlan(string, int)"/> for which team gets what.
/// </summary>
public class GeneratedTeamArea
{
    /// <summary>Area used by the team whose area is not named after it.</summary>
    public const string MismatchedAreaName = "Checkout";

    /// <summary>Child area of the team that includes sub-areas.</summary>
    public const string ChildAreaNameForSubAreaTeam = "Platform";

    public string TeamName { get; init; } = string.Empty;
    public string AreaName { get; init; } = string.Empty;
    public string AreaPath { get; init; } = string.Empty;
    public string? ChildAreaName { get; init; }
    public string? ChildAreaPath { get; init; }
    public bool IncludeChildren { get; init; }

    /// <summary>
    /// True when the area is not the one team creation already made.
    /// </summary>
    public bool AreaNeedsCreating { get; init; }

    /// <summary>
    /// True when nothing has to change after the team is created.
    /// </summary>
    public bool IsDefaultSetup =>
        AreaNeedsCreating == false && ChildAreaName == null && IncludeChildren == false;

    /// <summary>
    /// Area for the team's Nth requirement (0-based). A team with a child area
    /// puts every third one there.
    /// </summary>
    public string GetAreaPathForItem(int index)
    {
        if (ChildAreaPath != null && index % 3 == 2)
        {
            return ChildAreaPath;
        }

        return AreaPath;
    }

    /// <summary>
    /// Team 1: area named after the team. Team 2: area not named after the
    /// team. Team 3: area named after the team with a child area and
    /// "include sub-areas" on. Any further teams: same as Team 1.
    /// </summary>
    public static List<GeneratedTeamArea> CreatePlan(string projectName, int teamCount)
    {
        var plan = new List<GeneratedTeamArea>();

        for (int i = 0; i < teamCount; i++)
        {
            var teamName = $"Team {i + 1}";

            if (i == 1)
            {
                plan.Add(new GeneratedTeamArea
                {
                    TeamName = teamName,
                    AreaName = MismatchedAreaName,
                    AreaPath = $"{projectName}\\{MismatchedAreaName}",
                    AreaNeedsCreating = true
                });
            }
            else if (i == 2)
            {
                plan.Add(new GeneratedTeamArea
                {
                    TeamName = teamName,
                    AreaName = teamName,
                    AreaPath = $"{projectName}\\{teamName}",
                    ChildAreaName = ChildAreaNameForSubAreaTeam,
                    ChildAreaPath = $"{projectName}\\{teamName}\\{ChildAreaNameForSubAreaTeam}",
                    IncludeChildren = true
                });
            }
            else
            {
                plan.Add(new GeneratedTeamArea
                {
                    TeamName = teamName,
                    AreaName = teamName,
                    AreaPath = $"{projectName}\\{teamName}"
                });
            }
        }

        return plan;
    }
}

public class CreateClassificationNodeRequest
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;
}

public class CreateClassificationNodeResponse
{
    [JsonPropertyName("id")]
    public int Id { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("path")]
    public string Path { get; set; } = string.Empty;
}

public class SetTeamFieldValuesRequest
{
    [JsonPropertyName("defaultValue")]
    public string DefaultValue { get; set; } = string.Empty;

    [JsonPropertyName("values")]
    public List<TeamFieldValue> Values { get; set; } = new();
}

public class TeamFieldValue
{
    [JsonPropertyName("value")]
    public string Value { get; set; } = string.Empty;

    [JsonPropertyName("includeChildren")]
    public bool IncludeChildren { get; set; }
}

public class ClassificationNodeTreeResponse
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("identifier")]
    public string Identifier { get; set; } = string.Empty;

    [JsonPropertyName("children")]
    public List<ClassificationNodeTreeResponse> Children { get; set; } = new();
}

public class SubscribeTeamToIterationRequest
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;
}
