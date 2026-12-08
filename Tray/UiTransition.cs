using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms.Integration;
using Wpf = System.Windows;
using Media = System.Windows.Media;
using Imaging = System.Windows.Media.Imaging;

namespace InstantReplay.Tray;

// Opaque snapshots use the controls' native frame clock. An owned HWND covers
// ElementHost video without WPF's background animation throttle during gaming.
internal sealed class UiTransition : Control
{
    private TransitionCover? _cover;
    private Form? _owner;
    private Control? _content;
    private int _version, _direction, _headerHeight;
    private bool _entering, _revealing;
    private NavigationMotion _kind;
    private Rectangle? _clipOrigin;
    private IReadOnlyList<ToolDisclosureItem>? _pendingTools;
    private TaskCompletionSource? _finished;
    private long _preparedAt, _startedAt;
    private ThreadPriority? _priorityBeforeMotion;
    private readonly List<CoveredControl> _covered = [];
    private readonly System.Windows.Forms.Timer _watchdog = new() { Interval = 100 };
    internal event EventHandler? FramePresented;
    internal long AnimationId => _startedAt;
    internal double ReadyMilliseconds { get; private set; }
    internal double BeforeCaptureMilliseconds { get; private set; }
    internal double CoverCommitMilliseconds { get; private set; }
    internal double AnimationMilliseconds { get; private set; }
    internal double SnapshotMilliseconds { get; private set; }
    internal bool AcceleratedExpansion => _cover?.AcceleratedExpansion == true;
    internal double MaximumPaintMilliseconds => _cover?.MaximumPaintMilliseconds ?? 0;
    internal int CoveredControlCount => _covered.Count;
    internal Task Completion => _finished?.Task ?? Task.CompletedTask;
    internal bool Entering => _entering;
    internal bool CoversNativeVideo => _cover?.Visible == true;
    internal bool Animating => _cover?.Animating == true;
    internal double? LivePageOpacity => _cover is { LiveReveal: true } cover ? cover.Opacity : null;
    internal int CompletedAnimations { get; private set; }
    internal string? LastCancellationReason { get; private set; }
    internal NavigationMotion Kind => _kind;
    internal int Direction => _direction;
    internal Rectangle CoveredBounds => _cover?.Bounds ?? Rectangle.Empty;
    internal double? SidebarEdge => _kind == NavigationMotion.Sidebar ? _cover?.PanelEdge : null;
    internal IReadOnlyDictionary<string,Rectangle>? ToolBounds=>_cover?.ToolBounds??_pendingTools?.ToDictionary(t=>t.Key,t=>t.Before);
    internal double? TimelineSplit => _kind == NavigationMotion.Timeline ? _cover?.PanelExtent : null;
    internal double? InspectorWidth => _kind == NavigationMotion.Inspector ? _cover?.PanelExtent : null;
    internal double? ToggleLeft => _cover?.ToggleLeft;
    internal double? ToggleTop => _cover?.ToggleTop;
    internal double? ToggleAngle => _cover?.ToggleAngle;
    internal string? ToggleGlyph=>_cover?.ToggleGlyph;
    internal CursorGeometry? TimelineCursorBounds=>_cover?.CurrentCursor;
    internal TimelinePreview? TimelinePreviewBounds=>_cover?.CurrentPreview;
    internal Rectangle? InspectorShareBounds=>_cover?.InspectorShareBounds;
    internal double? InspectorContentOpacity=>_cover?.InspectorContentOpacity;
    internal int? InspectorRailWidth=>_cover?.InspectorRailWidth;
    internal Rectangle? InspectorTimelineBounds=>_cover?.InspectorTimelineBounds;
    internal Rectangle? InspectorFrameBounds=>_cover?.InspectorFrameBounds;
    internal IReadOnlyList<Rectangle>? InspectorIconBounds=>_cover?.InspectorIconBounds;
    internal double? PageOffset => _cover?.PageOffset;
    internal RectangleF? PageBounds=>_cover?.PageBounds;
    internal RectangleF? ClipExpansionBounds => _cover?.ClipExpansionBounds;
    internal RectangleF? MovingContentBounds => _cover?.ContentBounds;
    internal RectangleF? MovingPanelBounds => _cover?.PanelBounds;
    internal IReadOnlyList<RectangleF>? SidebarClipCardBounds => _cover?.ClipCardBounds;
    internal IReadOnlyList<SidebarClipCardFrame>? SidebarClipCards => _cover?.CurrentClipCards;
    internal RectangleF? SidebarClipViewportBounds => _cover?.CurrentClipViewport;
    internal IReadOnlyList<RectangleF>? SidebarDockStripBounds => _cover?.CurrentDockStripBounds;
    internal IReadOnlyList<bool>? SidebarDockStripSnapshotsBefore => _cover?.CurrentDockStripSnapshotsBefore;
    internal UiTransition()
    {
        Visible = false; TabStop = false; Name = "PageTransition";
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        _watchdog.Tick += (_, _) => { if (_revealing && Stopwatch.GetElapsedTime(_startedAt).TotalSeconds > 2) Cancel("watchdog"); };
    }
    [DllImport("user32.dll")] private static extern bool PrintWindow(nint window, nint dc, uint flags);
    [DllImport("user32.dll")] private static extern bool RedrawWindow(nint window, nint rectangle, nint region, uint flags);
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();
    [DllImport("dwmapi.dll")] private static extern int DwmFlush();
    internal static TransitionSurface? Snapshot(Control target,bool includeWindowFrame=false,bool hideTimelineCursor=false,bool includeVideo=true)
    {
        if (!target.IsHandleCreated || !target.Visible || target.Width < 1 || target.Height < 1 || (long)target.Width * target.Height > 16_777_216) return null;
        var surface = new TransitionSurface(target.Width,target.Height);
        surface.Image.SetResolution(target.DeviceDpi, target.DeviceDpi);
        try
        {
            FinishText(target);
            using (var graphics = Graphics.FromImage(surface.Image)) { graphics.Clear(WindowTheme.Background); graphics.Flush(FlushIntention.Sync); }
            if (!PrintWindow(target.Handle,surface.Dc,includeWindowFrame?2u:3u)) { surface.Dispose(); return null; }
            GdiFlush();
            using (var graphics = Graphics.FromImage(surface.Image))
            {
                if(includeWindowFrame){var origin=target.PointToScreen(Point.Empty);graphics.TranslateTransform(origin.X-target.Left,origin.Y-target.Top);}
                if(includeVideo)CompositeVideo(target,target,graphics);
                if(hideTimelineCursor)CompositeTimelines(target,target,graphics);
                graphics.Flush(FlushIntention.Sync);
            }
            return surface;
        }
        catch { surface.Dispose(); throw; }
    }

    internal static TransitionSurface? NativeSnapshot(Control target)
    {
        if(!target.Visible||target.Width<1||target.Height<1||(long)target.Width*target.Height>16_777_216)return null;
        var surface=new TransitionSurface(target.Width,target.Height);
        surface.Image.SetResolution(target.DeviceDpi, target.DeviceDpi);
        try
        {
            FinishText(target);
            target.DrawToBitmap(surface.Image,new Rectangle(Point.Empty,target.Size));
            using var graphics=Graphics.FromImage(surface.Image);
            CompositeNumbers(target,target,graphics);
            return surface;
        }
        catch{surface.Dispose();throw;}
    }

    private static void CompositeNumbers(Control root,Control control,Graphics graphics)
    {
        if(!control.Visible)return;
        if(control is ModernNumberBox number)
        {
            var state=graphics.Save();
            for(Control? ancestor=number;ancestor is not null;ancestor=ancestor.Parent)
            {
                var offset=root.PointToClient(ancestor.PointToScreen(Point.Empty));
                graphics.SetClip(new Rectangle(offset,ancestor.ClientSize),CombineMode.Intersect);
                if(ancestor==root)break;
            }
            var location=root.PointToClient(number.PointToScreen(Point.Empty));
            graphics.TranslateTransform(location.X,location.Y);number.PaintSnapshot(graphics);graphics.Restore(state);
            return;
        }
        foreach(Control child in control.Controls)CompositeNumbers(root,child,graphics);
    }

