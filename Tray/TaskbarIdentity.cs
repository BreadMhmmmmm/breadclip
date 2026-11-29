using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace InstantReplay.Tray;

// Shell icon metadata is independent of the intentionally empty native caption.
internal static class TaskbarIdentity
{
    internal const string AppId="BreadMhmmmmm.BreadClip";
    private static readonly ConditionalWeakTable<Form,PropertyWindow> Windows=new();
    private static readonly Guid PropertyFormat=new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");

    [StructLayout(LayoutKind.Sequential,Pack=4)]
    internal struct PropertyKey { internal Guid Format;internal uint Id; }
    [StructLayout(LayoutKind.Explicit,Size=24)]
    internal struct PropertyValue : IDisposable
    {
        [FieldOffset(0)] internal ushort Type;
        [FieldOffset(8)] internal nint Text;
        internal static PropertyValue String(string text)=>new(){Type=31,Text=Marshal.StringToCoTaskMemUni(text)};
        public void Dispose()=>PropVariantClear(ref this);
    }
    [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index,out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key,out PropertyValue value);
        [PreserveSig] int SetValue(ref PropertyKey key,ref PropertyValue value);
        [PreserveSig] int Commit();
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)] private static extern int SetCurrentProcessExplicitAppUserModelID(string id);
    [DllImport("shell32.dll")] private static extern int SHGetPropertyStoreForWindow(nint window,ref Guid iid,out IPropertyStore store);
    [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PropertyValue value);

    internal static void InitializeProcess()
    {
        var result=SetCurrentProcessExplicitAppUserModelID(AppId);
        if(result<0)Trace.TraceWarning($"Bread Clip taskbar process identity failed: 0x{result:X8}");
    }
    internal static IPropertyStore OpenStore(nint window)
    {
        var iid=typeof(IPropertyStore).GUID;
        Marshal.ThrowExceptionForHR(SHGetPropertyStoreForWindow(window,ref iid,out var store));
        return store;
    }
    internal static void Apply(Form form)=>Windows.GetValue(form,_=>new PropertyWindow()).Apply(form.Handle);

    private static void Write(nint window,bool clear)
    {
        var store=OpenStore(window);
        try
        {
            var executable=WindowsStartup.Executable;
            // Set the relaunch details first. Setting the ID notifies Explorer.
            foreach(var property in new (uint Id,string Text)[]
            {
                (2,$"\"{executable}\""),(4,"Bread Clip"),(3,executable+",0"),(5,AppId)
            })
            {
                var key=new PropertyKey{Format=PropertyFormat,Id=property.Id};
                var value=clear?default:PropertyValue.String(property.Text);
                try{Marshal.ThrowExceptionForHR(store.SetValue(ref key,ref value));}
                finally{value.Dispose();}
            }
        }
        finally{Marshal.ReleaseComObject(store);}
    }
    private sealed class PropertyWindow : NativeWindow
    {
        private bool _applied;
        internal void Apply(nint window)
        {
            if(Handle!=window)
            {
                if(Handle!=0)ReleaseHandle();
                AssignHandle(window);_applied=false;
            }
            if(_applied)return;
            try{Write(window,clear:false);_applied=true;}
            catch(COMException error){Trace.TraceWarning($"Bread Clip taskbar metadata failed: {error.Message}");}
        }
        protected override void WndProc(ref Message message)
        {
            // Remove shell properties while the HWND is still valid, including
            // handle recreation. Otherwise their shell allocations can leak.
            if(message.Msg==0x0002)
            {
                try{Write(message.HWnd,clear:true);}
                catch(COMException error){Trace.TraceWarning($"Bread Clip taskbar cleanup failed: {error.Message}");}
                _applied=false;
            }
            base.WndProc(ref message);
        }
    }
}
