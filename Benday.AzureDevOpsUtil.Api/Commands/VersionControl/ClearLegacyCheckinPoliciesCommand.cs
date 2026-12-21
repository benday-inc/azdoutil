using Benday.AzureDevOpsUtil.Api.CheckinPolicies;
using Benday.CommandsFramework;

namespace Benday.AzureDevOpsUtil.Api.Commands.VersionControl;

[Command(
    Category = Constants.Category_VersionControl,
    Name = Constants.CommandName_ClearLegacyCheckinPolicies,
    Description =
        "Removes a team project's TFVC check-in policies that are still in the obsolete storage " +
        "format. Shows what would be removed unless --confirm is supplied. Afterward, add the " +
        "policies again in Visual Studio using the entries not marked '(Obsolete)'.")]
public class ClearLegacyCheckinPoliciesCommand : LegacyCheckinPoliciesCommandBase
{
    public ClearLegacyCheckinPoliciesCommand(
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

        arguments.AddBoolean(Constants.ArgumentNameConfirm)
            .AsNotRequired()
            .AllowEmptyValue()
            .WithDescription("Remove the policies. Without this, nothing is changed.");

        arguments.AddString(Constants.ArgumentNameOutputFile)
            .AsNotRequired()
            .WithDescription(
                "New file to save a JSON record of the policies to before they are removed, " +
                "including their settings as stored on the server");

        return arguments;
    }

    protected override async Task OnExecute(CancellationToken cancellationToken)
    {
        var confirmed = Arguments.GetBooleanValue(Constants.ArgumentNameConfirm);
        var outputPath = GetOptionalStringValue(Constants.ArgumentNameOutputFile);

        var projectName = await GetValidatedProjectName(cancellationToken);

        var client = CreatePolicyClient();

        var policies = await client.GetLegacyPoliciesAsync(projectName, cancellationToken);

        LastResult = policies;

        WriteLine(CheckinPolicyReportFormatter.FormatLegacy(projectName, policies));

        if (policies.HasStoredValue == false)
        {
            return;
        }

        WriteLine(string.Empty);

        if (confirmed == false)
        {
            WriteLine(
                "Nothing was changed. To remove these policies, run this again with " +
                $"--{Constants.ArgumentNameConfirm}. Add --{Constants.ArgumentNameOutputFile} " +
                "<file> to save a record that includes their settings.");
            return;
        }

        // The console is only a record when it was written to and says everything.
        // When the server refuses the read there is nothing a file could add.
        if (outputPath.Length == 0 && policies.IsReadRefused == false &&
            (IsQuietMode == true || policies.ReadError.Length > 0))
        {
            throw new KnownException(
                "Nothing was changed. There would be no complete record of these policies on " +
                $"the console, so supply --{Constants.ArgumentNameOutputFile} <file> to save one.");
        }

        await new LegacyCheckinPolicyCleaner(client).ClearAsync(
            projectName,
            () => SaveRecord(outputPath, projectName, policies),
            cancellationToken);

        WriteLine($"Removed the legacy check-in policies from team project '{projectName}'.");
        WriteLine(string.Empty);
        WriteLine(
            "To put the policies back, open Team Explorer > Settings > Source Control > " +
            "Check-in Policy in Visual Studio and add them again, choosing the entries that " +
            "are NOT marked '(Obsolete)'.");
    }

    private void SaveRecord(string outputPath, string projectName, CheckinPolicySet policies)
    {
        if (outputPath.Length == 0)
        {
            return;
        }

        var record = CheckinPolicyReportFormatter.FormatRecord(
            Configuration.CollectionUrl, projectName, policies, DateTime.UtcNow);

        try
        {
            // CreateNew, so an earlier record is never overwritten
            using var stream = new FileStream(outputPath, FileMode.CreateNew);
            using var writer = new StreamWriter(stream);

            writer.Write(record);
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            throw new KnownException(
                $"Nothing was changed. Could not save the record to '{outputPath}': {ex.Message}");
        }

        WriteLine($"Saved a record of the policies to '{Path.GetFullPath(outputPath)}'.");
    }
}
