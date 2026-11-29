using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace InstantReplay.Tray;

internal static class LaunchArtwork
{
    internal static readonly Color CanvasColor=Color.FromArgb(19,20,22);
    internal static readonly Size Size=new(640,440);
    internal static readonly Rectangle BodyBounds=new(200,96,240,234);
    internal static readonly Rectangle Slot=new(274,148,102,12);
    internal static int FrontLip=>160;
    private static class Images
    {
        internal static readonly Bitmap Atlas=Load("bread-intro.png");
        internal static readonly Bitmap Toaster=Load("toaster.png");
        internal static readonly Bitmap Lever=Load("lever.png");
    }
    private static Bitmap Atlas=>Images.Atlas;
    private static Bitmap Toaster=>Images.Toaster;
    private static Bitmap Lever=>Images.Lever;
    internal static void Preload(){_ = Atlas.Width;_ = Toaster.Width;_ = Lever.Width;}
    private static Bitmap Load(string name)
    {
        using var stream=typeof(LaunchArtwork).Assembly.GetManifestResourceStream("InstantReplay.Tray.Assets.Splash."+name)!;
        using var source=new Bitmap(stream);return new Bitmap(source);
    }
    internal static int MascotFrame(double seconds)
    {
        if(seconds>SplashTimeline.RevealTime&&(seconds-SplashTimeline.RevealTime)%2.4 is >=1.65 and <1.79)return 10;
        return SplashTimeline.Pose(seconds);
    }
    internal static float BreadTop(double seconds)=>FrontLip-SplashTimeline.Rise(seconds);
    internal static double SootAmount(double seconds)=>SplashTimeline.Soot(seconds);
    internal static string TypedTitle(double seconds)=>"A Bread Project"[..Math.Clamp((int)((seconds-1.15)*22),0,15)];
    internal static Point LeverCentre(double seconds)=>new(196,206-(int)Math.Round(Math.Min(1,SplashTimeline.Rise(seconds)/108)*25)*2);
    private static void Cell(Graphics g,int frame,Rectangle destination)
    {
        var source=new Rectangle(frame%8*64,frame/8*54,64,54);
        g.DrawImage(Atlas,destination,source,GraphicsUnit.Pixel);
    }
    internal static void Draw(Graphics g,Rectangle area,double seconds)
    {
        var state=g.Save();g.SmoothingMode=SmoothingMode.AntiAlias;
        using var shape=WindowTheme.Round(area,24);
        using(var fill=new SolidBrush(CanvasColor))g.FillPath(fill,shape);
        DrawContent(g,area,seconds);g.Restore(state);
    }
    internal static void DrawContent(Graphics g,RectangleF area,double seconds)
    {
        var state=g.Save();
        // Integer enlargement keeps every authored sprite on the same pixel grid.
        var scale=Math.Max(1,(int)Math.Floor(Math.Min(area.Width/Size.Width,area.Height/Size.Height)));
        g.TranslateTransform((int)(area.X+(area.Width-Size.Width*scale)/2),(int)(area.Y+(area.Height-Size.Height*scale)/2));
        g.ScaleTransform(scale,scale);g.InterpolationMode=InterpolationMode.NearestNeighbor;g.PixelOffsetMode=PixelOffsetMode.Half;
        var recoil=seconds is >=.70 and <.77?2:seconds is >=.77 and <.85?-2:0;
        var vibration=seconds is >=.50 and <.68?((int)(seconds*30)%2)*2:0;
        var body=new Rectangle(BodyBounds.X+vibration,BodyBounds.Y+recoil,240,234);
        g.DrawImage(Toaster,body);
        if(SplashTimeline.Phase(seconds)==SplashPhase.Heating)
        {
            using var glow=new SolidBrush(Color.FromArgb((int)(Math.Clamp(seconds/.70,0,1)*100),225,108,35));
            g.FillRectangle(glow,Slot.X,Slot.Y,Slot.Width,4);
        }
        if(seconds>=SplashTimeline.PopTime)
        {
            var bread=g.Save();
            g.SetClip(new Rectangle(260,-24,128,FrontLip+24),CombineMode.Intersect);
            Cell(g,MascotFrame(seconds),new(260,(int)Math.Round(BreadTop(seconds)/2)*2,128,108));
            g.Restore(bread);
        }
        var lip=FrontLip-BodyBounds.Y;
        g.DrawImage(Toaster,new Rectangle(body.X,FrontLip+recoil,240,234-lip),0,lip/2f,120,(234-lip)/2f,GraphicsUnit.Pixel);
        var lever=LeverCentre(seconds);g.DrawImage(Lever,new Rectangle(lever.X-14+vibration,lever.Y-18+recoil,28,36));
        // Each finite wisp is an authored flipbook, anchored to the toast's crown.
        foreach(var start in new[]{.90,1.20,1.55,1.92,2.20})
        {
            var age=seconds-start;if(age<0||age>=.80)continue;
            Cell(g,12+Math.Min(7,(int)(age*10)),new(260+(start>1.5?18:-14),(int)Math.Round(BreadTop(seconds)/2)*2-96,128,108));
        }
        foreach(var contact in new[]{SplashTimeline.LeftContact,SplashTimeline.RightContact})
        {
            var age=seconds-contact;if(age<0||age>=.36)continue;
            Cell(g,20+(contact==SplashTimeline.LeftContact?0:6)+Math.Min(5,(int)(age/.06)),new(contact==SplashTimeline.LeftContact?240:296,86,128,108));
        }
        SplashPixelTitle.Draw(g,TypedTitle(seconds),Color.FromArgb(244,235,218));
        if(seconds>3.6&&(int)(seconds*3)%2==0)
        {
            using var cursor=new SolidBrush(WindowTheme.Accent);g.FillRectangle(cursor,459,364,3,15);
        }g.Restore(state);
    }
}
