using System.ComponentModel.DataAnnotations.Schema;

[Table("SampleBadges")]
public sealed class Badge
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public string Label { get; set; } = string.Empty;
}