    // Cursor suppression belongs only to this offscreen paint, never the live HWND.
    private static void CompositeTimelines(Control root,Control control,Graphics graphics)
    {
        if(!control.Visible)return;
        if(control is WaveformTimeline timeline)
        {
            var state=graphics.Save();
            for(var ancestor=(Control?)timeline;ancestor is not null;ancestor=ancestor.Parent)
            {
                var offset=root.PointToClient(ancestor.PointToScreen(Point.Empty));
                graphics.SetClip(new Rectangle(offset,ancestor.ClientSize),CombineMode.Intersect);
                if(ancestor==root)break;
            }
            var location=root.PointToClient(timeline.PointToScreen(Point.Empty));
            graphics.TranslateTransform(location.X,location.Y);
            timeline.PaintAtSize(graphics,timeline.ClientSize,hideCursor:true);
            graphics.Restore(state);return;
        }
        foreach(Control child in control.Controls)CompositeTimelines(root,child,graphics);
    }
    private static void CompositeVideo(Control root, Control control, Graphics graphics)
    {
        if (!control.Visible) return;
        if (control is ElementHost { Child: { } visual } host && host.Width > 0 && host.Height > 0)
        {
            if (visual is Wpf.FrameworkElement element) element.UpdateLayout();
            var frame = new Imaging.RenderTargetBitmap(host.Width, host.Height, host.DeviceDpi, host.DeviceDpi, Media.PixelFormats.Pbgra32); frame.Render(visual);
            using var image = new Bitmap(host.Width, host.Height, PixelFormat.Format32bppPArgb);
            var pixels = image.LockBits(new Rectangle(Point.Empty, image.Size), ImageLockMode.WriteOnly, image.PixelFormat);
            try { frame.CopyPixels(Wpf.Int32Rect.Empty, pixels.Scan0, pixels.Stride * image.Height, pixels.Stride); } finally { image.UnlockBits(pixels); }
            var state=graphics.Save();
            for(var ancestor=(Control?)host;ancestor is not null;ancestor=ancestor.Parent)
            {
                if(ancestor.Region is{} region)
                {
                    using var clip=region.Clone();var offset=root.PointToClient(ancestor.PointToScreen(Point.Empty));
                    clip.Translate(offset.X,offset.Y);graphics.SetClip(clip,CombineMode.Intersect);
                }
                if(ancestor==root)break;
            }
            graphics.DrawImageUnscaled(image, root.PointToClient(host.PointToScreen(Point.Empty)));graphics.Restore(state);return;
        }
        foreach (Control child in control.Controls) CompositeVideo(root, child, graphics);
    }
    private static void FinishText(Control control)
    {
        if (!control.Visible) return;
        if (control is GlassLabel label) label.FinishTextTransition();
        if (control is RoundedButton button) button.FinishStateTransition();
        if (control is ModernComboBox combo) combo.FinishSelectionTransition();
        foreach (Control child in control.Controls) FinishText(child);
    }
    internal bool Covers(Control control) => _cover is { Visible: true } cover && cover.Bounds.IntersectsWith(control.RectangleToScreen(control.ClientRectangle));
    internal int Prepare(Control content, bool loading = false, bool backwards = false, bool layoutOnly = false, NavigationMotion kind = NavigationMotion.Page, int headerHeight = 0, Rectangle? origin = null, bool freezePainting = false,CursorGeometry? cursor=null)
    {
        var started = Stopwatch.GetTimestamp();
        var live = _cover is { LiveReveal: true };
        TransitionSurface? interrupted = null;
        if (CoversNativeVideo && _content == content && _cover!.Size == content.Size)
            interrupted = live ? TransitionSurface.CaptureVisible(content, _cover.Handle) :
                _cover.CaptureSurface(hideCursor:kind==NavigationMotion.Timeline);
        else if (CoversNativeVideo && kind == NavigationMotion.Page && content.IsHandleCreated && content.Visible)
            interrupted = TransitionSurface.CaptureVisible(content);
        if (live && interrupted is null) _cover!.Hide();
        Detach();
        if (!UiMotion.Enabled) { interrupted?.Dispose(); Cancel(); return 0; }
        // A brief interactive priority boost also covers snapshot/layout work.
        // Restore it on every finish/cancel; idle recording threads are untouched.
        if (Thread.CurrentThread.Priority < ThreadPriority.AboveNormal)
        { _priorityBeforeMotion = Thread.CurrentThread.Priority; Thread.CurrentThread.Priority = ThreadPriority.AboveNormal; }
        var captureAt = Stopwatch.GetTimestamp();
        var before = interrupted ?? (kind is NavigationMotion.Disclosure or NavigationMotion.ToolPage?NativeSnapshot(content):kind==NavigationMotion.Inspector?TransitionSurface.CaptureVisible(content)??Snapshot(content,hideTimelineCursor:true):kind==NavigationMotion.Timeline?TransitionSurface.CaptureVisible(content)??Snapshot(content,hideTimelineCursor:true):TransitionSurface.CaptureVisible(content)??Snapshot(content));
        BeforeCaptureMilliseconds = Stopwatch.GetElapsedTime(captureAt).TotalMilliseconds;
        if (before is null || content.FindForm() is not { } owner) { before?.Dispose(); Cancel(); return 0; }
        using (var picture = Graphics.FromImage(before.Image)) { SelectionGlide.Settle(picture, content); picture.Flush(FlushIntention.Sync); }
        _preparedAt = started; _owner = owner; _content = content; _kind = layoutOnly ? NavigationMotion.Layout : kind; _headerHeight = headerHeight; _direction = backwards ? -1 : 1;
        var clipped = origin is { } bounds ? Rectangle.Intersect(bounds, content.ClientRectangle) : Rectangle.Empty;
        _clipOrigin = kind is NavigationMotion.OpenClip or NavigationMotion.CloseClip && clipped.Width > 0 && clipped.Height > 0 ? clipped : null;
        _owner.LocationChanged += FollowOwner; _content.SizeChanged += ContentResized;
        var coverAt = Stopwatch.GetTimestamp();
        _cover ??= new TransitionCover(); if (_cover.TopMost != owner.TopMost) _cover.TopMost = owner.TopMost; _cover.SetBefore(before,cursor); _cover.Bounds = content.RectangleToScreen(content.ClientRectangle);_cover.Canvas=content;
        if (!_cover.Visible) _cover.Show(owner);
        SelectionGlide.Raise();
        _cover.Update(); // Commit the drawn cover before changing native layout.
        GdiFlush(); CoverCommitMilliseconds = Stopwatch.GetElapsedTime(coverAt).TotalMilliseconds;
        if (freezePainting) PauseCoveredPainting(content);
        _finished = new(TaskCreationOptions.RunContinuationsAsynchronously); var version = _version;
        FramePresented?.Invoke(this,EventArgs.Empty);
        if (loading) _ = ShowLoadingHintAsync(version);
        return version;
    }
    internal void SetClipOrigin(int version, Rectangle? origin)
    {
        if (version == 0 || version != _version || _content is null) return;
        var clipped = origin is {} bounds ? Rectangle.Intersect(bounds,_content.ClientRectangle) : Rectangle.Empty;
        _clipOrigin = clipped.Width > 0 && clipped.Height > 0 ? clipped : null;
    }
    internal void WarmUp() { if (UiMotion.Enabled) { _cover ??= new TransitionCover(); _cover.WarmUpRenderer(); } }
    private async Task ShowLoadingHintAsync(int version)
    { await Task.Delay(MotionTokens.LoadingHintMs); if (!IsDisposed && version == _version && !_revealing) _cover?.ShowLoadingHint(); }
    internal Task<bool> WaitForExitAsync(int version) => Task.FromResult(version == 0 || version == _version && _content is not null && !IsDisposed);
    internal async Task RevealAsync(Control content, int version, PanelSlide? sidebar = null, int headerHeight = 0,IReadOnlyList<ToolDisclosureItem>? tools=null, bool settleNativeVideo=false, Action? commitAfterMotion=null,Rectangle? clipViewport=null,Action? motionStarted=null)
    {
        if (version == 0) { motionStarted?.Invoke();commitAfterMotion?.Invoke(); return; }
        if (version != _version || IsDisposed) return;
        if (_revealing) { await Completion; return; }
        _revealing = true;_pendingTools=tools;
        // Drain the layout commit queued by TableLayout's SizeChanged pass
        // before capturing or timing movement; don't reflow halfway through it.
        await Task.Yield();
        if (version != _version || IsDisposed) return;
        content.PerformLayout();
        if (version != _version || IsDisposed) return;
        if (!content.Visible) { Cancel(); return; }
        if (_kind == NavigationMotion.CloseClip && _clipOrigin is null)
        {
            foreach (var control in _covered) control.ReleaseHandle();
            _covered.Clear();
            // The new controls already queue their layout paints. Keep the
            // cover opaque while the first queued frame reaches the compositor.
            content.Invalidate(true);
            _entering = true;
            _startedAt = Stopwatch.GetTimestamp();
            ReadyMilliseconds = Stopwatch.GetElapsedTime(_preparedAt, _startedAt).TotalMilliseconds;
            SnapshotMilliseconds = 0;
            var liveFinished = _finished!;
            motionStarted?.Invoke();
            var viewport = content.RectangleToScreen(content.ClientRectangle);
            _cover!.BeginLive(viewport, _kind == NavigationMotion.ToolPage ? _direction : 0,
                _kind == NavigationMotion.ToolPage ? 195 : 240,
                () => FramePresented?.Invoke(this, EventArgs.Empty), () =>
                {
                    if (version != _version || IsDisposed) return;
                    commitAfterMotion?.Invoke();
                    AnimationMilliseconds = Stopwatch.GetElapsedTime(_startedAt).TotalMilliseconds;
                    CompletedAnimations++;
                    Cancel(redraw: false);
                });
            await liveFinished.Task;
            return;
        }
        if (_kind == NavigationMotion.OpenClip)
        {
            // Commit the destination's native child surfaces beneath the opaque
            // cover before capturing it, including areas vacated by the editor.
            foreach (var control in _covered) control.ReleaseHandle();
            _covered.Clear();
            RedrawWindow(content.Handle, 0, 0, 0x0185);
            GdiFlush();
        }
        var captured=Stopwatch.GetTimestamp();
        TransitionSurface? after;
        if (_kind == NavigationMotion.Sidebar) AccentPerimeter.Pause();
        AccentPerimeter.SuppressDock=sidebar?.DockBorders?.Any(border=>!border.After.IsEmpty)==true;
        try
        {
            after=_kind is NavigationMotion.Disclosure or NavigationMotion.ToolPage?NativeSnapshot(content):
                Snapshot(content,hideTimelineCursor:_kind==NavigationMotion.Timeline,
                    includeVideo:_kind is not (NavigationMotion.Inspector or NavigationMotion.Timeline or NavigationMotion.CloseClip));
        }
        finally { AccentPerimeter.SuppressDock=false; }
        SnapshotMilliseconds=Stopwatch.GetElapsedTime(captured).TotalMilliseconds;
        if (after is null) { Cancel(); return; }
        if (_kind == NavigationMotion.Sidebar && sidebar?.ClipCards is { Count: > 0 } cards)
            sidebar = sidebar.Value with { ClipCards = PrepareSidebarCards(after, cards, sidebar.Value.ClipViewport?.After) };
        _entering = true; _startedAt = Stopwatch.GetTimestamp(); ReadyMilliseconds = Stopwatch.GetElapsedTime(_preparedAt, _startedAt).TotalMilliseconds;
        _watchdog.Start(); var finished = _finished!;
        if (_covered.Count == 0) PauseCoveredPainting(content);
        motionStarted?.Invoke();
        _cover!.Begin(after, _kind, _direction, sidebar, tools, Math.Min(_headerHeight, headerHeight), _clipOrigin, () => FramePresented?.Invoke(this, EventArgs.Empty), () =>
        {
            if (version != _version || IsDisposed) return;
            commitAfterMotion?.Invoke();
            if(settleNativeVideo) { _ = FinishNativePresentationAsync(version,content); return; }
            AnimationMilliseconds = Stopwatch.GetElapsedTime(_startedAt).TotalMilliseconds;
            CompletedAnimations++; Cancel();
        },clipViewport);
        await finished.Task;
    }
    private static Bitmap CopySidebarRegion(Bitmap source, Rectangle bounds)
    {
        var copy = new Bitmap(Math.Max(1, bounds.Width), Math.Max(1, bounds.Height), PixelFormat.Format32bppPArgb);
        using var graphics = Graphics.FromImage(copy);
        graphics.CompositingMode = CompositingMode.SourceCopy;
        var clipped = Rectangle.Intersect(new Rectangle(Point.Empty, source.Size), bounds);
        if (clipped.Width > 0 && clipped.Height > 0)
            graphics.DrawImage(source, new Rectangle(clipped.X - bounds.X, clipped.Y - bounds.Y, clipped.Width, clipped.Height), clipped, GraphicsUnit.Pixel);
        return copy;
    }
    private static SidebarClipCard[] PrepareSidebarCards(TransitionSurface snapshot, IReadOnlyList<SidebarClipCard> cards, Rectangle? gallery)
    {
        // Cards continue below the gallery. Clearing them there would erase the status bar.
        var viewport = Rectangle.Intersect(new Rectangle(Point.Empty, snapshot.Image.Size), gallery ?? new Rectangle(Point.Empty, snapshot.Image.Size));
        var prepared = new List<SidebarClipCard>(cards.Count);
        try
        {
            foreach (var card in cards)
            {
                Bitmap? cardImage = CopySidebarRegion(snapshot.Image, card.After);
                Bitmap? footerImage = null;
                try
                {
                    using (var graphics = Graphics.FromImage(cardImage))
                    using (var transparent = new SolidBrush(Color.Transparent))
                    {
                        graphics.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                        var preview = RectangleF.Inflate(new RectangleF(card.PreviewAfter.X - card.After.X,
                            card.PreviewAfter.Y - card.After.Y, card.PreviewAfter.Width, card.PreviewAfter.Height), 2, 2);
                        using (var mask = WindowTheme.Round(preview, card.PreviewRadius + 2)) graphics.FillPath(transparent, mask);
                        if (!card.FooterAfter.IsEmpty)
                        {
                            var footer = card.FooterAfter;
                            footer.Offset(-card.After.X, -card.After.Y);
                            graphics.FillRectangle(transparent, footer);
                        }
                        if (card.UnreadOverlay is not null)
                        {
                            var badge = card.UnreadLayout(1);
                            badge.Offset(-card.After.X, -card.After.Y);
                            badge.Inflate(2, 2);
                            using var mask = WindowTheme.Round(badge, UiScale.Radius(4) + 2);
                            graphics.FillPath(transparent, mask);
                        }
                    }
                    footerImage = card.FooterAfter.IsEmpty ? null : CopySidebarRegion(snapshot.Image, card.FooterAfter);
                    prepared.Add(card with { CardImage = cardImage, FooterImage = footerImage });
                    cardImage = null;
                    footerImage = null;
                }
                finally { cardImage?.Dispose(); footerImage?.Dispose(); }
            }
            using var clear = Graphics.FromImage(snapshot.Image);
            clear.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
            using var background = new SolidBrush(WindowTheme.Background);
            foreach (var card in prepared)
            {
                var bounds = card.UnreadOverlay is null ? card.After : Rectangle.Union(card.After, Rectangle.Ceiling(card.UnreadLayout(1)));
                bounds.Inflate(3, 3);
                bounds = Rectangle.Intersect(viewport, bounds);
                if (bounds.Width > 0 && bounds.Height > 0) clear.FillRectangle(background, bounds);
            }
            clear.Flush(System.Drawing.Drawing2D.FlushIntention.Sync);
            GdiFlush();
            return prepared.ToArray();
        }
        catch
        {
            foreach (var card in prepared) { card.CardImage?.Dispose(); card.FooterImage?.Dispose(); }
            throw;
        }
    }
    private async Task FinishNativePresentationAsync(int version,Control content)
    {
        var prepared=false;
        try
        {
            foreach(var control in _covered)control.ReleaseHandle();_covered.Clear();
            RedrawWindow(content.Handle,0,0,0x0185);GdiFlush();
            // A GDI redraw does not present an ElementHost/MediaElement frame.
            // Keep the opaque final snapshot up until WPF and DWM have committed.
            var render=Wpf.Threading.Dispatcher.CurrentDispatcher.InvokeAsync(()=>{},Wpf.Threading.DispatcherPriority.ContextIdle);
            await render.Task.WaitAsync(TimeSpan.FromMilliseconds(120));
            // Let native/WPF work continue while the compositor presents the
            // prepared frame. Do not invalidate it again when removing the cover.
            await Task.Run(()=>{DwmFlush();DwmFlush();});
            prepared=true;
            if(version==_version&&!IsDisposed)FramePresented?.Invoke(this,EventArgs.Empty);
        }
        catch(Exception error)when(error is TimeoutException or OperationCanceledException or InvalidOperationException or ExternalException) { }
        finally
        {
            if(version==_version&&!IsDisposed){DwmFlush();AnimationMilliseconds=Stopwatch.GetElapsedTime(_startedAt).TotalMilliseconds;CompletedAnimations++;Cancel(redraw:!prepared);}
        }
    }
    private void Detach()
    {
        foreach (var control in _covered) control.ReleaseHandle();
        _covered.Clear();
        if (_priorityBeforeMotion is { } priority) { _priorityBeforeMotion = null; Thread.CurrentThread.Priority = priority; }
        AccentPerimeter.Resume();
        _version++; _finished?.TrySetResult(); _finished = null;
        if (_owner is not null) _owner.LocationChanged -= FollowOwner;
        if (_content is not null) _content.SizeChanged -= ContentResized;
        _watchdog.Stop(); _owner = null; _content = null; _pendingTools=null; _entering = _revealing = false;
    }
    internal void Cancel([System.Runtime.CompilerServices.CallerMemberName] string reason = "",bool redraw=true)
    {
        LastCancellationReason = reason; var content = _content; Detach();
        if (redraw&&content is { IsDisposed: false, IsHandleCreated: true, Visible: true })
        { RedrawWindow(content.Handle, 0, 0, 0x0185); GdiFlush(); }
        _cover?.Hide(); _cover?.Clear(); Visible = false;
    }
    internal void ResetPalette() { Cancel(); _cover?.Dispose(); _cover = null; }
    private void FollowOwner(object? sender, EventArgs args) { if (_cover is not null && _content is not null) _cover.Location = _content.PointToScreen(Point.Empty); }
    private void ContentResized(object? sender, EventArgs args) => Cancel();
    internal static Imaging.BitmapSource Raster(Bitmap bitmap)
    {
        var row=checked(bitmap.Width*4); var bytes=new byte[checked(row*bitmap.Height)];
        var pixels=bitmap.LockBits(new Rectangle(Point.Empty,bitmap.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
        try { for(var y=0;y<bitmap.Height;y++)Marshal.Copy(pixels.Scan0+y*pixels.Stride,bytes,y*row,row); }
        finally { bitmap.UnlockBits(pixels); }
        var source=Imaging.BitmapSource.Create(bitmap.Width,bitmap.Height,96,96,Media.PixelFormats.Bgr32,null,bytes,row); source.Freeze(); return source;
    }

    internal Imaging.BitmapSource? CaptureFrame() { if (_cover is null) return null; using var bitmap = _cover.CaptureBitmap(); return Raster(bitmap); }
    internal Imaging.BitmapSource? CaptureDestination() => _cover?.Destination is { } bitmap ? Raster(bitmap) : null;
    protected override void OnPaint(PaintEventArgs args) => args.Graphics.Clear(WindowTheme.Background);
    protected override void Dispose(bool disposing) { if (disposing) { Cancel(); _cover?.Dispose(); _watchdog.Dispose(); } base.Dispose(disposing); }

    private void PauseCoveredPainting(Control content)
    {
        if (!content.Visible) return;
        if (content.IsHandleCreated) _covered.Add(new CoveredControl(content.Handle));
        foreach (Control child in content.Controls) PauseCoveredPainting(child);
    }
    // Skip hidden native paints while the immutable cover owns those pixels.
    // Unlike WM_SETREDRAW this leaves visibility, layout and hit testing intact.
    private sealed class CoveredControl : NativeWindow
    {
        [DllImport("user32.dll")] private static extern bool ValidateRect(nint window, nint rectangle);
        internal CoveredControl(nint handle) => AssignHandle(handle);
        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x000F) { ValidateRect(Handle, 0); message.Result = 0; return; }
            if (message.Msg == 0x0014) { message.Result = 1; return; }
            base.WndProc(ref message);
        }
    }

