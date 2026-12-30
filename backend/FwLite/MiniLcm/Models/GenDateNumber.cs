namespace MiniLcm.Models;

public enum GenDatePrecision { Before = 0, Exact = 1, Approximate = 2, After = 3 }

/// <summary>
/// A date the way FieldWorks writes it in its file: year, month, day and precision in one number, yyyymmddp, negative for BC.
/// So it is stored as FieldWorks has it, and AD dates sort as numbers. Month, day and year are 0 when unknown
/// </summary>
public readonly record struct GenDateNumber(int Year, int Month, int Day, GenDatePrecision Precision, bool IsBc)
{
    /// <returns>Null for no date, and for a number that isn't a date: FieldWorks can't read those either</returns>
    public static GenDateNumber? Read(int number)
    {
        var digits = Math.Abs((long)number);
        var date = new GenDateNumber((int)(digits / 100000), (int)(digits / 1000 % 100), (int)(digits / 10 % 100), (GenDatePrecision)(digits % 10), number < 0);
        if (date is { Year: 0, Month: 0, Day: 0 } || date.Precision > GenDatePrecision.After || date.Month > 12) return null;
        if (date.IsBc && date is not { Month: 0, Day: 0 }) return null;
        if (date.Month == 0) return date.Day == 0 ? date : null;
        // Without a year it can be a leap year
        return date.Day <= DateTime.DaysInMonth(date.Year == 0 ? 2000 : date.Year, date.Month) ? date : null;
    }
}
