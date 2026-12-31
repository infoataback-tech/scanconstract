using ClosedXML.Excel;

namespace ContractCheck;

/// ContractCheck --selftest | --read file.pdf (redirect the output to a file: a window app has no console)
public static class SelfTest
{
    static int _failed;
    static void Is<T>(T actual, T expected, string what)
    {
        if (EqualityComparer<T>.Default.Equals(actual, expected)) return;
        _failed++;
        Console.WriteLine($"FAIL {what}: {actual} (expected {expected})");
    }

    /// What the reader sees on each page of one file.
    public static int Read(string pdf)
    {
        using var reader = new PageReader();
        for (int i = 0; i < PageReader.PageCount(pdf); i++)
        {
            var p = reader.Read(pdf, i);
            Console.WriteLine($"page {p.Page}: id={p.Id} period={p.Start}-{p.End} signature={p.Signature}");
        }
        return 0;
    }

    public static int Run()
    {
        const string a = "0123456789", b = "9876543202", s = "1402/10/01", e = "1402/12/29";
        Is(PersianText.IsNationalId(a), true, "valid id");
        Is(PersianText.IsNationalId("0123456780"), false, "bad checksum");
        Is(PersianText.ParseDate("۱۴۰۲/۱۰/۱"), s, "persian digits");
        Is(PersianText.ParseDate("14021001"), s, "compact");
        Is(PersianText.ParseDate("1402/12/30"), null, "not a leap year");
        Orders();
        Is(PersianText.ParseDate("1403/12/30"), "1403/12/30", "leap year");
        Is(PersianText.IdFromFileName("/x/123456789.pdf"), a, "lost leading zero");
        Is(PersianText.IdFromFileName("سه ماهه 1404.pdf"), null, "not an id");

        PageInfo P(int n, string? id = null, string? st = null, string? en = null, Ink ink = Ink.Signed) => new(n, id, id == null ? [] : [id], st, en, ink);
        var roster = new Dictionary<string, Person> { [a] = new() { NationalId = a, HireDate = "1400/01/01" }, [b] = new() { NationalId = b, HireDate = "1402/11/05" } };
        ContractRow C(string? file, params PageInfo[] p) => Checker.Check("/x/f.pdf", file, [.. p], s, e, roster);
        Is(C(a, P(1, a, s, e), P(2)).Note, "", "good contract");
        Is(C(a, P(1, b, s, e)).IdOk, false, "other person's id");
        Is(C(a, P(1, a, s, "1402/11/30")).PeriodOk, false, "wrong end");
        Is(C(a, P(1, a)).Approved, false, "unread period");
        Is(C(a, P(1, a, s, e), P(2, ink: Ink.Missing)).Signed, false, "one page unsigned");
        Is(C(a, P(1, a, s, e, Ink.NoLabel)).Approved, false, "no signature block");
        Is(C(b, P(1, b, "1402/11/05", e)).Note, "", "new hire starts at hire date");
        Is(C(b, P(1, b, s, e)).PeriodOk, false, "new hire dated from period start");
        Is(Checker.Check("/x", a, [P(1, a, s, e)], s, e, new Dictionary<string, Person>()).Approved, false, "not on roster");
        Is(Checker.Split(null, [P(1, a), P(2), P(3, b), P(4)]).Count, 2, "combined file");

        ScanName J(string path, bool sure, params PageInfo[] p) => Renamer.Judge(path, [.. p.Select(x => x with { Confirmed = sure })]);
        Is(J("/x/scan1.pdf", true, P(1, a, s, e), P(2)).Go, true, "rename: clear id");
        Is(J("/x/scan1.pdf", false, P(1, a, s, e)).Go, false, "rename: the two readings differ");
        Is(J($"/x/{b}.pdf", true, P(1, a, s, e)).Go, false, "rename: name is another person's id");
        Is(J("/x/scan1.pdf", true, P(1, a, s, e), P(2, null, s, e)).Go, false, "rename: second contract with an unread id");
        Is(J("/x/scan1.pdf", true, P(1, "0123456780", s, e)).Go, false, "rename: bad checksum");
        Is(J($"/x/{a}-2.pdf", true, P(1, a, s, e)).Go, false, "rename: already named");

        var rows = new List<ContractRow> { C(a, P(1, a, s, e)), C(a, P(1, a, s, e)) };
        Checker.MarkDuplicates(rows);
        Is(rows.Any(r => r.Approved), false, "duplicates");
        var un = Checker.FindUnsigned([.. roster.Values, new() { NationalId = "x", HireDate = "1403/01/01" }], rows, e);
        Is(string.Join(',', un.Select(u => u.NationalId)), b, "unsigned: only the active person without a contract");

        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("x");
        ws.Cell(1, 1).Value = "گزارش";
        (ws.Cell(2, 1).Value, ws.Cell(2, 2).Value, ws.Cell(2, 3).Value, ws.Cell(2, 4).Value) = ("نام", "نام خانوادگي", "كد ملي", "تاريخ استخدام");
        (ws.Cell(3, 1).Value, ws.Cell(3, 2).Value, ws.Cell(3, 3).Value, ws.Cell(3, 4).Value) = ("علی", "الف", 123456789, 14001005);
        (ws.Cell(4, 1).Value, ws.Cell(4, 2).Value, ws.Cell(4, 3).Value, ws.Cell(4, 4).Value) = ("رضا", "ب", "۹۸۷۶۵۴۳۲۰۲", new DateTime(2024, 1, 25));
        (ws.Cell(5, 1).Value, ws.Cell(5, 3).Value, ws.Cell(5, 4).Value) = ("بد", "123", "فردا");
        var ms = new MemoryStream();
        wb.SaveAs(ms);
        ms.Position = 0;
        var (people, problems) = ExcelFiles.ReadRoster(ms);
        Is(string.Join('|', people.Take(2).Select(p => $"{p.NationalId} {p.Name} {p.HireDate}")), $"{a} علی الف 1400/10/05|{b} رضا ب 1402/11/05", "roster");
        Is(people[2].HireDateError, "فردا", "bad hire date is kept");
        Is(problems.Count, 1, "bad id reported");

        var dir = Directory.CreateTempSubdirectory();
        var store = new Store(Path.Combine(dir.FullName, "contracts.db"));
        long id = store.Save(s, e, "/x", 2, "شعبه ۱", rows, un);
        Is(store.Runs()[0].Note, "شعبه ۱", "note round trip");
        Is(store.Contracts(id)[0].Note, rows[0].Note, "db round trip");
        using var rep = new XLWorkbook(new MemoryStream(ExcelFiles.Report(store.Runs()[0], store.Contracts(id), store.Unsigned(id))));
        Is(rep.Worksheet(1).Cell(2, 15).GetString(), "نیاز به بازبینی", "report status");
        Is(rep.Worksheet(2).Cell(2, 2).GetString(), b, "report unsigned");
        using var noList = new XLWorkbook(new MemoryStream(ExcelFiles.Report(store.Runs()[0] with { People = 0 }, rows, [])));
        Is(noList.Worksheet(3).CellsUsed().Any(c => c.GetString() == "لیست پرسنل داده نشده"), true, "no staff list is not zero unsigned");
        string F(string n) { var f = Path.Combine(dir.FullName, n); File.WriteAllText(f, n); return f; }
        ScanName[] scans = [new() { Path = F("one.pdf"), Id = a, Go = true }, new() { Path = F("two.PDF"), Id = a, Go = true }, new() { Path = F("three.pdf"), Id = b }];
        F(a + ".pdf");
        rows[0].Path = scans[0].Path;
        long moved = store.Save(s, e, "/x", 2, "", rows, []);
        Is(Renamer.Apply(store, scans), 2, "rename: only the chosen files");
        Is(string.Join(',', Directory.GetFiles(dir.FullName, "*.*").Select(f => Path.GetFileName(f).ToLower()).Where(f => f.EndsWith("pdf")).Order(StringComparer.Ordinal)), $"{a}-2.pdf,{a}-3.pdf,{a}.pdf,three.pdf", "rename: nothing overwritten");
        Is(store.Contracts(moved)[0].File, a + "-2.pdf", "rename: saved check follows the file");
        Is(Renamer.Undo(store).Back, 2, "rename: undo");
        Is(File.ReadAllText(Path.Combine(dir.FullName, "one.pdf")) + store.Contracts(moved)[0].File + store.LastRenames().Count, "one.pdfone.pdf0", "rename: names are back");
        if (OperatingSystem.IsWindows())
            using (File.Open(Path.Combine(dir.FullName, "one.pdf"), FileMode.Open, FileAccess.Read, FileShare.None))
            {
                var held = new ScanName { Path = Path.Combine(dir.FullName, "one.pdf"), Id = a, Go = true };
                Is(Renamer.Apply(store, [held]) + " " + held.Note.Contains("برنامه دیگری") + store.LastRenames().Count, "0 True0", "rename: open file is reported");
            }
        store.Delete(moved);
        store.Delete(id);
        Is(store.Runs().Count + store.Contracts(id).Count + store.Unsigned(id).Count, 0, "delete removes the check and its rows");

        var old = Path.Combine(dir.FullName, "old.db");         // as made by 1.1
        using (var c = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={old}"))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "create table runs(id integer primary key, created_at text not null, start text not null, end text not null, folder text not null, people integer not null); insert into runs values(1,'x','1402/10/01','1402/12/29','/x',0)";
            cmd.ExecuteNonQuery();
        }
        _ = new Store(old);
        Is(new Store(old).Runs()[0].Note, "", "older database is upgraded once");

        using var list = new XLWorkbook(new MemoryStream(ExcelFiles.FolderList("/x", ["/x/0123456789.pdf", "/x/شعبه/98765 43202.pdf", "/x/1234567890.pdf", "/x/a/0123456789.pdf", "/x/9876543202.pdf"])));
        Is(string.Join('|', list.Worksheet(1).RowsUsed().Skip(1).Select(r => $"{r.Cell(2).GetString()} {r.Cell(4).GetString()} {r.Cell(5).GetString()}")),
            $"{a}  کد ملی تکراری| شعبه نام فایل کد ملی نیست|1234567890  کد ملی معتبر نیست|{a} a کد ملی تکراری|{b}  ", "folder list");
        Update(Directory.CreateDirectory(Path.Combine(dir.FullName, "up")).FullName).GetAwaiter().GetResult();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        dir.Delete(true);

        Console.WriteLine(_failed == 0 ? "OK" : $"{_failed} failed");
        return _failed;
    }

