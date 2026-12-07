using System.Windows.Forms;

namespace InstantReplay.Tray;

// Started with Windows, the app has no main window until it is first opened.
// This hidden window lets a second launch open it instead of doing nothing.
internal sealed class ActivationWindow : NativeWindow, IDisposable
{
    internal const string Title = "Bread Clip activation";
    private readonly Action _open;
    internal ActivationWindow(Action open) { _open = open; CreateHandle(new CreateParams { Caption = Title }); }
    protected override void WndProc(ref Message message)
    {
        if (message.Msg == RecorderWindow.ShowWindowMessage) { _open(); return; }
        base.WndProc(ref message);
    }
    public void Dispose() => DestroyHandle();
}
