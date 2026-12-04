using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using LXMusicAccessible.Models;
using LXMusicAccessible.Services;
using Microsoft.Extensions.Logging;

namespace LXMusicAccessible.App;

/// <summary>Stores a native list item while making the whole row one screen-reader unit.</summary>
public sealed class ObjectBox<T>(string name, T value)
{
    public string Name { get; } = name;
    public T Value { get; } = value;
    public override string ToString() => Name;
}

internal static class WinFormsUi
{
    public static void Name(Control control, string name, int tabIndex, bool tabStop = true)
    {
        control.Name = name;
        control.AccessibleName = name;
        control.TabStop = tabStop;
        control.TabIndex = tabIndex;
    }

    public static Label Caption(string text, int tabIndex) => new()
    {
        Text = text,
        AutoSize = true,
        TabStop = false,
        TabIndex = tabIndex
    };

    public static ListBox ListBox(string name, int tabIndex) => ListBox(name, name, tabIndex);

    public static ListBox ListBox(string name, string accessibleName, int tabIndex) => new()
    {
        Name = name,
        AccessibleName = accessibleName,
        TabStop = true,
        TabIndex = tabIndex,
        IntegralHeight = false,
        HorizontalScrollbar = true
    };

    public static ComboBox Combo(string name, int tabIndex, params string[] values)
    {
        var combo = new ComboBox
        {
            Name = name,
            AccessibleName = name,
            DropDownStyle = ComboBoxStyle.DropDownList,
            TabStop = true,
            TabIndex = tabIndex,
            Width = 150
        };
        combo.Items.AddRange(values);
        if (values.Length > 0) combo.SelectedIndex = 0;
        return combo;
    }

    public static T? Selected<T>(ListBox list)
    {
        try
        {
            return list.SelectedItem is ObjectBox<T> box ? box.Value : default;
        }
        catch (IndexOutOfRangeException)
        {
            // 刷新列表时原生选中项可能短暂越界；视为未选择，避免切换分类/电台时弹异常框。
            return default;
        }
    }

    /// <summary>Moves a multi-simple list to exactly one item; SelectedIndex would otherwise add to the set.</summary>
    public static void SelectOnly(ListBox list, int index)
    {
        if (index < 0 || index >= list.Items.Count)
        {
            list.ClearSelected();
            return;
        }
        list.ClearSelected();
        list.SetSelected(index, true);
    }

    public static IReadOnlyList<MusicInfo> Songs(ListBox list)
    {
        var selected = list.SelectedItems.Cast<object>().OfType<ObjectBox<MusicInfo>>().Select(item => item.Value).ToArray();
        return selected.Length > 0 ? selected : Selected<MusicInfo>(list) is { } song ? new[] { song } : Array.Empty<MusicInfo>();
    }

    public static void FillSongs(ListBox list, IEnumerable<MusicInfo> songs)
    {
        var selected = Selected<MusicInfo>(list)?.Id;
        var selectedIndex = list.SelectedIndex;
        list.BeginUpdate();
        list.Items.Clear();
        foreach (var song in songs) list.Items.Add(new ObjectBox<MusicInfo>(song.AccessibleName, song));
        list.EndUpdate();
        if (list.Items.Count > 0)
        {
            var identityMatches = Enumerable.Range(0, list.Items.Count)
                .Where(i => list.Items[i] is ObjectBox<MusicInfo> box && box.Value.Id == selected).ToArray();
            var index = identityMatches.Length > 0 ? identityMatches[0] : Math.Max(0, Math.Min(selectedIndex, list.Items.Count - 1));
            if (list.SelectionMode == SelectionMode.MultiSimple) SelectOnly(list, index);
            else list.SelectedIndex = index;
        }
    }

    public static void Error(Control owner, Exception exception, string operation) => MessageBox.Show(
        owner.FindForm() ?? owner,
        operation + "失败：" + exception.Message,
        "落雪音乐无障碍版",
        MessageBoxButtons.OK,
        MessageBoxIcon.Error);

    public static bool Confirm(Control owner, string message, string title = "确认操作") => MessageBox.Show(
        owner.FindForm() ?? owner,
        message,
        title,
        MessageBoxButtons.YesNo,
        MessageBoxIcon.Question,
        MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    public static string? AskText(Control owner, string title, string label, string? value = null)
    {
        using var form = new TextInputForm(title, new[] { (label, value ?? string.Empty) });
        return form.ShowDialog(owner.FindForm() ?? owner) == DialogResult.OK ? form.Values[0] : null;
    }
}

/// <summary>Native TTS announcements with a visual live-region mirror.</summary>
public sealed class WinFormsAccessibleAnnouncer : IAccessibleAnnouncer, IDisposable
{
    private readonly ITtsService? _speech;
    private readonly ILogger<WinFormsAccessibleAnnouncer> _logger;
    private Control? _liveRegion;
    private readonly System.Windows.Forms.Timer _progressTimer = new() { Interval = 350 };
    private readonly Dictionary<string, AccessibleAnnouncement> _pendingProgress = new(StringComparer.Ordinal);
    // A terminal duplicate can arrive through two paths (workflow + window). Suppress only the
    // same outcome within a short window; a fixed ActivityId must remain usable for the next
    // command and the dictionary is bounded so a long session cannot grow it forever.
    private readonly Dictionary<string, TerminalAnnouncement> _terminal = new(StringComparer.Ordinal);
    private const long TerminalDedupeWindowMs = 1500;
    private const int MaxTerminalEntries = 512;

