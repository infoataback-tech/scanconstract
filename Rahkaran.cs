using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ContractCheck;

/// One contract file and the employment order it belongs to. The user decides Go.
public class OrderFile
{
    public required string Path { get; init; }
    public string? Id { get; init; }
    public string Title { get; set; } = "";
    public string Name { get; set; } = "";
    public string Number { get; set; } = "";
    public string Start { get; set; } = "";
    public string End { get; set; } = "";
    public bool Found { get; set; }
    public bool Go { get; set; }
    public bool Done { get; set; }
    public string Note { get; set; } = "";
}

record OrderRow(string Name, string Code, string Number, string Start, string End);

/// Attaches contract files to employment orders by working in the open Rahkaran window as a person would:
/// filter by national ID, double-click the order, notes tab, add, upload, save, then reload and look again.
public class Rahkaran
{
    static readonly string Script = new StreamReader(typeof(Rahkaran).Assembly.GetManifestResourceStream("wwwroot.rahkaran.js")!).ReadToEnd().TrimEnd();
    static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    Func<string, string, Task<string>>? _call;      // a DevTools call to the open window
    CancellationTokenSource? _stop;
    TaskCompletionSource<int> _chooser = new();

    public bool Connected => _call != null;
    public bool Busy { get; private set; }
    public int Done { get; private set; }
    public int Total { get; private set; }
    public string? Message { get; private set; }
    public List<OrderFile>? Files { get; private set; }
    public event Action? Changed;

    /// null when the window closes.
    public void Connect(Func<string, string, Task<string>>? call)
    {
        _call = call;
        if (call == null) _stop?.Cancel();
        Changed?.Invoke();
    }

    /// Page.fileChooserOpened of the window.
    public void ChooserOpened(string json) => _chooser.TrySetResult((int?)JsonNode.Parse(json)!["backendNodeId"] ?? 0);

    public void Cancel() => _stop?.Cancel();

    public Task Find(string folder, string start, string end) => Job(async stop =>
    {
        Files = null;
        var files = Runner.Files(folder).Where(f => System.IO.Path.GetExtension(f).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => System.IO.Path.GetFileName(f).Length).Select(f => Describe(f, start, end)).ToList();      // "ID.pdf" before "ID-2.pdf"
        if (files.Count == 0) throw new InvalidOperationException("در این پوشه فایل PDF پیدا نشد.");
        Total = files.Count;
        await OpenList(stop);
        foreach (var g in files.GroupBy(f => f.Id))
        {
            if (g.Key != null)
            {
                var rows = await Orders(g.Key, stop);
                foreach (var f in g) Judge(f, rows, start, end);
                // Titles tell the files of one person apart, because a title that is already there is not attached again.
                foreach (var (n, f) in g.Index().Where(x => g.Take(x.Index).Any(o => o.Title == x.Item.Title)).ToList()) f.Title += $" - {n + 1}";
                foreach (var f in g.Skip(1).Where(f => f.Go)) (f.Go, f.Note) = (false, "فایل دیگری با همین کد ملی هست؛ اگر این هم باید پیوست شود تیک بزنید");
            }
            Done += g.Count();
            Changed?.Invoke();
        }
        Files = files;
    });

    /// Stops at the first failure: what goes wrong once would go wrong for everybody.
    public Task Attach() => Job(async stop =>
    {
        var files = Files!.Where(f => f.Go && !f.Done).ToList();
        Total = files.Count;
        await OpenList(stop);
        foreach (var f in files)
        {
            try
            {
                f.Note = await AttachOne(f, stop) ? "پیوست و ذخیره شد" : "از قبل پیوست شده بود";
                (f.Done, f.Go) = (true, false);
            }
            catch (Exception e)
            {
                f.Note = e is OperationCanceledException ? "نیمه‌کاره ماند؛ در راهکاران نگاه کنید" : e.Message;
                if (e is OperationCanceledException) throw;
                throw new InvalidOperationException($"کار در فایل {System.IO.Path.GetFileName(f.Path)} متوقف شد: {e.Message} پنجره راهکاران را همان‌طور نگه دارید و «ذخیره ساختار صفحه» را بزنید.");
            }
            Done++;
            Changed?.Invoke();
        }
    });

