using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using System.Windows.Forms.Automation;
using Desktop.Models;

namespace Desktop.UI.Forms
{
    public sealed class DiagnosticsForm : Form
    {
        private readonly DiagnosticsInfo _diagnostics;
        private readonly AccessibleLabel _diagnosticsLabel;
        private readonly TextBox _diagnosticsText;
        private readonly Label _copyStatus;
        private readonly Button _copyButton;
        private readonly Button _openLogFolderButton;
        private readonly Button _closeButton;
        private readonly Action<string> _openLogFolder;

        internal DiagnosticsForm(DiagnosticsInfo diagnostics)
            : this(diagnostics, OpenFolderInExplorer)
        {
        }

        internal DiagnosticsForm(DiagnosticsInfo diagnostics, Action<string> openLogFolder)
        {
            if (diagnostics == null)
            {
                throw new ArgumentNullException(nameof(diagnostics));
            }

            _diagnostics = diagnostics;
            _openLogFolder = openLogFolder;
            Text = "引擎诊断";
            AccessibleName = "引擎诊断";
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimizeBox = true;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Font = SystemFonts.MessageBoxFont;
            AutoScaleMode = AutoScaleMode.Dpi;
            MinimumSize = new Size(520, 380);
            ClientSize = new Size(680, 500);

            TableLayoutPanel layout = new TableLayoutPanel
            {
                Name = "DiagnosticsLayout",
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                Padding = new Padding(12),
                TabStop = false
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            _diagnosticsLabel = new AccessibleLabel
            {
                Name = "DiagnosticsLabel",
                Text = "引擎诊断信息",
                AccessibleName = "引擎诊断信息",
                UseMnemonic = false,
                AutoSize = true,
                TabIndex = 0,
                TabStop = false
            };

            _diagnosticsText = new TextBox
            {
                Name = "DiagnosticsText",
                AccessibleName = "引擎诊断信息",
                Text = diagnostics.ToNormalizedText(),
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                WordWrap = false,
                Dock = DockStyle.Fill,
                TabIndex = 1
            };

            _copyStatus = new Label
            {
                Name = "CopyStatus",
                AccessibleName = "复制状态",
                Text = string.Empty,
                AutoSize = true,
                TabIndex = 5,
                TabStop = false
            };

            _copyButton = new Button
            {
                Name = "CopyDiagnostics",
                Text = "复制诊断信息",
                AccessibleName = "复制诊断信息",
                AutoSize = true,
                TabIndex = 2
            };
            _copyButton.Click += OnCopyClicked;

            _closeButton = new Button
            {
                Name = "CloseDiagnostics",
                Text = "关闭",
                AccessibleName = "关闭",
                AutoSize = true,
                TabIndex = 3
            };
            _closeButton.Click += OnCloseClicked;

            _openLogFolderButton = new Button
            {
                Name = "OpenLogFolder",
                Text = "打开日志文件夹",
                AccessibleName = "打开日志文件夹",
                AutoSize = true,
                TabIndex = 4
            };
            _openLogFolderButton.Click += OnOpenLogFolderClicked;

            FlowLayoutPanel buttonPanel = new FlowLayoutPanel
            {
                Name = "DiagnosticsButtonPanel",
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                AutoSize = true,
                TabStop = false
            };
            buttonPanel.Controls.Add(_copyButton);
            buttonPanel.Controls.Add(_closeButton);
            buttonPanel.Controls.Add(_openLogFolderButton);

            layout.Controls.Add(_diagnosticsLabel, 0, 0);
            layout.Controls.Add(_diagnosticsText, 0, 1);
            layout.Controls.Add(_copyStatus, 0, 2);
            layout.Controls.Add(buttonPanel, 0, 3);
            Controls.Add(layout);
            _diagnosticsLabel.AssociatedControl = _diagnosticsText;
            CancelButton = _closeButton;
        }

        internal Action<string> SetClipboardTextForTests { get; set; }

        public string ResultMessage { get; private set; }

        private void OnCopyClicked(object sender, EventArgs arguments)
        {
            CopyDiagnostics();
        }

        private void OnCloseClicked(object sender, EventArgs arguments)
        {
            CloseDiagnostics();
        }

        private void OnOpenLogFolderClicked(object sender, EventArgs arguments)
        {
            OpenLogFolder();
        }

        internal void CopyDiagnostics()
        {
            string text = _diagnostics.ToNormalizedText();
            try
            {
                Action<string> setClipboard = SetClipboardTextForTests;
                if (setClipboard != null)
                {
                    setClipboard(text);
                }
                else
                {
                    Clipboard.SetText(text);
                }

                Report("诊断信息已复制。");
            }
            catch (Exception)
            {
                Report("复制诊断信息失败。请手动选择并复制文本。");
            }
        }

        internal void CloseDiagnostics()
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }

        internal void OpenLogFolder()
        {
            try
            {
                string resolvedDirectory = ResolveLogDirectory(_diagnostics);
                if (resolvedDirectory == null)
                {
                    Report("日志文件夹不可用。请查看诊断信息中的路径。");
                    return;
                }

                _openLogFolder(resolvedDirectory);
                Report("日志文件夹已打开。");
            }
            catch (Exception)
            {
                Report("打开日志文件夹失败。请查看诊断信息中的路径。");
            }
        }

        private static string ResolveLogDirectory(DiagnosticsInfo diagnostics)
        {
            if (diagnostics == null ||
                string.IsNullOrWhiteSpace(diagnostics.LogDirectory) ||
                string.IsNullOrWhiteSpace(diagnostics.LogFilePath))
            {
                return null;
            }

            try
            {
                if (!Path.IsPathRooted(diagnostics.LogDirectory) ||
                    !Path.IsPathRooted(diagnostics.LogFilePath))
                {
                    return null;
                }

                string directory = Path.GetFullPath(diagnostics.LogDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (directory.Length == 2 && directory[1] == ':')
                {
                    directory += Path.DirectorySeparatorChar;
                }
                string filePath = Path.GetFullPath(diagnostics.LogFilePath);
                string root = Path.GetPathRoot(directory);
                if (root == null || root.Length < 3 || root[1] != ':' || root.StartsWith(@"\\", StringComparison.Ordinal))
                {
                    return null;
                }
                if (!string.Equals(Path.GetFileName(filePath), "musicdl-accessible.log", StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(Path.GetDirectoryName(filePath), directory, StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }
                if (!Directory.Exists(directory))
                {
                    return null;
                }
                return directory;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static void OpenFolderInExplorer(string directory)
        {
            using (Process.Start(new ProcessStartInfo
            {
                FileName = directory,
                UseShellExecute = true
            }))
            {
            }
        }

        private void Report(string message)
        {
            ResultMessage = message;
            _copyStatus.Text = message;
            try
            {
                _copyStatus.AccessibilityObject.RaiseAutomationNotification(
                    AutomationNotificationKind.Other,
                    AutomationNotificationProcessing.ImportantMostRecent,
                    message);
            }
            catch (Exception)
            {
                // The visible status label remains the screen-reader fallback.
                _copyStatus.Refresh();
            }
        }
    }
}
