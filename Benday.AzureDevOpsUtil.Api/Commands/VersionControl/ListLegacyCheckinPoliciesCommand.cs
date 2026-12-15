using Benday.AzureDevOpsUtil.Api.CheckinPolicies;
using Benday.CommandsFramework;

namespace Benday.AzureDevOpsUtil.Api.Commands.VersionControl;

[Command(
    Category = Constants.Category_VersionControl,
    Name = Constants.CommandName_ListLegacyCheckinPolicies,
    Description =
        "Lists a team project's TFVC check-in policies that are still in the obsolete storage " +
        "format, which blocks check-ins and which Visual Studio no longer shows.")]
public class ListLegacyCheckinPoliciesCommand : LegacyCheckinPoliciesCommandBase
{
    public ListLegacyCheckinPoliciesCommand(
        CommandExecutionInfo info, ITextOutputProvider outputProvider) :
        base(info, outputProvider)
    {
    }

    public override ArgumentCollection GetArguments()
    {
        var arguments = new ArgumentCollection();

        AddCommonArguments(arguments);

        arguments.AddString(Constants.ArgumentNameTeamProjectName)
            .AsRequired()
            .WithDescription("Team project name");

        return arguments;
    }

    protected override async Task OnExecute(CancellationToken cancellationToken)
    {
        var projectName = await GetValidatedProjectName(cancellationToken);

        var client = CreatePolicyClient();

        LastResult = await client.GetLegacyPoliciesAsync(projectName, cancellationToken);

        if (IsQuietMode == true)
        {
            return;
        }

        var current = await client.GetCurrentPoliciesAsync(projectName, cancellationToken);

        WriteLine(CheckinPolicyReportFormatter.FormatLegacy(projectName, LastResult));
        WriteLine(string.Empty);
        WriteLine(CheckinPolicyReportFormatter.FormatCurrent(current));

        if (LastResult.HasStoredValue == true)
        {
            WriteLine(string.Empty);
            WriteLine(
                "To remove the legacy policies, run " +
                $"{Constants.CommandName_ClearLegacyCheckinPolicies}.");
        }
    }
}
