namespace InstantReplay.Tray;

internal sealed partial class RecorderWindow
{
    internal bool TryEditorShortcut(Keys keys)
    {
        if (!_editorPage.Visible || EditorBusy || _fullscreenWindow is not null) return false;
        Control focused = this;
        while (focused.Controls.Cast<Control>().FirstOrDefault(control => control.ContainsFocus) is {} child) focused = child;
        for (Control? field = focused; field is not null && field != this; field = field.Parent)
            if (field is TextBoxBase or UpDownBase or ComboBox { DroppedDown:true } or ComboBox { DropDownStyle:not ComboBoxStyle.DropDownList }) return false;
        return EnsureEditor().HandleEditorShortcut(keys);
    }
    protected override bool ProcessCmdKey(ref Message message, Keys keys)
        => (_homeEditor?.HandleKey(keys) ?? false) || TryEditorShortcut(keys) || base.ProcessCmdKey(ref message, keys);
}
