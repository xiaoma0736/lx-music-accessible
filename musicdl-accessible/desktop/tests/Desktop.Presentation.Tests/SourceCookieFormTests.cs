using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Desktop.UI.Forms;
using Desktop.UI.Security;
using Desktop.UI.Settings;
using Xunit;

namespace Desktop.Presentation.Tests
{
    public sealed class SourceCookieFormTests
    {
        private const string SyntheticCookie = "SYNTHETIC-COOKIE-7303";

        [Fact]
        public void Cookie_form_uses_accessible_explicit_contract()
        {
            string path = CreateSettingsPath();
            try
            {
                using (SourceCookieForm form = CreateForm(path))
                {
                    form.Show();

                    Assert.Equal("Cookie 设置", form.Text);
                    Assert.Equal("Cookie 设置", form.AccessibleName);
                    AccessibleLabel inputLabel = Find<AccessibleLabel>(form, "QQMusicCookieLabel");
                    TextBox input = Find<TextBox>(form, "QQMusicCookie");
                    Label explanation = Find<Label>(form, "CookieExplanation");
                    Button save = Find<Button>(form, "Save");
                    Button clear = Find<Button>(form, "ClearAll");
                    Button close = Find<Button>(form, "Close");

                    Assert.Equal("QQ音乐 Cookie", inputLabel.Text);
                    Assert.Equal("QQ音乐 Cookie", inputLabel.AccessibleName);
                    Assert.False(inputLabel.TabStop);
                    Assert.Equal(0, inputLabel.TabIndex);
                    Assert.Same(input, inputLabel.AssociatedControl);

                    Assert.True(input.Multiline);
                    Assert.True(input.UseSystemPasswordChar);
                    Assert.Equal("QQ音乐 Cookie", input.AccessibleName);
                    Assert.True(input.TabStop);
                    Assert.Equal(1, input.TabIndex);
                    Assert.Same(input, form.ActiveControl);

                    Assert.Contains("仅保存", explanation.Text);
                    Assert.Contains("本机", explanation.Text);
                    Assert.Contains("个人使用", explanation.Text);
                    Assert.Contains("不要分享", explanation.Text);
                    Assert.False(explanation.TabStop);

                    Assert.Equal("保存 Cookie", save.Text);
                    Assert.Equal("保存 Cookie", save.AccessibleName);
                    Assert.Equal(3, save.TabIndex);
                    Assert.Equal("清除全部", clear.Text);
                    Assert.Equal("清除全部", clear.AccessibleName);
                    Assert.Equal(4, clear.TabIndex);
                    Assert.Equal("关闭", close.Text);
                    Assert.Equal("关闭", close.AccessibleName);
                    Assert.Equal(5, close.TabIndex);
                    Assert.Null(form.AcceptButton);
                    Assert.Null(form.CancelButton);
                }
            }
            finally
            {
                DeleteRoot(path);
            }
        }

        [Fact]
        public void Saving_explicitly_encrypts_persists_and_transfers_without_plaintext_surfaces()
        {
            string path = CreateSettingsPath();
            try
            {
                var requests = new List<IReadOnlyDictionary<string, string>>();
                AppSettings settings;
                SourceCookieForm form;
                CreateForm(path, cookies =>
                {
                    requests.Add(cookies);
                    return Task.FromResult(true);
                }, out settings, out form);
                using (form)
                {
                    form.Show();
                    form.Controls.Find("QQMusicCookie", true).Single().Text = SyntheticCookie;
                    Find<Button>(form, "Save").PerformClick();
                    PumpWinForms(() => !string.IsNullOrEmpty(form.ResultMessage));

                    var request = Assert.Single(requests);
                    Assert.Equal("QQMusicClient", Assert.Single(request).Key);
                    Assert.Equal(SyntheticCookie, Assert.Single(request).Value);
                    Assert.NotEqual(SyntheticCookie, settings.EncryptedSourceCookies);
                    string persisted = File.ReadAllText(path);
                    Assert.DoesNotContain(SyntheticCookie, persisted, StringComparison.Ordinal);
                    Assert.Equal("Cookie 已保存。", form.ResultMessage);
                    Assert.DoesNotContain(SyntheticCookie, form.ResultMessage, StringComparison.Ordinal);
                    Assert.DoesNotContain(SyntheticCookie, Find<Label>(form, "Message").Text, StringComparison.Ordinal);
                    Assert.Same(Find<Button>(form, "Save"), form.ActiveControl);
                }
            }
            finally
            {
                DeleteRoot(path);
            }
        }

