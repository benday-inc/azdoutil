using Benday.AzureDevOpsUtil.Api.Commands.ProcessTemplates;
using Benday.AzureDevOpsUtil.Api.ScriptGenerator;

namespace Benday.AzureDevOpsUtil.UnitTests;

/// <summary>
/// Runs the sprint simulation with seeded random numbers, for every supported
/// process and a range of seeds, and checks what the generated script does.
/// </summary>
[TestClass]
public class WorkItemScriptSimulationFixture
{
    private const int SprintCount = 8;
    private const int SeedCount = 25;

    private static WorkItemScriptGenerator Generate(
        string processName, int seed, int sprintCount = SprintCount, bool allDone = false)
    {
        var random = new Random(seed);

        var generator = new WorkItemScriptGenerator(
            ProcessTemplateCreationInfo.ForProcess(processName),
            (min, maxInclusive) => random.Next(min, maxInclusive + 1));

        generator.GenerateScript(CreateSprints(sprintCount), allDone);

        return generator;
    }

    // the same numbers createfromgenerator uses
    private static List<WorkItemScriptSprint> CreateSprints(int count)
    {
        var sprints = new List<WorkItemScriptSprint>();

        for (int i = 0; i < count; i++)
        {
            sprints.Add(new WorkItemScriptSprint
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

        return sprints;
    }

    private static void ForEveryProcessAndSeed(Action<string, int, WorkItemScriptGenerator> check)
    {
        foreach (var processName in ProcessTemplateCreationInfo.SupportedProcessNames)
        {
            for (int seed = 1; seed <= SeedCount; seed++)
            {
                check(processName, seed, Generate(processName, seed));
            }
        }
    }

    /// <summary>
    /// The states each requirement went through, in order, starting with "New".
    /// </summary>
    private static Dictionary<string, List<string>> GetStateHistories(WorkItemScriptGenerator generator)
    {
        var histories = new Dictionary<string, List<string>>();

        foreach (var action in generator.Actions)
        {
            var id = action.Definition.WorkItemId;

            if (generator.ProductBacklogItems.ContainsKey(id) == false)
            {
                continue;
            }

            if (histories.TryGetValue(id, out var history) == false)
            {
                history = new List<string> { "New" };
                histories.Add(id, history);
            }

            foreach (var row in action.Rows.Where(x => x.Refname == "State"))
            {
                history.Add(row.FieldValue);
            }
        }

        return histories;
    }

    [TestMethod]
    public void EveryWorkItemsActionsAreInStrictlyIncreasingTimeOrder()
    {
        // Azure DevOps rejects a revision dated at or before the previous one
        ForEveryProcessAndSeed((processName, seed, generator) =>
        {
            var lastTime = new Dictionary<string, int>();

            foreach (var action in generator.Actions)
            {
                var id = action.Definition.WorkItemId;
                var time = (action.Definition.ActionDay * 24 * 60) +
                    (action.Definition.ActionHour * 60) + action.Definition.ActionMinute;

                if (lastTime.TryGetValue(id, out var previous) == true)
                {
                    Assert.AreEqual("Update", action.Definition.Operation,
                        $"{processName} seed {seed}: '{id}' was created twice.");

                    Assert.IsTrue(time > previous,
                        $"{processName} seed {seed}: '{id}' action '{action.Definition.Description}' is not later than the one before it.");
                }
                else
                {
                    Assert.AreEqual("Create", action.Definition.Operation,
                        $"{processName} seed {seed}: first action for '{id}' should create it.");
                }

                Assert.IsTrue(action.Definition.ActionHour is >= 0 and < 24,
                    $"{processName} seed {seed}: hour {action.Definition.ActionHour} runs into the next day.");

                lastTime[id] = time;
            }
        });
    }

    [TestMethod]
    public void NothingHappensOnAWeekend()
    {
        // day 0 is a Monday, and so is day -14 where the starting backlog is created
        ForEveryProcessAndSeed((processName, seed, generator) =>
        {
            foreach (var action in generator.Actions)
            {
                var dayOfWeek = ((action.Definition.ActionDay % 7) + 7) % 7;

                Assert.IsTrue(dayOfWeek <= 4,
                    $"{processName} seed {seed}: '{action.Definition.Description}' is on day {action.Definition.ActionDay}, a weekend.");
            }
        });
    }

    [TestMethod]
    public void RefinementProcesses_StatesOnlyMoveForward()
    {
        foreach (var processName in new[] {
            ProcessTemplateCreationInfo.ProcessNameScrumWithRefinement,
            ProcessTemplateCreationInfo.ProcessNameAgileWithRefinement })
        {
            var info = ProcessTemplateCreationInfo.ForProcess(processName);

            var order = new List<string>
            {
                "New",
                info.ApprovedStateName,
                info.RefinementStateName,
                info.ReadyForSprintStateName,
                info.SelectedForSprintStateName,
                info.InProgressStateName,
                info.RequirementDoneStateName
            };

            for (int seed = 1; seed <= SeedCount; seed++)
            {
                var generator = Generate(processName, seed);

                foreach (var pair in GetStateHistories(generator))
                {
                    var history = pair.Value;
                    var path = string.Join(" > ", history);

                    for (int i = 1; i < history.Count; i++)
                    {
                        if (history[i] == info.RemovedStateName)
                        {
                            Assert.AreEqual(history.Count - 1, i,
                                $"{processName} seed {seed}: {pair.Key} changed after being removed: {path}");

                            Assert.IsTrue(order.IndexOf(history[i - 1]) <= 3,
                                $"{processName} seed {seed}: {pair.Key} was removed after being pulled into a sprint: {path}");

                            continue;
                        }

                        var from = order.IndexOf(history[i - 1]);
                        var to = order.IndexOf(history[i]);

                        Assert.IsTrue(to >= 0,
                            $"{processName} seed {seed}: {pair.Key} has unexpected state '{history[i]}': {path}");

                        Assert.AreEqual(from + 1, to,
                            $"{processName} seed {seed}: {pair.Key} skipped a state or went backwards: {path}");
                    }
                }
            }
        }
    }

    [TestMethod]
    public void ScrumWithRefinement_NeverUsesCommitted()
    {
        for (int seed = 1; seed <= SeedCount; seed++)
        {
            var generator = Generate(ProcessTemplateCreationInfo.ProcessNameScrumWithRefinement, seed);

            var committed = generator.Actions
                .SelectMany(x => x.Rows)
                .Count(x => x.Refname == "State" && x.FieldValue == "Committed");

            Assert.AreEqual(0, committed, $"Seed {seed}: 'Committed' should not be used.");
        }
    }

    [TestMethod]
    public void PlainProcesses_GoStraightToTheStartedStateAtPlanning()
    {
        // no "To Do" state: being in the sprint is the started state, as before
        var expected = new Dictionary<string, string>
        {
            { ProcessTemplateCreationInfo.ProcessNameScrum, "Committed" },
            { ProcessTemplateCreationInfo.ProcessNameAgile, "Active" }
        };

        foreach (var pair in expected)
        {
            var generator = Generate(pair.Key, 1);

            var planningActions = generator.Actions
                .Where(x => x.Definition.Description.Contains("selected for sprint"))
                .ToList();

            Assert.IsTrue(planningActions.Count > 0, $"{pair.Key}: nothing was planned.");

            foreach (var action in planningActions)
            {
                Assert.AreEqual(pair.Value, action.Definition.FieldValue, $"{pair.Key}: wrong state at planning.");
            }

            Assert.IsFalse(
                generator.Actions.Any(x => x.Rows.Any(r => r.FieldValue == "To Do")),
                $"{pair.Key}: has no 'To Do' state.");
        }
    }

    [TestMethod]
    public void RefinementProcesses_ItemStartsOnTheDayItsFirstTaskIsWorked()
    {
        foreach (var processName in new[] {
            ProcessTemplateCreationInfo.ProcessNameScrumWithRefinement,
            ProcessTemplateCreationInfo.ProcessNameAgileWithRefinement })
        {
            var info = ProcessTemplateCreationInfo.ForProcess(processName);
            var waitedAtLeastOnce = false;

            for (int seed = 1; seed <= SeedCount; seed++)
            {
                var generator = Generate(processName, seed);

                var selectedDay = new Dictionary<string, int>();
                var startedDay = new Dictionary<string, int>();
                var firstTaskWorkDay = new Dictionary<string, int>();

                foreach (var action in generator.Actions)
                {
                    var id = action.Definition.WorkItemId;

                    if (action.Definition.Refname == "State" &&
                        action.Definition.FieldValue == info.SelectedForSprintStateName)
                    {
                        selectedDay[id] = action.Definition.ActionDay;
                    }
                    else if (action.Definition.Refname == "State" &&
                        action.Definition.FieldValue == info.InProgressStateName &&
                        generator.ProductBacklogItems.ContainsKey(id))
                    {
                        startedDay[id] = action.Definition.ActionDay;
                    }
                    else if (action.Definition.WorkItemType == "Task" &&
                        action.Definition.Operation == "Update" &&
                        action.Definition.Refname != "IterationPath")
                    {
                        var parentId = generator.SprintTasks[id].Parent!.Id;

                        firstTaskWorkDay.TryAdd(parentId, action.Definition.ActionDay);
                    }
                }

                Assert.IsTrue(startedDay.Count > 0, $"{processName} seed {seed}: nothing was started.");

                foreach (var pair in startedDay)
                {
                    Assert.IsTrue(pair.Value > selectedDay[pair.Key],
                        $"{processName} seed {seed}: {pair.Key} was started on planning day.");

                    Assert.AreEqual(firstTaskWorkDay[pair.Key], pair.Value,
                        $"{processName} seed {seed}: {pair.Key} should start the day its first task is worked.");

                    if (pair.Value > selectedDay[pair.Key] + 1)
                    {
                        waitedAtLeastOnce = true;
                    }
                }
            }

            Assert.IsTrue(waitedAtLeastOnce,
                $"{processName}: some item should sit in the sprint for more than a day before being started.");
        }
    }

    [TestMethod]
    public void UnfinishedItemsCarryOverInsteadOfGoingBackToTheBacklog()
    {
        ForEveryProcessAndSeed((processName, seed, generator) =>
        {
            foreach (var item in generator.ProductBacklogItemsInSprint)
            {
                Assert.AreEqual($"Sprint {SprintCount}", item.Iteration,
                    $"{processName} seed {seed}: unfinished {item.Id} should be in the last sprint.");
            }

            foreach (var item in generator.ProductBacklogItemsReadyForSprint)
            {
                Assert.AreEqual(string.Empty, item.Iteration,
                    $"{processName} seed {seed}: ready item {item.Id} was in a sprint before.");
            }
        });

        // and it does actually happen
        var carriedOver = Enumerable.Range(1, SeedCount).Sum(seed =>
            Generate(ProcessTemplateCreationInfo.ProcessNameScrumWithRefinement, seed).Actions
                .Count(x => x.Definition.Description.Contains("carried over into sprint") &&
                    x.Definition.WorkItemType != "Task"));

        Assert.IsTrue(carriedOver > SeedCount, $"Expected plenty of carried-over items, got {carriedOver}.");
    }

    [TestMethod]
    public void RefinementProcesses_BacklogEndsWithItemsAtEveryStage()
    {
        foreach (var processName in new[] {
            ProcessTemplateCreationInfo.ProcessNameScrumWithRefinement,
            ProcessTemplateCreationInfo.ProcessNameAgileWithRefinement })
        {
            for (int seed = 1; seed <= SeedCount; seed++)
            {
                var generator = Generate(processName, seed);
                var label = $"{processName} seed {seed}";

                Assert.IsTrue(generator.ProductBacklogItemsThatNeedRefinementRound1.Count >= 3, $"{label}: New");
                Assert.IsTrue(generator.ProductBacklogItemsApproved.Count >= 2, $"{label}: Approved");
                Assert.IsTrue(generator.ProductBacklogItemsThatNeedRefinementRound2.Count >= 2, $"{label}: Needs Refinement");
                Assert.IsTrue(generator.ProductBacklogItemsReadyForSprint.Count >= 3, $"{label}: Ready for Sprint");
                Assert.IsTrue(generator.ProductBacklogItemsDone.Count >= SprintCount, $"{label}: Done");

                // not a pile-up either
                Assert.IsTrue(generator.ProductBacklogItemsReadyForSprint.Count <= 12, $"{label}: too many ready");
                Assert.IsTrue(generator.ProductBacklogItemsThatNeedRefinementRound2.Count <= 12, $"{label}: too many in refinement");
            }
        }
    }

    [TestMethod]
    public void RefinementProcesses_BacklogIsGradedFromTheTopDown()
    {
        // refinement works from the top of the backlog, so on average the more
        // refined an item is, the higher it sits
        foreach (var processName in new[] {
            ProcessTemplateCreationInfo.ProcessNameScrumWithRefinement,
            ProcessTemplateCreationInfo.ProcessNameAgileWithRefinement })
        {
            for (int seed = 1; seed <= SeedCount; seed++)
            {
                var generator = Generate(processName, seed);

                var ready = generator.ProductBacklogItemsReadyForSprint.Average(x => x.BacklogPriority);
                var refining = generator.ProductBacklogItemsThatNeedRefinementRound2.Average(x => x.BacklogPriority);
                var approved = generator.ProductBacklogItemsApproved.Average(x => x.BacklogPriority);
                var fresh = generator.ProductBacklogItemsThatNeedRefinementRound1.Average(x => x.BacklogPriority);

                Assert.IsTrue(ready < refining && refining < approved && approved < fresh,
                    $"{processName} seed {seed}: ready {ready:0}, refining {refining:0}, approved {approved:0}, new {fresh:0}");
            }
        }
    }

    [TestMethod]
    public void SomeItemsAreRemovedButNotMany()
    {
        var total = 0;
        var removed = 0;

        for (int seed = 1; seed <= SeedCount; seed++)
        {
            var generator = Generate(ProcessTemplateCreationInfo.ProcessNameScrumWithRefinement, seed);

            total += generator.ProductBacklogItems.Count;
            removed += generator.ProductBacklogItemsRemoved.Count;

            foreach (var item in generator.ProductBacklogItemsRemoved)
            {
                Assert.AreEqual("Removed", item.State);
            }
        }

        Assert.IsTrue(removed > 0, "Nothing was ever removed.");
        Assert.IsTrue(removed * 5 < total, $"Too many removed: {removed} of {total}.");
    }

    [TestMethod]
    public void MoreThanOneItemIsInProgressAtATime()
    {
        // the old generator stopped working on anything else once the first item was done
        var runsWithWorkLeftInFlight = 0;

        for (int seed = 1; seed <= SeedCount; seed++)
        {
            var generator = Generate(ProcessTemplateCreationInfo.ProcessNameScrumWithRefinement, seed);

            var doneCount = generator.ProductBacklogItemsDone.Count;
            var plannedCount = generator.Actions.Count(x => x.Definition.Description.Contains("selected for sprint"));

            Console.WriteLine(
                $"seed {seed}: planned {plannedCount}, done {doneCount}, in sprint {generator.ProductBacklogItemsInSprint.Count}, " +
                $"ready {generator.ProductBacklogItemsReadyForSprint.Count}, refining {generator.ProductBacklogItemsThatNeedRefinementRound2.Count}, " +
                $"approved {generator.ProductBacklogItemsApproved.Count}, new {generator.ProductBacklogItemsThatNeedRefinementRound1.Count}, " +
                $"removed {generator.ProductBacklogItemsRemoved.Count}");

            Assert.IsTrue(doneCount >= plannedCount / 2,
                $"Seed {seed}: only {doneCount} of {plannedCount} planned items got done.");

            if (doneCount < plannedCount)
            {
                runsWithWorkLeftInFlight++;
            }
        }

        // now and then the last sprint finishes everything; usually it does not
        Assert.IsTrue(runsWithWorkLeftInFlight > SeedCount / 2,
            $"Only {runsWithWorkLeftInFlight} of {SeedCount} runs ended with unfinished work in the sprint.");
    }

    [TestMethod]
    public void AllDoneMode_LeavesNothingInTheSprintAndClosesTheTasks()
    {
        var generator = Generate(ProcessTemplateCreationInfo.ProcessNameAgileWithRefinement, 3, allDone: true);

        Assert.AreEqual(0, generator.ProductBacklogItemsInSprint.Count);
        Assert.IsTrue(generator.ProductBacklogItemsDone.Count > 0);

        foreach (var item in generator.ProductBacklogItemsDone)
        {
            Assert.AreEqual("Closed", item.State);
            Assert.IsTrue(item.ChildItems.All(x => x.IsDone && x.State == "Closed"),
                $"{item.Id} is done but has open tasks.");
        }
    }

    [TestMethod]
    public void SameSeedGivesTheSameScript()
    {
        string Describe(WorkItemScriptGenerator generator) => string.Join("|", generator.Actions.Select(x =>
            $"{x.Definition.ActionDay}:{x.Definition.ActionHour}:{x.Definition.WorkItemId}:{x.Definition.Refname}={x.Definition.FieldValue}"));

        // titles come from a separate random source, so compare everything but the titles
        var first = Describe(Generate(ProcessTemplateCreationInfo.ProcessNameScrumWithRefinement, 7));
        var second = Describe(Generate(ProcessTemplateCreationInfo.ProcessNameScrumWithRefinement, 7));

        Assert.AreEqual(
            System.Text.RegularExpressions.Regex.Replace(first, "Title=[^|]*", "Title"),
            System.Text.RegularExpressions.Regex.Replace(second, "Title=[^|]*", "Title"));
    }
}
