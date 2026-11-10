using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Desktop.Models;
using Desktop.UI.Forms;
using Desktop.UI.Security;
using Desktop.UI.Settings;
using Xunit;

public sealed class ProxySettingsFormTests
{
    private const string SyntheticHost = "proxy.example.invalid";
    private const string SyntheticUsername = "SYNTHETIC-PROXY-USER-7313";
    private const string SyntheticPassword = "SYNTHETIC-PROXY-PASSWORD-7314";
    private const string RestartMessage = "\u4ee3\u7406\u8bbe\u7f6e\u5c06\u5728\u91cd\u542f\u5e94\u7528\u540e\u751f\u6548\u3002";

    [Fact]
    public void Dialog_maps_accessible_mode_values_and_loads_encrypted_configuration()
    {
        string path = CreateSettingsPath();
        try
        {
            var protection = new ProtectedSettings();
            var settings = new AppSettings
            {
                EncryptedProxyConfiguration = protection.ProtectProxyConfiguration(
                    new ProxyConfiguration
                    {
                        Mode = "socks5",
                        Host = SyntheticHost,
                        Port = 1080,
                        Username = SyntheticUsername,
                        Password = SyntheticPassword
                    })
            };
            using (ProxySettingsForm form = CreateForm(path, settings, proxy => Task.FromResult(true)))
            {
                form.Show();
                ComboBox mode = Find<ComboBox>(form, "ProxyMode");
                TextBox host = Find<TextBox>(form, "ProxyHost");
                TextBox port = Find<TextBox>(form, "ProxyPort");
                TextBox username = Find<TextBox>(form, "ProxyUsername");
                TextBox password = Find<TextBox>(form, "ProxyPassword");

                Assert.Equal(new[] { "\u65e0", "HTTP", "SOCKS5" }, mode.Items.OfType<string>().ToArray());
                Assert.Equal(2, mode.SelectedIndex);
                Assert.Equal(SyntheticHost, host.Text);
                Assert.Equal("1080", port.Text);
                Assert.Equal(SyntheticUsername, username.Text);
                Assert.Equal(SyntheticPassword, password.Text);
                Assert.True(password.UseSystemPasswordChar);
                Assert.Contains("\u52a0\u5bc6", Find<Label>(form, "ProxyExplanation").Text, StringComparison.Ordinal);
                Assert.Contains("\u91cd\u542f", Find<Label>(form, "ProxyExplanation").Text, StringComparison.Ordinal);
                Assert.True(form is Form && ((Form)form).AccessibleName == "\u4ee3\u7406\u8bbe\u7f6e");
            }
        }
        finally
        {
            DeleteRoot(path);
        }
    }

    [Fact]
    public void Save_maps_modes_sends_once_persists_encrypted_and_reports_restart()
    {
        string path = CreateSettingsPath();
        try
        {
            var requests = new List<ProxyConfiguration>();
            AppSettings settings = new AppSettings();
            ProxySettingsForm form = CreateForm(path, settings, proxy =>
            {
                requests.Add(proxy);
                return Task.FromResult(true);
            });
            using (form)
            {
                form.Show();
                Find<ComboBox>(form, "ProxyMode").SelectedIndex = 1;
                Find<TextBox>(form, "ProxyHost").Text = SyntheticHost;
                Find<TextBox>(form, "ProxyPort").Text = "8080";
                Find<TextBox>(form, "ProxyUsername").Text = SyntheticUsername;
                Find<TextBox>(form, "ProxyPassword").Text = SyntheticPassword;
                Find<Button>(form, "SaveProxy").PerformClick();
                PumpWinForms(() => !string.IsNullOrEmpty(form.ResultMessage));

                ProxyConfiguration request = Assert.Single(requests);
                Assert.Equal("http", request.Mode);
                Assert.Equal(SyntheticHost, request.Host);
                Assert.Equal(8080, request.Port);
                Assert.Equal(SyntheticUsername, request.Username);
                Assert.Equal(SyntheticPassword, request.Password);
                Assert.Equal(RestartMessage, form.ResultMessage);
                Assert.NotEqual(SyntheticUsername, settings.EncryptedProxyConfiguration, StringComparer.Ordinal);
                Assert.NotEqual(SyntheticPassword, settings.EncryptedProxyConfiguration, StringComparer.Ordinal);
                string persisted = File.ReadAllText(path);
                Assert.Contains("EncryptedProxyConfiguration", persisted, StringComparison.Ordinal);
                Assert.DoesNotContain(SyntheticUsername, persisted, StringComparison.Ordinal);
                Assert.DoesNotContain(SyntheticPassword, persisted, StringComparison.Ordinal);
                Assert.Same(Find<Button>(form, "SaveProxy"), form.ActiveControl);
            }
        }
        finally
        {
            DeleteRoot(path);
        }
    }

