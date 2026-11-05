using System;
using System.Drawing;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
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
        private readonly int _uiThreadId = Thread.CurrentThread.ManagedThreadId;
        private readonly object _stateLock = new object();
        private readonly StringBuilder _output = new StringBuilder();
        private int _startupInProgress;
        private bool _startupSucceeded;
        private int _closeRequested;
        private bool _retryEnabled;
        private string _stage = "正在准备引擎...";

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

        internal bool IsStartingForTests
        {
            get { return Volatile.Read(ref _startupInProgress) != 0; }
        }

        internal bool RetryEnabledForTests
        {
            get
            {
                lock (_stateLock)
                {
                    return _retryEnabled;
                }
            }
        }

        internal string StageTextForTests
        {
            get
            {
                lock (_stateLock)
                {
                    return _stage;
                }
            }
        }

        internal string OutputTextForTests
        {
            get
            {
                lock (_stateLock)
                {
                    return _output.ToString();
                }
            }
        }

        internal bool SuccessForTests
        {
            get { return Volatile.Read(ref _startupSucceeded); }
        }

        internal Task StartEngineForTestsAsync()
        {
            return StartEngineAsync();
        }

        internal void MarkClosedForTests()
        {
            Volatile.Write(ref _closeRequested, 1);
        }

        internal bool CloseRequestedForTests
        {
            get { return Volatile.Read(ref _closeRequested) != 0; }
        }

        private void OnLoad(object sender, EventArgs eventArgs)
        {
            StartEngineAsync();
        }

        private void OnRetryClicked(object sender, EventArgs eventArgs)
        {
            StartEngineAsync();
        }

        private Task StartEngineAsync()
        {
            if (Interlocked.CompareExchange(ref _startupInProgress, 1, 0) != 0)
            {
                return Task.CompletedTask;
            }

            SetRetryEnabled(false);
            SetStage("正在准备引擎...");
            RunOnUiThread(delegate { ActiveControl = _outputTextBox; });

            return RunStartupAsync();
        }

        private async Task RunStartupAsync()
        {
            try
            {
                await Task.Run(delegate
                {
                    _host.Prepare(AppendOutput);
                    if (Volatile.Read(ref _closeRequested) != 0)
                    {
                        throw new OperationCanceledException();
                    }

                    SetStage("正在启动本地引擎...");
                    _host.StartOwned(AppendOutput);
                    if (Volatile.Read(ref _closeRequested) != 0)
                    {
                        throw new OperationCanceledException();
                    }
                }).ConfigureAwait(true);

                Volatile.Write(ref _startupSucceeded, true);
                SetStage("引擎已就绪。");
                if (IsOnUiThread())
                {
                    DialogResult = DialogResult.OK;
                    Close();
                }
            }
            catch (Exception exception)
            {
                if (Volatile.Read(ref _closeRequested) == 0)
                {
                    SetStage("启动失败：" + exception.Message);
                    AppendOutput(exception.ToString());
                    SetRetryEnabled(true);
                    RunOnUiThread(delegate { _retryButton.Focus(); });
                }
                else
                {
                    _host.StopOwnedProcess();
                }
            }
            finally
            {
                Volatile.Write(ref _startupInProgress, 0);
            }
        }

        private bool IsOnUiThread()
        {
            return Thread.CurrentThread.ManagedThreadId == _uiThreadId
                || (IsHandleCreated && !InvokeRequired);
        }

        private void SetRetryEnabled(bool enabled)
        {
            lock (_stateLock)
            {
                _retryEnabled = enabled;
            }

            RunOnUiThread(delegate { _retryButton.Enabled = enabled; });
        }

        private void SetStage(string text)
        {
            lock (_stateLock)
            {
                _stage = text;
            }

            RunOnUiThread(delegate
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
            });
        }

        private void RunOnUiThread(Action action)
        {
            if (IsDisposed || Disposing)
            {
                return;
            }

            if (IsHandleCreated && InvokeRequired)
            {
                try
                {
                    BeginInvoke(action);
                }
                catch (ObjectDisposedException)
                {
                }
                catch (InvalidOperationException)
                {
                }

                return;
            }

            if (Thread.CurrentThread.ManagedThreadId != _uiThreadId)
            {
                return;
            }

            action();
        }

        private void AppendOutput(string line)
        {
            if (string.IsNullOrEmpty(line))
            {
                return;
            }

            lock (_stateLock)
            {
                _output.AppendLine(line);
            }

            RunOnUiThread(delegate
            {
                _outputTextBox.AppendText(line + Environment.NewLine);
            });
        }

        private void OnFormClosing(object sender, FormClosingEventArgs eventArgs)
        {
            if (_startupSucceeded)
            {
                return;
            }

            Volatile.Write(ref _closeRequested, 1);
            _host.StopOwnedProcess();
            Application.Exit();
        }
    }
}