    internal static OrderFile Describe(string path, string start, string end)
    {
        var id = PersianText.IdFromFileName(path);
        if (id != null && !PersianText.IsNationalId(id)) id = null;
        var copy = Regex.Match(System.IO.Path.GetFileNameWithoutExtension(path), @"-(\d{1,2})$");
        return new() { Path = path, Id = id, Title = $"قرارداد {start} تا {end}" + (copy.Success ? $" ({copy.Groups[1].Value})" : ""), Note = id == null ? "نام فایل کد ملی معتبر نیست" : "" };
    }

    internal static void Judge(OrderFile f, List<OrderRow> rows, string start, string end)
    {
        var mine = rows.Where(r => PersianText.Normalize(r.Code).PadLeft(10, '0') == f.Id)
            .Select(r => r with { Start = PersianText.ParseDate(r.Start) ?? "", End = PersianText.ParseDate(r.End) ?? "", Number = PersianText.Normalize(r.Number) }).ToList();
        var exact = mine.Where(r => r.Start == start && r.End == end).ToList();
        var near = mine.Where(r => string.CompareOrdinal(r.Start, start) >= 0 && string.CompareOrdinal(r.Start, end) <= 0).ToList();
        if (mine.Count == 0) { f.Note = "حکمی با این کد ملی پیدا نشد"; return; }
        f.Name = mine[0].Name;
        if (exact.Count > 1 || exact.Count == 0 && near.Count > 1) { f.Note = "چند حکم برای این دوره هست؛ خودتان در راهکاران پیوست کنید"; return; }
        if ((exact.Count == 1 ? exact : near).FirstOrDefault() is not { } r) { f.Note = "حکمی برای این دوره پیدا نشد"; return; }
        (f.Number, f.Start, f.End, f.Found, f.Go) = (r.Number, r.Start, r.End, true, exact.Count == 1);
        if (!f.Go) f.Note = "تاریخ حکم با دوره یکی نیست؛ اگر درست است تیک بزنید";
    }

    async Task OpenList(CancellationToken stop)
    {
        var s = await Js("state()");
        if ((bool)s!["login"]!) throw new InvalidOperationException("اول در پنجره راهکاران وارد شوید.");
        if ((int)s["edits"]! > 0) throw new InvalidOperationException("در راهکاران یک حکم باز است؛ اول آن را ببندید.");
        if (!(bool)s["list"]!)
            await Call("Runtime.evaluate", new { expression = "location.href = '/Shell.aspx?page=' + encodeURIComponent('List.aspx?ComponentName=SystemGroup.HCM.Staff&EntityName=EmployeeStatute')" });
        else if (!(bool)s["listShown"]!) await Click("listTab", stop);
        await Until("shown('code')", n => (bool)n!, stop, "فهرست حکم کارگزینی در راهکاران باز نشد.", 60);
        await Until("rows()", n => n != null, stop, "فهرست حکم کارگزینی در راهکاران باز نشد.", 60);
    }

    async Task<List<OrderRow>> Orders(string id, CancellationToken stop)
    {
        await Js("markList()");
        await Click("code", stop);
        await Js("select('code')");
        await Call("Input.insertText", new { text = id });
        if (PersianText.Normalize((string?)await Js("value('code')")) != id) throw new InvalidOperationException("کد ملی در فیلتر راهکاران نوشته نشد.");
        await Enter();
        int empty = 0;
        // No match must hold for a while, because the table is also empty while it loads.
        var res = await Until("rows()", n => n != null && ((bool)n["fresh"]! || n["rows"]!.AsArray().Any(r => Code(r) == id)) && (n["rows"]!.AsArray().Any(r => Code(r) == id) || ++empty > 8), stop, "فیلتر کد ملی در راهکاران جواب نداد.");
        if (!(bool)res!["columns"]!) throw new InvalidOperationException("ستون‌های نام، کد پرسنلی، شماره، تاریخ اجرا و تاریخ اعتبار باید در فهرست راهکاران باشند.");
        return res["rows"].Deserialize<List<OrderRow>>(Web)!;

        static string Code(JsonNode? r) => PersianText.Normalize((string?)r!["code"]).PadLeft(10, '0');
    }

