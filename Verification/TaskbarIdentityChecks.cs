using System.Runtime.InteropServices;
using InstantReplay.Tray;

internal static class TaskbarIdentityChecks
{
    private sealed class TestWindow : Form { internal void Recreate()=>RecreateHandle(); }
    private static string Read(TaskbarIdentity.IPropertyStore store,uint id)
    {
        var key=new TaskbarIdentity.PropertyKey{Format=new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"),Id=id};
        Marshal.ThrowExceptionForHR(store.GetValue(ref key,out var value));
        try{return value.Type==31?Marshal.PtrToStringUni(value.Text)??"":"";}finally{value.Dispose();}
    }
    internal static void Run()
    {
        Exception? failure=null;
        var thread=new Thread(()=>
        {
            try
            {
                TaskbarIdentity.InitializeProcess();
                using var form=new TestWindow{Text="",ShowInTaskbar=true};
                form.HandleCreated+=(_,_)=>WindowTheme.DarkTitleBar(form);
                form.Show();
                void Verify()
                {
                    var handle=form.Handle;
                    // No UI message pumping: Explorer can read metadata while capture/UI is busy.
                    Task.Run(()=>
                    {
                        var store=TaskbarIdentity.OpenStore(handle);
                        try
                        {
                            foreach(var item in new (uint Id,string Expected)[]{(2,"\""+WindowsStartup.Executable+"\""),(3,WindowsStartup.Executable+",0"),(4,"Bread Clip"),(5,"BreadMhmmmmm.BreadClip")})
                                if(Read(store,item.Id)!=item.Expected)throw new Exception("Incorrect Shell property "+item.Id);
                        }
                        finally{Marshal.ReleaseComObject(store);}
                    }).GetAwaiter().GetResult();
                }
                Verify();form.Hide();form.Show();Verify();
                form.WindowState=FormWindowState.Minimized;form.WindowState=FormWindowState.Normal;Verify();
                var previous=TaskbarIdentity.OpenStore(form.Handle);
                form.Recreate();Verify();
                try{foreach(var id in new uint[]{2,3,4,5})if(Read(previous,id)!="")throw new Exception("Old HWND metadata not cleared");}
                finally{Marshal.ReleaseComObject(previous);}
                form.Close();
            }
            catch(Exception error){failure=error;}
        });
        thread.SetApartmentState(ApartmentState.STA);thread.Start();thread.Join();
        if(failure!=null)throw new Exception("Taskbar identity check failed",failure);
        Console.WriteLine("PASS Shell identity/icon/relaunch metadata, busy UI reads, hide/show, minimize/restore, handle recreation and cleanup.");
    }
}
