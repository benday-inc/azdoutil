using Benday.AzureDevOpsUtil.Api.Commands.ProcessTemplates;

namespace Benday.AzureDevOpsUtil.Api.ScriptGenerator;

/// <summary>
/// The sprint simulation. Each sprint is 14 days and day 0 is a Monday:
///
///   day 0      sprint planning: unfinished items carry over, then the top of
///              the "ready" list is pulled in until the sprint is full
///   day 1      triage: the product owner approves new items from the top of
///              the backlog and occasionally rejects one
///   day 2      refinement meeting 1: approved items go into refinement
///   day 9      refinement meeting 2: refined items become ready for a sprint
///   days 1-4   daily work; an item is started on the day someone first works
///   and 7-11   on it, and is done when its tasks are burned down
///   day 11     last working day: whatever is unfinished stays in progress
///              and carries over into the next sprint
///
/// Refinement always works from the top of the backlog down, and each step
/// only tops up the next stage, so the backlog ends up graded: ready items at
/// the top, then items in refinement, then approved, then new.
/// </summary>
public partial class WorkItemScriptGenerator
{
    private const string ACTION_CREATE = "Create";
    private const string FIELD_NAME_ITERATION = "IterationPath";

    public const int SprintDayPlanning = 0;
    public const int SprintDayTriage = 1;
    public const int SprintDayRefinementMeeting1 = 2;
    public const int SprintDayRefinementMeeting2 = 9;
    public const int SprintDayLastWorkDay = 11;

    /// <summary>
    /// Days of the sprint the team works on items. Day 0 is planning; days 5,
    /// 6, 12 and 13 are weekends.
    /// </summary>
    public static readonly IReadOnlyList<int> SprintWorkDays = new[] { 1, 2, 3, 4, 7, 8, 9, 10, 11 };

    private static readonly int[] DaysNewItemsArrive = { 0, 1, 2, 3, 4, 7, 8, 9, 10 };

    /// <summary>
    /// Hour of the day an item's first action of the day is stamped with.
    /// </summary>
    public const int WorkdayStartHour = 9;

    /// <summary>
    /// How many items exist before the first sprint. They are created two
    /// weeks ahead of sprint 1 and partly refined, so sprint 1 has something
    /// to plan with.
    /// </summary>
    public int InitialBacklogCount { get; set; } = 30;

    /// <summary>
    /// The most items the team spreads a day's work across.
    /// </summary>
    public int MaxItemsWorkedPerDay { get; set; } = 3;

    /// <summary>
    /// Chance, per sprint, that triage rejects one item from the backlog.
    /// </summary>
    public int TriageRemovalChancePercent { get; set; } = 50;

    /// <summary>
    /// Chance, per refinement meeting 2, that one item is rejected instead of
    /// being made ready.
    /// </summary>
    public int RefinementRemovalChancePercent { get; set; } = 15;

    /// <summary>
    /// Chance, per sprint, that everything left in the sprint is finished on
    /// the last working day.
    /// </summary>
    public int EverythingDoneChancePercent { get; set; } = 20;

    private readonly Func<int, int, int> _randomInRange;

    public Dictionary<string, WorkItemScriptWorkItem> ProductBacklogItems { get; set; } = new();
    public Dictionary<string, WorkItemScriptWorkItem> SprintTasks { get; set; } = new();

    /// <summary>New items nobody has looked at yet.</summary>
    public List<WorkItemScriptWorkItem> ProductBacklogItemsThatNeedRefinementRound1 { get; set; } = new();

    /// <summary>Items the product owner approved that are not in refinement yet.
    /// Only used when the process has an Approved state of its own.</summary>
    public List<WorkItemScriptWorkItem> ProductBacklogItemsApproved { get; set; } = new();

    /// <summary>Items in refinement.</summary>
    public List<WorkItemScriptWorkItem> ProductBacklogItemsThatNeedRefinementRound2 { get; set; } = new();

    public List<WorkItemScriptWorkItem> ProductBacklogItemsReadyForSprint { get; set; } = new();

    /// <summary>Items in the sprint that are not done, started or not.</summary>
    public List<WorkItemScriptWorkItem> ProductBacklogItemsInSprint { get; set; } = new();