    [Theory]
    [InlineData("missing-host")]
    [InlineData("missing-port")]
    [InlineData("bad-port")]
    public void Invalid_save_is_announced_privately_without_transfer_or_persistence(string caseName)
    {
        string path = CreateSettingsPath();
        try
        {
            var requests = new List<ProxyConfiguration>();
            AppSettings settings = new AppSettings { EncryptedProxyConfiguration = "existing-encrypted-bytes" };
            using (ProxySettingsForm form = CreateForm(path, settings, proxy =>
            {
                requests.Add(proxy);
                return Task.FromResult(true);
            }))
            {
                form.Show();
                var mode = Find<ComboBox>(form, "ProxyMode");
                mode.SelectedIndex = 1;
                Find<TextBox>(form, "ProxyHost").Text = caseName == "missing-host" ? string.Empty : SyntheticHost;
                Find<TextBox>(form, "ProxyPort").Text =
                    caseName == "missing-port" ? string.Empty :
                    caseName == "bad-port" ? "70000" : "8080";
                Find<Button>(form, "SaveProxy").PerformClick();
                PumpWinForms(() => !string.IsNullOrEmpty(form.ResultMessage));

                Assert.Empty(requests);
                Assert.Equal("existing-encrypted-bytes", settings.EncryptedProxyConfiguration);
                Assert.False(File.Exists(path));
                Assert.Contains("\u8bf7\u8f93\u5165\u6709\u6548\u7684\u4ee3\u7406\u4e3b\u673a\u548c\u7aef\u53e3", form.ResultMessage, StringComparison.Ordinal);
                Assert.DoesNotContain(SyntheticHost, form.ResultMessage, StringComparison.Ordinal);
                Assert.Same(Find<TextBox>(form, "ProxyHost"), form.ActiveControl);
            }
        }
        finally
        {
            DeleteRoot(path);
        }
    }

    [Fact]
    public void Clear_explicitly_sends_none_clears_persistence_and_reports_restart()
    {
        string path = CreateSettingsPath();
        try
        {
            var requests = new List<ProxyConfiguration>();
            var protection = new ProtectedSettings();
            var settings = new AppSettings
            {
                EncryptedProxyConfiguration = protection.ProtectProxyConfiguration(
                    new ProxyConfiguration { Mode = "http", Host = SyntheticHost, Port = 8080 })
            };
            using (ProxySettingsForm form = CreateForm(path, settings, proxy =>
            {
                requests.Add(proxy);
                return Task.FromResult(true);
            }))
            {
                form.Show();
                Find<Button>(form, "ClearProxy").PerformClick();
                PumpWinForms(() => !string.IsNullOrEmpty(form.ResultMessage));

                ProxyConfiguration request = Assert.Single(requests);
                Assert.Equal("none", request.Mode);
                Assert.Equal(string.Empty, settings.EncryptedProxyConfiguration);
                Assert.Equal(0, Find<ComboBox>(form, "ProxyMode").SelectedIndex);
                Assert.Equal(string.Empty, Find<TextBox>(form, "ProxyHost").Text);
                Assert.Equal(string.Empty, Find<TextBox>(form, "ProxyPort").Text);
                Assert.Equal(RestartMessage, form.ResultMessage);
                Assert.Same(Find<Button>(form, "ClearProxy"), form.ActiveControl);
            }
        }
        finally
        {
            DeleteRoot(path);
        }
    }

