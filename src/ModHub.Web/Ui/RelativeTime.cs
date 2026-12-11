namespace ModHub.Web.Ui;

public enum RelativeUnit { JustNow, Minutes, Hours, Days, Date }

public readonly record struct RelativeAge(RelativeUnit Unit, int Count);

public static class RelativeTime
{
    public static RelativeAge Compute(DateTimeOffset value, DateTimeOffset now)
    {
        var age = now - value;
        if (age < TimeSpan.FromMinutes(1))
        {
            return new RelativeAge(RelativeUnit.JustNow, 0);
        }

        if (age < TimeSpan.FromHours(1))
        {
            return new RelativeAge(RelativeUnit.Minutes, (int)age.TotalMinutes);
        }

        if (age < TimeSpan.FromDays(1))
        {
            return new RelativeAge(RelativeUnit.Hours, (int)age.TotalHours);
        }

        return age < TimeSpan.FromDays(30)
            ? new RelativeAge(RelativeUnit.Days, (int)age.TotalDays)
            : new RelativeAge(RelativeUnit.Date, 0);
    }
}
