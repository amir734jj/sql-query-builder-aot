// This file is part of SqlQueryBuilderAot.

namespace Core.Tests;

using System.Globalization;
using SqlQueryBuilderAot;
using SqlQueryBuilderAot.Caching;
using SqlQueryBuilderAot.Dialects;
using SqlQueryBuilderAot.Enums;

/// <summary>
/// Tests rendered query previews and parameters.
/// </summary>
public sealed class BuiltQueryTests
{
    private static readonly SelectQueryBuilder Queries = new(new SqliteDialect(), new LruQueryCache());

    /// <summary>
    /// Checks that preview substitution preserves identifiers and query parameters.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PreviewSubstitutesOnlyRealPlaceholdersWithoutChangingTheQuery()
    {
        var query = Queries.CreateSelect().Select("@p0").From("Rows@p10\"x")
            .Where("Name", WhereOperator.Equal, "O'Brien @p1")
            .Where("Id", WhereOperator.In, Enumerable.Range(1, 11).ToArray())
            .Build();
        var sql = query.Sql;
        var preview = query.ToString();

        await Assert.That(preview).IsEqualTo(
            "SELECT \"@p0\" FROM \"Rows@p10\"\"x\" WHERE \"Name\" = 'O''Brien @p1' AND \"Id\" IN (1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11)");
        await Assert.That(query.Sql).IsEqualTo(sql);
        await Assert.That(query.Parameters.Count).IsEqualTo(12);
        await Assert.That(query.Parameters[0].Value).IsEqualTo("O'Brien @p1");
        await Assert.That(query.Parameters[11].Name).IsEqualTo("@p11");
        await Assert.That(query.Parameters[11].Value).IsEqualTo(11);
        await Assert.That(query.ToString()).IsEqualTo(preview);
    }