    [Fact]
    public void Saving_none_clears_even_when_disabled_fields_contain_stale_values()
    {
        string path = CreateSettingsPath();
        try
        {
            var requests = new List<ProxyConfiguration>();
            var settings = new AppSettings
            {
                EncryptedProxyConfiguration = "existing-encrypted-bytes"
            };
            using (ProxySettingsForm form = CreateForm(path, settings, proxy =>
            {
                requests.Add(proxy);
                return Task.FromResult(true);
            }))
            {
                form.Show();
                Find<ComboBox>(form, "ProxyMode").SelectedIndex = 1;
                Find<TextBox>(form, "ProxyHost").Text = SyntheticHost;
                Find<TextBox>(form, "ProxyPort").Text = "70000";
                Find<ComboBox>(form, "ProxyMode").SelectedIndex = 0;
                Find<Button>(form, "SaveProxy").PerformClick();
                PumpWinForms(() => !string.IsNullOrEmpty(form.ResultMessage));

                ProxyConfiguration request = Assert.Single(requests);
                Assert.Equal("none", request.Mode);
                Assert.Equal(string.Empty, settings.EncryptedProxyConfiguration);
                Assert.Equal(RestartMessage, form.ResultMessage);
            }
        }
        finally
        {
            DeleteRoot(path);
        }
    }

    [Fact]
    public void Mode_selection_and_close_do_not_transfer_or_steal_focus()
    {
        string path = CreateSettingsPath();
        try
        {
            var requests = new List<ProxyConfiguration>();
            using (ProxySettingsForm form = CreateForm(path, proxy =>
            {
                requests.Add(proxy);
                return Task.FromResult(true);
            }))
            {
                form.Show();
                Control expectedFocus = form.ActiveControl;
                Find<ComboBox>(form, "ProxyMode").SelectedIndex = 1;
                Find<ComboBox>(form, "ProxyMode").SelectedIndex = 2;
                Assert.Empty(requests);
                Assert.Same(expectedFocus, form.ActiveControl);
                Find<Button>(form, "CloseProxy").PerformClick();

                Assert.Empty(requests);
                Assert.Equal(DialogResult.Cancel, form.DialogResult);
            }
        }
        finally
        {
            DeleteRoot(path);
        }
    }

