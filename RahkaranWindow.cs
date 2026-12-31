using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace ContractCheck;

/// Rahkaran inside the app. The person using it signs in here.
/// Nothing of the session stays on the disk, unless they ask to be remembered. WebView2 then keeps the login, encrypted for this Windows user.
class RahkaranWindow : Form
{
    static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ContractCheck", "Rahkaran");
    static readonly string AddressFile = Path.Combine(Folder, "address.txt");
    readonly bool _remember;
    readonly Uri? _address;
    readonly Rahkaran? _driver;                     // the main window only, not its pop-ups
    readonly CoreWebView2Environment? _opener;      // a pop-up must share it
    Task? _ready;
    readonly WebView2 _web = new() { Dock = DockStyle.Fill };

    public RahkaranWindow(Uri? address, bool remember, System.Drawing.Icon? icon, CoreWebView2Environment? opener = null, Rahkaran? driver = null)
    {
        (_address, _remember, _opener, _driver) = (address, remember, opener, driver);
        (Text, Icon, WindowState) = ("راهکاران", icon, FormWindowState.Maximized);
        var save = new Button { Text = "ذخیره ساختار صفحه", Dock = DockStyle.Top, Height = 44, Enabled = false };
        save.Click += async (_, _) => await SaveStructure();
        Controls.Add(_web);
        Controls.Add(save);
        Load += async (_, _) =>
        {
            try
            {
                await Ready();
                save.Enabled = true;
                await Connect();
                if (address != null && remember) await File.WriteAllTextAsync(AddressFile, address.AbsoluteUri);
                if (address != null) _web.CoreWebView2.Navigate(address.AbsoluteUri);
            }
            catch (Exception e) { Say("راهکاران باز نشد: " + e.Message); }
        };
    }

    /// Shows the open window, or opens one. Another address or another "remember" needs a new window.
    public static void Open(Uri address, bool remember, System.Drawing.Icon? icon, Rahkaran driver)
    {
        var open = Application.OpenForms.OfType<RahkaranWindow>().FirstOrDefault(w => w._driver != null);
        if (open != null && open._address == address && open._remember == remember) { open.Activate(); return; }
        open?.Close();
        new RahkaranWindow(address, remember, icon, driver: driver).Show();
    }

    async Task Connect()
    {
        if (_driver == null) return;
        var web = _web.CoreWebView2;
        web.GetDevToolsProtocolEventReceiver("Page.fileChooserOpened").DevToolsProtocolEventReceived += (_, e) => _driver.ChooserOpened(e.ParameterObjectAsJson);
        await web.CallDevToolsProtocolMethodAsync("Page.enable", "{}");
        _driver.Connect((method, args) => _web.InvokeAsync(_ =>
        {
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Maximized;      // a minimized page hardly runs
            return new ValueTask<string>(web.CallDevToolsProtocolMethodAsync(method, args));
        }));
        FormClosing += (_, e) =>
        {
            if (_driver.Busy && MessageBox.Show(this, "کار پیوست هنوز تمام نشده است. پنجره بسته شود؟", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) e.Cancel = true;
        };
        FormClosed += (_, _) => _driver.Connect(null);
    }

    Task Ready() => _ready ??= Start();

    async Task Start()
    {
        var env = _opener ?? await CoreWebView2Environment.CreateAsync(null, Folder);
        var options = env.CreateCoreWebView2ControllerOptions();
        options.IsInPrivateModeEnabled = !_remember;
        await _web.EnsureCoreWebView2Async(env, options);
        _web.CoreWebView2!.Settings.IsPasswordAutosaveEnabled = _remember;
        // A pop-up page gets the same window with the same button.
        _web.CoreWebView2.NewWindowRequested += async (_, e) =>
        {
            using var wait = e.GetDeferral();
            e.Handled = true;
            try
            {
                var popup = new RahkaranWindow(null, _remember, Icon, env);
                popup.Show();
                await popup.Ready();
                e.NewWindow = popup._web.CoreWebView2;
                popup._web.CoreWebView2.WindowCloseRequested += (_, _) => popup.Close();
            }
            catch (Exception x) { Say("پنجره تازه باز نشد: " + x.Message); }
        };
    }

    public static string? RememberedAddress => File.Exists(AddressFile) ? File.ReadAllText(AddressFile) : null;

    /// Removes the saved login and address. Rahkaran windows are closed first, because an open one could save them again.
    public static async Task Forget()
    {
        foreach (var w in Application.OpenForms.OfType<RahkaranWindow>().ToList()) w.Close();
        using var w2 = new RahkaranWindow(null, true, null);
        w2.CreateControl();
        await w2.Ready();
        await w2._web.CoreWebView2.Profile.ClearBrowsingDataAsync();
        File.Delete(AddressFile);
    }

    async Task SaveStructure()
    {
        try
        {
            using var script = new StreamReader(typeof(RahkaranWindow).Assembly.GetManifestResourceStream("wwwroot.structure.js")!);
            var text = JsonSerializer.Deserialize<string>(await _web.CoreWebView2.ExecuteScriptAsync(await script.ReadToEndAsync()));
            using var d = new SaveFileDialog { Title = "ذخیره ساختار صفحه", Filter = "Text (*.txt)|*.txt", FileName = "ساختار صفحه.txt" };
            if (d.ShowDialog(this) == DialogResult.OK) await File.WriteAllTextAsync(d.FileName, text);
        }
        catch (Exception e) { Say("ساختار صفحه ذخیره نشد: " + e.Message); }
    }

    void Say(string text) => MessageBox.Show(this, text, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
}
