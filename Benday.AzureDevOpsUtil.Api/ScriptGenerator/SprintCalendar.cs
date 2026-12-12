namespace Benday.AzureDevOpsUtil.Api.ScriptGenerator;

/// <summary>
/// Works out when sprint 1 of a generated script starts. Sprints are 14 days
/// and always start on a Monday.
/// </summary>
public static class SprintCalendar
{
    public const int SprintLengthInDays = 14;

    /// <summary>
    /// The Monday that sprint 1 starts on.
    /// </summary>
    /// <param name="today">The date the script is being run</param>
    /// <param name="sprintCount">Number of sprints in the script</param>
    /// <param name="completedSprintsOnly">
    /// True: every sprint ended before the current week, so nothing is in
    /// flight. False: the last sprint is the current one, so the project ends
    /// with a sprint in progress, the way a real project looks on any given day.
    /// </param>
    public static DateTime FindStartDate(DateTime today, int sprintCount, bool completedSprintsOnly)
    {
        if (sprintCount < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(sprintCount), "There must be at least one sprint.");
        }

        var thisMonday = today.Date;

        while (thisMonday.DayOfWeek != DayOfWeek.Monday)
        {
            thisMonday = thisMonday.AddDays(-1);
        }

        if (completedSprintsOnly == true)
        {
            return thisMonday.AddDays(-SprintLengthInDays * sprintCount);
        }

        // Start the current sprint this week, unless that would leave it with
        // almost no work done yet: early in the week it started last Monday
        // instead. Either way today falls between sprint days 3 and 9.
        var startedThisWeek =
            today.DayOfWeek != DayOfWeek.Monday &&
            today.DayOfWeek != DayOfWeek.Tuesday &&
            today.DayOfWeek != DayOfWeek.Wednesday;

        var currentSprintStart = startedThisWeek ? thisMonday : thisMonday.AddDays(-7);

        return currentSprintStart.AddDays(-SprintLengthInDays * (sprintCount - 1));
    }
}
