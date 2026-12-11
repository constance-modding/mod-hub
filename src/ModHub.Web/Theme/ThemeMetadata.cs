using System.Text.Json;
using System.Text.Json.Serialization;

namespace ModHub.Web.Theme;

public sealed class ThemeMetadata
{
    public Dictionary<string, ThemeImageInfo> Images { get; set; } = new();
    public Dictionary<string, ThemeFontInfo> Fonts { get; set; } = new();

    public static ThemeMetadata? Parse(string json) =>
        JsonSerializer.Deserialize<ThemeMetadata>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
}

public sealed class ThemeImageInfo
{
    public string File { get; set; } = "";
    public int Width { get; set; }
    public int Height { get; set; }
    public int Left { get; set; }
    public int Bottom { get; set; }
    public int Right { get; set; }
    public int Top { get; set; }

    [JsonIgnore]
    public bool HasSlices => Left + Right + Top + Bottom > 0;
}

public sealed class ThemeFontInfo
{
    public string File { get; set; } = "";
}