    private sealed class TransitionCover : Form
    {
        internal Control? Canvas;
        private TransitionSurface? _before, _after;
        private ClipExpansionRenderer? _expansionRenderer;
        private readonly UiMotion _motion = new();
        private NavigationMotion _kind;
        private Rectangle? _origin,_clipViewport;
        private PanelSlide? _slide;
        private IReadOnlyList<ToolDisclosureItem>? _tools;
        internal IReadOnlyDictionary<string,Rectangle>? ToolBounds=>_kind==NavigationMotion.Timeline&&_slide?.Tracks is{} tracks?TimelineScene.Rows(tracks,Eased).Where(row=>row.Bounds.Height>0).ToDictionary(row=>row.Item.Key,row=>row.Bounds):(_tools??_slide?.Tracks)?.ToDictionary(t=>t.Key,t=>Interpolate(t.Before,t.After));
        private Rectangle Interpolate(Rectangle a,Rectangle b)=>new((int)Math.Round(a.X+(b.X-a.X)*Eased),(int)Math.Round(a.Y+(b.Y-a.Y)*Eased),(int)Math.Round(a.Width+(b.Width-a.Width)*Eased),(int)Math.Round(a.Height+(b.Height-a.Height)*Eased));
        private int _direction, _headerHeight, _duration;
        private double _progress;
        private Action? _painted;
        private bool _hint;
        internal bool Animating => _motion.Running;
        internal bool AcceleratedExpansion => _expansionRenderer?.HasFrames == true;
        internal Bitmap? Destination => _after?.Image;
        internal double MaximumPaintMilliseconds { get; private set; }
        private double Eased => _kind is NavigationMotion.Page or NavigationMotion.ToolPage ? MotionTokens.SelectionEase(_progress) : _kind==NavigationMotion.Inspector?MotionTokens.InspectorEase(_progress):_kind==NavigationMotion.Sidebar?MotionTokens.SidebarEase(_progress):MotionTokens.Ease(_progress);
        private (float OutgoingY, float OutgoingOpacity, float IncomingY, float IncomingOpacity) VerticalGlideState()
        {
            var dpi = DeviceDpi / 96f;
            var eased = (float)Eased;
            var outgoingY = -_direction * MotionTokens.PageOutgoingDisplacement * dpi * eased;
            var incomingY = _direction * MotionTokens.PageIncomingDisplacement * dpi * (1f - eased);
            var outgoingOpacity = Math.Clamp(1f - eased * 1.15f, 0f, 1f);
            var incomingOpacity = Math.Clamp(eased * 1.12f, 0f, 1f);
            return (outgoingY, outgoingOpacity, incomingY, incomingOpacity);
        }
        private double PanelWidth
        {
            get
            {
                if(_slide is not{} slide)return 0;
                if(_kind==NavigationMotion.OpenClip&&slide.From>slide.To&&ClipExpansionBounds is{} card)
                    return Math.Clamp(card.Left,slide.To,slide.From);
                return slide.From+(slide.To-slide.From)*Eased;
            }
        }
        private double PanelProgress=>_slide is{} slide&&slide.To!=slide.From?(PanelWidth-slide.From)/(slide.To-slide.From):Eased;
        internal Rectangle? InspectorShareBounds=>_slide?.Inspector is{} resize?Interpolate(resize.Share.Before,resize.Share.After):null;
        internal double? InspectorContentOpacity=>_slide?.Inspector is null?null:_slide.Value.To>_slide.Value.From?1:Math.Pow(Math.Max(0,1-Eased*2),2);
        internal int? InspectorRailWidth=>_slide?.Inspector is{} resize?(int)Math.Round((resize.Timeline.Cursor.Before.Left-resize.Timeline.Before.Left)*(1-Eased)+(resize.Timeline.Cursor.After.Left-resize.Timeline.After.Left)*Eased):null;
        internal Rectangle? InspectorTimelineBounds=>_slide?.Inspector is{} resize?Interpolate(resize.Timeline.Before,resize.Timeline.After):null;
        internal Rectangle? InspectorFrameBounds=>_slide?.Inspector is{} resize?Interpolate(resize.BeforeFrame,resize.AfterFrame):null;
        internal IReadOnlyList<Rectangle>? InspectorIconBounds=>_slide?.Inspector is{} pane?[pane.Rail]:null;
        internal double? PanelExtent=>_slide is null?null:PanelWidth;
        internal double? PanelEdge => _slide is { } slide ? slide.FromRight ? Width - PanelWidth : PanelWidth : null;
        internal double? PageOffset => _kind==NavigationMotion.Page?0:_kind is NavigationMotion.OpenClip or NavigationMotion.CloseClip && _origin is not null ? 0 : _slide is null ? _direction * Width * (1 - Eased) : null;
        internal RectangleF? ClipExpansionBounds => _kind is NavigationMotion.OpenClip or NavigationMotion.CloseClip && _origin is { } origin
            ? new RectangleF((float)(origin.X+((_clipViewport?.X??0)-origin.X)*Expansion), (float)(origin.Y+((_clipViewport?.Y??0)-origin.Y)*Expansion),
                (float)(origin.Width+((_clipViewport?.Width??Width)-origin.Width)*Expansion), (float)(origin.Height+((_clipViewport?.Height??Height)-origin.Height)*Expansion)) : null;
        internal RectangleF? PageBounds=>_kind == NavigationMotion.Page ?
            new RectangleF(0, VerticalGlideState().IncomingY, Width, Height) : _kind==NavigationMotion.CloseClip && _origin is null ?new RectangleF((float)(Width*.005*(1-Eased)),(float)(5*DeviceDpi/96d*(1-Eased)),(float)(Width*(.99+.01*Eased)),(float)(Height*(.99+.01*Eased))):null;
        private double Expansion => _kind == NavigationMotion.CloseClip ? 1 - MotionTokens.ClipEase(_progress) : MotionTokens.ClipEase(_progress);
        internal double? ToggleLeft => _slide?.Toggle is { } toggle ? toggle.From.Left + (toggle.To.Left - toggle.From.Left) * PanelProgress : null;
        internal double? ToggleTop => _slide?.Toggle is { } toggle ? toggle.From.Top + (toggle.To.Top - toggle.From.Top) * PanelProgress : null;
        internal string? ToggleGlyph=>_slide?.Toggle?.Glyph;
        internal double? ToggleAngle => _slide?.Toggle is { } toggle ? toggle.FromAngle + (toggle.ToAngle - toggle.FromAngle) * PanelProgress : null;
        internal RectangleF? ContentBounds => _slide is { } slide ? new RectangleF(slide.FromRight ? 0 : (float)PanelWidth, 0, Width - (float)PanelWidth, Height) : null;
        internal RectangleF? PanelBounds => _slide is { } slide ? new RectangleF(slide.FromRight ? Width - (float)PanelWidth : 0, 0, (float)PanelWidth, Height) : null;
        internal IReadOnlyList<RectangleF>? ClipCardBounds => _slide?.ClipCards?.Select(card => card.Interpolate(PanelProgress)).ToArray();
        internal IReadOnlyList<SidebarClipCardFrame>? CurrentClipCards => _slide?.ClipCards?.Select(card => card.At(PanelProgress)).ToArray();
        internal IReadOnlyList<RectangleF>? CurrentDockStripBounds => _slide?.DockStrips?.Select(strip => strip.Interpolate(PanelProgress)).ToArray();
        internal IReadOnlyList<bool>? CurrentDockStripSnapshotsBefore => _slide?.DockStrips?.Select(strip => strip.SnapshotBefore).ToArray();
        internal RectangleF? CurrentClipViewport => _slide?.ClipViewport?.Interpolate(PanelProgress);
        internal TransitionCover()
        {
            FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; ShowInTaskbar = false; AutoScaleMode = AutoScaleMode.None;
            BackColor = WindowTheme.Background; DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }
        internal bool LiveReveal { get; private set; }
        internal void BeginLive(Rectangle viewport, int direction, int duration, Action frame, Action completed, int pageGlideDirection = 0)
        {
            LiveReveal = true;
            MaximumPaintMilliseconds = 0;
            _kind = direction == 0 ? NavigationMotion.Page : NavigationMotion.ToolPage;
            _motion.Start(duration, t =>
            {
                if (direction == 0)
                {
                    // Apple spatial cross-dissolve: subtle directional glide (28px) + smooth dissolve
                    // so only the bottom content pane transitions smoothly below the shared Replay Controls.
                    Opacity = Math.Max(0, 1 - t);
                    if (pageGlideDirection != 0)
                    {
                        var glide = (int)Math.Round(-pageGlideDirection * 28 * t);
                        var clip = new Rectangle(Math.Max(0, -glide), 0, Math.Max(1, viewport.Width - Math.Abs(glide)), viewport.Height);
                        var old = Region;
                        Region = new Region(clip);
                        old?.Dispose();
                        Location = new Point(viewport.X + glide, viewport.Y);
                    }
                }
                else
                {
                    var offset = (int)Math.Round(-direction * viewport.Width * t);
                    var clip = new Rectangle(Math.Max(0, -offset), 0, Math.Max(1, viewport.Width - Math.Abs(offset)), viewport.Height);
                    var old = Region;
                    Region = new Region(clip);
                    old?.Dispose();
                    Location = new Point(viewport.X + offset, viewport.Y);
                }
                frame();
            }, completed, easing: direction == 0 ? MotionTokens.InspectorEase : MotionTokens.SelectionEase, interactive: true, highRefresh: true);
        }
        internal void WarmUpRenderer()
        {
            if (_expansionRenderer is not null) return;
            try { _expansionRenderer=new ClipExpansionRenderer(Handle); }
            catch (Exception error) when (error is SharpGen.Runtime.SharpGenException or DllNotFoundException or EntryPointNotFoundException) { }
        }
        internal void SetBefore(TransitionSurface bitmap,CursorGeometry? cursor) { Clear(); _before = bitmap;_initialCursor=cursor; _progress = 0; Invalidate(); }
        internal void ShowLoadingHint() { _hint = true; Invalidate(); }
        internal void Begin(TransitionSurface after, NavigationMotion kind, int direction, PanelSlide? slide,IReadOnlyList<ToolDisclosureItem>? tools, int headerHeight, Rectangle? origin, Action painted, Action completed,Rectangle? clipViewport=null)
        {
            _after = after; _kind = kind; _direction = direction; _slide = slide;_tools=tools; _headerHeight = headerHeight; _origin = origin;_clipViewport=clipViewport; _painted = painted; _hint = false;
            if(kind==NavigationMotion.Inspector && slide?.Inspector is not null || kind==NavigationMotion.Sidebar && slide is{FromRight:false} || kind is NavigationMotion.Page or NavigationMotion.CloseClip or NavigationMotion.ToolPage or NavigationMotion.Timeline || origin is not null && kind==NavigationMotion.OpenClip)
            {
                try
                {
                    WarmUpRenderer();
                    _expansionRenderer?.SetFrames(kind == NavigationMotion.CloseClip ? after : _before!,kind == NavigationMotion.CloseClip ? _before! : after);
                    if (kind == NavigationMotion.Sidebar)
                    {
                        _expansionRenderer?.SetSidebarPreviews(slide?.ClipCards);
                    }
                    SetStyle(ControlStyles.OptimizedDoubleBuffer,false);
                }
                catch (Exception error) when (error is SharpGen.Runtime.SharpGenException or DllNotFoundException or EntryPointNotFoundException or ExternalException or ArgumentException or InvalidOperationException)
                { _expansionRenderer?.Dispose(); _expansionRenderer = null; }
            }
            var oldRegion=Region;Region=null;oldRegion?.Dispose();
            if(kind==NavigationMotion.Inspector&&slide?.Inspector is{} fixedLayout&&fixedLayout.Timeline.Before==fixedLayout.Timeline.After&&fixedLayout.Timeline.BeforeViewport==fixedLayout.Timeline.AfterViewport)
            {
                var visible=new Region(ClientRectangle);
                visible.Exclude(Rectangle.Union(fixedLayout.Timeline.BeforeViewport,fixedLayout.Timeline.BeforeTools));
                Region=visible;
            }
            MaximumPaintMilliseconds = 0;
            _duration = kind==NavigationMotion.Page?MotionTokens.PageGlideMs:kind==NavigationMotion.ToolPage?MotionTokens.TextGlideMs:kind is NavigationMotion.Disclosure or NavigationMotion.Inline ? MotionTokens.DisclosureMs : kind==NavigationMotion.Inspector ? MotionTokens.InspectorMs : kind == NavigationMotion.OpenClip ? MotionTokens.ClipOpenMs : kind == NavigationMotion.CloseClip ? MotionTokens.ClipCloseMs : slide is not null ? MotionTokens.SidebarMs : MotionTokens.RouteMs;
            _progress = 0; Invalidate(); Update();
            _motion.Start(_duration, progress => { _progress = progress; if (progress > 0) Invalidate(); }, completed, progress => progress, interactive: kind is NavigationMotion.Page or NavigationMotion.OpenClip or NavigationMotion.CloseClip or NavigationMotion.ToolPage,
                highRefresh: kind is NavigationMotion.Timeline or NavigationMotion.Page or NavigationMotion.OpenClip or NavigationMotion.CloseClip or NavigationMotion.ToolPage);
        }
        private bool _captureWithoutCursor;
        private CursorGeometry? _initialCursor;
        internal CursorGeometry? CurrentCursor=>_slide?.Cursor is{} cursor?new(
            (float)(cursor.Before.X+(cursor.After.X-cursor.Before.X)*Eased),
            (int)Math.Round(cursor.Before.Top+(cursor.After.Top-cursor.Before.Top)*Eased),
            (int)Math.Round(cursor.Before.Bottom+(cursor.After.Bottom-cursor.Before.Bottom)*Eased),
            (int)Math.Round(cursor.Before.Left+(cursor.After.Left-cursor.Before.Left)*Eased),
            (int)Math.Round(cursor.Before.Right+(cursor.After.Right-cursor.Before.Right)*Eased)):_initialCursor;
        internal TimelinePreview? CurrentPreview
        {
            get
            {
                if((_slide?.Preview??_slide?.Inspector?.Video) is not{} preview)return null;
                var video=Interpolate(preview.BeforeVideo,preview.AfterVideo);var controls=Interpolate(preview.BeforeControls,preview.AfterControls);
                var scale=Math.Min(video.Width/(double)preview.Picture.Width,video.Height/(double)preview.Picture.Height);
                var picture=Rectangle.Round(new RectangleF((float)(video.X+(video.Width-preview.Picture.Width*scale)/2),(float)(video.Y+(video.Height-preview.Picture.Height*scale)/2),(float)(preview.Picture.Width*scale),(float)(preview.Picture.Height*scale)));
                return new(picture,video,video,controls,controls,new Rectangle(0,(int)Math.Round(PanelExtent??0)-preview.Grip.Height,Width,preview.Grip.Height),
                    preview.Transport?.Select(part=>part with{Before=Interpolate(part.Before,part.After)}).ToArray(),preview.Canvas);
            }
        }
        internal TransitionSurface CaptureSurface(bool hideCursor=false)
        {
            var surface=new TransitionSurface(Math.Max(1,Width),Math.Max(1,Height));
            var previous=_captureWithoutCursor;_captureWithoutCursor=hideCursor;
            try { using var graphics=Graphics.FromHdc(surface.Dc); DrawScene(graphics); graphics.Flush(FlushIntention.Sync); return surface; }
            catch { surface.Dispose(); throw; }
            finally{_captureWithoutCursor=previous;}
        }
        internal Bitmap CaptureBitmap()
        {
            using var surface=CaptureSurface(); var bitmap=new Bitmap(surface.Width,surface.Height,PixelFormat.Format32bppRgb);
            try
            {
                using var graphics=Graphics.FromImage(bitmap); var dc=graphics.GetHdc();
                try { surface.Blit(dc,0,0); } finally { graphics.ReleaseHdc(dc); }
                GdiFlush(); return bitmap;
            }
            catch { bitmap.Dispose(); throw; }
        }
        protected override void OnPaintBackground(PaintEventArgs args) { }
        protected override void OnPaint(PaintEventArgs args)
        {
            var start = Stopwatch.GetTimestamp();
            if(_kind==NavigationMotion.Sidebar&&_slide is{FromRight:false} sidebarSlide&&_expansionRenderer is{HasFrames:true} sidebarRenderer)
            {
                _sidebarFrame??=new TransitionSurface(Math.Max(sidebarSlide.From,sidebarSlide.To),Height);
                using(var panelGraphics=Graphics.FromHdc(_sidebarFrame.Dc))
                {
                    panelGraphics.Clear(WindowTheme.Shell);
                    DrawSidebarPanel(panelGraphics,sidebarSlide,(float)PanelWidth,sidebarSlide.Height);
                }
                GdiFlush();
                Rectangle glowBounds=Rectangle.Empty;
                if(sidebarSlide.DockBorders is {} borders && borders.Any(border=>!border.After.IsEmpty))
                {
                    glowBounds=Rectangle.Inflate(borders.Where(border=>!border.After.IsEmpty)
                        .Select(border=>Rectangle.Union(border.Before.IsEmpty?border.After:border.Before,border.After))
                        .Aggregate(Rectangle.Union),4,4);
                    _dockGlow??=new TransitionSurface(glowBounds.Width,glowBounds.Height,premultipliedAlpha:true);
                    using var glowGraphics=Graphics.FromImage(_dockGlow.Image);
                    glowGraphics.Clear(Color.Transparent);
                    glowGraphics.TranslateTransform(-glowBounds.X,-glowBounds.Y);
                    PaintDockGlow(glowGraphics,sidebarSlide);
                    glowGraphics.Flush(FlushIntention.Sync);
                }
                if(!sidebarRenderer.DrawSidebar(_sidebarFrame,(float)PanelWidth,sidebarSlide,(float)PanelProgress,
                    glowBounds.IsEmpty?null:_dockGlow,glowBounds.Location))
                {sidebarRenderer.Dispose();_expansionRenderer=null;SetStyle(ControlStyles.OptimizedDoubleBuffer,true);DrawScene(args.Graphics);}
            }
            else if(_kind==NavigationMotion.Inspector&&_slide?.Inspector is{} inspector&&_expansionRenderer is{HasFrames:true} inspectorRenderer)
            {
                _inspectorFrame??=new TransitionSurface(Width,Height);
                _paintingInspectorSurface=true;
                try
                {
                    // The surface already owns a native DIB/DC. Painting through
                    // its Bitmap wrapper makes each native blit bridge GDI+ again.
                    using var graphics=Graphics.FromHdc(_inspectorFrame.Dc);
                    DrawScene(graphics);
                }
                finally{_paintingInspectorSurface=false;}
                GdiFlush();
                var video=Interpolate(inspector.Video.BeforeVideo,inspector.Video.AfterVideo);
                if(!inspectorRenderer.DrawInspector(_inspectorFrame,video,inspector.Video.Picture))
                {inspectorRenderer.Dispose();_expansionRenderer=null;SetStyle(ControlStyles.OptimizedDoubleBuffer,true);DrawScene(args.Graphics);}
            }
            else if(_kind==NavigationMotion.Timeline&&_slide is{} trackSlide&&_expansionRenderer is{HasFrames:true} trackRenderer)
            {
                if(!trackRenderer.DrawTimeline(trackSlide,Size,Eased,PageProgress,CurrentCursor))
                {trackRenderer.Dispose();_expansionRenderer=null;SetStyle(ControlStyles.OptimizedDoubleBuffer,true);DrawScene(args.Graphics);}
            }
            else if (_kind == NavigationMotion.ToolPage && _expansionRenderer is { HasFrames: true } toolRenderer)
            {
                if (!toolRenderer.DrawToolSlide((float)(-_direction * Width * Eased), (float)(PageOffset ?? 0)))
                {toolRenderer.Dispose();_expansionRenderer=null;SetStyle(ControlStyles.OptimizedDoubleBuffer,true);DrawScene(args.Graphics);}
            }
            else if (_kind == NavigationMotion.Page && _expansionRenderer is { HasFrames: true } glideRenderer)
            {
                var (outgoingY, outgoingOpacity, incomingY, incomingOpacity) = VerticalGlideState();
                if (!glideRenderer.DrawVerticalGlide(outgoingY, outgoingOpacity, incomingY, incomingOpacity, _headerHeight, WindowTheme.Background))
                { glideRenderer.Dispose(); _expansionRenderer = null; SetStyle(ControlStyles.OptimizedDoubleBuffer, true); DrawScene(args.Graphics); }
            }
            else if(_expansionRenderer is{HasFrames:true} pageRenderer&&PageBounds is{} pageBounds)
            {
                if(!pageRenderer.DrawPage(pageBounds,(float)Math.Min(1,Eased*1.35),_headerHeight, reverse: _kind == NavigationMotion.CloseClip))
                {pageRenderer.Dispose();_expansionRenderer=null;SetStyle(ControlStyles.OptimizedDoubleBuffer,true);DrawScene(args.Graphics);}
            }
            else if (_expansionRenderer is { HasFrames:true } renderer && ClipExpansionBounds is {} bounds)
            {
                var closing = _kind == NavigationMotion.CloseClip;
                if (!closing && _slide is { } route)
                {
                    _sidebarFrame ??= new TransitionSurface(Math.Max(route.From, route.To), Height);
                    using var graphics = Graphics.FromHdc(_sidebarFrame.Dc);
                    graphics.Clear(WindowTheme.Shell);
                    PaintSidebarBackground(graphics, Math.Max(route.From, route.To), route.Height);
                    DrawSidebarPanel(graphics, route, (float)PanelWidth, route.Height);
                    GdiFlush();
                }
                if (!renderer.Draw(bounds,(float)Expansion,(float)(12*DeviceDpi/96d*(1-Expansion)),_clipViewport,
                    _kind==NavigationMotion.CloseClip&&_clipViewport is not null?_origin:null,_sidebarFrame,(float)PanelWidth,_slide?.Height??0,closing ? _slide : null))
                { renderer.Dispose(); _expansionRenderer=null; SetStyle(ControlStyles.OptimizedDoubleBuffer,true); DrawScene(args.Graphics); }
            }
            else DrawScene(args.Graphics);
            MaximumPaintMilliseconds = Math.Max(MaximumPaintMilliseconds, Stopwatch.GetElapsedTime(start).TotalMilliseconds); _painted?.Invoke();
        }
        private void DrawScene(Graphics graphics)
        {
            graphics.Clear(WindowTheme.Background); if (_before is null) return;
            if(_kind==NavigationMotion.Sidebar && _slide is {} sidebar && Math.Abs(PanelWidth-sidebar.From)<.5)
            {
                Slice(graphics,_before,new RectangleF(0,0,Width,Height),new RectangleF(0,0,Width,Height));
                return;
            }
            graphics.CompositingMode = CompositingMode.SourceOver;
            if(_kind == NavigationMotion.Page && _after is not null)
            {
                var (outgoingY, outgoingOpacity, incomingY, incomingOpacity) = VerticalGlideState();
                var pageState = graphics.Save();
                graphics.SetClip(new Rectangle(0, _headerHeight, Width, Math.Max(0, Height - _headerHeight)), CombineMode.Intersect);
                if (outgoingOpacity > 0.001f)
                    Slice(graphics, _before, new RectangleF(0, outgoingY, Width, Height), new RectangleF(0, 0, Width, Height), outgoingOpacity);
                if (incomingOpacity > 0.001f)
                    Slice(graphics, _after, new RectangleF(0, incomingY, Width, Height), new RectangleF(0, 0, Width, Height), incomingOpacity);
                graphics.Restore(pageState);
                if (_headerHeight > 0)
                    Slice(graphics, _after, new(0, 0, Width, _headerHeight), new(0, 0, Width, _headerHeight));
            }
            else if(PageBounds is{} page&&_after is not null)
            {
                Slice(graphics,_before,new(0,0,Width,Height),new(0,0,Width,Height));
                var pageState=graphics.Save();graphics.SetClip(new Rectangle(0,_headerHeight,Width,Math.Max(0,Height-_headerHeight)),CombineMode.Intersect);
                Slice(graphics,_after,page,new(0,0,Width,Height),(float)Math.Min(1,Eased*1.35));graphics.Restore(pageState);
                Slice(graphics,_after,new(0,0,Width,_headerHeight),new(0,0,Width,_headerHeight));
            }
            else if (ClipExpansionBounds is { } bounds && _after is not null) DrawClipExpansion(graphics, bounds);
            else if(_tools is{Count:>0} tools&&_after is not null)
            {
                if(_kind==NavigationMotion.Inline)Slice(graphics,_after,new(0,0,Width,Height),new(0,0,Width,Height));
                DrawToolDisclosure(graphics,tools,clearCanvas:_kind!=NavigationMotion.Inline);
            }
            else if (_slide is { } slide && _after is not null)
            { if (_kind == NavigationMotion.Timeline) DrawTimelineSplit(graphics,slide); else DrawPanelSlide(graphics,slide); }
            else
            {
                var dc=graphics.GetHdc();
                try
                {
                    _before.Blit(dc,_after is null?0:(int)Math.Round(-_direction*(_kind==NavigationMotion.ToolPage?Width:Math.Min(24,Width*.02))*Eased),0);
                    _after?.Blit(dc,(int)Math.Round(PageOffset??0),0);
                    if (_after is not null && _headerHeight>0)
                    {
                        var height=Math.Min(_headerHeight,Height); _before.Blit(dc,0,0,Width,height);
                        var width=(int)Math.Round(Width*MotionTokens.Ease(Math.Min(1,_progress*_duration/MotionTokens.SelectionMs)));
                        _after.Blit(dc,0,0,width,height);
                    }
                }
                finally { graphics.ReleaseHdc(dc); }
            }
            if(_after is null&&!_captureWithoutCursor&&_initialCursor is{} initial)
            {
                var initialState=graphics.Save();graphics.SetClip(new Rectangle(initial.Left,initial.Top,Math.Max(1,initial.Right-initial.Left),Math.Max(1,initial.Bottom-initial.Top+4)),CombineMode.Intersect);
                WaveformTimeline.PaintCursor(graphics,initial);graphics.Restore(initialState);
            }
            if (_hint) WindowTheme.DrawText(graphics, "Opening clip…", Font, new Rectangle(0, Height - 48, Width, 32), WindowTheme.Text, TextFormatFlags.HorizontalCenter);
        }
        private void DrawClipExpansion(Graphics graphics, RectangleF bounds)
        {
            var dc = graphics.GetHdc();
            try { (_kind == NavigationMotion.CloseClip ? _after! : _before!).Blit(dc, 0, 0); }
            finally { graphics.ReleaseHdc(dc); }
            // Erase the old navigation snapshot beneath the rounded moving card.
            if(_slide is{} backdrop)PaintSidebarBackground(graphics,Math.Max(backdrop.From,backdrop.To),backdrop.Height);
            using (var dim = new SolidBrush(Color.FromArgb((int)(40 * Expansion), Color.Black))) graphics.FillRectangle(dim,new Rectangle(0,0,Width,_clipViewport is not null&&_slide is{} navigation?navigation.Height:Height));
            var state = graphics.Save();
            using var shape = WindowTheme.Round(bounds, (float)(12 * DeviceDpi / 96d * (1 - Expansion)));
            graphics.SetClip(shape, CombineMode.Intersect);
            using (var canvas = new SolidBrush(WindowTheme.Background)) graphics.FillRectangle(canvas, bounds);
            // Fit the editor uniformly inside the growing card so tool labels
            // stay intact while its aspect ratio changes from thumbnail to page.
            var source=_clipViewport??new Rectangle(0,0,Width,Height);
            var scale = Math.Min(bounds.Width / source.Width, bounds.Height / source.Height);
            var width = source.Width * scale; var height = source.Height * scale;
            var destination = Rectangle.Round(new RectangleF(bounds.X + (bounds.Width - width) / 2, bounds.Y + (bounds.Height - height) / 2, width, height));
            // Bilinear sampling avoids the expensive native HALFTONE stretch at
            // every changing size. One immutable editor frame owns the expansion.
            graphics.InterpolationMode = InterpolationMode.Bilinear;
            graphics.PixelOffsetMode = PixelOffsetMode.Half;
            using var attributes = new ImageAttributes(); attributes.SetWrapMode(WrapMode.TileFlipXY);
            var editor = _kind == NavigationMotion.CloseClip ? _before! : _after!;
            graphics.DrawImage(editor.Image,destination,source.X,source.Y,source.Width,source.Height,GraphicsUnit.Pixel,attributes);
            if(_kind==NavigationMotion.CloseClip&&_clipViewport is not null&&_origin is{} card)
                Slice(graphics,_after!,bounds,card,(float)(1-Expansion));
            graphics.Restore(state);
            if(_slide is{} route)DrawSidebarPanel(graphics,route,(float)PanelWidth,route.Height);
        }
        private void DrawToolDisclosure(Graphics graphics,IReadOnlyList<ToolDisclosureItem> tools,bool clearCanvas=true,Rectangle? beforeViewport=null,Rectangle? afterViewport=null)
        {
            if(clearCanvas)
            {
                if(Canvas is{IsDisposed:false} canvas)WindowTheme.PaintCanvas(graphics,canvas,canvas.BackColor);
                else graphics.Clear(WindowTheme.Surface);
            }
            else
            {
                var top=Math.Max(0,tools.Min(t=>Math.Min(t.Before.Top,t.After.Top)));
                using var fill=new SolidBrush(WindowTheme.Background);graphics.FillRectangle(fill,0,top,tools.Max(t=>Math.Max(t.Before.Right,t.After.Right)),Height-top);
            }
            var cards=tools.Where(item=>item.Card is not null).ToDictionary(item=>item.Key);
            foreach(var item in tools)
            {
                var destination=Interpolate(item.Before,item.After);
                if(destination.Bottom<=0||destination.Top>=Height||destination.Height<=0)continue;
                var viewport=new Rectangle(0,0,Width,Height);
                var useAfter=item.Key == "ruler" || item.After.Height>item.Before.Height||item.After.Height==item.Before.Height&&Rectangle.Intersect(item.After,afterViewport??viewport).Height>=Rectangle.Intersect(item.Before,beforeViewport??viewport).Height;
                var source=useAfter?_after!:_before!;var sourceBounds=useAfter?item.After:item.Before;
                using var clip=item.Radius>0?WindowTheme.Round(destination,item.Radius):null;var state=graphics.Save();
                if(clip is not null)graphics.SetClip(clip,CombineMode.Intersect);else graphics.SetClip(destination,CombineMode.Intersect);
                for(var parentKey=item.ParentKey;parentKey is not null&&cards.TryGetValue(parentKey,out var parent);parentKey=parent.ParentKey)
                {
                    var parentBounds=Interpolate(parent.Before,parent.After);
                    var padding=parent.Card!.Padding;
                    graphics.SetClip(new Rectangle(parentBounds.X+padding.Left,parentBounds.Y+parent.HeaderHeight,
                        Math.Max(0,parentBounds.Width-padding.Horizontal),Math.Max(0,parentBounds.Height-parent.HeaderHeight-padding.Bottom)),CombineMode.Intersect);
                }
                if(item.Card is {} card)
                {
                    card.PaintCardSurface(graphics,destination);
                    var cardHeaderSource=item.After.Height>0?_after!:_before!;
                    var cardHeaderBounds=item.After.Height>0?item.After:item.Before;
                    var headerState=graphics.Save();
                    using(var headerClip=WindowTheme.Round(new RectangleF(destination.X+2,destination.Y+2,Math.Max(1,destination.Width-4),Math.Max(1,destination.Height-4)),7))graphics.SetClip(headerClip,CombineMode.Intersect);
                    graphics.SetClip(new Rectangle(destination.X+2,destination.Y+2,Math.Max(0,destination.Width-4),Math.Max(0,Math.Min(item.HeaderHeight,destination.Height)-2)),CombineMode.Intersect);
                    Draw(cardHeaderSource,new(cardHeaderBounds.X,cardHeaderBounds.Y,cardHeaderBounds.Width,Math.Min(item.HeaderHeight,destination.Height)),destination.Location);
                    graphics.Restore(headerState);
                    if(card.HeaderValue is SlidingValueLabel value)
                    {
                        var valueState=graphics.Save();
                        graphics.TranslateTransform(destination.X+value.Left,destination.Y+value.Top);
                        graphics.SetClip(value.ClientRectangle,CombineMode.Intersect);value.PaintSnapshot(graphics);
                        graphics.Restore(valueState);
                    }
                    graphics.Restore(state);continue;
                }
                if(item.Navigation is {} navigation)
                {
                    graphics.TranslateTransform(destination.X,destination.Y);
                    navigation.PaintSnapshot(graphics);
                    graphics.Restore(state);continue;
                }
                if (item.TranslateSnapshot)
                {
                    if (item.DockSwap is { } swap)
                    {
                        using (var fill = new SolidBrush(WindowTheme.Surface)) graphics.FillRectangle(fill, destination);
                        WindowTheme.DrawPanel(graphics, new Rectangle(destination.X, destination.Y, Math.Max(1, destination.Width - 1), Math.Max(1, destination.Height - 1)));
                        var bodyDestX = (int)Math.Round(swap.BodyBefore.X + (swap.BodyAfter.X - swap.BodyBefore.X) * Eased);
                        var bodySlice = new Rectangle(swap.BodyBefore.X, item.Before.Y + 2, swap.BodyBefore.Width, Math.Max(1, item.Before.Height - 4));
                        Draw(_before!, bodySlice, new(bodyDestX, destination.Y + 2));
                        var buttonShiftX = bodyDestX - swap.BodyBefore.X;
                        var buttonShiftY = destination.Y - item.Before.Y;
                        foreach (var turn in new[] { item.IconTurn, item.SecondaryIconTurn }.OfType<SnapshotIconTurn>())
                        {
                            var target = turn.Bounds;
                            target.Offset(buttonShiftX, buttonShiftY);
                            var iconState = graphics.Save();
                            graphics.SetClip(target, CombineMode.Intersect);
                            graphics.TranslateTransform(target.X, target.Y);
                            turn.Button.PaintRotatingIcon(graphics, turn.From + (turn.To - turn.From) * Eased);
                            graphics.Restore(iconState);
                        }
                        var scale = DeviceDpi / 96d;
                        var oldRelX = swap.RailBefore.X - item.Before.X;
                        var newRelX = swap.RailAfter.X - item.After.X;
                        var dir = Math.Sign(newRelX - oldRelX);
                        var railSlice = new Rectangle(swap.RailBefore.X, swap.RailBefore.Y + 2, swap.RailBefore.Width, Math.Max(1, swap.RailBefore.Height - 4));
                        var outT = Math.Clamp(1 - Eased / .45, 0, 1);
                        var outAlpha = (float)(outT * outT * (3 - 2 * outT));
                        if (outAlpha > .01f)
                        {
                            var slideOut = (int)Math.Round((1 - outT) * 14 * scale * dir);
                            Draw(_before!, railSlice, new(destination.X + oldRelX + slideOut, destination.Y + (swap.RailBefore.Y - item.Before.Y) + 2), outAlpha);
                        }
                        var inT = Math.Clamp((Eased - .35) / .65, 0, 1);
                        var inAlpha = (float)(inT * inT * (3 - 2 * inT));
                        if (inAlpha > .01f)
                        {
                            var slideIn = (int)Math.Round(-(1 - inT) * 14 * scale * dir);
                            Draw(_before!, railSlice, new(destination.X + newRelX + slideIn, destination.Y + (swap.RailAfter.Y - item.After.Y) + 2), inAlpha);
                        }
                        using var outer = WindowTheme.Round(new RectangleF(destination.X + .5f, destination.Y + .5f, Math.Max(1, destination.Width - 1.5f), Math.Max(1, destination.Height - 1.5f)), item.Radius);
                        using var pen = new Pen(WindowTheme.Border, 1);
                        graphics.SmoothingMode = SmoothingMode.AntiAlias;
                        graphics.DrawPath(pen, outer);
                        graphics.Restore(state); continue;
                    }
                    // Docking moves intact live pixels; an accordion's temporary
                    // Surface fill/header reconstruction adds a false video frame.
                    Draw(_before!, item.Before, destination.Location);
                    foreach(var turn in new[]{item.IconTurn,item.SecondaryIconTurn}.OfType<SnapshotIconTurn>())
                    {
                        var target=turn.Bounds;target.Offset(destination.X-item.Before.X,destination.Y-item.Before.Y);
                        var iconState=graphics.Save();graphics.SetClip(target,CombineMode.Intersect);graphics.TranslateTransform(target.X,target.Y);
                        turn.Button.PaintRotatingIcon(graphics,turn.From+(turn.To-turn.From)*Eased);graphics.Restore(iconState);
                    }
                    graphics.Restore(state); continue;
                }
                if(_kind==NavigationMotion.Inline&&item.Key=="Gallery")
                {
                    Draw(_after!,new(item.After.X,item.After.Y,item.After.Width,Math.Min(item.After.Height,destination.Height)),destination.Location);
                    graphics.Restore(state);continue;
                }
                if(_kind==NavigationMotion.Timeline)
                {
                    if (item.Key.StartsWith("audio-", StringComparison.Ordinal) && item.Before.Height == 0)
                        Draw(source, sourceBounds, destination.Location);
                    else
                        Slice(graphics,source,destination,sourceBounds);
                    graphics.Restore(state);continue;
                }
                if(item.Fade)
                {
                    var opening=item.After.Height>item.Before.Height;var frame=opening?_after!:_before!;var sourceRect=opening?item.After:item.Before;
                    Slice(graphics,frame,destination,new Rectangle(sourceRect.X,sourceRect.Y,sourceRect.Width,Math.Min(sourceRect.Height,destination.Height)),(float)(opening?Eased:1-Eased));
                    graphics.Restore(state);continue;
                }
                using(var fill=new SolidBrush(WindowTheme.Surface))graphics.FillRectangle(fill,destination);
                var headerSource=item.After.Y>=0&&item.After.Y+item.HeaderHeight<=Height?_after!:_before!;
                var headerBounds=headerSource==_after?item.After:item.Before;
                Draw(headerSource,new(headerBounds.X,headerBounds.Y,headerBounds.Width,Math.Min(item.HeaderHeight,destination.Height)),destination.Location);
                if(!item.BackgroundOnly)Draw(source,new(sourceBounds.X,sourceBounds.Y+item.HeaderHeight,sourceBounds.Width,Math.Max(0,Math.Min(sourceBounds.Height,destination.Height)-item.HeaderHeight)),new(destination.X,destination.Y+item.HeaderHeight));
                graphics.Restore(state);
            }
            // Keep the reserved native scrollbar gutter outside moving cards.
            var right=tools.Max(t=>Math.Max(t.Before.Right,t.After.Right));
            if(right<Width)Draw(_after!,new(right,0,Width-right,Height),new(right,0));
            void Draw(TransitionSurface frame,Rectangle source,Point destination,float opacity=1)
            {
                var visible=frame==_after?afterViewport:beforeViewport;
                var clipped=Rectangle.Intersect(source,visible??new(Point.Empty,new(frame.Width,frame.Height)));if(clipped.Width<=0||clipped.Height<=0)return;
                var target=new Rectangle(destination.X+clipped.X-source.X,destination.Y+clipped.Y-source.Y,clipped.Width,clipped.Height);
                Slice(graphics,frame,target,clipped,opacity);
            }
        }
        private static void Slice(Graphics graphics, TransitionSurface frame, RectangleF destination, RectangleF source, float opacity = 1)
        {
            if (source.Width <= 0 || destination.Width <= 0 || opacity <= 0) return;
            if(frame.Draw(graphics,Rectangle.Round(destination),Rectangle.Round(source),opacity))return;
            graphics.InterpolationMode = InterpolationMode.Bilinear; graphics.PixelOffsetMode = PixelOffsetMode.Half;
            using var attributes = new ImageAttributes(); attributes.SetWrapMode(WrapMode.TileFlipXY);
            if (opacity < 1) attributes.SetColorMatrix(new ColorMatrix { Matrix33 = opacity });
            graphics.DrawImage(frame.Image, Rectangle.Round(destination), source.X, source.Y, source.Width, source.Height, GraphicsUnit.Pixel, attributes);
        }
        private double PageProgress=>MotionTokens.SelectionEase(Math.Min(1,_progress*_duration/MotionTokens.TextGlideMs));
        private void DrawTimelineSplit(Graphics graphics, PanelSlide slide)
        {
            if(_emptyRow is null&&slide.EmptyRow is{} paint&&slide.Tracks is{Count:>0} rows)
            {_emptyRow=new(Math.Max(1,rows[0].After.Width),1);using var line=Graphics.FromImage(_emptyRow.Image);paint(line,_emptyRow.Width);line.Flush(FlushIntention.Sync);}
            TimelineScene.Draw(new GdiTimelineCanvas(graphics,_before!,_after!,_emptyRow),slide,Size,Eased,PageProgress,_captureWithoutCursor?null:CurrentCursor);
        }
        private TransitionSurface? _emptyRow;
        private void DrawPreview(Graphics graphics,TimelinePreview preview)
        {
            var video=Interpolate(preview.BeforeVideo,preview.AfterVideo);var controls=Interpolate(preview.BeforeControls,preview.AfterControls);
            var state=graphics.Save();using var clip=WindowTheme.Round(video,12);graphics.SetClip(clip,CombineMode.Intersect);
            using(var canvas=new SolidBrush(WindowTheme.Surface))graphics.FillRectangle(canvas,video);
            var scale=Math.Min(video.Width/(double)Math.Max(1,preview.Picture.Width),video.Height/(double)Math.Max(1,preview.Picture.Height));
            var width=preview.Picture.Width*scale;var height=preview.Picture.Height*scale;
            if(!_paintingInspectorSurface)Slice(graphics,_before!,new RectangleF((float)(video.X+(video.Width-width)/2),(float)(video.Y+(video.Height-height)/2),(float)width,(float)height),preview.Picture);
            graphics.Restore(state);
            if(preview.Transport is{Count:0})return;
            if(preview.Transport is{} parts)
            {
                var transportState=graphics.Save();graphics.SetClip(controls,CombineMode.Intersect);
                using(var background=new SolidBrush(preview.Canvas??WindowTheme.Surface))graphics.FillRectangle(background,controls);
                foreach(var part in parts)
                {
                    var target=Interpolate(part.Before,part.After);
                    // Move intact control pixels. Font and hit-target sizes never scale.
                    Slice(graphics,_before!,new Rectangle(target.Location,part.Before.Size),part.Before);
                }
                graphics.Restore(transportState);
            }
            else Slice(graphics,_before!,controls,preview.BeforeControls);
        }
        private RoundedButton? _sharePainter;
        private readonly Font _inspectorIconFont=new("Segoe Fluent Icons",13);
        private void DrawInspectorTimeline(Graphics graphics,InspectorTimeline timeline)
        {
            var tools=Interpolate(timeline.BeforeTools,timeline.AfterTools);
            using(var canvas=new SolidBrush(WindowTheme.Background))graphics.FillRectangle(canvas,tools);
            // Toolbar buttons keep their native size while their container moves.
            var width=Math.Min(tools.Width,timeline.AfterTools.Width);
            Slice(graphics,_after!,new Rectangle(tools.X,tools.Y,width,tools.Height),new Rectangle(timeline.AfterTools.X,timeline.AfterTools.Y,width,timeline.AfterTools.Height));
            var viewport=Interpolate(timeline.BeforeViewport,timeline.AfterViewport);var bounds=Interpolate(timeline.Before,timeline.After);
            var state=graphics.Save();graphics.SetClip(viewport,CombineMode.Intersect);
            using(var canvas=new SolidBrush(WindowTheme.Background))graphics.FillRectangle(canvas,viewport);
            graphics.TranslateTransform(bounds.X,bounds.Y);timeline.Painter.PaintAtSize(graphics,bounds.Size,timeline.Before.Width,timeline.After.Width,Eased);graphics.Restore(state);
        }
        private TransitionSurface? _sidebarFrame,_sidebarBackdrop,_inspectorFrame,_dockGlow;
        private bool _paintingInspectorSurface;
        private Point _sidebarBackdropLocation;
        private void PaintSidebarBackground(Graphics graphics,float width,int height)
        {
            if(Canvas?.Controls.OfType<NavigationSidebar>().FirstOrDefault() is not{} sidebar)return;
            var location=Canvas.FindForm()?.Location??Point.Empty;
            if(_sidebarBackdrop is null||_sidebarBackdropLocation!=location)
            {
                _sidebarBackdrop?.Dispose();_sidebarBackdrop=new TransitionSurface(Math.Max(_slide!.Value.From,_slide.Value.To),height);
                using(var background=Graphics.FromImage(_sidebarBackdrop.Image))sidebar.PaintSidebarSurface(background,new Rectangle(0,0,_sidebarBackdrop.Width,height));
                _sidebarBackdropLocation=location;
            }
            _sidebarBackdrop.Draw(graphics,new Rectangle(0,0,(int)Math.Ceiling(width),height),new Rectangle(0,0,_sidebarBackdrop.Width,height),1,smooth:true);
        }
        private void DrawSidebarPanel(Graphics graphics,PanelSlide slide,float width,int height)
        {
            var state=graphics.Save();graphics.SetClip(new RectangleF(0,0,width,height),CombineMode.Intersect);
            PaintSidebarBackground(graphics,width,height);
            DrawPanelToggle(graphics,slide,width,height);
            if(Canvas?.Controls.OfType<NavigationSidebar>().FirstOrDefault() is{} navigation)DrawNavigation(graphics,navigation,width);
            var inset=(int)Math.Ceiling(18*DeviceDpi/96d);
            WindowTheme.DrawFadingDivider(graphics,(int)Math.Round(width-1),inset,Math.Max(0,height-inset),DeviceDpi);
            graphics.Restore(state);
        }
        private void DrawPanelSlide(Graphics graphics, PanelSlide slide)
        {
            var maximum = Math.Max(slide.From, slide.To); var panel = (float)PanelWidth; var height = Math.Min(Height, slide.Height);
            // The bottom status strip belongs to the shell but not to the
            // moving sidebar/content viewport. Keep its complete pixels present.
            if(height<Height)Slice(graphics,_after!,new RectangleF(0,height,Width,Height-height),new RectangleF(0,height,Width,Height-height));
            var state = graphics.Save(); graphics.SetClip(new Rectangle(0, 0, Width, height));
            if(_kind==NavigationMotion.Sidebar&&!slide.FromRight)
            {
                DrawSidebarPanel(graphics,slide,panel,height);
                DrawContent(graphics,slide,new RectangleF(panel,0,Width-panel,height));
                if(slide.DockStrips is {} strips)
                    for (var index = 0; index < strips.Count; index++)
                    {
                        var strip = strips[index];
                        Slice(graphics, strip.SnapshotBefore ? _before! : _after!, strip.PixelBounds(PanelProgress),
                            strip.SnapshotBefore ? strip.Before : strip.After);
                    }
                PaintDockGlow(graphics,slide);
                graphics.Restore(state);return;
            }
            if(_kind==NavigationMotion.Inspector)
            {
                // Keep the captured preview visible throughout the resize. WPF's
                // post-layout snapshot can be empty until its next presentation.
                using (var canvas = new SolidBrush(WindowTheme.Background))
                    graphics.FillRectangle(canvas, slide.FromRight ? 0 : panel, 0, Width - panel, height);
                if(slide.Inspector is{} layout)
                {
                    var frame=Interpolate(layout.BeforeFrame,layout.AfterFrame);
                    var tools=Interpolate(layout.Timeline.BeforeTools,layout.Timeline.AfterTools);
                    var sourceY=layout.AfterFrame.Bottom;
                    Slice(graphics,_after!,new Rectangle(frame.X,frame.Bottom,frame.Width,Math.Max(0,tools.Top-frame.Bottom)),
                        new Rectangle(layout.AfterFrame.X,sourceY,layout.AfterFrame.Width,Math.Max(0,layout.Timeline.AfterTools.Top-sourceY)));
                }
                if(slide.Inspector is{} resize)
                {
                    var frame=Interpolate(resize.BeforeFrame,resize.AfterFrame);
                    EditorPreviewFrame.PaintSurface(graphics,frame,WindowTheme.Background,resize.Video.Canvas);
                    DrawPreview(graphics,resize.Video);
                    DrawInspectorTimeline(graphics,resize.Timeline);
                }
                DrawInspector(graphics,slide,panel,height);graphics.Restore(state);return;
            }
            if (slide.FromRight)
            {
                DrawContent(graphics, slide, new RectangleF(0, 0, Width - panel, height));
                var expanded = slide.To >= slide.From ? _after! : _before!;
                Slice(graphics, expanded, new RectangleF(Width - panel, 0, maximum, height), new RectangleF(Width - maximum, 0, maximum, height));
            }
            else
            {
                if(_kind==NavigationMotion.Sidebar&&Canvas?.Controls.OfType<NavigationSidebar>().FirstOrDefault() is{} surface)
                {
                    var backdrop=graphics.Save();graphics.SetClip(new RectangleF(0,0,panel,height),System.Drawing.Drawing2D.CombineMode.Intersect);
                    surface.PaintSidebarSurface(graphics,new Rectangle(0,0,(int)Math.Ceiling(panel),height));graphics.Restore(backdrop);
                }
                if(_kind==NavigationMotion.Sidebar&&Canvas?.Controls.OfType<NavigationSidebar>().FirstOrDefault() is{} navigation)
                    DrawNavigation(graphics,navigation,panel);
                else
                {
                    Slice(graphics,_after!,new RectangleF(0,0,slide.To,height),new RectangleF(0,0,slide.To,height));
                    Slice(graphics,_before!,new RectangleF(0,0,slide.From,height),new RectangleF(0,0,slide.From,height),(float)(1-Eased));
                }
                DrawContent(graphics, slide, new RectangleF(panel, 0, Width - panel, height));
            }
            DrawPanelToggle(graphics,slide,panel,height);
            using var border = new Pen(WindowTheme.Border); var edge = slide.FromRight ? Width - panel : panel - 1;
            if(_kind==NavigationMotion.Sidebar){var inset=(int)Math.Ceiling(18*DeviceDpi/96d);WindowTheme.DrawFadingDivider(graphics,(int)Math.Round(edge),inset,Math.Max(0,height-inset),DeviceDpi);}
            else graphics.DrawLine(border, edge,0,edge,height);graphics.Restore(state);
        }
        private void PaintDockGlow(Graphics graphics,PanelSlide slide)
        {
            // Keep borders subdued and calm during sidebar collapse/expand instead of flashing or jumping.
            if (_kind == NavigationMotion.Sidebar) return;
            if(slide.DockBorders is not {} borders)return;
            var state=graphics.Save();
            graphics.SmoothingMode=SmoothingMode.AntiAlias;
            for(var index=0;index<borders.Count;index++)
            {
                var border=borders[index];
                if(border.After.IsEmpty)continue;
                var bounds=Interpolate(border.Before.IsEmpty?border.After:border.Before,border.After);
                using var edge = WindowTheme.Round(RectangleF.Inflate(bounds, -1.25f, -1.25f), index == 0 ? 24 : 22);
                AccentPerimeter.Paint(graphics, bounds, edge, DeviceDpi / 96f, index == 0, WindowTheme.RecordingBorder, containGlow: true);
            }
            graphics.Restore(state);
        }
        private void DrawPanelToggle(Graphics graphics,PanelSlide slide,float panel,int height)
        {
            if (slide.Toggle is { } toggle)
            {
                var offset = slide.FromRight ? Width - panel : 0;
                var x = offset + (float)(ToggleLeft ?? 0);
                var y = (float)(ToggleTop ?? toggle.From.Top);
                var w = (float)(toggle.From.Width + (toggle.To.Width - toggle.From.Width) * PanelProgress);
                var h = (float)(toggle.From.Height + (toggle.To.Height - toggle.From.Height) * PanelProgress);
                var mask = slide.FromRight ? new RectangleF(offset + toggle.From.X, toggle.From.Y, w, h) : new RectangleF(0, 0, panel, Math.Max(toggle.From.Bottom, y + Math.Max(toggle.From.Height, toggle.To.Height)) + 2);
                if(Canvas?.Controls.OfType<NavigationSidebar>().FirstOrDefault() is{} sidebar)
                {
                    var background=graphics.Save();graphics.SetClip(mask,System.Drawing.Drawing2D.CombineMode.Intersect);
                    PaintSidebarBackground(graphics,panel,height);graphics.Restore(background);
                }
                else{using var fill=new SolidBrush(WindowTheme.Shell);graphics.FillRectangle(fill,mask);}
                var arrow = graphics.Save(); graphics.SmoothingMode = SmoothingMode.AntiAlias;
                var iw = Math.Max(1, (int)Math.Round(w));
                var ih = Math.Max(1, (int)Math.Round(h));
                graphics.TranslateTransform(x + w / 2f, y + h / 2f); graphics.RotateTransform((float)(ToggleAngle ?? 0));
                AppIcons.DrawPaneToggle(graphics, new Rectangle(-iw / 2, -ih / 2, iw, ih), WindowTheme.Secondary, "\uE76B"); graphics.Restore(arrow);
                if (!slide.FromRight && Canvas?.FindForm() is RecorderWindow rw)
                {
                    var collapsedW = UiScale.SidebarCollapsedWidth;
                    var expandedW = UiScale.SidebarExpandedWidth;
                    var open = Math.Clamp((panel - collapsedW) / Math.Max(1f, expandedW - collapsedW), 0.0, 1.0);
                    LaunchArtwork.DrawSidebarBrandTransition(graphics, rw.SidebarBrandBounds(forceExpanded: true), rw.CollapsedBrandClipBounds(), panel, open);
                }
            }
        }
        private static void DrawNavigation(Graphics graphics,NavigationSidebar navigation,float width)
        {
            var collapsedWidth = UiScale.SidebarCollapsedWidth;
            var expandedWidth = UiScale.SidebarExpandedWidth;
            var open = Math.Clamp((width - collapsedWidth) / Math.Max(1, expandedWidth - collapsedWidth), 0, 1);
            var navDelta = UiScale.Px(82, 60) - UiScale.Px(54, 40);
            foreach(var button in navigation.Controls.OfType<RoundedButton>().Where(b=>b.Name!="ToggleSidebar"&&b.Visible))
            {
                var top = button.Text == "Help"
                    ? button.Top
                    : button.CompactNavigation
                        ? (int)Math.Round(button.Top - navDelta * open)
                        : (int)Math.Round(button.Top + navDelta * (1.0 - open));
                var collapsedPad = UiScale.Px(10, 7);
                var expandedPad = UiScale.Px(14, 10);
                var pad = collapsedPad + (expandedPad - collapsedPad) * open;
                var bounds = new RectangleF(pad, top, Math.Max(1, width - pad * 2), button.Height);
                var state=graphics.Save();graphics.SetClip(bounds,CombineMode.Intersect);
                if(navigation.IsDestination(button)){using var pill=WindowTheme.Round(bounds,8);using var fill=new SolidBrush(WindowTheme.AccentSurface);graphics.FillPath(fill,pill);}
                var colour=navigation.IsDestination(button)?WindowTheme.AccentSelected:WindowTheme.Secondary;
                var iconWidth = UiScale.Px(28, 20);
                var icon = new Rectangle((collapsedWidth - iconWidth) / 2, top, iconWidth, button.Height);
                navigation.PaintNavigationIcon(graphics, button, button.Glyph, icon, colour);
                if(open>0)
                {
                    graphics.SetClip(new RectangleF(icon.Right,top,Math.Max(0,bounds.Right-icon.Right),button.Height),CombineMode.Intersect);
                    var textLeft = expandedPad + UiScale.Px(10, 7) + iconWidth + UiScale.Px(10, 5);
                    WindowTheme.DrawText(graphics, button.Text, button.Font,
                        new Rectangle(textLeft, top, Math.Max(1, expandedWidth - textLeft - UiScale.Px(6, 4)), button.Height),
                        colour, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis, transparentSurface: true);
                }
                graphics.Restore(state);
            }
        }
        private void DrawInspector(Graphics graphics,PanelSlide slide,float width,int height)
        {
            var left = slide.FromRight ? Width - width : 0;
            var bounds=new Rectangle((int)Math.Round(left),0,Math.Max(1,(int)Math.Round(width)-1),height-1);
            WindowTheme.DrawPanel(graphics,bounds);
            var paneState=graphics.Save();
            using var paneClip=WindowTheme.Round(bounds,WindowTheme.PanelRadius);
            graphics.SetClip(paneClip,CombineMode.Intersect);
            var opening=slide.To>slide.From;var maximum=Math.Max(slide.From,slide.To);
            var expanded=opening?_after!:_before!;
            // Closing content leaves before the icons occupy the rail. Opening
            // retains its existing clipped reveal.
            var contentOpacity=(float)(InspectorContentOpacity??1);
            Layer(expanded,maximum,left,contentOpacity,opening?slide.Toggle?.To:slide.Toggle?.From);
            // The rail is the fixed edge the tools open from.
            if(slide.Inspector is{} fixedRail)Slice(graphics,_after!,fixedRail.Rail,fixedRail.Rail);
            if(slide.Inspector is{} shareLayout && shareLayout.Share.Button.Visible)
            {
                var share=shareLayout.Share;var target=Interpolate(share.Before,share.After);
                _sharePainter??=new RoundedButton(share.Button.Text,true){AutoSize=false,MinimumSize=Size.Empty,RaisedSurface=true,AnimatedBorder=true};
                _sharePainter.AccentTint=share.Button.AccentTint;_sharePainter.Font=share.Button.Font;_sharePainter.WithIcon(share.Button.Glyph!);_sharePainter.MinimumSize=Size.Empty;
                var shareState=graphics.Save();graphics.TranslateTransform(target.X,target.Y);
                _sharePainter.PaintMorphingAction(graphics,target.Size,opening?Eased:1-Eased);graphics.Restore(shareState);
            }
            if(slide.Toggle is{} toggle)
            {
                var arrow=graphics.Save();graphics.SmoothingMode=SmoothingMode.AntiAlias;
                var y=(float)(toggle.From.Top+(toggle.To.Top-toggle.From.Top)*Eased);
                if(toggle.Button is{} button){graphics.TranslateTransform((float)ToggleLeft!.Value,y);button.PaintRotatingIcon(graphics,ToggleAngle!.Value,toggle.Glyph);}
                else{graphics.TranslateTransform((float)ToggleLeft!.Value+toggle.From.Width/2f,y+toggle.From.Height/2f);graphics.RotateTransform((float)ToggleAngle!.Value);AppIcons.Draw(graphics,"\uE76B",new Rectangle(-10,-10,20,20),WindowTheme.Secondary);}
                graphics.Restore(arrow);
            }
            graphics.Restore(paneState);
            void Layer(TransitionSurface frame,int sourceWidth,float offset,float opacity,Rectangle? arrow)
            {
                if(opacity<=0)return;
                var state=graphics.Save();
                // Keep the live pane's padding exposed as the snapshot is cropped.
                // Expanded control backgrounds must not slide beneath the rail edge.
                graphics.SetClip(new RectangleF(left+2,2,Math.Max(1,width-4),height-4),CombineMode.Intersect);
                if(slide.Inspector is{} pane)graphics.ExcludeClip(pane.Rail);
                if(slide.Inspector is{} sharePane && sharePane.Share.Button.Visible){var excludeShare=opening?sharePane.Share.After:sharePane.Share.Before;excludeShare.Offset((int)Math.Round(offset-(slide.FromRight?Width-sourceWidth:0)),0);graphics.ExcludeClip(excludeShare);}
                if(slide.Toggle is{} movingToggle)
                {
                    var moving=Interpolate(movingToggle.From,movingToggle.To);moving.Inflate(3,3);graphics.ExcludeClip(moving);
                }
                if(arrow is{} exclude){exclude.Offset((int)Math.Round(offset - (slide.FromRight ? Width-sourceWidth : 0)),0);graphics.ExcludeClip(exclude);}
                Slice(graphics,frame,new RectangleF(offset+1,1,sourceWidth-2,height-2),new RectangleF(slide.FromRight ? Width-sourceWidth+1 : 1,1,sourceWidth-2,height-2),opacity);
                graphics.Restore(state);
            }
        }
        private void DrawContent(Graphics graphics, PanelSlide slide, RectangleF destination)
        {
            var after = new RectangleF(slide.FromRight ? 0 : slide.To, 0, Width - slide.To, destination.Height);
            // Only the horizontal destination edges move. The pixels stay opaque,
            // and the target layout has settled by the final frame.
            if(!slide.FromRight && slide.FixedRight is {} anchor && anchor.X>Math.Max(destination.X,after.X) &&
                anchor.X<Width && anchor.Y>0 && anchor.Y<destination.Height)
            {
                Slice(graphics,_after!,new RectangleF(destination.X,0,destination.Width,anchor.Y),
                    new RectangleF(after.X,0,after.Width,anchor.Y));
                var clips = RectangleF.FromLTRB(destination.X, anchor.Y, anchor.X, destination.Bottom);
                Slice(graphics, _after!, clips, RectangleF.FromLTRB(after.X, anchor.Y, anchor.X, after.Bottom));
                var right=new RectangleF(anchor.X,anchor.Y,Width-anchor.X,destination.Height-anchor.Y);
                Slice(graphics,_after!,right,right);
            }
            else Slice(graphics, _after!, destination, after);
            if (_kind == NavigationMotion.Sidebar) DrawSidebarClipCards(graphics, slide, _after!, PanelProgress);
        }
        private static void DrawSidebarClipCards(Graphics graphics, PanelSlide slide, TransitionSurface after, double progress)
        {
            if (slide.ClipCards is not { Count: > 0 } cards || slide.ClipViewport is not { } viewport) return;
            var state = graphics.Save();
            graphics.SetClip(viewport.Interpolate(progress), CombineMode.Intersect);
            foreach (var card in cards)
            {
                var bounds = card.Interpolate(progress);
                if (bounds.Width <= 0 || bounds.Height <= 0) continue;
                var frame = card.At(progress);
                var cardState = graphics.Save();
                using (var cardShape = WindowTheme.Round(bounds, Math.Min(frame.CardRadius, Math.Min(bounds.Width, bounds.Height) / 2)))
                {
                    graphics.SetClip(cardShape, CombineMode.Intersect);
                    if (card.CardImage is { } cardImage)
                        graphics.DrawImage(cardImage, bounds, new RectangleF(0, 0, cardImage.Width, cardImage.Height), GraphicsUnit.Pixel);
                    else Slice(graphics, after, bounds, card.After);
                }
                graphics.Restore(cardState);
                var layout = card.PreviewLayout(progress);
                var content = card.PreviewContent(progress);
                if (layout.Width <= 0 || layout.Height <= 0 || content.Width <= 0 || content.Height <= 0) continue;
                var previewState = graphics.Save();
                using var shape = WindowTheme.Round(layout, card.PreviewRadius);
                graphics.SetClip(shape, CombineMode.Intersect);
                using (var background = new SolidBrush(WindowTheme.MediaBackground)) graphics.FillRectangle(background, layout);
                graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                if (card.PreviewImage is { } previewImage)
                    graphics.DrawImage(previewImage, content, card.PreviewSource(progress), GraphicsUnit.Pixel);
                else
                    graphics.DrawImage(after.Image, Rectangle.Round(content), card.PreviewAfter, GraphicsUnit.Pixel);
                graphics.Restore(previewState);
                if (card.PreviewImage is not null && card.SelectionOverlay is { } selection)
                    graphics.DrawImage(selection, card.SelectionLayout(progress));
                if (!card.FooterAfter.IsEmpty)
                {
                    var footer = card.FooterLayout(progress);
                    if (footer.Width > 0 && footer.Height > 0)
                    {
                        graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                        if (card.FooterImage is { } footerImage)
                            graphics.DrawImage(footerImage, footer, new RectangleF(0, 0, footerImage.Width, footerImage.Height), GraphicsUnit.Pixel);
                        else graphics.DrawImage(after.Image, footer, card.FooterAfter, GraphicsUnit.Pixel);
                    }
                }
                var durationBounds = frame.DurationBounds;
                if (card.DurationOverlay is { } duration && durationBounds.Width > 0 && durationBounds.Height > 0)
                {
                    graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                    graphics.DrawImage(duration, durationBounds);
                }
                WindowTheme.DrawVideoGlassFrame(graphics, layout, frame.PreviewRadius, frame.PreviewHover);
                var unreadBounds = frame.UnreadBadgeBounds;
                if (card.UnreadOverlay is { } unread && unreadBounds.Width > 0 && unreadBounds.Height > 0)
                {
                    graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                    graphics.DrawImage(unread, unreadBounds);
                }
            }
            graphics.Restore(state);
        }
        internal void Clear() { LiveReveal=false;_emptyRow?.Dispose();_emptyRow=null; Opacity=1; var oldRegion=Region;Region=null;oldRegion?.Dispose();_motion.Stop(); _painted = null; _before?.Dispose(); _after?.Dispose(); _expansionRenderer?.ReleaseFrames(); if (_slide?.ClipCards is {} cards) foreach(var card in cards){card.CardImage?.Dispose();card.FooterImage?.Dispose();} SetStyle(ControlStyles.OptimizedDoubleBuffer,true); _before = _after = null; _slide = null;_initialCursor=null;_tools=null;_origin=_clipViewport=null;Canvas=null; _hint = false;_sidebarFrame?.Dispose();_sidebarBackdrop?.Dispose();_sidebarFrame=_sidebarBackdrop=null;_inspectorFrame?.Dispose();_inspectorFrame=null;_dockGlow?.Dispose();_dockGlow=null; }
        protected override void Dispose(bool disposing) { if (disposing) { Clear(); _sharePainter?.Dispose(); _inspectorIconFont.Dispose(); _expansionRenderer?.Dispose(); _motion.Dispose(); } base.Dispose(disposing); }
        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams { get { var parameters = base.CreateParams; parameters.ExStyle |= 0x08000080; return parameters; } }
    }
}
