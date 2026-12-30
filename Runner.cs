using System.Collections.Concurrent;

namespace ContractCheck;

/// One check at a time; lives outside the page, so a refresh does not lose the run.
public class Runner(Store store)
{
    CancellationTokenSource? _cts;
    public bool Busy => _cts != null;
    public int Done { get; private set; }
    public int Total { get; private set; }
    public string? Message { get; private set; }
    public long? LastRunId { get; private set; }
    public event Action? Changed;

    static readonly string[] Images = [".jpg", ".jpeg", ".png", ".tif", ".tiff", ".bmp"];

    public void Cancel() => _cts?.Cancel();

    public async Task Run(string folder, string start, string end, string note, List<Person>? people)
    {
        var cts = new CancellationTokenSource();
        if (Interlocked.CompareExchange(ref _cts, cts, null) != null) return;
        (Done, Total, Message) = (0, 0, null);
        try
        {
            LastRunId = await Task.Run(() => Work(folder, start, end, note, people, cts.Token));
        }
        catch (OperationCanceledException) { Message = "بررسی متوقف شد و چیزی ذخیره نشد."; }
        catch (Exception e) { Message = "خطا: " + e.Message; }
        finally
        {
            _cts = null;
            Changed?.Invoke();
        }
    }

    /// PDFs and pictures in the folder and its subfolders.
    public static List<string> Files(string folder)
    {
        var files = Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
            .Where(f => Path.GetExtension(f).ToLowerInvariant() is var x && (x == ".pdf" || Images.Contains(x))).Order().ToList();
        if (files.Count == 0) throw new InvalidOperationException("در این پوشه فایل PDF پیدا نشد.");
        return files;
    }

    long Work(string folder, string start, string end, string note, List<Person>? people, CancellationToken stop)
    {
        var roster = people?.ToDictionary(p => p.NationalId);
        var files = Files(folder);
        var errors = new ConcurrentDictionary<string, string>();
        var jobs = new List<(string File, int Page)>();
        foreach (var f in files)
        {
            if (Path.GetExtension(f).ToLowerInvariant() != ".pdf") { errors[f] = "فایل عکس است؛ فقط PDF بررسی می‌شود"; continue; }
            try { jobs.AddRange(Enumerable.Range(0, PageReader.PageCount(f)).Select(p => (f, p))); }
            catch (Exception e) { errors[f] = "فایل باز نشد: " + e.Message; }
        }
        Total = jobs.Count;
        Changed?.Invoke();

        var pages = new ConcurrentBag<(string File, PageInfo Page)>();
        using (var reader = new PageReader())
            Parallel.ForEach(Partitioner.Create(jobs, EnumerablePartitionerOptions.NoBuffering),
                new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1), CancellationToken = stop }, job =>
                {
                    try { pages.Add((job.File, reader.Read(job.File, job.Page))); }
                    catch (Exception e) { errors[job.File] = $"صفحه {job.Page + 1} خوانده نشد: {e.Message}"; }
                    lock (this) Done++;
                    Changed?.Invoke();
                });

        var byFile = pages.ToLookup(p => p.File, p => p.Page);
        var rows = new List<ContractRow>();
        foreach (var f in files)
        {
            var id = PersianText.IdFromFileName(f);
            foreach (var part in Checker.Split(id, [.. byFile[f].OrderBy(p => p.Page)]))
            {
                var row = part.Count > 0 ? Checker.Check(f, id, part, start, end, roster)
                    : new ContractRow { Path = f, FileId = id, ExpectedStart = start, ExpectedEnd = end, Name = roster?.GetValueOrDefault(id ?? "")?.Name ?? "" };
                if (errors.TryGetValue(f, out var err)) row.Note = row.Note == "" ? err : $"{err}؛ {row.Note}";
                rows.Add(row);
            }
        }
        Checker.MarkDuplicates(rows);
        return store.Save(start, end, folder, people?.Count ?? 0, note, rows, people == null ? [] : Checker.FindUnsigned(people, rows, end));
    }
}
