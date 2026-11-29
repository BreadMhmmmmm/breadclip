using InstantReplay.Tray;

internal static class ControlPaintChecks
{
    internal static void Run(RecorderWindow window)
    {
        var toolbar = window.Controls.Find("CaptureToolbar",true).Single();
        var captureBar = (RecordingToolbar)toolbar;
        using(var bitmap = Paint(toolbar))
        {
            foreach(var point in new[]{new Point(0,0),new Point(bitmap.Width-1,0),new Point(bitmap.Width/2,bitmap.Height-1)})
                if(bitmap.GetPixel(point.X,point.Y).ToArgb()!=WindowTheme.Background.ToArgb())
                    throw new InvalidDataException($"Toolbar background escaped its rounded surface at {point}: {bitmap.GetPixel(point.X,point.Y)}.");
            var gap = new Point(captureBar.SettingsBounds.Right + 2, toolbar.Height / 2);
            if (bitmap.GetPixel(gap.X, gap.Y).ToArgb() != WindowTheme.Background.ToArgb())
                throw new InvalidDataException("The settings rectangle still extends toward Save Clip past Estimate.");
        }
        using (var expected = new Bitmap(toolbar.Width, toolbar.Height))
        {
            using (var graphics = Graphics.FromImage(expected))
            {
                WindowTheme.ClearCanvas(graphics, WindowTheme.Background);
                captureBar.PaintSurface(graphics);
            }
            foreach (var selector in toolbar.Controls.OfType<RecordingField>())
            {
                using var image = Paint(selector);
                var point = new Point(selector.Width - 4, selector.Height / 2); // Field padding, clear of its switch/value.
                var actual = image.GetPixel(point.X, point.Y);
                var match = expected.GetPixel(selector.Left + point.X, selector.Top + point.Y);
                if (Math.Abs(actual.R - match.R) + Math.Abs(actual.G - match.G) + Math.Abs(actual.B - match.B) > 3)
                    throw new InvalidDataException($"Selector broke the continuous toolbar surface: {actual} versus {match}.");
                if (selector.Controls.OfType<ModernComboBox>().SingleOrDefault() is { } closedCombo)
                {
                    using var native = new Bitmap(closedCombo.Width, closedCombo.Height);
                    using var graphics = Graphics.FromImage(native);
                    typeof(ModernComboBox).GetMethod("OnDrawItem", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                        .Invoke(closedCombo, [new DrawItemEventArgs(graphics, closedCombo.Font, closedCombo.ClientRectangle, closedCombo.SelectedIndex, DrawItemState.ComboBoxEdit)]);
                    foreach (var sample in new[] { new Point(2,3), new Point(closedCombo.Width/2,3) })
                    {
                        var fieldPixel = native.GetPixel(sample.X,sample.Y);
                        var parentPixel = expected.GetPixel(selector.Left + closedCombo.Left + sample.X, selector.Top + closedCombo.Top + sample.Y);
                        if (Math.Abs(fieldPixel.R-parentPixel.R)+Math.Abs(fieldPixel.G-parentPixel.G)+Math.Abs(fieldPixel.B-parentPixel.B)>3)
                            throw new InvalidDataException("Closed closedCombo owner-draw left a different background behind its text.");
                        var compositePixel = image.GetPixel(closedCombo.Left+sample.X,closedCombo.Top+sample.Y);
                        if (Math.Abs(compositePixel.R-parentPixel.R)+Math.Abs(compositePixel.G-parentPixel.G)+Math.Abs(compositePixel.B-parentPixel.B)>3)
                            throw new InvalidDataException("Composite selector face has a different surface from its toolbar.");
                    }
                }
            }
        }
        foreach (var label in new[] { "Storage details", "Open clip" })
        {
            var button = Descendants(window).OfType<RoundedButton>().Single(button => button.Text == label);
            if (button.LinkStyle || button.Height < 30) throw new InvalidDataException($"{label} is not a full button.");
        }
        // Combined parent snapshots must retain selector captions/icons even
        // after native child HWNDs print into the same destination HDC.
        using(var image=Paint(toolbar))
        foreach(var selector in toolbar.Controls.OfType<RecordingSelector>())
        {
            var region=selector.CaptionBounds; region.Offset(selector.Location);
            var count=0;
            for(var y=region.Top;y<region.Bottom;y++)for(var x=region.Left;x<region.Right;x++)
            {var color=image.GetPixel(x,y);if(color.R>100&&color.G>100&&color.B>100)count++;}
            if(count<8)throw new InvalidDataException("Printing a native control erased a neighboring selector caption.");
        }
        var root=(Control)typeof(RecorderWindow).GetField("_root",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!.GetValue(window)!;
        var transition=window.Controls.OfType<UiTransition>().Single();
        transition.Prepare(root,loading:true);
        try
        {
            var frame=transition.CaptureFrame()??throw new InvalidDataException("Missing outgoing snapshot.");
            var dashboard=window.Controls.Find("Dashboard",true).Single();
            var buttons=dashboard.Controls.Cast<Control>().SelectMany(c=>c.Controls.Cast<Control>()).OfType<RoundedButton>()
                .Where(b=>b.Visible&&b.Text is "Open clip" or "Storage details");
            foreach(var button in buttons)
            {
                var box=root.RectangleToClient(button.RectangleToScreen(button.ClientRectangle));
                var region=new System.Windows.Int32Rect(box.X+6,box.Y+4,box.Width-12,box.Height-8);
                var pixels=new byte[region.Width*region.Height*4];frame.CopyPixels(region,pixels,region.Width*4,0);
                var count=0;for(var i=0;i<pixels.Length;i+=4)if(pixels[i]>95&&pixels[i+1]>95&&pixels[i+2]>95)count++;
                if(count<12)throw new InvalidDataException($"Transition snapshot hid an overlapping action: {button.Text}.");
            }
        }
        finally{transition.Cancel();}
        using var host = new Panel{Bounds=new Rectangle(250,250,320,170),BackColor=WindowTheme.Shell};
        using var nav = new RoundedButton("Surface check"){NavigationStyle=true,AutoSize=false,Bounds=new Rectangle(10,10,190,48)};
        using var combo = new ModernComboBox{Bounds=new Rectangle(10,80,220,36),DropDownStyle=ComboBoxStyle.DropDownList};
        combo.Items.Add("A selected value");combo.SelectedIndex=0;
        window.Controls.Add(host);host.Controls.AddRange([nav,combo]);host.BringToFront();host.CreateControl();nav.CreateControl();combo.CreateControl();
        try
        {
            using var navImage=Paint(nav);
            foreach(var point in Perimeter(navImage.Size))
            {
                var color=navImage.GetPixel(point.X,point.Y);
                if(color.R<WindowTheme.Shell.R-3||color.G<WindowTheme.Shell.G-3||color.B<WindowTheme.Shell.B-3)
                    throw new InvalidDataException($"Sidebar has a dark native/alpha border at {point}: {color}.");
            }
            using var comboImage=Paint(combo);
            foreach(var point in Perimeter(comboImage.Size))
            {
                var color=comboImage.GetPixel(point.X,point.Y);
                if(color.R>180&&color.G>180&&color.B>180)
                    throw new InvalidDataException($"Combo snapshot contains a classic white frame at {point}.");
            }
        }
        finally{window.Controls.Remove(host);}
        Console.WriteLine("PASS rounded-toolbar outer pixels, borderless sidebar pixels, and native combo snapshot without a classic white frame");
    }
    private static IEnumerable<Control> Descendants(Control parent) => parent.Controls.Cast<Control>().SelectMany(child => new[] { child }.Concat(Descendants(child)));
    private static Bitmap Paint(Control control)
    {var image=new Bitmap(control.Width,control.Height);control.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));return image;}
    private static IEnumerable<Point> Perimeter(Size size)
    {
        for(var x=0;x<size.Width;x++){yield return new Point(x,0);yield return new Point(x,size.Height-1);}
        for(var y=0;y<size.Height;y++){yield return new Point(0,y);yield return new Point(size.Width-1,y);}
    }
}


