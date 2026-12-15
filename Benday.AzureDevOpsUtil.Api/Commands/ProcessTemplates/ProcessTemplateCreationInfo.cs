using System;
using System.Collections.Generic;
using System.Text;

using Benday.AzureDevOpsUtil.Api.ScriptGenerator;
using Benday.CommandsFramework;
using Benday.Common;

namespace Benday.AzureDevOpsUtil.Api.Commands.ProcessTemplates;

public class ProcessTemplateCreationInfo
{
    public bool UseRefinement { get; set; } = false;
    public string TemplateName { get; set; } = string.Empty;
    public string RequirementWorkItemTypeFullName { get; set; } = string.Empty;
    public string RequirementWorkItemTypeAbbreviationName { get; set; } = string.Empty;

    public string RequirementDoneStateName { get; set; } = string.Empty;
    public string InProgressStateName { get; set; } = string.Empty;
    public string ReadyForSprintStateName { get; set; } = string.Empty;
    public string RefinementStateName { get; set; } = string.Empty;
    public string AcceptedOnSprintBacklogStateName { get; set; } = string.Empty;
    public string TaskDoneStateName { get; set; } = "Done";

    /// <summary>
    /// State for a requirement the product owner has accepted as worth doing but
    /// that has not been looked at in detail yet. Empty when the process does
    /// not use a separate state for this (the non-refinement templates).
    /// </summary>
    public string ApprovedStateName { get; set; } = string.Empty;

    /// <summary>
    /// State for a requirement that is in the sprint but has not been started
    /// ("To Do"). Empty when the process has no such state, in which case
    /// sprint planning moves the item straight to
    /// <see cref="AcceptedOnSprintBacklogStateName"/>.
    /// </summary>
    public string SelectedForSprintStateName { get; set; } = string.Empty;

    /// <summary>
    /// State for a requirement that was considered and rejected.
    /// </summary>
    public string RemovedStateName { get; set; } = "Removed";

    /// <summary>
    /// True when the process has a state for "in the sprint, not started".
    /// </summary>
    public bool HasSelectedForSprintState => string.IsNullOrWhiteSpace(SelectedForSprintStateName) == false;

    public const string ProcessNameScrum = "Scrum";
    public const string ProcessNameScrumWithRefinement = "Scrum with Backlog Refinement";
    public const string ProcessNameAgile = "Agile";
    public const string ProcessNameAgileWithRefinement = "Agile with Backlog Refinement";

    public static readonly string[] SupportedProcessNames = new[]
    {
        ProcessNameScrum,
        ProcessNameScrumWithRefinement,
        ProcessNameAgile,
        ProcessNameAgileWithRefinement
    };

    /// <summary>
    /// The state names the script generator uses for a process template.
    /// </summary>
    public static ProcessTemplateCreationInfo ForProcess(string processTemplateName)
    {
        if (Is(processTemplateName, ProcessNameScrum))
        {
            return new ProcessTemplateCreationInfo
            {
                TemplateName = "Scrum",
                UseRefinement = false,
                RequirementWorkItemTypeFullName = "Product Backlog Item",
                RequirementWorkItemTypeAbbreviationName = "PBI",
                InProgressStateName = "Committed",
                RequirementDoneStateName = "Done",
                RefinementStateName = "Approved",
                ReadyForSprintStateName = "Approved",
                AcceptedOnSprintBacklogStateName = "Committed",
                TaskDoneStateName = "Done"
            };
        }
        else if (Is(processTemplateName, ProcessNameScrumWithRefinement))
        {
            return new ProcessTemplateCreationInfo
            {
                TemplateName = "Scrum",
                UseRefinement = true,
                RequirementWorkItemTypeFullName = "Product Backlog Item",
                RequirementWorkItemTypeAbbreviationName = "PBI",
                ApprovedStateName = BacklogRefinementStatePlan.StateApproved,
                RefinementStateName = BacklogRefinementStatePlan.StateNeedsRefinement,
                ReadyForSprintStateName = BacklogRefinementStatePlan.StateReadyForSprint,
                SelectedForSprintStateName = BacklogRefinementStatePlan.StateToDo,
                InProgressStateName = BacklogRefinementStatePlan.StateInProgress,
                AcceptedOnSprintBacklogStateName = BacklogRefinementStatePlan.StateInProgress,
                RequirementDoneStateName = "Done",
                TaskDoneStateName = "Done"
            };
        }
        else if (Is(processTemplateName, ProcessNameAgile))
        {
            return new ProcessTemplateCreationInfo
            {
                TemplateName = "Agile",
                UseRefinement = false,
                RequirementWorkItemTypeFullName = "User Story",
                RequirementWorkItemTypeAbbreviationName = "story",
                InProgressStateName = "Active",
                RequirementDoneStateName = "Closed",
                RefinementStateName = "New",
                ReadyForSprintStateName = "New",
                AcceptedOnSprintBacklogStateName = "Active",
                TaskDoneStateName = "Closed"
            };
        }
        else if (Is(processTemplateName, ProcessNameAgileWithRefinement))
        {
            return new ProcessTemplateCreationInfo
            {
                TemplateName = "Agile with Backlog Refinement",
                UseRefinement = true,
                RequirementWorkItemTypeFullName = "User Story",
                RequirementWorkItemTypeAbbreviationName = "story",
                ApprovedStateName = BacklogRefinementStatePlan.StateApproved,
                RefinementStateName = BacklogRefinementStatePlan.StateNeedsRefinement,
                ReadyForSprintStateName = BacklogRefinementStatePlan.StateReadyForSprint,
                SelectedForSprintStateName = BacklogRefinementStatePlan.StateToDo,
                InProgressStateName = "Active",
                AcceptedOnSprintBacklogStateName = "Active",
                RequirementDoneStateName = "Closed",
                TaskDoneStateName = "Closed"
            };
        }
        else
        {
            throw new KnownException($"Process template '{processTemplateName}' not supported.");
        }
    }

    private static bool Is(string value, string expected)
    {
        return string.Equals(value?.Trim(), expected, StringComparison.CurrentCultureIgnoreCase);
    }


    public string GetWorkItemTypeForAction(WorkItemScriptAction action)
    {
        if (action.Definition.WorkItemType.EqualsCaseInsensitive("PBI") ||
            action.Definition.WorkItemType.EqualsCaseInsensitive("Product Backlog Item") ||
            action.Definition.WorkItemType.EqualsCaseInsensitive("User Story"))
        {
            if (RequirementWorkItemTypeFullName.IsNullOrEmpty())
            {
                throw new InvalidOperationException($"{nameof(RequirementWorkItemTypeFullName)} cannot be null or empty");
            }

            return RequirementWorkItemTypeFullName;
        }
        else if (
            action.Definition.WorkItemType.EqualsCaseInsensitive("Task"))
        {
            return "Task";
        }
        else
        {
            throw new InvalidOperationException($"Unknown work item script action work item type: {action.Definition.WorkItemType}");
        }
    }
}