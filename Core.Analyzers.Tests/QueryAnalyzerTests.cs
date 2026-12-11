// This file is part of SqlQueryBuilderAot.

namespace Core.Analyzers.Tests;

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using SqlQueryBuilderAot;

/// <summary>
/// Verifies query analyzer diagnostics and conservative behavior.
/// </summary>
public sealed class QueryAnalyzerTests
{
    /// <summary>Rejects property accesses as typed projections regardless of their return type.</summary>
    /// <param name="query">The query expression.</param>
    /// <param name="expectedId">The expected diagnostic identifier.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("q.CreateSelect<User>().Select(x => x.Id)", "SQLAOT003")]
    [Arguments("q.CreateSelect<User>().Select(x => x.Name)", "SQLAOT003")]
    [Arguments("q.CreateSelect<User>().Select(x => x.Whatever)", "SQLAOT003")]
    [Arguments("q.CreateSelect<User>().Select(x => (x.Whatever))", "SQLAOT003")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id])", "")]
    [Arguments("q.CreateSelect<User>().Select(x => new { x.Id })", "")]
    [Arguments("q.CreateSelect<User>().Select(x => new Result { Value = x.Id })", "")]
    public async Task PropertyAccessRequiresColumnSelectionSyntax(string query, string expectedId)
    {
        var diagnostics = await Analyze(query);
        await Assert.That(string.Join(",", diagnostics.Select(diagnostic => diagnostic.Id))).IsEqualTo(expectedId);
        if (expectedId.Length != 0)
        {
            var diagnostic = diagnostics.Single();
            await Assert.That(diagnostic.Severity).IsEqualTo(DiagnosticSeverity.Error);
            await Assert.That(diagnostic.GetMessage().Contains("Select([x => x.Property])")).IsTrue();
        }
    }

    /// <summary>Accepts the string concatenation forms supported by the runtime projection parser.</summary>
    /// <param name="query">The consumer query.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = string.Concat(x.Name, \"!\") }).Build()")]
    [Arguments("string suffix = \"!\"; q.CreateSelect<User>().Select(x => new { Value = x.Name + suffix }).Build()")]
    [Arguments("string suffix = \"!\"; q.CreateSelect<User>().Select(x => string.Concat(new[] { x.Name, suffix, \"?\" }), \"Label\").Build()")]
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = string.Concat(new string[] { }) }).Build()")]
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = string.Concat(new string[] { x.Name }) }).Build()")]
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = string.Concat(x.Name, (string)null) }).Build()")]
    public async Task SupportedStringProjectionsAreAccepted(string query)
    {
        await Assert.That(string.Join("\n", await Analyze(query))).IsEqualTo(string.Empty);
    }

    /// <summary>Accepts DateTimeOffset date parts and date addition supported by the runtime parser.</summary>
    /// <param name="query">The consumer query.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = x.Stamp.Year }).Build()")]
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = x.Stamp.AddDays(1).Month }).Build()")]
    [Arguments("q.CreateSelect<User>().Select(x => x.Stamp.AddMonths(1), \"NextStamp\").Build()")]
    public async Task SupportedDateTimeOffsetProjectionsAreAccepted(string query)
    {
        await Assert.That(string.Join("\n", await Analyze(query))).IsEqualTo(string.Empty);
    }

    /// <summary>Accepts arithmetic nested within other supported projection expressions.</summary>
    /// <param name="query">The consumer query.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = (x.Optional + 1) ?? 0 }).Build()")]
    [Arguments("q.CreateSelect<User>().Select(x => new Result { Value = x.Id > 0 ? x.Id + 1 : x.Id - 1 }).Build()")]
    [Arguments("q.CreateSelect<User>().Select(x => Math.Abs((long)(x.Id + 1)), \"Value\").Build()")]
    public async Task SupportedNestedArithmeticProjectionsAreAccepted(string query)
    {
        await Assert.That(string.Join("\n", await Analyze(query))).IsEqualTo(string.Empty);
    }

    /// <summary>Preserves rejection of concatenation forms that the runtime cannot translate.</summary>
    /// <param name="query">The consumer query.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = string.Concat(x.Name, x.Id) }).Build()")]
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = string.Concat((object)x.Name) }).Build()")]
    [Arguments("var values = new[] { \"!\" }; q.CreateSelect<User>().Select(x => new { Value = string.Concat(values) }).Build()")]
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = string.Concat(x.Name, Other.Text()) }).Build()")]
    [Arguments("var options = new { Suffix = \"!\" }; q.CreateSelect<User>().Select(x => new { Value = x.Name + options.Suffix }).Build()")]
    public async Task UnsupportedStringProjectionsAreRejected(string query)
    {
        var diagnostic = (await Analyze(query)).Single();
        await Assert.That(diagnostic.Id).IsEqualTo("SQLAOT003");
        await Assert.That(diagnostic.Severity).IsEqualTo(DiagnosticSeverity.Error);
    }

    /// <summary>Checks joined selectors accept direct properties but reject nested properties.</summary>
    /// <param name="query">The query expression.</param>
    /// <param name="expectedId">The expected diagnostic identifier.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Left, (x, y) => x.Id == y.Id).Where(x => x.Right.Id, WhereOperator.Equal, 10)", "")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Left, (x, y) => x.Id == y.Id).Where(x => x.Left.Name, WhereOperator.Equal, \"Ada\")", "")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Left, (x, y) => x.Id == y.Id).Where(x => x.Left.Name.Length, WhereOperator.Equal, 3)", "SQLAOT009")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Join<Department>(JoinType.Left, (x, y) => x.Id == y.Id).As((user, department) => new { User = user, Department = department }).Where(x => x.Department.Id, WhereOperator.Equal, 1).Build()", "")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Left, (x, y) => x.Id == y.Id).As((user, department) => new { User = user, Department = department }).Where(x => x.User.Name.Length, WhereOperator.Equal, 3)", "SQLAOT009")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Left, (x, y) => x.Id == y.Id).As((user, department) => new { User = user, Department = department }).Where(x => x.User.Hidden, WhereOperator.Equal, 1)", "SQLAOT001")]
    public async Task JoinedSelectorsRecognizeOnlyDirectSideProperties(string query, string expectedId)
    {
        var diagnostics = await Analyze(query);
        await Assert.That(string.Join(",", diagnostics.Select(diagnostic => diagnostic.Id))).IsEqualTo(expectedId);
    }

    /// <summary>Warns when an inline model expression traverses a related object rather than using an explicit join.</summary>
    /// <param name="query">The consumer query.</param>
    /// <param name="access">The nested access to highlight.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("q.CreateSelect<User>().Select([x => x.Whatever.Value])", "x.Whatever.Value")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Other.Value])", "x.Other.Value")]
    [Arguments("q.CreateSelect<User>().Select(x => new { x.Whatever.Value })", "x.Whatever.Value")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => (x.Whatever).Value > 1)", "(x.Whatever).Value")]
    [Arguments("q.CreateUpdate<User>().Set(x => x.Name, \"Ada\").Where(x => x.Whatever.Value > 1)", "x.Whatever.Value")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Left, (x, y) => x.Whatever.Value == y.Id)", "x.Whatever.Value")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Left, (x, y) => x.Id == y.Id).Where(x => x.Left.Whatever.Value > 1)", "x.Left.Whatever.Value")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Left, (x, y) => x.Id == y.Id).As((user, department) => new { User = user, Department = department }).Where(x => x.User.Whatever.Value > 1)", "x.User.Whatever.Value")]
    public async Task NestedModelAccessWarnsAboutExplicitJoins(string query, string access)
    {
        var warnings = (await Analyze(query)).Where(diagnostic => diagnostic.Id == "SQLAOT018").ToArray();
        await Assert.That(warnings.Length).IsEqualTo(1);
        await Assert.That(warnings[0].Severity).IsEqualTo(DiagnosticSeverity.Warning);
        await Assert.That(warnings[0].GetMessage()).Contains("join the related model explicitly");
        await Assert.That(warnings[0].Location.SourceTree!.GetText().ToString(warnings[0].Location.SourceSpan)).IsEqualTo(access);
    }

    /// <summary>Does not confuse scalar members, captured objects, or explicit join sides with navigation.</summary>
    /// <param name="query">The consumer query.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("q.CreateSelect<User>().Select(x => new { x.Name.Length, x.CreatedAt.Year, Value = x.Optional.Value })")]
    [Arguments("var options = new Result { Value = 2 }; q.CreateSelect<User>().Select([x => x.Id]).Where(x => x.Id > options.Value)")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Left, (x, y) => x.Id == y.Id).Where(x => x.Right.Id > 1)")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Left, (x, y) => x.Id == y.Id).As((user, department) => new { User = user, Department = department }).Where(x => x.Department.Id > 1)")]
    public async Task NestedModelWarningExcludesNonNavigationAccess(string query)
    {
        var warnings = (await Analyze(query)).Where(diagnostic => diagnostic.Id == "SQLAOT018").ToArray();
        await Assert.That(warnings.Length).IsEqualTo(0);
    }

    /// <summary>Checks membership expression predicates compile without unrelated analyzer diagnostics.</summary>
    /// <param name="query">The query expression.</param>
    /// <param name="parameter">The captured collection parameter.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => System.Linq.Enumerable.Contains(ids, x.Id)).Build()", "int[] ids")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => ids.Contains(x.Id)).Build()", "System.Collections.Generic.List<int> ids")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => new[] { 1, 2 }.Contains(x.Id)).Build()", "int[] ids")]
    [Arguments("q.CreateUpdate<User>().Set(x => x.Name, \"Ada\").Where(x => ids.Contains(x.Id)).Build()", "int[] ids")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Join<Department>(JoinType.Left, (x, y) => x.Id == y.Id).Where(x => ids.Contains(x.Right.Id)).Build()", "int[] ids")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => ids.Contains(x.Id)).Build()", "System.Collections.Generic.HashSet<int> ids")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => ids.Contains(x.Id)).Build()", "System.Collections.Generic.ICollection<int> ids")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => ids.Contains(x.Id)).Build()", "System.Collections.Generic.ISet<int> ids")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => !ids.Contains(x.Optional)).Build()", "int?[] ids")]
    public async Task CollectionContainsPredicatesAreAccepted(string query, string parameter)
    {
        var diagnostics = await Analyze(query, parameter);
        await Assert.That(string.Join("\n", diagnostics)).IsEqualTo(string.Empty);
    }

    /// <summary>Checks expanded predicate syntax compiles without unrelated diagnostics.</summary>
    /// <param name="query">The query expression.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => x.IsActive && !x.Optional.HasValue).Build()")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => !new[] { 1, 2 }.Contains(x.Id)).Build()")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => (x.Name ?? \"\").StartsWith(\"A%_\") && !x.Name.Contains(\"x\")).Build()")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => x.Id + 10 > (x.Optional ?? 2)).Build()")]
    [Arguments("var options = new { UserId = 2 }; q.CreateUpdate<User>().Set(x => x.Name, \"Ada\").Where(x => x.Id == options.UserId && !x.IsActive).Build()")]
    [Arguments("q.CreateDelete<User>().Where(x => x.Optional.HasValue && x.Optional.Value > 1).Build()")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => x.Name.Length > 1 && x.CreatedAt.Year == 2024).Build()")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => Math.Abs(x.Id - 3) == 1 && Math.Pow(x.Id, 2) > 4).Build()")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => x.Name.ToLowerInvariant().Trim() == \"ada\" && x.Name.Substring(1, 2) == \"da\").Build()")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => string.Equals(x.Name, \"Ada\", StringComparison.OrdinalIgnoreCase)).Build()")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => x.IsActive ? x.Id > 1 : x.Id < 2).Build()")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => x.Name.StartsWith(\"A\", StringComparison.Ordinal)).Build()")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => EF.Functions.Like(x.Name, \"A%\", \"!\")).Build()")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => EF.Functions.Like(x.Name, \"A%\")).Build()")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => (long)x.Id > 2L).Build()")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => x.Name.Equals(\"Ada\", StringComparison.Ordinal)).Build()")]
    public async Task ExpandedPredicatesAreAccepted(string query)
    {
        var diagnostics = await Analyze(query);
        await Assert.That(string.Join("\n", diagnostics)).IsEqualTo(string.Empty);
    }

    /// <summary>Reports unsupported predicate operations at the expression that cannot be translated.</summary>
    /// <param name="query">The consumer query.</param>
    /// <param name="unsupported">The expected diagnostic source text.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => Other.Check(x.Id)).Build()", "Other.Check(x.Id)")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => Other.Compute(x.Id) > 0).Build()", "Other.Compute(x.Id)")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => x.Id > Other.Compute(1)).Build()", "Other.Compute(1)")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => x.Name.Contains(Other.Text())).Build()", "Other.Text()")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => x.IsActive && (x.Id > 0 || Other.Check(x.Id))).Build()", "Other.Check(x.Id)")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => x.Name.Substring(-1, 2) == \"2\").Build()", "-1")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => x.Whatever.Value > 1).Build()", "x.Whatever.Value")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => x.Id % 2 == 0).Build()", "x.Id % 2")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => -x.Id > 1).Build()", "-x.Id")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => x.Name.StartsWith(\"A\", StringComparison.CurrentCulture)).Build()", "x.Name.StartsWith(\"A\", StringComparison.CurrentCulture)")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => string.Equals(x.Name, \"Ada\", StringComparison.CurrentCulture)).Build()", "string.Equals(x.Name, \"Ada\", StringComparison.CurrentCulture)")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => EF.Functions.Like(x.Name, \"A%\", \"!!\")).Build()", "EF.Functions.Like(x.Name, \"A%\", \"!!\")")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => x.Name.Substring(-1) == \"a\").Build()", "-1")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => x.Name.Substring(x.Id) == \"a\").Build()", "x.Id")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => (short)x.Id > 1).Build()", "(short)x.Id")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => x.Name == \"a\" ? x.Id > 0 : x.Id < 0).Build()", "x.Name == \"a\"")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => Math.Abs(Other.Compute(x.Id)) > 1).Build()", "Other.Compute(x.Id)")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => new[] { Other.Compute(1) }.Contains(x.Id)).Build()", "Other.Compute(1)")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => new[] { 1, 2 }.Contains(x.Id + 1)).Build()", "x.Id + 1")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => Enumerable.Contains(new[] { 1, 2 }, x.Id, null)).Build()", "Enumerable.Contains(new[] { 1, 2 }, x.Id, null)")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => x.Id < DateTime.Now.Day).Build()", "DateTime.Now")]
    [Arguments("var fake = new FakeCollection(); q.CreateSelect<User>().Select([x => x.Id]).Where(x => fake.Contains(x.Id)).Build()", "fake.Contains(x.Id)")]
    [Arguments("Func<int, bool> check = Other.Check; q.CreateSelect<User>().Select([x => x.Id]).Where(x => check(x.Id)).Build()", "check(x.Id)")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => x.Number > 1).Build()", "x.Number > 1")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => (int)x.Number == 1).Build()", "(int)x.Number")]
    [Arguments("q.CreateUpdate<User>().Set(x => x.Name, \"Ada\").Where(x => Other.Check(x.Id)).Build()", "Other.Check(x.Id)")]
    [Arguments("q.CreateDelete<User>().Where(x => Other.Check(x.Id)).Build()", "Other.Check(x.Id)")]
    [Arguments("q.CreateSelect<User>().Select(x => new { x.Id }).Where(x => Other.Check(x.Id)).Build()", "Other.Check(x.Id)")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(g => g.Where(x => Other.Check(x.Id))).Build()", "Other.Check(x.Id)")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => x.Id > 0).AndWhere(x => Other.Check(x.Id)).Build()", "Other.Check(x.Id)")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => x.Id > 0).OrWhere(x => Other.Check(x.Id)).Build()", "Other.Check(x.Id)")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Join<Department>(JoinType.Left, (x, y) => x.Id == y.Id).Where(x => Other.Check(x.Right.Id)).Build()", "Other.Check(x.Right.Id)")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Join<Department>(JoinType.Left, (x, y) => x.Id == y.Id).As((user, department) => new { User = user, Department = department }).Where(x => Other.Check(x.Department.Id)).Build()", "Other.Check(x.Department.Id)")]
    public async Task ReportsUnsupportedPredicateExpressions(string query, string unsupported)
    {
        var diagnostics = await Analyze(query);
        var errors = diagnostics.Where(diagnostic => diagnostic.Id != "SQLAOT018").ToArray();
        await Assert.That(errors.Length).IsEqualTo(1);
        var diagnostic = errors.Single();
        await Assert.That(diagnostic.Id).IsEqualTo("SQLAOT013");
        await Assert.That(diagnostic.Severity).IsEqualTo(DiagnosticSeverity.Error);
        await Assert.That(diagnostic.Location.SourceTree!.GetText().ToString(diagnostic.Location.SourceSpan)).IsEqualTo(unsupported);
    }

    /// <summary>Checks supported predicate grammar and pre-evaluated external calls remain valid.</summary>
    /// <param name="query">The consumer query.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("var minimum = Other.Compute(1); q.CreateSelect<User>().Select([x => x.Id]).Where(x => x.Id > minimum).Build()")]
    [Arguments("var options = new Result { Value = 2 }; q.CreateSelect<User>().Select([x => x.Id]).Where(x => x.Id > options.Value).Build()")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => !x.Optional.HasValue || x.Optional.HasValue == false).Build()")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => (x.Optional + 1).Value > 1).Build()")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => x.Id + 1 > (x.Optional ?? 2)).Build()")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => x.Name.Length == 2).Build()")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => x.Name.Length > 1).Build()")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => x.Name.Substring(0, 2) == \"2\").Build()")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => x.Name.Substring(1, 2) == \"lp\").Build()")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => (x.NullableName ?? \"\").Contains(\"A\") == x.IsActive).Build()")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Join<Department>(JoinType.Left, (x, y) => x.Id == y.Id).As((user, department) => new { User = user, Department = department }).Where(x => x.User.Id + 1 > x.Department.Id).Build()")]
    [Arguments("var enabled = Other.Check(1); q.CreateSelect<User>().Select([x => x.Id]).Where(x => enabled).Build()")]
    public async Task PredicateAnalysisAcceptsSupportedExpressions(string query)
    {
        var diagnostics = await Analyze(query);
        await Assert.That(string.Join("\n", diagnostics)).IsEqualTo(string.Empty);
    }

    /// <summary>Checks the expression grammar shared by scalar projections and predicates.</summary>
    /// <param name="query">The consumer query.</param>
    /// <returns>The asynchronous test result.</returns>
    [Test]
    [Arguments("var multiplier = 1.2m; q.CreateSelect<User>().Select(x => new { Value = x.Price * multiplier })")]
    [Arguments("bool enabled = true; q.CreateSelect<User>().Select(x => new { Value = enabled && x.IsActive && !(x.Optional > 10) ? x.Price : 0m })")]
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = x.Optional.GetValueOrDefault(7), Present = x.Optional.HasValue, Equal = x.Optional == null ? 1 : 0 })")]
    [Arguments("var digits = 2; var mode = MidpointRounding.ToEven; q.CreateSelect<User>().Select(x => new { Value = Math.Round(x.Price, digits, mode), Floor = Math.Floor(x.Price), Ceiling = Math.Ceiling(x.Price), Truncate = Math.Truncate(x.Price) })")]
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = (x.Id & 4) ^ -1, Inverted = ~x.Id, Wide = ~((long)x.Id), Nullable = x.Optional | 4 })")]
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = x.Name.Replace(\"-\", string.Empty), Char = x.Name.Replace('-', ' ') })")]
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = x.CreatedAt.AddHours(1.5).AddMinutes(-2).AddSeconds(3), Offset = x.Stamp.AddHours(1) })")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => (x.Id & 4) != 0 && x.Optional.GetValueOrDefault(7) > 3 && Math.Round(x.Price, 1) > 0m && x.Name.Replace(\"-\", \"\") == \"Ada\").Build()")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => x.CreatedAt.AddMinutes(1.5) > x.CreatedAt).Build()")]
    public async Task ExtendedScalarExpressionsAreAccepted(string query)
    {
        await Assert.That(string.Join("\n", await Analyze(query))).IsEqualTo(string.Empty);
    }

    /// <summary>Rejects unsafe captures, invalid overloads, and unsupported rounding policies.</summary>
    /// <param name="query">The consumer query.</param>
    /// <param name="expectedId">The expected diagnostic.</param>
    /// <returns>The asynchronous test result.</returns>
    [Test]
    [Arguments("var value = new Result(); q.CreateSelect<User>().Select(x => new { Value = x.Price * value.Value })", "SQLAOT003")]
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = Math.Round(x.Price, 29) })", "SQLAOT003")]
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = Math.Round(x.Price, MidpointRounding.ToZero) })", "SQLAOT003")]
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = x.Name.Replace(\"\", \"x\") })", "SQLAOT003")]
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = x.Name.Replace(\"a\", \"b\", StringComparison.Ordinal) })", "SQLAOT003")]
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = x.Number > 1 ? 1 : 0 })", "SQLAOT003")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => Math.Round(x.Price, -1) > 0m).Build()", "SQLAOT013")]
    public async Task InvalidExtendedScalarExpressionsAreRejected(string query, string expectedId)
    {
        await Assert.That(string.Join(",", (await Analyze(query)).Select(diagnostic => diagnostic.Id))).IsEqualTo(expectedId);
    }

    /// <summary>Leaves externally supplied expression trees to the runtime parser.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PredicateAnalysisLeavesUnknownExpressionTreesToRuntime()
    {
        var diagnostics = await Analyze(
            "q.CreateSelect<User>().Select([x => x.Id]).Where(predicate).Build()",
            "System.Linq.Expressions.Expression<Func<User, bool>> predicate");
        await Assert.That(string.Join("\n", diagnostics)).IsEqualTo(string.Empty);
    }

    /// <summary>Checks null-forgiving syntax is transparent without bypassing query validation.</summary>
    /// <param name="query">The query expression.</param>
    /// <param name="expectedId">The expected diagnostic identifier.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("q.CreateSelect<User>().Select([x => x.NullableName!]).Build()", "")]
    [Arguments("q.CreateSelect<User>().Select(x => new { Name = (x.NullableName!) }).Build()", "")]
    [Arguments("q.CreateSelect<User>().Select(x => x.NullableName!, \"Name\").Build()", "")]
    [Arguments("q.CreateSelect<User>().Select(x => x.NullableName!.Length, \"Length\").Build()", "")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => x.NullableName!, WhereOperator.Equal, \"Ada\").Build()", "")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => x.NullableName!.Contains(\"A\"), WhereOperator.Equal, true).Build()", "")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Where(x => x.NullableName! == null || x.Optional! > 1).Build()", "")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).OrderBy(x => x.NullableName!).Build()", "")]
    [Arguments("q.CreateSelect<User>().Select([x => x.NullableName!]).GroupBy(x => x.NullableName!).Build()", "")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Join<Department>(JoinType.Left, (x, y) => x.Optional! == (int?)y.Id).Build()", "")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Join<Department>(JoinType.Left, (x, y) => x.Key == y.Key).Build()", "")]
    [Arguments("q.CreateSelect<User>().Select(x => x.Whatever!)", "SQLAOT003")]
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = x.Whatever!.Value }).Build()", "SQLAOT018,SQLAOT003")]
    [Arguments("q.CreateSelect<User>().Select(x => x.NullableName!.Substring((-1)!), \"Name\").Build()", "SQLAOT003")]
    [Arguments("q.CreateSelect<User>().Select(x => !x.IsActive, \"Active\").Build()", "")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Hidden!, WhereOperator.Equal, 1)", "SQLAOT001")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).GroupBy(x => x.NullableName!).Build()", "SQLAOT005")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Join<Department>(JoinType.Left, (x, y) => x.Optional! == (int?)x.Id).Build()", "SQLAOT006")]
    public async Task NullForgivingSelectorsPreserveValidation(string query, string expectedId)
    {
        var diagnostics = await Analyze(query);
        await Assert.That(string.Join(",", diagnostics.Select(diagnostic => diagnostic.Id))).IsEqualTo(expectedId);
    }

    /// <summary>
    /// Checks that statically invalid queries produce the expected diagnostic.
    /// </summary>
    /// <param name="query">The query expression to analyze.</param>
    /// <param name="expectedId">The expected diagnostic identifier.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id, WhereOperator.GreaterThan, DBNull.Value)", "SQLAOT002")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id, WhereOperator.Between, 1, DBNull.Value)", "SQLAOT002")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id, WhereOperator.Between, DBNull.Value, 2)", "SQLAOT002")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id, WhereOperator.Equal, 1, DBNull.Value)", "SQLAOT002")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id, WhereOperator.In, new object[] { 1, DBNull.Value })", "SQLAOT002")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id, WhereOperator.In, (object[])[])", "SQLAOT002")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id, WhereOperator.In, (object[])[1, null])", "SQLAOT002")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id, WhereOperator.In, (object[])[1, DBNull.Value])", "SQLAOT002")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id, WhereOperator.In, System.Linq.Enumerable.Empty<int>())", "SQLAOT002")]
    [Arguments("q.CreateInsert<User>().Columns()", "SQLAOT009")]
    [Arguments("q.CreateInsert().Into(\"Users\").Value(\"Name\", \"Ada\").Returning()", "SQLAOT007")]
    [Arguments("q.CreateUpdate<User>().Set(x => x.Name, \"Ada\").AllowAllRows().Returning(x => x.Id, x => x.Id)", "SQLAOT007")]
    [Arguments("q.CreateDelete<User>().AllowAllRows().Returning(x => x.Name.Length)", "SQLAOT007")]
    [Arguments("q.CreateDelete<User>().AllowAllRows().Returning(x => x.Id + 1)", "SQLAOT007")]
    [Arguments("q.CreateDelete().From(\"Users\").AllowAllRows().Returning(\"Id\").Returning(\"Name\", \"Id\")", "SQLAOT007")]
    [Arguments("q.CreateDelete().From(\"Users\").AllowAllRows().Returning(\"Id\", \" \")", "SQLAOT007")]
    [Arguments("q.CreateDelete().From(\"Users\").AllowAllRows().Returning(new string[0])", "SQLAOT007")]
    [Arguments("q.CreateDelete().From(\"Users\").AllowAllRows().Returning(Array.Empty<string>())", "SQLAOT007")]
    [Arguments("q.CreateDelete().From(\"Users\").AllowAllRows().Returning((string[])null)", "SQLAOT007")]
    [Arguments("q.CreateDelete().From(\"Users\").AllowAllRows().Returning([\"Id\", \"Id\"])", "SQLAOT007")]
    [Arguments("q.CreateDelete<User>().AllowAllRows().Returning(x => x.Name).Returning(x => x.Name)", "SQLAOT007")]
    [Arguments("q.CreateDelete<User>().AllowAllRows().Returning(x => x.Name, x => x.DisplayName)", "SQLAOT007")]
    [Arguments("q.CreateDelete<User>().AllowAllRows().Returning(x => x.Hidden)", "SQLAOT001")]
    [Arguments("q.CreateSelect<User>().Select(x => x.Hidden, x => x.Id)", "SQLAOT001")]
    [Arguments("q.CreateDelete().From(\"Users\").AllowAllRows().Returning(\"Id\", \"Id\").Returning(\"Name\")", "SQLAOT007")]
    [Arguments("new SqlQueryBuilder(new MySqlDialect(), new NoCacheQueryCache(), new NoCacheMetadataCache()).CreateUpdate<User>().Set(x => x.Name, \"Ada\").AllowAllRows().Returning(x => x.Id)", "SQLAOT007")]
    [Arguments("new SqlQueryBuilder(new MySqlDialect(), new NoCacheQueryCache(), new NoCacheMetadataCache()).CreateDelete<User>().AllowAllRows().Returning(x => x.Id)", "SQLAOT007")]
    [Arguments("new SqlQueryBuilder(new MySqlDialect(), new NoCacheQueryCache(), new NoCacheMetadataCache()).CreateInsert<User>().Value(x => x.Name, \"Ada\").Returning(x => x.Id)", "SQLAOT007")]
    [Arguments("new SqlQueryBuilder(new MySqlDialect(), new NoCacheQueryCache(), new NoCacheMetadataCache()).CreateInsert<User>().Value(x => x.Id, 1).OnDuplicateKeyUpdate().Set(x => x.Name, \"Ada\").Returning(x => x.Id)", "SQLAOT007")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Hidden, WhereOperator.Equal, 1)", "SQLAOT001")]
    [Arguments("q.CreateSelect<User>().OrderByDescending(x => x.Hidden)", "SQLAOT001")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Name.Length, WhereOperator.Equal, 1)", "")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Name.StartsWith(\"A\"), WhereOperator.Equal, true)", "")]
    [Arguments("q.CreateSelect<User>().OrderByDescending(x => x.Name.ToUpper())", "")]
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = x.CreatedAt.AddMonths(1).Year })", "")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Hidden])", "SQLAOT001")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id, WhereOperator.In, new int[0])", "SQLAOT002")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id, WhereOperator.In, new object[2])", "SQLAOT002")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id, WhereOperator.In, new int?[2])", "SQLAOT002")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id, WhereOperator.In, Array.Empty<int>())", "SQLAOT002")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id, WhereOperator.In, 3)", "SQLAOT002")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Name, WhereOperator.In, new string[] { \"Ada\", null })", "SQLAOT002")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id, (WhereOperator)999, 1)", "SQLAOT002")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id, WhereOperator.Equal, 1, 2)", "SQLAOT002")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id, WhereOperator.In)", "SQLAOT002")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id, WhereOperator.IsNull, 1)", "SQLAOT002")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id, WhereOperator.IsNotNull, 1)", "SQLAOT002")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id, WhereOperator.Between, 1)", "SQLAOT002")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id, WhereOperator.Between, null, 2)", "SQLAOT002")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id, WhereOperator.GreaterThan, null)", "SQLAOT002")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Name, WhereOperator.Like, 12)", "SQLAOT002")]
    [Arguments("q.CreateSelect().From(\"Users\").WhereColumns(\"Id\", WhereOperator.In, \"Id\")", "SQLAOT002")]
    [Arguments("q.CreateSelect<User>().WhereSubquery<User>(x => x.Id, WhereOperator.In, s => s.Select([x => x.Id]))", "SQLAOT002")]
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = Math.Abs(x.Id) })", "SQLAOT003")]
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = x.Id % -1 })", "SQLAOT003")]
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = -x.Id })", "SQLAOT003")]
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = (short)x.Id })", "SQLAOT003")]
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = x.Name.ToUpper() })", "")]
    [Arguments("q.CreateSelect<User>().Select(x => x.Id % 0, \"Value\")", "SQLAOT003")]
    [Arguments("q.CreateSelect<User>().Select(x => new Result { Value = x.Name.Length })", "")]
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = x.Name == \"Ada\" ? 1 : 0 })", "SQLAOT003")]
    [Arguments("q.CreateSelect<User>().Select(x => new { })", "SQLAOT003")]
    [Arguments("q.CreateSelect<User>().Select(x => new { Name = x.Name, name = x.Name })", "SQLAOT003")]
    [Arguments("q.CreateSelect<User>().WhereInSubquery<User>(x => x.Id, s => s.Select(x => x.Id, x => x.Name))", "SQLAOT004")]
    [Arguments("q.CreateSelect<User>().WhereJsonText(x => x.Name, \"$.name\", WhereOperator.Equal, 1)", "SQLAOT002")]
    [Arguments("q.CreateInsert<User>().Value(x => x.Id, 1).OnConflict(x => x.Hidden)", "SQLAOT001")]
    [Arguments("q.CreateSelect<User>().WhereJsonText(x => x.Name, \"$.name\", WhereOperator.Between, \"a\")", "SQLAOT002")]
    [Arguments("q.CreateUpdate<User>().SetJson(x => x.Name, \"{}\").WhereJsonText(x => x.Name, \"$.name\", WhereOperator.In, Array.Empty<string>())", "SQLAOT002")]
    [Arguments("q.CreateSelect<User>().WhereInSubquery<User>(x => x.Id, s => s.Select([x => x.Id, x => x.Name]))", "SQLAOT004")]
    [Arguments("q.CreateSelect<User>().WhereInSubquery<User>(x => x.Id, s => s.Where(x => x.Id, WhereOperator.Equal, 1))", "SQLAOT004")]
    [Arguments("q.CreateSelect().From(\"Users\").WhereInSubquery(\"Id\", s => s.From(\"Users\").Select(\"Id\").Select(\"Name\"))", "SQLAOT004")]
    [Arguments("q.CreateSelect().From(\"Users\").SelectSubquery(s => s.From(\"Users\").Select(\"Id\").SelectSubquery(t => t.Select(\"Id\").From(\"Users\"), \"nested\"), \"value\")", "SQLAOT004")]
    [Arguments("q.CreateSelect().From(\"Users\").SelectSubquery(s => s.From(\"Users\").SelectJsonText(\"Name\", \"$.name\", \"Value\").Select(\"Id\"), \"value\")", "SQLAOT004")]
    [Arguments("q.CreateSelect<User>().WhereInSubquery<User>(x => x.Name, s => s.SelectJsonText(x => x.Name, \"$.name\", \"Value\").Select([x => x.Id]))", "SQLAOT004")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Name]).Select(AggregateFunction.Count).Build()", "SQLAOT005")]
    [Arguments("q.CreateSelect<User>().SelectJsonText(x => x.Name, \"$.name\", \"Value\").Select(AggregateFunction.Count).Build()", "SQLAOT005")]
    [Arguments("q.CreateSelect().From(\"Users\").SelectJsonText(\"Name\", \"$.name\", \"Value\").GroupBy(\"Id\").Build()", "SQLAOT005")]
    [Arguments("q.CreateSelect<User>().GroupBy(x => x.Id).Select(x => new { x.Name })", "SQLAOT005")]
    [Arguments("q.CreateSelect<User>().Select(AggregateFunction.Count).OrderBy(x => x.Id).Build()", "SQLAOT005")]
    [Arguments("q.CreateSelect().From(\"Users\").Select(AggregateFunction.Count, alias: \"Total\").OrderBy(\"Id\").Build()", "SQLAOT005")]
    [Arguments("q.CreateSelect<User>().Select(AggregateFunction.Count, alias: \"Id\").OrderBy(x => x.Id).Build()", "SQLAOT005")]
    [Arguments("q.CreateSelect<User>().Select(AggregateFunction.Count).Having(x => x.Name, WhereOperator.Equal, \"Ada\").Build()", "SQLAOT005")]
    [Arguments("q.CreateSelect().Select(\"Name\").Select(AggregateFunction.Count).From(\"Users\").Build()", "SQLAOT005")]
    [Arguments("q.CreateSelect<User>().GroupBy(x => x.Id).Having(x => x.Name, WhereOperator.Equal, \"Ada\").Build()", "SQLAOT010,SQLAOT005")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Left)", "SQLAOT006")]
    [Arguments("q.CreateSelect<User>().Join<Department>((JoinType)999, (x, y) => x.Id == y.Id)", "SQLAOT006")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Left, (x, y) => x.Id == y.Id, (JoinInclusivity)999)", "SQLAOT006")]
    [Arguments("q.CreateSelect().From(\"Users\").JoinSubquery(JoinType.Left, s => s.Select(\"Id\").From(\"Users\"), \"d\")", "SQLAOT006")]
    [Arguments("q.CreateSelect().From(\"Users\").JoinSubquery(JoinType.Cross, s => s.Select(\"Id\").From(\"Users\"), \"d\", \"Id\", \"Id\")", "SQLAOT006")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Cross, (x, y) => x.Id == y.Id)", "SQLAOT006")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Left, (x, y) => x.Id > y.Id)", "SQLAOT006")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Left, (x, y) => x.Id == x.Id)", "SQLAOT006")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Inner, (x, y) => x.Id == y.Id, JoinInclusivity.Exclusive)", "SQLAOT006")]
    [Arguments("new SqlQueryBuilder(new MySqlDialect(), new NoCacheQueryCache(), new NoCacheMetadataCache()).CreateSelect<User>().Join<Department>(JoinType.Full, (x, y) => x.Id == y.Id)", "SQLAOT006")]
    [Arguments("new SqlQueryBuilder(new MariaDbDialect(), new NoCacheQueryCache(), new NoCacheMetadataCache()).CreateSelect<User>().Join<Department>(JoinType.Full, (x, y) => x.Id == y.Id)", "SQLAOT006")]
    public async Task ReportsProvablyInvalidQueries(string query, string expectedId)
    {
        var diagnostics = await Analyze(query);
        await Assert.That(string.Join(",", diagnostics.Select(diagnostic => diagnostic.Id))).IsEqualTo(expectedId);
        await Assert.That(diagnostics.All(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)).IsTrue();
    }

    /// <summary>Validates composite joins without broadening exclusive joins.</summary>
    /// <param name="query">The query expression.</param>
    /// <param name="expectedId">The expected diagnostic identifier.</param>
    /// <returns>The asynchronous test result.</returns>
    [Test]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Left, (a, b) => a.Id == b.Id && a.Key == b.Key)", "")]
    [Arguments("q.CreateSelect<User>().Join<User, Department>(JoinType.Inner, (a, b) => (a.Id == b.Id && b.Key == a.Key) && a.Optional == (int?)b.Id)", "")]
    [Arguments("q.CreateSelect<User>().JoinSubquery<Department, Department>(JoinType.Left, s => s.Select([x => x.Id, x => x.Key]), (a, b) => a.Id == b.Id && a.Key == b.Key)", "")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Left, (a, b) => a.Id == b.Id || a.Key == b.Key)", "SQLAOT006")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Left, (a, b) => a.Id == b.Id && a.Key == a.Key)", "SQLAOT006")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Left, (a, b) => a.Id == b.Id && a.Id > b.Id)", "SQLAOT006")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Left, (a, b) => a.Id == b.Id && a.Id == 1)", "SQLAOT006")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Left, (a, b) => a.Id == b.Id && a.Key == b.Key, JoinInclusivity.Exclusive)", "SQLAOT006")]
    public async Task CompositeJoinPredicatesMatchRuntimeValidation(string query, string expectedId)
    {
        var diagnostics = await Analyze(query);
        await Assert.That(string.Join(",", diagnostics.Select(diagnostic => diagnostic.Id))).IsEqualTo(expectedId);
    }

    /// <summary>Validates composite correlations consistently with the runtime parser.</summary>
    /// <param name="query">The query expression.</param>
    /// <param name="expectedId">The expected diagnostic identifier.</param>
    /// <returns>The asynchronous test result.</returns>
    [Test]
    [Arguments("q.CreateSelect<User>().SelectSubquery<Department>(s => s.Select(AggregateFunction.Count), \"Matches\", (a, b) => (a.Id == b.Id && b.Key == a.Key) && a.Optional == (int?)b.Id)", "")]
    [Arguments("q.CreateSelect<User>().WhereSubquery<Department>(x => x.Id, WhereOperator.Equal, s => s.Select([x => x.Id]), (a, b) => a.Id == b.Id && a.Key == b.Key)", "")]
    [Arguments("q.CreateSelect<User>().WhereInSubquery<Department>(x => x.Id, s => s.Select([x => x.Id]), (a, b) => a.Id == b.Id && a.Key == b.Key)", "")]
    [Arguments("q.CreateSelect<User>().WhereExists<Department>(s => s.Where(x => x.Id, WhereOperator.Equal, 1), (a, b) => a.Id == b.Id && a.Key == b.Key)", "")]
    [Arguments("q.CreateSelect<User>().WhereNotExists<Department>(s => s.Where(x => x.Id, WhereOperator.Equal, 1), (a, b) => a.Id == b.Id && a.Key == b.Key)", "")]
    [Arguments("q.CreateSelect<User>().SelectSubquery<Department>(s => s.Select(AggregateFunction.Count), \"Matches\", (a, b) => a.Id == b.Id || a.Key == b.Key)", "SQLAOT006")]
    [Arguments("q.CreateSelect<User>().WhereExists<Department>(s => s.Where(x => x.Id, WhereOperator.Equal, 1), (a, b) => a.Id == b.Id && a.Key == a.Key)", "SQLAOT006")]
    [Arguments("q.CreateSelect<User>().WhereExists<Department>(s => s.Where(x => x.Id, WhereOperator.Equal, 1), (a, b) => a.Id == b.Id && a.Id > b.Id)", "SQLAOT006")]
    public async Task CompositeCorrelationsMatchRuntimeValidation(string query, string expectedId)
    {
        var diagnostics = await Analyze(query);
        await Assert.That(string.Join(",", diagnostics.Select(diagnostic => diagnostic.Id))).IsEqualTo(expectedId);
    }

    /// <summary>Rejects invalid inputs and fluent shapes across data and schema statements.</summary>
    /// <param name="query">The query expression.</param>
    /// <param name="expectedId">The expected compile-time error.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("q.CreateSelect().From(\" \")", "SQLAOT009")]
    [Arguments("q.CreateIndex(\" \")", "SQLAOT009")]
    [Arguments("new SqlQueryBuilder(null, new NoCacheQueryCache(), new NoCacheMetadataCache())", "SQLAOT009")]
    [Arguments("q.CreateDropTable().Table((string)null)", "SQLAOT009")]
    [Arguments("q.CreateSelect<User>().Limit(-1)", "SQLAOT009")]
    [Arguments("q.CreateSelect<User>().Offset(-2)", "SQLAOT009")]
    [Arguments("q.CreateSelect<User>().Select((AggregateFunction)999)", "SQLAOT009")]
    [Arguments("q.CreateSelect<User>().Select(AggregateFunction.Sum)", "SQLAOT009")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Offset(1).Build()", "SQLAOT010")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Select(x => new { x.Name })", "SQLAOT010")]
    [Arguments("q.CreateSelect().From(\"Rows\").JoinSubquery(JoinType.Cross, s => s.From(\"Rows\").Select(\"Id\"), \"inner\").From(\"Other\")", "SQLAOT010")]
    [Arguments("q.CreateSelect().From(\"Rows\").JoinSubquery(JoinType.Cross, s => s.From(\"Rows\").Select(\"Id\"), \"inner\").JoinSubquery(JoinType.Cross, s => s.From(\"Rows\").Select(\"Id\"), \"inner\")", "SQLAOT006")]
    [Arguments("q.CreateSelect<User>().Build()", "SQLAOT010")]
    [Arguments("q.CreateSelect().Select(\"Id\").Build()", "SQLAOT010")]
    [Arguments("q.CreateSelect().Select()", "SQLAOT009")]
    [Arguments("q.CreateSelect().Select(new string[2])", "SQLAOT009")]
    [Arguments("q.CreateSelect<User>().Where<Department, int>(x => x.Id, WhereOperator.Equal, 1)", "SQLAOT010")]
    [Arguments("q.CreateSelect<User>().JoinSubquery<OtherDatabase, Department>(JoinType.Left, s => s.Select([x => x.Id]), (a, b) => a.Id == b.Id).Where<OtherDatabase, int>(x => x.Id, WhereOperator.Equal, 1)", "SQLAOT010")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Name.Length, WhereOperator.Equal, 1)", "")]
    [Arguments("q.CreateSelect<User>().OrderBy(x => (long)x.Id)", "")]
    [Arguments("q.CreateSelect<User>().Where(g => { })", "SQLAOT009")]
    [Arguments("q.CreateSelect<User>().WhereExists<User>(null)", "SQLAOT009")]
    [Arguments("q.CreateSelect<User>().WhereJsonText(x => x.Name, \"$.*\", WhereOperator.Equal, \"Ada\")", "SQLAOT009")]
    [Arguments("q.CreateSelect<User>().WhereJsonText(x => x.Name, \"$[01]\", WhereOperator.Equal, \"Ada\")", "SQLAOT009")]
    [Arguments("q.CreateSelect<User>().WhereJsonText(x => x.Name, \"$[2147483648]\", WhereOperator.Equal, \"Ada\")", "SQLAOT009")]
    [Arguments("q.CreateSelect<User>().Join<User>(JoinType.Left, (a, b) => a.Id == b.Id)", "SQLAOT006")]
    [Arguments("q.CreateInsert().Into(\"Rows\").Columns(\"Id\", \"Name\").Values(1)", "SQLAOT010")]
    [Arguments("q.CreateInsert().Into(\"Rows\").Columns(\"Id\").Values(new object[2])", "SQLAOT010")]
    [Arguments("q.CreateInsert<User>().Columns(x => x.Id).Values(new User[2])", "SQLAOT010")]
    [Arguments("q.CreateInsert().Into(\"Rows\").Columns(\"Id\").Values()", "SQLAOT010")]
    [Arguments("q.CreateInsert().Into(\"Rows\").Value(\"Id\", 1).Value(\"Id\", 2)", "SQLAOT010")]
    [Arguments("q.CreateInsert<User>().Value(x => x.Name, \"Ada\").Value(x => x.DisplayName, \"Grace\")", "SQLAOT010")]
    [Arguments("q.CreateInsert<User>().Value(x => x.Id, 1).OnConflict().DoUpdate()", "SQLAOT010")]
    [Arguments("q.CreateInsert<User>().Value(x => x.Id, 1).OnConflict(x => x.Id).DoUpdate().SetFromInserted(x => x.Name)", "SQLAOT010")]
    [Arguments("q.CreateInsert<User>().Value(x => x.Id, 1).OnConflict(x => x.Id, x => x.Id)", "SQLAOT010")]
    [Arguments("q.CreateInsert<User>().Value(x => x.Id, 1).OnConflict(x => x.Id).DoUpdate().SetFromInserted()", "SQLAOT009")]
    [Arguments("q.CreateInsert<User>().Value(x => x.Id, 1).OnConflict(x => x.Id).DoUpdate().Set(x => x.Id, 2).SetFromInserted(x => x.Id)", "SQLAOT010")]
    [Arguments("q.CreateUpdate<User>().Set(x => x.Name, \"Ada\").Set(x => x.DisplayName, \"Grace\")", "SQLAOT010")]
    [Arguments("q.CreateUpdate<User>().Set(x => x.Name, \"Ada\").SetJsonPath(x => x.Name, \"$.name\", \"\\\"Grace\\\"\")", "SQLAOT010")]
    [Arguments("q.CreateTable().Table(\"Rows\").Column(\"Id\", (ColumnType)999)", "SQLAOT009")]
    [Arguments("q.CreateTable().Table(\"Rows\").Column(\"Id\", ColumnType.Integer, length: 10)", "SQLAOT012")]
    [Arguments("q.CreateTable().Table(\"Rows\").Column(\"Name\", ColumnType.Text, length: 0)", "SQLAOT012")]
    [Arguments("q.CreateTable().Table(\"Rows\").Column(\"Amount\", ColumnType.Decimal, precision: 8, scale: 9)", "SQLAOT012")]
    [Arguments("q.CreateTable().Table(\"Rows\").Column(\"Amount\", ColumnType.Decimal, scale: 2)", "SQLAOT012")]
    [Arguments("q.CreateTable().Table(\"Rows\").Column(\"Id\", ColumnType.Integer).Column(\"id\", ColumnType.Integer)", "SQLAOT010")]
    [Arguments("q.CreateTable().Table(\"Rows\").Column(\"Id\", ColumnType.Integer).PrimaryKey()", "SQLAOT009")]
    [Arguments("q.CreateTable().Table(\"Rows\").Column(\"Id\", ColumnType.Integer).PrimaryKey(\"Id\", \"id\")", "SQLAOT010")]
    [Arguments("q.CreateTable().Table(\"Rows\").Column(\"Id\", ColumnType.Integer).PrimaryKey(\"Missing\").Build()", "SQLAOT012")]
    [Arguments("q.CreateTable().Table(\"Rows\").Column(\"Id\", ColumnType.Integer, nullable: false).Default(\"Id\", null)", "SQLAOT012")]
    [Arguments("q.CreateTable().Table(\"Rows\").Column(\"Id\", ColumnType.Integer).Default(\"Id\", \"wrong\")", "SQLAOT012")]
    [Arguments("q.CreateTable().Table(\"Rows\").Column(\"Id\", ColumnType.SmallInt).Default(\"Id\", 32768)", "SQLAOT012")]
    [Arguments("q.CreateTable().Table(\"Rows\").Column(\"Id\", ColumnType.Integer).AutoIncrement(\"Id\").Build()", "SQLAOT012")]
    [Arguments("q.CreateTable().Table(\"Rows\").Column(\"Id\", ColumnType.Integer).AutoIncrement(\"Id\").AutoIncrement(\"Other\")", "SQLAOT012")]
    [Arguments("q.CreateTable().Table(\"Rows\").Column(\"Id\", ColumnType.Integer).PrimaryKey(\"Id\").AutoIncrement(\"Id\").Default(\"Id\", 1).Build()", "SQLAOT012")]
    [Arguments("q.CreateTable().Table(\"Rows\").Column(\"Id\", ColumnType.Integer).ForeignKey(new[] { \"Id\" }, \"Other\", \"Id\", \"Name\")", "SQLAOT012")]
    [Arguments("q.CreateIndex(\"ix\").Table(\"Rows\").Column(\"Id\").Column(\"id\")", "SQLAOT010")]
    [Arguments("q.CreateIndex(\"ix\").Table(\"Rows\").Build()", "SQLAOT010")]
    [Arguments("q.CreateIndex(\"ix\").Column(\"Id\").Build()", "SQLAOT010")]
    [Arguments("q.CreateIndex(\"ix\").Column(\"Id\", (SortDirection)999)", "SQLAOT008")]
    [Arguments("q.CreateDropIndex(\"ix\", \"one\").Table(\"Rows\", \"two\").Build()", "SQLAOT010")]
    [Arguments("var factory = new SqlQueryBuilder(new MySqlDialect(), new NoCacheQueryCache(), new NoCacheMetadataCache()); factory.CreateInsert<User>().Value(x => x.Id, 1).OnConflict(x => x.Id)", "SQLAOT011")]
    [Arguments("q.CreateTable<User>().Build()", "SQLAOT010")]
    [Arguments("q.CreateAlterTable().Table(\"Rows\").DropConstraint(\"ck\", (TableConstraintType)999)", "SQLAOT009")]
    [Arguments("q.CreateAlterTable().Table(\"Rows\").AddConstraint(\"ck\", \"Id\", WhereOperator.Between, 1)", "SQLAOT002")]
    public async Task ReportsExpandedCompileTimeErrors(string query, string expectedId)
    {
        var diagnostics = await Analyze(query);
        await Assert.That(string.Join(",", diagnostics.Select(diagnostic => diagnostic.Id))).IsEqualTo(expectedId);
        await Assert.That(diagnostics.All(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)).IsTrue();
    }

    /// <summary>Checks complete inline pipeline SELECTs without guessing about mutable builders.</summary>
    /// <param name="query">The pipeline invocation.</param>
    /// <param name="expectedId">The expected diagnostic identifier.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("new SqlQueryPipeline(new SqliteDialect()).Build(b => b.CreateSelect<User>().Where(x => x.Name == \"Ada\"))", "SQLAOT010")]
    [Arguments("new SqlQueryPipeline(new SqliteDialect()).Build(b => { return b.CreateSelect<User>().Where(x => x.Name == \"Ada\"); })", "SQLAOT010")]
    [Arguments("new SqlQueryPipeline(new SqliteDialect()).Build(q.CreateSelect<User>().Where(x => x.Name == \"Ada\"))", "SQLAOT010")]
    [Arguments("new SqlQueryPipeline(new SqliteDialect()).Build(b => b.CreateSelect<User>().Select(\"*\").Where(x => x.Name == \"Ada\"))", "")]
    [Arguments("new SqlQueryPipeline(new SqliteDialect()).Build(b => b.CreateSelect<User>().SelectAs<User>(\"t0\", x => x.Id))", "")]
    [Arguments("new SqlQueryPipeline(new SqliteDialect()).Build(b => { var query = b.CreateSelect<User>(); query.Select(\"*\"); return query.Where(x => x.Name == \"Ada\"); })", "")]
    [Arguments("var query = q.CreateSelect<User>(); query.Select(\"*\"); new SqlQueryPipeline(new SqliteDialect()).Build(query)", "")]
    public async Task PipelineValidatesInlineSelectShapes(string query, string expectedId)
    {
        var diagnostics = await Analyze(query);
        await Assert.That(string.Join(",", diagnostics.Select(diagnostic => diagnostic.Id))).IsEqualTo(expectedId);
        if (expectedId.Length != 0)
        {
            await Assert.That(diagnostics.Single().GetMessage()).IsEqualTo("SELECT requires at least one column");
            await Assert.That(diagnostics.Single().Severity).IsEqualTo(DiagnosticSeverity.Error);
        }
    }

    /// <summary>Rejects native dialect combinations without guessing an unknown database.</summary>
    /// <param name="database">The known dialect.</param>
    /// <param name="query">The fluent query following its factory.</param>
    /// <param name="expectedId">The expected diagnostic.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("MySql", "CreateInsert<User>().Value(x => x.Id, 1).OnConflict(x => x.Id)", "SQLAOT011")]
    [Arguments("Sqlite", "CreateInsert<User>().Value(x => x.Id, 1).OnDuplicateKeyUpdate()", "SQLAOT011")]
    [Arguments("PostgreSql", "CreateInsert<User>().Value(x => x.Id, 1).OnDuplicateKeyUpdate()", "SQLAOT011")]
    [Arguments("MySql", "CreateIndex(\"ix\").IfNotExists()", "SQLAOT011")]
    [Arguments("MySql", "CreateDropIndex(\"ix\").IfExists()", "SQLAOT011")]
    [Arguments("MariaDb", "CreateIndex(\"ix\").Where(\"Id\", WhereOperator.Equal, 1)", "SQLAOT011")]
    [Arguments("MySql", "CreateDropIndex(\"ix\").Build()", "SQLAOT010")]
    [Arguments("MariaDb", "CreateDropIndex(\"ix\").Build()", "SQLAOT010")]
    [Arguments("Sqlite", "CreateAlterTable().Table(\"Rows\").ChangeColumnType(\"Id\", ColumnType.BigInt)", "SQLAOT011")]
    [Arguments("Sqlite", "CreateAlterTable().Table(\"Rows\").AddConstraint(\"ck\", \"Id\", WhereOperator.GreaterThan, 0)", "SQLAOT011")]
    [Arguments("MySql", "CreateAlterTable().Table(\"Rows\").SetNullable(\"Id\", true)", "SQLAOT011")]
    [Arguments("Sqlite", "CreateAlterTable().Table(\"Rows\").AddColumn(\"Id\", ColumnType.Integer, nullable: false).Build()", "SQLAOT012")]
    [Arguments("Sqlite", "CreateTable<User>().Column(x => x.Id, ColumnType.Integer).ForeignKey<OtherDatabase>(new System.Linq.Expressions.Expression<Func<User, object>>[] { x => x.Id }, x => x.Id).Build()", "SQLAOT012")]
    [Arguments("MySql", "CreateTable().Table(\"Rows\").Column(\"Time\", ColumnType.TimestampWithTimeZone)", "SQLAOT012")]
    [Arguments("MySql", "CreateTable().Table(\"Rows\").Column(\"Name\", ColumnType.Text).PrimaryKey(\"Name\").Build()", "SQLAOT012")]
    [Arguments("MySql", "CreateTable().Table(\"Rows\").Column(\"Amount\", ColumnType.Decimal, precision: 66)", "SQLAOT012")]
    [Arguments("MySql", "CreateTable().Table(\"Rows\").Column(\"Amount\", ColumnType.Decimal, precision: 40, scale: 31)", "SQLAOT012")]
    [Arguments("MariaDb", "CreateTable().Table(\"Rows\").Column(\"Amount\", ColumnType.Decimal, precision: 40, scale: 39)", "SQLAOT012")]
    [Arguments("MySql", "CreateSelect<User>().Select([x => x.Id]).Distinct().OrderBy(x => x.Name).Build()", "SQLAOT010")]
    [Arguments("PostgreSql", "CreateSelect<User>().Select([x => x.Id]).Distinct().OrderBy(x => x.Name).Build()", "SQLAOT010")]
    [Arguments("MySql", "CreateSelect<User>().Select([x => x.Id]).Distinct().OrderByDescending(x => x.Name).Build()", "SQLAOT010")]
    [Arguments("MySql", "CreateSelect<User>().WhereInSubquery<User>(x => x.Id, s => s.Select([x => x.Id]).Limit(1))", "SQLAOT011")]
    [Arguments("MariaDb", "CreateSelect<User>().WhereInSubquery<User>(x => x.Id, s => s.Select([x => x.Id]).Limit(1), negated: true)", "SQLAOT011")]
    [Arguments("MySql", "CreateSelect<User>().Select(x => new { Value = x.Stamp.AddDays(1) }).Build()", "SQLAOT011")]
    [Arguments("MariaDb", "CreateSelect<User>().Select(x => new { Year = x.Stamp.Year }).Build()", "SQLAOT011")]
    [Arguments("Sqlite", "CreateInsert().Into(\"Rows\").Value(\"Id\", 1).Value(\"id\", 2)", "SQLAOT010")]
    public async Task ReportsKnownDialectErrors(string database, string query, string expectedId)
    {
        var diagnostics = await Analyze(
            $"new SqlQueryBuilder(new {database}Dialect(), new NoCacheQueryCache(), new NoCacheMetadataCache()).{query}");
        await Assert.That(string.Join(",", diagnostics.Select(diagnostic => diagnostic.Id))).IsEqualTo(expectedId);
        await Assert.That(diagnostics.All(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)).IsTrue();
    }

    /// <summary>Accepts DISTINCT ordering with wildcard projections.</summary>
    /// <param name="database">The dialect.</param>
    /// <param name="selection">The wildcard selection.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments("MySql", "Select(\"*\")")]
    [Arguments("PostgreSql", "Select(\"*\")")]
    [Arguments("MySql", "SelectAll()")]
    [Arguments("PostgreSql", "SelectAll()")]
    [Arguments("MySql", "SelectColumn(\"*\", \"u\")")]
    [Arguments("PostgreSql", "SelectColumn(\"*\", \"u\")")]
    public async Task WildcardDistinctOrderingIsAccepted(string database, string selection)
    {
        var diagnostics = await Analyze(
            $"new SqlQueryBuilder(new {database}Dialect(), new NoCacheQueryCache(), new NoCacheMetadataCache())"
            + $".CreateSelect().{selection}.From(\"Rows\", \"u\").Distinct().OrderBy(\"Name\").Build()");
        await Assert.That(string.Join("\n", diagnostics)).IsEqualTo(string.Empty);
    }

    /// <summary>Checks analyzer handling of typed wildcard selections.</summary>
    /// <param name="query">The consumer query.</param>
    /// <param name="expectedId">The expected diagnostic.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments("q.CreateSelect<User>().Where(x => x.Name.EndsWith(\"gmail.com\")).Select(\"*\").Build()", "")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Name.EndsWith(\"gmail.com\")).SelectAll().Build()", "")]
    [Arguments("new SqlQueryBuilder(new PostgreSqlDialect(), new NoCacheQueryCache(), new NoCacheMetadataCache()).CreateSelect<User>().SelectAll().Distinct().OrderBy(x => x.Name).Build()", "")]
    [Arguments("q.CreateSelect<User>().SelectAll().Select(x => new { x.Id })", "SQLAOT010")]
    [Arguments("new SqlQueryBuilder(new PostgreSqlDialect(), new NoCacheQueryCache(), new NoCacheMetadataCache()).CreateSelect<User>().Select(\"*\").Distinct().OrderBy(x => x.Name).Build()", "")]
    [Arguments("q.CreateSelect<User>().Select(\"Name\")", "SQLAOT009")]
    [Arguments("q.CreateSelect<User>().Select((string)null)", "SQLAOT009")]
    public async Task TypedWildcardSelectionsAreAnalyzed(string query, string expectedId)
    {
        var diagnostics = await Analyze(query);
        await Assert.That(string.Join(",", diagnostics.Select(diagnostic => diagnostic.Id))).IsEqualTo(expectedId);
    }

    /// <summary>Accepts DateTimeOffset predicates only for dialects with UTC-aware date support.</summary>
    /// <param name="database">The supported dialect.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments("Sqlite")]
    [Arguments("PostgreSql")]
    public async Task AcceptsDateTimeOffsetPredicatesForSupportedDialects(string database)
    {
        var diagnostics = await Analyze(
            $"new SqlQueryBuilder(new {database}Dialect(), new NoCacheQueryCache(), new NoCacheMetadataCache())"
            + ".CreateSelect<User>().Select([x => x.Id]).Where(x => x.Stamp.AddDays(1) > x.Stamp).Build()");
        await Assert.That(string.Join(
            ",",
            diagnostics.Select(diagnostic =>
                $"{diagnostic.Id}:{diagnostic.Location.SourceTree!.GetText().ToString(diagnostic.Location.SourceSpan)}")))
            .IsEqualTo(string.Empty);
    }

    /// <summary>
    /// Checks that supported query expressions do not produce diagnostics.
    /// </summary>
    /// <param name="query">The query expression to analyze.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("q.CreateSelect<User>().Where(x => x.Name, WhereOperator.Equal, DBNull.Value)")]
    [Arguments("q.CreateAlterTable().Table(\"Rows\").AddConstraint(\"ck\", \"Id\", WhereOperator.Between, 1, 10).Build()")]
    [Arguments("q.CreateAlterTable<User>().AddConstraint(\"ck\", x => x.Id, WhereOperator.GreaterThan, 0).Build()")]
    [Arguments("q.CreateSelect<User>().WhereJsonText(x => x.Name, \"$.name\", WhereOperator.In, new[] { \"Ada\", \"Grace\" })")]
    [Arguments("q.CreateUpdate<User>().SetJson(x => x.Name, \"{}\").SetJsonPath(x => x.Name, \"$.active\", \"true\").WhereJsonText(x => x.Name, \"$.name\", WhereOperator.Equal, \"Ada\").Build()")]
    [Arguments("q.CreateInsert<User>().ValueJson(x => x.Name, \"{}\").Build()")]
    [Arguments("q.CreateInsert<User>().Value(x => x.Id, 1).Value(x => x.Name, \"Ada\").OnConflict(x => x.Id).DoUpdate().SetFromInserted(x => x.Name).Set(x => x.Optional, (int?)2).Returning(x => x.Id).Build()")]
    [Arguments("q.CreateInsert<User>().Value(x => x.Id, 1).OnConflict().DoNothing().Build()")]
    [Arguments("new SqlQueryBuilder(new MySqlDialect(), new NoCacheQueryCache(), new NoCacheMetadataCache()).CreateInsert<User>().Value(x => x.Id, 1).OnDuplicateKeyUpdate().Set(x => x.Name, \"Ada\").Build()")]
    [Arguments("q.CreateSelect<User>().Select(AggregateFunction.Count).Build()")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).OrderBy(x => x.Id).Offset(1).Limit(2).Build()")]
    [Arguments("q.CreateTable().Table(\"Rows\").Column(\"Id\", ColumnType.Integer).Default(\"Id\", 1).PrimaryKey(\"Id\").Build()")]
    [Arguments("q.CreateTable().Table(\"Rows\").Column(\"Id\", ColumnType.Integer).PrimaryKey(\"Id\").Build()")]
    [Arguments("q.CreateTable().Table(\"Rows\").Column(\"Id\", ColumnType.Integer).Column(\"Other\", ColumnType.Integer).Default(\"Id\", null).Default(\"Other\", 1).Build()")]
    [Arguments("q.CreateSelect<User>().FromSubquery<User>(s => s.Select([x => x.Id])).Select([x => x.Id]).Build()")]
    [Arguments("q.CreateTable<User>().Column(x => x.Id, ColumnType.Integer).Column(x => x.Name, ColumnType.Text).Default(x => x.Id, 0).Default(x => x.Name, \"Ada\").Build()")]
    [Arguments("q.CreateUpdate<User>().SetJson(x => x.Name, \"{}\").SetJsonPath(x => x.Name, \"$.name\", \"\\\"Ada\\\"\").AllowAllRows().Build()")]
    [Arguments("new SqlQueryBuilder(new SqliteDialect(), new NoCacheQueryCache(), new NoCacheMetadataCache()).CreateAlterTable().Table(\"Rows\").AddColumn(\"Id\", ColumnType.Integer, nullable: false).Default(1).Build()")]
    [Arguments("new SqlQueryBuilder(new SqliteDialect(), new NoCacheQueryCache(), new NoCacheMetadataCache()).CreateAlterTable().Table(\"Rows\").SetNullable(\"Id\", true).Build()")]
    [Arguments("new SqlQueryBuilder(new PostgreSqlDialect(), new NoCacheQueryCache(), new NoCacheMetadataCache()).CreateInsert().Into(\"Rows\").Value(\"Id\", 1).Value(\"id\", 2).Build()")]
    [Arguments("new SqlQueryBuilder(new SqliteDialect(), new NoCacheQueryCache(), new NoCacheMetadataCache()).CreateInsert().Into(\"Rows\").Value(\"Ä\", 1).Value(\"ä\", 2).Build()")]
    [Arguments("new SqlQueryBuilder(new MariaDbDialect(), new NoCacheQueryCache(), new NoCacheMetadataCache()).CreateTable().Table(\"Rows\").Column(\"Name\", ColumnType.Text).Unique(\"Name\").Build()")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Left, (a, b) => a.Id == b.Id).Where<Department, int>(x => x.Id, WhereOperator.Equal, 1).Select([x => x.Id]).Build()")]
    [Arguments("q.CreateSelect<User>().Select<Department>([x => x.Id]).Join<Department>(JoinType.Left, (a, b) => a.Id == b.Id).Build()")]
    [Arguments("q.CreateSelect<User>().Join<User, Department>(JoinType.Left, (a, b) => a.Id == b.Id).Where<Department, int>(x => x.Id, WhereOperator.Equal, 1).OrderBy<Department, int>(x => x.Id).Select<Department>([x => x.Id]).Build()")]
    [Arguments("q.CreateSelect<User>().Select<Department>([x => x.Id]).Join<User, Department>(JoinType.Left, (a, b) => a.Id == b.Id).Build()")]
    [Arguments("q.CreateSelect<User>().JoinSubquery<User, Department>(JoinType.Left, s => s.Select([x => x.Id]), (a, b) => a.Id == b.Id).Select<Department>([x => x.Id]).Build()")]
    [Arguments("q.CreateDropIndex<User>(\"ix\", table: \"Rows\", schema: \"two\").Build()")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Name, WhereOperator.NotEqual, DBNull.Value)")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id, WhereOperator.IsNull, DBNull.Value)")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id, WhereOperator.IsNotNull, DBNull.Value)")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id, WhereOperator.In, (int[])[1, 2])")]
    [Arguments("q.CreateUpdate<User>().Set(x => x.Name, \"Ada\").AllowAllRows().Returning(x => x.Id).Returning(x => x.Name)")]
    [Arguments("q.CreateDelete().From(\"Users\").AllowAllRows().Returning(\"Id\", \"Name\")")]
    [Arguments("q.CreateDelete().From(\"Users\").AllowAllRows().Returning([\"Id\", \"Name\"])")]
    [Arguments("q.CreateDelete().From(\"Users\").AllowAllRows().Returning(\"Id\", \"id\")")]
    [Arguments("new SqlQueryBuilder(new PostgreSqlDialect(), new NoCacheQueryCache(), new NoCacheMetadataCache()).CreateDelete<User>().AllowAllRows().Returning(x => x.Id)")]
    [Arguments("new SqlQueryBuilder(new MariaDbDialect(), new NoCacheQueryCache(), new NoCacheMetadataCache()).CreateInsert<User>().Value(x => x.Name, \"Ada\").Returning(x => x.Id)")]
    [Arguments("new SqlQueryBuilder(new MariaDbDialect(), new NoCacheQueryCache(), new NoCacheMetadataCache()).CreateUpdate<User>().Set(x => x.Name, \"Ada\").AllowAllRows().Returning(x => x.Id)")]
    [Arguments("new SqlQueryBuilder(new MariaDbDialect(), new NoCacheQueryCache(), new NoCacheMetadataCache()).CreateDelete<User>().AllowAllRows().Returning(x => x.Id)")]
    [Arguments("q.CreateSelect<User>().OrderByDescending(x => x.Id)")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id, WhereOperator.In, new[] { 1, 2 })")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id, WhereOperator.Between, 1, 2)")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Name, WhereOperator.Equal, null)")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id, WhereOperator.IsNull)")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Name, WhereOperator.In, new[] { \"Ada\", \"Grace\" })")]
    [Arguments("q.CreateSelect().From(\"Users\").WhereColumns(\"Id\", WhereOperator.Equal, \"Id\")")]
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = Math.Abs((long)x.Id), Name = x.Name ?? \"unknown\" })")]
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = x.Id % 3, Name = x.Id > 0 ? \"yes\" : \"no\" })")]
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = -x.Small, Abs = Math.Abs(x.UnsignedShort) })")]
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = (object)x.Id, Optional = (int?)x.Id })")]
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = x.Optional + x.Optional })")]
    [Arguments("q.CreateSelect<User>().Select(x => new Result { Value = x.Id + 1 })")]
    [Arguments("q.CreateSelect<User>().Select(x => x.Id % 3, \"Value\")")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Name]).Select(AggregateFunction.Count).GroupBy(x => x.Name).Build()")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Name]).Select(AggregateFunction.Count).GroupBy(x => x.Name).OrderBy(x => x.Name).Build()")]
    [Arguments("q.CreateSelect().From(\"Users\", \"u\").Select(\"display_name\").Select(AggregateFunction.Count, alias: \"Total\").GroupBy(\"display_name\").OrderBy(\"Total\").Build()")]
    [Arguments("q.CreateSelect().OrderBy(\"Total\").From(\"Users\").Select(\"display_name\").Select(AggregateFunction.Count, alias: \"Total\").GroupBy(\"display_name\").Build()")]
    [Arguments("q.CreateSelect<User>().GroupBy(x => x.Name).Having(x => x.Name, WhereOperator.Equal, \"Ada\").Select([x => x.Name]).Build()")]
    [Arguments("q.CreateSelect().From(\"Users\").Select(\"DISPLAY_NAME\").Select(AggregateFunction.Count).GroupBy(\"display_name\").Build()")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Left, (x, y) => x.Id == y.Id)")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Left, (x, y) => x.Key == y.Key)")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Left, (x, y) => x.Optional == (int?)y.Id)")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Cross)")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Full, (x, y) => x.Id == y.Id)")]
    [Arguments("q.CreateSelect<User>().WhereInSubquery<User>(x => x.Id, s => s.Select([x => x.Id]))")]
    [Arguments("q.CreateSelect().From(\"Users\").WhereInSubquery(\"Id\", s => s.SelectColumn(\"Id\", \"u\").From(\"Users\", \"u\"))")]
    [Arguments("q.CreateSelect().From(\"Users\").SelectSubquery(s => s.SelectSubquery(t => t.Select(\"Id\").From(\"Users\"), \"nested\").From(\"Users\"), \"value\")")]
    [Arguments("q.CreateSelect().From(\"Users\").SelectSubquery(s => s.From(\"Users\").SelectJsonText(\"Name\", \"$.name\", \"Value\"), \"value\")")]
    [Arguments("q.CreateSelect<User>().WhereInSubquery<User>(x => x.Name, s => s.SelectJsonText(x => x.Name, \"$.name\", \"Value\"))")]
    [Arguments("q.CreateSelect<User>().SelectJsonText(x => x.Name, \"$.name\", \"Value\").Select(AggregateFunction.Count).GroupBy(x => x.Name).Build()")]
    public async Task DoesNotWarnOnSupportedQueries(string query)
    {
        var diagnostics = await Analyze(query);
        await Assert.That(diagnostics.Length).IsEqualTo(0);
    }

    /// <summary>Rejects repeated source, target, key, and default configuration.</summary>
    /// <param name="query">The invalid fluent expression.</param>
    /// <param name="expectedId">The expected compile-time error.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments("q.CreateSelect().From(\"Users\").From(\"Other\")", "SQLAOT010")]
    [Arguments("q.CreateSelect().From(\"Users\").FromSubquery(s => s.Select(\"Id\").From(\"Other\"), \"page\")", "SQLAOT010")]
    [Arguments("q.CreateSelect().FromSubquery(s => s.Select(\"Id\").From(\"Users\"), \"page\").From(\"Other\")", "SQLAOT010")]
    [Arguments("q.CreateSelect().FromSubquery(s => s.Select(\"Id\").From(\"Users\"), \"page\").FromSubquery(s => s.Select(\"Id\").From(\"Other\"), \"other\")", "SQLAOT010")]
    [Arguments("q.CreateSelect<User>().FromSubquery<User>(s => s.Select([x => x.Id])).FromSubquery<User>(s => s.Select([x => x.Id]))", "SQLAOT010")]
    [Arguments("q.CreateIndex(\"ix\").Table(\"Rows\").Table(\"Other\")", "SQLAOT010")]
    [Arguments("q.CreateDropIndex(\"ix\").Table(\"Rows\").Table(\"Rows\")", "SQLAOT010")]
    [Arguments("q.CreateDropIndex<User>(\"ix\").Table(\"Other\")", "SQLAOT010")]
    [Arguments("q.CreateTable().Table(\"Rows\").Column(\"Id\", ColumnType.Integer).PrimaryKey(\"Id\").PrimaryKey(\"Other\")", "SQLAOT010")]
    [Arguments("q.CreateTable<User>().PrimaryKey(x => x.Id).PrimaryKey(x => x.Id)", "SQLAOT010")]
    [Arguments("q.CreateTable().Table(\"Rows\").Column(\"Id\", ColumnType.Integer).Default(\"Id\", null).Default(\"Id\", 1)", "SQLAOT010")]
    [Arguments("q.CreateTable<User>().Column(x => x.Name, ColumnType.Text).Default(x => x.Name, \"Ada\").Default(x => x.DisplayName, \"Grace\")", "SQLAOT010")]
    [Arguments("q.CreateAlterTable().Table(\"Rows\").AddColumn(\"Id\", ColumnType.Integer).Default(null).Default(1)", "SQLAOT010")]
    [Arguments("q.CreateAlterTable<User>().AddColumn(x => x.Id, ColumnType.Integer).Default(0).Default(1)", "SQLAOT010")]
    [Arguments("q.CreateTable().Table(\"Rows\").Column(\"Id\", ColumnType.Integer).AutoIncrement(\"Id\").AutoIncrement(\"Id\")", "SQLAOT012")]
    [Arguments("q.CreateTable<User>().AutoIncrement(x => x.Id).AutoIncrement(x => x.Id)", "SQLAOT012")]
    public async Task SingleUseSettingsReportCompileTimeErrors(string query, string expectedId)
    {
        var diagnostics = await Analyze(query);
        await Assert.That(diagnostics.Length).IsEqualTo(1);
        await Assert.That(diagnostics[0].Id).IsEqualTo(expectedId);
        await Assert.That(diagnostics[0].Severity).IsEqualTo(DiagnosticSeverity.Error);
    }

    /// <summary>Checks pagination is assigned once per query, independently of nested queries.</summary>
    /// <param name="query">The pagination expression.</param>
    /// <param name="clause">The repeated clause, or an empty string for valid pagination.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("q.CreateSelect().Limit(0).Limit(0)", "LIMIT")]
    [Arguments("q.CreateSelect().Offset(5).Limit(20).Offset(2)", "OFFSET")]
    [Arguments("q.CreateSelect<User>().Limit(5).Limit(2)", "LIMIT")]
    [Arguments("q.CreateSelect<User>().Offset(0).Offset(0)", "OFFSET")]
    [Arguments("q.CreateSelect<User>().Select(x => new { x.Id }).Limit(5).Limit(2)", "LIMIT")]
    [Arguments("q.CreateSelect<User>().Select(x => new { x.Id }).Offset(5).Limit(20).Offset(2)", "OFFSET")]
    [Arguments("var builder = q.CreateSelect<User>(); builder.Offset(5).Offset(2)", "OFFSET")]
    [Arguments("q.CreateSelect<User>().OrderBy(x => x.Id).Limit(10).Offset(5).Select(x => new { x.Id }).OrderBy(x => x.Id).Limit(2).Offset(1).Build()", "")]
    [Arguments("q.CreateSelect().FromSubquery(s => s.From(\"Users\").Select(\"Id\").OrderBy(\"Id\").Limit(10).Offset(5), \"page\").Select(\"Id\").OrderBy(\"Id\").Limit(2).Offset(1).Build()", "")]
    public async Task PaginationRejectsRepeatedClauses(string query, string clause)
    {
        var diagnostics = await Analyze(query);
        if (clause.Length == 0)
        {
            await Assert.That(diagnostics.Length).IsEqualTo(0);
        }
        else
        {
            await Assert.That(diagnostics.Length).IsEqualTo(1);
            await Assert.That(diagnostics[0].Id).IsEqualTo("SQLAOT010");
            await Assert.That(diagnostics[0].Severity).IsEqualTo(DiagnosticSeverity.Error);
            await Assert.That(diagnostics[0].GetMessage()).IsEqualTo($"{clause} can only be specified once per query");
        }
    }

    /// <summary>Checks staged interfaces reject incomplete statements without relying on analyzers.</summary>
    /// <param name="query">The incomplete fluent chain.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("q.CreateInsert<User>().Build()")]
    [Arguments("q.CreateInsert<User>().Value(x => x.Id, 1).OnConflict(x => x.Id).Build()")]
    [Arguments("q.CreateInsert<User>().Value(x => x.Id, 1).OnConflict(x => x.Id).DoUpdate().Build()")]
    [Arguments("q.CreateInsert<User>().Value(x => x.Id, 1).OnDuplicateKeyUpdate().Build()")]
    [Arguments("q.CreateUpdate<User>().Set(x => x.Id, 1).Build()")]
    [Arguments("q.CreateDelete<User>().Build()")]
    public async Task IncompleteStagesAreCompilerErrors(string query)
    {
        var errors = CreateCompilation(query).GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ToArray();
        await Assert.That(errors.Length).IsEqualTo(1);
        await Assert.That(errors[0].Id).IsEqualTo("CS1061");
    }

    /// <summary>Checks runtime values and reassigned factories are not mistaken for constants.</summary>
    /// <param name="query">The dynamic query.</param>
    /// <param name="parameters">The runtime inputs.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("q.CreateInsert().Into(table).Columns(columns).Values(values).OnConflict(target).DoUpdate().SetFromInserted(incoming).Set(destination, value).Build()", "string table, string[] columns, object[] values, string[] target, string[] incoming, string destination, object value")]
    [Arguments("q.CreateAlterTable().Table(table).AddColumn(column, type, nullable, length, precision, scale).Default(value).Build()", "string table, string column, ColumnType type, bool nullable, int? length, int? precision, int? scale, object value")]
    [Arguments("q.CreateSelect().From(table).Select(columns).OrderBy(order).Offset(offset).Limit(limit).Build()", "string table, string[] columns, string order, int offset, int limit")]
    [Arguments("var factory = new SqlQueryBuilder(new MySqlDialect(), new NoCacheQueryCache(), new NoCacheMetadataCache()); factory = q; factory.CreateInsert<User>().Value(x => x.Id, 1).Returning(x => x.Id).Build()", "")]
    [Arguments("new SqlQueryBuilder(new PostgreSqlDialect(), new NoCacheQueryCache(), new NoCacheMetadataCache()).CreateSelect().From(\"Rows\").SelectJsonText(\"Name\", \"$.name\", alias).Distinct().OrderBy(\"Output\").Build()", "string alias")]
    public async Task UnknownInputsRemainRuntimeValidated(string query, string parameters)
    {
        await Assert.That((await Analyze(query, parameters)).Length).IsEqualTo(0);
    }

    /// <summary>
    /// Checks that unknown runtime values and unrelated methods are not diagnosed.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DynamicValuesAndUnrelatedMethodsAreNotDiagnosed()
    {
        var diagnostics = await Analyze(
            """
            q.CreateSelect<User>().Where(x => x.Id, WhereOperator.In, values);
            Other.Select(x => Math.Abs(x.Id))
            """,
            "int[] values");
        await Assert.That(diagnostics.Length).IsEqualTo(0);
        diagnostics = await Analyze("q.CreateSelect<User>().Where(x => x.Name, WhereOperator.Like, pattern)", "IComparable pattern");
        await Assert.That(diagnostics.Length).IsEqualTo(0);
        diagnostics = await Analyze("q.CreateSelect<User>().Where(x => x.Name, WhereOperator.Like, (string)pattern)", "Pattern pattern");
        await Assert.That(diagnostics.Length).IsEqualTo(0);
        diagnostics = await Analyze("q.CreateSelect<User>().Where(x => x.Id, op, 1)", "WhereOperator op");
        await Assert.That(diagnostics.Length).IsEqualTo(0);
        diagnostics = await Analyze("q.CreateSelect().From(\"Users\").WhereInSubquery(\"Id\", configure)", "Action<ISelectQueryBuilder> configure");
        await Assert.That(diagnostics.Length).IsEqualTo(0);
        diagnostics = await Analyze("q.CreateSelect().From(\"Users\").WhereInSubquery(\"Id\", s => s.From(\"Users\").Select(columns))", "string[] columns");
        await Assert.That(diagnostics.Length).IsEqualTo(0);
        diagnostics = await Analyze("q.CreateSelect().From(\"Users\").Select(\"Name\").Select(AggregateFunction.Count).GroupBy(columns).Build()", "string[] columns");
        await Assert.That(diagnostics.Length).IsEqualTo(0);
    }

    /// <summary>Checks filter-order warnings are limited to known SELECT chains.</summary>
    /// <param name="query">The consumer query.</param>
    /// <param name="expected">The warned method name, or empty for no warning.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("q.CreateSelect<User>().Select(\"*\").AndWhere(x => x.Id == 1)", "AndWhere")]
    [Arguments("q.CreateSelect<User>().OrWhere(x => x.Id == 1)", "OrWhere")]
    [Arguments("q.CreateSelect<User>().AndWhereRaw(\"Id = 1\")", "AndWhereRaw")]
    [Arguments("q.CreateSelect<User>().OrWhereRaw(\"Id = 1\")", "OrWhereRaw")]
    [Arguments("q.CreateSelect<User>().WhereRaw(\"Id = 1\").WhereRaw(\"Id = 2\")", "WhereRaw")]
    [Arguments("q.CreateSelect<User>().WhereRaw(\"Id = 1\").Where(x => x.Id == 2)", "Where")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id == 1).WhereRaw(\"Id = 2\")", "WhereRaw")]
    [Arguments("q.CreateSelect<User>().WhereRaw(\"Id = 1\").AndWhereRaw(\"Id = 2\")", "")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id == 1).Where(x => x.Name == \"Ada\")", "Where")]
    [Arguments("q.CreateSelect().From(\"Users\").WhereExists(s => s.From(\"Users\")).Where(\"Id\", WhereOperator.Equal, 1)", "Where")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id == 1).Select(x => new { x.Id }).AndWhere(x => x.Id == 2)", "AndWhere")]
    [Arguments("q.CreateSelect<User>().Select(\"*\").Where(x => x.Id == 1).AndWhere(x => x.Name == \"Ada\")", "")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id == 1).Select(x => new { x.Id }).Where(x => x.Id == 2)", "")]
    [Arguments("q.CreateSelect<User>().Select(\"*\").Where(g => g.Where(x => x.Id == 1)).AndWhere(x => x.Id > 0)", "")]
    [Arguments("q.CreateSelect<User>().WhereExists<User>(s => s.Where(x => x.Id == 1)).AndWhere(x => x.Id > 0)", "")]
    [Arguments("var builder = q.CreateSelect<User>(); builder.AndWhere(x => x.Id == 1)", "")]
    public async Task FilterOrderWarningsAreConservative(string query, string expected)
    {
        var diagnostics = await Analyze(query);
        if (expected.Length == 0)
        {
            await Assert.That(diagnostics.Length).IsEqualTo(0);
            return;
        }

        var diagnostic = diagnostics.Single();
        await Assert.That(diagnostic.Id).IsEqualTo("SQLAOT014");
        await Assert.That(diagnostic.Severity).IsEqualTo(DiagnosticSeverity.Warning);
        await Assert.That(diagnostic.Location.SourceTree!.GetText().ToString(diagnostic.Location.SourceSpan)).IsEqualTo(expected);
        await Assert.That(diagnostic.GetMessage().Contains(expected is "Where" or "WhereRaw" ? "another AND" : "no preceding filter")).IsTrue();
    }

    /// <summary>Checks both warnings in a self-join chain with the filters reversed.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReversedFilterOrderProducesTwoWarnings()
    {
        var diagnostics = await Analyze(
            "q.CreateSelect<User>().Select(\"*\").AndWhere(x => x.Name == \"amir\")"
            + ".Where(x => x.Name.EndsWith(\"amir\")).JoinAs<User, User>(JoinType.Left, \"t0\", \"other\", (x, y) => x.Id == y.Id).Build()");
        await Assert.That(diagnostics.Length).IsEqualTo(2);
        await Assert.That(diagnostics.All(diagnostic => diagnostic is { Id: "SQLAOT014", Severity: DiagnosticSeverity.Warning })).IsTrue();
        await Assert.That(string.Join(",", diagnostics.OrderBy(diagnostic => diagnostic.Location.SourceSpan.Start).Select(diagnostic =>
            diagnostic.Location.SourceTree!.GetText().ToString(diagnostic.Location.SourceSpan)))).IsEqualTo("AndWhere,Where");
    }

    /// <summary>Checks advisory diagnostics for potentially surprising query semantics.</summary>
    /// <param name="query">The consumer query.</param>
    /// <param name="id">The diagnostic to check.</param>
    /// <param name="expected">Whether the diagnostic is expected.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id == 1).OrWhere(x => x.Id == 2).AndWhere(x => x.Id > 0)", "SQLAOT015", true)]
    [Arguments("q.CreateSelect<User>().WhereRaw(\"Id = 1\").OrWhereRaw(\"Id = 2\").AndWhereRaw(\"Id > 0\")", "SQLAOT015", true)]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id == 1).OrWhereRaw(\"Id = 2\").AndWhere(x => x.Id > 0)", "SQLAOT015", true)]
    [Arguments("q.CreateSelect<User>().WhereRaw(\"Id = 1 OR Id = 2\").AndWhereRaw(\"Id > 0\")", "SQLAOT015", false)]
    [Arguments("q.CreateDelete<User>().Where(x => x.Id == 1).OrWhere(x => x.Id == 2).AndWhere(x => x.Id > 0)", "SQLAOT015", true)]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id == 1).WhereJsonText(x => x.Name, \"$.x\", WhereOperator.Equal, \"a\", or: true).AndWhere(x => x.Id > 0)", "SQLAOT015", true)]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id == 1).OrWhere(x => x.Id == 2).WhereJsonText(x => x.Name, \"$.x\", WhereOperator.Equal, \"a\")", "SQLAOT015", true)]
    [Arguments("q.CreateSelect<User>().Where(g => g.Where(x => x.Id, WhereOperator.Equal, 1).OrWhere(x => x.Id, WhereOperator.Equal, 2).AndWhere(x => x.Id, WhereOperator.GreaterThan, 0))", "SQLAOT015", true)]
    [Arguments("q.CreateSelect<User>().Where(g => g.Where(x => x.Id, WhereOperator.Equal, 1).OrWhere(x => x.Id, WhereOperator.Equal, 2)).AndWhere(x => x.Id > 0)", "SQLAOT015", false)]
    [Arguments("q.CreateSelect<User>().OrWhere(x => x.Id == 1).AndWhere(x => x.Id > 0)", "SQLAOT015", false)]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id == 1).OrWhere(x => x.Id == 2).Select(x => new { x.Id }).Where(x => x.Id > 0)", "SQLAOT015", false)]
    [Arguments("q.CreateSelect<User>().Where(x => x.Name.EndsWith(\"*gmail.com\"))", "SQLAOT016", true)]
    [Arguments("q.CreateSelect<User>().Where(x => x.Name.EndsWith(\"*gmail.com\"), WhereOperator.Equal, true)", "SQLAOT016", true)]
    [Arguments("q.CreateSelect<User>().Where(x => x.Name.StartsWith(\"Ada%\"))", "SQLAOT016", true)]
    [Arguments("q.CreateSelect<User>().Where(x => x.Name.Contains(\"%Ada%\"))", "SQLAOT016", true)]
    [Arguments("q.CreateSelect<User>().Where(x => x.Name.EndsWith(\"@gmail.com\"))", "SQLAOT016", false)]
    [Arguments("string suffix = \"*gmail.com\"; q.CreateSelect<User>().Where(x => x.Name.EndsWith(suffix))", "SQLAOT016", false)]
    [Arguments("string suffix = \"gmail.com\"; q.CreateSelect<User>().Where(x => x.IsActive && suffix.EndsWith(\"*\"))", "SQLAOT016", false)]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Limit(5).Build()", "SQLAOT017", true)]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Limit(5).OrderBy(x => x.Id).Build()", "SQLAOT017", false)]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Limit(0).Build()", "SQLAOT017", false)]
    [Arguments("q.CreateSelect<User>().Select([x => x.Id]).Limit(5).OrderByDescending(x => x.Id).Build()", "SQLAOT017", false)]
    [Arguments("q.CreateSelect<User>().OrderBy(x => x.Id).Select(x => new { x.Id }).Limit(5).Build()", "SQLAOT017", true)]
    [Arguments("q.CreateSelect<User>().Limit(5).Select(x => new { x.Id }).OrderBy(x => x.Id).Build()", "SQLAOT017", true)]
    [Arguments("var builder = q.CreateSelect<User>(); builder.Select([x => x.Id]).Limit(5).Build()", "SQLAOT017", false)]
    public async Task AdvisoryQueryWarningsAreConservative(string query, string id, bool expected)
    {
        var matches = (await Analyze(query)).Where(diagnostic => diagnostic.Id == id).ToArray();
        await Assert.That(matches.Length).IsEqualTo(expected ? 1 : 0);
        await Assert.That(matches.All(diagnostic => diagnostic.Severity == DiagnosticSeverity.Warning)).IsTrue();
    }

    /// <summary>Checks unknown returning lists, spread elements, and directions are left to runtime validation.</summary>
    /// <param name="query">The expression to analyze.</param>
    /// <param name="parameter">The unknown runtime input.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("q.CreateDelete().From(\"Users\").AllowAllRows().Returning(columns)", "string[] columns")]
    [Arguments("q.CreateDelete().From(\"Users\").AllowAllRows().Returning(name, \"Id\")", "string name")]
    [Arguments("q.CreateDelete().From(\"Users\").AllowAllRows().Returning([..columns, \"Id\"])", "string[] columns")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id, WhereOperator.In, (int[])[..values])", "int[] values")]
    [Arguments("q.CreateDelete<User>().AllowAllRows().Returning(properties)", "System.Linq.Expressions.Expression<Func<User, object>>[] properties")]
    public async Task UnknownReturningInputsDoNotProduceWarnings(string query, string parameter)
    {
        var diagnostics = await Analyze(query, parameter);
        await Assert.That(diagnostics.Length).IsEqualTo(0);
    }

    /// <summary>
    /// Checks diagnostic locations and actionable messages.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DiagnosticsIdentifyTheInvalidPropertyAndExplainTheFix()
    {
        var unmapped = (await Analyze("q.CreateSelect<User>().Where(x => x.Hidden, WhereOperator.Equal, 1)")).Single();
        await Assert.That((await unmapped.Location.SourceTree!.GetTextAsync()).ToString(unmapped.Location.SourceSpan)).IsEqualTo("x.Hidden");
        await Assert.That(unmapped.GetMessage()).IsEqualTo("Property 'Hidden' is marked NotMapped");
        var absolute = (await Analyze("q.CreateSelect<User>().Select(x => new { Value = Math.Abs(x.Id) })")).Single();
        await Assert.That(absolute.GetMessage().Contains("consider widening the operand")).IsTrue();
    }

    /// <summary>Checks write and ordering diagnostics point at the invalid fluent call or argument.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReturningAndOrderingDiagnosticsExplainTheInvalidInput()
    {
        var query = "q.CreateDelete().From(\"Users\").AllowAllRows().Returning(\"Id\").Returning(\"Id\")";
        var returning = (await Analyze(query)).Single();
        await Assert.That(returning.Id).IsEqualTo("SQLAOT007");
        await Assert.That((await returning.Location.SourceTree!.GetTextAsync()).ToString(returning.Location.SourceSpan)).IsEqualTo(query);
        await Assert.That(returning.GetMessage()).IsEqualTo("Duplicate RETURNING column 'Id'");
        var direction = (await Analyze("q.CreateIndex(\"ix\").Column(\"Id\", (SortDirection)999)")).Single();
        await Assert.That(direction.Id).IsEqualTo("SQLAOT008");
        await Assert.That((await direction.Location.SourceTree!.GetTextAsync()).ToString(direction.Location.SourceSpan))
            .IsEqualTo("(SortDirection)999");
        await Assert.That(direction.GetMessage()).IsEqualTo("Unknown sort direction; use Ascending or Descending");
    }

    /// <summary>Gets or sets the Analyze value.</summary>
    /// <param name="query">The query value.</param>
    /// <param name="extraParameter">The extra parameter value.</param>
    /// <returns>The operation result.</returns>
    private static async Task<ImmutableArray<Diagnostic>> Analyze(string query, string extraParameter = "")
    {
        var compilation = CreateCompilation(query, extraParameter);
        var errors = compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ToArray();
        if (errors.Length != 0)
        {
            throw new InvalidOperationException(string.Join("\n", errors.Select(error => error.ToString())));
        }

        return await compilation.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new QueryAnalyzer()))
            .GetAnalyzerDiagnosticsAsync();
    }

    /// <summary>Creates a compilable consumer fixture for compiler and analyzer tests.</summary>
    /// <param name="query">The query expression.</param>
    /// <param name="extraParameter">Optional runtime inputs.</param>
    /// <returns>The consumer compilation.</returns>
    private static CSharpCompilation CreateCompilation(string query, string extraParameter = "")
    {
        var extra = extraParameter.Length == 0 ? string.Empty : ", " + extraParameter;
        var source = $$"""
            using System;
            using System.Linq;
            using System.ComponentModel.DataAnnotations.Schema;
            using Microsoft.EntityFrameworkCore;
            using SqlQueryBuilderAot;
            using SqlQueryBuilderAot.Caching.Metadata;
            using SqlQueryBuilderAot.Caching.Query;
            using SqlQueryBuilderAot.Dialects;
            using SqlQueryBuilderAot.Enums;
            using SqlQueryBuilderAot.Interfaces.Builders.Predicates;
            using SqlQueryBuilderAot.Interfaces.Builders.Queries;
            using SqlQueryBuilderAot.Interfaces.Builders.Schema;
            using SqlQueryBuilderAot.Interfaces.Builders.Writes;
            using SqlQueryBuilderAot.Interfaces.Caching;
            using SqlQueryBuilderAot.Interfaces.Dialects;
            using SqlQueryBuilderAot.Interfaces.Dialects.Json;
            using SqlQueryBuilderAot.Interfaces.Dialects.Returning;
            using SqlQueryBuilderAot.Interfaces.Dialects.Syntax;
            using SqlQueryBuilderAot.Interfaces.Output;
            using SqlQueryBuilderAot.Rendering.Plans;

            public sealed class User
            {
                public int Id { get; set; }
                public bool IsActive { get; set; }
                public short Small { get; set; }
                public ushort UnsignedShort { get; set; }
                public int? Optional { get; set; }
                public decimal Price { get; set; }
                public Guid Key { get; set; }
                public PredicateNumber Number { get; set; }
                public string? NullableName { get; set; }
                [Column("display_name")] public string Name { get; set; } = "";
                [Column("display_name")] public string DisplayName { get; set; } = "";
                public DateTime CreatedAt { get; set; }
                public DateTimeOffset Stamp { get; set; }
                public Result Whatever { get; set; } = new Result();
                public Result Other = new Result();
                [NotMapped] public int Hidden { get; set; }
            }
            public sealed class Department { public int Id { get; set; } public Guid Key { get; set; } }
            [Table("Other", Schema = "archive")]
            public sealed class OtherDatabase { public int Id { get; set; } }
            public sealed class Result { public int Value { get; set; } }
            public sealed class Pattern { public static implicit operator string(Pattern value) => "ok"; }
            public sealed class FakeCollection { public bool Contains(int value) => true; }
            public readonly struct PredicateNumber
            {
                public static bool operator >(PredicateNumber left, int right) => true;
                public static bool operator <(PredicateNumber left, int right) => false;
                public static implicit operator int(PredicateNumber value) => 0;
            }
            public static class Other
            {
                public static int Select(Func<User, int> value) => 0;
                public static bool Check(int value) => value > 0;
                public static int Compute(int value) => value + 1;
                public static string Text() => "A";
            }
            public sealed class Example
            {
                public void Run(SqlQueryBuilder q{{extra}}) { {{query}}; }
            }
            namespace Microsoft.EntityFrameworkCore
            {
                public sealed class DbFunctions { }
                public static class EF { public static DbFunctions Functions { get; } = new DbFunctions(); }
                public static class DbFunctionsExtensions
                {
                    public static bool Like(this DbFunctions functions, string value, string pattern) => throw new NotSupportedException();
                    public static bool Like(this DbFunctions functions, string value, string pattern, string escape) => throw new NotSupportedException();
                }
            }
            """;
        var tree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Preview));
        var platform = (string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!;
        var references = platform.Split(Path.PathSeparator)
            .Append(typeof(SqlQueryBuilder).Assembly.Location)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(path => MetadataReference.CreateFromFile(path));
        return CSharpCompilation.Create(
            "AnalyzerExample",
            [tree],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    }
}
