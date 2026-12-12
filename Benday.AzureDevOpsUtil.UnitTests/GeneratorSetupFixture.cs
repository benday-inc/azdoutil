using Benday.AzureDevOpsUtil.Api.Commands.ProcessTemplates;
using Benday.AzureDevOpsUtil.Api.ScriptGenerator;

namespace Benday.AzureDevOpsUtil.UnitTests;

/// <summary>
/// The pieces around the simulation: when sprint 1 starts, how the generated
/// teams' areas are set up, and what the backlog refinement process needs.
/// </summary>
[TestClass]
public class GeneratorSetupFixture
{
    [TestMethod]
    public void StartDate_CompletedSprintsOnly_LastSprintEndsBeforeThisWeek()
    {
        // Saturday 12 December 2026; that week's Monday is the 7th
        var today = new DateTime(2026, 12, 12, 15, 30, 0);

        var start = SprintCalendar.FindStartDate(today, 7, completedSprintsOnly: true);

        Assert.AreEqual(new DateTime(2026, 9, 1).AddDays(-1), start);
        Assert.AreEqual(new DateTime(2026, 12, 7), start.AddDays(7 * 14), "day after the last sprint");
    }

    [TestMethod]
    public void StartDate_Default_TodayIsInTheMiddleOfTheLastSprint()
    {
        // every day of a few weeks
        for (int i = 0; i < 28; i++)
        {
            var today = new DateTime(2026, 12, 1, 10, 0, 0).AddDays(i);

            foreach (var sprintCount in new[] { 1, 2, 7 })
            {
                var start = SprintCalendar.FindStartDate(today, sprintCount, completedSprintsOnly: false);

                Assert.AreEqual(DayOfWeek.Monday, start.DayOfWeek);
                Assert.AreEqual(TimeSpan.Zero, start.TimeOfDay);

                var lastSprintStart = start.AddDays(14 * (sprintCount - 1));
                var dayOfSprint = (today.Date - lastSprintStart).Days;

                Assert.IsTrue(dayOfSprint >= 3 && dayOfSprint <= 9,
                    $"{today:ddd yyyy-MM-dd}, {sprintCount} sprints: today is day {dayOfSprint} of the last sprint.");
            }
        }
    }

