using System;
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
                ProxyConfigured = false
            };
        }

        private static T Find<T>(Control owner, string name) where T : Control
        {
            return owner.Controls.Find(name, true).OfType<T>().Single();
        }
    }
}
