using System.Drawing.Drawing2D;

namespace InstantReplay.Tray;

// Native, resolution-independent icons on a shared 24-unit optical grid.
// Existing semantic glyph IDs remain the call-site API; no font dependency for these actions.
internal static class AppIcons
{
    internal static void DrawPaneToggle(Graphics graphics,Rectangle bounds,Color color,string glyph)
    {
        var state=graphics.Save();
        var s = Math.Clamp(Math.Min(bounds.Width, bounds.Height) / 32f, 0.72f, 1.6f);
        graphics.TranslateTransform(bounds.X+bounds.Width/2f,bounds.Y+bounds.Height/2f);
        Draw(graphics,glyph,Rectangle.Round(new RectangleF(-13*s,-14*s,18*s,28*s)),color);
        Draw(graphics,glyph,Rectangle.Round(new RectangleF(-5*s,-14*s,18*s,28*s)),color);
        graphics.Restore(state);
    }

    // A window with its tool side filled in: the side the tools would move to.
    internal static void DrawDockSide(Graphics graphics,Rectangle bounds,Color color,bool right)
    {
        var state=graphics.Save();graphics.SmoothingMode=SmoothingMode.AntiAlias;
        var s=Math.Min(bounds.Width,bounds.Height)/24f;graphics.TranslateTransform(bounds.X+(bounds.Width-24*s)/2,bounds.Y+(bounds.Height-24*s)/2);graphics.ScaleTransform(s,s);
        using var pen=new Pen(color,1.8f);using var frame=WindowTheme.Round(new RectangleF(2.5f,4.5f,19,15),3.6f);graphics.DrawPath(pen,frame);
        using var side=WindowTheme.Round(new RectangleF(right?14:5,7,5,10),1.4f);using var fill=new SolidBrush(color);graphics.FillPath(fill,side);
        graphics.Restore(state);
    }
    // Start again: an open circle that turns back on itself.
    internal static void DrawStartOver(Graphics graphics,Rectangle bounds,Color color)
    {
        var state=graphics.Save();graphics.SmoothingMode=SmoothingMode.AntiAlias;
        var s=Math.Min(bounds.Width,bounds.Height)/24f;graphics.TranslateTransform(bounds.X+(bounds.Width-24*s)/2,bounds.Y+(bounds.Height-24*s)/2);graphics.ScaleTransform(s,s);
        using var pen=new Pen(color,1.9f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
        graphics.DrawArc(pen,4,4.5f,16,16,-140,290);graphics.DrawLines(pen,[new PointF(5.2f,3.2f),new(5.6f,8.2f),new(10.6f,7.8f)]);
        graphics.Restore(state);
    }

    // Crisp four-point star / source sparkle for Original quality.
    internal static void DrawOriginalIcon(Graphics graphics,Rectangle bounds,Color color)
    {
        var state=graphics.Save();graphics.SmoothingMode=SmoothingMode.AntiAlias;
        var s=Math.Min(bounds.Width,bounds.Height)/24f;graphics.TranslateTransform(bounds.X+(bounds.Width-24*s)/2,bounds.Y+(bounds.Height-24*s)/2);graphics.ScaleTransform(s,s);
        using var path=new GraphicsPath();
        path.AddBezier(12,2.5f,13.2f,9.2f,14.8f,10.8f,21.5f,12);
        path.AddBezier(21.5f,12,14.8f,13.2f,13.2f,14.8f,12,21.5f);
        path.AddBezier(12,21.5f,10.8f,14.8f,9.2f,13.2f,2.5f,12);
        path.AddBezier(2.5f,12,9.2f,10.8f,10.8f,9.2f,12,2.5f);
        path.CloseFigure();
        using var fill=new SolidBrush(color);
        graphics.FillPath(fill,path);
        graphics.Restore(state);
    }

    // Three-row slider controls for Custom file size.
    internal static void DrawCustomIcon(Graphics graphics,Rectangle bounds,Color color)
    {
        var state=graphics.Save();graphics.SmoothingMode=SmoothingMode.AntiAlias;
        var s=Math.Min(bounds.Width,bounds.Height)/24f;graphics.TranslateTransform(bounds.X+(bounds.Width-24*s)/2,bounds.Y+(bounds.Height-24*s)/2);graphics.ScaleTransform(s,s);
        using var pen=new Pen(color,1.8f){StartCap=LineCap.Round,EndCap=LineCap.Round};
        using var fill=new SolidBrush(color);
        void Slider(float y,float knobX)
        {
            graphics.DrawLine(pen,3.5f,y,Math.Max(3.5f,knobX-3.2f),y);
            graphics.DrawLine(pen,Math.Min(20.5f,knobX+3.2f),y,20.5f,y);
            graphics.FillEllipse(fill,knobX-2.3f,y-2.3f,4.6f,4.6f);
        }
        Slider(6f,15f);
        Slider(12f,8.5f);
        Slider(18f,14f);
        graphics.Restore(state);
    }

    internal const string RecordingFilm="\uF105",RecordingHistory="\uF106",SaveReplay="\uF107";
    internal const string Typeface = "\uF109";
    internal const string BreadSlice = "\uF108";
    internal const string ClipsVideo = "\uF10B";
    internal const string ShareBox="\uF104";
    internal const string LandscapeFrame="\uF101",PortraitFrame="\uF102",SquareFrame="\uF103";
    internal static void DrawFrameStep(Graphics graphics,Rectangle bounds,Color color,bool forward)
    {
        var state=PlaybackGrid(graphics,bounds);
        if(!forward){graphics.TranslateTransform(24,24);graphics.RotateTransform(180);}
        graphics.TranslateTransform(4.8f,4.8f);graphics.ScaleTransform(.6f,.6f);
        FillPlayTriangle(graphics,new RectangleF(1,4,13,16),color);
        FillPlayTriangle(graphics,new RectangleF(10,4,13,16),color);
        graphics.Restore(state);
    }
    internal static void DrawPlayback(Graphics graphics,Rectangle bounds,Color color,bool playing)
    {
        var state=PlaybackGrid(graphics,bounds);
        if(playing)
        {
            using var fill=new SolidBrush(color);
            using var left=WindowTheme.Round(new RectangleF(6,4,4,16),1.2f);
            using var right=WindowTheme.Round(new RectangleF(14,4,4,16),1.2f);
            graphics.FillPath(fill,left);graphics.FillPath(fill,right);
        }
        else FillPlayTriangle(graphics,new RectangleF(5,3,16,18),color);
        graphics.Restore(state);
    }
    private static System.Drawing.Drawing2D.GraphicsState PlaybackGrid(Graphics graphics,Rectangle bounds)
    {
        var state=graphics.Save();
        var size=Math.Min(24*graphics.DpiY/96f,Math.Min(bounds.Width-4,bounds.Height-4));
        graphics.TranslateTransform(bounds.Left+(bounds.Width-size)/2f,bounds.Top+(bounds.Height-size)/2f);
        graphics.ScaleTransform(size/24f,size/24f);graphics.SmoothingMode=SmoothingMode.AntiAlias;
        return state;
    }
    private static void FillPlayTriangle(Graphics graphics,RectangleF bounds,Color color)
    {
        var left=bounds.Left;var top=bounds.Top;var right=bounds.Right;var bottom=bounds.Bottom;var middle=top+bounds.Height/2;
        using var path=new GraphicsPath();
        path.AddBezier(left,top+2,left,top,left+1,top-1,left+3,top+1);
        path.AddLine(left+3,top+1,right-2,middle-2);
        path.AddBezier(right-2,middle-2,right+1,middle-1,right+1,middle+1,right-2,middle+2);
        path.AddLine(right-2,middle+2,left+3,bottom-1);
        path.AddBezier(left+3,bottom-1,left+1,bottom+1,left,bottom,left,bottom-2);
        path.CloseFigure();using var fill=new SolidBrush(color);graphics.FillPath(fill,path);
    }
    internal static void DrawVolume(Graphics graphics,Rectangle bounds,Color color,double gain,bool fullScaleIsMaximum=false)
    {
        if(gain<=0){Draw(graphics,"\uE74F",bounds,color);return;}
        var saved=graphics.Save();
        var size=Math.Min(bounds.Width-4,bounds.Height-4);
        graphics.TranslateTransform(bounds.Left+(bounds.Width-size)/2f,bounds.Top+(bounds.Height-size)/2f);
        graphics.ScaleTransform(size/24f,size/24f);
        graphics.SmoothingMode=SmoothingMode.AntiAlias;
        using var pen=new Pen(color,1.7f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
        graphics.DrawLines(pen,[new PointF(2,9),new(6,9),new(11,5),new(11,19),new(6,15),new(2,15),new(2,9)]);
        var waves = gain >= 1 && fullScaleIsMaximum ? 3 : gain <= .5 ? 1 : gain <= 1 ? 2 : 3;
        for(var wave=0;wave<waves;wave++)graphics.DrawArc(pen,11,9-wave*2,4+wave*3,6+wave*4,-65,130);
        graphics.Restore(saved);
    }
    internal static bool Draw(Graphics g, string? glyph, Rectangle box, Color color, double? animationPhase = null)
    {
        if (glyph is not { Length: 1 } || !(Known(glyph[0]) || glyph[0] is '\uF101' or '\uF102' or '\uF103' or '\uF104' or '\uF105' or '\uF106' or '\uF107' or '\uF108' or '\uF109' or '\uF10A' or '\uF10B' or '\uE762' or '\uE7C3' or '\uE892' or '\uE893' or '\uE787' or '\uE80A' or '\uE990' or '\uE95E' or '\uE950' or '\uE964' or '\uE945')) return false;
        var state = g.Save();
        try
        {
            var size = Math.Min((glyph==SaveReplay?48:glyph==ShareBox?32:24) * g.DpiY / 96f, Math.Min(box.Width - 4, box.Height - 4));
            if (size <= 0) return true;
            g.TranslateTransform(box.X + (box.Width - size) / 2f, box.Y + (box.Height - size) / 2f);
            g.ScaleTransform(size / 24f, size / 24f); g.SmoothingMode = SmoothingMode.AntiAlias;
            using var pen = new Pen(color, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            void Line(params float[] p) { for (var i = 2; i < p.Length; i += 2) g.DrawLine(pen, p[i-2], p[i-1], p[i], p[i+1]); }
            void Rect(int x, int y, int w, int h, int radius = 2) { using var p = WindowTheme.Round(new Rectangle(x,y,w,h),radius); g.DrawPath(pen,p); }
            void Circle(float x,float y,float d) => g.DrawEllipse(pen,x,y,d,d);
            switch (glyph[0])
            {
                case '\uF109':
                    Line(2,18,7,6,12,18); Line(4,14,10,14);
                    g.DrawEllipse(pen,14,11,7,7); Line(21,11,21,18);
                    break;
                case '\uF108':
                    using (var bread = new GraphicsPath())
                    {
                        bread.AddBezier(5, 10, 0, 6, 6, 3, 12, 3);
                        bread.AddBezier(12, 3, 18, 3, 24, 6, 19, 10);
                        bread.AddLine(19, 10, 19, 20);
                        bread.AddLine(19, 20, 5, 20);
                        bread.CloseFigure();
                        g.DrawPath(pen, bread);
                    }
                    break;
                case '\uF105': Rect(3,3,18,18,2);Line(8,3,8,21);Line(16,3,16,21);for(var row=7;row<21;row+=5){Line(3,row,8,row);Line(16,row,21,row);}break;
                case '\uF106':
                    g.DrawArc(pen,4,4,17,17,205,310);Line(2,5,2,11,8,11);Line(12,7,12,13,16,15);break;
                case '\uF107': pen.Width=2.4f;var drop = 2.2f * (float)Math.Clamp(animationPhase ?? 0, 0, 1);Line(12,2+drop,12,14+drop);Line(7,9+drop,12,14+drop,17,9+drop);using(var tray=new GraphicsPath()){tray.AddLine(3,13,3,19);tray.AddArc(3,17,4,4,180,-90);tray.AddLine(5,21,19,21);tray.AddArc(17,17,4,4,90,-90);tray.AddLine(21,19,21,13);g.DrawPath(pen,tray);}break;
                case '\uF104':
                    pen.Width=1.8f;
                    var dip=3f*(float)Math.Clamp(animationPhase??0,0,1);
                    Line(12,1.5f+dip,12,9+dip);Line(8.5f,5.5f+dip,12,9+dip,15.5f,5.5f+dip);
                    using(var layers=new GraphicsPath()){layers.AddBezier(2,12,8,14.5f,16,14.5f,22,12);layers.StartFigure();layers.AddBezier(2,17,8,18.5f,16,18.5f,22,17);g.DrawPath(pen,layers);}Line(2,22,22,22);break;
                case '\uF101': Rect(3,6,18,12);break;
                case '\uF102': Rect(7,2,10,20);break;
                case '\uF103': Rect(4,4,16,16);break;
                case '\uE765': Rect(2,6,20,13,3); for(var r=0;r<2;r++)for(var c=0;c<5;c++)Circle(5+c*3,9+r*3,0.8f);Line(7,16,17,16);break;
                case '\uE990':
                {
                    using var pad = new GraphicsPath();
                    pad.AddBezier(6,6,3,6,1,19,4,20); pad.AddBezier(4,20,6,21,8,16,10,16);
                    pad.AddLine(10,16,14,16); pad.AddBezier(14,16,16,16,18,21,20,20);
                    pad.AddBezier(20,20,23,19,21,6,18,6); pad.CloseFigure();g.DrawPath(pen,pad);
                    Line(5,11,11,11);Line(8,8,8,14);Circle(15,9,1);Circle(18,12,1);break;
                }
                case '\uE95E': DiscordBrand.Draw(g,new RectangleF(2,4.5f,20,15),color);break;
                case '\uE787': Rect(3,5,18,16,3); Line(3,10,21,10); Line(8,3,8,7); Line(16,3,16,7); Line(7,14,10,14); Line(14,14,17,14); Line(7,18,10,18); break;
                case '\uE80A': Rect(3,3,7,7); Rect(14,3,7,7); Rect(3,14,7,7); Rect(14,14,7,7); break;
                case '\uE790':
                {
                    if (animationPhase is { } phase)
                    { g.TranslateTransform(12,12); g.RotateTransform((float)Math.Sin(phase * Math.PI * 2) * 7); g.TranslateTransform(-12,-12); }
                    using var palette = new GraphicsPath();
                    palette.AddBezier(19,14,23,13,23,6,17,3); palette.AddBezier(17,3,9,-1,1,5,2,13);
                    palette.AddBezier(2,13,3,21,13,24,15,20); palette.AddBezier(15,20,16,18,12,17,14,15);
                    palette.AddBezier(14,15,15,13,17,15,19,14); palette.CloseFigure(); g.DrawPath(pen,palette);
                    foreach (var spot in new[] { new PointF(7,7), new PointF(12,5), new PointF(17,7), new PointF(6,12) })
                    { using var ink = new SolidBrush(color); g.FillEllipse(ink,spot.X-1.2f,spot.Y-1.2f,2.4f,2.4f); }
                    Circle(10,15,3); break;
                }
                case '\uE80F':
                {
                    if(animationPhase is{} smoke)
                    {
                        for(var i=0;i<3;i++)
                        {
                            var phase=(smoke+i/3d)%1;var puffSize=2.1f+(float)phase*2.2f;
                            using var puff=new SolidBrush(Color.FromArgb((int)(235*Math.Sin(Math.PI*phase)),WindowTheme.Light?WindowTheme.Secondary:WindowTheme.ToastLight));
                            var puffX=7f+(float)Math.Sin(phase*5)*1.1f;var puffY=4.4f-(float)phase*4.9f;
                            g.FillEllipse(puff,puffX-puffSize/2,puffY,puffSize,puffSize*.8f);
                            g.FillEllipse(puff,puffX-puffSize*.2f,puffY-puffSize*.2f,puffSize*.7f,puffSize*.7f);
                        }
                    }
                    g.TranslateTransform(0,2);
                    g.DrawLines(pen,new PointF[]{new(6,7.5f),new(6,3),new(8,3),new(8,6)});
                    g.DrawLines(pen,new PointF[]{new(3,11),new(12,3),new(21,11)});
                    g.DrawLines(pen,new PointF[]{new(5,10),new(5,21),new(10,21),new(10,15),new(14,15),new(14,21),new(19,21),new(19,10)});
                    break;
                }
                case '\uE8A5':
                {
                    if (animationPhase is { } phase)
                    {
                        var wave = (float)Math.Sin(phase * Math.PI * 2);
                        var squeeze = (float)(.5 - .5 * Math.Cos(phase * Math.PI * 2));
                        g.TranslateTransform(12, 12 - wave * .65f);
                        g.RotateTransform(wave * 4); g.ScaleTransform(1 - squeeze * .045f, 1 + squeeze * .025f);
                        g.TranslateTransform(-12,-12);
                    }
                    var frameRect = new RectangleF(2.5f, 4f, 19f, 16f);
                    using var frame = WindowTheme.Round(frameRect, 2.6f);
                    using (var tint = new SolidBrush(Color.FromArgb(20, color)))
                        g.FillPath(tint, frame);

                    var barClip = g.Save();
                    g.SetClip(frame, CombineMode.Intersect);
                    using (var bar = new GraphicsPath(FillMode.Alternate))
                    {
                        bar.AddRectangle(new RectangleF(2.2f, 15.0f, 19.6f, 5.4f));
                        using var pill = WindowTheme.Round(new RectangleF(4.8f, 16.75f, 5.4f, 1.55f), 0.77f);
                        bar.AddPath(pill, false);
                        using var solid = new SolidBrush(color);
                        g.FillPath(solid, bar);
                    }
                    g.Restore(barClip);

                    var playState = g.Save();
                    g.TranslateTransform(9.35f, 6.2f);
                    g.ScaleTransform(0.36f, 0.36f);
                    FillPlayTriangle(g, new RectangleF(0, 0, 16, 18), color);
                    g.Restore(playState);

                    using var framePen = new Pen(color, 1.75f) { LineJoin = LineJoin.Round };
                    g.DrawPath(framePen, frame);
                    break;
                }
                case '\uE713':
                {
                    // Sixfold symmetry makes the slow selected rotation loop seamless.
                    if (animationPhase is { } phase) { g.TranslateTransform(12,12); g.RotateTransform((float)(phase*60)); g.TranslateTransform(-12,-12); }
                    var points = Enumerable.Range(0,48).Select(i =>
                    {
                        var angle = i*Math.PI/24; var radius = 8.1 + 1.25*Math.Cos(6*angle);
                        return new PointF(12+(float)(radius*Math.Cos(angle)),12+(float)(radius*Math.Sin(angle)));
                    }).ToArray();
                    using var cog = new GraphicsPath(); cog.AddClosedCurve(points,.6f);
                    using var dough = new SolidBrush(Color.FromArgb(45,color)); g.FillPath(dough,cog); g.DrawPath(pen,cog);
                    Circle(8.4f,8.4f,7.2f); break;
                }
                case '\uE71E': case '\uE8A3': Circle(3,3,13); Line(14,14,21,21); if(glyph[0]=='\uE8A3'){Line(6.5f,9.5f,12.5f,9.5f);Line(9.5f,6.5f,9.5f,12.5f);} break;
                case '\uE7A8': Line(6,2,6,18,22,18); Line(2,6,18,6,18,22); break;
                case '\uE734':
                { var star=Enumerable.Range(0,10).Select(i=>{var a=-Math.PI/2+i*Math.PI/5;var r=i%2==0?9:4;return new PointF(12+(float)Math.Cos(a)*r,12+(float)Math.Sin(a)*r);}).ToArray(); g.DrawPolygon(pen,star); break; }
                case '\uE8F2': Rect(2,5,20,14,3); g.DrawArc(pen,5,8,5,8,50,260); g.DrawArc(pen,13,8,5,8,50,260); break;
                case '\uE897': Circle(3,3,18); g.DrawArc(pen,9,6,6,7,180,220); Line(12,13,12,14); Circle(11.6f,17,.8f); break;
                case '\uF10A': Rect(2,5,20,14); Line(2,13,22,13); Line(17,16,19,16); break;
                case '\uF10B':
                {
                    Rect(2,4,20,16,4);
                    using var play = new GraphicsPath();
                    play.AddPolygon(new PointF[] { new(9,8), new(9,16), new(16,12) });
                    using var fill = new SolidBrush(color);
                    g.FillPath(fill, play);
                    break;
                }
                case '\uE7F4': case '\uE7FC': Rect(3,4,18,13); Line(12,17,12,21,7,21,17,21); break;
                case '\uE9E9': Line(3,6,21,6); Line(3,12,21,12); Line(3,18,21,18); Circle(6,4,4); Circle(14,10,4); Circle(8,16,4); break;
                case '\uE917': Circle(3,3,18); Line(12,6,12,12,16,14); break;
                case '\uE70D': Line(5,9,12,16,19,9);break;
                case '\uE70E': Line(5,15,12,8,19,15);break;
                case '\uE946': Circle(3,3,18);Line(12,11,12,17);Circle(11.5f,7,1);break;
                case '\uE762': case '\uE7C3':
                {
                    // Dashed selection boundary and pointer, matching the supplied reference.
                    using var corner=new GraphicsPath();
                    corner.AddLine(2,5,2,4);corner.AddArc(2,2,4,4,180,90);corner.AddLine(4,2,5,2);
                    g.DrawPath(pen,corner);
                    Line(9,2,14,2);
                    corner.Reset();corner.AddLine(18,2,19,2);corner.AddArc(17,2,4,4,270,90);corner.AddLine(21,4,21,5);
                    g.DrawPath(pen,corner);
                    Line(2,9,2,14);Line(21,9,21,11);
                    corner.Reset();corner.AddLine(2,18,2,19);corner.AddArc(2,17,4,4,180,-90);corner.AddLine(4,21,5,21);
                    g.DrawPath(pen,corner);
                    Line(9,21,11,21);
                    if(glyph[0]=='\uE7C3')
                    {
                        // A pristine document distinguishes unedited originals from all clips.
                        Line(14,11,19,11,23,15,23,23,14,23,14,11);
                        Line(19,11,19,15,23,15);
                    }
                    else g.DrawPolygon(pen,new PointF[]{new(14,10),new(23,18),new(19,18),new(21,23),new(18,24),new(16,19),new(14,21)});
                    break;
                }
                case '\uE81D': Circle(6,6,12);Circle(10,10,4);Line(12,2,12,5);Line(12,19,12,22);Line(2,12,5,12);Line(19,12,22,12);break;
                case '\uE71C': Circle(3,4,10);Circle(11,4,10);Circle(7,11,10);break;
                case '\uE890': case '\uE891':
                {
                    using var eye=new GraphicsPath();eye.AddBezier(2,12,7,3,17,3,22,12);eye.AddBezier(22,12,17,21,7,21,2,12);
                    g.DrawPath(pen,eye);Circle(9,9,6);if(glyph[0]=='\uE891')Line(3,3,21,21);break;
                }
                case '\uE74E': Line(4,3,17,3,21,7,21,21,3,21,3,3,4,3); Line(7,3,7,10,16,10,16,3); Rect(7,14,10,7,1); break;
                case '\uE714': Rect(3,6,13,13); Line(16,10,21,7,21,18,16,15); break;
                case '\uE768': Line(8,4,20,12,8,20,8,4); break;
                case '\uE769': Line(8,5,8,19); Line(16,5,16,19); break;
                case '\uE72B': Line(12,5,5,12,12,19);Line(5,12,21,12);break;
                case '\uE76B': Line(15,5,8,12,15,19); break;
                case '\uE72A': Line(12,5,19,12,12,19);Line(3,12,19,12);break;
                case '\uE76C': Line(9,5,16,12,9,19); break;
                case '\uE892': Line(5,5,5,19); Line(18,5,8,12,18,19,18,5); break;
                case '\uE893': Line(19,5,19,19); Line(6,5,16,12,6,19,6,5); break;
                case '\uE712': Circle(5,11,1); Circle(11.5f,11,1); Circle(18,11,1); break;
                case '\uE8B7': Line(3,8,3,20,21,20,21,7,11,7,9,4,3,4,3,8,21,8); break;
                case '\uE72C':
                    // Clockwise arc ends at its tangent-aligned, downward tip.
                    g.DrawArc(pen, 4, 4, 16, 16, 30, 330);
                    Line(16.5f, 8.5f, 20, 12, 23.5f, 8.5f); break;
                case '\uE8A7': Rect(3,9,13,12); Line(10,14,21,3,14,3); Line(21,3,21,10); break;
                case '\uE8A0': Rect(3,4,18,16); using (var pip = new SolidBrush(Color.FromArgb(75,color))) g.FillRectangle(pip,12,11,7,6); Rect(12,11,7,6,1); break;
                case '\uE72E': Rect(5,10,14,11,2);g.DrawArc(pen,7,2,10,14,180,180);Line(7,9,7,6);Line(17,9,17,6);Circle(11,14,2);Line(12,16,12,18);break;
                case '\uE72D': Line(4,14,4,21,20,21,20,14); Line(12,16,12,3,7,8); Line(12,3,17,8); break;
                case '\uE8C6': Circle(3,15,5); Circle(15,15,5); Line(7,16,18,3); Line(17,16,6,3); break;
                case '\uE70F': Line(4,16,16,4,20,8,8,20,3,21,4,16,8,20); break;
                case '\uE74D': Line(3,6,21,6); Line(6,6,7,21,17,21,18,6); Line(9,6,9,3,15,3,15,6); Line(10,10,10,17); Line(14,10,14,17); break;
                case '\uE7A7': Line(8,4.5f,3.5f,9,8,13.5f);Line(4,9,14.5f,9);g.DrawArc(pen,9.5f,9,10,10,-90,180);Line(14.5f,19,9,19);break;
                case '\uE7A6': Line(16,4.5f,20.5f,9,16,13.5f);Line(20,9,9.5f,9);g.DrawArc(pen,4.5f,9,10,10,90,180);Line(9.5f,19,15,19);break;
                case '\uE75C': Line(4,13,14,3,22,11,12,21,8,21,4,17,4,13);Line(9,8,17,16);Line(12,21,22,21);break;
                case '\uE740': case '\uE73F': case '\uE95B': Line(4,9,4,3,10,3); Line(14,3,20,3,20,9); Line(20,15,20,21,14,21); Line(10,21,4,21,4,15); break;
                case '\uE1D6': case '\uE720': case '\uE7F3': Rect(9,3,6,12,3); g.DrawArc(pen,6,7,12,12,0,180); Line(12,19,12,22,8,22,16,22); break;
                case '\uE76E': Circle(3,3,18); Line(9,9.5f,9,10.5f); Line(15,9.5f,15,10.5f); g.DrawArc(pen,8,9,8,8,25,130); break;
                case '\uE767': Line(3,9,7,9,13,4,13,20,7,15,3,15,3,9); g.DrawArc(pen,12,7,7,10,-70,140); break;
                case '\uE74F': Line(3,9,7,9,13,4,13,20,7,15,3,15,3,9); Line(17,9,22,15); Line(22,9,17,15); break;
                case '\uE968': Rect(3,5,18,15); Circle(17,15,1); Line(5,13,19,13); break;
                case '\uEBD4': Rect(2,6,20,11,1);Rect(5,9,5,5,0);Rect(14,9,5,5,0);for(var x=4;x<=20;x+=4)Line(x,18,x,21);break;
                case '\uE950': Rect(2,5,19,13);Circle(7,8,7);Line(4,20,19,20);Line(22,7,22,20);break;
                case '\uE964': Rect(3,2,18,20);Rect(6,5,7,7,1);Line(16,5,18,5,18,13);Line(6,16,18,16);Line(6,19,13,19);break;
                case '\uE945': Rect(3,4,18,16);Circle(6,7,10);Line(18,8,19,8);Line(18,12,19,12);Line(18,16,19,16);break;
                case '\uE9D2': Line(3,4,3,20,21,20);Line(6,8,11,13,15,9,20,14);Line(15,14,20,14,20,9);break;
                case '\uEC4A': g.DrawArc(pen,3,4,18,18,180,180);Line(4,14,4,18,20,18,20,14);Line(12,14,17,8);Circle(10.5f,12.5f,3);break;
                case '\uE9D9': Rect(6,6,12,12); Rect(9,9,6,6,1); for(var i=8;i<=16;i+=4){Line(i,3,i,6);Line(i,18,i,21);Line(3,i,6,i);Line(18,i,21,i);} break;
                case '\uE711': Line(6,6,18,18); Line(18,6,6,18); break;
                case '\uE73E': Line(4,12,9,17,20,6); break;
            }
        }
        finally { g.Restore(state); }
        return true;
    }
    private static bool Known(char c) => "\uE76E\uE711\uE72E\uE765\uE7A6\uE75C\uE70D\uE70E\uE946\uE81D\uE71C\uE890\uE891\uE71E\uE8A3\uE7A8\uE734\uE8F2\uE790\uE80F\uE8A5\uE713\uE897\uE7F4\uE7FC\uE9E9\uE917\uE74E\uE714\uE768\uE769\uE72B\uE76B\uE72A\uE76C\uE712\uE8B7\uE72C\uE8A7\uE8A0\uE72D\uE720\uE8C6\uE70F\uE74D\uE7A7\uE95B\uE1D6\uE7F3\uE767\uE74F\uE968\uEBD4\uE9D2\uEC4A\uE9D9\uE73E\uE740\uE73F".Contains(c);
}


