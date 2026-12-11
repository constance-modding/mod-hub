using BlazorBlueprint.Components;

namespace ModHub.Web.Ui;

public static class ToastExtensions
{
    public const int Duration = 3000;

    public static void Ok(this ToastService toasts, string text) =>
        toasts.Show(text, "", ToastVariant.Success, Duration);

    public static void Fail(this ToastService toasts, string title, string text) =>
        toasts.Show(text, title, ToastVariant.Destructive, 5000);
}
