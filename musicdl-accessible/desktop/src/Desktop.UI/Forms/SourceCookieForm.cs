using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Forms.Automation;
using Desktop.UI.Security;
using Desktop.UI.Settings;

namespace Desktop.UI.Forms
{
    public sealed class SourceCookieForm : Form
    {
        private readonly AppSettings _settings;
        private readonly AppSettingsStore _settingsStore;
        private readonly ProtectedSettings _protectedSettings;
        private readonly Func<IReadOnlyDictionary<string, string>, Task<bool>> _updateCookies;
        private readonly AccessibleLabel _cookieLabel;
        private readonly TextBox _cookieInput;
        private readonly Label _messageLabel;
        private readonly Button _saveButton;
        private readonly Button _clearButton;
        private readonly Button _closeButton;
        private bool _transferInProgress;

        public string ResultMessage { get; private set; }

        public SourceCookieForm(
            AppSettings settings,
            AppSettingsStore settingsStore,
            ProtectedSettings protectedSettings,
            Func<IReadOnlyDictionary<string, string>, Task<bool>> updateCookies)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            if (settingsStore == null)
            {
                throw new ArgumentNullException(nameof(settingsStore));
            }

            if (protectedSettings == null)
            {
                throw new ArgumentNullException(nameof(protectedSettings));
            }

            if (updateCookies == null)
            {
                throw new ArgumentNullException(nameof(updateCookies));
            }

            _settings = settings;
            _settingsStore = settingsStore;
            _protectedSettings = protectedSettings;
            _updateCookies = updateCookies;

            string existingCookie = string.Empty;
            IReadOnlyDictionary<string, string> existingValues =
                _protectedSettings.Unprotect(settings.EncryptedSourceCookies);
            if (existingValues.ContainsKey("QQMusicClient"))
            {
                existingCookie = existingValues["QQMusicClient"] ?? string.Empty;
            }

            Text = "Cookie 设置";
            AccessibleName = "Cookie 设置";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Font = SystemFonts.MessageBoxFont;
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(520, 310);

            TableLayoutPanel layout = new TableLayoutPanel
            {
                Name = "CookieLayout",
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 5,
                Padding = new Padding(12),
                TabStop = false
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 110));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            _cookieLabel = new AccessibleLabel
            {
                Name = "QQMusicCookieLabel",
                Text = "QQ音乐 Cookie",
                AccessibleName = "QQ音乐 Cookie",
                UseMnemonic = false,
                AutoSize = true,
                TabIndex = 0,
                TabStop = false
            };

            _cookieInput = new TextBox
            {
                Name = "QQMusicCookie",
                AccessibleName = "QQ音乐 Cookie",
                Text = existingCookie,
                Multiline = true,
                UseSystemPasswordChar = true,
                ScrollBars = ScrollBars.Vertical,
                Dock = DockStyle.Fill,
                TabIndex = 1
            };

            Label explanation = new Label
            {
                Name = "CookieExplanation",
                AccessibleName = "Cookie 说明",
                Text = "Cookies 仅保存在本机并用于个人使用；请不要分享给他人。",
                AutoSize = true,
                MaximumSize = new Size(480, 0),
                TabIndex = 2,
                TabStop = false
            };

            _messageLabel = new Label
            {
                Name = "Message",
                AccessibleName = "Cookie 设置消息",
                Text = string.Empty,
                AutoSize = false,
                Height = 42,
                Dock = DockStyle.Fill,
                TabIndex = 6,
                TabStop = false
            };

            _saveButton = new Button
            {
                Name = "Save",
                Text = "保存 Cookie",
                AccessibleName = "保存 Cookie",
                AutoSize = true,
                TabIndex = 3
            };
            _saveButton.Click += async (sender, arguments) => await SaveAsync(false);

            _clearButton = new Button
            {
                Name = "ClearAll",
                Text = "清除全部",
                AccessibleName = "清除全部",
                AutoSize = true,
                TabIndex = 4
            };
            _clearButton.Click += async (sender, arguments) => await SaveAsync(true);

            _closeButton = new Button
            {
                Name = "Close",
                Text = "关闭",
                AccessibleName = "关闭",
                AutoSize = true,
                TabIndex = 5
            };
            _closeButton.Click += (sender, arguments) =>
            {
                DialogResult = DialogResult.Cancel;
                Close();
            };

            FlowLayoutPanel buttons = new FlowLayoutPanel
            {
                Name = "CookieButtonPanel",
                Dock = DockStyle.Fill,
                AutoSize = true,
                WrapContents = false,
                TabStop = false
            };
            buttons.Controls.Add(_saveButton);
            buttons.Controls.Add(_clearButton);
            buttons.Controls.Add(_closeButton);

            layout.Controls.Add(_cookieLabel, 0, 0);
            layout.Controls.Add(_cookieInput, 0, 1);
            layout.Controls.Add(explanation, 0, 2);
            layout.Controls.Add(_messageLabel, 0, 3);
            layout.Controls.Add(buttons, 0, 4);
            Controls.Add(layout);
            _cookieLabel.AssociatedControl = _cookieInput;
            ActiveControl = _cookieInput;
        }

        private async Task SaveAsync(bool clearAll)
        {
            if (_transferInProgress)
            {
                return;
            }

            _transferInProgress = true;
            Control focusTarget = null;
            try
            {
                var cookies = new Dictionary<string, string>(StringComparer.Ordinal);
                if (!clearAll && !string.IsNullOrWhiteSpace(_cookieInput.Text))
                {
                    cookies["QQMusicClient"] = _cookieInput.Text.Trim();
                }

                bool transferred;
                try
                {
                    transferred = await _updateCookies(cookies).ConfigureAwait(true);
                }
                catch (Exception)
                {
                    transferred = false;
                }

                if (!transferred)
                {
                    Report("保存 Cookie 失败，请重试。");
                    focusTarget = _cookieInput;
                    return;
                }

                string originalEncryptedValue = _settings.EncryptedSourceCookies;
                _settings.EncryptedSourceCookies = _protectedSettings.Protect(cookies);
                try
                {
                    _settingsStore.Save(_settings);
                }
                catch (Exception)
                {
                    _settings.EncryptedSourceCookies = originalEncryptedValue;
                    Report("保存 Cookie 失败，请重试。");
                    focusTarget = _cookieInput;
                    return;
                }

                bool cleared = clearAll || cookies.Count == 0;
                if (cleared)
                {
                    _cookieInput.Text = string.Empty;
                    Report("Cookie 已清除。");
                    focusTarget = _clearButton;
                }
                else
                {
                    Report("Cookie 已保存。");
                    focusTarget = _saveButton;
                }
            }
            finally
            {
                _transferInProgress = false;
                if (focusTarget != null)
                {
                    focusTarget.Focus();
                }
            }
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
                _messageLabel.Refresh();
            }
        }
    }
}
