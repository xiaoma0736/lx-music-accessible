using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Desktop.ApiClient;
using Desktop.Models;
using Desktop.UI.Forms;
using Desktop.UI.Settings;
using Xunit;

namespace Desktop.Presentation.Tests
{
    public sealed class KeyboardWorkflowTests
    {
        [Fact]
        public void Shortcut_map_is_exposed_by_action_menu_items()
        {
            MainForm form = CreateForm();
            try
            {
                MenuStrip menu = form.ShortcutMenuForTests;
                Assert.Equal("主菜单", menu.Name);

                AssertShortcut(menu, "FocusKeyword", "聚焦关键词", Keys.Control | Keys.L);
                AssertShortcut(menu, "Search", "搜索", Keys.Control | Keys.Enter);
                AssertShortcut(menu, "Add", "添加到下载队列", Keys.Control | Keys.D);
                AssertShortcut(menu, "Refresh", "刷新队列", Keys.F5);
                AssertShortcut(menu, "Cancel", "取消任务", Keys.Control | Keys.Delete);
                AssertShortcut(menu, "Retry", "重试任务", Keys.Control | Keys.R);
            }
            finally
            {
                form.Dispose();
            }
        }

        [Fact]
        public void Shortcut_menu_items_trigger_explicit_actions_without_mouse()
        {
            MainForm form = CreateForm();
            form.Show();
            try
            {
                int focusCalls = 0;
                int searchCalls = 0;
                int addCalls = 0;
                int refreshCalls = 0;
                int cancelCalls = 0;
                int retryCalls = 0;
                form.FocusKeywordRequested += (sender, arguments) => focusCalls++;
                form.SearchRequested += (sender, arguments) => searchCalls++;
                form.AddSelectedRequested += (sender, arguments) => addCalls++;
                form.RefreshQueueRequested += (sender, arguments) => refreshCalls++;
                form.CancelRequested += (sender, arguments) => cancelCalls++;
                form.RetryRequested += (sender, arguments) => retryCalls++;

                FindItem(form.ShortcutMenuForTests, "FocusKeyword").PerformClick();
                FindItem(form.ShortcutMenuForTests, "Search").PerformClick();
                FindItem(form.ShortcutMenuForTests, "Add").PerformClick();
                Assert.Equal("Keyword", form.ActiveControl.Name);

                SwitchToQueueView(form);
                FindItem(form.ShortcutMenuForTests, "Refresh").PerformClick();
                FindItem(form.ShortcutMenuForTests, "Cancel").PerformClick();
                FindItem(form.ShortcutMenuForTests, "Retry").PerformClick();

                Assert.Equal(1, focusCalls);
                Assert.Equal(1, searchCalls);
                Assert.Equal(1, addCalls);
                Assert.Equal(1, refreshCalls);
                Assert.Equal(1, cancelCalls);
                Assert.Equal(1, retryCalls);
            }
            finally
            {
                form.Dispose();
            }
        }

        [Fact]
        public void Keyboard_and_container_tab_contract_matches_workflow()
        {
            MainForm form = CreateForm();
            try
            {
                string[] names = { "BaseUrl", "Token", "Connect", "Keyword", "Sources", "Search", "SearchResults", "Add", "Queue", "Cancel", "Retry", "Refresh", "Status" };
                for (int index = 0; index < names.Length; index++)
                {
                    Control control = form.Controls.Find(names[index], true).Single();
                    Assert.Equal(index, control.TabIndex);
                }

                Assert.False(form.ShortcutMenuForTests.TabStop);
                Assert.False(form.Controls.Find("Layout", true).Single().TabStop);
                foreach (Label label in form.Controls.Find("Layout", true).OfType<Label>())
                {
                    Assert.False(label.TabStop);
                }
            }
            finally
            {
                form.Dispose();
            }
        }

