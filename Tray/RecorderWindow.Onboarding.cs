using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace InstantReplay.Tray;

internal sealed partial class RecorderWindow
{
    private OnboardingTour? _onboardingTour;
    private SavedClip? _tourSample;
    private string? _tourDirectory;
    private bool _tourChangingPage;

    private sealed record TourStop(Func<Rectangle> Bounds, string Title, string Detail,
        string? ActionLabel = null, Func<Task>? Activate = null, Func<Control>? Prepare = null);

    internal async Task StartOnboardingTourAsync(bool required = false)
    {
        if (IsDisposed || EditorBusy || _onboardingTour is not null || _tourChangingPage) return;
        await ChangeTourPageAsync(async () =>
        {
            await Navigate(_dashboard);
            await _transition.Completion;
            if (IsDisposed || _activePage != _dashboard) return;
            PresentTour(required,
                new(() => _shell!.RectangleToClient(_recordingToolbar!.RectangleToScreen(_recordingToolbar.DeckBounds())),
                    "Replay controls", "Toggle Replay on or off, pick your displays, quality, frame rate, and replay length, or switch on Game Only."),
                Stop(_save, "Save a replay", $"Click Save Clip or press {_context.Shortcut.Name} after a moment you want to keep."),
                Stop(_clipsNav, "Open Clips", "Open Clips to find your saved replays and try a sample clip.", "Open Clips",
                    () => ShowTourLibraryAsync(required)));
        });
    }

    private TourStop Stop(Control target, string title, string detail, string? action = null, Func<Task>? activate = null)
        => new(() => _shell!.RectangleToClient(target.RectangleToScreen(target.ClientRectangle)), title, detail, action, activate);

    private async Task ShowTourLibraryAsync(bool required)
    {
        await ChangeTourPageAsync(async () =>
        {
            _tourDirectory = Directory.CreateTempSubdirectory("BreadClip-Tour-").FullName;
            var path = Path.Combine(_tourDirectory, "Moonlight Dash.mp4");
            using (var stream = typeof(RecorderWindow).Assembly.GetManifestResourceStream("InstantReplay.Tray.Assets.tour-sample.mp4")
                ?? throw new InvalidDataException("The tour sample is missing."))
            using (var file = File.Create(path))
                stream.CopyTo(file);
            var sample = _tourSample = new SavedClip(path, "Moonlight Dash (sample)", DateTime.Now, new FileInfo(path).Length);
            FilterGallery();
            await Navigate(_libraryPage);
            await _transition.Completion;
            if (IsDisposed) return;
            if (_activePage != _libraryPage) throw new InvalidOperationException("Clips did not open.");
            _gallery.Update();
            PresentTour(required,
                new(() => LibraryToolbarBounds(), "Find a clip",
                    "Search by clip name, game, or date, filter by Games or Applications, and switch between Calendar, All, Game, or List views."),
                new(() => SampleBounds(sample), "Open the sample clip", "Click the sample thumbnail to open it in the editor.", "Open sample",
                    () => ShowTourEditorAsync(required, sample)));
        });
    }

    private Rectangle LibraryToolbarBounds()
    {
        var bounds = _shell!.RectangleToClient(_search.RectangleToScreen(_search.ClientRectangle));
        foreach (Control? control in new Control?[] { _gameFilter, _dateView, _gridView, _gameView, _listView })
        {
            if (control is { Visible: true, Width: > 0, Height: > 0 })
                bounds = Rectangle.Union(bounds, _shell.RectangleToClient(control.RectangleToScreen(control.ClientRectangle)));
        }
        return bounds;
    }

    private Rectangle SampleBounds(SavedClip sample)
        => _gallery.VisibleClipBounds(sample) is { } screen
            ? _shell!.RectangleToClient(screen)
            : _shell!.RectangleToClient(_gallery.RectangleToScreen(_gallery.ClientRectangle));

