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
    [Arguments("q.CreateSelect<User>().OrderBy(x => x.Id, (SortDirection)999)", "SQLAOT008")]
    [Arguments("q.CreateSelect().OrderBy(\"Id\", (SortDirection)(-1))", "SQLAOT008")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Hidden, WhereOperator.Equal, 1)", "SQLAOT001")]
    [Arguments("q.CreateSelect<User>().Select([x => x.Hidden])", "SQLAOT001")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id, WhereOperator.In, new int[0])", "SQLAOT002")]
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
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = x.Name.ToUpper() })", "SQLAOT003")]
    [Arguments("q.CreateSelect<User>().Select(x => x.Id % 0, \"Value\")", "SQLAOT003")]
    [Arguments("q.CreateSelect<User>().Select(x => new Result { Value = x.Name.Length })", "SQLAOT003")]
    [Arguments("q.CreateSelect<User>().Select(x => new { Value = x.Name == \"Ada\" ? 1 : 0 })", "SQLAOT003")]
    [Arguments("q.CreateSelect<User>().Select(x => new { })", "SQLAOT003")]
    [Arguments("q.CreateSelect<User>().Select(x => new { Name = x.Name, name = x.Name })", "SQLAOT003")]
    [Arguments("q.CreateSelect<User>().WhereInSubquery<User>(x => x.Id, s => s.Select(x => x.Id, x => x.Name))", "SQLAOT004")]
    [Arguments("q.CreateSelect<User>().WhereJsonText(x => x.Name, \"$.name\", WhereOperator.Equal, 1)", "SQLAOT002")]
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
    [Arguments("q.CreateSelect<User>().Select(AggregateFunction.Count).Having(x => x.Name, WhereOperator.Equal, \"Ada\").Build()", "SQLAOT005")]
    [Arguments("q.CreateSelect().Select(\"Name\").Select(AggregateFunction.Count).From(\"Users\").Build()", "SQLAOT005")]
    [Arguments("q.CreateSelect<User>().GroupBy(x => x.Id).Having(x => x.Name, WhereOperator.Equal, \"Ada\").Build()", "SQLAOT005")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Left)", "SQLAOT006")]
    [Arguments("q.CreateSelect<User>().Join<Department>((JoinType)999, (x, y) => x.Id == y.Id)", "SQLAOT006")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Left, (x, y) => x.Id == y.Id, (JoinInclusivity)999)", "SQLAOT006")]
    [Arguments("q.CreateSelect().From(\"Users\").JoinSubquery(JoinType.Left, s => s.Select(\"Id\").From(\"Users\"), \"d\")", "SQLAOT006")]
    [Arguments("q.CreateSelect().From(\"Users\").JoinSubquery(JoinType.Cross, s => s.Select(\"Id\").From(\"Users\"), \"d\", \"Id\", \"Id\")", "SQLAOT006")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Cross, (x, y) => x.Id == y.Id)", "SQLAOT006")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Left, (x, y) => x.Id > y.Id)", "SQLAOT006")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Left, (x, y) => x.Id == x.Id)", "SQLAOT006")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Left, (x, y) => x.Key == y.Key)", "SQLAOT006")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Inner, (x, y) => x.Id == y.Id, JoinInclusivity.Exclusive)", "SQLAOT006")]
    [Arguments("new SqlQueryBuilder(new MySqlDialect(), new NoCacheQueryCache(), new NoCacheMetadataCache()).CreateSelect<User>().Join<Department>(JoinType.Full, (x, y) => x.Id == y.Id)", "SQLAOT006")]
    [Arguments("new SqlQueryBuilder(new MariaDbDialect(), new NoCacheQueryCache(), new NoCacheMetadataCache()).CreateSelect<User>().Join<Department>(JoinType.Full, (x, y) => x.Id == y.Id)", "SQLAOT006")]
    public async Task ReportsProvablyInvalidQueries(string query, string expectedId)
    {
        var diagnostics = await Analyze(query);
        await Assert.That(string.Join(",", diagnostics.Select(diagnostic => diagnostic.Id))).IsEqualTo(expectedId);
    }

    /// <summary>
    /// Checks that supported query expressions do not produce diagnostics.
    /// </summary>
    /// <param name="query">The query expression to analyze.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("q.CreateSelect<User>().Where(x => x.Name, WhereOperator.Equal, DBNull.Value)")]
    [Arguments("q.CreateSelect<User>().WhereJsonText(x => x.Name, \"$.name\", WhereOperator.In, new[] { \"Ada\", \"Grace\" })")]
    [Arguments("q.CreateUpdate<User>().SetJson(x => x.Name, \"{}\").SetJsonPath(x => x.Name, \"$.active\", \"true\").WhereJsonText(x => x.Name, \"$.name\", WhereOperator.Equal, \"Ada\").Build()")]
    [Arguments("q.CreateInsert<User>().ValueJson(x => x.Name, \"{}\").Build()")]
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
    [Arguments("q.CreateSelect<User>().OrderBy(x => x.Id, SortDirection.Descending)")]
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
    [Arguments("q.CreateSelect<User>().GroupBy(x => x.Name).Having(x => x.Name, WhereOperator.Equal, \"Ada\").Select([x => x.Name]).Build()")]
    [Arguments("q.CreateSelect().From(\"Users\").Select(\"DISPLAY_NAME\").Select(AggregateFunction.Count).GroupBy(\"display_name\").Build()")]
    [Arguments("q.CreateSelect<User>().Join<Department>(JoinType.Left, (x, y) => x.Id == y.Id)")]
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

    /// <summary>Checks unknown returning lists, spread elements, and directions are left to runtime validation.</summary>
    /// <param name="query">The expression to analyze.</param>
    /// <param name="parameter">The unknown runtime input.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("q.CreateDelete().From(\"Users\").AllowAllRows().Returning(columns)", "string[] columns")]
    [Arguments("q.CreateDelete().From(\"Users\").AllowAllRows().Returning(name, \"Id\")", "string name")]
    [Arguments("q.CreateDelete().From(\"Users\").AllowAllRows().Returning([..columns, \"Id\"])", "string[] columns")]
    [Arguments("q.CreateSelect<User>().Where(x => x.Id, WhereOperator.In, (int[])[..values])", "int[] values")]
    [Arguments("q.CreateSelect<User>().OrderBy(x => x.Id, direction)", "SortDirection direction")]
    [Arguments("q.CreateDelete<User>().AllowAllRows().Returning(properties)", "System.Linq.Expressions.Expression<Func<User, object>>[] properties")]
    public async Task UnknownReturningAndOrderingInputsDoNotProduceWarnings(string query, string parameter)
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
        var direction = (await Analyze("q.CreateSelect<User>().OrderBy(x => x.Id, (SortDirection)999)")).Single();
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
        var extra = extraParameter.Length == 0 ? string.Empty : ", " + extraParameter;
        var source = $$"""
            using System;
            using System.ComponentModel.DataAnnotations.Schema;
            using SqlQueryBuilderAot;
            using SqlQueryBuilderAot.Caching.Metadata;
            using SqlQueryBuilderAot.Caching.Query;
            using SqlQueryBuilderAot.Dialects;
            using SqlQueryBuilderAot.Enums;
            using SqlQueryBuilderAot.Interfaces;

            public sealed class User
            {
                public int Id { get; set; }
                public short Small { get; set; }
                public ushort UnsignedShort { get; set; }
                public int? Optional { get; set; }
                public Guid Key { get; set; }
                [Column("display_name")] public string Name { get; set; } = "";
                [Column("display_name")] public string DisplayName { get; set; } = "";
                [NotMapped] public int Hidden { get; set; }
            }
            public sealed class Department { public int Id { get; set; } public Guid Key { get; set; } }
            public sealed class Result { public int Value { get; set; } }
            public sealed class Pattern { public static implicit operator string(Pattern value) => "ok"; }
            public static class Other { public static int Select(Func<User, int> value) => 0; }
            public sealed class Example
            {
                public void Run(SqlQueryBuilder q{{extra}}) { {{query}}; }
            }
            """;
        var tree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Preview));
        var platform = (string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!;
        var references = platform.Split(Path.PathSeparator)
            .Append(typeof(SqlQueryBuilder).Assembly.Location)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create(
            "AnalyzerExample",
            [tree],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var errors = compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ToArray();
        if (errors.Length != 0)
        {
            throw new InvalidOperationException(string.Join("\n", errors.Select(error => error.ToString())));
        }

        return await compilation.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new QueryAnalyzer()))
            .GetAnalyzerDiagnosticsAsync();
    }
}