    public WinFormsAccessibleAnnouncer(
        IEnumerable<ITtsService> speech,
        ILogger<WinFormsAccessibleAnnouncer> logger)
    {
        _speech = speech.FirstOrDefault();
        _logger = logger;
        _progressTimer.Tick += (_, _) =>
        {
            _progressTimer.Stop();
            var pending = _pendingProgress.Values.ToArray();
            _pendingProgress.Clear();
            foreach (var announcement in pending) Deliver(announcement);
        };
    }

    public bool SpeechEnabled { get; set; } = true;

    /// <summary>语音朗读范围；空值按默认范围处理，不影响主开关。</summary>
    public AccessibilitySettings? SpeechScope { get; set; }

    public void Attach(Control liveRegion) => _liveRegion = liveRegion;

    public void Announce(AccessibleAnnouncement announcement)
    {
        if (string.IsNullOrWhiteSpace(announcement.Text) || _liveRegion is null || _liveRegion.IsDisposed) return;
        if (_liveRegion.InvokeRequired)
        {
            try { _liveRegion.BeginInvoke(() => Announce(announcement)); }
            catch (Exception exception) when (exception is InvalidOperationException or ObjectDisposedException)
            {
                // The window handle went away while this background announcement was in flight.
            }
            return;
        }
        if (announcement.Kind == AnnouncementKind.Progress)
        {
            _pendingProgress[announcement.ActivityId ?? announcement.Text] = announcement;
            _progressTimer.Stop();
            _progressTimer.Start();
            return;
        }
        if (!string.IsNullOrEmpty(announcement.ActivityId))
        {
            if (announcement.Kind is AnnouncementKind.Success or AnnouncementKind.Error)
            {
                _pendingProgress.Remove(announcement.ActivityId);
                var now = NowMilliseconds();
                if (_terminal.TryGetValue(announcement.ActivityId, out var previous)
                    && previous.Kind == announcement.Kind
                    && string.Equals(previous.Text, announcement.Text, StringComparison.Ordinal)
                    && now - previous.Tick < TerminalDedupeWindowMs)
                {
                    return;
                }

                _terminal[announcement.ActivityId] = new TerminalAnnouncement(
                    announcement.Kind,
                    announcement.Text,
                    now);
                PruneTerminalEntries();
            }
            else
            {
                // A new attempt or an intervening status makes the next terminal outcome new again.
                _terminal.Remove(announcement.ActivityId);
            }
        }
        Deliver(announcement);
    }

    private void Deliver(AccessibleAnnouncement announcement)
    {
        var target = _liveRegion!;
        target.Text = announcement.Text;
        target.AccessibleName = announcement.Text;
        if (ShouldSpeak(announcement)) _ = SpeakAsync(announcement);
    }

    private bool ShouldSpeak(AccessibleAnnouncement announcement) =>
        _speech?.IsAvailable == true
        && (SpeechEnabled || announcement.Speech == AnnouncementSpeech.Always)
        && AccessibleSpeechPolicy.ShouldSpeak(announcement, SpeechScope ?? new AccessibilitySettings());

    private static long NowMilliseconds() =>
        DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;

    private void PruneTerminalEntries()
    {
        if (_terminal.Count <= MaxTerminalEntries) return;
        foreach (var pair in _terminal
                     .OrderBy(pair => pair.Value.Tick)
                     .Take(_terminal.Count - MaxTerminalEntries)
                     .ToArray())
        {
            _terminal.Remove(pair.Key);
        }
    }

    private readonly record struct TerminalAnnouncement(
        AnnouncementKind Kind,
        string Text,
        long Tick);

    private async Task SpeakAsync(AccessibleAnnouncement announcement)
    {
        try
        {
            if (announcement.Speech == AnnouncementSpeech.Queued) await _speech!.SpeakQueuedAsync(announcement.Text);
            else await _speech!.SpeakAsync(announcement.Text);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Optional TTS announcement failed");
        }
    }

    public void Dispose()
    {
        _progressTimer.Dispose();
        GC.SuppressFinalize(this);
    }
}

/// <summary>Generic input dialog using native labels and TextBox controls.</summary>
public sealed class TextInputForm : Form
{
    public IReadOnlyList<string> Values { get; }

    public TextInputForm(string title, IReadOnlyList<(string Label, string Value)> inputs)
    {
        Text = title;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new System.Drawing.Size(460, 80 + inputs.Count * 64);
        var values = new List<string>(new string[inputs.Count]);
        Values = values;
        for (var index = 0; index < inputs.Count; index++)
        {
            var caption = Caption(inputs[index].Label, index * 2 + 1);
            caption.SetBounds(12, 10 + index * 64, 0, 0);
            var box = new TextBox { Text = inputs[index].Value };
            WinFormsUi.Name(box, inputs[index].Label.TrimEnd('：', ':'), index * 2 + 2);
            box.SetBounds(12, 30 + index * 64, 430, 23);
            Controls.Add(caption);
            Controls.Add(box);
            values[index] = box.Text;
            var captured = index;
            box.TextChanged += (_, _) => values[captured] = box.Text;
            if (index == 0) box.SelectAll();
        }
        var ok = new Button { Text = "确定", DialogResult = DialogResult.OK };
        WinFormsUi.Name(ok, "确定", inputs.Count * 2 + 1);
        ok.SetBounds(280, ClientSize.Height - 36, 75, 28);
        var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel };
        WinFormsUi.Name(cancel, "取消", inputs.Count * 2 + 2);
        cancel.SetBounds(365, ClientSize.Height - 36, 75, 28);
        Controls.Add(ok);
        Controls.Add(cancel);
        CancelButton = cancel;
        AcceptButton = ok;
    }

    private static Label Caption(string text, int tabIndex) => new()
    {
        Text = text,
        AutoSize = true,
        TabStop = false,
        TabIndex = tabIndex
    };
}
