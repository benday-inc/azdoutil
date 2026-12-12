using System.Runtime.InteropServices;

using Benday.AzureDevOpsUtil.Api.Commands.ProcessTemplates;
using Benday.AzureDevOpsUtil.Api.Commands.ProjectAdministration;
using Benday.AzureDevOpsUtil.Api.Commands.WorkItems;
using Benday.AzureDevOpsUtil.Api.Excel;
using Benday.AzureDevOpsUtil.Api.Messages;
using Benday.CommandsFramework;
namespace Benday.AzureDevOpsUtil.Api.ScriptGenerator;

[Command(
    Category = Constants.Category_TestData,
    Name = Constants.CommandName_CreateWorkItemsFromDataGenerator,
        Description = "Create work items using random data generator. Simulates sprints of backlog refinement, planning and daily work, ending with the current sprint in progress.")]
public class CreateWorkItemsFromDataGeneratorScriptCommand : AzureDevOpsCommandBase
{
    public CreateWorkItemsFromDataGeneratorScriptCommand(
        CommandExecutionInfo info, ITextOutputProvider outputProvider) : base(info, outputProvider)
    {
    }

    public override ArgumentCollection GetArguments()
    {
        var arguments = new ArgumentCollection();

        AddCommonArguments(arguments);

        arguments.AddBoolean(Constants.CommandArg_SkipFutureDates)
            .AsNotRequired()
            .AllowEmptyValue()
            .WithDescription("Skip script steps that occur in the future. This is always on unless completedsprintsonly is set.");

        arguments.AddInt32(Constants.CommandArg_SprintCount)
            .WithDescription("Number of sprints to generate")
            .WithDefaultValue(4);

        arguments.AddString(Constants.CommandArg_TeamProjectName)
            .WithDescription("Name of the team project")
            .WithDefaultValue(GetTestTeamProjectName())
            .AsNotRequired();

        arguments.AddString(Constants.CommandArg_ProcessTemplateName)
            .WithAllowedValues(ProcessTemplateCreationInfo.SupportedProcessNames)
            .WithDescription("Process template name")
            .WithDefaultValue("Scrum");

        arguments.AddBoolean(Constants.CommandArg_CreateProjectIfNotExists)
            .AsNotRequired()
            .AllowEmptyValue()
            .WithDescription("Creates the team project if it doesn't exist");

        arguments.AddInt32(Constants.CommandArg_TeamCount)
            .AsNotRequired()
            .AllowEmptyValue()
            .WithDescription("Creates data for multiple teams. This option is only available when creating a new project. The teams get different area setups: Team 2 owns an area that is not named after it, and Team 3 has a child area with sub-areas included.");

        arguments.AddBoolean(Constants.CommandArg_AllPbisGoToDone)
            .AsNotRequired()
            .AllowEmptyValue()
            .WithDescription("All PBIs in a sprint makes it to done");

        arguments.AddBoolean(Constants.CommandArg_CompletedSprintsOnly)
            .AsNotRequired()
            .AllowEmptyValue()
            .WithDescription("Every sprint ends before this week, so nothing is left in progress. By default the last sprint is the current sprint.");

        arguments.AddBoolean(Constants.CommandArg_AddSessionTag)
            .AsNotRequired()
            .AllowEmptyValue()
            .WithDescription("Add a session tag to work items for debugging purposes");

        arguments.AddString(Constants.CommandArg_SaveScriptFileTo)
            .WithDescription("Save generated script file to disk in this directory. Note the filename will be auto-generated.")
            .AsNotRequired();

        arguments.AddBoolean(Constants.CommandArg_ScriptOnly)
          .AsNotRequired()
          .AllowEmptyValue()
          .WithDescription($"Creates the excel export script. Requires an arg value for '{Constants.CommandArg_SaveScriptFileTo}'");

        return arguments;
    }

    private static string GetTestTeamProjectName()
    {
        // get string based on DateTime.UtcNow 
        // that is "yyyy-mm-dd-hh-mm";
        
        var now = DateTime.UtcNow;
        
        var uniquifier = $"{now:yyyy-MM-dd-HH-mm}";
        
        return $"TestProject-{uniquifier}";
    }

