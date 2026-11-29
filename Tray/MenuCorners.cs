using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
namespace InstantReplay.Tray;
internal static class MenuCorners
{
    private static readonly ConditionalWeakTable<ToolStripDropDown,object> Styled=new();
    [DllImport("dwmapi.dll")]private static extern int DwmSetWindowAttribute(nint window,int attribute,ref int value,int bytes);
    internal static void Apply(ToolStripDropDown menu)
    {
        if(Styled.TryGetValue(menu,out _))return;
        Styled.Add(menu,new());menu.HandleCreated+=(_,_)=>Update(menu);menu.SizeChanged+=(_,_)=>Update(menu);Update(menu);
    }
    private static void Update(ToolStripDropDown menu)
    {
        if(menu.IsDisposed||!menu.IsHandleCreated||menu.Width<2||menu.Height<2)return;
        var corner=2;DwmSetWindowAttribute(menu.Handle,33,ref corner,4);
        using var path=WindowTheme.Round(new Rectangle(0,0,menu.Width,menu.Height),10*menu.DeviceDpi/96f);
        var previous=menu.Region;menu.Region=new Region(path);previous?.Dispose();
    }
}