    public List<WorkItemScriptWorkItem> ProductBacklogItemsDone { get; set; } = new();
    public List<WorkItemScriptWorkItem> ProductBacklogItemsRemoved { get; set; } = new();
    public List<WorkItemScriptAction> Actions { get; set; } = new();

    public ProcessTemplateCreationInfo ProcessTemplateInfo { get; }

    private string Abbreviation => ProcessTemplateInfo.RequirementWorkItemTypeAbbreviationName;

    private bool HasApprovedState =>
        string.IsNullOrWhiteSpace(ProcessTemplateInfo.ApprovedStateName) == false;

    private bool HasRemovedState =>
        string.IsNullOrWhiteSpace(ProcessTemplateInfo.RemovedStateName) == false;

    private static int DefaultRandomInRange(int min, int maxInclusive)
    {
        // RandomNumGen's upper bound is exclusive and it only does non-negative numbers
        return new RandomNumGen().GetNumberInRange(min, maxInclusive + 1);
    }

    private int Next(int min, int maxInclusive)
    {
        if (maxInclusive <= min)
        {
            return min;
        }

        return _randomInRange(min, maxInclusive);
    }

    private T Pick<T>(IReadOnlyList<T> items)
    {
        return items[Next(0, items.Count - 1)];
    }

    private bool Chance(int percent)
    {
        return percent > 0 && Next(1, 100) <= percent;
    }

    private static int GetSprintStartDay(WorkItemScriptSprint sprint)
    {
        return (sprint.SprintNumber - 1) * SPRINT_DURATION;
    }

    private int GetNextActionNumber()
    {
        return ((++_createdActionNumber) * 100);
    }

    private static void Move(WorkItemScriptWorkItem moveThis,
        List<WorkItemScriptWorkItem> fromList,
        List<WorkItemScriptWorkItem> toList)
    {
        fromList.Remove(moveThis);
        toList.Add(moveThis);
    }

    /// <summary>
    /// True when the item has had no action yet on that day or later. Meetings
    /// use this so they never pick an item that does not exist yet on the day
    /// of the meeting, or that something else already changed that day.
    /// </summary>
    private static bool CanActOn(WorkItemScriptWorkItem item, int actionDay)
    {
        return item.LastActionDay < actionDay;
    }

    private static List<WorkItemScriptWorkItem> TakeFromTop(
        List<WorkItemScriptWorkItem> items, int count, int actionDay)
    {
        if (count <= 0)
        {
            return new();
        }

        return items
            .Where(x => CanActOn(x, actionDay))
            .OrderBy(x => x.BacklogPriority)
            .Take(count)
            .ToList();
    }

    /// <summary>
    /// Adds an action for a work item and stamps it with a time that is later
    /// than the item's previous action. Every action goes through here.
    /// </summary>
    private WorkItemScriptAction AddAction(
        WorkItemScriptWorkItem item, string operation, string description,
        int actionDay, string refname, string fieldValue)
    {
        if (actionDay < item.LastActionDay)
        {
            throw new InvalidOperationException(
                $"Action '{description}' for '{item.Id}' on day {actionDay} would come before its previous action on day {item.LastActionDay}.");
        }

        var actionHour = actionDay == item.LastActionDay
            ? item.LastActionHour + 1
            : WorkdayStartHour;

        item.LastActionDay = actionDay;
        item.LastActionHour = actionHour;

        var action = new WorkItemScriptAction
        {
            ActionId = GetNextActionNumber().ToString()
        };

        action.Definition.Operation = operation;
        action.Definition.Description = description;
        action.Definition.WorkItemId = item.Id;
        action.Definition.WorkItemType = item.WorkItemType;
        action.Definition.ActionDay = actionDay;
        action.Definition.ActionHour = actionHour;
        action.Definition.Refname = refname;
        action.Definition.FieldValue = fieldValue;

        Actions.Add(action);

        return action;
    }

    private WorkItemScriptAction AddStateAction(
        WorkItemScriptWorkItem item, string description, int actionDay, string state)
    {
        item.State = state;

        return AddAction(item, ACTION_UPDATE, description, actionDay, FIELD_NAME_STATE, state);
    }

    /// <summary>
    /// Scripts every sprint, after first creating a starting backlog two weeks
    /// ahead of the first one.
    /// </summary>
    public void GenerateScript(List<WorkItemScriptSprint> sprints,
        bool markAllSprintPbisAsDone = false)
    {
        AddBasicStartingInfo(sprints[0]);

        foreach (var item in sprints)
        {
            GenerateScript(item, markAllSprintPbisAsDone);
        }
    }

