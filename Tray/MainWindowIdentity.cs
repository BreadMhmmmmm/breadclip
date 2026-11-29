using System.Runtime.InteropServices;
namespace InstantReplay.Tray;
// Window discovery does not depend on visible caption text.
internal static class MainWindowIdentity
{
    private const string Property="BreadClip.MainWindow";
    private delegate bool WindowCallback(nint window,nint parameter);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]private static extern bool SetProp(nint window,string name,nint value);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]private static extern nint GetProp(nint window,string name);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]private static extern nint RemoveProp(nint window,string name);
    [DllImport("user32.dll")]private static extern bool EnumWindows(WindowCallback callback,nint parameter);
    internal static void Register(nint window){if(!SetProp(window,Property,1))throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());}
    internal static void Unregister(nint window){if(window!=0)RemoveProp(window,Property);}
    internal static nint Find(){nint found=0;EnumWindows((window,_)=>{if(GetProp(window,Property)==0)return true;found=window;return false;},0);return found;}
}
