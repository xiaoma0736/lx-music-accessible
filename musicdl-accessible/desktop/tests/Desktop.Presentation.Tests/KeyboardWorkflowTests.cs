using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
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
                AssertShortcut(menu, "CancelSearch", "取消搜索", Keys.Control | Keys.Shift | Keys.C);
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
        public void Top_level_menus_expose_localized_mnemonics()
        {
            MainForm form = CreateForm();
            try
            {
                ToolStripMenuItem[] menus = form.ShortcutMenuForTests.Items
                    .OfType<ToolStripMenuItem>()
                    .ToArray();
                Assert.Equal(
                    new[] { "文件(&F)", "操作(&O)", "视图(&V)", "工具(&T)", "帮助(&H)" },
                    menus.Select(item => item.Text).ToArray());
                Assert.Equal(new[] { Keys.F, Keys.O, Keys.V, Keys.T, Keys.H }, menus.Select(GetMnemonic).ToArray());
            }
            finally
            {
                form.Dispose();
            }
        }

        [Fact]
        public void Busy_state_disables_action_menu_shortcuts_by_workflow()
        {
            MainForm form = CreateForm();
            form.Show();
            try
            {
                string[] searchNames = { "FocusKeyword", "Search", "Add" };
                string[] queueNames = { "Refresh", "Cancel", "Retry" };

                form.IsBusy = true;
                foreach (ToolStripMenuItem item in ActionItems(form))
                {
                    Assert.False(item.Enabled);
                }
                foreach (string name in new[] { "Connect", "Search", "Add", "Refresh", "Cancel", "Retry", "OpenFolder" })
                {
                    Assert.False(form.Controls.Find(name, true).Single().Enabled);
                }

                form.IsBusy = false;
                AssertActionAvailability(form, searchNames, queueNames);

                SwitchToQueueView(form);
                form.IsBusy = true;
                foreach (ToolStripMenuItem item in ActionItems(form))
                {
                    Assert.False(item.Enabled);
                }

                form.IsBusy = false;
                AssertActionAvailability(form, queueNames, searchNames);
            }
            finally
            {
                form.Dispose();
            }
        }

        [Fact]
        public async System.Threading.Tasks.Task Busy_connection_test_blocks_reentry_and_restores_shortcuts()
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
                var healthGate = new TaskCompletionSource<EngineInfo>();
                var candidate = new FakeEngineClient
                {
                    HealthGate = healthGate,
                    SourcesResult = new[] { new SourceInfo { Id = "qq", Enabled = true } }
                };
                MainForm form = CreateForm(initialClient, store);
                form.EngineClientFactoryForTests = (baseUrl, token) => candidate;
                form.Show();
                form.Controls.Find("BaseUrl", true).Single().Text = "http://127.0.0.1:9999/";
                form.Controls.Find("Token", true).Single().Text = "secret-token";

                System.Threading.Tasks.Task connectionTask = form.ConnectionTestForTestsAsync();
                Assert.False(connectionTask.IsCompleted);
                foreach (ToolStripMenuItem item in ActionItems(form))
                {
                    Assert.False(item.Enabled);
                }

                System.Threading.Tasks.Task blockedTask = form.ConnectionTestForTestsAsync();
                Assert.True(blockedTask.IsCompleted);
                Assert.Equal(1, candidate.HealthCalls);

                healthGate.SetResult(new EngineInfo { EngineVersion = "1.0" });
                await connectionTask;
                Assert.Equal("连接成功", form.StatusTextForTests);
                AssertActionAvailability(
                    form,
                    new[] { "FocusKeyword", "Search", "Add" },
                    new[] { "Refresh", "Cancel", "Retry" });
            }
            finally
            {
                DeleteSettingsRoot(settingsPath);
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
                string[] names = { "BaseUrl", "Token", "Connect", "Keyword", "Sources", "Search", "CancelSearch", "SourceProgress", "SearchResults", "Add", "Queue", "Cancel", "Retry", "Refresh", "OpenFolder", "Status" };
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
                Assert.Equal("发生未分类错误。请重试；如果持续失败，请查看诊断信息。", form.StatusTextForTests);
                Assert.False(File.Exists(settingsPath));
            }
            finally
            {
                DeleteSettingsRoot(settingsPath);
            }
        }

        private static ToolStripMenuItem[] ActionItems(MainForm form)
        {
            return new[]
            {
                FindItem(form.ShortcutMenuForTests, "FocusKeyword"),
                FindItem(form.ShortcutMenuForTests, "Search"),
                FindItem(form.ShortcutMenuForTests, "Add"),
                FindItem(form.ShortcutMenuForTests, "Refresh"),
                FindItem(form.ShortcutMenuForTests, "Cancel"),
                FindItem(form.ShortcutMenuForTests, "Retry")
            };
        }

        private static void AssertActionAvailability(
            MainForm form,
            string[] enabledNames,
            string[] disabledNames)
        {
            foreach (string name in enabledNames)
            {
                Assert.True(FindItem(form.ShortcutMenuForTests, name).Enabled);
            }

            foreach (string name in disabledNames)
            {
                Assert.False(FindItem(form.ShortcutMenuForTests, name).Enabled);
            }
        }

        private static Keys GetMnemonic(ToolStripMenuItem item)
        {
            string text = item.Text;
            int separator = text.IndexOf('&');
            return separator < 0 || separator + 1 >= text.Length
                ? Keys.None
                : (Keys)char.ToUpperInvariant(text[separator + 1]);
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
            string root = Path.GetDirectoryName(path);
            if (root != null && Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }
}