    /// <summary>
    /// Scripts one sprint.
    /// </summary>
    public void GenerateScript(WorkItemScriptSprint sprint,
        bool markAllSprintPbisAsDone = false)
    {
        if (sprint == null)
        {
            throw new ArgumentNullException(nameof(sprint), $"{nameof(sprint)} is null.");
        }

        var sprintStartDay = GetSprintStartDay(sprint);

        for (int i = 0; i < sprint.NewPbiCount; i++)
        {
            CreateBacklogItem(sprintStartDay + Pick(DaysNewItemsArrive));
        }

        ScriptSprintPlanning(sprint);

        for (int sprintDay = 1; sprintDay <= SprintDayLastWorkDay; sprintDay++)
        {
            var actionDay = sprintStartDay + sprintDay;

            if (sprintDay == SprintDayTriage)
            {
                ScriptTriage(sprint, actionDay, allowRemoval: true);
            }

            if (sprintDay == SprintDayRefinementMeeting1)
            {
                ScriptRefinementMeeting1(sprint, actionDay);
            }

            if (sprintDay == SprintDayRefinementMeeting2)
            {
                ScriptRefinementMeeting2(sprint, actionDay, allowRemoval: true);
            }

            if (SprintWorkDays.Contains(sprintDay) == true)
            {
                ScriptDailyScrum(sprint, actionDay);
            }
        }

        ScriptSprintEnd(sprint, markAllSprintPbisAsDone);
    }

    /// <summary>
    /// Creates the starting backlog two weeks before sprint 1 and runs triage
    /// and refinement over it twice, so the first sprint planning has ready
    /// items to choose from and the backlog already has items at every stage.
    /// </summary>
    private void AddBasicStartingInfo(WorkItemScriptSprint sprint)
    {
        var startDay = GetSprintStartDay(sprint) - SPRINT_DURATION;

        for (int i = 0; i < InitialBacklogCount; i++)
        {
            CreateBacklogItem(startDay);
        }

        // week 1 of the two weeks before sprint 1
        ScriptTriage(sprint, startDay + 1, allowRemoval: false);
        ScriptRefinementMeeting1(sprint, startDay + 2);
        ScriptRefinementMeeting2(sprint, startDay + 3, allowRemoval: false);

        // week 2
        ScriptTriage(sprint, startDay + 7, allowRemoval: false);
        ScriptRefinementMeeting1(sprint, startDay + 8);
        ScriptRefinementMeeting2(sprint, startDay + 9, allowRemoval: false);
    }

    private WorkItemScriptWorkItem CreateBacklogItem(int actionDay)
    {
        _createdWorkItemNumber += 100;

        var item = new WorkItemScriptWorkItem
        {
            Id = $"{Abbreviation}-{_createdWorkItemNumber}",
            Title = GetRandomTitle(),
            WorkItemType = ProcessTemplateInfo.RequirementWorkItemTypeFullName,
            State = "New",
            Iteration = string.Empty
        };

        // Backlog order starts out as creation order, nudged up or down by as
        // much as ten places: new requests do not all land at the bottom.
        item.BacklogPriority = 10000 + (_pbiCreationSequence * 10) + ((Next(0, 20) - 10) * 10);
        _pbiCreationSequence++;

        ProductBacklogItems.Add(item.Id, item);
        ProductBacklogItemsThatNeedRefinementRound1.Add(item);

        var action = AddAction(item, ACTION_CREATE, $"Create {Abbreviation}", actionDay, "Title", item.Title);

        item.Description = $"Created by action id '{action.ActionId}'; Work item script id '{item.Id}'";

        action.SetValue("System.Description", item.Description);
        action.SetValue("BacklogPriority", item.BacklogPriority.ToString());

        return item;
    }

