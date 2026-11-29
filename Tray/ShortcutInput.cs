using InstantReplay.Poc.Platform;

namespace InstantReplay.Tray;

// Own command keys while mapping, including Tab, Enter and Escape.
internal sealed class ShortcutInput : TextBox
{
    private Keys _pendingModifier;
    internal event Action<ReplayShortcut>? BindingChanged;
    internal ShortcutInput(){ReadOnly=true;}
    protected override bool ProcessCmdKey(ref Message message,Keys keyData)
    {
        CaptureKey(keyData);
        return true;
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        CaptureKey(e.KeyData);e.SuppressKeyPress=e.Handled=true;
    }
    private void CaptureKey(Keys keyData)
    {
        var key=keyData&Keys.KeyCode;
        var binding=new ReplayShortcut((uint)key,0);
        if(binding.KeyModifier!=0){_pendingModifier=key;return;}
        _pendingModifier=Keys.None;
        Publish(keyData);
    }
    protected override void OnKeyUp(KeyEventArgs e)
    {
        if(_pendingModifier==e.KeyCode){_pendingModifier=Keys.None;Publish(e.KeyData);}
        e.SuppressKeyPress=e.Handled=true;
    }
    protected override void OnLostFocus(EventArgs e){_pendingModifier=Keys.None;base.OnLostFocus(e);}
    private void Publish(Keys keyData)
    {
        var binding=new ReplayShortcut((uint)(keyData&Keys.KeyCode),0);
        var modifiers=((keyData&Keys.Alt)!=0?1u:0)|((keyData&Keys.Control)!=0?2u:0)|((keyData&Keys.Shift)!=0?4u:0);
        BindingChanged?.Invoke(binding with {Modifiers=modifiers&~binding.KeyModifier});
    }
}
