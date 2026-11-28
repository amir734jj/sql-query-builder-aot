namespace SqlQueryBuilderAot.Enums;

public enum AggregateFunction
{
    Count,
    Sum,
    Average,
    Min,
    Max
}

public enum SortDirection
{
    Ascending,
    Descending
}

public enum JoinType
{
    Inner,
    Left,
    Right,
    Full,
    Cross
}

public enum JoinInclusivity
{
    Inclusive,
    Exclusive
}

public enum WhereOperator
{
    Equal,
    NotEqual,
    GreaterThan,
    GreaterThanOrEqual,
    LessThan,
    LessThanOrEqual,
    Like,
    In,
    Between,
    IsNull,
    IsNotNull
}
