using System.CommandLine;
using System.Globalization;
using System.Text.Json;
using DevSweep.Cli.Output;
using DevSweep.Core.Cleaning;
using DevSweep.Core.Modules;
using DevSweep.Core.Platform.Quarantine;
using DevSweep.Core.Platform.Recycling;
using DevSweep.Core.Review;
using DevSweep.Core.Safety;
using DevSweep.Core.Scanning;

namespace DevSweep.Cli.Commands;

/// <summary>
/// <c>devsweep clean &lt;id&gt;... [--part name]... [--all-parts] [--action kind] [--json] [--confirm]</c> (P16): scans with exact
/// sizes, takes the named items (a finding id from <c>devsweep scan</c>, or a rule id for all its items), chooses their parts
/// (the ones ticked by default, the <c>--part</c> ones, or all of them) and shows what Review would do. Only with
/// <c>--confirm</c> does the real cleaner run, on exactly those parts; History records it as in the app.
/// </summary>
internal static class CleanCommand
{
    public static Command Create()
    {
        var ids = new Argument<string[]>("id") { Description = "Item ids from devsweep scan (chrome-cache:profiles), or rule ids (chrome-cache) for all their items.", Arity = ArgumentArity.OneOrMore };
        var part = new Option<string[]>("--part") { Description = "Clean only this part (a profile or project name, or its path). Repeatable. Default: the parts ticked by default." };
        var allParts = new Option<bool>("--all-parts") { Description = "Clean every part, including those not ticked by default." };
        var action = new Option<string?>("--action") { Description = "delete, trash or command (default: each item's first action)." };
        var confirm = new Option<bool>("--confirm") { Description = "Clean. Without it, only show what would happen." };
        var json = new Option<bool>("--json") { Description = "Print the plan (and outcomes) as JSON." };
        var projectRoot = new Option<string[]>("--project-root") { Description = "Look for idle projects here instead of the rules' default folders. Repeatable." };
        var rulesDir = new Option<string?>("--rules-dir") { Description = "Read user rule packs from this folder instead of %LOCALAPPDATA%\\DevSweep\\Rules (\"\" for none)." };

        var command = new Command("clean", "Clean items found by a scan, choosing their parts. Shows the plan; changes files only with --confirm.");
        command.Arguments.Add(ids);
        foreach (Option option in (Option[])[part, allParts, action, confirm, json, projectRoot, rulesDir])
        {
            command.Options.Add(option);
        }

        command.SetAction(parse => Run(
            parse.GetValue(ids) ?? [],
            parse.GetValue(part) ?? [],
            parse.GetValue(allParts),
            parse.GetValue(action),
            parse.GetValue(confirm),
            parse.GetValue(json),
            parse.GetValue(projectRoot) ?? [],
            parse.GetValue(rulesDir)));
        return command;
    }