    private bool _skipFutureDates = false;
    private DateTime _startDate;
    private bool _createProjectIfNotExists = false;
    private List<WorkItemScriptAction>? _actions;
    private string _teamProjectName = string.Empty;
    private string _processTemplateName = string.Empty;

    private bool _addSessionTag = false;

    private static DateTime FindStartDate(List<WorkItemScriptSprint> sprints, bool completedSprintsOnly)
    {
        return SprintCalendar.FindStartDate(DateTime.Now, sprints.Count, completedSprintsOnly);
    }
    private string? WriteScriptToDisk(WorkItemScriptGenerator generator)
    {
        if (Arguments.HasValue(Constants.CommandArg_SaveScriptFileTo) == true)
        {
            var toPath = Arguments.GetStringValue(Constants.CommandArg_SaveScriptFileTo);

            toPath = Path.Combine(toPath, $"workitem-script-{DateTime.Now.Ticks}.xlsx");

            // var toPath = Path.Combine(@"c:\temp\workitemscripttemp", $"workitem-script-{DateTime.Now.Ticks}.xlsx");

            new ExcelWorkItemScriptWriter().WriteToExcel(
                toPath,
                generator.Actions);

            return toPath;
        }
        else
        {
            return null;
        }
    }

    private readonly string _sessionId = DateTime.Now.Ticks.ToString()[^5..];

