using System;
using System.Linq;
using System.Windows.Forms;
using CueEditor.Core;
using CueEditor.Core.Repairs;

namespace CueEditor;

public partial class MainForm : Form
{
    private void EditSelectedTrack()
    {
        if (!RequireSelectedTrack(out var index))
        {
            return;
        }

        RunAction("编辑曲目", () =>
        {
            var current = RequireWorkspace();
            var originalTrack = CueDocumentEditor.GetTrackEdit(current.Document, index);

            using var dialog = new TrackEditorForm(originalTrack);
            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                SetStatus("编辑已取消。");
                RestoreFocusAfterTrackAction();
                return;
            }

            current.UpdateTrack(index, dialog.EditedTrack);
            RefreshAll(index);
            SetStatus($"已编辑曲目 {current.TrackRows[index].TrackNumber:00}。");
            RestoreFocusAfterTrackAction();
        });
    }

    private void AddTrack()
    {
        if (!CanAddTrack())
        {
            SetStatus("新增曲目需要有效的 FILE 段。请检查诊断，然后在 FILE 下新增或选择曲目。");
            RestoreFocusAfterTrackAction();
            return;
        }

        RunAction("新增曲目", () =>
        {
            var current = RequireWorkspace();
            var newTrack = CreateNewTrackEdit(current);
            using var dialog = new TrackEditorForm(newTrack);

            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                SetStatus("新增已取消。");
                RestoreFocusAfterTrackAction();
                return;
            }

            var targetAudioFilePath = GetSelectedAudioTarget(current);
            current.AddTrack(dialog.EditedTrack, targetAudioFilePath);
            var newIndex = current.TrackRows.Count - 1;
            RefreshAll(newIndex);
            SetStatus($"已新增曲目 {dialog.EditedTrack.TrackNumber:00}。");
            RestoreFocusAfterTrackAction();
        });
    }

    private void DeleteSelectedTrack()
    {
        if (!RequireSelectedTrack(out var index))
        {
            return;
        }

        var trackNumber = workspace!.TrackRows[index].TrackNumber;
        var confirmation = MessageBox.Show(
            this,
            $"是否删除曲目 {trackNumber:00}？在保存文档前，可以通过不保存来撤销此操作。",
            "确认删除",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2);

        if (confirmation != DialogResult.Yes)
        {
            SetStatus("删除已取消。");
            RestoreFocusAfterTrackAction();
            return;
        }

        RunAction("删除", () =>
        {
            var current = RequireWorkspace();
            current.DeleteTrack(index);
            RefreshAll(Math.Min(index, current.TrackRows.Count - 1));
            SetStatus($"已删除曲目 {trackNumber:00}。");
            RestoreFocusAfterTrackAction();
        });
    }

    private void MoveSelectedTrack(int offset)
    {
        if (!RequireSelectedTrack(out var index))
        {
            return;
        }

        if (!CanMoveSelectedTrack(offset))
        {
            SetStatus(
                offset < 0
                    ? $"曲目 {workspace!.TrackRows[index].TrackNumber:00} 无法上移。"
                    : $"曲目 {workspace!.TrackRows[index].TrackNumber:00} 无法下移。",
                isError: true);
            RestoreFocusAfterTrackAction();
            return;
        }

        var trackNumber = workspace!.TrackRows[index].TrackNumber;
        RunAction(offset < 0 ? "上移" : "下移", () =>
        {
            var current = RequireWorkspace();
            current.MoveTrack(index, offset);
            RefreshAll(index + offset);
            SetStatus($"已将曲目 {trackNumber:00} {GetNameForOffset(offset)}。");
            RestoreFocusAfterTrackAction(offset < 0 ? moveTrackUpButton : moveTrackDownButton);
        });

        static string GetNameForOffset(int moveOffset) => moveOffset < 0 ? "上移" : "下移";
    }

    private void RepairDocument()
    {
        RunAction("一键修复", () =>
        {
            var current = RequireWorkspace();
            var analysis = CueRepairService.Analyze(current.Document);
            if (analysis.Proposals.Count == 0)
            {
                current.Refresh();
                RefreshAll(selectedTrackIndex);
                SetStatus(
                    "没有可自动修复的曲目编号或 TRACK 行格式问题。"
                    + (analysis.UnrepairableIssues.Count > 0
                        ? $"仍有 {analysis.UnrepairableIssues.Count} 个问题需要手动处理。"
                        : string.Empty),
                    appendEmptyDiagnostics: false);
                RestoreFocusAfterDialog(repairButton);
                return;
            }

            using var dialog = new CueRepairPreviewDialog(
                analysis.Proposals,
                analysis.UnrepairableIssues);
            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                SetStatus("一键修复已取消。文档保持不变。");
                RestoreFocusAfterDialog(repairButton);
                return;
            }

            CueRepairService.Apply(current.Document, dialog.Proposals);
            current.Refresh();
            RefreshAll(selectedTrackIndex);
            var errors = current.Issues.Count(issue => issue.Severity == CueIssueSeverity.Error);
            var warnings = current.Issues.Count(issue => issue.Severity == CueIssueSeverity.Warning);
            SetStatus(
                $"已应用 {dialog.Proposals.Count} 项修复：{errors} 个错误，{warnings} 个警告。"
                + "请检查曲目和诊断，确认后手动保存。",
                appendEmptyDiagnostics: false);
            RestoreFocusAfterDialog(repairButton);
        });
    }
    private void ValidateDocument()
    {
        RunAction("验证", () =>
        {
            var current = RequireWorkspace();
            current.Refresh();
            RefreshAll(selectedTrackIndex);
            var errors = current.Issues.Count(issue => issue.Severity == CueIssueSeverity.Error);
            var warnings = current.Issues.Count(issue => issue.Severity == CueIssueSeverity.Warning);
            SetStatus($"验证完成：{errors} 个错误，{warnings} 个警告。", appendEmptyDiagnostics: false);
        });
    }

    protected override bool ProcessCmdKey(ref Message message, Keys keyData)
    {
        if ((keyData & Keys.Modifiers) == 0
            && IsTrackListKeyboardScope()
            && (keyData == Keys.Insert || keyData == Keys.Delete))
        {
            if (keyData == Keys.Insert)
            {
                AddTrack();
            }
            else
            {
                DeleteSelectedTrack();
            }

            return true;
        }

        return base.ProcessCmdKey(ref message, keyData);
    }

    private bool IsTrackListKeyboardScope()
    {
        return trackList.ContainsFocus
            || ReferenceEquals(ActiveControl, trackList)
            || trackList.Contains(ActiveControl);
    }

    private void ShowKeyboardHelp()
    {
        MessageBox.Show(
            this,
            "快捷键：菜单命令" + Environment.NewLine +
            "Ctrl+O：文件 > 打开" + Environment.NewLine +
            "Ctrl+S：文件 > 保存" + Environment.NewLine +
            "Ctrl+Shift+S：文件 > 另存为" + Environment.NewLine +
            "Ctrl+I：文件 > 导入歌曲说明" + Environment.NewLine +
            "Ctrl+Shift+O：文件 > 批量导入文件夹" + Environment.NewLine +
            "Insert/Delete：曲目列表获得焦点时的曲目命令" + Environment.NewLine +
            "Alt+Up：曲目 > 上移" + Environment.NewLine +
            "Alt+Down：曲目 > 下移" + Environment.NewLine +
            "F1：帮助 > 键盘帮助" + Environment.NewLine +
            "Alt+F：文件菜单" + Environment.NewLine +
            "Alt+T：曲目菜单" + Environment.NewLine +
            "Alt+D：诊断菜单" + Environment.NewLine +
            "Alt+H：帮助菜单" + Environment.NewLine +
            "Alt 或 F10：激活菜单栏" + Environment.NewLine +
            "方向键：在菜单和命令之间移动" + Environment.NewLine +
            "Tab：在控件之间移动",
            "键盘帮助",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }

    private bool RequireSelectedTrack(out int index)
    {
        index = selectedTrackIndex;
        if (workspace == null || index < 0 || index >= workspace.TrackRows.Count)
        {
            SetStatus("请先选择曲目。", isError: true);
            return false;
        }

        return true;
    }

    private CueTrackEdit CreateNewTrackEdit(CueWorkspace current)
    {
        var trackNumber = current.TrackRows.Count == 0
            ? 1
            : Math.Min(99, current.TrackRows.Max(row => row.TrackNumber) + 1);

        return new CueTrackEdit
        {
            TrackNumber = trackNumber,
            TrackType = "AUDIO",
            Index01 = "00:00:00"
        };
    }

    private string? GetSelectedAudioTarget(CueWorkspace current)
    {
        if (!RequireSelectedTrackCore(out var index))
        {
            return null;
        }

        var tracks = CueDocumentEditor.GetTracks(current.Document);
        var track = tracks[index];
        var owner = CueDocumentEditor.GetFiles(current.Document)
            .FirstOrDefault(file => file.Tracks.Contains(track));

        return owner?.FilePath;
    }

    private bool CanMoveSelectedTrack(int offset)
    {
        if (workspace == null || (offset != -1 && offset != 1))
        {
            return false;
        }

        var index = selectedTrackIndex;
        var tracks = CueDocumentEditor.GetTracks(workspace.Document);
        if (index < 0 || index >= tracks.Count)
        {
            return false;
        }

        var track = tracks[index];
        var owner = workspace.Document.Files.FirstOrDefault(file => file.Tracks.Contains(track));
        if (owner == null)
        {
            return false;
        }

        var localIndex = owner.Tracks.IndexOf(track);
        var targetIndex = localIndex + offset;

        return targetIndex >= 0 && targetIndex < owner.Tracks.Count;
    }

    private bool RequireSelectedTrackCore(out int index)
    {
        index = selectedTrackIndex;
        return workspace != null && index >= 0 && index < workspace.TrackRows.Count;
    }

    private void RestoreFocusAfterTrackAction(Control? preferredActionControl = null)
    {
        if (IsDisposed || Disposing)
        {
            return;
        }

        if (preferredActionControl != null
            && preferredActionControl.Enabled
            && preferredActionControl.CanFocus)
        {
            preferredActionControl.Focus();
            return;
        }

        if (trackList.CanFocus)
        {
            trackList.Focus();
            return;
        }

        RestoreFocusAfterDialog();
    }

    private void ApplyAlbumInfo()
    {
        RunAction("应用专辑信息", () =>
        {
            var current = RequireWorkspace();
            current.SetAlbumInfo(albumTitleText.Text, albumPerformerText.Text);
            RefreshAll(selectedTrackIndex);
            SetStatus("已应用专辑信息。");
            RestoreFocusAfterTrackAction(applyAlbumInfoButton);
        });
    }
}
