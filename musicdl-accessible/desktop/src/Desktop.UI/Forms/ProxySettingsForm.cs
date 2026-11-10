using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Forms.Automation;
using Desktop.Models;
using Desktop.UI.Security;
using Desktop.UI.Settings;

namespace Desktop.UI.Forms
{
    public sealed class ProxySettingsForm : Form
    {
        private readonly AppSettings _settings;
        private readonly AppSettingsStore _settingsStore;
        private readonly ProtectedSettings _protectedSettings;
        private readonly Func<ProxyConfiguration, Task<bool>> _updateProxy;
        private readonly ComboBox _modeInput;
        private readonly TextBox _hostInput;
        private readonly TextBox _portInput;
        private readonly TextBox _usernameInput;
        private readonly TextBox _passwordInput;
        private readonly Label _messageLabel;
        private readonly Button _saveButton;
        private readonly Button _clearButton;
        private readonly Button _closeButton;
        private bool _transferInProgress;

        public string ResultMessage { get; private set; }

        public ProxySettingsForm(
            AppSettings settings,
            AppSettingsStore settingsStore,
            ProtectedSettings protectedSettings,
            Func<ProxyConfiguration, Task<bool>> updateProxy)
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

            if (updateProxy == null)
            {
                throw new ArgumentNullException(nameof(updateProxy));
            }

            _settings = settings;
            _settingsStore = settingsStore;
            _protectedSettings = protectedSettings;
            _updateProxy = updateProxy;
            ProxyConfiguration existing = _protectedSettings
                .UnprotectProxyConfiguration(settings.EncryptedProxyConfiguration);

            Text = "\u4ee3\u7406\u8bbe\u7f6e";
            AccessibleName = "\u4ee3\u7406\u8bbe\u7f6e";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Font = SystemFonts.MessageBoxFont;
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(560, 330);

            TableLayoutPanel layout = new TableLayoutPanel
            {
                Name = "ProxyLayout",
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 7,
                Padding = new Padding(12),
                TabStop = false
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110F));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            for (int index = 0; index < 6; index++)
            {
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            }
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            _modeInput = new ComboBox
            {
                Name = "ProxyMode",
                AccessibleName = "\u4ee3\u7406\u7c7b\u578b",
                DropDownStyle = ComboBoxStyle.DropDownList,
                TabIndex = 1,
                Width = 130
            };
            _modeInput.Items.Add("\u65e0");
            _modeInput.Items.Add("HTTP");
            _modeInput.Items.Add("SOCKS5");
            _modeInput.SelectedIndex = GetModeIndex(existing.Mode);
            _modeInput.SelectedIndexChanged += (sender, arguments) => UpdateEnabledState();

            _hostInput = new TextBox
            {
                Name = "ProxyHost",
                AccessibleName = "\u4ee3\u7406\u4e3b\u673a",
                Text = existing.Host,
                TabIndex = 2,
                Dock = DockStyle.Fill
            };

            _portInput = new TextBox
            {
                Name = "ProxyPort",
                AccessibleName = "\u4ee3\u7406\u7aef\u53e3",
                Text = existing.Port > 0
                    ? existing.Port.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    : string.Empty,
                TabIndex = 3,
                Width = 100
            };

            _usernameInput = new TextBox
            {
                Name = "ProxyUsername",
                AccessibleName = "\u4ee3\u7406\u7528\u6237\u540d",
                Text = existing.Username,
                TabIndex = 4,
                Dock = DockStyle.Fill
            };

            _passwordInput = new TextBox
            {
                Name = "ProxyPassword",
                AccessibleName = "\u4ee3\u7406\u5bc6\u7801",
                Text = existing.Password,
                UseSystemPasswordChar = true,
                TabIndex = 5,
                Dock = DockStyle.Fill
            };