    protected override async Task OnExecute(CancellationToken cancellationToken)
    {
        var scriptOnly = Arguments.GetBooleanValue(Constants.CommandArg_ScriptOnly);

        if (scriptOnly == true && Arguments.HasValue(Constants.CommandArg_SaveScriptFileTo) == false)
        {
            throw new KnownException($"When running in script only mode, a value for '{Constants.CommandArg_SaveScriptFileTo}' is required.");
        }

        _processTemplateName = Arguments.GetStringValue(Constants.CommandArg_ProcessTemplateName);

        var processTemplateInfo = ProcessTemplateCreationInfo.ForProcess(_processTemplateName);

        var completedSprintsOnly = Arguments.GetBooleanValue(Constants.CommandArg_CompletedSprintsOnly);

        var sprints = new List<WorkItemScriptSprint>();

        for (int i = 0; i < Arguments.GetInt32Value(Constants.CommandArg_SprintCount); i++)
        {
            // Sized so the team usually finishes most of a sprint but not all
            // of it: up to 3 x 4 hours a day against 5 items of 3 tasks each.
            // Intake is a little above what triage approves, so the backlog
            // grows slowly instead of piling up in New.
            sprints.Add(new WorkItemScriptSprint()
            {
                AverageNumberOfTasksPerPbi = 3,
                NewPbiCount = 6,
                RefinedPbiCountMeeting1 = 6,
                RefinedPbiCountMeeting2 = 5,
                SprintNumber = i + 1,
                SprintPbiCount = 5,
                SprintPbisToDoneCount = 4,
                DailyHoursPerTeamMember = 4,
                TeamMemberCount = 3
            });
        }
        //var sprintStartDate = ((sprintNumber - 1) * 14);
        //var sprintEndDate = (sprintNumber * 14) - 1;

        var markAllPbisAsDone = Arguments.GetBooleanValue(
            Constants.CommandArg_AllPbisGoToDone);

        _addSessionTag = Arguments.GetBooleanValue(
            Constants.CommandArg_AddSessionTag);

        var generator = new WorkItemScriptGenerator(processTemplateInfo);

        generator.GenerateScript(sprints, markAllPbisAsDone);

        var outputPathAndFileName = WriteScriptToDisk(generator);

        if (scriptOnly == true)
        {
            WriteLine("Running in script-only mode. Skipping write to Azure DevOps.");
            WriteLine($"Script written to '{outputPathAndFileName}'");
        }
        else
        {
            _startDate = FindStartDate(sprints, completedSprintsOnly);

            // When the last sprint is the current one, the part of it that has
            // not happened yet must not be written: a work item cannot be
            // changed at a date in the future.
            _skipFutureDates =
                completedSprintsOnly == false ||
                Arguments.GetBooleanValue(Constants.CommandArg_SkipFutureDates);

            if (completedSprintsOnly == true)
            {
                WriteLine("Every sprint ends before this week.");
            }
            else
            {
                WriteLine("The last sprint is the current sprint. Steps dated after now are skipped.");
            }

            _teamProjectName = Arguments.GetStringValue(Constants.CommandArg_TeamProjectName);

            _createProjectIfNotExists = Arguments.GetBooleanValue(Constants.CommandArg_CreateProjectIfNotExists);

            WriteLine($"Team project name: '{_teamProjectName}'");
            WriteLine($"Create project if not exists: '{_createProjectIfNotExists}'");

            if (_createProjectIfNotExists == false && Arguments.HasValue(Constants.CommandArg_TeamCount) == true)
            {
                throw new KnownException($"When '{Constants.CommandArg_CreateProjectIfNotExists}' is false, '{Constants.CommandArg_TeamCount}' is not allowed.");
            }
            else if (_createProjectIfNotExists == false ||
                Arguments.HasValue(Constants.CommandArg_TeamCount) == false ||
                Arguments.GetInt32Value(Constants.CommandArg_TeamCount) < 2)
            {
                WriteLine("Populating data for a single team.");

                PopulateActions(generator);

                _createProjectIfNotExists = Arguments.GetBooleanValue(Constants.CommandArg_CreateProjectIfNotExists);

                await EnsureProjectExists();
                await PopulateIterations(sprints, _startDate);
                await SubscribeTeamsToSprints(_teamProjectName, new List<string?> { null });
                await RunScript(processTemplateInfo);

                if (outputPathAndFileName != null)
                {
                    WriteLine($"Script written to '{outputPathAndFileName}'");
                }

                WriteLine($"Done.");
            }
            else if (_createProjectIfNotExists == true && Arguments.HasValue(Constants.CommandArg_TeamCount) == true &&
                Arguments.GetInt32Value(Constants.CommandArg_TeamCount) >= 2)
            {
                WriteLine("Populating data for multiple teams.");

                await PopulateForMultipleSprints(
                    sprints, _startDate, outputPathAndFileName,
                    processTemplateInfo, markAllPbisAsDone);

            }
            else
            {
                throw new KnownException("Unsupported combination of arguments.");
            }

        }
    }
    private async Task PopulateForMultipleSprints(
        List<WorkItemScriptSprint> sprints, DateTime startDate, string? outputPathAndFileName,
        ProcessTemplateCreationInfo processTemplateInfo, bool markAllPbisAsDone)
    {
        var teamCount = Arguments.GetInt32Value(Constants.CommandArg_TeamCount);

        var projectInfo = await EnsureProjectExists();

        if (projectInfo == null)
        {
            throw new InvalidOperationException($"Failed to create project '{_teamProjectName}'.");
        }

        await PopulateIterations(sprints, startDate);

        var teamAreas = await ConfigureTeamAreas(projectInfo.Name, teamCount);

        var teamNames = new List<string?> { null };
        teamNames.AddRange(teamAreas.Select(x => x.TeamName));

        await SubscribeTeamsToSprints(projectInfo.Name, teamNames);

        for (var i = 0; i < teamCount; i++)
        {
            WriteLine($"Generating script for team {i + 1} of {teamCount}...");

            _workItemIdMaps.Clear();

            var generator = new WorkItemScriptGenerator(processTemplateInfo);

            generator.GenerateScript(sprints, markAllPbisAsDone);

            PopulateActions(generator, teamAreas[i]);

            await RunScript(processTemplateInfo);

            if (outputPathAndFileName != null)
            {
                WriteLine($"Script written to '{outputPathAndFileName}'");
            }

            WriteLine($"Generated script for team {i + 1} of {teamCount}...");
        }


        WriteLine($"Done.");
    }

    private void PopulateActions(WorkItemScriptGenerator generator)
    {
        _actions = generator.Actions;

        CleanUpRowDataShortcuts(_actions);
    }