    /// <summary>
    /// The product owner goes through the top of the new items and approves
    /// enough of them to keep refinement supplied. Now and then one item is
    /// rejected. A process without an Approved state of its own skips the
    /// approving, because there new items go straight into refinement.
    /// </summary>
    private void ScriptTriage(WorkItemScriptSprint sprint, int actionDay, bool allowRemoval)
    {
        if (allowRemoval == true && HasRemovedState == true && Chance(TriageRemovalChancePercent) == true)
        {
            var candidates = ProductBacklogItemsThatNeedRefinementRound1
                .Concat(ProductBacklogItemsApproved)
                .Where(x => CanActOn(x, actionDay))
                .ToList();

            if (candidates.Count > 0)
            {
                var rejected = Pick(candidates);

                RemoveFromBacklog(rejected, actionDay, "rejected by the product owner");
            }
        }

        if (HasApprovedState == false)
        {
            return;
        }

        var approvedTarget = sprint.RefinedPbiCountMeeting1 * 2;

        var numberToApprove = Math.Min(
            sprint.RefinedPbiCountMeeting1 + 2,
            approvedTarget - ProductBacklogItemsApproved.Count);

        foreach (var item in TakeFromTop(ProductBacklogItemsThatNeedRefinementRound1, numberToApprove, actionDay))
        {
            Move(item, ProductBacklogItemsThatNeedRefinementRound1, ProductBacklogItemsApproved);

            AddStateAction(item, $"{Abbreviation} approved by the product owner",
                actionDay, ProcessTemplateInfo.ApprovedStateName);
        }
    }

    private void RemoveFromBacklog(WorkItemScriptWorkItem item, int actionDay, string reason)
    {
        ProductBacklogItemsThatNeedRefinementRound1.Remove(item);
        ProductBacklogItemsApproved.Remove(item);
        ProductBacklogItemsThatNeedRefinementRound2.Remove(item);
        ProductBacklogItemsReadyForSprint.Remove(item);

        ProductBacklogItemsRemoved.Add(item);

        AddStateAction(item, $"{Abbreviation} removed: {reason}",
            actionDay, ProcessTemplateInfo.RemovedStateName);
    }

    /// <summary>
    /// Takes items from the top of the backlog into refinement, enough to keep
    /// about two meetings' worth in refinement.
    /// </summary>
    private void ScriptRefinementMeeting1(WorkItemScriptSprint sprint, int actionDay)
    {
        var source = HasApprovedState
            ? ProductBacklogItemsApproved
            : ProductBacklogItemsThatNeedRefinementRound1;

        var inRefinementTarget = sprint.RefinedPbiCountMeeting2 * 2;

        var numberOfItemsToRefine = Math.Min(
            sprint.RefinedPbiCountMeeting1,
            inRefinementTarget - ProductBacklogItemsThatNeedRefinementRound2.Count);

        foreach (var item in TakeFromTop(source, numberOfItemsToRefine, actionDay))
        {
            Move(item, source, ProductBacklogItemsThatNeedRefinementRound2);

            AddStateAction(item, $"Set {Abbreviation} status to {ProcessTemplateInfo.RefinementStateName}",
                actionDay, ProcessTemplateInfo.RefinementStateName);
        }
    }

    /// <summary>
    /// Finishes refining items from the top of the backlog and estimates them,
    /// enough to keep about two sprints' worth ready. Now and then refinement
    /// shows an item is not worth doing and it is removed instead.
    /// </summary>
    private void ScriptRefinementMeeting2(WorkItemScriptSprint sprint, int actionDay, bool allowRemoval)
    {
        var readyTarget = sprint.SprintPbiCount * 2;

        var numberOfItemsToRefine = Math.Min(
            sprint.RefinedPbiCountMeeting2,
            readyTarget - ProductBacklogItemsReadyForSprint.Count);

        var items = TakeFromTop(ProductBacklogItemsThatNeedRefinementRound2, numberOfItemsToRefine, actionDay);

        if (items.Count > 0 && allowRemoval == true && HasRemovedState == true &&
            Chance(RefinementRemovalChancePercent) == true)
        {
            var rejected = Pick(items);

            items.Remove(rejected);

            RemoveFromBacklog(rejected, actionDay, "refinement showed it is not worth doing");
        }

        foreach (var item in items)
        {
            Move(item, ProductBacklogItemsThatNeedRefinementRound2, ProductBacklogItemsReadyForSprint);

            item.Effort = Pick(FibonacciValues);

            var action = AddStateAction(item, $"{Abbreviation} Got Refined and is ready for sprint",
                actionDay, ProcessTemplateInfo.ReadyForSprintStateName);

            action.SetValue("Effort", item.Effort);
        }
    }

