using System.Text.RegularExpressions;

namespace ContractCheck;

/// One scan in the rename list. The user can correct Id and choose Go before anything is renamed.
public class ScanName
{
    public required string Path { get; set; }
    public string Id { get; set; } = "";
    public bool Go { get; set; }
    public bool Done { get; set; }
    public string Note { get; set; } = "";

    /// Typed by the user.
    public void SetId(string? typed)
    {
        Id = PersianText.Normalize(typed);
        Go = PersianText.IsNationalId(Id);
        Note = Go ? "کد را خودتان نوشته‌اید" : "کد ملی معتبر نیست";
    }
}

/// Renames scans to the national ID printed inside them. Never overwrites a file.
public static class Renamer
{
    /// Go is set only when nothing is doubtful.
    public static ScanName Judge(string path, List<PageInfo> pages)
    {
        var r = new ScanName { Path = path };
        if (pages.Count(p => p.Id != null || p.Start != null) > 1) { r.Note = "بیش از یک قرارداد یا کد ملی در این فایل هست؛ تغییر نام نمی‌گیرد مگر کد را خودتان بنویسید"; return r; }
        var page = pages.FirstOrDefault(p => p.Id != null && PersianText.IsNationalId(p.Id));
        if (page == null) { r.Note = "کد ملی خوانده نشد؛ فایل را باز کنید و کد را بنویسید"; return r; }
        r.Id = page.Id!;
        var current = PersianText.IdFromFileName(path);
        if (IsNamed(path, r.Id)) r.Note = "نام فایل درست است";
        else if (current != null && current != r.Id) r.Note = $"نام فعلی کد ملی دیگری است؛ با خود فایل مقایسه کنید";
        else if (!page.Confirmed) r.Note = "خواندن کد مطمئن نیست؛ با خود فایل مقایسه کنید";
        else r.Go = true;
        return r;
    }

    static bool IsNamed(string path, string id) => Regex.IsMatch(Path.GetFileNameWithoutExtension(path), $@"^{id}(-\d+)?$");

    /// The new path of each chosen scan: the ID, or ID-2, ID-3 when that name is taken.
    public static List<(ScanName Scan, string To)> Plan(IEnumerable<ScanName> scans)
    {
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var res = new List<(ScanName, string)>();
        foreach (var s in scans.Where(s => s.Go && !s.Done && PersianText.IsNationalId(s.Id) && !IsNamed(s.Path, s.Id)))
        {
            string To(int n) => Path.Combine(Path.GetDirectoryName(s.Path)!, s.Id + (n == 1 ? "" : $"-{n}") + Path.GetExtension(s.Path));
            int n = 1;
            while (File.Exists(To(n)) || taken.Contains(To(n))) n++;
            taken.Add(To(n));
            res.Add((s, To(n)));
        }
        return res;
    }

    public static int Apply(Store store, IEnumerable<ScanName> scans)
    {
        var batch = DateTime.Now.Ticks;
        int n = 0;
        foreach (var (s, to) in Plan(scans))
        {
            try
            {
                store.Rename(batch, s.Path, to);
                (s.Path, s.Done, s.Go, s.Note) = (to, true, false, "تغییر نام داده شد");
                n++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { s.Note = "تغییر نام نشد: " + Why(e); }
        }
        return n;
    }

    // 32 and 33 are the Windows sharing and lock violations.
    static string Why(Exception e) => (e.HResult & 0xFFFF) is 32 or 33 ? "فایل در برنامه دیگری باز است؛ آن را ببندید" : e.Message;

    /// Puts the last renamed files back. Returns how many, and the files that could not be put back.
    public static (int Back, List<string> Failed) Undo(Store store)
    {
        int n = 0;
        var failed = new List<string>();
        foreach (var (id, from, to) in store.LastRenames())
            try
            {
                if (store.UndoRename(id, from, to)) n++;
                else failed.Add($"{Path.GetFileName(to)}: دیگر در پوشه نیست");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { failed.Add($"{Path.GetFileName(to)}: {Why(e)}"); }
        return (n, failed);
    }
}
