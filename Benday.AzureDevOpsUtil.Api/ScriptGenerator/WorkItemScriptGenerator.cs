using System;
using System.Text;

using Benday.AzureDevOpsUtil.Api.Commands.ProcessTemplates;

namespace Benday.AzureDevOpsUtil.Api.ScriptGenerator;

public partial class WorkItemScriptGenerator
{
    private const int SPRINT_DURATION = 14;
    private const string FIELD_NAME_STATE = "State";
    private const string STATE_DONE = "Done";
    private const string ACTION_UPDATE = "Update";
    public readonly List<string> FibonacciValues =
        new() {
        "1", "2", "3", "5", "8", "13", "21"
        };

    public readonly List<int> HourValues =
        new() {
            1, 2, 3, 4, 5, 6, 8, 12
        };

    private readonly List<string> _actionWords;
    private readonly List<string> _endingWords;
    private readonly List<string> _randomWords;
    // private readonly bool _useScrumWithBacklogRefinement;
    private int _createdWorkItemNumber = 100;
    private int _createdActionNumber = 100;
    private int _pbiCreationSequence = 0;

    /// <param name="processTemplateInfo">State names for the target process</param>
    /// <param name="randomInRange">Optional source of random numbers, given an
    /// inclusive minimum and an inclusive maximum. Tests pass a seeded one so a
    /// run can be repeated; by default the numbers are not repeatable.</param>
    public WorkItemScriptGenerator(
        ProcessTemplateCreationInfo processTemplateInfo,
        Func<int, int, int>? randomInRange = null)
    {
        _randomInRange = randomInRange ?? DefaultRandomInRange;
        ProcessTemplateInfo = processTemplateInfo;
        _actionWords = GetActionWords();
        _randomWords = GetRandomWords();
        _endingWords = GetEndingWords();        
    }

    public string GetRandomTitle()
    {
        var rnd = new RandomNumGen();
        var builder = new StringBuilder();

        builder.Append(Capitalize(_actionWords.Random()));
        builder.Append(_randomWords.RandomPhrase(4));

        builder.Append(" ");
        builder.Append(_endingWords.Random());

        return builder.ToString();
    }
    private string Capitalize(string word)
    {
        return $"{char.ToUpper(word[0])}{word[1..]}";
    }

    private List<string> GetActionWords()
    {
        return new List<string>()
        {
            "implement",
            "create",
            "fix",
            "replace",
            "conjure",
            "market",
            "advertise",
            "improve",
            "fabricate",
            "build",
            "compile",
            "collate",
            "prepare",
            "randomize",
            "utilize"
        };
    }

    private List<string> GetEndingWords()
    {
        return new List<string>()
        {
            "for luck",
            "when in doubt",
            "to experience neverending bliss",
            "to achieve nirvana",
            "because goals",
            "with sleep",
            "without sleep",
            "because my cat told me to",
            "since my cat told me to",
            "in order to party",
            "to boogie on down",
            "because bob in accounting wants it",
            "because priya in shipping asked",
            "because zeus in actuarial services demanded",
            "for no reason whatsoever",
            "to satisfy the fashion police",
            "for fuel",
            "after flipfloparoonie time",
            "for all the marbles",
            "without extra sugar",
            "for real this time"
        };
    }

    private List<string> GetRandomWords()
    {
        return new List<string>()
        {
            "pumpkin",
            "recovery",
            "device",
            "thingy",
            "hamster",
            "dumpster",
            "computer",
            "mobile",
            "repair",
            "happy time",
            "buttery",
            "paper",
            "display",
            "wifi",
            "database",
            "purchase",
            "elephant",
            "recovery",
            "donkey",
            "never",
            "baffle",
            "peace",
            "apples",
            "everyone",
            "olive",
            "tree",
            "overview",
            "finance",
            "nugget",
            "mayonnaise",
            "mustard",
            "pants",
            "membership",
            "closet",
            "range",
            "invitation",
            "nothing",
            "compact",
            "script",
            "luggage",
            "symbol",
            "lawn",
            "gumbo",
            "donuts",
            "pizza",
            "nonsense"
        };
    }
}
