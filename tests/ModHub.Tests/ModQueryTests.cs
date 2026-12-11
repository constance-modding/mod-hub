using ModHub.Web.Content;
using ModHub.Web.Ui;

namespace ModHub.Tests;

public class ModQueryTests
{
    private static ModListItem Item(string id, string name, string author = "a", string? summary = null, string[]? tags = null, long downloads = 0, double rating = 0, int ratings = 0, int day = 1) =>
        new(id, name, author, summary, null, tags ?? [], downloads, "1.0.0", rating, ratings, new DateTimeOffset(2026, 1, day, 0, 0, 0, TimeSpan.Zero));

    private static readonly ModListItem[] Mods =
    [
        Item("a", "Alpha", "zed", "Map helper", ["map"], downloads: 5, rating: 4.5, ratings: 3, day: 2),
        Item("b", "Beta", "amy", "Difficulty", ["gameplay"], downloads: 50, rating: 5, ratings: 1, day: 3),
        Item("c", "Gamma", "bob", null, ["map", "tools"], downloads: 20, day: 1),
    ];

    [Fact]
    public void Parse_NormalizesInput()
    {
        var query = ModQuery.Parse("  map ", "", "NAME", -3);

        Assert.Equal("map", query.Search);
        Assert.Null(query.Tag);
        Assert.Equal(ModSort.Name, query.Sort);
        Assert.Equal(1, query.Page);
        Assert.Equal(ModSort.Downloads, ModQuery.Parse(null, null, "bogus", null).Sort);
    }

    [Fact]
    public void Apply_FiltersBySearchAndTag()
    {
        Assert.Equal(["Alpha"], ModQuery.Parse("map", null, null, null).Apply(Mods).Items.Where(m => m.Author == "zed").Select(m => m.Name));
        Assert.Equal(["Alpha", "Gamma"], ModQuery.Parse(null, "MAP", "name", null).Apply(Mods).Items.Select(m => m.Name));
        Assert.Equal(["Beta"], ModQuery.Parse("amy", null, null, null).Apply(Mods).Items.Select(m => m.Name));
    }

    [Fact]
    public void Apply_SortsAndPages()
    {
        Assert.Equal(["Beta", "Gamma", "Alpha"], ModQuery.Parse(null, null, "downloads", null).Apply(Mods).Items.Select(m => m.Name));
        Assert.Equal(["Beta", "Alpha", "Gamma"], ModQuery.Parse(null, null, "rating", null).Apply(Mods).Items.Select(m => m.Name));
        Assert.Equal(["Beta", "Alpha", "Gamma"], ModQuery.Parse(null, null, "updated", null).Apply(Mods).Items.Select(m => m.Name));

        var many = Enumerable.Range(0, 30).Select(i => Item("m" + i, "Mod" + i.ToString("00"))).ToList();
        var second = ModQuery.Parse(null, null, "name", 2).Apply(many);
        Assert.Equal(6, second.Items.Count);
        Assert.Equal(2, second.Pages);
        Assert.Equal(30, second.Total);
        Assert.Equal(2, ModQuery.Parse(null, null, null, 99).Apply(many).Page);
    }

    [Fact]
    public void ToQueryString_RoundTripsNonDefaults()
    {
        var query = ModQuery.Parse("a b", "map", "rating", 2);

        Assert.Equal("?q=a%20b&tag=map&sort=rating&page=2", query.ToQueryString());
        Assert.Equal("?q=a%20b&tag=map&sort=rating", query.ToQueryString(page: 1));
        Assert.Equal("", ModQuery.Parse(null, null, null, null).ToQueryString());
    }
}
