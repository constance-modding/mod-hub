using ModHub.Web.Data.Entities;

namespace ModHub.Web.Content;

internal static class Visibility
{
    public static bool IsPublic(ModSnapshot snapshot, ModPage? page) =>
        !snapshot.IsRemoved && !snapshot.IsHiddenInDatabase && page is not { IsHidden: true };
}
