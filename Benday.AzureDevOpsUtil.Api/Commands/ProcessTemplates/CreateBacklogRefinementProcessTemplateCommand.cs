using Benday.AzureDevOpsUtil.Api.Messages;
using Benday.CommandsFramework;

using Benday.AzureDevOpsUtil.Api.Commands.ProjectAdministration;
namespace Benday.AzureDevOpsUtil.Api.Commands.ProcessTemplates;

[Command(
    Category = Constants.Category_ProcessTemplates,
    Name = Constants.CommandArgumentNameCreateBacklogRefinementProcessTemplate,
        Description = "Creates backlog refinement process template as described at https://www.benday.com/2022/09/29/streamlining-backlog-refinement-with-azure-devops/. Adds the states Needs Refinement, Ready for Sprint and To Do (in a sprint, not started). The Scrum version also replaces Committed with In Progress. If the process template already exists, adds whatever it is missing.")]
public class CreateBacklogRefinementProcessTemplateCommand : AzureDevOpsCommandBase
{
    public CreateBacklogRefinementProcessTemplateCommand(
        CommandExecutionInfo info, ITextOutputProvider outputProvider) : base(info, outputProvider)
    {
    }

    private ListProcessTemplatesResponse? ProcessTemplates { get; set; }

    public override ArgumentCollection GetArguments()
    {
        var arguments = new ArgumentCollection();

        AddCommonArguments(arguments);

        arguments
            .AddBoolean("agile")
            .AllowEmptyValue()
            .AsNotRequired()
            .WithDescription("Whether to create an agile backlog refinement process template instead of scrum.");

        return arguments;
    }

    protected override async Task OnExecute(CancellationToken cancellationToken)
    {
        var isAgile = Arguments.GetBooleanValue("agile");

        var listProcessTemplates = await ExecuteAzdoCommandAsync<ListProcessTemplatesCommand>();

        ProcessTemplates = listProcessTemplates.LastResult;

        if (ProcessTemplates == null || ProcessTemplates.Count == 0)
        {
            throw new KnownException("No process templates available on the server.");
        }
        else
        {
            var templateNameToCheck = isAgile ? Constants.ProcessTemplateName_AgileWithBacklogRefinement : Constants.ProcessTemplateName_ScrumWithBacklogRefinement;

            var match = ProcessTemplates.Values.Where(x =>
                string.Equals(x.Name,
                templateNameToCheck,
                StringComparison.CurrentCultureIgnoreCase)).FirstOrDefault();

            if (match != null)
            {
                // an older version of this tool created the process without the
                // "To Do" state (and, for Scrum, with "Committed" as the started
                // state), so running again brings it up to date
                WriteLine($"Process template {templateNameToCheck} already exists. Checking its states...");

                await UpdateExistingProcessTemplate(match.Id, isAgile);
            }
            else
            {
                await CreateProcessTemplate(isAgile);
            }
        }
    }

    private static string GetParentWorkItemRefName(bool isAgile)
    {
        return isAgile ? "Microsoft.VSTS.WorkItemTypes.UserStory" : "Microsoft.VSTS.WorkItemTypes.ProductBacklogItem";
    }

    private async Task UpdateExistingProcessTemplate(string processId, bool isAgile)
    {
        var workItemTypes = await CallEndpointViaGetAndGetResult<ProcessWorkItemTypeListResponse>(
            $"_apis/work/processes/{processId}/workitemtypes?api-version=7.0");

        var parentRefName = GetParentWorkItemRefName(isAgile);

        var inheritedWorkItem = workItemTypes?.Value.FirstOrDefault(x =>
            string.Equals(x.InheritsFromWorkItemRefName, parentRefName, StringComparison.OrdinalIgnoreCase));

        string workItemRefName;

        if (inheritedWorkItem != null)
        {
            workItemRefName = inheritedWorkItem.RefName;
        }
        else
        {
            // the process exists but its requirement type was never customized
            var created = await CreateInheritedWorkItemType(processId, isAgile);

            if (created == null)
            {
                throw new KnownException(
                    $"Error: call to create inherited work item type returned no results.");
            }

            workItemRefName = created.RefName;
        }

        var changeCount = await EnsureWorkItemStates(processId, workItemRefName, isAgile);

        if (changeCount == 0)
        {
            WriteLine("Already up to date. Nothing changed.");
        }
        else
        {
            WriteLine("Done.");
        }
    }

    /// <summary>
    /// Creates the states the backlog refinement workflow needs and hides the
    /// ones it replaces. Only makes the changes that are missing, so it is safe
    /// to run against a process that is already partly or fully set up.
    /// </summary>
    /// <returns>Number of changes made</returns>
    private async Task<int> EnsureWorkItemStates(string processId, string workItemRefName, bool isAgile)
    {
        var statesUrl = $"_apis/work/processes/{processId}/workitemtypes/{workItemRefName}/states";

        var response = await CallEndpointViaGetAndGetResult<ProcessWorkItemStateListResponse>(
            $"{statesUrl}?api-version=7.0");

        var existingStates = (response?.Value ?? new())
            .Select(x => new ExistingWorkItemState(x.Id, x.Name, x.StateCategory, x.Hidden == true))
            .ToList();

        var changeCount = 0;

        foreach (var state in BacklogRefinementStatePlan.GetStatesToCreate(isAgile, existingStates))
        {
            WriteLine($"Adding state '{state.Name}' ({state.StateCategory})...");

            await CreateNewWorkItemState(processId, workItemRefName, state);

            changeCount++;
        }

        foreach (var state in BacklogRefinementStatePlan.GetStatesToHide(isAgile, existingStates))
        {
            WriteLine($"Hiding state '{state.Name}'...");

            await SendPutForBodySingleAttempt(
                $"{statesUrl}/{state.Id}?api-version=7.0",
                "{\"hidden\": true}");

            changeCount++;
        }

        return changeCount;
    }

