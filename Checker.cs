namespace ContractCheck;

public class Person
{
    public string NationalId { get; set; } = "";
    public string Name { get; set; } = "";
    public string? HireDate { get; set; }
    public string? HireDateError { get; set; }     // raw cell text when it is not a valid date
}

public class ContractRow
{
    public long Id { get; set; }
    public string Path { get; set; } = "";
    public string File => System.IO.Path.GetFileName(Path);
    public string Pages { get; set; } = "";
    public string? FileId { get; set; }
    public string? DocId { get; set; }
    public string Name { get; set; } = "";
    public string? HireDate { get; set; }
    public string? Start { get; set; }
    public string? End { get; set; }
    public string ExpectedStart { get; set; } = "";
    public string ExpectedEnd { get; set; } = "";
    public bool IdOk { get; set; }
    public bool PeriodOk { get; set; }
    public bool Signed { get; set; }
    public string Note { get; set; } = "";
    public bool Approved => Note == "";
    public string Status => Approved ? "تایید" : "نیاز به بازبینی";
}

public record Unsigned(string NationalId, string Name, string? HireDate, string State);

public static class Checker
{
    /// Splits the pages of one file into contracts. A file named by national ID is one contract;
    /// any other file starts a new contract at each page that prints a «کد ملی».
    public static List<List<PageInfo>> Split(string? fileId, List<PageInfo> pages)
    {
        if (fileId != null || pages.Count(p => p.Id != null) <= 1) return [pages];
        var res = new List<List<PageInfo>>();
        foreach (var p in pages)
        {
            if (res.Count == 0 || p.Id != null && res[^1].Any(x => x.Id != null)) res.Add([]);
            res[^1].Add(p);
        }
        return res;
    }

    public static ContractRow Check(string path, string? fileId, List<PageInfo> pages, string start, string end, IReadOnlyDictionary<string, Person>? roster)
    {
        var printed = pages.Where(p => p.Id != null).Select(p => p.Id!).Distinct().ToList();
        var docId = printed.FirstOrDefault(PersianText.IsNationalId);
        // Label unreadable, but the expected number is printed on the page.
        if (docId == null && fileId != null && pages.Any(p => p.Ids.Contains(fileId))) docId = fileId;
        var period = pages.FirstOrDefault(p => p.Start != null);
        var person = roster?.GetValueOrDefault(docId ?? fileId ?? "");
        var hire = person?.HireDate;
        // yyyy/MM/dd strings sort like dates.
        bool newHire = hire != null && string.CompareOrdinal(hire, start) > 0 && string.CompareOrdinal(hire, end) <= 0;

        var r = new ContractRow
        {
            Path = path, FileId = fileId, DocId = docId, Name = person?.Name ?? "", HireDate = hire,
            Pages = pages.Count == 1 ? $"{pages[0].Page}" : $"{pages[0].Page}-{pages[^1].Page}",
            Start = period?.Start, End = period?.End, ExpectedStart = newHire ? hire! : start, ExpectedEnd = end,
        };
        r.IdOk = fileId != null && fileId == docId;
        r.PeriodOk = r.Start == r.ExpectedStart && r.End == r.ExpectedEnd;

        var notes = new List<string>();
        if (fileId == null) notes.Add("نام فایل کد ملی نیست");
        else if (!PersianText.IsNationalId(fileId)) notes.Add("کد ملی نام فایل معتبر نیست");
        if (docId == null) notes.Add("کد ملی داخل قرارداد خوانده نشد");
        else if (fileId != null && fileId != docId) notes.Add($"کد ملی داخل قرارداد {docId} است و با نام فایل نمی‌خواند");
        if (printed.Where(PersianText.IsNationalId).Distinct().Count() > 1) notes.Add("بیش از یک کد ملی در این فایل هست");

        if (r.Start == null) notes.Add("دوره قرارداد خوانده نشد");
        else
        {
            if (r.Start != r.ExpectedStart) notes.Add($"شروع قرارداد {r.Start} است، باید {r.ExpectedStart} باشد" + (newHire ? " (تاریخ استخدام)" : ""));
            if (r.End != r.ExpectedEnd) notes.Add($"پایان قرارداد {r.End} است، باید {r.ExpectedEnd} باشد");
        }

        var unsigned = pages.Where(p => p.Signature == Ink.Missing).Select(p => p.Page).ToList();
        r.Signed = unsigned.Count == 0 && pages.Any(p => p.Signature == Ink.Signed);
        if (unsigned.Count > 0) notes.Add($"امضای همکار در صفحه {string.Join(" و ", unsigned)} دیده نشد");
        else if (!r.Signed) notes.Add("محل امضا پیدا نشد");

        if (roster != null && person == null) notes.Add("در لیست پرسنل نیست");
        if (person?.HireDateError != null) notes.Add($"تاریخ استخدام در اکسل نامعتبر است: {person.HireDateError}");
        if (hire != null && string.CompareOrdinal(hire, end) > 0) notes.Add("تاریخ استخدام بعد از پایان دوره است");
        r.Note = string.Join("؛ ", notes);
        return r;
    }

    public static void MarkDuplicates(List<ContractRow> rows)
    {
        foreach (var g in rows.Where(r => r.DocId != null).GroupBy(r => r.DocId).Where(g => g.Count() > 1))
            foreach (var r in g) r.Note = (r.Note == "" ? "" : r.Note + "؛ ") + "برای این کد ملی بیش از یک قرارداد هست";
    }

    /// Everyone on the roster, employed by the end of the period, without a contract that shows a signature.
    public static List<Unsigned> FindUnsigned(IEnumerable<Person> roster, List<ContractRow> rows, string end)
    {
        var res = new List<Unsigned>();
        foreach (var p in roster.Where(p => p.HireDate == null || string.CompareOrdinal(p.HireDate, end) <= 0))
        {
            var own = rows.Where(r => r.DocId == p.NationalId).ToList();
            if (own.Any(r => r.Signed)) continue;
            string state = own.Count > 0 ? "قرارداد هست، امضا کامل دیده نشد"
                : rows.Any(r => r.FileId == p.NationalId) ? "فایل هست، محتوای آن نیاز به بازبینی دارد"
                : "قرارداد ندارد";
            res.Add(new(p.NationalId, p.Name, p.HireDate, state));
        }
        return res;
    }
}