    /// <summary>
    /// Checks that common values are formatted independently of the current culture.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PreviewFormatsCommonValuesIndependentlyOfCurrentCulture()
    {
        var query = Queries.CreateSelect().Select("Id").From("Values")
            .Where("Decimal", WhereOperator.Equal, 12.5m)
            .Where("Double", WhereOperator.Equal, 0.125)
            .Where("Float", WhereOperator.Equal, 0.5f)
            .Where("Boolean", WhereOperator.Equal, true)
            .Where("Character", WhereOperator.Equal, '\'')
            .Where("Enum", WhereOperator.Equal, SortDirection.Descending)
            .Where("Guid", WhereOperator.Equal, Guid.Parse("01234567-89ab-cdef-0123-456789abcdef"))
            .Where("DateTime", WhereOperator.Equal, new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc))
            .Where("Offset", WhereOperator.Equal, new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(-5)))
            .Where("Date", WhereOperator.Equal, new DateOnly(2026, 1, 2))
            .Where("Time", WhereOperator.Equal, new TimeOnly(3, 4, 5))
            .Where("Span", WhereOperator.Equal, new TimeSpan(1, 2, 3))
            .Where("Binary", WhereOperator.Equal, new byte[] { 0, 255 })
            .Where("DbNull", WhereOperator.Equal, DBNull.Value)
            .Build();
        var originalCulture = CultureInfo.CurrentCulture;
        string? preview;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            preview = query.ToString();
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }

        await Assert.That(preview).IsEqualTo(
            "SELECT \"Id\" FROM \"Values\" WHERE \"Decimal\" = 12.5 AND \"Double\" = 0.125 AND \"Float\" = 0.5 AND \"Boolean\" = 1 AND \"Character\" = '''' AND \"Enum\" = 1 AND \"Guid\" = '01234567-89ab-cdef-0123-456789abcdef' AND \"DateTime\" = '2026-01-02T03:04:05.0000000Z' AND \"Offset\" = '2026-01-02T03:04:05.0000000-05:00' AND \"Date\" = '2026-01-02' AND \"Time\" = '03:04:05.0000000' AND \"Span\" = '01:02:03' AND \"Binary\" = X'00FF' AND \"DbNull\" IS NULL");
    }

    /// <summary>
    /// Checks invariant formatting and rejection of non-finite half-precision values.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task HalfPreviewsStayInvariantAndRejectNonFiniteValues()
    {
        var query = Queries.CreateSelect().Select("Id").From("Rows")
            .Where("Factor", WhereOperator.Equal, (Half)0.5f).Build();
        var culture = CultureInfo.CurrentCulture;
        string? preview;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            preview = query.ToString();
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }

        await Assert.That(preview).IsEqualTo("SELECT \"Id\" FROM \"Rows\" WHERE \"Factor\" = 0.5");
        foreach (var value in new[] { Half.NaN, Half.PositiveInfinity, Half.NegativeInfinity })
        {
            await Assert.That(() => Queries.CreateSelect().Select("Id").From("Rows")
                .Where("Factor", WhereOperator.Equal, value).Build().ToString()).Throws<NotSupportedException>();
            await Assert.That(() => Queries.CreateTable().Table("Rows").Column("Factor", ColumnType.Real)
                .Default("Factor", value).Build()).Throws<NotSupportedException>();
        }
    }

    /// <summary>
    /// Checks that unrecognized formattable values are rejected as SQL literals.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UnknownFormattableValuesAreNotTreatedAsPlatformScalars()
    {
        var value = new UnsupportedFormattable();
        await Assert.That(() => Queries.CreateSelect().Select("Id").From("Rows")
            .Where("Id", WhereOperator.Equal, value).Build().ToString()).Throws<NotSupportedException>();
        await Assert.That(() => Queries.CreateTable().Table("Rows").Column("Day", ColumnType.Date)
            .Default("Day", value)).Throws<ArgumentException>();
    }

    /// <summary>
    /// Checks that previews include nested subquery and HAVING values.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PreviewIncludesNestedExistsAndHavingValues()
    {
        var query = Queries.CreateSelect<UserRow>().Select(AggregateFunction.Count)
            .Where(user => user.Id, WhereOperator.In, new[] { 1, 2 })
            .WhereExists<DepartmentRow>(subquery => subquery
                .Where(department => department.Name, WhereOperator.Equal, "Engineering"))
            .Having(AggregateFunction.Count, WhereOperator.GreaterThan, 1)
            .Build();

        await Assert.That(query.ToString()).IsEqualTo(
            "SELECT COUNT(*) FROM \"Users\" WHERE \"Id\" IN (1, 2) AND EXISTS (SELECT 1 FROM \"Departments\" WHERE \"label\" = 'Engineering') HAVING COUNT(*) > 1");
        await Assert.That(query.Sql).IsEqualTo(
            "SELECT COUNT(*) FROM \"Users\" WHERE \"Id\" IN (@p0, @p1) AND EXISTS (SELECT 1 FROM \"Departments\" WHERE \"label\" = @p2) HAVING COUNT(*) > @p3");
    }

    /// <summary>
    /// Checks previews with no parameters and unsupported parameter values.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PreviewPreservesQueriesWithoutParametersAndRejectsUnsupportedValues()
    {
        var query = Queries.CreateSelect().Select("Name").From("Users")
            .Where("Name", WhereOperator.Equal, null).Build();
        await Assert.That(query.ToString()).IsEqualTo("SELECT \"Name\" FROM \"Users\" WHERE \"Name\" IS NULL");
        await Assert.That(() => Queries.CreateSelect().Select("Id").From("Users")
            .Where("Id", WhereOperator.Equal, new object()).Build().ToString()).Throws<NotSupportedException>();
        await Assert.That(() => Queries.CreateSelect().Select("Id").From("Users")
            .Where("Id", WhereOperator.Equal, double.NaN).Build().ToString()).Throws<NotSupportedException>();
    }

    /// <summary>Gets or sets the UnsupportedFormattable value.</summary>
    private sealed class UnsupportedFormattable : IFormattable
    {
        /// <summary>Gets or sets the ToString value.</summary>
        /// <param name="format">The format value.</param>
        /// <param name="formatProvider">The format provider value.</param>
        /// <returns>The operation result.</returns>
        public string ToString(string? format, IFormatProvider? formatProvider)
        {
            throw new InvalidOperationException("Unsupported formatters must not be invoked.");
        }
    }
}
