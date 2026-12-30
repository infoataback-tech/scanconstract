using ClosedXML.Excel;

namespace ContractCheck;

public static class ExcelFiles
{
    public static (List<Person> People, List<string> Problems) ReadRoster(Stream s)
    {
        using var wb = new XLWorkbook(s);
        foreach (var ws in wb.Worksheets)
            foreach (var row in ws.RowsUsed().Take(20))
            {
                int Find(params string[] names) => row.CellsUsed()
                    .FirstOrDefault(c => names.Any(PersianText.Normalize(c.GetFormattedString()).Replace(" ", "").Contains))?.Address.ColumnNumber ?? 0;
                int id = Find("کدملی", "شمارهملی");
                if (id == 0) continue;
                int first = row.CellsUsed().FirstOrDefault(c => PersianText.Normalize(c.GetFormattedString()) == "نام")?.Address.ColumnNumber ?? 0;
                int last = Find("خانوادگی"), hire = Find("استخدام", "شروعبهکار", "شروعبکار");
                return ReadRows(ws, row.RowNumber() + 1, id, first, last, hire);
            }
        throw new InvalidDataException("ستونی با عنوان «کد ملی» در فایل اکسل پیدا نشد.");
    }

    static (List<Person>, List<string>) ReadRows(IXLWorksheet ws, int from, int idCol, int firstCol, int lastCol, int hireCol)
    {
        var people = new Dictionary<string, Person>();
        var problems = new List<string>();
        if (hireCol == 0) problems.Add("ستون «تاریخ استخدام» پیدا نشد؛ شروع قرارداد همه با شروع دوره سنجیده می‌شود.");
        foreach (var row in ws.RowsUsed().Where(r => r.RowNumber() >= from))
        {
            string raw = Text(row.Cell(idCol)), id = raw.Replace("-", "").Replace(" ", "");
            string name = $"{(firstCol > 0 ? Text(row.Cell(firstCol)) : "")} {(lastCol > 0 ? Text(row.Cell(lastCol)) : "")}".Trim();
            if (id == "" && name == "") continue;
            if (id.Length is 8 or 9) id = id.PadLeft(10, '0');            // Excel drops leading zeros of numbers
            if (!PersianText.IsNationalId(id)) problems.Add($"ردیف {row.RowNumber()}: کد ملی «{raw}» معتبر نیست ({name}).");
            if (id == "") continue;
            var p = new Person { NationalId = id, Name = name };
            if (hireCol > 0 && !row.Cell(hireCol).IsEmpty())
            {
                p.HireDate = Date(row.Cell(hireCol));
                if (p.HireDate == null) p.HireDateError = Text(row.Cell(hireCol));
            }
            if (!people.TryAdd(id, p)) problems.Add($"ردیف {row.RowNumber()}: کد ملی {id} تکراری است.");
        }
        return ([.. people.Values], problems);
    }

    static string Text(IXLCell c) => PersianText.Normalize(c.Value.IsNumber ? c.Value.GetNumber().ToString("0") : c.GetFormattedString());

    /// Persian text/number, or a real Excel date (Gregorian).
    static string? Date(IXLCell c) => PersianText.ParseDate(Text(c))
        ?? (c.Value.IsDateTime && c.Value.GetDateTime().Year > 1900 ? PersianText.FromGregorian(c.Value.GetDateTime()) : null);

    static readonly XLColor Green = XLColor.FromHtml("#C6EFCE"), Yellow = XLColor.FromHtml("#FFEB9C"), Orange = XLColor.FromHtml("#F8CBAD");

