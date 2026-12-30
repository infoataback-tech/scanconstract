using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

/// <summary>به‌روزرسانی از آخرین Release گیت‌هاب. فقط خود exe عوض می‌شود؛ فایل db کنار آن دست نمی‌خورد.</summary>
public sealed class Updater(string repo, string asset, string exe, Version current, HttpMessageHandler? handler = null)
{
    readonly HttpClient http = new(handler ?? new HttpClientHandler()) { Timeout = TimeSpan.FromMinutes(15) };
    (Version version, string url, string sha, long size)? found;

    /// <summary>شماره نسخه تازه‌تر، یا null</summary>
    public async Task<string?> Find()
    {
        found = null;
        using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var q = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{repo}/releases/latest");
        q.Headers.UserAgent.ParseAdd("app-update"); // گیت‌هاب بدون این سرآیند جواب نمی‌دهد
        using var r = await http.SendAsync(q, wait.Token);
        r.EnsureSuccessStatusCode();
        var o = JsonNode.Parse(await r.Content.ReadAsStringAsync(wait.Token))!;
        if (!Version.TryParse(((string?)o["tag_name"])?.TrimStart('v'), out var v) || v <= current) return null;
        var a = o["assets"]!.AsArray().FirstOrDefault(x => (string?)x!["name"] == asset) ?? throw new InvalidDataException($"{asset} در نسخه {v} نیست.");
        var (url, sha) = ((string)a["browser_download_url"]!, (string?)a["digest"]);
        if (!url.StartsWith($"https://github.com/{repo}/releases/download/") || sha?.StartsWith("sha256:") != true) throw new InvalidDataException("نشانی یا اثر انگشت فایل نسخه تازه درست نیست.");
        found = (v, url, sha[7..], (long)a["size"]!);
        return v.ToString();
    }

    /// <summary>دانلود، مقایسه SHA-256 و جابه‌جایی exe. اگر هر مرحله نشود، برنامه فعلی سر جایش می‌ماند.</summary>
    public async Task Install()
    {
        var (_, url, sha, size) = found ?? throw new InvalidOperationException("نسخه تازه‌ای پیدا نشده است.");
        string fresh = exe + ".new", old = exe + ".old";
        try
        {
            await using (var to = File.Create(fresh))
                for (var n = 1; n <= 5 && to.Length < size; n++)
                    try
                    {
                        using var q = new HttpRequestMessage(HttpMethod.Get, url);
                        if (to.Length > 0) q.Headers.Range = new(to.Length, null); // ادامه از همان جا که قطع شد
                        using var r = await http.SendAsync(q, HttpCompletionOption.ResponseHeadersRead);
                        r.EnsureSuccessStatusCode();
                        if (r.StatusCode != System.Net.HttpStatusCode.PartialContent) to.SetLength(0);
                        to.Seek(0, SeekOrigin.End);
                        await r.Content.CopyToAsync(to);
                    }
                    catch (Exception e) when (e is HttpRequestException or IOException && (e.HResult & 0xFFFF) != 112) // 112: دیسک پر است
                    {
                        if (n == 5) throw new HttpRequestException(e.Message, e);
                        await Task.Delay(n * 1000);
                    }
            await using (var f = File.OpenRead(fresh))
                if (f.Length != size || !Convert.ToHexString(await SHA256.HashDataAsync(f)).Equals(sha, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("فایل دانلودشده کامل یا سالم نیست.");
            File.Delete(old);
            File.Move(exe, old); // ویندوز تغییر نام exe در حال اجرا را می‌پذیرد، ولی بازنویسی آن را نه
            try { File.Move(fresh, exe); }
            catch { File.Move(old, exe); throw; }
        }
        catch { File.Delete(fresh); throw; }
    }

    /// <summary>اجرای نسخه تازه؛ آن نسخه با ‎--updated‎ تا بسته شدن این یکی صبر می‌کند</summary>
    public void Restart()
    {
        try { Process.Start(new ProcessStartInfo(exe, "--updated") { UseShellExecute = false })!.Dispose(); }
        catch { File.Move(exe, exe + ".new", true); File.Move(exe + ".old", exe); CleanUp(exe); throw; }
    }

    /// <summary>پیام ساده برای کاربر</summary>
    public static string Explain(Exception e) => e switch
    {
        HttpRequestException or OperationCanceledException or HttpIOException => "به گیت‌هاب وصل نشد. اینترنت را بررسی کنید و دوباره بزنید.",
        UnauthorizedAccessException => "این پوشه اجازه نوشتن ندارد. برنامه را با فایل db آن به پوشه‌ای مثل Documents ببرید و دوباره بزنید.",
        _ => e.Message,
    };

    public static void CleanUp(string exe)
    {
        foreach (var f in new[] { exe + ".old", exe + ".new" })
            for (var i = 0; File.Exists(f) && i < 20; i++)
                try { File.Delete(f); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(100); }
    }
}