    [TestMethod]
    public void StartDate_NeedsAtLeastOneSprint()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => SprintCalendar.FindStartDate(DateTime.Now, 0, false));
    }

    [TestMethod]
    public void TeamAreas_ThreeTeamsGetThreeDifferentSetups()
    {
        var plan = GeneratedTeamArea.CreatePlan("Demo", 4);

        Assert.AreEqual(4, plan.Count);

        // team 1: what team creation already did
        Assert.AreEqual("Team 1", plan[0].TeamName);
        Assert.AreEqual(@"Demo\Team 1", plan[0].AreaPath);
        Assert.IsTrue(plan[0].IsDefaultSetup);

        // team 2: area not named after the team
        Assert.AreEqual("Team 2", plan[1].TeamName);
        Assert.AreEqual(@"Demo\Checkout", plan[1].AreaPath);
        Assert.IsTrue(plan[1].AreaNeedsCreating);
        Assert.IsFalse(plan[1].IncludeChildren);
        Assert.IsFalse(plan[1].IsDefaultSetup);

        // team 3: child area, sub-areas included
        Assert.AreEqual(@"Demo\Team 3", plan[2].AreaPath);
        Assert.AreEqual(@"Demo\Team 3\Platform", plan[2].ChildAreaPath);
        Assert.IsTrue(plan[2].IncludeChildren);
        Assert.IsFalse(plan[2].AreaNeedsCreating);
        Assert.IsFalse(plan[2].IsDefaultSetup);

        // team 4: same as team 1
        Assert.IsTrue(plan[3].IsDefaultSetup);
    }

    [TestMethod]
    public void TeamAreas_TwoTeamsStillGetTheMismatchedArea()
    {
        var plan = GeneratedTeamArea.CreatePlan("Demo", 2);

        Assert.AreEqual(2, plan.Count);
        Assert.AreEqual(@"Demo\Checkout", plan[1].AreaPath);
    }

    [TestMethod]
    public void TeamAreas_ChildAreaGetsEveryThirdItem()
    {
        var plan = GeneratedTeamArea.CreatePlan("Demo", 3);

        var paths = Enumerable.Range(0, 9).Select(plan[2].GetAreaPathForItem).ToList();

        Assert.AreEqual(3, paths.Count(x => x == @"Demo\Team 3\Platform"));
        Assert.AreEqual(6, paths.Count(x => x == @"Demo\Team 3"));

        Assert.IsTrue(Enumerable.Range(0, 9).All(x => plan[0].GetAreaPathForItem(x) == @"Demo\Team 1"));
    }

    [TestMethod]
    public void RefinementStates_NewScrumProcess()
    {
        // what stock Scrum's Product Backlog Item has
        var existing = new List<ExistingWorkItemState>
        {
            new("1", "New", "Proposed", false),
            new("2", "Approved", "Proposed", false),
            new("3", "Committed", "InProgress", false),
            new("4", "Done", "Completed", false),
            new("5", "Removed", "Removed", false)
        };

        var toCreate = BacklogRefinementStatePlan.GetStatesToCreate(false, existing);
        var toHide = BacklogRefinementStatePlan.GetStatesToHide(false, existing);

        CollectionAssert.AreEqual(
            new[] { "Needs Refinement", "Ready for Sprint", "To Do", "In Progress" },
            toCreate.Select(x => x.Name).ToArray());

        Assert.AreEqual("Proposed", toCreate.Single(x => x.Name == "To Do").StateCategory,
            "To Do must not count as started.");
        Assert.AreEqual("InProgress", toCreate.Single(x => x.Name == "In Progress").StateCategory);

        CollectionAssert.AreEqual(new[] { "Committed" }, toHide.Select(x => x.Name).ToArray());
    }

    [TestMethod]
    public void RefinementStates_ScrumProcessFromOlderVersion_OnlyAddsWhatIsMissing()
    {
        var existing = new List<ExistingWorkItemState>
        {
            new("1", "New", "Proposed", false),
            new("2", "Approved", "Proposed", false),
            new("6", "Needs Refinement", "Proposed", false),
            new("7", "Ready for Sprint", "Proposed", false),
            new("3", "Committed", "InProgress", false),
            new("4", "Done", "Completed", false),
            new("5", "Removed", "Removed", false)
        };

        CollectionAssert.AreEqual(
            new[] { "To Do", "In Progress" },
            BacklogRefinementStatePlan.GetStatesToCreate(false, existing).Select(x => x.Name).ToArray());

        Assert.AreEqual("3", BacklogRefinementStatePlan.GetStatesToHide(false, existing).Single().Id);
    }

    [TestMethod]
    public void RefinementStates_UpToDateScrumProcess_NothingToDo()
    {
        var existing = new List<ExistingWorkItemState>
        {
            new("1", "New", "Proposed", false),
            new("2", "Approved", "Proposed", false),
            new("6", "Needs Refinement", "Proposed", false),
            new("7", "Ready for Sprint", "Proposed", false),
            new("8", "to do", "Proposed", false),
            new("9", "In Progress", "InProgress", false),
            new("3", "Committed", "InProgress", true),
            new("4", "Done", "Completed", false)
        };

        Assert.AreEqual(0, BacklogRefinementStatePlan.GetStatesToCreate(false, existing).Count);
        Assert.AreEqual(0, BacklogRefinementStatePlan.GetStatesToHide(false, existing).Count);
    }

    [TestMethod]
    public void RefinementStates_Agile_AddsApprovedAndToDoAndHidesNothing()
    {
        var existing = new List<ExistingWorkItemState>
        {
            new("1", "New", "Proposed", false),
            new("2", "Active", "InProgress", false),
            new("3", "Resolved", "Resolved", false),
            new("4", "Closed", "Completed", false),
            new("5", "Removed", "Removed", false)
        };

        CollectionAssert.AreEqual(
            new[] { "Approved", "Needs Refinement", "Ready for Sprint", "To Do" },
            BacklogRefinementStatePlan.GetStatesToCreate(true, existing).Select(x => x.Name).ToArray());

        Assert.AreEqual(0, BacklogRefinementStatePlan.GetStatesToHide(true, existing).Count);
    }

    [TestMethod]
    public void ProcessInfo_RefinementProcessesHaveAToDoState()
    {
        var scrum = ProcessTemplateCreationInfo.ForProcess("scrum with backlog refinement");

        Assert.AreEqual("To Do", scrum.SelectedForSprintStateName);
        Assert.AreEqual("In Progress", scrum.InProgressStateName);
        Assert.AreEqual("Done", scrum.RequirementDoneStateName);
        Assert.IsTrue(scrum.HasSelectedForSprintState);

        var agile = ProcessTemplateCreationInfo.ForProcess("Agile with Backlog Refinement");

        Assert.AreEqual("To Do", agile.SelectedForSprintStateName);
        Assert.AreEqual("Active", agile.InProgressStateName);
        Assert.AreEqual("Closed", agile.RequirementDoneStateName);
        Assert.AreEqual("Closed", agile.TaskDoneStateName);

        Assert.IsFalse(ProcessTemplateCreationInfo.ForProcess("Scrum").HasSelectedForSprintState);
        Assert.IsFalse(ProcessTemplateCreationInfo.ForProcess("Agile").HasSelectedForSprintState);
    }
}