            Label explanation = new Label
            {
                Name = "ProxyExplanation",
                AccessibleName = "\u4ee3\u7406\u8bbe\u7f6e\u8bf4\u660e",
                Text = "\u4ee3\u7406\u503c\u4f1a\u5728\u672c\u8ba1\u7b97\u673a\u4e0a\u52a0\u5bc6\u4fdd\u5b58\uff0c\u5e76\u5c06\u5728\u91cd\u542f\u5e94\u7528\u540e\u751f\u6548\u3002",
                AutoSize = true,
                MaximumSize = new Size(420, 0),
                TabIndex = 9,
                TabStop = false
            };

            _messageLabel = new Label
            {
                Name = "ProxyMessage",
                AccessibleName = "\u4ee3\u7406\u8bbe\u7f6e\u6d88\u606f",
                Text = string.Empty,
                AutoSize = true,
                MaximumSize = new Size(520, 0),
                TabIndex = 10,
                TabStop = false
            };

            _saveButton = new Button
            {
                Name = "SaveProxy",
                Text = "\u4fdd\u5b58\u4ee3\u7406\u8bbe\u7f6e",
                AccessibleName = "\u4fdd\u5b58\u4ee3\u7406\u8bbe\u7f6e",
                AutoSize = true,
                TabIndex = 6
            };
            _saveButton.Click += async (sender, arguments) => await SaveAsync(false).ConfigureAwait(true);

            _clearButton = new Button
            {
                Name = "ClearProxy",
                Text = "\u6e05\u9664\u4ee3\u7406\u8bbe\u7f6e",
                AccessibleName = "\u6e05\u9664\u4ee3\u7406\u8bbe\u7f6e",
                AutoSize = true,
                TabIndex = 7
            };
            _clearButton.Click += async (sender, arguments) => await SaveAsync(true).ConfigureAwait(true);

            _closeButton = new Button
            {
                Name = "CloseProxy",
                Text = "\u5173\u95ed",
                AccessibleName = "\u5173\u95ed",
                AutoSize = true,
                TabIndex = 8
            };
            _closeButton.Click += (sender, arguments) =>
            {
                DialogResult = DialogResult.Cancel;
                Close();
            };

            FlowLayoutPanel buttons = new FlowLayoutPanel
            {
                Name = "ProxyButtonPanel",
                AutoSize = true,
                WrapContents = false,
                TabStop = false
            };
            buttons.Controls.Add(_saveButton);
            buttons.Controls.Add(_clearButton);
            buttons.Controls.Add(_closeButton);

            AddInputRow(layout, 0, "ProxyModeLabel", "\u4ee3\u7406\u7c7b\u578b", _modeInput);
            AddInputRow(layout, 1, "ProxyHostLabel", "\u4ee3\u7406\u4e3b\u673a", _hostInput);
            AddInputRow(layout, 2, "ProxyPortLabel", "\u4ee3\u7406\u7aef\u53e3", _portInput);
            AddInputRow(layout, 3, "ProxyUsernameLabel", "\u7528\u6237\u540d\uff08\u53ef\u9009\uff09", _usernameInput);
            AddInputRow(layout, 4, "ProxyPasswordLabel", "\u5bc6\u7801\uff08\u53ef\u9009\uff09", _passwordInput);
            layout.Controls.Add(explanation, 1, 5);
            layout.Controls.Add(_messageLabel, 0, 6);
            layout.SetColumnSpan(_messageLabel, 2);
            layout.Controls.Add(buttons, 0, 6);
            layout.SetColumnSpan(buttons, 2);

