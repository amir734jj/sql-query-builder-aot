// This file is part of SqlQueryBuilderAot.

namespace SqlQueryBuilderAot.Demo.UI;

internal static class DemoExamples
{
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
    ];
}
