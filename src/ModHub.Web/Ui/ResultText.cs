using Microsoft.Extensions.Localization;
using ModHub.Web.Common;

namespace ModHub.Web.Ui;

public static class ResultText
{
    public static string Text(this IStringLocalizer localizer, Result result) => result.Error switch
    {
        ServiceError.None => "",
        ServiceError.Invalid => result.Message ?? localizer["Error.Invalid"].Value,
        _ => localizer["Error." + result.Error].Value,
    };
}
