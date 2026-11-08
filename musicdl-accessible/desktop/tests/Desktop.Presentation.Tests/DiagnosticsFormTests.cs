using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Desktop.Models;
using Desktop.UI.Forms;
using Xunit;

namespace Desktop.Presentation.Tests
{
    public sealed class DiagnosticsFormTests
    {
        [Fact]
        public void Diagnostics_form_uses_accessible_read_only_contract()
        {
            using (DiagnosticsForm form = new DiagnosticsForm(CreateDiagnostics()))
            {
                Assert.Equal("引擎诊断", form.Text);
                Assert.Equal("引擎诊断", form.AccessibleName);
                Assert.False(form.ShowInTaskbar);

                AccessibleLabel label = Find<AccessibleLabel>(form, "DiagnosticsLabel");
                TextBox text = Find<TextBox>(form, "DiagnosticsText");
                Label copyStatus = Find<Label>(form, "CopyStatus");
                Button copy = Find<Button>(form, "CopyDiagnostics");
                Button openFolder = Find<Button>(form, "OpenLogFolder");
                Button close = Find<Button>(form, "CloseDiagnostics");

                Assert.Equal("引擎诊断信息", label.Text);
                Assert.Equal("引擎诊断信息", label.AccessibleName);
                Assert.False(label.UseMnemonic);
                Assert.False(label.TabStop);
                Assert.Equal(0, label.TabIndex);
                Assert.Same(text, label.AssociatedControl);

                Assert.True(text.ReadOnly);
                Assert.True(text.Multiline);
                Assert.Equal(ScrollBars.Vertical, text.ScrollBars);
                Assert.Equal("引擎诊断信息", text.AccessibleName);
                Assert.True(text.TabStop);
                Assert.Equal(1, text.TabIndex);
                Assert.Equal(CreateDiagnostics().ToNormalizedText(), text.Text);

                Assert.Equal("复制状态", copyStatus.AccessibleName);
                Assert.False(copyStatus.TabStop);
                Assert.Equal("复制诊断信息", copy.Text);
                Assert.Equal("复制诊断信息", copy.AccessibleName);
                Assert.True(copy.TabStop);
                Assert.Equal(2, copy.TabIndex);

                Assert.Equal("打开日志文件夹", openFolder.Text);
                Assert.Equal("打开日志文件夹", openFolder.AccessibleName);
                Assert.True(openFolder.TabStop);
                Assert.Equal(4, openFolder.TabIndex);

                Assert.Equal("关闭", close.Text);
                Assert.Equal("关闭", close.AccessibleName);
                Assert.True(close.TabStop);
                Assert.Equal(3, close.TabIndex);
                Assert.Same(close, (Control)form.CancelButton);
            }
        }

        [Fact]
        public void Copy_button_uses_normalized_text_and_reports_accessible_status()
        {
            using (DiagnosticsForm form = new DiagnosticsForm(CreateDiagnostics()))
            {
                string copied = null;
                form.SetClipboardTextForTests = value => copied = value;

                form.CopyDiagnostics();

                Assert.Equal(CreateDiagnostics().ToNormalizedText(), copied);
                Assert.Equal("诊断信息已复制。", form.ResultMessage);
                Assert.Equal("诊断信息已复制。", Find<Label>(form, "CopyStatus").Text);
            }
        }

        [Fact]
        public void Open_log_folder_action_launches_only_the_resolved_real_directory()
        {
            string directory = Path.Combine(Path.GetTempPath(), "musicdl-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                DiagnosticsInfo diagnostics = CreateDiagnostics();
                diagnostics.LogDirectory = directory + Path.DirectorySeparatorChar;
                diagnostics.LogFilePath = Path.Combine(directory, "musicdl-accessible.log");
                string opened = null;
                using (DiagnosticsForm form = new DiagnosticsForm(diagnostics, path => opened = path))
                {
                    form.OpenLogFolder();
                    Assert.Equal(Path.GetFullPath(directory), opened);
                    Assert.Equal("日志文件夹已打开。", form.ResultMessage);
                    Assert.NotEqual(Path.Combine(directory, "musicdl-accessible.log"), opened);
                }
            }
            finally
            {
                Directory.Delete(directory, false);
            }
        }

        [Fact]
        public void Open_log_folder_action_rejects_invalid_remote_or_mismatched_paths_without_launching()
        {
            string tempFile = Path.GetTempFileName();
            try
            {
                string directory = Path.GetDirectoryName(tempFile);
                DiagnosticsInfo diagnostics = CreateDiagnostics();
                diagnostics.LogDirectory = "https://engine.invalid/logs";
                diagnostics.LogFilePath = "https://engine.invalid/logs/musicdl-accessible.log";
                string opened = null;
                using (DiagnosticsForm form = new DiagnosticsForm(diagnostics, path => opened = path))
                {
                    form.OpenLogFolder();
                    Assert.Null(opened);
                    Assert.Equal("日志文件夹不可用。请查看诊断信息中的路径。", form.ResultMessage);
                }

                diagnostics.LogDirectory = "\\\\engine.invalid\\logs";
                diagnostics.LogFilePath = "\\\\engine.invalid\\logs\\musicdl-accessible.log";
                using (DiagnosticsForm form = new DiagnosticsForm(diagnostics, path => opened = path))
                {
                    form.OpenLogFolder();
                    Assert.Null(opened);
                }

                diagnostics.LogDirectory = directory + Path.DirectorySeparatorChar;
                diagnostics.LogFilePath = Path.Combine(directory, "unrelated.log");
                using (DiagnosticsForm form = new DiagnosticsForm(diagnostics, path => opened = path))
                {
                    form.OpenLogFolder();
                    Assert.Null(opened);
                }

                diagnostics.LogDirectory = tempFile;
                diagnostics.LogFilePath = tempFile;
                using (DiagnosticsForm form = new DiagnosticsForm(diagnostics, path => opened = path))
                {
                    form.OpenLogFolder();
                    Assert.Null(opened);
                }
            }
            finally
            {
                File.Delete(tempFile);
            }
        }

        [Fact]
        public void Close_button_closes_dialog()
        {
            using (DiagnosticsForm form = new DiagnosticsForm(CreateDiagnostics()))
            {
                form.CloseDiagnostics();

                Assert.Equal(DialogResult.Cancel, form.DialogResult);
            }
        }

        internal static DiagnosticsInfo CreateDiagnostics()
        {
            return new Desktop.Models.DiagnosticsInfo
            {
                EngineVersion = "0.1.0",
                ApiVersion = "v1",
                MusicdlVersion = "2.14.0",
                PythonVersion = "3.13.12",
                PythonExecutable = "C:/Python/python.exe",
                Platform = "Windows",
                EnginePid = 1234,
                EngineUptimeSeconds = 61,
                EngineRoot = "D:/engine",
                DownloadDirectory = "D:/Music",
                DownloadDirectoryWritable = true,
                SearchWorkDirectory = "D:/Search",
                SearchWorkDirectoryWritable = false,
                UpstreamProject = "CharlesPikachu/musicdl",
                UpstreamLockedVersion = "2.14.0",
                SourceCount = 7,
                CookieSourceCount = 2,
                ProxyConfigured = false,
                LogDirectory = @"D:\Logs",
                LogFilePath = @"D:\Logs\musicdl-accessible.log"
            };
        }

        private static T Find<T>(Control owner, string name) where T : Control
        {
            return owner.Controls.Find(name, true).OfType<T>().Single();
        }
    }
}
