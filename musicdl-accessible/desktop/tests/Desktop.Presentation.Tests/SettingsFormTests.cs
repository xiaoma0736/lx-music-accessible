using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Desktop.UI.Forms;
using Desktop.UI.Presentation;
using Desktop.UI.Settings;
using Xunit;

namespace Desktop.Presentation.Tests
{
    public sealed class SettingsFormTests
    {
        [Fact]
        public void Settings_form_uses_accessible_control_contract()
        {
            AppSettings settings = new AppSettings
            {
                DownloadDirectory = @"C:\Music",
                LimitPerSource = 7
            };
            using (SettingsForm form = CreateForm(settings, new AppSettingsStore(Path.Combine(Path.GetTempPath(), "MusicDLAccessibleTests", "unused-settings.json"))))
            {
                Assert.Equal("设置", form.Text);
                Assert.Equal(System.Drawing.SystemFonts.MessageBoxFont, form.Font);
                Assert.Equal(AutoScaleMode.Dpi, form.AutoScaleMode);
                Assert.Equal(FormBorderStyle.FixedDialog, form.FormBorderStyle);
                Assert.False(form.ShowInTaskbar);

                AccessibleLabel downloadLabel = Find<AccessibleLabel>(form, "DownloadDirectoryLabel");
                TextBox download = Find<TextBox>(form, "DownloadDirectory");
                AccessibleLabel limitLabel = Find<AccessibleLabel>(form, "LimitPerSourceLabel");
                NumericUpDown limit = Find<NumericUpDown>(form, "LimitPerSource");
                Label message = Find<Label>(form, "Message");
                Button save = Find<Button>(form, "Save");
                Button cancel = Find<Button>(form, "Cancel");

                Assert.Equal("下载目录", downloadLabel.Text);
                Assert.Equal("下载目录", downloadLabel.AccessibleName);
                Assert.False(downloadLabel.UseMnemonic);
                Assert.False(downloadLabel.TabStop);
                Assert.Equal(0, downloadLabel.TabIndex);
                Assert.Same(download, downloadLabel.AssociatedControl);

                Assert.Equal("下载目录", download.AccessibleName);
                Assert.Equal(@"C:\Music", download.Text);
                Assert.True(download.TabStop);
                Assert.Equal(1, download.TabIndex);

                Assert.Equal("每音源结果数", limitLabel.Text);
                Assert.Equal("每音源结果数", limitLabel.AccessibleName);
                Assert.False(limitLabel.UseMnemonic);
                Assert.False(limitLabel.TabStop);
                Assert.Equal(2, limitLabel.TabIndex);
                Assert.Same(limit, limitLabel.AssociatedControl);

                Assert.Equal("每音源结果数", limit.AccessibleName);
                Assert.Equal(1m, limit.Minimum);
                Assert.Equal(20m, limit.Maximum);
                Assert.Equal(7m, limit.Value);
                Assert.True(limit.TabStop);
                Assert.Equal(3, limit.TabIndex);

                Assert.Equal("设置消息", message.AccessibleName);
                Assert.False(message.TabStop);

                Assert.Equal("保存设置", save.Text);
                Assert.Equal("保存设置", save.AccessibleName);
                Assert.True(save.TabStop);
                Assert.Equal(4, save.TabIndex);

                Assert.Equal("取消", cancel.Text);
                Assert.Equal("取消", cancel.AccessibleName);
                Assert.True(cancel.TabStop);
                Assert.Equal(5, cancel.TabIndex);

                Assert.Same(save, (Control)form.AcceptButton);
                Assert.Same(cancel, form.CancelButton);
            }
        }

        [Fact]
        public void Save_valid_settings_persists_and_closes_with_ok()
        {
            string settingsPath = CreateSettingsPath();
            try
            {
                AppSettings settings = new AppSettings
                {
                    DownloadDirectory = @"C:\Old",
                    LimitPerSource = 5
                };
                AppSettingsStore store = new AppSettingsStore(settingsPath);
                using (SettingsForm form = CreateForm(settings, store))
                {
                    Find<TextBox>(form, "DownloadDirectory").Text = @"C:\Music";
                    Find<NumericUpDown>(form, "LimitPerSource").Value = 13m;

                    Button save = Find<Button>(form, "Save");
                    form.Show();
                    save.PerformClick();

                    Assert.Equal(@"C:\Music", settings.DownloadDirectory);
                    Assert.Equal(13, settings.LimitPerSource);
                    Assert.Equal(@"C:\Music", store.Load().DownloadDirectory);
                    Assert.Equal(13, store.Load().LimitPerSource);
                    Assert.Equal("设置已保存。下载目录将在下次启动引擎时生效。", form.ResultMessage);
                    Assert.Equal(DialogResult.OK, form.DialogResult);
                }
            }
            finally
            {
                DeleteSettingsRoot(settingsPath);
            }
        }

