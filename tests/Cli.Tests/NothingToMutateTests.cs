using Mutato;
using Mutato.Cli;
using Mutato.Cli.Setup;

namespace Cli.Tests;

/// <summary>
/// A build that leaves no mutants stops the run before the baseline: a library whose every source file carries an
/// <c>&lt;auto-generated&gt;</c> header needs no coverage pass. The reason names the flag when
/// generated files the run's scope would have mutated were skipped, and only then, and says what the code itself
/// excluded: <c>[ExcludeFromCodeCoverage]</c>, <c>ignore-methods</c> and invariant calls. The run still writes its
/// HTML report, so the last run's can't be read as this one's.
/// </summary>
public class NothingToMutateTests
{
    private const string LastRun = "the last run's report";

    private readonly string dir = Directory.CreateTempSubdirectory("mutato-nothing-to-mutate-").FullName;

    [After(Test)]
    public void DeleteDir() => Directory.Delete(dir, recursive: true);

    [Test]
    public async Task Skipped_generated_files_name_the_flag()
    {
        await Assert.That(RunScope.NothingToMutateWhy(1, "all types")).IsEqualTo(
            "no mutants in all types after skipping 1 generated file(s): pass --include-generated to mutate them");
    }

    [Test]
    public async Task Without_a_skip_the_scope_is_the_reason()
    {
        await Assert.That(RunScope.NothingToMutateWhy(0, "Widget*.cs")).IsEqualTo("no mutants in Widget*.cs");
    }

    [Test]
    public async Task Excluded_code_is_the_reason_when_the_code_left_none()
    {
        await Assert.That(RunScope.NothingToMutateWhy(0, "all types", "20 types excluded by [ExcludeFromCodeCoverage]"))
            .IsEqualTo("no mutants in all types: 20 types excluded by [ExcludeFromCodeCoverage]");
        await Assert.That(RunScope.NothingToMutateWhy(1, "all types", "2 types excluded by [ExcludeFromCodeCoverage]"))
            .IsEqualTo("no mutants in all types after skipping 1 generated file(s): pass --include-generated to mutate "
                + "them; 2 types excluded by [ExcludeFromCodeCoverage]");
    }

    [Test]
    public async Task Every_target_s_skip_counts_once()
    {
        GeneratedSkip[] skipped =
        [
            new(["/r/a/A.cs"], 1),
            new([], 3),
            new(["/r/b/B.cs", "/r/b/C.cs"], 2),
            new(["/r/a/A.cs"], 1),
        ];

        await Assert.That(RunScope.GeneratedInScope(skipped, files: null, excludeFiles: null, changed: null)).IsEqualTo(
            3);
    }

    [Test]
    public async Task A_generated_file_outside_files_is_no_reason()
    {
        GeneratedSkip[] skipped = [new(["/r/src/Widgets.g.cs"], 3)];

        await Assert.That(RunScope.GeneratedInScope(skipped, "**/NoSuchFile.cs", null, null)).IsEqualTo(0);
        await Assert.That(RunScope.GeneratedInScope(skipped, "Widgets*.cs", null, null)).IsEqualTo(1);
    }

    [Test]
    public async Task A_generated_file_exclude_files_leaves_out_is_no_reason()
    {
        GeneratedSkip[] skipped = [new(["/r/src/Widgets.g.cs", "/r/src/Db/QueriesDbGen.cs"], 3)];

        await Assert.That(RunScope.GeneratedInScope(skipped, null, "**/*DbGen.cs", null)).IsEqualTo(1);
        await Assert.That(RunScope.GeneratedInScope(skipped, "*.cs", "Db/*.cs", null)).IsEqualTo(1);
    }

    [Test]
    public async Task Under_since_only_changed_generated_files_count()
    {
        GeneratedSkip[] skipped = [new(["/r/src/A.g.cs", "/r/src/B.g.cs"], 4)];

        await Assert.That(RunScope.GeneratedInScope(skipped, null, null, ["/r/src/B.g.cs", "/r/src/Calc.cs"]))
            .IsEqualTo(1);
        await Assert.That(RunScope.GeneratedInScope(skipped, null, null, ["/r/src/Calc.cs"])).IsEqualTo(0);
    }

    [Test]
    public async Task The_html_report_replaces_the_last_run_s_and_says_why_it_is_empty()
    {
        var html = LastReport();

        var exit = RunScope.WriteEmptyReport(Plan(html), "no mutants in Widget*.cs", []);

        await Assert.That(exit).IsEqualTo(0);
        using var payload = ScoreSummaryTests.Payload(File.ReadAllText(html));
        await Assert.That(payload.RootElement.GetProperty("nothingToMutate").GetBoolean()).IsTrue();
        await Assert.That(payload.RootElement.GetProperty("noScore").GetString()).IsEqualTo("no mutants in Widget*.cs");
    }

    [Test]
    public async Task The_html_report_says_when_comments_disabled_every_mutant()
    {
        var html = LastReport();
        var disabled = new Mutant
        {
            Id = 1,
            DeclaringType = "Widget",
            MethodName = "Area",
            Operator = "Arithmetic",
            Symbol = "+ -> -",
            Replacement = "a - b",
            Disabled = "not worth a test",
        };

        RunScope.WriteEmptyReport(Plan(html), "no mutants in Widget*.cs", [disabled]);

        using var payload = ScoreSummaryTests.Payload(File.ReadAllText(html));
        await Assert.That(payload.RootElement.GetProperty("noScore").GetString())
            .IsEqualTo("every mutant in scope is disabled by a comment, so none ran");
    }

    [Test]
    public async Task No_html_writes_no_report()
    {
        var html = LastReport();

        RunScope.WriteEmptyReport(Plan(html) with { NoHtml = true }, "no mutants in Widget*.cs", []);

        await Assert.That(File.ReadAllText(html)).IsEqualTo(LastRun);
    }

    private string LastReport()
    {
        var html = Path.Combine(dir, "report.html");
        File.WriteAllText(html, LastRun);
        return html;
    }

    private RunPlan Plan(string html) =>
        OverlappedRecheckTests.Plan(dir, Path.Combine(dir, "Widgets.Tests.dll"), Path.Combine(dir, "Widgets.csproj"),
            TimeProvider.System) with
        { Html = html, NoHtml = false };
}
