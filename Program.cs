using System.Diagnostics;
using ContractCheck.Components;
using Microsoft.AspNetCore.Components.WebView.WindowsForms;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Web.WebView2.Core;

namespace ContractCheck;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args is ["--selftest"]) return SelfTest.Run();
        if (args is ["--read", var pdf]) return SelfTest.Read(pdf);

        ApplicationConfiguration.Initialize();
        try { CoreWebView2Environment.GetAvailableBrowserVersionString(); }
        catch (WebView2RuntimeNotFoundException)
        {
            if (MessageBox.Show("برای نمایش پنجره برنامه، «Microsoft WebView2» لازم است که روی این ویندوز نیست.\nصفحه دانلود آن از سایت مایکروسافت باز شود؟",
                    "کنترل قراردادها", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                Process.Start(new ProcessStartInfo("https://go.microsoft.com/fwlink/p/?LinkId=2124703") { UseShellExecute = true });
            return 1;
        }
        Updater.CleanUp(Environment.ProcessPath!);       // the exe an update replaced
        try { Application.Run(new MainForm(new Store())); }
        catch (Exception e) when (e is Microsoft.Data.Sqlite.SqliteException or UnauthorizedAccessException)
        {
            MessageBox.Show($"فایل دیتابیس کنار برنامه باز یا ساخته نشد:\n{Store.DefaultPath}\n\nبرنامه را در پوشه‌ای بگذارید که اجازه نوشتن دارد، مثل Documents.\n\n{e.Message}",
                "کنترل قراردادها", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
        catch (Exception e)
        {
            MessageBox.Show("برنامه باز نشد:\n" + e.Message, "کنترل قراردادها", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
        return 0;
    }
}

class MainForm : Form
{
    public MainForm(Store store)
    {
        var runner = new Runner(store);
        var rahkaran = new Rahkaran();
        Text = "کنترل قراردادهای پرسنل";
        using (var icon = typeof(MainForm).Assembly.GetManifestResourceStream("app.ico")!) Icon = new System.Drawing.Icon(icon);
        MinimumSize = new System.Drawing.Size(900, 600);
        WindowState = FormWindowState.Maximized;

        var services = new ServiceCollection();
        services.AddWindowsFormsBlazorWebView();
        services.AddSingleton(store);
        services.AddSingleton(runner);
        services.AddSingleton(rahkaran);
        services.AddSingleton(new Desktop(this, rahkaran));
        services.AddSingleton(new Updater("infoataback-tech/scanconstract", "ContractCheck.exe", Environment.ProcessPath!, AboutPage.Version));

        var view = new EmbeddedWebView
        {
            Dock = DockStyle.Fill,
            HostPage = "wwwroot/index.html",
            Services = services.BuildServiceProvider(),
        };
        // The default is a folder next to the exe, where only the database belongs.
        view.BlazorWebViewInitializing += (_, e) => e.UserDataFolder =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ContractCheck", "WebView2");
        view.RootComponents.Add<Home>("#app");
        Controls.Add(view);

        FormClosing += (_, e) =>
        {
            if (rahkaran.Busy && MessageBox.Show(this, "کار پیوست در راهکاران هنوز تمام نشده است. برنامه بسته شود؟", Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) { e.Cancel = true; return; }
            if (runner.Busy && MessageBox.Show(this, "بررسی هنوز تمام نشده و نتیجه آن ذخیره نمی‌شود. برنامه بسته شود؟", Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) e.Cancel = true;
        };
    }
}

/// Serves the page from inside the exe.
class EmbeddedWebView : BlazorWebView
{
    public override IFileProvider CreateFileProvider(string contentRootDir) => new EmbeddedFileProvider(typeof(EmbeddedWebView).Assembly, "wwwroot");
}

/// Windows dialogs for the page.
public class Desktop(Form owner, Rahkaran rahkaran)
{
    const string Excel = "Excel (*.xlsx)|*.xlsx";

    public Task<string?> PickFolder(string? current) => Ask(() =>
    {
        using var d = new FolderBrowserDialog { UseDescriptionForTitle = true, Description = "پوشه قراردادها", InitialDirectory = Directory.Exists(current) ? current : "" };
        return d.ShowDialog(owner) == DialogResult.OK ? d.SelectedPath : null;
    });

    public Task<string?> PickExcel() => Ask(() =>
    {
        using var d = new OpenFileDialog { Title = "لیست پرسنل فعال", Filter = Excel };
        return d.ShowDialog(owner) == DialogResult.OK ? d.FileName : null;
    });

    /// Asks where to save, writes the file and opens it. Returns the path, or null when cancelled.
    public async Task<string?> SaveExcel(string name, byte[] content)
    {
        var path = await Ask(() =>
        {
            using var d = new SaveFileDialog { Title = "ذخیره فایل اکسل", Filter = Excel, FileName = name };
            return d.ShowDialog(owner) == DialogResult.OK ? d.FileName : null;
        });
        if (path == null) return null;
        await File.WriteAllBytesAsync(path, content);
        try { Open(path); } catch (System.ComponentModel.Win32Exception) { }     // no Excel here; the file is saved anyway
        return path;
    }

    public void Close() => owner.BeginInvoke(owner.Close);

    public void Open(string path) => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });

    public void OpenRahkaran(Uri address, bool remember) => owner.BeginInvoke(() => RahkaranWindow.Open(address, remember, owner.Icon, rahkaran));

    public string? RahkaranAddress => RahkaranWindow.RememberedAddress;

    public Task ForgetRahkaran()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        owner.BeginInvoke(async () =>
        {
            try { await RahkaranWindow.Forget(); done.SetResult(); }
            catch (Exception e) { done.SetException(e); }
        });
        return done.Task;
    }

    public Task<bool> Confirm(string question) => Ask(() =>
        MessageBox.Show(owner, question, owner.Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign) == DialogResult.Yes);

    /// Posts the dialog, because WebView2 freezes when a modal loop starts inside one of its own events.
    Task<T> Ask<T>(Func<T> dialog)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        owner.BeginInvoke(() =>
        {
            try { done.SetResult(dialog()); }
            catch (Exception e) { done.SetException(e); }
        });
        return done.Task;
    }
}
