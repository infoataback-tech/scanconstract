using System.Diagnostics;
using System.Net.NetworkInformation;
using ContractCheck;
using ContractCheck.Components;

[assembly: System.Runtime.Versioning.SupportedOSPlatform("windows")]
[assembly: System.Runtime.Versioning.SupportedOSPlatform("linux")]

const string Url = "http://127.0.0.1:5077";
Console.OutputEncoding = System.Text.Encoding.UTF8;

if (args is ["--selftest"]) return SelfTest.Run();

if (IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(e => e.Port == 5077))
{
    OpenWindow();       // already running
    return 0;
}

var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
builder.WebHost.UseUrls(Url);           // this computer only: the files are personal documents
builder.Configuration["AllowedHosts"] = "127.0.0.1";
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddSingleton(new Store());
builder.Services.AddSingleton<Runner>();
var app = builder.Build();

app.UseAntiforgery();
app.MapStaticAssets();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
app.MapGet("/roster-template", () => Results.File(ExcelFiles.RosterTemplate(), Xlsx, "نمونه لیست پرسنل.xlsx"));
app.MapGet("/runs/{id:long}/excel", (long id, Store s) => s.Runs().FirstOrDefault(r => r.Id == id) is { } run
    ? Results.File(ExcelFiles.Report(run, s.Contracts(id), s.Unsigned(id)), Xlsx, $"نتیجه قراردادها {run.Start.Replace('/', '-')} تا {run.End.Replace('/', '-')}.xlsx")
    : Results.NotFound());
app.MapGet("/contracts/{id:long}/file", (long id, Store s) =>
    s.ContractPath(id) is { } p && File.Exists(p) && Path.GetExtension(p).Equals(".pdf", StringComparison.OrdinalIgnoreCase)
        ? Results.File(p, "application/pdf") : Results.NotFound("فایل پیدا نشد"));

app.Lifetime.ApplicationStarted.Register(() =>
{
    Console.WriteLine($"ContractCheck: {Url}\nClose this window to exit the program.");
    OpenWindow();
});
app.Run();
return 0;

static void OpenWindow()
{
    if (!OperatingSystem.IsWindows()) return;
    try { Process.Start(new ProcessStartInfo("msedge", $"--app={Url} --start-maximized") { UseShellExecute = true }); }
    catch { try { Process.Start(new ProcessStartInfo(Url) { UseShellExecute = true }); } catch { Console.WriteLine("Open " + Url); } }
}
