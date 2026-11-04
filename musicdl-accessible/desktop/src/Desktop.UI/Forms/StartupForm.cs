using System;
using System.Drawing;
using System.Windows.Forms;
using System.Windows.Forms.Automation;
using Desktop.UI.EngineRuntime;

namespace Desktop.UI.Forms
{
    public sealed class StartupForm : Form
    {
        private readonly EngineProcessHost _host;
        private readonly Label _stageLabel;
        private readonly TextBox _outputTextBox;
        private readonly Button _retryButton;
        private bool _startupSucceeded;

        public StartupForm(EngineProcessHost host)
        {
            if (host == null)
            {
                throw new ArgumentNullException(nameof(host));
            }

            _host = host;

            Text = "MusicDLAccessible";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = SystemFonts.MessageBoxFont;
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(480, 280);

            TableLayoutPanel layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                Padding = new Padding(12)
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            _stageLabel = new Label
            {
                Text = "正在准备引擎...",
                AccessibleName = "启动状态",
                TabIndex = 0,
                AutoSize = true,
                Dock = DockStyle.Fill
            };

            _outputTextBox = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                AccessibleName = "启动详细输出",
                TabIndex = 1,
                Dock = DockStyle.Fill
            };

            _retryButton = new Button
            {
                Text = "重试启动引擎",
                AccessibleName = "重试启动引擎",
                TabIndex = 2,
                Enabled = false,
                AutoSize = true
            };
            _retryButton.Click += OnRetryClicked;

            layout.Controls.Add(_stageLabel, 0, 0);
            layout.Controls.Add(_outputTextBox, 0, 1);
            layout.Controls.Add(_retryButton, 0, 2);
            Controls.Add(layout);

            Load += OnLoad;
            FormClosing += OnFormClosing;
        }

        private void OnLoad(object sender, EventArgs eventArgs)
        {
            StartEngine();
        }

        private void OnRetryClicked(object sender, EventArgs eventArgs)
        {
            StartEngine();
        }

        private void StartEngine()
        {
            _retryButton.Enabled = false;
            SetStage("正在准备引擎...");

            try
            {
                _host.Prepare(AppendOutput);
                SetStage("正在启动本地引擎...");
                _host.StartOwned(AppendOutput);
                SetStage("引擎已就绪。");
                _startupSucceeded = true;
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception exception)
            {
                SetStage("启动失败：" + exception.Message);
                AppendOutput(exception.ToString());
                _retryButton.Enabled = true;
                _retryButton.Focus();
            }
        }

        private void SetStage(string text)
        {
            _stageLabel.Text = text;
            try
            {
                _stageLabel.AccessibilityObject.RaiseAutomationNotification(
                    AutomationNotificationKind.Other,
                    AutomationNotificationProcessing.ImportantMostRecent,
                    text);
            }
            catch (Exception)
            {
                _stageLabel.Refresh();
            }
        }

        private void AppendOutput(string line)
        {
            if (string.IsNullOrEmpty(line))
            {
                return;
            }

            if (IsDisposed || Disposing)
            {
                return;
            }

            if (InvokeRequired)
            {
                try
                {
                    BeginInvoke(new Action<string>(AppendOutput), line);
                }
                catch (ObjectDisposedException)
                {
                }
                catch (InvalidOperationException)
                {
                }

                return;
            }

            _outputTextBox.AppendText(line + Environment.NewLine);
        }

        private void OnFormClosing(object sender, FormClosingEventArgs eventArgs)
        {
            if (!_startupSucceeded)
            {
                _host.StopOwnedProcess();
                Application.Exit();
            }
        }
    }
}