    private async Task<CreateInheritedWorkItemTypeResponse?> CreateInheritedWorkItemType(string inheritedProcessId, bool isAgile)
    {
        var workItemNameToUse = isAgile ? "User Story" : "Product Backlog Item";
        var workItemRefNameToUse = GetParentWorkItemRefName(isAgile);

        var requestUrlCreateNewWorkItemType = $"_apis/work/processes/{inheritedProcessId}/workitemtypes?api-version=7.0";

        var newWorkItemRequest = new CreateInheritedWorkItemTypeRequest()
        {
            Name = workItemNameToUse,
            InheritsFromWorkItemRefName = workItemRefNameToUse,
            Description = "Tracks an activity the user will be able to perform with the product."
        };

        var newInheritedWorkItem = await SendPostForBodyAndGetTypedResponseSingleAttempt<CreateInheritedWorkItemTypeResponse, CreateInheritedWorkItemTypeRequest>(
            requestUrlCreateNewWorkItemType, newWorkItemRequest);

        return newInheritedWorkItem;
    }

    private async Task CreateProcessTemplate(bool isAgile)
    {
        var parentProcessName = isAgile ? Constants.ProcessTemplateName_Agile : Constants.ProcessTemplateName_Scrum;

        var match = ProcessTemplates!.Values.Where(x =>
                string.Equals(x.Name,
                parentProcessName,
                StringComparison.CurrentCultureIgnoreCase)).FirstOrDefault();

        if (match == null)
        {
            throw new KnownException(
                    $"Error: Could not locate parent process templates {parentProcessName}.");
        }

        // create the work item process
        var newInheritedProcess = await CreateInheritedProcessTemplate(match, isAgile);

        if (newInheritedProcess == null)
        {
            throw new KnownException(
                    $"Error: call to create inherited process template returned no results.");
        }

        // create the inherited work item

        string newInheritedProcessId = newInheritedProcess.Id;

        var newInheritedWorkItem = await CreateInheritedWorkItemType(newInheritedProcessId, isAgile);

        if (newInheritedWorkItem == null)
        {
            throw new KnownException(
                    $"Error: call to create inherited work item type returned no results.");
        }

        // create the work item states
        string newInheritedWorkItemRefName = newInheritedWorkItem.RefName;

        await EnsureWorkItemStates(newInheritedProcessId, newInheritedWorkItemRefName, isAgile);

        WriteLine("Done.");
    }

    private async Task<CreateWorkItemStateResponse?> CreateNewWorkItemState(string newInheritedProcessId,
        string newInheritedWorkItemRefName, RequiredWorkItemState newState)
    {
        var requestUrlCreateNewWorkItemState = $"_apis/work/processes/{newInheritedProcessId}/workitemtypes/{newInheritedWorkItemRefName}/states?api-version=7.0";

        var newWorkItemStateRequest = new CreateWorkItemStateRequest()
        {
            Name = newState.Name,
            StateCategory = newState.StateCategory,
            Color = newState.Color
        };

        var newInheritedWorkItemState = await SendPostForBodyAndGetTypedResponseSingleAttempt<CreateWorkItemStateResponse, CreateWorkItemStateRequest>(
            requestUrlCreateNewWorkItemState, newWorkItemStateRequest);

        if (newInheritedWorkItemState == null)
        {
            throw new KnownException(
                    $"Error: call to create inherited work item state returned no results.");
        }

        return newInheritedWorkItemState;
    }

    private async Task<ProcessTemplateDetailInfo> CreateInheritedProcessTemplate(ProcessTemplateDetailInfo match, bool isAgile)
    {
        var templateNameToUse = isAgile ? Constants.ProcessTemplateName_AgileWithBacklogRefinement : Constants.ProcessTemplateName_ScrumWithBacklogRefinement;
        var referenceNameToUse = isAgile ? Constants.ProcessTemplateRefName_AgileWithBacklogRefinement : Constants.ProcessTemplateRefName_ScrumWithBacklogRefinement;

        var requestUrlCreateNewProcess = $"_apis/work/processes?api-version=7.1";

        var newProcessRequest = new CreateInheritedProcessRequest()
        {
            Name = templateNameToUse,
            ParentProcessTypeId = match.Id,
            ReferenceName = referenceNameToUse,
            Description = match.Description
        };

        WriteLine($"Creating new process template {templateNameToUse} that inherits from {match.Name}...");
        WriteLine($"   Reference name to use: {referenceNameToUse}");
        WriteLine(); 
        WriteLine(); 

        var newInheritedProcess = 
            await SendPostForBodyAndGetTypedResponseSingleAttempt<ProcessTemplateDetailInfo, CreateInheritedProcessRequest>(
                requestUrlCreateNewProcess, newProcessRequest);
        return newInheritedProcess;
    }
}