    private void PopulateActions(WorkItemScriptGenerator generator, GeneratedTeamArea teamArea)
    {
        _actions = generator.Actions;

        CleanUpRowDataShortcuts(_actions);

        // tasks go in the same area as their parent
        var areaByWorkItemId = new Dictionary<string, string>();
        var requirementCount = 0;

        foreach (var action in _actions)
        {
            if (IsEqualCaseInsensitive(action.Definition.Operation, "Create") == false)
            {
                continue;
            }

            var parentRow = action.Rows.FirstOrDefault(x => x.Refname == WorkItemScriptRefnames.Parent);

            string areaPath;

            if (parentRow != null && areaByWorkItemId.TryGetValue(parentRow.FieldValue, out var parentArea))
            {
                areaPath = parentArea;
            }
            else
            {
                areaPath = teamArea.GetAreaPathForItem(requirementCount);
                requirementCount++;
            }

            areaByWorkItemId[action.Definition.WorkItemId] = areaPath;

            action.SetValue("System.AreaPath", areaPath);
        }

        WriteLine($"Assigned work items to area '{teamArea.AreaPath}'" +
            (teamArea.ChildAreaPath == null ? "." : $" and its child area '{teamArea.ChildAreaPath}'."));
    }

    /// <summary>
    /// Gives the generated teams area setups that differ, because real projects
    /// do: tools that assume a team's area is named after the team, or that
    /// ignore "include sub-areas", look fine against uniform test data.
    ///
    ///   Team 1  area named after the team (what team creation does)
    ///   Team 2  area that is NOT named after the team
    ///   Team 3  area named after the team, plus a child area, with
    ///           "include sub-areas" turned on; a third of its items go
    ///           in the child area
    ///   others  same as Team 1
    /// </summary>
    private async Task<List<GeneratedTeamArea>> ConfigureTeamAreas(string projectName, int teamCount)
    {
        var plan = GeneratedTeamArea.CreatePlan(projectName, teamCount);

        foreach (var teamArea in plan)
        {
            if (teamArea.IsDefaultSetup == true)
            {
                continue;
            }

            if (teamArea.AreaNeedsCreating == true)
            {
                await CreateArea(projectName, parentAreaName: null, teamArea.AreaName);
            }

            if (teamArea.ChildAreaName != null)
            {
                await CreateArea(projectName, teamArea.AreaName, teamArea.ChildAreaName);
            }

            var body = new SetTeamFieldValuesRequest
            {
                DefaultValue = teamArea.AreaPath,
                Values = new()
                {
                    new TeamFieldValue
                    {
                        Value = teamArea.AreaPath,
                        IncludeChildren = teamArea.IncludeChildren
                    }
                }
            };

            var url = $"{Uri.EscapeDataString(projectName)}/{Uri.EscapeDataString(teamArea.TeamName)}/_apis/work/teamsettings/teamfieldvalues?api-version=6.0";

            using var client = GetHttpClientInstanceForAzureDevOps();

            var request = new HttpRequestMessage(HttpMethod.Patch, url)
            {
                Content = new StringContent(
                    System.Text.Json.JsonSerializer.Serialize(body),
                    System.Text.Encoding.UTF8, "application/json")
            };

            var response = await client.SendAsync(request);

            if (response.IsSuccessStatusCode == false)
            {
                var content = await response.Content.ReadAsStringAsync();

                throw new KnownException(
                    $"Could not set the area for team '{teamArea.TeamName}'. {response.StatusCode} - {content}");
            }

            WriteLine($"Team '{teamArea.TeamName}' uses area '{teamArea.AreaPath}'" +
                (teamArea.IncludeChildren ? " including sub-areas." : "."));
        }

        return plan;
    }

