namespace LoadShedWatch.App;

// One place for all user-facing time text: everything AM/PM, everywhere.
public static class Fmt
{
    public static string Hour(int h) => new DateTime(2000, 1, 1, h, 0, 0).ToString("h tt");
    public static string HourRange(int h) => $"{Hour(h)} – {Hour((h + 1) % 24)}";
    public static string Time(DateTime dt) => dt.ToString("yyyy-MM-dd h:mm tt");
    public static string ShortTime(DateTime dt) => dt.ToString("h:mm tt");
}
