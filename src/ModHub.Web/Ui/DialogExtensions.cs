using BlazorBlueprint.Components;
using Microsoft.Extensions.Localization;

namespace ModHub.Web.Ui;

public static class DialogExtensions
{
    public static async Task<bool> AskAsync(this DialogService dialogs, IStringLocalizer localizer, string title, string text, string? confirmKey = null)
    {
        var result = await dialogs.ConfirmAsync(title, text, new ConfirmDialogOptions
        {
            Destructive = true,
            ConfirmText = localizer[confirmKey ?? "Common.Delete"].Value,
            CancelText = localizer["Common.Cancel"].Value,
        });
        return result.Confirmed;
    }
}
