namespace Benday.AzureDevOpsUtil.Api.ScriptGenerator;

public class WorkItemScriptWorkItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Title { get; set; } = string.Empty;
    public string WorkItemType { get; set; } = string.Empty;
    public string State { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Iteration { get; set; } = string.Empty;
    public string AreaPath { get; set; } = string.Empty;
    public int RemainingWork { get; set; } = 0;
    public WorkItemScriptWorkItem? Parent { get; set; }

    public List<WorkItemScriptWorkItem> ChildItems { get; set; } = new List<WorkItemScriptWorkItem>();

    public int TotalRemainingWork
    {
        get
        {
            if (ChildItems.Count == 0)
            {
                return 0;
            }
            else
            {
                int total = 0;

                foreach (var child in ChildItems)
                {
                    total += child.RemainingWork;
                }

                return total;
            }
        }
    }
    public bool IsDone { get; set; }

    /// <summary>
    /// True once someone has worked on the item. An item can be in a sprint
    /// without having been started.
    /// </summary>
    public bool IsStarted { get; set; }

    /// <summary>
    /// Day and hour of the most recent scripted action for this item. Azure
    /// DevOps rejects a revision dated at or before the previous one, so the
    /// generator uses these to keep every item's actions strictly in order.
    /// </summary>
    public int LastActionDay { get; set; } = int.MinValue;
    public int LastActionHour { get; set; }
    public string Effort { get; set; } = "0";
    public int BacklogPriority { get; set; } = 0;
}