        [Fact]
        public void Save_rejects_whitespace_download_directory()
        {
            string settingsPath = CreateSettingsPath();
            try
            {
                AppSettings settings = new AppSettings
                {
                    DownloadDirectory = @"C:\Old",
                    LimitPerSource = 5
                };
                AppSettingsStore store = new AppSettingsStore(settingsPath);
                using (SettingsForm form = CreateForm(settings, store))
                {
                    Find<TextBox>(form, "DownloadDirectory").Text = "   ";
                    Find<NumericUpDown>(form, "LimitPerSource").Value = 9m;

                    form.Show();
                    Find<Button>(form, "Save").PerformClick();

                    Assert.NotEqual(DialogResult.OK, form.DialogResult);
                    Assert.Equal(@"C:\Old", settings.DownloadDirectory);
                    Assert.Equal(5, settings.LimitPerSource);
                    Assert.Equal("请输入下载目录。", Find<Label>(form, "Message").Text);
                    Assert.False(File.Exists(settingsPath));
                }
            }
            finally
            {
                DeleteSettingsRoot(settingsPath);
            }
        }

        [Fact]
        public void Failed_save_rolls_back_settings_and_cancel_remains_safe()
        {
            string settingsPath = CreateBlockedSettingsPath();
            try
            {
                AppSettings settings = new AppSettings
                {
                    DownloadDirectory = @"C:\Old",
                    LimitPerSource = 5
                };
                AppSettingsStore store = new AppSettingsStore(settingsPath);
                using (SettingsForm form = CreateForm(settings, store))
                {
                    Find<TextBox>(form, "DownloadDirectory").Text = @"C:\New";
                    Find<NumericUpDown>(form, "LimitPerSource").Value = 13m;

                    TextBox download = Find<TextBox>(form, "DownloadDirectory");
                    Button save = Find<Button>(form, "Save");
                    form.Show();
                    save.PerformClick();

                    Assert.Equal(@"C:\Old", settings.DownloadDirectory);
                    Assert.Equal(5, settings.LimitPerSource);
                    Assert.StartsWith("保存设置失败：", form.ResultMessage);
                    Assert.NotEqual(DialogResult.OK, form.DialogResult);
                    Assert.Same(download, form.ActiveControl);

                    Find<Button>(form, "Cancel").PerformClick();

                    Assert.Equal(@"C:\Old", settings.DownloadDirectory);
                    Assert.Equal(5, settings.LimitPerSource);
                    Assert.Equal("已取消设置。", form.ResultMessage);
                    Assert.Equal(DialogResult.Cancel, form.DialogResult);
                }
            }
            finally
            {
                DeleteSettingsRoot(settingsPath);
            }
        }

        [Fact]
        public void Runtime_tab_traversal_follows_actionable_settings_order()
        {
            AppSettings settings = new AppSettings
            {
                DownloadDirectory = @"C:\Music",
                LimitPerSource = 7
            };
            using (SettingsForm form = CreateForm(
                settings,
                new AppSettingsStore(CreateSettingsPath())))
            {
                TextBox download = Find<TextBox>(form, "DownloadDirectory");
                NumericUpDown limit = Find<NumericUpDown>(form, "LimitPerSource");
                Button save = Find<Button>(form, "Save");
                Button cancel = Find<Button>(form, "Cancel");
                form.Show();
                download.Focus();

                Assert.Same(download, form.ActiveControl);
                Assert.True(form.SelectNextControl(download, true, true, true, false));
                Assert.Same(limit, form.ActiveControl);
                Assert.True(form.SelectNextControl(limit, true, true, true, false));
                Assert.Same(save, form.ActiveControl);
                Assert.True(form.SelectNextControl(save, true, true, true, false));
                Assert.Same(cancel, form.ActiveControl);
            }
        }

