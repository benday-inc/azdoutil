namespace Benday.AzureDevOpsUtil.Api.Commands.ProcessTemplates;

/// <summary>
/// A state as it exists on a work item type in an inherited process.
/// </summary>
public record ExistingWorkItemState(string Id, string Name, string StateCategory, bool Hidden);

/// <summary>
/// A state the backlog refinement process needs to have.
/// </summary>
public record RequiredWorkItemState(string Name, string StateCategory, string Color);

/// <summary>
/// What has to change on the requirement work item type (Product Backlog Item
/// or User Story) to turn it into the backlog refinement workflow. Works for a
/// brand new inherited process and for one created by an older version of this
/// tool, so running the command again brings an existing process up to date.
///
/// The workflow, in order:
///   New -> Approved -> Needs Refinement -> Ready for Sprint   (the backlog)
///   To Do                                                     (in the sprint, not started)
///   In Progress (Scrum) / Active (Agile)                      (started)
///   Done (Scrum) / Closed (Agile)
///
/// "To Do" is in the Proposed category on purpose: cycle time starts when work
/// starts, not when the item is pulled into a sprint.
///
/// Stock Scrum calls its started state "Committed", which reads as "we promised
/// it" rather than "someone is working on it". An inherited state cannot be
/// renamed or moved to another category, so Committed is hidden and replaced
/// by "In Progress".
/// </summary>
public static class BacklogRefinementStatePlan
{
    public const string StateCategoryProposed = "Proposed";
    public const string StateCategoryInProgress = "InProgress";

    public const string StateApproved = "Approved";
    public const string StateNeedsRefinement = "Needs Refinement";
    public const string StateReadyForSprint = "Ready for Sprint";
    public const string StateToDo = "To Do";
    public const string StateInProgress = "In Progress";
    public const string StateCommitted = "Committed";

    private const string ColorProposed = "b2b2b2";
    private const string ColorInProgress = "007acc";

    /// <summary>
    /// The states the process must have, in the order they should be created.
    /// </summary>
    public static List<RequiredWorkItemState> GetRequiredStates(bool isAgile)
    {
        var states = new List<RequiredWorkItemState>();

        if (isAgile == true)
        {
            // Scrum already has Approved; Agile does not
            states.Add(new(StateApproved, StateCategoryProposed, ColorProposed));
        }

        states.Add(new(StateNeedsRefinement, StateCategoryProposed, ColorProposed));
        states.Add(new(StateReadyForSprint, StateCategoryProposed, ColorProposed));
        states.Add(new(StateToDo, StateCategoryProposed, ColorProposed));

        if (isAgile == false)
        {
            states.Add(new(StateInProgress, StateCategoryInProgress, ColorInProgress));
        }

        return states;
    }

    /// <summary>
    /// Names of inherited states that should be hidden.
    /// </summary>
    public static List<string> GetStateNamesToHide(bool isAgile)
    {
        return isAgile ? new List<string>() : new List<string> { StateCommitted };
    }

    /// <summary>
    /// The required states that the work item type does not have yet.
    /// </summary>
    public static List<RequiredWorkItemState> GetStatesToCreate(
        bool isAgile, IEnumerable<ExistingWorkItemState> existingStates)
    {
        var existingNames = new HashSet<string>(
            existingStates.Select(x => x.Name), StringComparer.OrdinalIgnoreCase);

        return GetRequiredStates(isAgile)
            .Where(x => existingNames.Contains(x.Name) == false)
            .ToList();
    }

    /// <summary>
    /// The existing states that should be hidden and are not hidden yet.
    /// </summary>
    public static List<ExistingWorkItemState> GetStatesToHide(
        bool isAgile, IEnumerable<ExistingWorkItemState> existingStates)
    {
        var namesToHide = new HashSet<string>(
            GetStateNamesToHide(isAgile), StringComparer.OrdinalIgnoreCase);

        return existingStates
            .Where(x => namesToHide.Contains(x.Name) && x.Hidden == false)
            .ToList();
    }
}