    private static int Run(string[] ids, string[] parts, bool allParts, string? actionName, bool confirm, bool asJson, string[] projectRoots, string? rulesDir)
    {
        CleanActionKind? kind = null;
        if (actionName is not null)
        {
            if (!Enum.TryParse(actionName, ignoreCase: true, out CleanActionKind parsed) || parsed == CleanActionKind.Manual)
            {
                Console.Error.WriteLine($"devsweep: unknown action \"{actionName}\" (delete, trash or command)");
                return 2;
            }

            kind = parsed;
        }

        DevSweepEngine engine = EngineFactory.Create();
        List<string>? roots = projectRoots.Length == 0 ? null : projectRoots.Select(Path.GetFullPath).ToList();
        ScanResult scan = engine.ScanAsync(ScanCommand.Request(SizeMode.Exact, null, roots, rulesDir, null, asJson ? null : new ScanCommand.ConsoleProgress()))
            .GetAwaiter().GetResult();

        (IReadOnlyList<Finding> found, IReadOnlyList<string> missing) = FindingLookup.Find(scan.Findings, ids);
        PartChoice choice = PartSelection.Choose(found, parts, allParts);
        var problems = new List<string>(missing);
        problems.AddRange(choice.Problems);
        var plan = new List<PlannedAction>();
        foreach (Finding finding in found)
        {
            CleanAction? chosen = kind is null ? (finding.Actions.Count > 0 ? finding.Actions[0] : null) : finding.Actions.FirstOrDefault(a => a.Kind == kind);
            if (chosen is null)
            {
                problems.Add($"{finding.Title} ({finding.Id}) can't be cleaned with {(kind is null ? "any action" : actionName)}; its actions are {string.Join(", ", finding.Actions.Select(a => Name(a.Kind)))}.");
                continue;
            }

            plan.Add(new PlannedAction(finding, chosen, choice.For(finding)));
        }

        if (problems.Count > 0)
        {
            foreach (string problem in problems)
            {
                Console.Error.WriteLine($"devsweep: {problem}");
            }

            Console.Error.WriteLine("Nothing was changed.");
            return 2;
        }

        SafetyGuard guard = SafetyGuard.ForCurrentUser(devRoots: roots);
        var quarantine = new QuarantineStore();
        ReviewPlan review = new ReviewPlanner(new SystemReviewProbe(guard, new RecycleBin(), quarantine)).Prepare(plan);
        IReadOnlyList<ActionOutcome> outcomes = [];
        if (confirm && review.Runnable.Count > 0)
        {
            var cleaner = new Cleaner(guard, new HistoryStore(), quarantine, new RecycleBin(), new CleanerOptions { ExcludedFolders = engine.ExcludedFolders.Folders });
            outcomes = cleaner.RunAsync(review.Runnable, asJson ? null : new Progress<string>(t => Console.Error.WriteLine($"  cleaning {t}"))).GetAwaiter().GetResult();
        }

        if (asJson)
        {
            Console.Out.WriteLine(JsonSerializer.Serialize(CleanJson.From(review, outcomes, confirm), CliJsonContext.Default.CleanJson));
        }
        else
        {
            WriteText(Console.Out, review, outcomes, confirm);
        }

        bool blocked = review.Items.Any(i => !i.Skipped && i.Outcome == ReviewOutcome.Blocked);
        return blocked || outcomes.Any(o => !o.Succeeded) ? 1 : 0;
    }

    private static string Name(CleanActionKind kind) => kind switch
    {
        CleanActionKind.Delete => "delete",
        CleanActionKind.Trash => "trash",
        CleanActionKind.Command => "command",
        _ => "manual",
    };

    private static void WriteText(TextWriter output, ReviewPlan review, IReadOnlyList<ActionOutcome> outcomes, bool confirmed)
    {
        foreach (ReviewItem item in review.Items)
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{SizeText.Format(item.Bytes),10}  {item.Finding.Title}  [{item.Outcome} · {PartSelection.Summary(item.Finding, item.SelectedParts)}]"));
            output.WriteLine($"{string.Empty,10}  {(item.Skipped ? "Nothing chosen here, so nothing is cleaned." : item.Summary)}");
            foreach (string line in PartSelection.Lines(item.Finding, item.SelectedParts))
            {
                output.WriteLine($"{string.Empty,12}{line}");
            }

            foreach (string line in item.Blockers.Concat(item.Notes))
            {
                output.WriteLine($"{string.Empty,12}!! {line}");
            }

            if (!item.Skipped)
            {
                foreach (string line in item.Commands)
                {
                    output.WriteLine($"{string.Empty,12}-> {line}");
                }
            }
        }

        output.WriteLine();
        if (!confirmed)
        {
            output.WriteLine(review.Runnable.Count == 0
                ? "Nothing here can be cleaned now. Nothing was changed."
                : $"Nothing was changed. Run the same command with --confirm to clean {review.Runnable.Count} item{(review.Runnable.Count == 1 ? "" : "s")}.");
            return;
        }

        foreach (ActionOutcome outcome in outcomes)
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{(outcome.Succeeded ? "done" : "failed"),-7} {outcome.Finding.Title}: {outcome.Message}{(outcome.HistoryId is { } id ? $" (History {id})" : string.Empty)}"));
        }

        long freed = outcomes.Sum(o => o.Freed);
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Freed {SizeText.Format(freed)}."));
    }
}