        [Fact]
        public async System.Threading.Tasks.Task Connection_test_reads_credentials_calls_health_and_saves_only_on_success()
        {
            string settingsPath = Path.Combine(
                Path.GetTempPath(),
                "MusicDLAccessibleTests",
                Guid.NewGuid().ToString("N"),
                "settings.json");
            try
            {
                var store = new AppSettingsStore(settingsPath);
                var initialClient = new FakeEngineClient
                {
                    HealthResult = new EngineInfo { EngineVersion = "1.0" },
                    SourcesResult = new[] { new SourceInfo { Id = "qq", Enabled = true } }
                };
                var candidate = new FakeEngineClient
                {
                    HealthResult = new EngineInfo { EngineVersion = "2.0" },
                    SourcesResult = new[] { new SourceInfo { Id = "netease", Enabled = true } }
                };
                string requestedBaseUrl = null;
                string requestedToken = null;
                MainForm form = CreateForm(initialClient, store);
                form.EngineClientFactoryForTests = (baseUrl, token) =>
                {
                    requestedBaseUrl = baseUrl;
                    requestedToken = token;
                    return candidate;
                };
                form.Show();
                form.Controls.Find("BaseUrl", true).Single().Text = "http://127.0.0.1:9999/";
                form.Controls.Find("Token", true).Single().Text = "secret-token";

                await form.ConnectionTestForTestsAsync();

                Assert.Equal("http://127.0.0.1:9999/", requestedBaseUrl);
                Assert.Equal("secret-token", requestedToken);
                Assert.Equal(1, candidate.HealthCalls);
                Assert.Equal("连接成功", form.StatusTextForTests);
                Assert.True(File.Exists(settingsPath));
            }
            finally
            {
                DeleteSettingsRoot(settingsPath);
            }
        }

        [Fact]
        public async System.Threading.Tasks.Task Failed_connection_test_shows_engine_error_and_does_not_save_settings()
        {
            string settingsPath = Path.Combine(
                Path.GetTempPath(),
                "MusicDLAccessibleTests",
                Guid.NewGuid().ToString("N"),
                "settings.json");
            try
            {
                var store = new AppSettingsStore(settingsPath);
                var initialClient = new FakeEngineClient
                {
                    HealthResult = new EngineInfo { EngineVersion = "1.0" },
                    SourcesResult = new[] { new SourceInfo { Id = "qq", Enabled = true } }
                };
                var candidate = new FakeEngineClient
                {
                    HealthException = new EngineApiException("无法连接引擎", "unauthorized", 401)
                };
                MainForm form = CreateForm(initialClient, store);
                form.EngineClientFactoryForTests = (baseUrl, token) => candidate;
                form.Show();
                form.Controls.Find("BaseUrl", true).Single().Text = "http://127.0.0.1:9999/";
                form.Controls.Find("Token", true).Single().Text = "secret-token";

                await form.ConnectionTestForTestsAsync();

                Assert.Equal(1, candidate.HealthCalls);
                Assert.Equal(0, candidate.SourcesCalls);
                Assert.Equal("unauthorized: 无法连接引擎", form.StatusTextForTests);
                Assert.False(File.Exists(settingsPath));
            }
            finally
            {
                DeleteSettingsRoot(settingsPath);
            }
        }

        private static void AssertShortcut(MenuStrip menu, string name, string text, Keys shortcut)
        {
            ToolStripMenuItem item = FindItem(menu, name);
            Assert.Equal(text, item.Text);
            Assert.Equal(shortcut, item.ShortcutKeys);
        }

        private static ToolStripMenuItem FindItem(MenuStrip menu, string name)
        {
            return Descendants(menu).Single(item => item.Name == name);
        }

        private static IEnumerable<ToolStripMenuItem> Descendants(ToolStrip owner)
        {
            foreach (ToolStripItem item in owner.Items)
            {
                ToolStripMenuItem menuItem = item as ToolStripMenuItem;
                if (menuItem != null)
                {
                    yield return menuItem;
                    foreach (ToolStripMenuItem descendant in Descendants(menuItem))
                    {
                        yield return descendant;
                    }
                }
            }
        }

        private static IEnumerable<ToolStripMenuItem> Descendants(ToolStripMenuItem owner)
        {
            foreach (ToolStripItem item in owner.DropDownItems)
            {
                ToolStripMenuItem menuItem = item as ToolStripMenuItem;
                if (menuItem != null)
                {
                    yield return menuItem;
                    foreach (ToolStripMenuItem descendant in Descendants(menuItem))
                    {
                        yield return descendant;
                    }
                }
            }
        }

        private static void SwitchToQueueView(MainForm form)
        {
            FindItem(form.ShortcutMenuForTests, "QueueView").PerformClick();
        }

        private static MainForm CreateForm(FakeEngineClient client = null, AppSettingsStore store = null)
        {
            return new MainForm(
                client ?? new FakeEngineClient(),
                new AppSettings(),
                store ?? new AppSettingsStore(Path.Combine(Path.GetTempPath(), "MusicDLAccessibleTests", "unused-settings.json")));
        }

        private static void DeleteSettingsRoot(string path)
        {
            string root = Path.GetDirectoryName(Path.GetDirectoryName(path));
            if (root != null && Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }
}
