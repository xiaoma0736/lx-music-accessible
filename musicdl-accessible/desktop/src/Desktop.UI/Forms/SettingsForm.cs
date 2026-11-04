using System;
using System.Drawing;
using System.Windows.Forms;
using System.Windows.Forms.Automation;
using Desktop.UI.Settings;

namespace Desktop.UI.Forms
{
    public sealed class SettingsForm : Form
    {
        private readonly AppSettings _settings;
        private readonly AppSettingsStore _settingsStore;
        private readonly AccessibleLabel _downloadDirectoryLabel;
        private readonly TextBox _downloadDirectoryTextBox;
        private readonly AccessibleLabel _limitLabel;
        private readonly NumericUpDown _limitUpDown;
        private readonly Label _messageLabel;
        private readonly Button _saveButton;
        private readonly Button _cancelButton;

        public string ResultMessage { get; private set; }

        public SettingsForm(AppSettings settings, AppSettingsStore settingsStore)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            if (settingsStore == null)
            {
                throw new ArgumentNullException(nameof(settingsStore));
            }

            _settings = settings;
            _settingsStore = settingsStore;

            Text = "设置";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Font = SystemFonts.MessageBoxFont;
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(440, 230);

            TableLayoutPanel layout = new TableLayoutPanel
            {
                Name = "SettingsLayout",
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 6,
                Padding = new Padding(12),
                TabStop = false
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            _downloadDirectoryLabel = new AccessibleLabel
            {
                Name = "DownloadDirectoryLabel",
                Text = "下载目录",
                AccessibleName = "下载目录",
                UseMnemonic = false,
                AutoSize = true,
                TabIndex = 0,
                TabStop = false
            };

            _downloadDirectoryTextBox = new TextBox
            {
                Name = "DownloadDirectory",
                AccessibleName = "下载目录",
                Text = _settings.DownloadDirectory,
                Dock = DockStyle.Fill,
                TabIndex = 1
            };

            _limitLabel = new AccessibleLabel
            {
                Name = "LimitPerSourceLabel",
                Text = "每音源结果数",
                AccessibleName = "每音源结果数",
                UseMnemonic = false,
                AutoSize = true,
                TabIndex = 2,
                TabStop = false
            };

            _limitUpDown = new NumericUpDown
            {
                Name = "LimitPerSource",
                AccessibleName = "每音源结果数",
                Minimum = 1,
                Maximum = 20,
                Increment = 1,
                DecimalPlaces = 0,
                Value = _settings.LimitPerSource,
                Dock = DockStyle.Fill,
                TabIndex = 3
            };

            _messageLabel = new Label
            {
                Name = "Message",
                AccessibleName = "设置消息",
                Text = string.Empty,
                AutoSize = false,
                Height = 42,
                TabIndex = 6,
                TabStop = false,
                Dock = DockStyle.Fill
            };

            _saveButton = new Button
            {
                Name = "Save",
                Text = "保存设置",
                AccessibleName = "保存设置",
                AutoSize = true,
                TabIndex = 4
            };
            _saveButton.Click += OnSaveClicked;

            _cancelButton = new Button
            {
                Name = "Cancel",
                Text = "取消",
                AccessibleName = "取消",
                AutoSize = true,
                TabIndex = 5
            };
            _cancelButton.Click += OnCancelClicked;

            FlowLayoutPanel buttonPanel = new FlowLayoutPanel
            {
                Name = "ButtonPanel",
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                AutoSize = true,
                TabStop = false
            };
            buttonPanel.Controls.Add(_saveButton);
            buttonPanel.Controls.Add(_cancelButton);

            layout.Controls.Add(_downloadDirectoryLabel, 0, 0);
            layout.Controls.Add(_downloadDirectoryTextBox, 0, 1);
            layout.Controls.Add(_limitLabel, 0, 2);
            layout.Controls.Add(_limitUpDown, 0, 3);
            layout.Controls.Add(_messageLabel, 0, 4);
            layout.Controls.Add(buttonPanel, 0, 5);
            Controls.Add(layout);

            _downloadDirectoryLabel.AssociatedControl = _downloadDirectoryTextBox;
            _limitLabel.AssociatedControl = _limitUpDown;

            AcceptButton = _saveButton;
            CancelButton = _cancelButton;
        }

        private void OnSaveClicked(object sender, EventArgs eventArgs)
        {
            string downloadDirectory = _downloadDirectoryTextBox.Text;
            if (string.IsNullOrWhiteSpace(downloadDirectory))
            {
                Report("请输入下载目录。");
                _downloadDirectoryTextBox.Focus();
                return;
            }

            string originalDownloadDirectory = _settings.DownloadDirectory;
            int originalLimitPerSource = _settings.LimitPerSource;
            try
            {
                _settings.DownloadDirectory = downloadDirectory.Trim();
                _settings.LimitPerSource = (int)_limitUpDown.Value;
                _settingsStore.Save(_settings);
                Report("设置已保存。下载目录将在下次启动引擎时生效。");
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception exception)
            {
                _settings.DownloadDirectory = originalDownloadDirectory;
                _settings.LimitPerSource = originalLimitPerSource;
                Report("保存设置失败：" + exception.Message);
                _downloadDirectoryTextBox.Focus();
            }
        }

        private void OnCancelClicked(object sender, EventArgs eventArgs)
        {
            Report("已取消设置。");
            DialogResult = DialogResult.Cancel;
            Close();
        }

        private void Report(string message)
        {
            ResultMessage = message;
            _messageLabel.Text = message;
            try
            {
                _messageLabel.AccessibilityObject.RaiseAutomationNotification(
                    AutomationNotificationKind.Other,
                    AutomationNotificationProcessing.ImportantMostRecent,
                    message);
            }
            catch (Exception)
            {
                // The visible message label remains the fallback when UIA notification is unavailable.
                _messageLabel.Refresh();
            }
        }
    }

    internal sealed class AccessibleLabel : Label
    {
        public Control AssociatedControl { get; set; }
    }
}