    /// <summary>
    /// Adds every sprint to each team's sprint list. A new project's default
    /// team only has the six sprints the process template ships with, and a
    /// newly created team has none; without this the teams have no current
    /// sprint and no sprint backlogs, however many sprints the script covers.
    /// </summary>
    /// <param name="teamNames">Teams to update; null means the project's default team</param>
    private async Task SubscribeTeamsToSprints(string projectName, List<string?> teamNames)
    {
        var project = Uri.EscapeDataString(projectName);

        var iterations = await CallEndpointViaGetAndGetResult<ClassificationNodeTreeResponse>(
            $"{project}/_apis/wit/classificationnodes/iterations?$depth=1&api-version=6.0");

        var sprints = (iterations?.Children ?? new())
            .Where(x => x.Name.StartsWith("Sprint ", StringComparison.OrdinalIgnoreCase))
            .ToList();

        using var client = GetHttpClientInstanceForAzureDevOps();

        foreach (var teamName in teamNames)
        {
            var team = teamName == null ? string.Empty : $"/{Uri.EscapeDataString(teamName)}";

            foreach (var sprint in sprints)
            {
                var response = await client.PostAsync(
                    $"{project}{team}/_apis/work/teamsettings/iterations?api-version=6.0",
                    new StringContent(
                        System.Text.Json.JsonSerializer.Serialize(new SubscribeTeamToIterationRequest { Id = sprint.Identifier }),
                        System.Text.Encoding.UTF8, "application/json"));

                if (response.IsSuccessStatusCode == false)
                {
                    var content = await response.Content.ReadAsStringAsync();

                    throw new KnownException(
                        $"Could not add '{sprint.Name}' to team '{teamName ?? "(default team)"}'. {response.StatusCode} - {content}");
                }
            }

            WriteLine($"Team '{teamName ?? "(default team)"}' has {sprints.Count} sprints.");
        }
    }

    private async Task CreateArea(string projectName, string? parentAreaName, string areaName)
    {
        var parentSegment = string.IsNullOrEmpty(parentAreaName)
            ? string.Empty
            : $"/{Uri.EscapeDataString(parentAreaName)}";

        var url = $"{Uri.EscapeDataString(projectName)}/_apis/wit/classificationnodes/areas{parentSegment}?api-version=6.0";

        await SendPostForBodyAndGetTypedResponseSingleAttempt<CreateClassificationNodeResponse, CreateClassificationNodeRequest>(
            url, new CreateClassificationNodeRequest { Name = areaName });

        WriteLine($"Created area '{(parentAreaName == null ? areaName : $"{parentAreaName}\\{areaName}")}'.");
    }

    private static void CleanUpRowDataShortcuts(List<WorkItemScriptAction> rows)
    {
        foreach (var row in rows)
        {
            if (string.Equals("PBI", row.Definition.WorkItemType,
                StringComparison.InvariantCultureIgnoreCase) == true)
            {
                row.Definition.WorkItemType = "Product Backlog Item";
            }
        }
    }

    private async Task RunScript(ProcessTemplateCreationInfo info)
    {
        if (_actions is null)
        {
            return;
        }

        var skippedFutureActionCount = 0;

        foreach (var action in _actions)
        {
            if (_skipFutureDates == true && action.GetActionDate(_startDate) > DateTime.Now)
            {
                skippedFutureActionCount++;
                continue;
            }

            if (action.Skip == true)
            {
                WriteLine($"Skipping action {action.ActionId} for excel row {action.Definition.ExcelRowId}");
                continue;
            }

            try
            {
                if (IsEqualCaseInsensitive(action.Definition.Operation, "Create") == true)
                {
                    await CreatePbi(action, info);
                }
                else if (IsEqualCaseInsensitive(action.Definition.Operation, "Update") == true)
                {
                    await UpdatePbi(action, info);
                }
            }
            catch (Exception)
            {
                WriteLine($"Problem while running action {action.ActionId} for excel row {action.Definition.ExcelRowId}");
                throw;
            }
        }

        if (skippedFutureActionCount > 0)
        {
            WriteLine($"Skipped {skippedFutureActionCount} steps dated after now.");
        }
    }

    private static bool IsEqualCaseInsensitive(string value1, string value2)
    {
        return string.Equals(value1, value2, StringComparison.CurrentCultureIgnoreCase);
    }

    private async Task CreatePbi(WorkItemScriptAction action, ProcessTemplateCreationInfo info)
    {
        await CreateWorkItem(action, true, info);
    }

