using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace ContractCheck;

/// Rahkaran inside the app. The account owner signs in here; nothing of the session stays on the disk.
class RahkaranWindow : Form
{
    readonly WebView2 _web = new() { Dock = DockStyle.Fill };

    public RahkaranWindow(Uri? address, System.Drawing.Icon? icon)
    {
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
                if (address != null) _web.CoreWebView2.Navigate(address.AbsoluteUri);
            }
            catch (Exception e) { Say("راهکاران باز نشد: " + e.Message); }
        };
    }

    async Task Ready()
    {
        if (_web.CoreWebView2 != null) return;
        var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ContractCheck", "Rahkaran"));
        var options = env.CreateCoreWebView2ControllerOptions();
        options.IsInPrivateModeEnabled = true;
        await _web.EnsureCoreWebView2Async(env, options);
        _web.CoreWebView2!.Settings.IsPasswordAutosaveEnabled = false;
        // A pop-up page gets the same window with the same button.
        _web.CoreWebView2.NewWindowRequested += async (_, e) =>
        {
            using var wait = e.GetDeferral();
            var popup = new RahkaranWindow(null, Icon);
            popup.Show();
            await popup.Ready();
            e.NewWindow = popup._web.CoreWebView2;
            e.Handled = true;
            popup._web.CoreWebView2.WindowCloseRequested += (_, _) => popup.Close();
        };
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