        [Fact]
        public void Empty_save_and_clear_all_send_empty_mapping_and_clear_encrypted_state()
        {
            string path = CreateSettingsPath();
            try
            {
                var requests = new List<IReadOnlyDictionary<string, string>>();
                AppSettings settings;
                SourceCookieForm form;
                CreateForm(path, cookies =>
                {
                    requests.Add(cookies);
                    return Task.FromResult(true);
                }, out settings, out form);
                using (form)
                {
                    form.Show();
                    settings.EncryptedSourceCookies = "preexisting-encrypted-bytes";
                    Find<Button>(form, "Save").PerformClick();
                    PumpWinForms(() => !string.IsNullOrEmpty(form.ResultMessage));

                    Assert.Empty(Assert.Single(requests));
                    Assert.Equal(string.Empty, settings.EncryptedSourceCookies);
                    Assert.Equal("Cookie 已清除。", form.ResultMessage);

                    settings.EncryptedSourceCookies = "preexisting-encrypted-bytes";
                    requests.Clear();
                    Find<Button>(form, "ClearAll").PerformClick();
                    PumpWinForms(() => form.ResultMessage == "Cookie 已清除。");

                    Assert.Empty(Assert.Single(requests));
                    Assert.Equal(string.Empty, settings.EncryptedSourceCookies);
                    Assert.Equal("Cookie 已清除。", form.ResultMessage);
                    Assert.Same(Find<Button>(form, "ClearAll"), form.ActiveControl);
                }
            }
            finally
            {
                DeleteRoot(path);
            }
        }

        [Fact]
        public void Transfer_failure_is_safe_private_and_does_not_persist_a_new_cookie()
        {
            string path = CreateSettingsPath();
            try
            {
                var settings = new AppSettings { EncryptedSourceCookies = "existing-encrypted-bytes" };
                var store = new AppSettingsStore(path);
                using (var form = new SourceCookieForm(
                    settings,
                    store,
                    new ProtectedSettings(),
                    cookies => Task.FromResult(false)))
                {
                    form.Show();
                    Find<TextBox>(form, "QQMusicCookie").Text = SyntheticCookie;
                    Find<Button>(form, "Save").PerformClick();
                    PumpWinForms(() => !string.IsNullOrEmpty(form.ResultMessage));

                    Assert.Equal("保存 Cookie 失败，请重试。", form.ResultMessage);
                    Assert.DoesNotContain(SyntheticCookie, form.ResultMessage, StringComparison.Ordinal);
                    Assert.Equal("existing-encrypted-bytes", settings.EncryptedSourceCookies);
                    Assert.False(File.Exists(path));
                    Assert.Same(Find<TextBox>(form, "QQMusicCookie"), form.ActiveControl);
                }
            }
            finally
            {
                DeleteRoot(path);
            }
        }

        [Fact]
        public void Close_and_focus_changes_do_not_transfer_or_persist()
        {
            string path = CreateSettingsPath();
            try
            {
                var requests = new List<IReadOnlyDictionary<string, string>>();
                AppSettings settings;
                SourceCookieForm form;
                CreateForm(path, cookies =>
                {
                    requests.Add(cookies);
                    return Task.FromResult(true);
                }, out settings, out form);
                using (form)
                {
                    form.Show();
                    Find<TextBox>(form, "QQMusicCookie").Text = SyntheticCookie;
                    Find<Button>(form, "Close").PerformClick();

                    Assert.Empty(requests);
                    Assert.Equal(string.Empty, settings.EncryptedSourceCookies);
                    Assert.False(File.Exists(path));
                    Assert.Equal(DialogResult.Cancel, form.DialogResult);
                }
            }
            finally
            {
                DeleteRoot(path);
            }
        }

        [Fact]
        public void Main_tools_menu_exposes_cookie_command_without_shortcut()
        {
            using (MainForm form = CreateMainForm())
            {
                ToolStripMenuItem toolsMenu = form.ShortcutMenuForTests
                    .Items
                    .OfType<ToolStripMenuItem>()
                    .Single(menu => menu.Text == "工具(&T)");
                ToolStripMenuItem item = toolsMenu.DropDownItems
                    .OfType<ToolStripMenuItem>()
                    .Single(menuItem => menuItem.Name == "SourceCookies");

                Assert.Equal("Cookie 设置", item.Text);
                Assert.Equal("Cookie 设置", item.AccessibleName);
                Assert.Equal(Keys.None, item.ShortcutKeys);
            }
        }

        private static SourceCookieForm CreateForm(string path)
        {
            AppSettings settings;
            SourceCookieForm form;
            CreateForm(path, cookies => Task.FromResult(true), out settings, out form);
            return form;
        }

        private static void CreateForm(
            string path,
            Func<IReadOnlyDictionary<string, string>, Task<bool>> transfer,
            out AppSettings settings,
            out SourceCookieForm form)
        {
            settings = new AppSettings();
            form = new SourceCookieForm(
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
                new AppSettingsStore(Path.Combine(Path.GetTempPath(), "MusicDLAccessibleTests", "unused-settings.json")));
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
}