    private async Task UpdatePbi(WorkItemScriptAction action, ProcessTemplateCreationInfo info)
    {
        await ModifyWorkItem(action, true);
    }

    private async Task CreateWorkItem(WorkItemScriptAction action, bool bypassRules, ProcessTemplateCreationInfo info)
    {
        // WriteLine($"Action #{action.ActionId} - Create PBI - {action.Definition.Description} - {action.Rows.Count} steps");

        var workItemTypeName = info.GetWorkItemTypeForAction(action);
        var workItemTypeNameHtmlEncoded = workItemTypeName.Replace(" ", "%20");

        var actionDate = action.GetActionDate(_startDate);

        string requestUrl;

        if (bypassRules == true)
        {
            requestUrl = $"{_teamProjectName}/_apis/wit/workitems/${workItemTypeNameHtmlEncoded}?api-version=6.0&bypassRules=true&supressNotifications=true";
        }
        else
        {
            requestUrl = $"{_teamProjectName}/_apis/wit/workitems/${workItemTypeNameHtmlEncoded}?api-version=6.0";
        }

        WorkItemFieldOperationValueCollection body = new();

        PopulateBody(action, actionDate, body);

        body.AddValue("System.CreatedDate", actionDate.ToString());

        if (_addSessionTag == true)
        {
            body.AddValue("System.Tags", $"Session {_sessionId}");
        }

        var savedWorkItemInfo =
            await SendPatchForBodyAndGetTypedResponse<ModifyWorkItemResponse>(
                requestUrl, body);

        WriteLine($"Create PBI - {action.Definition.Description} -- {action.Definition.WorkItemType} for action id {action.ActionId} as work item id '{savedWorkItemInfo.Id}'...");

        AddActionWorkItemIdMap(action, savedWorkItemInfo);
    }

    private string GetFullRefname(WorkItemScriptRow row)
    {
        return WorkItemScriptRefnames.GetFullRefname(row.Refname, _processTemplateName);
    }

    private void PopulateBody(WorkItemScriptAction action, DateTime actionDate, WorkItemFieldOperationValueCollection body)
    {
        body.AddValue("System.ChangedDate", actionDate.ToString());

        foreach (var row in action.Rows)
        {
            if (row.Refname != "PARENT")
            {
                if (row.Refname == "IterationPath")
                {
                    body.AddValue(GetFullRefname(row), $"{_teamProjectName}\\{row.FieldValue}");
                }
                else if (StringUtility.IsEqualsCaseInsensitive("State", row.Refname) ||
                    StringUtility.IsEqualsCaseInsensitive("Status", row.Refname)
                    )
                {
                    if (row.FieldValue == "Active" && action.Definition.WorkItemType == "Product Backlog Item")
                    {
                        body.AddValue(GetFullRefname(row), $"Committed");
                    }
                    else if (row.FieldValue == "Active" && action.Definition.WorkItemType == "Task")
                    {
                        body.AddValue(GetFullRefname(row), $"In Progress");
                    }
                    else if (row.FieldValue == "Done")
                    {
                        body.AddValue(GetFullRefname(row), row.FieldValue);
                    }
                    else
                    {
                        body.AddValue(GetFullRefname(row), row.FieldValue);
                    }

                    // rules are bypassed, so the closed date is not set for us
                    if (row.FieldValue == "Done" || row.FieldValue == "Closed")
                    {
                        body.AddValue(
                            "Microsoft.VSTS.Common.ClosedDate",
                            actionDate.ToString());
                    }
                }
                else
                {
                    body.AddValue(GetFullRefname(row), row.FieldValue);
                }
            }
            else if (row.Refname == "PARENT")
            {
                var rel = new WorkItemRelation
                {
                    RelationType = "System.LinkTypes.Hierarchy-Reverse"
                };

                rel.Attributes.Name = "Parent";
                rel.RelationUrl = GetActionWorkItemMapUrl(row.FieldValue);

                if (Arguments.HasValue(Constants.CommandArg_Comment) == true)
                {
                    rel.Attributes.Comment = Arguments.GetStringValue(Constants.CommandArg_Comment);
                }

                body.AddValue(
                    new WorkItemFieldOperationValue()
                    {
                        Operation = "add",
                        Path = "/relations/-",
                        Value = rel
                    });
            }
        }
    }