    /// <summary>
    /// Sprint planning. Unfinished items from the previous sprint come along
    /// first, then the top of the ready list fills the rest of the sprint.
    /// When the process has a "selected, not started" state the new items go
    /// there; otherwise they go straight to the started state, because that
    /// is the only state the process has for an item in a sprint.
    /// </summary>
    private void ScriptSprintPlanning(WorkItemScriptSprint sprint)
    {
        var actionDay = GetSprintStartDay(sprint) + SprintDayPlanning;
        var iteration = $"Sprint {sprint.SprintNumber}";

        foreach (var carriedOver in ProductBacklogItemsInSprint)
        {
            carriedOver.Iteration = iteration;

            AddAction(carriedOver, ACTION_UPDATE,
                $"{Abbreviation} not done, carried over into sprint {sprint.SprintNumber}",
                actionDay, FIELD_NAME_ITERATION, iteration);

            foreach (var task in carriedOver.ChildItems.Where(x => x.RemainingWork > 0))
            {
                task.Iteration = iteration;

                AddAction(task, ACTION_UPDATE,
                    $"Task carried over into sprint {sprint.SprintNumber}",
                    actionDay, FIELD_NAME_ITERATION, iteration);
            }
        }

        // the team does not plan exactly the same number of items every sprint
        var sprintSize = sprint.SprintPbiCount;

        if (sprintSize > 1)
        {
            sprintSize += Next(0, 2) - 1;
        }

        var numberOfItemsToSelect = sprintSize - ProductBacklogItemsInSprint.Count;

        var selected = TakeFromTop(ProductBacklogItemsReadyForSprint, numberOfItemsToSelect, actionDay);

        var selectedState = ProcessTemplateInfo.HasSelectedForSprintState
            ? ProcessTemplateInfo.SelectedForSprintStateName
            : ProcessTemplateInfo.AcceptedOnSprintBacklogStateName;

        int sequenceInSprint = 0;

        foreach (var item in selected)
        {
            Move(item, ProductBacklogItemsReadyForSprint, ProductBacklogItemsInSprint);

            item.Iteration = iteration;

            // with no "not started" state, being in the sprint is being started
            item.IsStarted = ProcessTemplateInfo.HasSelectedForSprintState == false;

            var action = AddStateAction(item, $"{Abbreviation} selected for sprint {sprint.SprintNumber}",
                actionDay, selectedState);

            action.SetValue(FIELD_NAME_ITERATION, iteration);

            // Sprint-based priority puts sprint items above the rest of the backlog:
            // (SprintNumber * 1000) + (SequenceInSprint * 10)
            sequenceInSprint++;
            item.BacklogPriority = (sprint.SprintNumber * 1000) + (sequenceInSprint * 10);
            action.SetValue("BacklogPriority", item.BacklogPriority.ToString());
        }

        foreach (var parentPbi in selected)
        {
            for (int i = 0; i < sprint.AverageNumberOfTasksPerPbi; i++)
            {
                var task = new WorkItemScriptWorkItem()
                {
                    Id = $"task-{GetNextActionNumber()}",
                    Iteration = iteration,
                    State = "New",
                    Title = $"{parentPbi.Id}: Task {GetRandomTitle()}",
                    WorkItemType = "Task",
                    Parent = parentPbi
                };

                parentPbi.ChildItems.Add(task);
                task.RemainingWork = Pick(HourValues);

                SprintTasks.Add(task.Id, task);

                var action = AddAction(task, ACTION_CREATE, $"Add task for {Abbreviation}",
                    actionDay, "Title", task.Title);

                action.SetValue(FIELD_NAME_ITERATION, iteration);
                action.SetValue(WorkItemScriptRefnames.Parent, parentPbi.Id);
                action.SetValue("RemainingWork", task.RemainingWork.ToString());
            }
        }
    }