            Controls.Add(layout);
            UpdateEnabledState();
            ActiveControl = _modeInput;
        }

        private static void AddInputRow(
            TableLayoutPanel layout,
            int row,
            string labelName,
            string text,
            Control input)
        {
            var label = new AccessibleLabel
            {
                Name = labelName,
                Text = text,
                AccessibleName = text,
                UseMnemonic = false,
                AutoSize = true,
                TabIndex = input.TabIndex,
                TabStop = false,
                AssociatedControl = input
            };
            layout.Controls.Add(label, 0, row);
            layout.Controls.Add(input, 1, row);
        }

        private static int GetModeIndex(string mode)
        {
            if (string.Equals(mode, ProxyConfiguration.HttpMode, StringComparison.Ordinal))
            {
                return 1;
            }

            if (string.Equals(mode, ProxyConfiguration.Socks5Mode, StringComparison.Ordinal))
            {
                return 2;
            }

            return 0;
        }

        private static string GetMode(ComboBox modeInput)
        {
            if (modeInput.SelectedIndex == 1)
            {
                return ProxyConfiguration.HttpMode;
            }

            if (modeInput.SelectedIndex == 2)
            {
                return ProxyConfiguration.Socks5Mode;
            }

            return ProxyConfiguration.NoneMode;
        }

        private void UpdateEnabledState()
        {
            bool enabled = _modeInput.SelectedIndex != 0;
            _hostInput.Enabled = enabled;
            _portInput.Enabled = enabled;
            _usernameInput.Enabled = enabled;
            _passwordInput.Enabled = enabled;
        }

        private async Task SaveAsync(bool clear)
        {
            if (_transferInProgress)
            {
                return;
            }

            _transferInProgress = true;
            Control focusTarget = null;
            try
            {
                ProxyConfiguration proxy = clear
                    ? ProxyConfiguration.None()
                    : BuildConfiguration();
                if (proxy == null || !proxy.IsValid)
                {
                    Report("\u8bf7\u8f93\u5165\u6709\u6548\u7684\u4ee3\u7406\u4e3b\u673a\u548c\u7aef\u53e3\uff081\u201365535\uff09\u3002");
                    focusTarget = _hostInput;
                    return;
                }

                bool transferred;
                try
                {
                    transferred = await _updateProxy(proxy).ConfigureAwait(true);
                }
                catch (Exception)
                {
                    transferred = false;
                }

                if (!transferred)
                {
                    Report("\u4fdd\u5b58\u4ee3\u7406\u8bbe\u7f6e\u5931\u8d25\uff0c\u8bf7\u91cd\u8bd5\u3002");
                    focusTarget = _saveButton;
                    return;
                }

                string originalEncryptedValue = _settings.EncryptedProxyConfiguration;
                _settings.EncryptedProxyConfiguration = proxy.Mode == ProxyConfiguration.NoneMode
                    ? string.Empty
                    : _protectedSettings.ProtectProxyConfiguration(proxy);
                try
                {
                    _settingsStore.Save(_settings);
                }
                catch (Exception)
                {
                    _settings.EncryptedProxyConfiguration = originalEncryptedValue;
                    Report("\u4fdd\u5b58\u4ee3\u7406\u8bbe\u7f6e\u5931\u8d25\uff0c\u8bf7\u91cd\u8bd5\u3002");
                    focusTarget = _saveButton;
                    return;
                }

                if (proxy.Mode == ProxyConfiguration.NoneMode)
                {
                    ClearFields();
                }

                Report("\u4ee3\u7406\u8bbe\u7f6e\u5c06\u5728\u91cd\u542f\u5e94\u7528\u540e\u751f\u6548\u3002");
                focusTarget = clear ? _clearButton : _saveButton;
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

        private ProxyConfiguration BuildConfiguration()
        {
            if (GetMode(_modeInput) == ProxyConfiguration.NoneMode)
            {
                return ProxyConfiguration.None();
            }

            if (!ProxyConfiguration.IsPortTextValid(_portInput.Text))
            {
                return null;
            }

            return new ProxyConfiguration
            {
                Mode = GetMode(_modeInput),
                Host = _hostInput.Text,
                Port = int.Parse(
                    _portInput.Text,
                    System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture),
                Username = _usernameInput.Text,
                Password = _passwordInput.Text
            };
        }

        private void ClearFields()
        {
            _modeInput.SelectedIndex = 0;
            _hostInput.Text = string.Empty;
            _portInput.Text = string.Empty;
            _usernameInput.Text = string.Empty;
            _passwordInput.Text = string.Empty;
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