    private readonly Dictionary<string, ModifyWorkItemResponse> _workItemIdMaps = new();

    private void AddActionWorkItemIdMap(WorkItemScriptAction action, ModifyWorkItemResponse savedWorkItemInfo)
    {
        _workItemIdMaps.Add(action.Definition.WorkItemId, savedWorkItemInfo);
    }

    private int GetActionWorkItemIdMap(WorkItemScriptAction action)
    {
        return _workItemIdMaps[action.Definition.WorkItemId].Id;
    }

    private string GetActionWorkItemMapUrl(string key)
    {
        return _workItemIdMaps[key].Url;
    }


    private async Task ModifyWorkItem(WorkItemScriptAction action, bool bypassRules)
    {
        // WriteLine($"Action #{action.ActionId} - Update PBI - {action.Definition.Description} - {action.Rows.Count} steps");

        // convert placeholder work item id from excel to 
        // the real work item that was previously created
        var realWorkItemId = GetActionWorkItemIdMap(action);

        var actionDate = action.GetActionDate(_startDate);

        string requestUrl;

        if (bypassRules == true)
        {
            requestUrl =
                $"{_teamProjectName}/_apis/wit/workitems/{realWorkItemId}?api-version=6.0&bypassRules=true&supressNotifications=true";
        }
        else
        {
            requestUrl = $"{_teamProjectName}/_apis/wit/workitems/{realWorkItemId}?api-version=6.0";
        }

        WorkItemFieldOperationValueCollection body = new();

        PopulateBody(action, actionDate, body);

        var savedWorkItemInfo =
            await SendPatchForBodyAndGetTypedResponse<ModifyWorkItemResponse>(
                requestUrl, body);

        WriteLine($"Update PBI - {action.Definition.Description} -- {action.Definition.WorkItemType} for action id {action.ActionId} as work item id '{savedWorkItemInfo.Id}'...");
    }


    private GetTeamProjectCommand CreateGetTeamProjectCommandInstance()
    {
        return CreateCommand<GetTeamProjectCommand>(args => args
            .Set(Constants.ArgumentNameConfigurationName, GetConfigurationName())
            .Set(Constants.ArgumentNameTeamProjectName,
                Arguments.GetStringValue(Constants.CommandArg_TeamProjectName)));
    }

    private CreateTeamProjectCommand CreateCreateTeamProjectCommandInstance()
    {
        // the process template name is read off this command's own arguments rather than
        // being copied out of the raw command line, so the default value applies when it
        // was not typed -- copying the command line sent an empty name to createproject
        return CreateCommand<CreateTeamProjectCommand>(args => args
            .Set(Constants.ArgumentNameConfigurationName, GetConfigurationName())
            .Set(Constants.ArgumentNameTeamProjectName,
                Arguments.GetStringValue(Constants.CommandArg_TeamProjectName))
            .Set(Constants.CommandArg_ProcessTemplateName,
                Arguments.GetStringValue(Constants.CommandArg_ProcessTemplateName)));
    }

    private async Task PopulateIterations(
        List<WorkItemScriptSprint> sprints, DateTime startDate)
    {
        foreach (var item in sprints)
        {
            var sprintStartDate = startDate.AddDays(
                ((item.SprintNumber - 1) * 14)
                );

            var sprintEndDate = startDate.AddDays((item.SprintNumber * 14) - 1);

            item.StartDate = sprintStartDate;
            item.EndDate = sprintEndDate;

            WriteLine($"Setting sprint {item.SprintNumber} dates from {item.StartDate.ToShortDateString()} to {item.EndDate.ToShortDateString()}");

            // the dates go over as short date strings rather than through the DateTime
            // overload: setiteration wants the local calendar date, and the round trip
            // format the typed overload writes gets adjusted to UTC on the way back in
            await ExecuteCommandAsync<SetIterationCommand>(args => args
                .Set(Constants.ArgumentNameConfigurationName, GetConfigurationName())
                .Set(Constants.CommandArg_TeamProjectName,
                    Arguments.GetStringValue(Constants.CommandArg_TeamProjectName))
                .Set(Constants.CommandArg_IterationName, $"Sprint {item.SprintNumber}")
                .Set(Constants.CommandArg_StartDate, item.StartDate.ToShortDateString())
                .Set(Constants.CommandArg_EndDate, item.EndDate.ToShortDateString()));
        }
    }

