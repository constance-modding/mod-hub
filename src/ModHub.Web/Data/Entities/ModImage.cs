namespace ModHub.Web.Data.Entities;

public enum ModImageKind
{
    Banner,
    Screenshot,
}

public sealed class ModImage
{
    public int Id { get; set; }
    public required string ModId { get; set; }
    public ModImageKind Kind { get; set; }
    public string? Caption { get; set; }
    public int Order { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public required string Hash { get; set; }
}