    /// The first download breaks after one byte.
    class FakeGitHub(string json, byte[] file) : HttpMessageHandler
    {
        bool _broken;
        class Cut(byte[] start) : MemoryStream(start)
        {
            public override ValueTask<int> ReadAsync(Memory<byte> to, CancellationToken stop = default) => Position == Length ? throw new IOException("cut") : base.ReadAsync(to, stop);
        }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage q, CancellationToken _)
        {
            if (q.RequestUri!.Host == "api.github.com") return Task.FromResult(new HttpResponseMessage { Content = new StringContent(json) });
            if (!_broken) { _broken = true; return Task.FromResult(new HttpResponseMessage { Content = new StreamContent(new Cut(file[..1])) }); }
            var from = (int)(q.Headers.Range?.Ranges.Single().From ?? 0);
            return Task.FromResult(new HttpResponseMessage(from > 0 ? System.Net.HttpStatusCode.PartialContent : System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent(file[from..]) });
        }
    }

    /// Which order a contract file is attached to.
    static void Orders()
    {
        const string s = "1402/10/01", e = "1402/12/29", id = "0012345679";
        OrderRow Row(string code, string start, string end) => new("x", code, "۷", start, end);
        string Try(params OrderRow[] rows)
        {
            var f = Rahkaran.Describe($"{id}.pdf", s, e);
            Rahkaran.Judge(f, [.. rows], s, e);
            return $"{f.Found} {f.Go} {f.Number}";
        }
        Is(Try(Row("۱۲۳۴۵۶۷۹", "۱۴۰۲/۱۰/۰۱", "۱۴۰۲/۱۲/۲۹"), Row(id, "1402/07/01", "1402/09/30")), "True True 7", "order: same period");
        Is(Try(Row(id, "1402/11/05", e)), "True False 7", "order: starts inside the period");
        Is(Try(Row(id, s, e), Row(id, s, e)), "False False ", "order: two for the period");
        Is(Try(Row("0499370899", s, e)), "False False ", "order: another person");
        Is(Try(Row(id, "1402/07/01", "1402/09/30")), "False False ", "order: another period");
        Is(Rahkaran.Describe("0012345679-2.pdf", s, e).Title, $"قرارداد {s} تا {e} (2)", "order: title of a second file");
        Is(Rahkaran.Describe("scan.pdf", s, e).Id, null, "order: file without an id");
    }

    static async Task Update(string dir)
    {
        string exe = Path.Combine(dir, "A.exe"), db = Path.Combine(dir, "A.db"), page = "https://github.com/o/r/releases/download/v2/A.exe";
        byte[] fresh = "new"u8.ToArray();
        string sha = "sha256:" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(fresh));
        File.WriteAllText(exe, "old");
        File.WriteAllText(db, "checks");
        async Task<string> Try(string tag, string sha, string url)
        {
            var u = new Updater("o/r", "A.exe", exe, new Version(1, 4, 0), new FakeGitHub($$"""{"tag_name":"{{tag}}","assets":[{"name":"A.exe","digest":"{{sha}}","size":3,"browser_download_url":"{{url}}"}]}""", fresh));
            string found;
            try { found = await u.Find() ?? "none"; if (found != "none") await u.Install(); }
            catch (InvalidDataException) { found = "refused"; }
            return $"{found} {File.ReadAllText(exe)} {File.ReadAllText(db)} {Directory.GetFiles(dir).Length}";
        }
        Is(await Try("v1.4.0", sha, page), "none old checks 2", "update: same version");
        Is(await Try("v1.5.0", "sha256:00", page), "refused old checks 2", "update: damaged file");
        Is(await Try("v1.5.0", sha, page.Replace("o/r", "x/y")), "refused old checks 2", "update: other repository");
        Is(await Try("v1.10.0", sha, page), "1.10.0 new checks 3", "update: exe replaced, database kept");
        Updater.CleanUp(exe);
        Is(Directory.GetFiles(dir).Length, 2, "update: old exe removed");
    }
}