    async Task<bool> AttachOne(OrderFile f, CancellationToken stop)
    {
        var rows = await Orders(f.Id!, stop);
        int at = rows.FindIndex(r => PersianText.Normalize(r.Number) == f.Number && PersianText.ParseDate(r.Start) == f.Start && (PersianText.ParseDate(r.End) ?? "") == f.End && PersianText.Normalize(r.Code).PadLeft(10, '0') == f.Id);
        if (at < 0) throw new InvalidOperationException("حکم در فهرست پیدا نشد.");
        await Click("row", stop, at, 2);
        var o = (await Until("order()", n => n != null && (string?)n["start"] != "", stop, "حکم باز نشد.", 60))!;
        if (PersianText.Normalize((string?)o["id"]) is var nid && nid != "" && nid.PadLeft(10, '0') != f.Id || PersianText.Normalize((string?)o["number"]) != f.Number || PersianText.ParseDate((string?)o["start"]) != f.Start)
            throw new InvalidOperationException("حکمی که باز شد حکم این شخص نیست.");

        await OpenNotes(stop);
        if (await Has(f, 3, stop)) { await CloseOrder(stop); return false; }

        await Click("add", stop);
        await Edit("title", "titleCell", stop);
        await Click("title", stop);
        await Call("Input.insertText", new { text = f.Title });
        await Edit("upload", "fileCell", stop);
        await Upload(f.Path, stop);
        // From here a stop would leave it unclear whether the file was saved.
        stop = CancellationToken.None;
        await Click("save", stop);
        await Task.Delay(1500);
        await Until("idle()", n => (bool)n!, stop, "ذخیره پیوست تمام نشد.", 90);

        await Js("markNotes()");
        await Click("reload", stop);
        await Until("order() && (mainShown() || attachments()?.fresh)", n => n is JsonValue v && v.TryGetValue(out bool b) && b, stop, "حکم بعد از ذخیره دوباره باز نشد.", 60);
        await OpenNotes(stop);
        if (!await Has(f, 20, stop)) throw new InvalidOperationException("بعد از ذخیره، پیوست در حکم دیده نشد. شاید ذخیره شده باشد؛ حکم را در راهکاران نگاه کنید.");
        await CloseOrder(stop);
        return true;
    }

    async Task OpenNotes(CancellationToken stop)
    {
        if (!(bool)(await Js("shown('add')"))!) await Click("notesTab", stop);
        await Until("attachments()", n => n != null, stop, "بخش یادداشت حکم باز نشد.");
    }

    // shortcut: sees only the rows the table draws (about 7), scroll it when one order gets more attachments than that
    async Task<bool> Has(OrderFile f, int seconds, CancellationToken stop)
    {
        // Rows are filled in after the table appears, so "not there" needs a wait.
        for (var end = DateTime.UtcNow.AddSeconds(seconds); ; await Task.Delay(300, stop))
        {
            var n = await Until("attachments()", n => n != null, stop, "بخش یادداشت حکم باز نشد.");
            if (n!["rows"]!.AsArray().Any(r => r!.AsArray().Any(c => PersianText.Normalize((string?)c) == PersianText.Normalize(f.Title)))) return true;
            if (DateTime.UtcNow > end) return false;
        }
    }

    /// The editor of a cell shows by itself, on a click or on a double-click.
    async Task Edit(string editor, string cell, CancellationToken stop)
    {
        for (int clicks = 1; clicks <= 2 && !await Appears($"shown('{editor}')", stop); clicks++) await Click(cell, stop, clicks: clicks);
    }

