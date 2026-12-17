// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Demo.UI;

/// <summary>Provides the preset programs shown in the playground's examples dropdown.</summary>
internal static class DemoExamples
{
    /// <summary>Gets the example names and C# sources, in dropdown order.</summary>
    internal static IReadOnlyList<(string Name, string Source)> All { get; } =
    [
        ("Select and filter", """
        using System;
        using System.ComponentModel.DataAnnotations.Schema;
        using SqlQueryBuilderAot;
        using SqlQueryBuilderAot.Dialects;
        using SqlQueryBuilderAot.Enums;

        var builder = new SqlQueryBuilder(new PostgreSqlDialect());
        var query = builder.CreateSelect<User>()
            .Select(user => user.Id, user => user.Name)
            .Where(user => new[] { 1, 2, 3 }.Contains(user.Id))
            .Where(user => user.Name, WhereOperator.Like, "Ada%")
            .OrderBy(user => user.Id)
            .Build();

        Console.WriteLine(query.ToString(formatted: true, inlineParameters: true));

        [Table("Users")]
        public class User
        {
            public int Id { get; set; }
            public string Name { get; set; } = "";
        }
        """),
        ("Left join", """
        using System;
        using System.ComponentModel.DataAnnotations.Schema;
        using SqlQueryBuilderAot;
        using SqlQueryBuilderAot.Dialects;
        using SqlQueryBuilderAot.Enums;

        var builder = new SqlQueryBuilder(new PostgreSqlDialect());
        var query = builder.CreateSelect<User>()
            .Select([user => user.Name])
            .Join<Department>(JoinType.Left, (user, department) => user.DepartmentId == department.Id)
            .Select<Department>(department => department.Name)
            .Build();

        Console.WriteLine(query.ToString(formatted: true, inlineParameters: true));

        [Table("Users")]
        public class User
        {
            public string Name { get; set; } = "";
            public int? DepartmentId { get; set; }
        }

        [Table("Departments")]
        public class Department
        {
            public int Id { get; set; }
            public string Name { get; set; } = "";
        }
        """),
        ("Group by and count", """
        using System;
        using System.ComponentModel.DataAnnotations.Schema;
        using SqlQueryBuilderAot;
        using SqlQueryBuilderAot.Dialects;
        using SqlQueryBuilderAot.Enums;

        var builder = new SqlQueryBuilder(new PostgreSqlDialect());
        var query = builder.CreateSelect<User>()
            .Select([user => user.DepartmentId])
            .Select(AggregateFunction.Count, alias: "UserCount")
            .GroupBy(user => user.DepartmentId)
            .Having(AggregateFunction.Count, WhereOperator.GreaterThan, 1)
            .OrderBy(user => user.DepartmentId)
            .Build();

        Console.WriteLine(query.ToString(formatted: true, inlineParameters: true));

        [Table("Users")]
        public class User
        {
            public int DepartmentId { get; set; }
        }
        """),
        ("Optimize a query plan", """
        using System;
        using SqlQueryBuilderAot;
        using SqlQueryBuilderAot.Dialects;
        using SqlQueryBuilderAot.Enums;
        using SqlQueryBuilderAot.Rendering.Plans;

        var dialect = new PostgreSqlDialect();
        var builder = new SqlQueryBuilder(dialect);
        var plan = builder.CreateSelect()
            .From("Users")
            .Select("Id", "Name")
            .Where("Name", WhereOperator.Equal, "Ada")
            .AndWhere("Name", WhereOperator.Equal, "Ada")
            .BuildPlan();

        var renderer = new SqlQueryRenderer(dialect);
        var optimizer = new QueryPlanOptimizer();

        Console.WriteLine("Before optimization:");
        Console.WriteLine(renderer.Render(plan).ToString(formatted: true, inlineParameters: true));
        Console.WriteLine();
        Console.WriteLine("After optimization:");
        Console.WriteLine(renderer.Render(optimizer.Optimize(plan)).ToString(formatted: true, inlineParameters: true));
        """),
        ("Insert and return a row", """
        using System;
        using System.ComponentModel.DataAnnotations.Schema;
        using SqlQueryBuilderAot;
        using SqlQueryBuilderAot.Dialects;

        var builder = new SqlQueryBuilder(new PostgreSqlDialect());
        var query = builder.CreateInsert<User>()
            .Value(user => user.Name, "Ada")
            .Returning(user => user.Id, user => user.Name)
            .Build();

        Console.WriteLine(query.ToString(formatted: true, inlineParameters: true));

        [Table("Users")]
        public class User
        {
            public int Id { get; set; }
            public string Name { get; set; } = "";
        }
        """),
        ("Update and return rows", """
        using System;
        using System.ComponentModel.DataAnnotations.Schema;
        using SqlQueryBuilderAot;
        using SqlQueryBuilderAot.Dialects;
        using SqlQueryBuilderAot.Enums;

        var builder = new SqlQueryBuilder(new PostgreSqlDialect());
        var query = builder.CreateUpdate<User>()
            .Set(user => user.Name, "Ada Lovelace")
            .Where(user => user.Id, WhereOperator.Equal, 1)
            .Returning(user => user.Id, user => user.Name)
            .Build();

        Console.WriteLine(query.ToString(formatted: true, inlineParameters: true));

        [Table("Users")]
        public class User
        {
            public int Id { get; set; }
            public string Name { get; set; } = "";
        }
        """),
        ("Delete and return rows", """
        using System;
        using System.ComponentModel.DataAnnotations.Schema;
        using SqlQueryBuilderAot;
        using SqlQueryBuilderAot.Dialects;
        using SqlQueryBuilderAot.Enums;

        var builder = new SqlQueryBuilder(new PostgreSqlDialect());
        var query = builder.CreateDelete<User>()
            .Where(user => user.Id, WhereOperator.Equal, 2)
            .Returning(user => user.Id, user => user.Name)
            .Build();

        Console.WriteLine(query.ToString(formatted: true, inlineParameters: true));

        [Table("Users")]
        public class User
        {
            public int Id { get; set; }
            public string Name { get; set; } = "";
        }
        """),
        ("Create table", """
        using System;
        using SqlQueryBuilderAot;
        using SqlQueryBuilderAot.Dialects;
        using SqlQueryBuilderAot.Enums;

        var builder = new SqlQueryBuilder(new PostgreSqlDialect());
        var query = builder.CreateTable()
            .Table("Users")
            .IfNotExists()
            .Column("Id", ColumnType.Integer)
            .Column("Name", ColumnType.Text, nullable: false)
            .PrimaryKey("Id")
            .AutoIncrement("Id")
            .Build();

        Console.WriteLine(query.ToString(formatted: true, inlineParameters: true));
        """),
        ("Alter table", """
        using System;
        using SqlQueryBuilderAot;
        using SqlQueryBuilderAot.Dialects;
        using SqlQueryBuilderAot.Enums;

        var builder = new SqlQueryBuilder(new PostgreSqlDialect());
        var query = builder.CreateAlterTable()
            .Table("Users")
            .AddColumn("Active", ColumnType.Boolean, nullable: false)
            .Default(true)
            .Build();

        Console.WriteLine(query.ToString(formatted: true, inlineParameters: true));
        """),
        ("Drop table", """
        using System;
        using SqlQueryBuilderAot;
        using SqlQueryBuilderAot.Dialects;

        var builder = new SqlQueryBuilder(new PostgreSqlDialect());
        var query = builder.CreateDropTable()
            .Table("Users")
            .IfExists()
            .Build();

        Console.WriteLine(query.ToString(formatted: true, inlineParameters: true));
        """),
    ];
}