    /// <summary>
    /// One day of work. The team has a random number of hours and spreads
    /// them across the first few unfinished items in the sprint, so more than
    /// one item is usually in progress at a time.
    /// </summary>
    private void ScriptDailyScrum(WorkItemScriptSprint sprint, int actionDay)
    {
        var dailyBurndownMax = sprint.DailyHoursPerTeamMember * sprint.TeamMemberCount;

        var hoursLeftToday = Next(0, dailyBurndownMax);

        if (hoursLeftToday <= 0)
        {
            return;
        }

        var itemsToWorkOn = ProductBacklogItemsInSprint
            .Where(x => x.IsDone == false && CanActOn(x, actionDay))
            .Take(Next(1, Math.Max(1, MaxItemsWorkedPerDay)))
            .ToList();

        for (int i = 0; i < itemsToWorkOn.Count; i++)
        {
            if (hoursLeftToday <= 0)
            {
                break;
            }

            var itemsLeft = itemsToWorkOn.Count - i;
            var hoursForThisItem = (hoursLeftToday + itemsLeft - 1) / itemsLeft;

            hoursLeftToday -= WorkOnPbi(itemsToWorkOn[i], hoursForThisItem, actionDay);
        }
    }

    /// <returns>Hours actually spent</returns>
    private int WorkOnPbi(WorkItemScriptWorkItem pbi, int hours, int actionDay)
    {
        var hoursLeft = hours;

        foreach (var task in pbi.ChildItems)
        {
            if (hoursLeft <= 0)
            {
                break;
            }

            if (task.RemainingWork <= 0 || CanActOn(task, actionDay) == false)
            {
                continue;
            }

            if (pbi.IsStarted == false)
            {
                StartPbi(pbi, actionDay);
            }

            var hoursOnTask = Math.Min(hoursLeft, task.RemainingWork);

            task.RemainingWork -= hoursOnTask;
            hoursLeft -= hoursOnTask;

            BurndownTask(task, actionDay);
        }

        if (pbi.IsStarted == true && pbi.ChildItems.Count > 0 && pbi.TotalRemainingWork == 0)
        {
            MarkPbiAsDone(pbi, actionDay,
                $"{Abbreviation} Done because work is complete",
                $" All work completed on day {actionDay};");
        }

        return hours - hoursLeft;
    }

    private void StartPbi(WorkItemScriptWorkItem pbi, int actionDay)
    {
        pbi.IsStarted = true;

        AddStateAction(pbi, $"{Abbreviation} started",
            actionDay, ProcessTemplateInfo.AcceptedOnSprintBacklogStateName);
    }

    private void BurndownTask(WorkItemScriptWorkItem task, int actionDay)
    {
        if (task.RemainingWork == 0)
        {
            // don't set remaining work when marking as done, to avoid an error
            task.IsDone = true;

            AddStateAction(task, "Task Done", actionDay, ProcessTemplateInfo.TaskDoneStateName);
        }
        else
        {
            AddAction(task, ACTION_UPDATE, "Burn down task",
                actionDay, "RemainingWork", task.RemainingWork.ToString());
        }
    }

    private void MarkPbiAsDone(WorkItemScriptWorkItem pbi, int actionDay, string description, string note)
    {
        if (pbi.IsStarted == false)
        {
            // an item is never finished without having been started
            StartPbi(pbi, actionDay);
        }

        pbi.IsDone = true;
        pbi.Description = $"{pbi.Description}{note}";

        var action = AddStateAction(pbi, description, actionDay, ProcessTemplateInfo.RequirementDoneStateName);

        action.SetValue("System.Description", pbi.Description);

        Move(pbi, ProductBacklogItemsInSprint, ProductBacklogItemsDone);
    }

    /// <summary>
    /// Last working day of the sprint. Usually whatever is unfinished simply
    /// stays as it is and carries over into the next sprint. Occasionally (or
    /// always, when asked) the team gets everything over the line.
    /// </summary>
    private void ScriptSprintEnd(WorkItemScriptSprint sprint, bool markAllSprintPbisAsDone)
    {
        var actionDay = GetSprintStartDay(sprint) + SprintDayLastWorkDay;

        string? reason = null;

        if (markAllSprintPbisAsDone == true)
        {
            reason = "mark all sprints as done mode;";
        }
        else if (Chance(EverythingDoneChancePercent) == true)
        {
            reason = $"won the {Abbreviation} lottery;";
        }

        if (reason == null)
        {
            return;
        }

        foreach (var pbi in ProductBacklogItemsInSprint.ToList())
        {
            foreach (var task in pbi.ChildItems.Where(x => x.IsDone == false))
            {
                task.RemainingWork = 0;

                BurndownTask(task, actionDay);
            }

            MarkPbiAsDone(pbi, actionDay,
                $"{Abbreviation} got to done because {reason}",
                $"{reason}Sprint day number {SprintDayLastWorkDay};");
        }
    }
}