    [Fact]
    public void Controls_have_associated_names_and_logical_tab_order_without_container_tab_stops()
    {
        string path = CreateSettingsPath();
        try
        {
            using (ProxySettingsForm form = CreateForm(path, proxy => Task.FromResult(true)))
            {
                form.Show();
                Assert.IsType<AccessibleLabel>(Find<Control>(form, "ProxyModeLabel"));
                Assert.IsType<AccessibleLabel>(Find<Control>(form, "ProxyHostLabel"));
                Assert.IsType<AccessibleLabel>(Find<Control>(form, "ProxyPortLabel"));
                Assert.IsType<AccessibleLabel>(Find<Control>(form, "ProxyUsernameLabel"));
                Assert.IsType<AccessibleLabel>(Find<Control>(form, "ProxyPasswordLabel"));
                var modeLabel = (AccessibleLabel)Find<Control>(form, "ProxyModeLabel");
                var hostLabel = (AccessibleLabel)Find<Control>(form, "ProxyHostLabel");
                var portLabel = (AccessibleLabel)Find<Control>(form, "ProxyPortLabel");
                var usernameLabel = (AccessibleLabel)Find<Control>(form, "ProxyUsernameLabel");
                var passwordLabel = (AccessibleLabel)Find<Control>(form, "ProxyPasswordLabel");
                Assert.Same(Find<ComboBox>(form, "ProxyMode"), modeLabel.AssociatedControl);
                Assert.Same(Find<TextBox>(form, "ProxyHost"), hostLabel.AssociatedControl);
                Assert.Same(Find<TextBox>(form, "ProxyPort"), portLabel.AssociatedControl);
                Assert.Same(Find<TextBox>(form, "ProxyUsername"), usernameLabel.AssociatedControl);
                Assert.Same(Find<TextBox>(form, "ProxyPassword"), passwordLabel.AssociatedControl);
                Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 7, 8 }, Descendants(form)
                    .Where(control => control.TabStop)
                    .Select(control => control.TabIndex)
                    .OrderBy(index => index)
                    .ToArray());
                Assert.All(
                    form.Controls.Find("ProxyLayout", true).OfType<Control>()
                        .Where(control => control is TableLayoutPanel || control is FlowLayoutPanel || control is Label),
                    control => Assert.False(control.TabStop));

                ComboBox mode = Find<ComboBox>(form, "ProxyMode");
                mode.SelectedIndex = 0;
                TextBox host = Find<TextBox>(form, "ProxyHost");
                host.Text = SyntheticHost;
                Assert.False(host.Enabled);
                Assert.Equal(SyntheticHost, host.Text);
            }
        }
        finally
        {
            DeleteRoot(path);
        }
    }

    [Fact]
    public void Main_tools_menu_exposes_proxy_command_without_shortcut()
    {
        using (MainForm form = CreateMainForm())
        {
            ToolStripMenuItem toolsMenu = form.ShortcutMenuForTests
                .Items
                .OfType<ToolStripMenuItem>()
                .Single(menu => menu.Text == "\u5de5\u5177(&T)");
            ToolStripMenuItem item = toolsMenu.DropDownItems
                .OfType<ToolStripMenuItem>()
                .Single(menuItem => menuItem.Name == "ProxySettings");

            Assert.Equal("\u4ee3\u7406\u8bbe\u7f6e", item.Text);
            Assert.Equal("\u4ee3\u7406\u8bbe\u7f6e", item.AccessibleName);
            Assert.Equal(Keys.None, item.ShortcutKeys);
        }
    }

    private static ProxySettingsForm CreateForm(
        string path,
        Func<ProxyConfiguration, Task<bool>> transfer)
    {
        return CreateForm(path, new AppSettings(), transfer);
    }

    private static ProxySettingsForm CreateForm(
        string path,
        AppSettings settings,
        Func<ProxyConfiguration, Task<bool>> transfer)
    {
        return new ProxySettingsForm(
            settings,
            new AppSettingsStore(path),
            new ProtectedSettings(),
            transfer);
    }

    private static MainForm CreateMainForm()
    {
        return new MainForm(
            new FakeEngineClient(),
            new AppSettings(),
            new AppSettingsStore(Path.Combine(Path.GetTempPath(), "MusicDLAccessibleTests", "unused-proxy-settings.json")));
    }

    private static void PumpWinForms(Func<bool> done)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(2);
        while (!done() && DateTime.UtcNow < deadline)
        {
            Application.DoEvents();
            System.Threading.Thread.Sleep(10);
        }

        Assert.True(done());
    }

    private static IEnumerable<Control> Descendants(Control control)
    {
        foreach (Control child in control.Controls)
        {
            yield return child;
            foreach (Control descendant in Descendants(child))
            {
                yield return descendant;
            }
        }
    }

    private static T Find<T>(Control owner, string name) where T : Control
    {
        return owner.Controls.Find(name, true).OfType<T>().Single();
    }

    private static string CreateSettingsPath()
    {
        return Path.Combine(
            Path.GetTempPath(),
            "MusicDLAccessibleTests",
            Guid.NewGuid().ToString("N"),
            "settings.json");
    }

    private static void DeleteRoot(string path)
    {
        string root = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(root) && Directory.Exists(root))
        {
            Directory.Delete(root, true);
        }
    }
}