    private async Task ShowTourEditorAsync(bool required, SavedClip sample)
    {
        await ChangeTourPageAsync(async () =>
        {
            OpenClip(sample, _gallery.VisibleClipBounds(sample));
            await PreviewLoad;
            await _transition.Completion;
            if (IsDisposed) return;
            if (_activePage != _editorPage || !ReferenceEquals(_selectedClip, sample))
                throw new InvalidOperationException("The sample editor did not open.");
            PresentTour(required,
                new(() =>
                {
                    var tracks = EnsureEditor().Timeline.CaptureTrackBounds(_shell!);
                    return Rectangle.Union(tracks["ruler"], tracks["video"]);
                }, "Trim the video", "Drag either end of the video track to trim the clip. Move the playhead to check the cut."),
                ToolStop(ClipToolSection.Video, "Video tools", "Crop or reframe the clip. Choose an aspect ratio or draw your own crop."),
                ToolStop(ClipToolSection.Audio, "Audio tools", "Adjust the overall volume and balance or mute individual tracks when the clip has them."),
                ToolStop(ClipToolSection.Captions, "Caption tools", "Add text to the clip, then set when it should appear and disappear."),
                Stop(_saveEditedHeader, "Save edited clip", "Save your edits as a new clip you can find in Clips."),
                Stop(_compressHeader, "Compress Clip", "Choose a target file size, resolution and frame rate to make a smaller copy of your clip."),
                Stop(_quickShare, "Share to Discord", "Quickly compress for Discord, then drag the finished file into your Discord chat."));
        });
    }

    private TourStop ToolStop(ClipToolSection section, string title, string detail)
        => Stop(_inspectorHost, title, detail) with
        {
            Prepare = () =>
            {
                EnsureEditor().SettleSection((int)section);
                return _inspectorHost;
            }
        };

