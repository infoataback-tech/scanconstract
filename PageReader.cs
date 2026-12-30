using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using PDFtoImage;
using SkiaSharp;
using TesseractOCR;
using TesseractOCR.Enums;

namespace ContractCheck;

public enum Ink { NoLabel, Missing, Signed }

/// Confirmed: both models read the same Id (only looked at when asked). What one page says. Id is the number printed after «کد ملی»; Ids are all valid national IDs on the page.
public record PageInfo(int Page, string? Id, HashSet<string> Ids, string? Start, string? End, Ink Signature, bool Confirmed = false);

public sealed class PageReader : IDisposable
{
    const int Dpi = 300;
    record Word(string Text, int X, int Y, int W, int H, string Line);

    readonly ConcurrentDictionary<string, ConcurrentBag<Engine>> _engines = new();   // engines are not thread-safe
    static readonly string TessData = FindTessData();

    /// Tesseract needs the models as files and cannot open a non-ASCII path on Windows (a Persian user name), hence ProgramData.
    static string FindTessData()
    {
        var root = OperatingSystem.IsWindows() ? Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData) : Path.GetTempPath();
        var dir = Path.Combine(root, "ContractCheck", "tessdata");
        Directory.CreateDirectory(dir);
        foreach (var model in new[] { "fas.traineddata", "fasb.traineddata" })
        {
            using var s = typeof(PageReader).Assembly.GetManifestResourceStream("tessdata." + model)!;
            var file = new FileInfo(Path.Combine(dir, model));
            if (file.Exists && file.Length == s.Length) continue;
            using var f = file.Create();
            s.CopyTo(f);
        }
        // A single-file exe unpacks its DLLs to a temp folder that Tesseract's loader does not know, nor finds the VC++ runtime in.
        if (((string?)AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES"))?.Split(Path.PathSeparator).FirstOrDefault(d => File.Exists(Path.Combine(d, "tesseract55.dll"))) is { } native)
        {
            NativeLibrary.Load(Path.Combine(native, "tesseract55.dll"));
            TesseractOCR.InteropDotNet.LibraryLoader.Instance.CustomSearchPath = native;
        }
        return dir;
    }

    public static int PageCount(string path)
    {
        using var f = File.OpenRead(path);
        return Conversion.GetPageCount(f);
    }

    public PageInfo Read(string path, int page, bool confirm = false)
    {
        using var f = File.OpenRead(path);
        using var img = Conversion.ToImage(f, page, options: new RenderOptions(Dpi: Dpi, BackgroundColor: SKColors.White));
        return Read(img, page + 1, confirm);
    }

    PageInfo Read(SKBitmap img, int page, bool confirm)
    {
        int w = img.Width, h = img.Height;
        var px = img.Pixels;
        var gray = Array.ConvertAll(px, p => (byte)((p.Red * 77 + p.Green * 150 + p.Blue * 29) >> 8));

        // Other ink levels join faint strokes (0.9) or split touching digits (0.7).
        var (start, end) = new[] { 0.82, 0.9, 0.7 }.Select(level => FindPeriod(DateReader.Read(gray, w, h, level))).FirstOrDefault(p => p.Start != null);

        var words = Ocr(gray, w, h, "fas");
        var (id, ids) = FindIds(words);
        // Second model only when the first could not read a valid ID on what looks like a contract's first page.
        if (id == null ? start != null : !PersianText.IsNationalId(id))
        {
            var (id2, ids2) = FindIds(Ocr(gray, w, h, "fasb"));
            if (id == null || id2 != null && PersianText.IsNationalId(id2)) id = id2;
            ids.UnionWith(ids2);
            confirm = false;                            // the first model did not read it
        }
        else confirm = confirm && id != null && FindIds(Ocr(gray, w, h, "fasb")).Id == id;

        return new(page, id, ids, start, end, FindSignature(words, px, gray, w, h), confirm);
    }

    List<Word> Ocr(byte[] gray, int w, int h, string model)
    {
        var pool = _engines.GetOrAdd(model, _ => []);
        if (!pool.TryTake(out var engine)) engine = new Engine(TessData, model, EngineMode.LstmOnly);
        try
        {
            using var pix = TesseractOCR.Pix.Image.LoadFromMemory(Pgm(gray, w, h));
            using var page = engine.Process(pix, PageSegMode.SingleBlock);
            var words = new List<Word>();
            foreach (var row in page.TsvText.Split('\n'))
            {
                // level page block par line word left top width height conf text
                var c = row.Split('\t');
                if (c.Length < 12 || c[0] != "5" || string.IsNullOrWhiteSpace(c[11])) continue;
                words.Add(new(PersianText.Normalize(c[11]), int.Parse(c[6]), int.Parse(c[7]), int.Parse(c[8]), int.Parse(c[9]), $"{c[2]}.{c[3]}.{c[4]}"));
            }
            return words;
        }
        finally { pool.Add(engine); }
    }

    static byte[] Pgm(byte[] gray, int w, int h) => [.. System.Text.Encoding.ASCII.GetBytes($"P5\n{w} {h}\n255\n"), .. gray];

    static (string? Id, HashSet<string> Ids) FindIds(List<Word> words)
    {
        string? id = null;
        var ids = new HashSet<string>();
        foreach (var line in words.GroupBy(x => x.Line))
        {
            var text = string.Concat(line.Select(x => x.Text + " "));
            foreach (Match m in Regex.Matches(text, @"(?<!\d)\d{10}(?!\d)"))
                if (PersianText.IsNationalId(m.Value)) ids.Add(m.Value);
            var label = Regex.Match(text.Replace(" ", ""), @"[کگ]د?مل[یک]\D{0,3}(\d{8,12})");
            if (label.Success) id ??= label.Groups[1].Value;
        }
        return (id, ids);
    }

    /// The period is the only line carrying two dates; right-to-left, so the right one is the start.
    static (string? Start, string? End) FindPeriod(List<DateReader.Found> dates)
    {
        foreach (var a in dates.OrderBy(d => d.Y))
        {
            var left = dates.FirstOrDefault(b => b.X < a.X && Math.Abs(b.Y - a.Y) < 40);
            if (left != null) return (a.Date, left.Date);
        }
        return (null, null);
    }

    /// Looks for pen or fingerprint ink in the employee's half of the signature block. The signature often covers
    /// «محل امضاء», so any surviving label of the block on either side gives its height on the page.
    static Ink FindSignature(List<Word> words, SKColor[] px, byte[] gray, int w, int h)
    {
        var label = words.Where(x => x.Y > h * 0.4 && (x.Text.Contains("امضا") || x.Text.Contains("خانوادگ"))).MaxBy(x => x.Y);
        if (label == null) return Ink.NoLabel;
        int x0 = w / 10, x1 = w / 2, y0 = (int)(label.Y - h * 0.045), y1 = Math.Min(h, (int)(label.Y + h * 0.10));
        int colored = 0, bw = x1 - x0, bh = y1 - y0;
        var crop = new byte[bw * bh];
        for (int y = 0; y < bh; y++)
            for (int x = 0; x < bw; x++)
            {
                int i = (y + y0) * w + x + x0;
                var p = px[i];
                if (Math.Max(p.Red, Math.Max(p.Green, p.Blue)) - Math.Min(p.Red, Math.Min(p.Green, p.Blue)) > 45) colored++;
                crop[y * bw + x] = gray[i];
            }
        // Coloured ink, or (black pen) a stroke bigger than any printed letter group.
        return colored > 1500 || DateReader.LargestStroke(crop, bw, bh) > 95 ? Ink.Signed : Ink.Missing;
    }

    public void Dispose()
    {
        foreach (var e in _engines.Values.SelectMany(p => p)) e.Dispose();
    }
}
