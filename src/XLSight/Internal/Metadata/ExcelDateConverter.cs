namespace XLSight.Internal.Metadata;

internal static class ExcelDateConverter
{
    private static readonly DateTime s_base1900BeforeLeapBug = new(1899, 12, 31);
    private static readonly DateTime s_base1900AfterLeapBug = new(1899, 12, 30);
    private static readonly DateTime s_base1904 = new(1904, 1, 1);

    // Days from each origin to 10000-01-01. AddDays truncates the fractional day to whole
    // ticks, so any serial below this limit maps to a time before 10000-01-01. Excel's last
    // date is 9999-12-31 as well.
    private static readonly double s_limit1900 = DaysToEndOfRange(s_base1900AfterLeapBug);
    private static readonly double s_limit1904 = DaysToEndOfRange(s_base1904);

    /// <summary>
    /// Converts an Excel serial date number to a <see cref="DateTime"/>.
    /// Returns <see langword="null"/> for invalid serials: negative, NaN, past 9999-12-31,
    /// or the phantom Feb 29, 1900.
    /// </summary>
    internal static DateTime? FromSerial(double serial, bool isDate1904)
    {
        if (double.IsNaN(serial) || serial < 0 || serial >= (isDate1904 ? s_limit1904 : s_limit1900))
        {
            return null;
        }

        if (isDate1904)
        {
            return s_base1904.AddDays(serial);
        }

        // 1900 date system
        if (serial == 0)
        {
            return DateTime.MinValue;
        }

        if (serial < 1)
        {
            return DateTime.MinValue.AddDays(serial);
        }

        if (serial < 60)
        {
            // serial 1 = Jan 1, 1900 … serial 59 = Feb 28, 1900
            return s_base1900BeforeLeapBug.AddDays(serial);
        }

        if (serial < 61)
        {
            // Phantom "Feb 29, 1900" — this date does not exist
            return null;
        }

        // serial >= 61: offset by one to skip the phantom leap day
        // 1899-12-30 + 61 = Mar 1, 1900 ✓
        return s_base1900AfterLeapBug.AddDays(serial);
    }

    private static double DaysToEndOfRange(DateTime origin) =>
        (DateTime.MaxValue - origin).Days + 1;
}
