namespace InstantReplay.Tray;

// WM_PRINT must use the same custom face as screen painting. Native combo/button
// printing otherwise substitutes a classic frame in navigation snapshots.
internal static class NativeControlPainting
{
    internal static bool Handle(ref Message message, Rectangle bounds, Action<Graphics> paint)
    {
        switch (message.Msg)
        {
            case 0x317: // WM_PRINT
            case 0x318: // WM_PRINTCLIENT
                if (message.WParam != 0) { using var graphics = Graphics.FromHdc(message.WParam); graphics.SetClip(bounds, System.Drawing.Drawing2D.CombineMode.Intersect); paint(graphics); }
                message.Result = 0; return true;
            case 0x85: // WM_NCPAINT: custom controls have no native border.
                message.Result = 0; return true;
            default: return false;
        }
    }
}