        [Fact]
        public void Cancel_preserves_settings_and_reports_cancellation()
        {
            string settingsPath = CreateSettingsPath();
            try
            {
                AppSettings settings = new AppSettings
                {
                    DownloadDirectory = @"C:\Old",
                    LimitPerSource = 5
                };
                AppSettingsStore store = new AppSettingsStore(settingsPath);
                using (SettingsForm form = CreateForm(settings, store))
                {
                    Find<TextBox>(form, "DownloadDirectory").Text = @"C:\Music";
                    Find<NumericUpDown>(form, "LimitPerSource").Value = 13m;

                    Button cancel = Find<Button>(form, "Cancel");
                    form.Show();
                    cancel.PerformClick();

                    Assert.Equal(@"C:\Old", settings.DownloadDirectory);
                    Assert.Equal(5, settings.LimitPerSource);
                    Assert.Equal("已取消设置。", form.ResultMessage);
                    Assert.Equal(DialogResult.Cancel, form.DialogResult);
                    Assert.False(File.Exists(settingsPath));
                }
            }
            finally
            {
                DeleteSettingsRoot(settingsPath);
            }
        }

        [Fact]
        public void Settings_dialog_result_updates_search_limit_for_subsequent_searches()
        {
            using (MainForm form = new MainForm(
                new FakeEngineClient(),
                new AppSettings(),
                new AppSettingsStore(CreateSettingsPath())))
            {
                MainPresenter presenter = (MainPresenter)typeof(MainForm)
                    .GetField("_presenter", BindingFlags.NonPublic | BindingFlags.Instance)
                    .GetValue(form);
                AppSettings dialogSettings = new AppSettings { LimitPerSource = 13 };
                typeof(MainForm)
                    .GetField("_settings", BindingFlags.NonPublic | BindingFlags.Instance)
                    .SetValue(form, dialogSettings);
                Assert.Equal(5, presenter.SearchLimitPerSource);

                form.ApplySettingsDialogResult(DialogResult.OK);

                Assert.Equal(13, presenter.SearchLimitPerSource);
                Assert.Equal(
                    "设置已保存。下载目录将在下次启动引擎时生效。",
                    form.StatusTextForTests);
            }
        }

        [Fact]
        public void Main_form_places_accessible_settings_before_exit()
        {
            using (MainForm form = new MainForm(
                new FakeEngineClient(),
                new AppSettings(),
                new AppSettingsStore(CreateSettingsPath())))
            {
                ToolStripMenuItem fileMenu = form.ShortcutMenuForTests
                    .Items
                    .OfType<ToolStripMenuItem>()
                    .First(item => item.Text == "文件(&F)");
                ToolStripMenuItem[] items = fileMenu.DropDownItems
                    .OfType<ToolStripMenuItem>()
                    .ToArray();

                Assert.Equal(2, items.Length);
                Assert.Equal("Settings", items[0].Name);
                Assert.Equal("设置", items[0].Text);
                Assert.Equal("设置", items[0].AccessibleName);
                Assert.Equal(Keys.None, items[0].ShortcutKeys);
                Assert.Equal("Exit", items[1].Name);
                Assert.Equal("退出", items[1].Text);
                Assert.Equal("退出", items[1].AccessibleName);
            }
        }

        private static SettingsForm CreateForm(AppSettings settings, AppSettingsStore store)
        {
            return new SettingsForm(settings, store);
        }

        private static T Find<T>(Control owner, string name) where T : Control
        {
            return owner.Controls.Find(name, true).OfType<T>().Single();
        }

        private static string CreateBlockedSettingsPath()
        {
            string root = Path.Combine(
                Path.GetTempPath(),
                "MusicDLAccessibleTests",
                Guid.NewGuid().ToString("N"));
            string blockedDirectory = Path.Combine(root, "settings.json");
            Directory.CreateDirectory(root);
            File.WriteAllText(blockedDirectory, "blocked");
            return Path.Combine(blockedDirectory, "settings.json");
        }

        private static string CreateSettingsPath()
        {
            return Path.Combine(
                Path.GetTempPath(),
                "MusicDLAccessibleTests",
                Guid.NewGuid().ToString("N"),
                "settings.json");
        }

        private static void DeleteSettingsRoot(string path)
        {
            string root = Path.GetDirectoryName(path);
            if (root != null && Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }
}