    private async Task<TeamProjectInfo?> EnsureProjectExists()
    {
        WriteLine($"Team project: {_teamProjectName}");

        bool createdNewProject = false;

        var getExistingProjectCommand = CreateGetTeamProjectCommandInstance();

        await getExistingProjectCommand.ExecuteAsync();

        if (_createProjectIfNotExists == false &&
            getExistingProjectCommand.LastResult == null)
        {
            throw new InvalidOperationException(
                $"Project name '{Arguments.GetStringValue(Constants.CommandArg_TeamProjectName)}' does not exist.");
        }
        else if (_createProjectIfNotExists == true &&
            getExistingProjectCommand.LastResult == null)
        {
            createdNewProject = true;

            var createProjectCommand = CreateCreateTeamProjectCommandInstance();

            await createProjectCommand.ExecuteAsync();

            WriteLine($"Queued project create.  Waiting for 5 seconds...");
            await Task.Delay(5000);

            await getExistingProjectCommand.ExecuteAsync();

            if (getExistingProjectCommand.LastResult == null ||
                getExistingProjectCommand.LastResult.State != "wellFormed")
            {
                WriteLine($"Project still not ready.  Waiting for 5 seconds...");
                await Task.Delay(5000);

                await getExistingProjectCommand.ExecuteAsync();

                if (getExistingProjectCommand.LastResult == null ||
                    getExistingProjectCommand.LastResult.State != "wellFormed")
                {
                    WriteLine($"Project still not ready.  Waiting for 5 seconds...");
                    await Task.Delay(5000);

                    await getExistingProjectCommand.ExecuteAsync();

                    if (getExistingProjectCommand.LastResult == null ||
                        getExistingProjectCommand.LastResult.State != "wellFormed")
                    {
                        throw new InvalidOperationException("Still waiting for project.  Giving up.");
                    }
                }
            }
        }

        if (createdNewProject == true)
        {
            // wait before proceeding to let azdo catch up
            WriteLine($"Project ready.  Calling backlog board to initialize...");

            using var client = GetHttpClientInstanceForAzureDevOps();

            await client.GetStringAsync($"{_teamProjectName}/_boards/board/t/{_teamProjectName}%20Team");

            WriteLine($"Project ready.  Called backlog board to initialize...");

            await CreateTeams(getExistingProjectCommand.LastResult!);
        }

        return getExistingProjectCommand.LastResult;
    }

    private async Task CreateTeams(TeamProjectInfo lastResult)
    {
        if (Arguments.HasValue(Constants.CommandArg_TeamCount) == false)
        {
            return;
        }
        else
        {
            var teamCount = Arguments.GetInt32Value(Constants.CommandArg_TeamCount);
            if (teamCount < 2)
            {
                WriteLine($"Team count is less than 2.  Skipping team creation.");

                return;
            }
            else
            {
                WriteLine($"Creating {teamCount} teams...");

                for (int i = 0; i < teamCount; i++)
                {
                    await CreateTeam(lastResult.Name, $"Team {i + 1}");
                }
            }
        }
    }

    private async Task<TeamInfo> CreateTeam(string teamProjectName, string teamName)
    {
        var command = await ExecuteCommandAsync<CreateTeamCommand>(args => args
            .Set(Constants.ArgumentNameConfigurationName, GetConfigurationName())
            .Set(Constants.ArgumentNameTeamProjectName, teamProjectName)
            .Set(Constants.ArgumentNameTeamName, teamName));

        if (command.LastResult == null)
        {
            throw new KnownException($"Could not team '{teamName}' in team project.");
        }
        else
        {
            WriteLine($"Created team '{teamName}' in team project.");
        }

        return command.LastResult;
    }
}
