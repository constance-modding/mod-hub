using BlazorBlueprint.Components;
using Microsoft.Extensions.Localization;

namespace ModHub.Web.Ui;

public static class DialogExtensions
{
    public static async Task<bool> AskAsync(this DialogService dialogs, IStringLocalizer localizer, string title, string text)
    {
        var result = await dialogs.ConfirmAsync(title, text, new ConfirmDialogOptions
        {
            Destructive = true,
            ConfirmText = localizer["Common.Confirm"].Value,
            CancelText = localizer["Common.Cancel"].Value,
        });
        return result.Confirmed;
    }
}