    public static byte[] Report(Run run, List<ContractRow> rows, List<Unsigned> unsigned)
    {
        using var wb = new XLWorkbook();
        var ws = Sheet(wb, "نتیجه بررسی", "ردیف", "نام فایل", "صفحات", "نام و نام خانوادگی", "کد ملی نام فایل", "کد ملی داخل قرارداد", "کد ملی",
            "تاریخ استخدام", "شروع قرارداد", "شروع مورد انتظار", "پایان قرارداد", "پایان مورد انتظار", "دوره", "امضا", "نتیجه", "توضیحات");
        int n = 1;
        foreach (var r in rows)
        {
            n++;
            object?[] v = [n - 1, r.File, r.Pages, r.Name, r.FileId, r.DocId, Mark(r.IdOk), r.HireDate, r.Start, r.ExpectedStart, r.End, r.ExpectedEnd,
                Mark(r.PeriodOk), Mark(r.Signed), r.Status, r.Note];
            Fill(ws, n, v);
            if (!r.Approved) ws.Range(n, 1, n, v.Length).Style.Fill.BackgroundColor = Yellow;
            foreach (var (col, ok) in new[] { (7, r.IdOk), (13, r.PeriodOk), (14, r.Signed), (15, r.Approved) })
                ws.Cell(n, col).Style.Fill.BackgroundColor = ok ? Green : Orange;
        }
        Finish(ws, n, 16);

        ws = Sheet(wb, "امضا نکرده‌ها", "ردیف", "کد ملی", "نام و نام خانوادگی", "تاریخ استخدام", "وضعیت");
        n = 1;
        foreach (var u in unsigned)
        {
            n++;
            Fill(ws, n, [n - 1, u.NationalId, u.Name, u.HireDate, u.State]);
        }
        Finish(ws, n, 5);

        ws = Sheet(wb, "خلاصه", "عنوان", "مقدار");
        n = 1;
        foreach (var (k, v) in new (string, object)[] { ("توضیحات (شعبه و کارگاه)", run.Note), ("شروع دوره", run.Start), ("پایان دوره", run.End), ("پوشه", run.Folder), ("تعداد پرسنل", run.People),
            ("تعداد قرارداد", rows.Count), ("تایید", rows.Count(r => r.Approved)), ("نیاز به بازبینی", rows.Count(r => !r.Approved)), ("امضا نکرده‌ها", run.People == 0 ? "لیست پرسنل داده نشده" : unsigned.Count) })
            Fill(ws, ++n, [k, v]);
        Finish(ws, n, 2);
        return Save(wb);
    }

    /// The files of a folder with the national ID from each name; the scans themselves are not read.
    public static byte[] FolderList(string folder, List<string> files)
    {
        using var wb = new XLWorkbook();
        var ws = Sheet(wb, "محتویات پوشه", "ردیف", "کد ملی", "نام فایل", "زیرپوشه", "توضیحات");
        var ids = files.Select(PersianText.IdFromFileName).ToList();
        var count = ids.OfType<string>().CountBy(id => id).ToDictionary();
        for (int i = 0; i < files.Count; i++)
        {
            var id = ids[i];
            var note = id == null ? "نام فایل کد ملی نیست" : !PersianText.IsNationalId(id) ? "کد ملی معتبر نیست" : count[id] > 1 ? "کد ملی تکراری" : "";
            Fill(ws, i + 2, [i + 1, id, Path.GetFileName(files[i]), Path.GetDirectoryName(Path.GetRelativePath(folder, files[i])), note]);
            if (note != "") ws.Range(i + 2, 1, i + 2, 5).Style.Fill.BackgroundColor = Yellow;
        }
        Finish(ws, files.Count + 1, 5);
        return Save(wb);
    }

    public static byte[] RosterTemplate()
    {
        using var wb = new XLWorkbook();
        var ws = Sheet(wb, "پرسنل", "کد ملی", "نام", "نام خانوادگی", "تاریخ استخدام");
        ws.Columns(1, 4).Style.NumberFormat.Format = "@";
        Finish(ws, 1, 4);
        return Save(wb);
    }

    static string Mark(bool ok) => ok ? "تایید" : "بازبینی";

    static IXLWorksheet Sheet(XLWorkbook wb, string name, params string[] headers)
    {
        var ws = wb.AddWorksheet(name);
        ws.RightToLeft = true;
        ws.Style.Font.FontName = "Tahoma";
        ws.Style.Font.FontSize = 10;
        for (int i = 0; i < headers.Length; i++) ws.Cell(1, i + 1).Value = headers[i];
        var h = ws.Range(1, 1, 1, headers.Length).Style;
        h.Font.Bold = true;
        h.Font.FontColor = XLColor.White;
        h.Fill.BackgroundColor = XLColor.FromHtml("#1F4E5F");
        return ws;
    }

    static void Fill(IXLWorksheet ws, int row, object?[] v)
    {
        for (int i = 0; i < v.Length; i++) ws.Cell(row, i + 1).Value = v[i] is int k ? k : (v[i]?.ToString() ?? "");
    }

    static void Finish(IXLWorksheet ws, int rows, int cols)
    {
        var r = ws.Range(1, 1, rows, cols);
        r.Style.Border.InsideBorder = r.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        r.Style.Border.InsideBorderColor = r.Style.Border.OutsideBorderColor = XLColor.FromHtml("#BFBFBF");
        r.SetAutoFilter();
        ws.SheetView.FreezeRows(1);
        for (int c = 1; c <= cols; c++)
            ws.Column(c).Width = Math.Clamp(ws.Column(c).CellsUsed().Max(x => x.GetString().Length) * 1.15 + 4, 8, 70);
    }

    static byte[] Save(XLWorkbook wb)
    {
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }
}
