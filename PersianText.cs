using System.Globalization;
using System.Text.RegularExpressions;

namespace ContractCheck;

public static class PersianText
{
    static readonly PersianCalendar Cal = new();

    /// Latin digits, Persian ye/kaf, no invisible marks.
    public static string Normalize(string? s) => string.Concat((s ?? "").Select(c => c switch
    {
        >= '۰' and <= '۹' => (char)(c - '۰' + '0'),
        >= '٠' and <= '٩' => (char)(c - '٠' + '0'),
        'ي' or 'ى' => 'ی',
        'ك' => 'ک',
        '\u200c' or '\u00a0' => ' ',
        _ => c
    }).Where(c => c is not ('\u200e' or '\u200f' or '\u202a' or '\u202b' or '\u202c' or '\u0640'))).Trim();

    /// Accepts 1403/7/1, 1403-07-01, 14030701 in Persian or Latin digits; returns yyyy/MM/dd or null.
    public static string? ParseDate(string? s)
    {
        s = Normalize(s);
        var m = Regex.Match(s, @"^(1[34]\d\d)[/\-.](\d{1,2})[/\-.](\d{1,2})(?!\d)");
        if (!m.Success) m = Regex.Match(s, @"^(1[34]\d\d)(\d\d)(\d\d)$");
        if (!m.Success) return null;
        int y = int.Parse(m.Groups[1].Value), mo = int.Parse(m.Groups[2].Value), d = int.Parse(m.Groups[3].Value);
        return mo is >= 1 and <= 12 && d >= 1 && d <= Cal.GetDaysInMonth(y, mo) ? $"{y:0000}/{mo:00}/{d:00}" : null;
    }

    public static string FromGregorian(DateTime d) => $"{Cal.GetYear(d):0000}/{Cal.GetMonth(d):00}/{Cal.GetDayOfMonth(d):00}";

    public static bool IsNationalId(string s)
    {
        if (s.Length != 10 || !s.All(char.IsAsciiDigit) || s.Distinct().Count() == 1) return false;
        int r = Enumerable.Range(0, 9).Sum(i => (s[i] - '0') * (10 - i)) % 11;
        return s[9] - '0' == (r < 2 ? r : 11 - r);
    }

    /// National ID in a file name: one run of 10 digits, or 8-9 digits when Excel/Windows dropped leading zeros.
    public static string? IdFromFileName(string path)
    {
        var runs = Regex.Matches(Normalize(Path.GetFileNameWithoutExtension(path)), @"\d+").Select(m => m.Value).ToList();
        var ten = runs.Where(r => r.Length == 10).ToList();
        if (ten.Count == 1) return ten[0];
        return runs.Count == 1 && runs[0].Length is 8 or 9 && IsNationalId(runs[0].PadLeft(10, '0')) ? runs[0].PadLeft(10, '0') : null;
    }
}
