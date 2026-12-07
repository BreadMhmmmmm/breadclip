using InstantReplay.Tray;
using System.Drawing;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
internal static class ControlMotionChecks
{
    internal static void Run()
    {
        if(Thread.CurrentThread.GetApartmentState()!=ApartmentState.STA)WindowsFormsSynchronizationContext.AutoInstall=false;
        var previousContext=SynchronizationContext.Current;
        try
        {
            var previous=0d;
            for(var i=0;i<=1000;i++){var value=MotionTokens.SidebarEase(i/1000d);if(value<previous-1e-10||value<0||value>1)throw new InvalidDataException("Sidebar spring overshoots or reverses.");previous=value;}
            const double h=.0001;
            if(MotionTokens.SidebarEase(0)!=0||MotionTokens.SidebarEase(1)!=1||MotionTokens.SidebarEase(h)/h>.01||(1-MotionTokens.SidebarEase(1-h))/h>.01||Math.Abs(MotionTokens.SidebarEase(.5)-.5)>.001)throw new InvalidDataException("Sidebar motion is abrupt or front-loaded.");
            using var rest=new System.Drawing.Bitmap(64,64);using var hover=new System.Drawing.Bitmap(64,64);
            using(var g=System.Drawing.Graphics.FromImage(rest))AppIcons.Draw(g,AppIcons.ShareBox,new(0,0,64,64),System.Drawing.Color.White,0);
            using(var g=System.Drawing.Graphics.FromImage(hover))AppIcons.Draw(g,AppIcons.ShareBox,new(0,0,64,64),System.Drawing.Color.White,1);
            var topChanged=false;
            for(var y=0;y<64;y++)for(var x=0;x<64;x++)if(rest.GetPixel(x,y)!=hover.GetPixel(x,y)){if(y>39)throw new InvalidDataException("Compression hover moved the stack instead of just the arrow.");topChanged=true;}
            if(!topChanged)throw new InvalidDataException("Compression arrow did not react to hover.");

            using var button=new RoundedButton("Refresh clips") { Size=new(64,40), HoverGrow=true, RaisedSurface=true, Outlined=true, CanvasColor=WindowTheme.Background };
            var buttonHover=typeof(RoundedButton).GetField("_hover",BindingFlags.Instance|BindingFlags.NonPublic)!;
            var buttonPaint=typeof(RoundedButton).GetMethod("OnPaint",BindingFlags.Instance|BindingFlags.NonPublic)!;
            Color PaintButtonEdge(double amount)
            {
                buttonHover.SetValue(button,amount);
                using var image=new Bitmap(button.Width,button.Height);using var graphics=Graphics.FromImage(image);
                buttonPaint.Invoke(button,[new PaintEventArgs(graphics,button.ClientRectangle)]);
                return image.GetPixel(2,button.Height/2);
            }
            if(PaintButtonEdge(0)==PaintButtonEdge(1))throw new InvalidDataException("Raised hover-grow button did not expand its painted surface.");

            using var combo=new ModernComboBox { Size=new(120,40), HoverGrow=true };
            var comboHover=typeof(ModernComboBox).GetField("_hover",BindingFlags.Instance|BindingFlags.NonPublic)!;
            var comboPaint=typeof(ModernComboBox).GetMethod("DrawFace",BindingFlags.Instance|BindingFlags.NonPublic)!;
            Color PaintComboEdge(double amount)
            {
                comboHover.SetValue(combo,amount);
                using var image=new Bitmap(combo.Width,combo.Height);using var graphics=Graphics.FromImage(image);
                comboPaint.Invoke(combo,[graphics,combo.ClientRectangle]);
                return image.GetPixel(2,combo.Height/2);
            }
            if(PaintComboEdge(0)==PaintComboEdge(1))throw new InvalidDataException("Hover-grow combo did not expand its painted surface.");
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previousContext);
        }
    }
}
