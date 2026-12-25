using Avalonia.Controls;
using Vn.App.Strings;
using Vn.App.Views;

namespace Vn.App;

public partial class MainWindow
{
    internal DialogueNodeEditor DialogueEditorProbe => DialogueEditor;

    private void RefreshPlayButton()
    {
        if (StudioSave != null) return;
        PlayButton.IsEnabled = false;
        ToolTip.SetTip(PlayButton, Ui.Main_PlayOutsideTip);
        ToolTip.SetShowOnDisabled(PlayButton, true);
    }

    internal void Play()
    {
        if (StudioSave != null) StudioSave(true);
        else _session.SetStatus(Ui.Main_PlayOutsideTip);
    }
}