    async Task Upload(string path, CancellationToken stop)
    {
        await Call("Page.setInterceptFileChooserDialog", new { enabled = true });
        try
        {
            _chooser = new();
            await Click("upload", stop);
            bool set = false, sent = false;
            var from = DateTime.UtcNow;
            for (; DateTime.UtcNow < from.AddSeconds(set ? 180 : 30); await Task.Delay(300, stop))
            {
                if ((string?)await Js("uploaded()") != null) return;
                if (_chooser.Task.IsCompleted && !set)
                {
                    await Call("DOM.setFileInputFiles", new { files = new[] { path }, backendNodeId = _chooser.Task.Result });
                    set = true;
                }
                else if (!set && (bool)(await Js("shown('fileInput')"))!) { await Click("fileInput", stop); await Task.WhenAny(_chooser.Task, Task.Delay(3000, stop)); }
                else if (set && !sent && (bool)(await Js("shown('send')"))!) { await Click("send", stop); sent = true; }
            }
            throw new InvalidOperationException("فایل در راهکاران بارگذاری نشد.");
        }
        finally { await Call("Page.setInterceptFileChooserDialog", new { enabled = false }); }
    }

    async Task CloseOrder(CancellationToken stop)
    {
        await Click("close", stop);
        await Until("state()", n => (int)n!["edits"]! == 0, stop, "حکم بسته نشد.");
        if (!(bool)(await Js("shown('code')"))!) await Click("listTab", stop);
    }

    async Task Job(Func<CancellationToken, Task> work)
    {
        if (Busy) return;
        (Busy, Done, Total, Message) = (true, 0, 0, null);
        using var stop = _stop = new CancellationTokenSource();
        Changed?.Invoke();
        try { await work(stop.Token); }
        catch (OperationCanceledException) { Message = Connected ? "کار متوقف شد." : "پنجره راهکاران بسته شد."; }
        catch (Exception e) { Message = e.Message; }
        finally { (Busy, _stop) = (false, null); Changed?.Invoke(); }
    }

    async Task Click(string what, CancellationToken stop, int arg = 0, int clicks = 1)
    {
        var p = await Until($"point('{what}', {arg})", n => n != null, stop, $"در صفحه راهکاران چیزی که لازم بود پیدا نشد ({what}).");
        double x = (double)p!["x"]!, y = (double)p["y"]!;
        await Call("Input.dispatchMouseEvent", new { type = "mouseMoved", x, y });
        for (int n = 1; n <= clicks; n++)
            foreach (var type in new[] { "mousePressed", "mouseReleased" })
                await Call("Input.dispatchMouseEvent", new { type, x, y, button = "left", clickCount = n });
        await Task.Delay(200, stop);
    }

    async Task Enter()
    {
        foreach (var type in new[] { "keyDown", "keyUp" })
            await Call("Input.dispatchKeyEvent", new { type, key = "Enter", code = "Enter", text = type == "keyDown" ? "\r" : "", windowsVirtualKeyCode = 13 });
    }

    async Task<bool> Appears(string js, CancellationToken stop)
    {
        for (int i = 0; i < 10; i++, await Task.Delay(300, stop)) if ((bool)(await Js(js))!) return true;
        return false;
    }

    async Task<JsonNode?> Until(string js, Func<JsonNode?, bool> ok, CancellationToken stop, string otherwise, int seconds = 30)
    {
        for (var end = DateTime.UtcNow.AddSeconds(seconds); ; await Task.Delay(300, stop))
        {
            stop.ThrowIfCancellationRequested();
            var n = await Js(js);
            if (ok(n)) return n;
            if (DateTime.UtcNow > end) throw new InvalidOperationException(otherwise);
        }
    }

    async Task<JsonNode?> Js(string call)
    {
        // `with` lets one call use several functions of the script.
        var r = await Call("Runtime.evaluate", new { expression = $"(() => {{ with ({Script}) return ({call}) }})()", returnByValue = true });
        if (r["exceptionDetails"] != null) throw new InvalidOperationException("صفحه راهکاران خوانده نشد: " + ((string?)r["result"]?["description"])?.Split('\n')[0]);
        return r["result"]!["value"];
    }

    async Task<JsonNode> Call(string method, object args) =>
        JsonNode.Parse(await (_call ?? throw new OperationCanceledException())(method, JsonSerializer.Serialize(args)))!;
}