    private async Task ChangeTourPageAsync(Func<Task> navigate)
    {
        if (_tourChangingPage) return;
        _tourChangingPage = true;
        RemoveTourOverlay();
        try { await navigate(); }
        catch (Exception error)
        {
            _context.ReportUiError("tour_page_failed", error);
            if (!IsDisposed)
            {
                await CloseTourAsync(completed: false, required: false);
                MessageBox.Show(this, "The tour couldn’t open this page. You can try again from Help.",
                    "Bread Clip tour", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
        finally { _tourChangingPage = false; }
    }

    private void PresentTour(bool required, params TourStop[] stops)
    {
        var shell = _shell ?? throw new InvalidOperationException("The workspace is unavailable.");
        var snapshot = TransitionSurface.CaptureVisible(shell) ?? CaptureTourSnapshot(shell)
            ?? throw new IOException("Could not capture the tour page.");
        _onboardingTour = new OnboardingTour(shell, snapshot, stops, required, CloseTourAsync, () => CaptureTourSnapshot(shell));
        Controls.Add(_onboardingTour);
        _onboardingTour.Bounds = shell.Bounds;
        _onboardingTour.BringToFront();
        _onboardingTour.Advance(0);
        Resize += TourWindowResized;
    }

    private TransitionSurface? CaptureTourSnapshot(Control shell)
    {
        var snapshot = UiTransition.Snapshot(shell);
        if (snapshot is null || !_sidebar.Visible) return snapshot;
        using var graphics = Graphics.FromImage(snapshot.Image);
        var origin = shell.PointToClient(_sidebar.PointToScreen(Point.Empty));
        graphics.TranslateTransform(origin.X, origin.Y);
        _sidebar.PaintSnapshot(graphics);
        return snapshot;
    }

    private void TourWindowResized(object? sender, EventArgs args)
    {
        if (_onboardingTour is { } tour && WindowState != FormWindowState.Minimized)
            tour.ScheduleSnapshot();
    }

    private void RemoveTourOverlay()
    {
        Resize -= TourWindowResized;
        var tour = _onboardingTour;
        _onboardingTour = null;
        if (tour is null) return;
        Controls.Remove(tour);
        tour.Dispose();
    }

    private async Task CloseTourAsync(bool completed, bool required)
    {
        try { if (completed && required) FirstRunState.CompleteTour(_context.AppDirectory); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, error.Message, "Could not save tour progress", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        RemoveTourOverlay();
        if (_tourSample is not { } sample) return;
        var leavingEditor = ReferenceEquals(_selectedClip, sample);
        _tourSample = null;
        if (leavingEditor) _selectedClip = null;
        FilterGallery();
        if (leavingEditor)
        {
            await Navigate(completed ? _dashboard : _libraryPage);
            await _transition.Completion;
            if (IsDisposed) return;
            _preview.Release();
            UpdateClipActions();
        }
        else UpdateNavigation();
        RemoveTourSample();
    }

    private string TourPreviewPath(SavedClip clip) => ReferenceEquals(clip, _tourSample)
        ? clip.Path : _library.ValidatePath(clip.Path);

    private void RemoveTourSample()
    {
        if (_tourDirectory is not { } directory) return;
        _tourDirectory = null;
        try
        {
            File.Delete(Path.Combine(directory, "Moonlight Dash.mp4"));
            Directory.Delete(directory);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { _context.ReportUiError("tour_cleanup_failed", error); }
    }

    private void DisposeTour()
    {
        RemoveTourOverlay();
        if (_tourDirectory is { } directory && string.Equals(Path.GetDirectoryName(_preview.LoadedPath), directory, StringComparison.OrdinalIgnoreCase))
            _preview.Release();
        RemoveTourSample();
    }

    private sealed class OnboardingTour : Panel
    {
        private readonly Control _shell;
        private TransitionSurface _snapshot;
        private TransitionSurface _blur;
        private readonly TourCanvas _canvas;
        private ClipExpansionRenderer? _renderer;
        private bool _softwareRendering;
        private readonly TourStop[] _stops;
        private readonly bool _required;
        private readonly Func<bool, bool, Task> _close;
        private readonly Func<TransitionSurface?> _captureSnapshot;
        private static readonly Rectangle MascotBounds = new(7, 15, 53, 53);
        private const int BubbleLeft = 81;
        private readonly GlassPanel _card = new() { Padding = new Padding(96, 17, 18, 13) };
        private readonly GlassLabel _title = new() { Height = 30, Dock = DockStyle.Top };
        private readonly GlassLabel _detail = new() { Dock = DockStyle.Fill };
        private readonly RoundedButton _back = new("Back");
        private readonly RoundedButton _next = new("Next", true);
        private readonly RoundedButton _skip = new("Skip tour") { Borderless = true };
        private readonly Font _heading = new(UiFonts.Family, 13, FontStyle.Bold);
        private readonly UiMotion _motion = new();
        private readonly TourSpeech _speech;
        private int _mouth;
        private readonly System.Windows.Forms.Timer _resizeRefresh = new() { Interval = 140 };
        private RectangleF _spot, _camera;
        private TransitionSurface? _oldCard, _newCard;
        private Rectangle _cardFrom, _cardTo;
        private float _blend, _blurAmount = 1;
        private int _index;
        private bool _opening;

        internal OnboardingTour(Control shell, TransitionSurface snapshot,
            TourStop[] stops, bool required, Func<bool, bool, Task> close, Func<TransitionSurface?> captureSnapshot)
        {
            _shell = shell;
            _snapshot = snapshot;
            _blur = CreateBlur(snapshot);
            _stops = stops;
            _close = close;
            _captureSnapshot = captureSnapshot;
            _required = required;
            Name = "OnboardingTour";
            AccessibleName = "Bread Clip tour";
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            _canvas = new TourCanvas(PaintTour) { Dock = DockStyle.Fill, Name = "TourCanvas" };
            Controls.Add(_canvas);
            _speech = new TourSpeech(mouth => { _mouth = mouth; _card.Invalidate(MascotBounds); });
            _title.Font = _heading;
            _resizeRefresh.Tick += (_, _) => { _resizeRefresh.Stop(); RefreshSnapshot(); };
            var actions = new GlassFlow { Dock = DockStyle.Bottom, Height = 50, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
            actions.Controls.AddRange([_next, _back, _skip]);
            _skip.Visible = !required;
            _card.Controls.AddRange([_detail, actions, _title]);
            Controls.Add(_card);
            _card.BringToFront();
            WindowTheme.Apply(_card);
            _card.BackColor = _title.BackColor = _detail.BackColor = actions.BackColor = WindowTheme.Raised;
            _card.Paint += (_, args) =>
            {
                var graphics = args.Graphics;
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                if (args.ClipRectangle.IntersectsWith(MascotBounds))
                    AppBrand.DrawBakingBread(graphics, MascotBounds, 1, _mouth);
                var bubble = new RectangleF(BubbleLeft + .75f, .75f, Math.Max(1, _card.Width - BubbleLeft - 1.5f), Math.Max(1, _card.Height - 1.5f));
                using var outlineShape = WindowTheme.Round(bubble, 15.25f);
                using var pen = new Pen(WindowTheme.Blend(WindowTheme.Raised, WindowTheme.Text, .22), 1.25f);
                graphics.DrawPath(pen, outlineShape);
                using var fillCover = new Pen(WindowTheme.Raised, 2.5f);
                graphics.DrawLine(fillCover, BubbleLeft + .75f, 30f, BubbleLeft + .75f, 48f);
                graphics.DrawLines(pen, [new PointF(BubbleLeft + 1f, 29.5f), new PointF(BubbleLeft - 10f, 40f), new PointF(BubbleLeft + 1f, 48.5f)]);
            };
            _card.SizeChanged += (_, _) =>
            {
                using var shape = WindowTheme.Round(new Rectangle(BubbleLeft, 0, Math.Max(1, _card.Width - BubbleLeft), _card.Height), 16);
                using var tail = new GraphicsPath();
                tail.AddPolygon([new Point(BubbleLeft + 1, 29), new Point(BubbleLeft - 10, 40), new Point(BubbleLeft + 1, 49)]);
                var visible = new Region(shape);
                visible.Union(tail);
                using var mascot = new Bitmap(MascotBounds.Width, MascotBounds.Height);
                using (var graphics = Graphics.FromImage(mascot))
                    AppBrand.DrawBakingBread(graphics, new Rectangle(Point.Empty, mascot.Size), 1);
                for (var y = 0; y < mascot.Height; y++)
                {
                    var start = -1;
                    for (var x = 0; x <= mascot.Width; x++)
                    {
                        if (x < mascot.Width && mascot.GetPixel(x, y).A > 24) { if (start < 0) start = x; }
                        else if (start >= 0)
                        {
                            visible.Union(new Rectangle(MascotBounds.X + start, MascotBounds.Y + y, x - start, 1));
                            start = -1;
                        }
                    }
                }
                var previous = _card.Region;
                _card.Region = visible;
                previous?.Dispose();
            };
            _back.Click += (_, _) => Advance(_index - 1);
            _next.Click += async (_, _) => await NextAsync();
            _skip.Click += async (_, _) => await _close(false, _required);
        }

        private async Task NextAsync()
        {
            if (_opening || _motion.Running && _oldCard is not null) return;
            if (_stops[_index].Activate is { } activate)
            {
                _opening = true;
                try { await activate(); }
                finally { _opening = false; }
            }
            else if (_index == _stops.Length - 1) await _close(true, _required);
            else Advance(_index + 1);
        }

        internal void ScheduleSnapshot()
        {
            _resizeRefresh.Stop();
            _resizeRefresh.Start();
        }

        private void RefreshSnapshot()
        {
            if (!ReplaceSnapshot()) return;
            Bounds = _shell.Bounds;
            _spot = RectangleF.Empty;
            Advance(_index, enter: false);
        }

        private bool ReplaceSnapshot()
        {
            if (_captureSnapshot() is not { } snapshot) return false;
            var blur = CreateBlur(snapshot);
            _snapshot.Dispose();
            _blur.Dispose();
            _snapshot = snapshot;
            _blur = blur;
            _renderer?.Dispose();
            _renderer = null;
            return true;
        }

        internal void Advance(int index, bool enter = true)
        {
            _speech.Stop();
            _motion.Stop();
            DisposeCardFrames();
            var animate = !_spot.IsEmpty && UiMotion.Enabled;
            var reveal = _spot.IsEmpty && enter && UiMotion.Enabled;
            if (animate && _card.Visible) _oldCard = CardFrame();
            _cardFrom = _card.Bounds;
            _index = Math.Clamp(index, 0, _stops.Length - 1);
            var stop = _stops[_index];
            if (stop.Prepare is not null)
            {
                var tools = stop.Prepare();
                if (tools.Width > 0 && tools.Height > 0)
                {
                    using var content = new Bitmap(tools.Width, tools.Height);
                    tools.DrawToBitmap(content, tools.ClientRectangle);
                    using (var graphics = Graphics.FromImage(_snapshot.Image))
                    {
                        var origin = _shell.PointToClient(tools.PointToScreen(Point.Empty));
                        graphics.DrawImageUnscaled(content, origin);
                        graphics.Flush(FlushIntention.Sync);
                    }
                    var blur = CreateBlur(_snapshot);
                    _blur.Dispose();
                    _blur = blur;
                    try { _renderer?.UpdateTourFrames(_blur, _snapshot); }
                    catch (SharpGen.Runtime.SharpGenException) { DisableRenderer(); }
                }
            }
            var to = Rectangle.Intersect(ClientRectangle, Rectangle.Inflate(stop.Bounds(), 5, 5));
            if (to.IsEmpty) to = new Rectangle(8, 8, Math.Max(1, Width - 16), 40);
            var camera = CameraFor(to);
            var from = _spot.IsEmpty ? to : _spot;
            var previous = reveal ? (RectangleF)ClientRectangle : _camera.IsEmpty ? camera : _camera;
            _title.Text = stop.Title;
            _detail.Text = stop.Detail;
            _back.Visible = _index > 0;
            _next.Text = stop.ActionLabel ?? (_index == _stops.Length - 1 ? "Done" : "Next");
            _cardTo = PlaceCard(Project(to, camera));
            _card.Bounds = _cardTo;
            if (_oldCard is not null)
            {
                _newCard = CardFrame();
                _card.Hide();
            }
            if (animate || reveal) PrepareRenderer();
            _motion.Start(reveal ? 230 : 380, t =>
            {
                _blend = (float)t;
                _blurAmount = reveal ? _blend : 1;
                _spot = Mix(from, to, _blend);
                _camera = Mix(previous, camera, _blend);
                _canvas.Invalidate();
            }, () =>
            {
                DisposeCardFrames();
                _card.Show();
                _next.Focus();
                if (enter && UiFrameClock.Foreground) _speech.Speak(_index);
                _canvas.Invalidate();
            }, easing: t => t * t * (3 - 2 * t), interactive: true, highRefresh: true);
        }

        private static TransitionSurface CreateBlur(TransitionSurface snapshot)
        {
            using var bitmap = UpdateBackdrop.Blur(snapshot.Image, radius: 8);
            var surface = new TransitionSurface(bitmap.Width, bitmap.Height);
            using var graphics = Graphics.FromImage(surface.Image);
            graphics.DrawImageUnscaled(bitmap, 0, 0);
            using var dim = new SolidBrush(Color.FromArgb(82, Color.Black));
            graphics.FillRectangle(dim, 0, 0, surface.Width, surface.Height);
            graphics.Flush(FlushIntention.Sync);
            return surface;
        }

        private void PrepareRenderer()
        {
            if (_softwareRendering) return;
            try
            {
                if (_renderer is null)
                {
                    _renderer = new ClipExpansionRenderer(_canvas.Handle);
                    _renderer.SetTourFrames(_blur, _snapshot);
                }
                _renderer.SetTourCards(_oldCard, _newCard);
            }
            catch (Exception error) when (error is SharpGen.Runtime.SharpGenException or System.Runtime.InteropServices.ExternalException)
            {
                DisableRenderer();
            }
        }

        private void DisableRenderer()
        {
            _renderer?.Dispose();
            _renderer = null;
            _softwareRendering = true;
        }

        private TransitionSurface CardFrame()
        {
            using var opaque = new Bitmap(_card.Width, _card.Height, PixelFormat.Format32bppRgb);
            _card.DrawToBitmap(opaque, new Rectangle(Point.Empty, opaque.Size));
            var frame = new TransitionSurface(opaque.Width, opaque.Height, premultipliedAlpha: true);
            using var graphics = Graphics.FromImage(frame.Image);
            graphics.Clear(Color.Transparent);
            if (_card.Region is { } region) graphics.SetClip(region, CombineMode.Replace);
            graphics.DrawImageUnscaled(opaque, 0, 0);
            graphics.Flush(FlushIntention.Sync);
            return frame;
        }

        private void DisposeCardFrames()
        {
            _renderer?.SetTourCards(null, null);
            _oldCard?.Dispose(); _oldCard = null;
            _newCard?.Dispose(); _newCard = null;
        }

        private RectangleF CameraFor(Rectangle target)
        {
            if (!UiMotion.Enabled) return ClientRectangle;
            var zoom = Math.Min(1.07f, Math.Min(Width / (target.Width + 12f), Height / (target.Height + 12f)));
            zoom = Math.Max(1, zoom);
            var w = Width / zoom;
            var h = Height / zoom;
            return new(Math.Clamp(target.Left + target.Width / 2f - w / 2, 0, Width - w),
                Math.Clamp(target.Top + target.Height / 2f - h / 2, 0, Height - h), w, h);
        }

        private RectangleF Project(RectangleF target, RectangleF camera)
        {
            var scale = Width / camera.Width;
            return new((target.X - camera.X) * scale, (target.Y - camera.Y) * scale, target.Width * scale, target.Height * scale);
        }

        private Rectangle PlaceCard(RectangleF focus)
        {
            var to = Rectangle.Ceiling(focus);
            var width = Math.Min(515, Math.Max(1, Width - 24));
            var height = Math.Min(174, Math.Max(1, Height - 24));
            var x = Math.Clamp(to.Left, 12, Math.Max(12, Width - width - 12));
            var below = to.Bottom + 14;
            var y = below + height <= Height ? below : Math.Max(12, to.Top - height - 14);
            if (y + height > to.Top && to.Right + width + 14 <= Width)
            {
                x = to.Right + 14;
                y = Math.Clamp(to.Top, 12, Math.Max(12, Height - height - 12));
            }
            return new(x, y, width, height);
        }

        private static RectangleF Mix(RectangleF from, RectangleF to, float t)
            => new(from.X + (to.X - from.X) * t, from.Y + (to.Y - from.Y) * t,
                from.Width + (to.Width - from.Width) * t, from.Height + (to.Height - from.Height) * t);

        protected override async void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button == MouseButtons.Left && !_camera.IsEmpty && _stops[_index].Activate is not null &&
                Project(_spot, _camera).Contains(e.Location))
                await NextAsync();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Cursor = !_camera.IsEmpty && _stops[_index].Activate is not null && Project(_spot, _camera).Contains(e.Location)
                ? Cursors.Hand : Cursors.Default;
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keyData)
        {
            if (keyData == Keys.Escape) { if (!_required) _ = _close(false, false); return true; }
            return base.ProcessCmdKey(ref message, keyData);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        private void PaintTour(Graphics destination)
        {
            if (_camera.IsEmpty) return;
            var focus = Project(_spot, _camera);
            var frameBounds = _oldCard is not null && _newCard is not null ? Mix(_cardFrom, _cardTo, _blend) : RectangleF.Empty;
            if (_renderer is not null && _motion.Running)
            {
                if (_renderer.DrawTour(_camera, _spot, focus, frameBounds, _blend, _blurAmount)) return;
                DisableRenderer();
            }
            using var buffer = BufferedGraphicsManager.Current.Allocate(destination, ClientRectangle);
            var graphics = buffer.Graphics;
            graphics.InterpolationMode = InterpolationMode.Bilinear;
            var ratioX = _blur.Width / (float)_snapshot.Width;
            var ratioY = _blur.Height / (float)_snapshot.Height;
            var blurredSource = new RectangleF(_camera.X * ratioX, _camera.Y * ratioY,
                _camera.Width * ratioX, _camera.Height * ratioY);
            if (_blurAmount < 1)
            {
                graphics.DrawImage(_snapshot.Image, ClientRectangle, _camera, GraphicsUnit.Pixel);
                using var alpha = new ImageAttributes();
                alpha.SetColorMatrix(new ColorMatrix { Matrix33 = _blurAmount });
                graphics.DrawImage(_blur.Image, ClientRectangle, blurredSource.X, blurredSource.Y,
                    blurredSource.Width, blurredSource.Height, GraphicsUnit.Pixel, alpha);
            }
            else graphics.DrawImage(_blur.Image, ClientRectangle, blurredSource, GraphicsUnit.Pixel);

            using var outline = WindowTheme.Round(focus, 12);
            var state = graphics.Save();
            graphics.SetClip(outline);
            var source = Rectangle.Intersect(Rectangle.Ceiling(_spot), new Rectangle(0, 0, _snapshot.Width, _snapshot.Height));
            if (!source.IsEmpty)
                graphics.DrawImage(_snapshot.Image, Rectangle.Round(Project(source, _camera)), source, GraphicsUnit.Pixel);
            graphics.Restore(state);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var stroke = new Pen(Color.FromArgb((int)(_blurAmount * 255), WindowTheme.AccentHover), 1.5f);
            graphics.DrawPath(stroke, outline);
            if (_oldCard is not null && _newCard is not null)
            {
                var card = Rectangle.Round(frameBounds);
                using var cardShape = WindowTheme.Round(card, 12);
                var cardState = graphics.Save();
                graphics.SetClip(cardShape);
                var incoming = _blend >= .5f;
                var frame = incoming ? _newCard : _oldCard;
                using var opacity = new ImageAttributes();
                opacity.SetColorMatrix(new ColorMatrix { Matrix33 = incoming ? 2 * _blend - 1 : 1 - 2 * _blend });
                graphics.DrawImage(frame.Image, card, 0, 0, frame.Width, frame.Height, GraphicsUnit.Pixel, opacity);
                graphics.Restore(cardState);
            }
            buffer.Render();
        }

        private sealed class TourCanvas(Action<Graphics> paint) : Control
        {
            protected override void OnPaintBackground(PaintEventArgs e) { }
            protected override void OnPaint(PaintEventArgs e) => paint(e.Graphics);
            protected override void WndProc(ref Message message)
            {
                if (message.Msg == 0x84) { message.Result = -1; return; } // HTTRANSPARENT
                base.WndProc(ref message);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _speech.Dispose(); DisposeCardFrames(); _renderer?.Dispose(); _resizeRefresh.Dispose(); _motion.Dispose(); _blur.Dispose(); _snapshot.Dispose(); _heading.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
