using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using InstantReplay.Poc.Diagnostics;

namespace InstantReplay.Tray;

internal sealed partial class ClipGallery : ScrollableControl
{
    private sealed record Thumbnail(Bitmap Image, ClipMetadata Metadata, Bitmap? AppIcon) : IDisposable
    {
        private Bitmap? _raster;
        private TransitionSurface? _card, _altCard, _posterSurface;
        private int _palette, _altPalette;
        internal long RasterBytes => 4L * (Image.Width * Image.Height + (_raster?.Width ?? 0) * (_raster?.Height ?? 0)
            + (_card?.Width ?? 0) * (_card?.Height ?? 0) + (_altCard?.Width ?? 0) * (_altCard?.Height ?? 0)
            + (_posterSurface?.Width ?? 0) * (_posterSurface?.Height ?? 0));
        internal TransitionSurface Card(Size size, int dpi, int palette, Action<Graphics> paint)
        {
            if (_card?.Width == size.Width && _card.Height == size.Height && _palette == palette) return _card;
            if (_altCard?.Width == size.Width && _altCard.Height == size.Height && _altPalette == palette)
            {
                (_card, _altCard) = (_altCard, _card);
                (_palette, _altPalette) = (_altPalette, _palette);
                return _card;
            }
            _altCard?.Dispose();
            _altCard = _card;
            _altPalette = _palette;
            _card = new TransitionSurface(size.Width, size.Height);
            _card.Image.SetResolution(dpi, dpi);
            using var graphics = Graphics.FromImage(_card.Image);
            paint(graphics);
            graphics.Flush(System.Drawing.Drawing2D.FlushIntention.Sync);
            _palette = palette;
            return _card;
        }
        internal TransitionSurface? TryCard(Size size, int palette)
        {
            if (_card?.Width == size.Width && _card.Height == size.Height && _palette == palette) return _card;
            if (_altCard?.Width == size.Width && _altCard.Height == size.Height && _altPalette == palette) return _altCard;
            return null;
        }
        internal TransitionSurface PosterSurface()
        {
            if (_posterSurface is not null) return _posterSurface;
            _posterSurface = new TransitionSurface(Image.Width, Image.Height);
            using var g = Graphics.FromImage(_posterSurface.Image);
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImageUnscaled(Image, 0, 0);
            g.Flush(System.Drawing.Drawing2D.FlushIntention.Sync);
            return _posterSurface;
        }
        internal Bitmap Raster(Size size, bool cover)
        {
            cover &= Image.Width >= Image.Height;
            if(_raster?.Size==size)return _raster;
            _raster?.Dispose(); _raster=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppRgb);
            using var graphics=Graphics.FromImage(_raster); graphics.Clear(Color.Black);
            graphics.InterpolationMode=InterpolationMode.HighQualityBicubic; graphics.PixelOffsetMode=PixelOffsetMode.HighQuality;
            var scale=cover?Math.Max(size.Width/(double)Image.Width,size.Height/(double)Image.Height):Math.Min(size.Width/(double)Image.Width,size.Height/(double)Image.Height);
            var width=(int)(Image.Width*scale); var height=(int)(Image.Height*scale);
            graphics.DrawImage(Image,new Rectangle((size.Width-width)/2,cover?0:(size.Height-height)/2,width,height)); return _raster;
        }
        internal void ReleaseDerived() { _card?.Dispose(); _card = null; _altCard?.Dispose(); _altCard = null; _posterSurface?.Dispose(); _posterSurface = null; _raster?.Dispose(); _raster = null; }
        public void Dispose() { _card?.Dispose(); _altCard?.Dispose(); _posterSurface?.Dispose(); _raster?.Dispose(); Image.Dispose(); AppIcon?.Dispose(); }
    }
    private readonly Dictionary<string, Thumbnail> _thumbnails = new();
    private readonly LinkedList<string> _lru = new();
    private readonly HashSet<string> _pending = [];
    private readonly HashSet<string> _failed = [];
    private readonly HashSet<Task> _jobs = [];
    private readonly Dictionary<string, SavedClip> _queue = new();
    private int _workers;
    private Task _thumbnailPresentation = Task.CompletedTask;

    internal async Task DeferThumbnailLoadingAsync(Task presentation)
    {
        _thumbnailPresentation = presentation;
        await presentation;
        if (!IsDisposed && ReferenceEquals(_thumbnailPresentation, presentation)) QueueNearbyThumbnails();
    }
    private TaskCompletionSource _thumbnailChanged = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ClipThumbnailCache _cache;
    private readonly Action<string, Exception> _log;
    private readonly ClipHoverPreview _hoverPreview;
    private readonly bool _compact;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]internal bool FlatDashboard{get;set;}
    private bool _narrowDashboard;
    internal void SetDashboardLayout(bool narrow)
    {
        if (_narrowDashboard == narrow) return;
        _narrowDashboard = narrow; UpdateExtent(); Invalidate();
    }
    private CancellationTokenSource _loading = new();
    private IReadOnlyList<SavedClip> _clips = [];
    private Dictionary<string, int> _indexes = new(StringComparer.OrdinalIgnoreCase);
    private string? _selected;
    private bool _keyboardSelection;
    private bool HasCardSelection(SavedClip clip) => SelectionMode ? _marked.Contains(clip.Path) :
        _keyboardSelection && Focused && clip.Path == _selected;
    private readonly HashSet<string> _marked = new(StringComparer.OrdinalIgnoreCase);
    internal bool SelectionMode { get; private set; }
    internal IReadOnlyList<SavedClip> MarkedClips => _clips.Where(clip => _marked.Contains(clip.Path)).ToArray();
    internal event Action? SelectionChanged;
    internal event Action? DeleteRequested;
    internal event Action<SavedClip, Point>? ClipMenuRequested;
    internal event Action<SavedClip>? SelectionRequested;
    internal void MarkPath(string path)
    {
        if (!_indexes.TryGetValue(path, out var index)) return;
        if (!SelectionMode) SetSelectionMode(true);
        if (_marked.Add(path)) { SelectionChanged?.Invoke(); Invalidate(); }
        SelectPath(path);
    }
    private readonly UiMotion _selectionMotion=new();
    private double _selectionAmount;
    internal void SetSelectionMode(bool enabled,bool animate=true)
    {
        if (_compact) return;
        _hoverPreview.Stop(this); SelectionMode = enabled; _marked.Clear();
        var start=_selectionAmount;var end=enabled?1d:0;
        if(animate)_selectionMotion.Start(MotionTokens.DisclosureMs,t=>{_selectionAmount=start+(end-start)*t;Invalidate();});
        else{_selectionMotion.Stop();_selectionAmount=end;}
        SelectionChanged?.Invoke(); Invalidate();
    }
    internal bool AllUneditedMarked =>
        _clips.Any(clip => !clip.IsEdited) &&
        _clips.Where(clip => !clip.IsEdited).All(clip => _marked.Contains(clip.Path));

    internal void ToggleUnedited()
    {
        if (!AllUneditedMarked) { SelectAll(nonEditedOnly: true); return; }
        foreach (var clip in _clips.Where(clip => !clip.IsEdited)) _marked.Remove(clip.Path);
        SelectionChanged?.Invoke();
        Invalidate();
        AccessibilityNotifyClients(AccessibleEvents.SelectionWithin, -1);
    }

    internal void SelectAll(bool nonEditedOnly = false)
    {
        if (_compact) return;
        _hoverPreview.Stop(this);if(!SelectionMode)SetSelectionMode(true); _marked.Clear();
        foreach (var clip in _clips.Where(clip => !nonEditedOnly || !clip.IsEdited)) _marked.Add(clip.Path);
        SelectionChanged?.Invoke(); Invalidate(); AccessibilityNotifyClients(AccessibleEvents.SelectionWithin, -1);
    }
    internal void ClearSelection() { _selected=null; _marked.Clear(); SelectionChanged?.Invoke(); Invalidate(); }
    private void ToggleMarked(int index)
    {
        if (index < 0 || index >= _clips.Count) return;
        var path = _clips[index].Path;
        if (!_marked.Add(path)) _marked.Remove(path);
        SelectionChanged?.Invoke(); Invalidate(); AccessibilityNotifyClients(AccessibleEvents.Selection, index + 1);
    }
    private int _hover = -1;
    private int _pressed = -1;
    private Point? _fileDragOrigin;
    private ClipDragPreview? _fileDragPreview;
    private bool _fileDragging;
    private double _press;
    private readonly UiMotion _pressMotion = new();
    private readonly UiMotion _hoverMotion = new();
    private readonly Dictionary<int, double> _hoverLevels = new();
    private bool _suspended;
    private readonly ScrollMotion _scrollMotion;
    private bool _applyingScroll;
    private RoundedButton? _footerAction;
    internal void AddFooterAction(Action openLibrary)
    {
        var button = new RoundedButton("Show all") { Name = "ShowAllSavedClipsFooter", Borderless = true,
            HoverGrow = true, AutoSize = false, MinimumSize = Size.Empty, Visible = false };
        button.Click += (_, _) => openLibrary();
        _footerAction = button;
        Controls.Add(button);
    }
    private void PositionFooter()
    {
        if (_footerAction is not { } button) return;
        var height = 30 * DeviceDpi / 96;
        var width = 83 * DeviceDpi / 96;
        var bottom = _contentHeight - _scrollOffset;
        button.Bounds = new Rectangle(Math.Max(0, ClientSize.Width - Inset - width), bottom - height, width, height);
        button.Visible = _clips.Count > 0 && _scrollOffset > 0 && bottom - height < ClientSize.Height;
    }
    private int _scrollOffset, _contentHeight, _nearbyFirst = -1, _nearbyLast = -1;
    private bool _updatingScrollBar;
    private Rectangle[] _cardLayout = [];
    private sealed record DateHeading(DateTime Date, int Count, Rectangle Bounds, int FirstIndex, string? Game = null);
    private readonly List<DateHeading> _dateHeadings = [];
    internal bool GroupByDate { get; private set; } = true;
    internal bool GroupByGame { get; private set; }
    internal bool ListMode { get; private set; }
    internal void SetListMode(bool list)
    {
        if (_compact || ListMode == list) return;
        _hoverPreview.Stop(this); _scrollMotion.Stop();
        var before = Enumerable.Range(0, _cardLayout.Length).Select(CardBounds).ToArray();
        var previousScroll = _scrollOffset;
        var oldHeadings = _dateHeadings.ToArray();
        var wasList = ListMode;
        StopReflow();
        var anchor = VisibleRange(ClientRectangle).First;
        var offset = anchor < _cardLayout.Length ? _scrollOffset - _cardLayout[anchor].Top : 0;
        ListMode = list;
        if (list) { GroupByDate = false; GroupByGame = false; }
        UpdateExtent();
        if (anchor < _cardLayout.Length)
        {
            var target = Math.Max(0, _cardLayout[anchor].Top + Math.Clamp(offset, -40, 40));
            AutoScrollPosition = new(0, target);
        }
        StartReflow(before, previousScroll, oldHeadings, fromList: wasList);
        QueueNearbyThumbnails(); Invalidate(); AccessibilityNotifyClients(AccessibleEvents.Reorder, -1);
    }
    internal void SetDateGrouping(bool grouped)
    {
        if (_compact || GroupByDate == grouped && !GroupByGame && !ListMode) return;
        _hoverPreview.Stop(this); _scrollMotion.Stop();
        var before = Enumerable.Range(0,_cardLayout.Length).Select(CardBounds).ToArray();
        var previousScroll = _scrollOffset;
        var oldHeadings = _dateHeadings.ToArray();
        var wasList = ListMode;
        StopReflow();
        var anchor = VisibleRange(ClientRectangle).First;
        var offset = anchor < _cardLayout.Length ? _scrollOffset - _cardLayout[anchor].Top : 0;
        ListMode = false; GroupByDate = grouped; GroupByGame = false; UpdateExtent();
        if (anchor < _cardLayout.Length)
        {
            var target = _cardLayout[anchor].Top + offset;
            if (grouped && (anchor == 0 || _clips[anchor - 1].SavedAt.Date != _clips[anchor].SavedAt.Date))
                target = _dateHeadings.First(section => section.Date == _clips[anchor].SavedAt.Date).Bounds.Top;
            AutoScrollPosition = new(0, target);
        }
        StartReflow(before,previousScroll,oldHeadings, fromList: wasList);
        QueueNearbyThumbnails(); Invalidate(); AccessibilityNotifyClients(AccessibleEvents.Reorder, -1);
    }
    internal Bitmap? CopyPoster(SavedClip clip) => _thumbnails.TryGetValue(Key(clip),out var image) ? new Bitmap(image.Image) : null;
    internal Dictionary<string, SidebarClipCardFrame> SidebarCards(Control shell)
    {
        var cards = new Dictionary<string, SidebarClipCardFrame>(StringComparer.OrdinalIgnoreCase);
        if (!Visible || !IsHandleCreated) return cards;
        var (first, last) = VisibleRange(ClientRectangle);
        for (var index = first; index < last; index++)
        {
            var card = PresentedCardBounds(index);
                var layoutCard = CardBounds(index);
            card.Offset(0, AutoScrollPosition.Y);
            if (card.Width > 0 && card.Height > 0 && card.IntersectsWith(ClientRectangle))
            {
                var preview = PosterBounds(card);
                var asList = RenderAsList(card);
                var cardBounds = shell.RectangleToClient(RectangleToScreen(card));
                var previewBounds = shell.RectangleToClient(RectangleToScreen(preview));
                var footer = asList ? Rectangle.Empty : shell.RectangleToClient(RectangleToScreen(
                    new Rectangle(preview.Left, preview.Bottom, preview.Width, Math.Max(0, card.Bottom - preview.Bottom - 1))));
                var sourceSize = _thumbnails.TryGetValue(Key(_clips[index]), out var thumbnail) ? thumbnail.Image.Size : Size.Empty;
                var underlay = _compact && !FlatDashboard ? WindowTheme.Surface : _compact ? BackColor : WindowTheme.Surface;
                var scale = card.Width / (float)Math.Max(1, layoutCard.Width);
                var unread = UnreadAmount(_clips[index]) > 0 ? UnreadBounds(preview, DeviceDpi) : Rectangle.Empty;
                var duration = !asList && _thumbnails.TryGetValue(Key(_clips[index]), out var durationThumb)
                    ? DurationBounds(preview, durationThumb.Metadata.Duration) : Rectangle.Empty;
                cards[_clips[index].Path] = new(_clips[index].Path, cardBounds, previewBounds, previewBounds, previewBounds, sourceSize,
                    MediaRadius * scale, footer, underlay, CardRadius * scale, (float)_hoverLevels.GetValueOrDefault(index), duration, unread);
            }
        }
        return cards;
    }
    internal Bitmap? CopySidebarPreview(string path)
    {
        if (!_indexes.TryGetValue(path, out var index) || index >= _clips.Count) return null;
        var clip = _clips[index];
        return _hoverPreview.CopyFrameFor(clip) ??
            (_thumbnails.TryGetValue(Key(clip), out var thumbnail) ? new Bitmap(thumbnail.Image) : null);
    }
    internal Bitmap? CopySidebarSelectionOverlay(string path)
    {
        if (_compact || !_indexes.ContainsKey(path)) return null;
        var overlay = new Bitmap(28, 28, PixelFormat.Format32bppPArgb);
        using var graphics = Graphics.FromImage(overlay);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        DrawSelectionBadge(graphics, new Rectangle(-9, -9, 0, 0), SelectionMode && _marked.Contains(path));
        return overlay;
    }
    internal Bitmap? CopySidebarDurationOverlay(string path)
    {
        if (!_indexes.TryGetValue(path, out var index) || (uint)index >= _clips.Count ||
            !_thumbnails.TryGetValue(Key(_clips[index]), out var thumbnail) || RenderAsList(PresentedCardBounds(index))) return null;
        var duration = thumbnail.Metadata.Duration;
        var bounds = DurationBounds(Rectangle.Empty, duration);
        var overlay = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppPArgb);
        using var graphics = Graphics.FromImage(overlay);
        graphics.Clear(Color.Transparent);
        PaintDuration(graphics, new Rectangle(0, 6, bounds.Width + 7, 23), duration);
        return overlay;
    }
    internal Bitmap? CopySidebarUnreadOverlay(string path)
    {
        if (!_indexes.TryGetValue(path, out var index) || (uint)index >= _clips.Count) return null;
        var clip = _clips[index];
        if (UnreadAmount(clip) <= 0) return null;
        var size = UnreadBounds(Rectangle.Empty, DeviceDpi).Size;
        var overlay = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        using var graphics = Graphics.FromImage(overlay);
        graphics.Clear(Color.Transparent);
        DrawUnread(graphics, new Rectangle(0, size.Height / 2, size.Width * 3 / 4, 0), clip);
        return overlay;
    }
    internal Rectangle SidebarViewport(Control shell) => shell.RectangleToClient(RectangleToScreen(ClientRectangle));

    internal Rectangle? VisibleClipBounds(SavedClip clip)
    {
        if (!Visible || !IsHandleCreated || !_indexes.TryGetValue(clip.Path, out var index) || index >= _cardLayout.Length) return null;
        var bounds = PresentedCardBounds(index); bounds.Offset(0, AutoScrollPosition.Y);
        bounds = Rectangle.Intersect(bounds, ClientRectangle);
        return bounds.Width > 0 && bounds.Height > 0 ? RectangleToScreen(bounds) : null;
    }
    // Owner-drawn content scrolls in one buffered paint. Native AutoScroll used
    // ScrollWindowEx to copy old pixels before painting, exposing torn card edges.
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public new Point AutoScrollPosition
    {
        get => new(0,-_scrollOffset);
        set
        {
            _scrollOffset=Math.Clamp(value.Y,0,Math.Max(0,_contentHeight-ClientSize.Height));
            if (!_applyingScroll) CommitScrollChrome();
            else
            {
                if (_footerAction is { } footer && (footer.Visible || _scrollOffset + Height > _contentHeight - footer.Height)) PositionFooter();
                if (IsHandleCreated)
                {
                    var info = new ScrollInfo { Size = (uint)Marshal.SizeOf<ScrollInfo>(), Mask = 4, Position = _scrollOffset };
                    SetScrollInfo(Handle, 1, ref info, false);
                    var now = System.Diagnostics.Stopwatch.GetTimestamp();
                    if (System.Diagnostics.Stopwatch.GetElapsedTime(_lastScrollChromeTick, now).TotalMilliseconds >= 16)
                    {
                        _lastScrollChromeTick = now;
                        FloatingScrollSurface.Paint(Handle, this);
                    }
                }
            }
            Invalidate();
        }
    }
    private long _lastScrollChromeTick;
    private void CommitScrollChrome()
    {
        PositionFooter();
        if (!IsHandleCreated) return;
        var info = new ScrollInfo { Size = (uint)Marshal.SizeOf<ScrollInfo>(), Mask = 4, Position = _scrollOffset };
        SetScrollInfo(Handle, 1, ref info, true);
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct ScrollInfo { public uint Size,Mask; public int Minimum,Maximum; public uint Page; public int Position,Track; }
    [DllImport("user32.dll")] private static extern int SetScrollInfo(nint window,int bar,ref ScrollInfo info,bool redraw);
    [DllImport("user32.dll")] private static extern bool GetScrollInfo(nint window,int bar,ref ScrollInfo info);
    private void UpdateScrollBar()
    {
        if(!IsHandleCreated || _updatingScrollBar)return;
        _updatingScrollBar=true;
        try
        {
            for(var pass=0;pass<2;pass++)
            {
                var width=ClientSize.Width;
                BuildLayout();
                _scrollOffset=Math.Clamp(_scrollOffset,0,Math.Max(0,_contentHeight-ClientSize.Height));
                var info=new ScrollInfo { Size=(uint)Marshal.SizeOf<ScrollInfo>(),Mask=7,Maximum=Math.Max(0,_contentHeight-1),Page=(uint)Math.Max(1,ClientSize.Height),Position=_scrollOffset };
                SetScrollInfo(Handle,1,ref info,false); if(width==ClientSize.Width)break;
            }
        }
        finally { _updatingScrollBar=false; }
    }
    protected override void WndProc(ref Message message)
    {
        if (_fileDragging && message.Msg == 0x20)
        {
            ClipDragPreview.SetArrow();
            message.Result = 1;
            return;
        }
        if(message.Msg==0x0115)
        {
            StopReflow(); var code=message.WParam.ToInt32()&0xffff; var info=new ScrollInfo { Size=(uint)Marshal.SizeOf<ScrollInfo>(),Mask=16 };
            var position=code switch { 0=>_scrollOffset-48,1=>_scrollOffset+48,2=>_scrollOffset-ClientSize.Height,3=>_scrollOffset+ClientSize.Height,6=>0,7=>Math.Max(0,_contentHeight-ClientSize.Height),_=>_scrollOffset };
            if(code is 4 or 5 && GetScrollInfo(Handle,1,ref info)) { _scrollMotion.Stop(); AutoScrollPosition=new(0,info.Track); }
            else if(code!=8) _scrollMotion.Move(_scrollOffset,position-_scrollOffset,Math.Max(0,_contentHeight-ClientSize.Height));
            _hoverPreview.Stop(this); QueueNearbyThumbnails(); message.Result=0; return;
        }
        base.WndProc(ref message);
    }
    private Font _titleFont => UiScale.Font(10f, FontStyle.Bold, minPt: 7.75f);
    private Font _metaFont => UiScale.Font(9f, minPt: 7f);
    private int Gap => UiScale.Px(18, 12);
    // Reserve space for hover scale, lift and the glass rim at every outer edge.
    internal int Inset => UiScale.Px(22, 14);
    internal (int Left, int Right) PreviewRowEdges
    {
        get
        {
            var first = PosterBounds(new Rectangle(Inset, 0, CardWidth, CardHeight));
            var lastColumn = _compact
                ? Math.Max(0, Columns - 1)
                : Math.Max(0, Math.Min(Columns, _clips.Count) - 1);
            return (first.Left, first.Right + lastColumn * (CardWidth + Gap));
        }
    }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<SavedClip,bool>? IsUnread { get; set; }
    private readonly UiMotion _unreadMotion=new();
    private readonly Dictionary<string,double> _unreadDismissals=new(StringComparer.OrdinalIgnoreCase);
    internal void AnimateSeen(IEnumerable<SavedClip> clips)
    {
        foreach(var clip in clips)if(IsUnread?.Invoke(clip)==true)_unreadDismissals.TryAdd(clip.Path,1);
        if(_unreadDismissals.Count==0)return;
        var from=_unreadDismissals.ToArray();
        _unreadMotion.Start(240,t=>
        {
            foreach(var pair in from)_unreadDismissals[pair.Key]=pair.Value*(1-t);
            foreach(var pair in from)if(_indexes.TryGetValue(pair.Key,out var index))Invalidate(Rectangle.Inflate(UnreadBounds(PosterBounds(CardBounds(index)),DeviceDpi),3,3));
        },()=>{_unreadDismissals.Clear();Invalidate();});
    }
    internal event Action<SavedClip>? ClipOpened;
    internal IReadOnlyList<SavedClip> Clips => _clips;
    internal SavedClip? SelectedClip => _clips.FirstOrDefault(clip => clip.Path == _selected);
    internal int CachedThumbnailCount => _thumbnails.Count;

    internal ClipGallery(Action<string, Exception> log, ClipHoverPreview hoverPreview, ClipThumbnailCache? cache = null, bool compact = false)
    {
        _log = log; _hoverPreview = hoverPreview; _cache = cache ?? new(); _compact = compact; Dock = DockStyle.Fill; AutoScroll = false; TabStop = true;
        _scrollMotion = new ScrollMotion(position =>
        {
            _applyingScroll = true;
            // Let WM_PAINT coalesce with other input/compositor work. Forcing
            // Update here blocks the animation callback on every gallery paint.
            try { AutoScrollPosition = new Point(0, position); }
            finally { _applyingScroll = false; }
        }, () =>
        {
            CommitScrollChrome();
            QueueNearbyThumbnails();
            Invalidate();
            HoverCard(ClipHoverPreview.PointerOver(this) ? Hit(PointToClient(Cursor.Position)) : -1);
        }, interactive: true, highRefresh: true);
        Name = "SavedClips"; AccessibleName = "Saved clips thumbnail gallery"; AccessibleRole = AccessibleRole.List;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.Selectable, true);
        BackColor = WindowTheme.Background; ForeColor = WindowTheme.Text;
    }
    private static string Key(SavedClip clip) => $"{clip.Path}|{clip.Bytes}|{clip.SavedAt.Ticks}|{clip.Game}|{clip.Executable}";
    protected override void OnHandleCreated(EventArgs args) { base.OnHandleCreated(args); WindowTheme.DarkScrollbars(this); UpdateScrollBar(); }
    private int _dashboardReferenceWidth;
    internal void SetDashboardReferenceWidth(int width)
    {if(_dashboardReferenceWidth==width)return;_dashboardReferenceWidth=width;UpdateExtent();Invalidate();}
    private int LayoutWidth=>FlatDashboard&&_dashboardReferenceWidth>0?_dashboardReferenceWidth:ClientSize.Width;
    private int Columns => _compact ? Math.Clamp(LayoutWidth / UiScale.Px(150, 112), 1, _narrowDashboard ? 2 : 3) : ListMode ? 1 : Math.Max(1, (ClientSize.Width - 2 * Inset + Gap) / UiScale.Px(360, 260));
    private int CardWidth => Math.Max(_compact ? UiScale.Px(100, 76) : UiScale.Px(220, 170), (ClientSize.Width - 2 * Inset - (Columns - 1) * Gap) / Columns);
    private static RectangleF CardChrome(Rectangle card) => new(card.Left+1,card.Top+1,Math.Max(1,card.Width-2),Math.Max(1,card.Height-2));
    private float HoverScale(int index) => ListMode ? 1f : 1+(float)_hoverLevels.GetValueOrDefault(index)*.012f;
    private float HoverLift(int index) => (float)_hoverLevels.GetValueOrDefault(index)*(ListMode ? 1.5f : 3f)*DeviceDpi/96f;
    private Rectangle PresentedCardBounds(int index)
    {
        var card=CardBounds(index);if(_compact && _scrollMotion.Running || !UiMotion.Enabled)return card;
        var scale=HoverScale(index)*(index==_pressed?(float)(1-(1-MotionTokens.PressScale)*_press):1);
        return Rectangle.Round(new RectangleF(card.X+card.Width*(1-scale)/2,card.Y+card.Height*(1-scale)/2-HoverLift(index),card.Width*scale,card.Height*scale));
    }
    private void ApplyCardMotion(Graphics graphics,Rectangle card,int index)
    {
        var scale=HoverScale(index)*(index==_pressed?(float)(1-(1-MotionTokens.PressScale)*_press):1);
        if(_compact && _scrollMotion.Running || !UiMotion.Enabled)return;
        graphics.TranslateTransform(card.X+card.Width/2f,card.Y+card.Height/2f-HoverLift(index));graphics.ScaleTransform(scale,scale);graphics.TranslateTransform(-card.X-card.Width/2f,-card.Y-card.Height/2f);
    }
    private int MediaRadius => _compact ? 10 : ListMode ? 8 : 12;
    private int CardRadius => _compact ? WindowTheme.PanelRadius : ListMode ? 12 : 18;
    private bool RenderAsList(Rectangle card) => !_compact && (ListMode ? (!ReflowMorphingMode || _reflowProgress > 0.35) : (ReflowMorphingMode && _reflowProgress < 0.35));
    private Rectangle PosterBounds(Rectangle card) => PosterBoundsFor(card, RenderAsList(card));
    private Rectangle PosterBoundsFor(Rectangle card, bool asList)
    {
        if (asList)
        {
            var pad = 8;
            var ph = Math.Max(28, card.Height - pad * 2);
            var pw = Math.Min(Math.Max(48, card.Width / 3), (int)Math.Round(ph * 16.0 / 9.0));
            return new(card.Left + pad, card.Top + pad, pw, ph);
        }
        var inset=_compact?UiScale.Px(6, 4):UiScale.Px(12, 8);
        var width=Math.Max(1,card.Width-inset*2);
        if(_compact)
        {
            var height=Math.Max(30,card.Height-UiScale.Px(52,38));
            width=Math.Min(width,(int)Math.Floor(height*16d/9d));
            height=Math.Max(1,(int)Math.Round(width*9d/16d));
            return new(card.Left+inset+(card.Width-inset*2-width)/2,card.Top+inset,width,height);
        }
        var h = Math.Min(Math.Max(26, card.Height - UiScale.Px(72, 52)), (int)(width * 9d / 16));
        return new(card.Left+inset,card.Top+inset,width,h);
    }
    private int NaturalCardHeight => (CardWidth - UiScale.Px(12, 8)) * 9 / 16 + UiScale.Px(52, 38);
    private int CompleteRows => 2;
    private int CardHeight
    {
        get
        {
            if (!_compact) return ListMode ? UiScale.Px(76, 56) : (int)((CardWidth - UiScale.Px(24, 16)) * 9.0 / 16) + UiScale.Px(96, 68);
            var natural = Math.Max(UiScale.Px(80, 60), NaturalCardHeight);
            var minimum = Math.Min(natural, Math.Max(UiScale.Px(60, 46), (CardWidth - UiScale.Px(14, 10)) * 3 / 8 + UiScale.Px(62, 46)));
            var available = Math.Max(0, ClientSize.Height - 2 * Inset - Gap);
            return Math.Clamp(available / 2, minimum, natural);
        }
    }
    internal int DashboardCapacity => Columns * 2;
    internal bool MoreBelow => !_compact && _contentHeight + AutoScrollPosition.Y > ClientSize.Height + 1;
    private int EdgeFadeHeight => (_compact ? 42 : 25) * DeviceDpi / 96;
    private Rectangle EdgeFadeBounds => new(0, Math.Max(0, ClientSize.Height - EdgeFadeHeight),
        ClientSize.Width, Math.Min(EdgeFadeHeight, ClientSize.Height));
    internal double EdgeFadeStrength
    {
        get
        {
            if (!MoreBelow || SystemInformation.HighContrast) return 0;
            var t = Math.Clamp((_contentHeight - _scrollOffset - ClientSize.Height - 1d) /
                Math.Max(1, EdgeFadeBounds.Height), 0, 1);
            return t * t * (3 - 2 * t);
        }
    }
    private bool InFade(Point point) => _compact && MoreBelow && point.Y >= ClientSize.Height - EdgeFadeHeight;
    private Rectangle CardBounds(int index) => ReflowBounds(index);

    private void BuildLayout()
    {
        if(_cardLayout.Length!=_clips.Count)_cardLayout=new Rectangle[_clips.Count];
        _dateHeadings.Clear();
        var y = Inset + (!_compact && !GroupByDate && !GroupByGame ? 8 : 0); var columns = Columns; var width = CardWidth; var height = CardHeight;
        var count = _compact ? Math.Min(_clips.Count, Columns * 2) : _clips.Count;
        for (var i = count; i < _cardLayout.Length; i++) _cardLayout[i] = Rectangle.Empty;
        for (var first = 0; first < count;)
        {
            var grouped = !_compact && (GroupByDate || GroupByGame);
            var end = grouped ? first + 1 : count;
            var date = _clips[first].SavedAt.Date;
            var game = _clips[first].Game;
            while (end < count && (GroupByGame
                ? string.Equals(_clips[end].Game, game, StringComparison.OrdinalIgnoreCase)
                : _clips[end].SavedAt.Date == date)) end++;
            if (grouped)
            {
                if (first > 0) y += 10;
                var headingHeight = (int)Math.Round(42 * DeviceDpi / 96d);
                _dateHeadings.Add(new(date, end - first, new(Inset, y, Math.Max(1, ClientSize.Width - 2 * Inset), headingHeight), first,
                    GroupByGame ? string.IsNullOrWhiteSpace(game) ? "Untagged" : game : null));
                y += headingHeight + (GroupByGame ? 14 * DeviceDpi / 96 : 0);
            }
            for (var index = first; index < end; index++)
            {
                var local = index - first;
                _cardLayout[index] = new(Inset + local % columns * (width + Gap), y + local / columns * (height + Gap), width, height);
            }
            y += (end - first + columns - 1) / columns * (height + Gap);
            first = end;
        }
        _contentHeight = _compact || count == 0 ? 0 : y - Gap + (_footerAction is null ? Inset : 34 * DeviceDpi / 96);
        PositionFooter();
        _nearbyFirst = _nearbyLast = -1;
    }

    internal static string DateLabel(DateTime date, DateTime today) => date.Date == today.Date ? "Today" :
        date.Date == today.Date.AddDays(-1) ? "Yesterday" : date.ToString("ddd, d MMM yyyy");

    internal void SetClips(IReadOnlyList<SavedClip> clips, bool? animatedGrouping = null, bool groupByGame = false, bool? listMode = null)
    {
        if (_clips.SequenceEqual(clips) && (animatedGrouping is null || GroupByDate == animatedGrouping && GroupByGame == groupByGame && (listMode is null || ListMode == listMode))) return;
        var previousScroll = _scrollOffset;
        Dictionary<string, Rectangle>? oldPositions = null;
        var oldHeadings = Array.Empty<DateHeading>();
        if (animatedGrouping is not null && !_compact)
        {
            oldPositions = _indexes.ToDictionary(pair => pair.Key, pair => CardBounds(pair.Value), StringComparer.OrdinalIgnoreCase);
            oldHeadings = _dateHeadings.Select(heading => heading with { FirstIndex = -1 }).ToArray();
        }
        var wasList = ListMode;
        StopReflow();
        if (animatedGrouping is { } grouped && !_compact)
        {
            if (listMode is { } lm) ListMode = lm;
            else if (groupByGame) ListMode = false;
            GroupByDate = ListMode ? false : grouped;
            GroupByGame = ListMode ? false : groupByGame;
        }
        _hoverPreview.Stop(this);
        ResetPress();
        _scrollMotion.Stop();
        _hoverMotion.Stop(); _hoverLevels.Clear(); _hover = -1;
        var sameClips = oldPositions is not null && clips.Count == _clips.Count &&
            clips.All(clip => _indexes.TryGetValue(clip.Path, out var index) && _clips[index] == clip);
        if (!sameClips)
        {
            CancelQueuedThumbnails(); _loading.Dispose(); _loading = new CancellationTokenSource();
            _failed.Clear();
        }
        _clips = clips;
        _nearbyFirst = _nearbyLast = -1;
        _indexes = clips.Select((clip, index) => (clip.Path, index)).DistinctBy(item => item.Path, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(item => item.Path, item => item.index, StringComparer.OrdinalIgnoreCase);
        _marked.IntersectWith(clips.Select(clip => clip.Path)); SelectionChanged?.Invoke();
        if (!_clips.Any(clip => clip.Path == _selected)) _selected = null;
        UpdateExtent();
        if (oldPositions is not null && clips.Count > 0)
        {
            var before = clips.Select((clip, index) => oldPositions.TryGetValue(clip.Path, out var bounds) ? bounds : _cardLayout[index]).ToArray();
            StartReflow(before, previousScroll, oldHeadings, fromList: wasList);
        }
        QueueNearbyThumbnails(); Invalidate(); AccessibilityNotifyClients(AccessibleEvents.Reorder, -1);
    }
    internal bool SelectPath(string path, bool open = false, bool ensureVisible = true)
    {
        var index = _clips.ToList().FindIndex(clip => clip.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
        if (index < 0) return false;
        _scrollMotion.Stop();
        _selected = _clips[index].Path;
        var rect = CardBounds(index);
        var top = -AutoScrollPosition.Y;
        if (ensureVisible && (rect.Top < top || rect.Bottom > top + ClientSize.Height))
        {
            var heading = !_compact && GroupByDate && (index == 0 || _clips[index - 1].SavedAt.Date != _clips[index].SavedAt.Date)
                ? _dateHeadings.FirstOrDefault(section => section.Date == _clips[index].SavedAt.Date)?.Bounds.Top : null;
            AutoScrollPosition = new Point(0, Math.Max(0, heading ?? rect.Top - Inset));
        }
        Invalidate(); AccessibilityNotifyClients(AccessibleEvents.Selection, index + 1);
        if (open) { if (SelectionMode) ToggleMarked(index); else ClipOpened?.Invoke(_clips[index]); }
        return true;
    }
    private void UpdateExtent()
    {
        BuildLayout();
        UpdateScrollBar();
    }
    protected override void OnResize(EventArgs args) { StopReflow(); _scrollMotion?.Stop(); base.OnResize(args); UpdateExtent(); if (_cache is not null) QueueNearbyThumbnails(); Invalidate(); }
    protected override void OnInvalidated(InvalidateEventArgs e)
    {
        base.OnInvalidated(e);
        var band = EdgeFadeBounds;
        if (MoreBelow && !SystemInformation.HighContrast && e.InvalidRect.IntersectsWith(band) && !e.InvalidRect.Contains(band))
            Invalidate(band);
    }
    protected override void OnScroll(ScrollEventArgs args)
    {
        base.OnScroll(args);
        if (_applyingScroll) return;
        _scrollMotion.Stop();
        if (_hoverPreview is not null && Visible) HoverCard(Hit(PointToClient(Cursor.Position)));
        QueueNearbyThumbnails(); Invalidate();
    }
    protected override void OnMouseWheel(MouseEventArgs args)
    {
        if (args is HandledMouseEventArgs handled) handled.Handled = true;
        if (_compact) return;
        StopReflow(); _hoverPreview.Stop(this);
        _scrollMotion.Move(-AutoScrollPosition.Y, -args.Delta * 0.85, Math.Max(0, _contentHeight - ClientSize.Height));
    }
    internal void ScrollTo(int position)
    { StopReflow();_scrollMotion.Stop();_hoverPreview.Stop(this);AutoScrollPosition=new(0,position);QueueNearbyThumbnails(); }
    internal static string ClipTitle(SavedClip clip)
    {
        if (clip.Name.StartsWith("Replay-DISPLAY",StringComparison.OrdinalIgnoreCase))
        { var screen=clip.Name.Split('-')[1].Replace("DISPLAY","Screen ",StringComparison.OrdinalIgnoreCase); return $"{screen} · {clip.SavedAt:dd MMM, HH:mm}"; }
        var generated = clip.Name.StartsWith("Replay-", StringComparison.OrdinalIgnoreCase) || clip.IsShareCopy || clip.IsEdited;
        return generated ? $"{(clip.Name.StartsWith("Reel-", StringComparison.OrdinalIgnoreCase) ? "Highlight reel" : clip.IsEdited ? "Edited clip" : clip.IsShareCopy ? "Share copy" : "Replay")} · {clip.SavedAt:dd MMM, HH:mm}" : Path.GetFileNameWithoutExtension(clip.Name);
    }
    internal double MaximumPaintMilliseconds { get; private set; }
    internal double TotalPaintMilliseconds { get; private set; }
    internal int PaintedFrames { get; private set; }
    protected override void OnPaint(PaintEventArgs args)
    {
        var started=System.Diagnostics.Stopwatch.GetTimestamp();
        try { PaintGallery(args); }
        finally
        {
            var elapsed=System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            MaximumPaintMilliseconds=Math.Max(MaximumPaintMilliseconds,elapsed); TotalPaintMilliseconds+=elapsed; PaintedFrames++;
        }
    }
    private void PaintGallery(PaintEventArgs args)
    {
        base.OnPaint(args);
        if(_compact&&!FlatDashboard)WindowTheme.PaintCanvas(args.Graphics,this,WindowTheme.Surface,Parent);
        else { using var canvas=new SolidBrush(BackColor); args.Graphics.FillRectangle(canvas,args.ClipRectangle); }
        args.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        if (_clips.Count == 0)
        {
            var emptyMessage = _compact ? "Saved clips will populate here" : "Your next moment starts here\r\nUse Save Clip, or clear your search.";
            var emptyFont = _compact ? UiScale.Font(16f, FontStyle.Bold, minPt: 10f) : Font;
            WindowTheme.DrawText(args.Graphics, emptyMessage, emptyFont, ClientRectangle, WindowTheme.Secondary,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            return;
        }
        var scrollOffset = AutoScrollPosition.Y;
        foreach (var (heading,headingBounds,opacity) in ReflowHeadings())
        {
            var bounds = headingBounds; bounds.Offset(0, scrollOffset);
            if (!bounds.IntersectsWith(args.ClipRectangle)) continue;
            var titleBounds = bounds;
            if (heading.Game is not null && (uint)heading.FirstIndex < _clips.Count &&
                _thumbnails.TryGetValue(Key(_clips[heading.FirstIndex]), out var headingThumbnail) &&
                headingThumbnail.AppIcon is { } gameIcon)
            {
                var iconBounds = new Rectangle(bounds.Left, bounds.Top + (bounds.Height - 22) / 2, 22, 22);
                var state = args.Graphics.Save();
                using var iconShape = WindowTheme.Round(iconBounds, 3);
                args.Graphics.SetClip(iconShape, CombineMode.Intersect);
                args.Graphics.DrawImage(gameIcon, iconBounds);
                args.Graphics.Restore(state);
                titleBounds.X += 30;
                titleBounds.Width -= 30;
            }
            WindowTheme.DrawText(args.Graphics, heading.Game ?? DateLabel(heading.Date, DateTime.Today), _titleFont, titleBounds, WindowTheme.Blend(BackColor,WindowTheme.Text,opacity),
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            WindowTheme.DrawText(args.Graphics, $"{heading.Count} {(heading.Count == 1 ? "clip" : "clips")}", _metaFont, bounds, WindowTheme.Blend(BackColor,WindowTheme.Secondary,opacity),
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            if (heading.Game is not null)
            {
                using var divider = new Pen(Color.FromArgb((int)(160 * opacity), WindowTheme.BorderHover));
                args.Graphics.DrawLine(divider, bounds.Left, bounds.Bottom - 3, bounds.Right, bounds.Bottom - 3);
            }
        }
        // Reordering paths can cross. The destination layout is ordered by
        // row, but intermediate card positions cannot be binary-searched.
        var (first, last) = Reflowing ? (0, _cardLayout.Length) : VisibleRange(args.ClipRectangle);
        var scrollRasterBudget = _scrollMotion.Running ? 4 : int.MaxValue;
        for (var index = first; index < last; index++)
        {
            var card = CardBounds(index);
            // Keep GDI text and GDI+ images in the same viewport coordinates.
            // A graphics translation can be applied twice by native text rendering.
            card.Offset(0, scrollOffset);
            if (!card.IntersectsWith(args.ClipRectangle)) continue;
            if (ReflowMorphingMode && _thumbnails.TryGetValue(Key(_clips[index]), out var morphThumb)) PaintMorphCard(args.Graphics, card, index, morphThumb);
            else if (!ReflowMorphingMode && _thumbnails.TryGetValue(Key(_clips[index]), out var cached)) PaintCachedCard(args.Graphics, card, index, cached, ref scrollRasterBudget);
            else PaintCard(args.Graphics, card, index, false);
        }
        if (_compact)
        {
            var columns = Columns;
            var width = CardWidth;
            var height = CardHeight;
            for (var slot = _clips.Count; slot < DashboardCapacity; slot++)
            {
                var slotCard = new Rectangle(Inset + slot % columns * (width + Gap),
                    Inset + slot / columns * (height + Gap), width, height);
                slotCard.Offset(0, scrollOffset);
                var placeholder = PosterBounds(slotCard);
                if (!placeholder.IntersectsWith(args.ClipRectangle)) continue;
                using var outline = WindowTheme.Round(placeholder, MediaRadius);
                using var border = new Pen(Color.FromArgb(170, WindowTheme.BorderHover), Math.Max(1f, DeviceDpi / 96f));
                args.Graphics.DrawPath(border, outline);
            }
        }
        // Paint "New" badges in a top pass for visible cards only so adjacent hovered cards never clip them.
        for (var index = first; index < last; index++)
        {
            var clip = _clips[index];
            if (IsUnread?.Invoke(clip) != true && !_unreadDismissals.ContainsKey(clip.Path)) continue;
            var card = CardBounds(index);
            card.Offset(0, scrollOffset);
            var poster = PosterBounds(card);
            var badge = Rectangle.Inflate(UnreadBounds(poster, DeviceDpi), 6, 6);
            if (!badge.IntersectsWith(args.ClipRectangle)) continue;
            var badgeState = args.Graphics.Save();
            ApplyCardMotion(args.Graphics, card, index);
            DrawUnread(args.Graphics, poster, clip);
            args.Graphics.Restore(badgeState);
        }
        if (MoreBelow && args.ClipRectangle.Bottom >= ClientSize.Height - EdgeFadeHeight) DrawEdgeFade(args.Graphics, args.ClipRectangle);
    }
    private static Color GalleryBorder(bool selected, double hover)
    {
        return Color.FromArgb((int)Math.Round(255*Math.Clamp(selected?1:hover,0,1)),WindowTheme.AccentHover);
    }

    private void PaintVersionBadges(Graphics graphics, Rectangle edited, int compressedWidth, int gap)
    {
        if (compressedWidth > 0)
        {
            var compressed = new Rectangle(edited.Left - gap - compressedWidth, edited.Top, compressedWidth, edited.Height);
            var neutral = WindowTheme.ActivePresetName is "Blurple" or "Blurple Night" or "After hours" ||
                WindowTheme.Accent.ToArgb() == DiscordBrand.Blurple.ToArgb();
            var tint = neutral ? WindowTheme.Text : DiscordBrand.Blurple;
            var fill = Color.FromArgb(neutral ? 25 : 49, tint);
            var ink = WindowTheme.Blend(tint, WindowTheme.Text, neutral ? 0 : .48);
            PaintBadge(compressed, "Compressed",
                SystemInformation.HighContrast ? SystemColors.Highlight : fill,
                SystemInformation.HighContrast ? SystemColors.HighlightText : ink);
        }
        PaintBadge(edited, "Edited", WindowTheme.AccentSurface, WindowTheme.AccentSelected);

        void PaintBadge(Rectangle bounds, string label, Color fill, Color ink)
        {
            using var brush = new SolidBrush(fill);
            using var pill = WindowTheme.Round(bounds, 4);
            graphics.FillPath(brush, pill);
            var textBounds = bounds;
            textBounds.Offset(0, UiScale.Px(1, 1));
            WindowTheme.DrawText(graphics, label, _metaFont, textBounds, ink,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter, transparentSurface: true);
        }
    }

    private void PaintCard(Graphics graphics,Rectangle card,int index,bool staticOnly,bool? forceList=null)
    {
        var asList = forceList ?? RenderAsList(card);
        var mediaRadius = _compact ? 10 : asList ? 8 : 12;
        var cardRadius = _compact ? WindowTheme.PanelRadius : asList ? 12 : 18;
        if(staticOnly) { var bg = _compact && !FlatDashboard ? WindowTheme.Surface : BackColor; using var canvas=new SolidBrush(bg); graphics.FillRectangle(canvas,card); }
            var paintState = graphics.Save();
            if(!staticOnly)ApplyCardMotion(graphics,card,index);
            var clip = _clips[index]; var key = Key(clip); var selected = !staticOnly && HasCardSelection(clip);
            var badgeGap = UiScale.Px(6, 4);
            var editedWidth = clip.IsEdited || clip.IsShareCopy ? asList ? 56 : UiScale.Px(60, 44) : 0;
            var compressedWidth = clip.IsShareCopy ? TextRenderer.MeasureText("Compressed", _metaFont).Width + UiScale.Px(10, 6) : 0;
            var badgesWidth = editedWidth + (compressedWidth > 0 ? badgeGap + compressedWidth : 0);
            graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using var shape = WindowTheme.Round(CardChrome(card), cardRadius);
            var hover = staticOnly ? 0 : _hoverLevels.GetValueOrDefault(index);
            if (_compact) { if (selected || hover > 0) { using var surface = new SolidBrush(WindowTheme.Blend(WindowTheme.Surface, WindowTheme.HoverSurface, hover * .3)); graphics.FillPath(surface, shape); } }
            else { using var fill=new SolidBrush(WindowTheme.Blend(WindowTheme.Surface,WindowTheme.HoverSurface,hover*.4));graphics.FillPath(fill,shape); }
            using var border = new Pen(GalleryBorder(selected, selected ? 1 : 0), .85f);
            if (!_compact || selected) graphics.DrawPath(border, shape);
            var poster = PosterBoundsFor(card, asList);
            var posterState = graphics.Save();
            using var posterShape = WindowTheme.Round(poster, mediaRadius); graphics.SetClip(posterShape, CombineMode.Intersect);
            using (var black = new SolidBrush(WindowTheme.MediaBackground)) graphics.FillRectangle(black, poster);
            if (_thumbnails.TryGetValue(key, out var image))
            {
                _lru.Remove(key); _lru.AddLast(key);
                if (ReflowMorphingMode)
                {
                    // Zero per-frame bitmap resampling during Grid <-> List morph: scale decoded poster directly at 144-240 Hz!
                    graphics.InterpolationMode = InterpolationMode.Bilinear;
                    graphics.DrawImage(image.Image, poster);
                }
                else graphics.DrawImageUnscaled(image.Raster(poster.Size, _compact), poster.Location);
            }
            else
            {
                WindowTheme.DrawText(graphics, _failed.Contains(key) ? "Preview unavailable" : "Loading thumbnail…", Font, poster, WindowTheme.Secondary,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                EnsureThumbnail(clip);
            }
            if (asList)
            {
                if (!staticOnly) _hoverPreview.Draw(graphics, this, clip, poster, true);
                graphics.Restore(posterState);
                if (!staticOnly) DrawSelectionBadge(graphics, poster, SelectionMode && _marked.Contains(clip.Path));
                WindowTheme.DrawVideoGlassFrame(graphics, poster, mediaRadius, (float)hover);
                var textX = poster.Right + 14;
                var rightEdge = card.Right - 16;
                var durText = image is not null ? InstantReplay.Poc.ReplayDuration.Clock(image.Metadata.Duration) : "";
                var durW = durText.Length > 0 ? Math.Max(52, TextRenderer.MeasureText(durText, _metaFont).Width + 16) : 0;
                if (durW > 0)
                {
                    var durRect = new Rectangle(rightEdge - durW, card.Y + (card.Height - 24) / 2, durW, 24);
                    using var dFill = new SolidBrush(WindowTheme.Light ? Color.FromArgb(20, WindowTheme.Text) : Color.FromArgb(26, WindowTheme.Text));
                    using var dPath = WindowTheme.Round(durRect, 7);
                    graphics.FillPath(dFill, dPath);
                    WindowTheme.DrawText(graphics, durText, _metaFont, durRect, WindowTheme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    rightEdge = durRect.Left - 14;
                }
                var sizeText = $"{clip.Bytes / 1_000_000.0:F1} MB";
                var sizeW = TextRenderer.MeasureText(sizeText, _metaFont).Width + 8;
                WindowTheme.DrawText(graphics, sizeText, _metaFont, new Rectangle(rightEdge - sizeW, card.Y, sizeW, card.Height), WindowTheme.Secondary, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                rightEdge -= sizeW + 14;
                var appIconList = image?.AppIcon;
                if (appIconList is not null)
                {
                    var iconS = 20;
                    var iconRect = new Rectangle(rightEdge - iconS, card.Y + (card.Height - iconS) / 2, iconS, iconS);
                    var iconState = graphics.Save();
                    using var iconShape = WindowTheme.Round(iconRect, 4);
                    graphics.SetClip(iconShape, CombineMode.Intersect);
                    graphics.DrawImage(appIconList, iconRect);
                    graphics.Restore(iconState);
                    rightEdge = iconRect.Left - 10;
                }
                var titleMaxW = Math.Max(1, rightEdge - textX - (badgesWidth > 0 ? badgesWidth + badgeGap : 0));
                var titleText = ClipTitle(clip);
                var titleY = card.Y + Math.Max(8, (card.Height - 42) / 2);
                WindowTheme.DrawText(graphics, titleText, _titleFont, new Rectangle(textX, titleY, titleMaxW, 22), WindowTheme.Text,
                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter);
                if (editedWidth > 0)
                {
                    var measuredW = Math.Min(titleMaxW, TextRenderer.MeasureText(titleText, _titleFont, Size.Empty, TextFormatFlags.NoPadding).Width + 8);
                    var badge = new Rectangle(textX + measuredW + badgeGap + badgesWidth - editedWidth, titleY + 1, editedWidth, 20);
                    PaintVersionBadges(graphics, badge, compressedWidth, badgeGap);
                }
                var sub = $"{(clip.Game.Length > 0 ? clip.Game + "  ·  " : "")}{clip.SavedAt:dd MMM yyyy · HH:mm}";
                WindowTheme.DrawText(graphics, sub, _metaFont, new Rectangle(textX, titleY + 23, Math.Max(40, rightEdge - textX), 18), WindowTheme.Secondary, TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter);
                graphics.Restore(paintState);
                return;
            }
            if(!staticOnly) _hoverPreview.Draw(graphics, this, clip, poster, _compact);
            if (image is not null) PaintDuration(graphics, poster, image.Metadata.Duration);
            graphics.Restore(posterState);
            if(!staticOnly)DrawSelectionBadge(graphics,poster,SelectionMode && _marked.Contains(clip.Path));
            var title = ClipTitle(clip);
            var textPad = UiScale.Px(2, 1);
            var topOff = _compact ? UiScale.Px(6, 4) : UiScale.Px(18, 12);
            var subOff = _compact ? UiScale.Px(25, 18) : UiScale.Px(44, 30);
            var titleRight = poster.Right - textPad - (badgesWidth > 0 ? badgesWidth + badgeGap : 0);
            WindowTheme.DrawText(graphics, title, _titleFont, new Rectangle(poster.Left + textPad, poster.Bottom + topOff, Math.Max(1, titleRight - poster.Left - textPad), _compact ? UiScale.Px(19, 14) : UiScale.Px(25, 18)), WindowTheme.Text,
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (editedWidth > 0)
            {
                var badge = new Rectangle(poster.Right - textPad - editedWidth, poster.Bottom + topOff + UiScale.Px(1, 1), editedWidth,
                    _compact ? UiScale.Px(17, 13) : UiScale.Px(22, 16));
                PaintVersionBadges(graphics, badge, compressedWidth, badgeGap);
            }
            var metaY = poster.Bottom + subOff;
            var metaHeight = _compact ? UiScale.Px(16, 13) : UiScale.Px(22, 16);
            var metaLeft = poster.Left + textPad;
            var metaRight = poster.Right - textPad;
            var game = clip.Game;
            if (!string.IsNullOrWhiteSpace(game))
            {
                if (editedWidth > 0) metaY += UiScale.Px(4, 3);
                var iconSize = image?.AppIcon is null ? 0 : _compact ? 18 : 22;
                if (iconSize > 0)
                {
                    var iconRect = new Rectangle(metaRight - iconSize, metaY + Math.Max(0, (metaHeight - iconSize) / 2), iconSize, iconSize);
                    var iconState = graphics.Save();
                    using var iconShape = WindowTheme.Round(iconRect, 3);
                    graphics.SetClip(iconShape, CombineMode.Intersect);
                    graphics.DrawImage(image!.AppIcon!, iconRect);
                    graphics.Restore(iconState);
                    metaRight = iconRect.Left - UiScale.Px(6, 4);
                }
                var gameWidth = Math.Min(Math.Max(1, metaRight - metaLeft), Math.Max(UiScale.Px(58, 42), poster.Width / 2));
                var gameBounds = new Rectangle(metaRight - gameWidth, metaY, gameWidth, metaHeight);
                WindowTheme.DrawText(graphics, game, _metaFont, gameBounds, WindowTheme.Secondary,
                    TextFormatFlags.EndEllipsis | TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                metaRight = gameBounds.Left - UiScale.Px(8, 5);
            }
            var metadata = $"{(FlatDashboard ? DateLabel(clip.SavedAt.Date, DateTime.Today) : clip.SavedAt.ToString("dd MMM yyyy"))}  ·  {clip.Bytes / 1_000_000.0:F1} MB";
            WindowTheme.DrawText(graphics, metadata, _metaFont, new Rectangle(metaLeft, metaY, Math.Max(1, metaRight - metaLeft), metaHeight),
                WindowTheme.Secondary, TextFormatFlags.EndEllipsis);
            WindowTheme.DrawVideoGlassFrame(graphics, poster, mediaRadius, (float)hover);
            graphics.Restore(paintState);
    }
    private int CardPaletteKey(bool asList)
    {
        var bg = _compact && !FlatDashboard ? WindowTheme.Surface : BackColor;
        return HashCode.Combine(bg, WindowTheme.Text, WindowTheme.Secondary, WindowTheme.Border, WindowTheme.Accent, DeviceDpi, asList, (int)Math.Round(UiScale.LayoutScale * 100));
    }

    private void PrewarmVisibleCards(bool asList, int maxCount)
    {
        var (first, last) = VisibleRange(ClientRectangle);
        var built = 0;
        var palette = CardPaletteKey(asList);
        for (var i = first; i < last && built < maxCount; i++)
        {
            var size = _cardLayout[i].Size;
            if (size.Width < 2 || size.Height < 2) continue;
            if (!_thumbnails.TryGetValue(Key(_clips[i]), out var thumb)) continue;
            if (thumb.TryCard(size, palette) is not null) continue;
            var idx = i;
            _ = thumb.Card(size, DeviceDpi, palette, g => PaintCard(g, new Rectangle(Point.Empty, size), idx, true, forceList: asList));
            built++;
        }
    }

    private void PrewarmVisiblePosters()
    {
        var (first, last) = VisibleRange(ClientRectangle);
        var end = Math.Min(_cardLayout.Length, Math.Max(last, first + 16));
        for (var i = first; i < end; i++)
            if (_thumbnails.TryGetValue(Key(_clips[i]), out var thumb)) _ = thumb.PosterSurface();
    }

    private void PrewarmNextMorphCards(int budget)
    {
        var (first, last) = VisibleRange(ClientRectangle);
        if (_morphPrewarmCursor < first) _morphPrewarmCursor = first;
        var palette = CardPaletteKey(_reflowToList);
        var built = 0;
        while (_morphPrewarmCursor < last && built < budget)
        {
            var i = _morphPrewarmCursor++;
            var size = _cardLayout[i].Size;
            if (size.Width < 2 || size.Height < 2) continue;
            if (!_thumbnails.TryGetValue(Key(_clips[i]), out var thumb)) continue;
            if (thumb.TryCard(size, palette) is not null) continue;
            var idx = i;
            _ = thumb.Card(size, DeviceDpi, palette, g => PaintCard(g, new Rectangle(Point.Empty, size), idx, true, forceList: _reflowToList));
            built++;
        }
    }

    // Hardware-speed 240 Hz Grid <-> List morph: zero per-frame DrawText, MeasureText,
    // or GDI+ SetClip(GraphicsPath). Blits the morphing 16:9 poster via native StretchBlt
    // and cross-fades crisp unstretched metadata strips from cached Grid/List DIBs via AlphaBlend.
    private void PaintMorphCard(Graphics graphics, Rectangle card, int index, Thumbnail image)
    {
        if (_reflowFrom is null || index >= _reflowFrom.Length || card.Width < 4 || card.Height < 4)
        { PaintCard(graphics, card, index, false); return; }

        var listFrac = _reflowToList ? _reflowProgress : 1.0 - _reflowProgress;
        var fromSize = _reflowFrom[index].Size;
        var toSize = _cardLayout[index].Size;
        var gridSize = _reflowToList ? fromSize : toSize;
        var listSize = _reflowToList ? toSize : fromSize;

        // Match PaintCard(staticOnly: true) exactly: filled rounded surface with NO outer rest border
        // so there is zero outer-border pop when handing off to PaintCachedCard on the final frame.
        var radius = (float)(18 + (12 - 18) * listFrac);
        using (var shape = WindowTheme.Round(CardChrome(card), radius))
        using (var fill = new SolidBrush(WindowTheme.Surface))
            graphics.FillPath(fill, shape);

        // Smoothly interpolate the 16:9 poster and its corner radius (12px Grid <-> 8px List).
        var gridPosterLocal = PosterBoundsFor(new Rectangle(Point.Empty, gridSize), asList: false);
        var listPosterLocal = PosterBoundsFor(new Rectangle(Point.Empty, listSize), asList: true);
        int Mix(int a, int b) => (int)Math.Round(a + (b - a) * listFrac);
        var px = Mix(gridPosterLocal.X, listPosterLocal.X);
        var py = Mix(gridPosterLocal.Y, listPosterLocal.Y);
        var pw = Math.Max(1, Math.Min(card.Width - px - 4, Mix(gridPosterLocal.Width, listPosterLocal.Width)));
        var ph = Math.Max(1, Math.Min(card.Height - py - 4, Mix(gridPosterLocal.Height, listPosterLocal.Height)));
        var poster = new Rectangle(card.X + px, card.Y + py, pw, ph);
        var mediaRadius = (float)(12 + (8 - 12) * listFrac);

        var posterSurf = image.PosterSurface();
        posterSurf.Draw(graphics, poster, new Rectangle(0, 0, posterSurf.Width, posterSurf.Height), 1f, smooth: false);

        // Fast 4-corner rounding mask (zero SetClip overhead!) + smoothly resizing preview glass border
        // so the preview border glides seamlessly from Grid (12px) <-> List (8px) with zero end-frame snap.
        if (poster.Width >= 8 && poster.Height >= 8)
        {
            using var cornerMask = new GraphicsPath(FillMode.Alternate);
            cornerMask.AddRectangle(RectangleF.Inflate(poster, 0.5f, 0.5f));
            using var innerRound = WindowTheme.Round(poster, mediaRadius);
            cornerMask.AddPath(innerRound, false);
            using var maskBrush = new SolidBrush(WindowTheme.Surface);
            graphics.FillPath(maskBrush, cornerMask);
            DrawSelectionBadge(graphics, poster, SelectionMode && _marked.Contains(_clips[index].Path));
        }

        // Direction-aware symmetric cross-fade that settles to 1.0 by t=0.90 so the t=1.0 handoff is invisible.
        var gridAlpha = _reflowToList
            ? (float)Math.Clamp(1.0 - listFrac / 0.35, 0.0, 1.0)
            : (float)Math.Clamp((0.75 - listFrac) / 0.65, 0.0, 1.0);
        var listAlpha = _reflowToList
            ? (float)Math.Clamp((listFrac - 0.25) / 0.65, 0.0, 1.0)
            : (float)Math.Clamp((listFrac - 0.65) / 0.35, 0.0, 1.0);

        // Smoothly fade the Grid duration badge inside the preview so it never snaps on the exit frame.
        if (gridAlpha > 0.02f && poster.Width >= 90 && poster.Height >= 48)
            PaintDuration(graphics, poster, image.Metadata.Duration, gridAlpha);
        WindowTheme.DrawVideoGlassFrame(graphics, poster, mediaRadius, (float)_hoverLevels.GetValueOrDefault(index));

        // Cross-fade crisp unstretched Grid metadata (below poster) via native AlphaBlend.
        if (gridAlpha > 0.02f && gridSize.Width > 8 && gridSize.Height > gridPosterLocal.Bottom + 8)
        {
            var gridPalette = CardPaletteKey(asList: false);
            var gridSurf = image.TryCard(gridSize, gridPalette)
                ?? (!_reflowToList ? image.Card(gridSize, DeviceDpi, gridPalette, g => PaintCard(g, new Rectangle(Point.Empty, gridSize), index, true, forceList: false)) : null);
            if (gridSurf is not null)
            {
                var metaY = gridPosterLocal.Bottom + 2;
                var metaH = Math.Min(gridSize.Height - metaY - 2, card.Bottom - (poster.Bottom + 2) - 2);
                var metaW = Math.Min(gridSize.Width - 4, card.Width - 4);
                if (metaW > 4 && metaH > 4)
                    gridSurf.Draw(graphics, new Rectangle(card.X + 2, poster.Bottom + 2, metaW, metaH),
                        new Rectangle(2, metaY, metaW, metaH), gridAlpha);
            }
        }

        // Cross-fade crisp unstretched List metadata (right of poster) with subtle horizontal settle.
        if (listAlpha > 0.02f && listSize.Width > listPosterLocal.Right + 12 && listSize.Height > 8)
        {
            var listPalette = CardPaletteKey(asList: true);
            var listSurf = image.TryCard(listSize, listPalette)
                ?? (_reflowToList ? image.Card(listSize, DeviceDpi, listPalette, g => PaintCard(g, new Rectangle(Point.Empty, listSize), index, true, forceList: true)) : null);
            if (listSurf is not null)
            {
                var srcX = listPosterLocal.Right + 4;
                var srcW = listSize.Width - srcX - 2;
                var srcH = listSize.Height - 4;
                var slideX = (int)Math.Round((1f - listAlpha) * 10f);
                var dstX = poster.Right + 4 + slideX;
                var availW = Math.Min(srcW, card.Right - dstX - 2);
                var availH = Math.Min(srcH, card.Height - 4);
                if (availW > 8 && availH > 8)
                {
                    var dstY = card.Y + (card.Height - availH) / 2;
                    var srcY = 2 + (srcH - availH) / 2;
                    listSurf.Draw(graphics, new Rectangle(dstX, dstY, availW, availH),
                        new Rectangle(srcX, srcY, availW, availH), listAlpha);
                }
            }
        }
    }

    private void PaintCachedCard(Graphics graphics,Rectangle card,int index,Thumbnail image,ref int rasterBudget)
    {
        var clip=_clips[index]; var key=Key(clip); _lru.Remove(key);_lru.AddLast(key);
        var asList = RenderAsList(card);
        var palette = CardPaletteKey(asList);
        var raster = image.TryCard(card.Size, palette);
        if (raster is null)
        {
            if (rasterBudget <= 0) { PaintCard(graphics, card, index, false, forceList: asList); return; }
            rasterBudget--;
            raster = image.Card(card.Size, DeviceDpi, palette, g => PaintCard(g, new Rectangle(Point.Empty, card.Size), index, true, forceList: asList));
        }
        var scale = (!_compact || !_scrollMotion.Running) && UiMotion.Enabled
            ? HoverScale(index) * (index == _pressed ? (float)(1 - (1 - MotionTokens.PressScale) * _press) : 1)
            : 1f;
        var lift = (!_compact || !_scrollMotion.Running) && UiMotion.Enabled ? HoverLift(index) : 0f;
        var scaled = Math.Abs(scale - 1f) > 0.0005f;
        var state=graphics.Save();
        var drawCard = card;
        if (scaled)
        {
            ApplyCardMotion(graphics, card, index);
            graphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
            graphics.DrawImage(raster.Image, card);
        }
        else
        {
            // Pure native GDI BitBlt (zero GDI+ software resampling) — makes List View hover
            // and scroll 100x faster since ListMode has HoverScale == 1f.
            if (lift != 0f) drawCard.Offset(0, -(int)Math.Round(lift));
            raster.Draw(graphics, drawCard, new Rectangle(Point.Empty, card.Size), 1);
        }
        var selected=HasCardSelection(clip);var hover=_hoverLevels.GetValueOrDefault(index);
        if(selected)
        { using var shape=WindowTheme.Round(CardChrome(drawCard),CardRadius);using var edge=new Pen(GalleryBorder(selected, hover), .85f);graphics.DrawPath(edge,shape); }
        var poster=PosterBoundsFor(drawCard, asList);
        if (_hoverPreview.IsFor(this, clip))
        {
            var content = graphics.Save();
            using var shape = WindowTheme.Round(poster, MediaRadius);
            graphics.SetClip(shape, CombineMode.Intersect);
            if (_hoverPreview.Draw(graphics, this, clip, poster, _compact) && !asList)
                PaintDuration(graphics, poster, image.Metadata.Duration);
            graphics.Restore(content);
            WindowTheme.DrawVideoGlassFrame(graphics, poster, MediaRadius, (float)hover);
        }
        DrawSelectionBadge(graphics,poster,SelectionMode && _marked.Contains(clip.Path));
        graphics.Restore(state);
    }
    private void PaintDuration(Graphics graphics, Rectangle poster, TimeSpan duration, float opacity = 1f)
    {
        var width = duration.TotalHours >= 1 ? 82 : 58;
        var badge = DurationBounds(poster, duration);
        var bgAlpha = (int)Math.Round((WindowTheme.Light ? 245 : 210) * Math.Clamp(opacity, 0f, 1f));
        var fgAlpha = (int)Math.Round(255 * Math.Clamp(opacity, 0f, 1f));
        if (fgAlpha < 2) return;
        using var fill = new SolidBrush(Color.FromArgb(bgAlpha, WindowTheme.Light ? Color.FromArgb(245, 247, 250) : WindowTheme.Background));
        using var path = WindowTheme.Round(badge, 10);
        graphics.FillPath(fill, path);
        WindowTheme.DrawText(graphics, InstantReplay.Poc.ReplayDuration.Clock(duration), Font, badge,
            Color.FromArgb(fgAlpha, WindowTheme.Light ? Color.FromArgb(25, 29, 35) : WindowTheme.Text),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter, transparentSurface: true);
    }
    private static Rectangle DurationBounds(Rectangle poster, TimeSpan duration)
    {
        var width = duration.TotalHours >= 1 ? 82 : 58;
        return new Rectangle(poster.Right - width - 7, poster.Bottom - 29, width, 23);
    }
    private void DrawSelectionBadge(Graphics g,Rectangle poster,bool selected)
    {
        if(_compact)return;
        var amount=(float)(.6+.4*_selectionAmount);var size=26f;
        var check=new RectangleF(poster.Left+10,poster.Top+10,size,size);
        using var path=WindowTheme.Round(check,7);using var fill=new SolidBrush(Color.FromArgb((int)(255*amount),selected?WindowTheme.Accent:WindowTheme.Input));
        using var edge=new Pen(Color.FromArgb((int)(255*amount),selected?WindowTheme.Accent:WindowTheme.Secondary));g.FillPath(fill,path);g.DrawPath(edge,path);
        if(selected)AppIcons.Draw(g,"\uE73E",Rectangle.Round(check),Color.FromArgb((int)(255*amount),WindowTheme.AccentForeground));
    }
    internal static Rectangle UnreadBounds(Rectangle poster,int dpi=96)
    {
        var scale = dpi / 96f;
        var width = Math.Max(16, (int)Math.Round(54 * scale * UiScale.Scale));
        var height = Math.Max(12, (int)Math.Round(20 * scale * UiScale.Scale));
        return new(poster.Right-width*3/4,poster.Top-height/2,width,height);
    }

    internal static (Color Fill, Color Edge) UnreadBadgePalette => DashboardWidgetSurface.Toaster
        ? (WindowTheme.Raised, WindowTheme.Accent)
        : (Color.FromArgb(28,127,72), Color.FromArgb(86,201,141));

    private void DrawUnread(Graphics graphics,Rectangle poster,SavedClip clip)
    {
        var amount=UnreadAmount(clip);
        if(amount<=0)return;
        var badge=UnreadBounds(poster,DeviceDpi);
        var state=graphics.Save();var cx=badge.Left+badge.Width/2f;var cy=badge.Top+badge.Height/2f;
        graphics.TranslateTransform(cx,cy);graphics.ScaleTransform((float)amount,(float)amount);graphics.TranslateTransform(-cx,-cy);
        using var shape=WindowTheme.Round(badge,UiScale.Radius(4));
        var palette = UnreadBadgePalette;
        using var fill=new SolidBrush(palette.Fill);
        using var edge=new Pen(palette.Edge);
        graphics.FillPath(fill,shape);graphics.DrawPath(edge,shape);
        WindowTheme.DrawText(graphics,"New",_metaFont,badge,Color.White,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter,transparentSurface:true);graphics.Restore(state);
    }
    private double UnreadAmount(SavedClip clip) => IsUnread?.Invoke(clip) == true ? 1 : _unreadDismissals.GetValueOrDefault(clip.Path);
    private TransitionSurface? _edgeSource;
    private Bitmap? _edgeBlur;
    private byte[]? _edgePixels;

    private void DrawEdgeFade(Graphics graphics, Rectangle clip)
    {
        var fade = EdgeFadeBounds;
        if (fade.Width <= 0 || fade.Height <= 0 || SystemInformation.HighContrast) return;
        var strength = EdgeFadeStrength;
        if (strength <= 0) return;
        if (clip.Contains(fade))
        {
            if (_edgeSource is null || _edgeSource.Width != fade.Width || _edgeSource.Height != fade.Height)
            {
                _edgeSource?.Dispose(); _edgeBlur?.Dispose();
                _edgeSource = new TransitionSurface(fade.Width, fade.Height);
                _edgeBlur = new Bitmap(Math.Max(1, fade.Width / 6), Math.Max(1, fade.Height / 5),
                    System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                _edgePixels = new byte[_edgeBlur.Width * _edgeBlur.Height * 4];
            }
            _edgeSource.CopyFrom(graphics, fade);
            var blur = _edgeBlur!;
            using (var reduced = Graphics.FromImage(blur))
            {
                reduced.CompositingMode = CompositingMode.SourceCopy;
                reduced.InterpolationMode = InterpolationMode.HighQualityBilinear;
                reduced.DrawImage(_edgeSource.Image, new Rectangle(Point.Empty, blur.Size));
            }
            var data = blur.LockBits(new Rectangle(Point.Empty, blur.Size), System.Drawing.Imaging.ImageLockMode.ReadWrite,
                System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try
            {
                var pixels = _edgePixels!;
                Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
                for (var row = 0; row < blur.Height; row++)
                {
                    var alpha = (byte)(204 * strength * Math.Pow(row / (double)Math.Max(1, blur.Height - 1), 1.4));
                    var end = (row + 1) * data.Stride;
                    for (var index = row * data.Stride + 3; index < end; index += 4) pixels[index] = alpha;
                }
                Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
            }
            finally { blur.UnlockBits(data); }
            var state = graphics.Save();
            graphics.InterpolationMode = InterpolationMode.Bilinear;
            graphics.DrawImage(blur, fade);
            graphics.Restore(state);
        }
        var canvas = _compact && !FlatDashboard ? WindowTheme.Surface : BackColor;
        using var shade = new LinearGradientBrush(fade, Color.FromArgb(0, canvas), Color.FromArgb((int)(45 * strength), canvas), 90f);
        graphics.FillRectangle(shade, fade);
    }
    // Only nearby cards enter a bounded queue. Workers choose the closest card
    // after every decode so a fast scroll cannot leave visible cards behind it.
    internal void CollectVisibleCardRegions(Control shell, string keyPrefix, System.Drawing.Color surface, List<ResizeRegion> regions)
    {
        if (!Visible || !IsHandleCreated || !shell.IsHandleCreated || ClientSize.Width < 2 || ClientSize.Height < 2) return;
        var viewport = new Rectangle(0, 0, ClientSize.Width, ClientSize.Height);
        if (_clips.Count == 0)
        {
            regions.Add(new ResizeRegion(
                $"{keyPrefix}-empty",
                shell.RectangleToClient(RectangleToScreen(viewport)),
                0,
                surface,
                RegionContentMode.Centered,
                ZOrder: 1));
            return;
        }
        var scrollY = AutoScrollPosition.Y;
        for (var hIdx = 0; hIdx < _dateHeadings.Count; hIdx++)
        {
            var hdr = _dateHeadings[hIdx].Bounds;
            hdr.Offset(0, scrollY);
            var clippedHdr = Rectangle.Intersect(viewport, hdr);
            if (clippedHdr.Width < 4 || clippedHdr.Height < 4) continue;
            regions.Add(new ResizeRegion(
                $"{keyPrefix}-hdr-{hIdx}",
                shell.RectangleToClient(RectangleToScreen(hdr)),
                0,
                surface,
                RegionContentMode.TopLeft,
                ZOrder: 2));
        }
        var (first, last) = VisibleRange(viewport);
        var cardRadius = (float)CardRadius;
        for (var i = first; i < last; i++)
        {
            var card = CardBounds(i);
            card.Offset(0, scrollY);
            var clipped = Rectangle.Intersect(viewport, card);
            if (clipped.Width < 4 || clipped.Height < 4) continue;
            var cardInShell = shell.RectangleToClient(RectangleToScreen(card));
            var poster = PosterBounds(card);
            var posterInShell = shell.RectangleToClient(RectangleToScreen(poster));
            var asList = RenderAsList(card);
            var mode = (!asList && posterInShell.Width > 2 && posterInShell.Height > 2) ? RegionContentMode.AspectFit : RegionContentMode.TopLeft;
            regions.Add(new ResizeRegion(
                $"{keyPrefix}:{_clips[i].Path}",
                cardInShell,
                cardRadius,
                surface,
                mode,
                ZOrder: 2,
                DrawBorder: false,
                MediaSubRect: posterInShell));
        }
        if (_compact)
        {
            var cols = Columns;
            var cw = CardWidth;
            var ch = CardHeight;
            for (var slot = _clips.Count; slot < DashboardCapacity; slot++)
            {
                var slotCard = new Rectangle(Inset + slot % cols * (cw + Gap), Inset + slot / cols * (ch + Gap), cw, ch);
                slotCard.Offset(0, scrollY);
                var placeholder = PosterBounds(slotCard);
                var clipped = Rectangle.Intersect(viewport, placeholder);
                if (clipped.Width < 4 || clipped.Height < 4) continue;
                regions.Add(new ResizeRegion(
                    $"{keyPrefix}-slot-{slot}",
                    shell.RectangleToClient(RectangleToScreen(placeholder)),
                    MediaRadius,
                    surface,
                    RegionContentMode.Stretch,
                    ZOrder: 1,
                    DrawBorder: true));
            }
        }
    }

    private (int First, int Last) VisibleRange(Rectangle viewport)
    {
        var top = Math.Max(0, viewport.Top - AutoScrollPosition.Y);
        var bottom = Math.Max(top, viewport.Bottom - AutoScrollPosition.Y);
        // Card rows remain ordered even with date headings and incomplete rows.
        // Binary search keeps painting and thumbnail work bounded to the viewport.
        var low = 0; var high = _cardLayout.Length;
        while (low < high) { var middle = (low + high) / 2; if (_cardLayout[middle].Bottom <= top) low = middle + 1; else high = middle; }
        var first = low; high = _cardLayout.Length;
        while (low < high) { var middle = (low + high) / 2; if (_cardLayout[middle].Top < bottom) low = middle + 1; else high = middle; }
        return (first, low);
    }
    private void QueueNearbyThumbnails()
    {
        if (ThumbnailWorkPaused || !Visible || IsDisposed || _loading.IsCancellationRequested) return;
        var area = new Rectangle(0, -ClientSize.Height, ClientSize.Width, ClientSize.Height * 3);
        var (first, last) = VisibleRange(area);
        if(first==_nearbyFirst && last==_nearbyLast) { StartWorkers(); return; }
        _nearbyFirst=first; _nearbyLast=last;
        var nearby = _clips.Skip(first).Take(last - first).DistinctBy(Key).ToDictionary(Key);
        foreach (var key in _queue.Keys.Where(key => !nearby.ContainsKey(key)).ToArray())
        { _queue.Remove(key); _pending.Remove(key); }
        foreach (var clip in nearby.Values.OrderBy(Distance).Take(48)) Enqueue(clip);
        StartWorkers();
    }
    private int Distance(SavedClip clip)
    {
        var index = _indexes.GetValueOrDefault(clip.Path, -1);
        if (index < 0) return int.MaxValue;
        var rect = CardBounds(index); rect.Offset(0, AutoScrollPosition.Y);
        return rect.Bottom < 0 ? -rect.Bottom : rect.Top > ClientSize.Height ? rect.Top - ClientSize.Height : 0;
    }
    private void Enqueue(SavedClip clip)
    {
        var key = Key(clip);
        if (!_thumbnails.ContainsKey(key) && !_failed.Contains(key) && _pending.Add(key)) _queue[key] = clip;
    }
    private void EnsureThumbnail(SavedClip clip)
    {
        if (ThumbnailWorkPaused || !Visible || IsDisposed || _loading.IsCancellationRequested) return;
        Enqueue(clip); StartWorkers();
    }
    private void StartWorkers()
    {
        if (!_thumbnailPresentation.IsCompleted) return;
        if (_scrollMotion.Running) return;
        while (_workers < 3 && _queue.Count > 0 && !ThumbnailWorkPaused && Visible && !IsDisposed && !_loading.IsCancellationRequested)
        {
            _workers++;
            var job = WorkAsync(_loading.Token); _jobs.Add(job); _ = TrackAsync(job);
        }
    }
    private async Task WorkAsync(CancellationToken token)
    {
        await Task.Yield();
        try
        {
            while (!token.IsCancellationRequested && !ThumbnailWorkPaused && Visible && !IsDisposed && _queue.Count > 0)
            {
                if (!_thumbnailPresentation.IsCompleted || _scrollMotion.Running && _workers > 1) break;
                var next = _queue.MinBy(pair => Distance(pair.Value));
                _queue.Remove(next.Key);
                await LoadAsync(next.Value, next.Key, token);
            }
        }
        finally { _workers--; if (!IsDisposed) { QueueNearbyThumbnails(); StartWorkers(); } }
    }
    private void CancelQueuedThumbnails()
    {
        _nearbyFirst = _nearbyLast = -1;
        _loading.Cancel();
        foreach (var key in _queue.Keys) _pending.Remove(key);
        _queue.Clear();
        var changed = _thumbnailChanged; _thumbnailChanged = new(TaskCreationOptions.RunContinuationsAsynchronously); changed.TrySetResult();
    }
    internal async Task PrepareVisibleThumbnailsAsync(bool waitForCompletion = false)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!IsDisposed && Visible && !ThumbnailWorkPaused && (waitForCompletion || clock.Elapsed < TimeSpan.FromSeconds(1)))
        {
            var (first, last) = VisibleRange(ClientRectangle);
            var missing = _clips.Skip(first).Take(last-first).Where(clip => !_thumbnails.ContainsKey(Key(clip)) && !_failed.Contains(Key(clip))).ToArray();
            if (missing.Length == 0) { QueueNearbyThumbnails(); return; }
            var changed = _thumbnailChanged.Task;
            foreach (var clip in missing) EnsureThumbnail(clip);
            if (waitForCompletion) { await changed; continue; }
            var remaining = TimeSpan.FromSeconds(1) - clock.Elapsed;
            if (remaining <= TimeSpan.Zero) return;
            try { await changed.WaitAsync(remaining); }
            catch (TimeoutException) { return; }
        }
    }
    private async Task TrackAsync(Task job) { try { await job; } finally { _jobs.Remove(job); } }
    private Size PosterRasterSize(Size poster)
    {
        if (!FlatDashboard || _dashboardReferenceWidth <= 0) return poster;
        return new Size(Math.Max(1, (LayoutWidth - 2 * Inset - (Columns - 1) * Gap) / Columns - 14), poster.Height);
    }
    private async Task LoadAsync(SavedClip clip, string key, CancellationToken token)
    {
        Thumbnail? prepared = null;
        try
        {
            var targetSize = PosterRasterSize(PosterBounds(new Rectangle(0,0,CardWidth,CardHeight)).Size);
            prepared = await Task.Run(() =>
            {
                var thumbnail=_cache.Load(clip,token); Bitmap? bitmap=null,appIcon=null; Thumbnail? result=null;
                try
                {
                    bitmap=new Bitmap(thumbnail.Width,thumbnail.Height,PixelFormat.Format32bppRgb);
                    var bits=bitmap.LockBits(new Rectangle(0,0,bitmap.Width,bitmap.Height),ImageLockMode.WriteOnly,PixelFormat.Format32bppRgb);
                    try { for(var row=0;row<bitmap.Height;row++)Marshal.Copy(thumbnail.Bgra,row*bitmap.Width*4,bits.Scan0+row*bits.Stride,bitmap.Width*4); }
                    finally { bitmap.UnlockBits(bits); }
                    appIcon=clip.Game.Length>0?ClipApplicationIcon.Load(clip):null;
                    result=new Thumbnail(bitmap,thumbnail.Metadata,appIcon); bitmap=appIcon=null; result.Raster(targetSize,_compact); token.ThrowIfCancellationRequested(); return result;
                }
                catch { result?.Dispose(); bitmap?.Dispose(); appIcon?.Dispose(); throw; }
            }, token);
            token.ThrowIfCancellationRequested();
            if (IsDisposed || token.IsCancellationRequested) return;
            if (_thumbnails.Remove(key, out var old)) old.Dispose();
            _lru.Remove(key); _lru.AddLast(key); _thumbnails[key] = prepared; prepared = null;
            var maxItems = _compact ? 32 : 64;
            var maxBytes = _compact ? 64L * 1024 * 1024 : 112L * 1024 * 1024;
            while (_thumbnails.Count > 1 && (_thumbnails.Count > maxItems || _thumbnails.Values.Sum(image => image.RasterBytes) > maxBytes))
            {
                var oldest = _lru.First!.Value; _lru.RemoveFirst();
                if (_thumbnails.Remove(oldest, out var entry)) entry.Dispose();
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception error) { if (!IsDisposed && !token.IsCancellationRequested) { _failed.Add(key); _log("clip_thumbnail_failed", error); } }
        finally
        {
            prepared?.Dispose(); _pending.Remove(key);
            var changed = _thumbnailChanged; _thumbnailChanged = new(TaskCreationOptions.RunContinuationsAsynchronously); changed.TrySetResult();
            if (!IsDisposed)
            {
                var index = _indexes.GetValueOrDefault(clip.Path, -1);
                if (index >= 0) { var card = CardBounds(index); card.Offset(0, AutoScrollPosition.Y); Invalidate(card); }
            }
        }
    }
    internal bool IsBackgroundAt(Point point) => Hit(point) < 0;
    private int Hit(Point point)
    {
        if (InFade(point)) return -1;
        if(_hover>=0&&_hover<_clips.Count){var raised=PresentedCardBounds(_hover);raised.Offset(0,AutoScrollPosition.Y);if(raised.Contains(point))return _hover;}
        var (first, last) = Reflowing ? (0, _cardLayout.Length) : VisibleRange(new Rectangle(point, new Size(1, 1)));
        point.Offset(0, -AutoScrollPosition.Y);
        for (var index = last-1; index >= first; index--) if (CardBounds(index).Contains(point)) return index;
        return -1;
    }
    private void HoverCard(int index)
    {
        if (_gamingPaused) return;
        if (index < 0 || _hover != index) _hoverPreview.Stop(this);
        if (!SelectionMode && !_scrollMotion.Running && index >= 0 && index < _clips.Count && !_hoverPreview.IsFor(this, _clips[index]))
        {
            var clip = _clips[index];
            _hoverPreview.Hover(this, clip, () => index < _clips.Count && _clips[index] == clip &&
                !SelectionMode && !_scrollMotion.Running && MouseButtons == MouseButtons.None && ClipHoverPreview.PointerOver(this) && Hit(PointToClient(Cursor.Position)) == index,
                () => { var rect = CardBounds(index); rect.Offset(0, AutoScrollPosition.Y); return rect; });
        }
        if (_hover == index) return;
        _hover = index; Cursor = index < 0 ? Cursors.Default : Cursors.Hand;
        var starts = _hoverLevels.Where(pair => pair.Value > .001).ToDictionary(pair => pair.Key, pair => pair.Value);
        if (index >= 0) starts.TryAdd(index, 0);
        _hoverMotion.Start(220, t =>
        {
            _hoverLevels.Clear();
            foreach (var pair in starts) _hoverLevels[pair.Key] = pair.Value + ((pair.Key == index ? 1 : 0) - pair.Value) * t;
            foreach (var cardIndex in starts.Keys)
            {
                if (cardIndex < 0 || cardIndex >= _cardLayout.Length) continue;
                var cardRect = CardBounds(cardIndex);
                var bounds = Rectangle.Inflate(cardRect, 20, 20);
                var badge = Rectangle.Inflate(UnreadBounds(PosterBounds(cardRect), DeviceDpi), 14, 14);
                bounds = Rectangle.Union(bounds, badge);
                bounds.Offset(0, AutoScrollPosition.Y);
                Invalidate(bounds);
            }
        }, interactive: true, highRefresh: ListMode);
    }
    protected override void OnMouseMove(MouseEventArgs args)
    {
        base.OnMouseMove(args);
        if(_fileDragging)return;
        if (_fileDragOrigin is {} origin && args.Button==MouseButtons.Left &&
            _pressed>=0 && _pressed<_clips.Count)
        {
            var threshold=SystemInformation.DragSize;
            var clickArea=new Rectangle(origin.X-threshold.Width/2,origin.Y-threshold.Height/2,
                threshold.Width,threshold.Height);
            if(!clickArea.Contains(args.Location))
            {
                DragFile(_clips[_pressed]);
                return;
            }
        }
        var index=Hit(args.Location);
        HoverCard(index);
        Cursor=index>=0||InFade(args.Location)?Cursors.Hand:Cursors.Default;
    }

    internal static DataObject CreateFileDropData(SavedClip clip)
    {
        var directory = Path.GetDirectoryName(clip.Path) ?? throw new IOException("The clip has no containing folder.");
        var path = WindowsStorage.ResolveFile(new ClipLibrary(directory).ValidatePath(clip.Path));
        if (new FileInfo(path).Length <= 0) throw new IOException("The clip is empty.");
        var data = new DataObject();
        data.SetFileDropList(new System.Collections.Specialized.StringCollection { path });
        data.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes((int)DragDropEffects.Copy)));
        return data;
    }

    private void DragFile(SavedClip clip)
    {
        _fileDragging=true;
        StopReflow();
        ResetPress();
        Capture=false;
        _hoverPreview.Stop(this);
        _hoverMotion.Stop();
        _hoverLevels.Clear();
        _hover = -1;
        Cursor = Cursors.Arrow;
        _scrollMotion.Stop();
        Invalidate();
        try
        {
            var data = CreateFileDropData(clip);
            _thumbnails.TryGetValue(Key(clip),out var thumbnail);
            using var dragImage=ClipDragPreview.CreateThumbnail(thumbnail?.Image);
            try { _fileDragPreview=new ClipDragPreview(dragImage,FindForm()); }
            catch (System.ComponentModel.Win32Exception) { }
            DoDragDrop(data,DragDropEffects.Copy);
        }
        catch(Exception error) when(error is IOException or ArgumentException or UnauthorizedAccessException or ExternalException or System.ComponentModel.Win32Exception)
        { if(!IsDisposed)_log("clip_drag_failed",error); }
        finally
        {
            _fileDragPreview?.Dispose();
            _fileDragPreview=null;
            _fileDragging=false;
        }
    }

    protected override void OnGiveFeedback(GiveFeedbackEventArgs args)
    {
        base.OnGiveFeedback(args);
        ClipDragPreview.UseArrow(args);
        _fileDragPreview?.FollowPointer();
    }

    protected override void OnQueryContinueDrag(QueryContinueDragEventArgs args)
    {
        base.OnQueryContinueDrag(args);
        if(IsDisposed||!Visible)args.Action=DragAction.Cancel;
        else if (_fileDragging) _fileDragPreview?.FollowPointer();
    }
    protected override void OnMouseLeave(EventArgs args) { base.OnMouseLeave(args); HoverCard(-1); }
    protected override void OnMouseDown(MouseEventArgs args)
    {
        _keyboardSelection = false;
        Invalidate();
        base.OnMouseDown(args); Focus(); var index = Hit(args.Location);
        if (args.Button == MouseButtons.Left && InFade(args.Location))
        { _scrollMotion.Move(-AutoScrollPosition.Y, 160, Math.Max(0, _contentHeight - ClientSize.Height)); return; }
        if (index >= 0 && args.Button == MouseButtons.Left)
        {
            _pressed = index; _press = 0; Capture = true;
            var card=PresentedCardBounds(index);
            card.Offset(0,AutoScrollPosition.Y);
            var poster=PosterBounds(card);
            var selectionBox=new Rectangle(poster.Left+10,poster.Top+10,26,26);
            if(!SelectionMode && poster.Contains(args.Location) &&
                (_compact || !selectionBox.Contains(args.Location)))
                _fileDragOrigin=args.Location;
            SelectPath(_clips[index].Path, ensureVisible: false);
            _pressMotion.Start(MotionTokens.PressMs, t => { _press = t; Invalidate(); });
        }
    }
    protected override void OnMouseUp(MouseEventArgs args)
    {
        _fileDragOrigin=null;
        var index = _pressed;
        var open = args.Button == MouseButtons.Left && index >= 0 && index < _clips.Count && Hit(args.Location) == index;
        var from = _press;
        base.OnMouseUp(args);
        if (args.Button == MouseButtons.Right && Hit(args.Location) is var hit && hit >= 0)
        {
            _hoverPreview.Stop(this);
            ClipMenuRequested?.Invoke(_clips[hit], PointToScreen(args.Location));
            return;
        }
        if (open)
        {
            var card = PresentedCardBounds(index); card.Offset(0, AutoScrollPosition.Y);
            var poster = PosterBounds(card);
            var checkbox = new Rectangle(poster.Left + 10, poster.Top + 10, 26, 26);
            if (SelectionMode) ToggleMarked(index);
            else if (!_compact&&checkbox.Contains(args.Location)) SelectionRequested?.Invoke(_clips[index]);
            else ClipOpened?.Invoke(_clips[index]);
        }
        Capture = false;
        if (Visible && index >= 0)
        {
            _pressed = index;
            _pressMotion.Start(MotionTokens.FeedbackMs, t => { _press = from * (1 - t); Invalidate(); }, ResetPress);
        }
    }
    private void ResetPress() { _fileDragOrigin=null; _pressMotion.Stop(); _pressed = -1; _press = 0; Invalidate(); }
    protected override void OnMouseCaptureChanged(EventArgs args) { if (!Capture) ResetPress(); base.OnMouseCaptureChanged(args); }
    protected override void OnLostFocus(EventArgs args) { _keyboardSelection = false; ResetPress(); Invalidate(); base.OnLostFocus(args); }
    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End || base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs args)
    {
        if (args.KeyCode is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End)
        {
            _keyboardSelection = true;
            Invalidate();
        }
        if ((args.KeyCode == Keys.Apps || args.Shift && args.KeyCode == Keys.F10) && SelectedClip is { } menuClip)
        {
            _hoverPreview.Stop(this);
            var bounds = VisibleClipBounds(menuClip) ?? RectangleToScreen(ClientRectangle);
            ClipMenuRequested?.Invoke(menuClip, new Point(bounds.Left + 12, bounds.Top + 12));
            args.Handled = args.SuppressKeyPress = true;
            return;
        }
        if (!_compact && args.Control && args.KeyCode == Keys.A) { SelectAll(); args.SuppressKeyPress = true; return; }
        if (SelectionMode && args.KeyCode == Keys.Escape) { SetSelectionMode(false); args.SuppressKeyPress = true; return; }
        if (SelectionMode && args.KeyCode == Keys.Delete) { if (_marked.Count > 0) DeleteRequested?.Invoke(); args.SuppressKeyPress = true; return; }
        var index = _clips.ToList().FindIndex(clip => clip.Path == _selected);
        var next = index < 0 ? 0 : args.KeyCode switch { Keys.Left => index - 1, Keys.Right => index + 1, Keys.Up => index - Columns, Keys.Down => index + Columns,
            Keys.Home => 0, Keys.End => _clips.Count - 1, _ => index };
        if (_clips.Count > 0 && (next != index || args.KeyCode is Keys.Enter or Keys.Space))
        { SelectPath(_clips[Math.Clamp(next, 0, _clips.Count - 1)].Path, args.KeyCode is Keys.Enter or Keys.Space); args.Handled = args.SuppressKeyPress = true; }
        base.OnKeyDown(args);
    }
    internal async Task CancelAndWaitAsync() { _hoverPreview.Stop(this); _suspended = true; CancelQueuedThumbnails(); await Task.WhenAll(_jobs.ToArray()); }
    private bool _gamingPaused;
    private bool ThumbnailWorkPaused => _suspended || _gamingPaused;
    internal void SetGamingPaused(bool paused)
    {
        if (_gamingPaused == paused) return;
        _gamingPaused = paused;
        if (paused)
        {
            _hoverPreview.Stop(this);
            _hoverMotion.Stop();
            _hoverLevels.Clear();
            _hover = -1;
            CancelQueuedThumbnails();
        }
        else if (!_suspended && Visible && !IsDisposed)
        {
            if (_loading.IsCancellationRequested) { _loading.Dispose(); _loading = new(); }
            QueueNearbyThumbnails();
            Invalidate();
        }
    }
    internal void ResumeThumbnails()
    {
        if (IsDisposed) return;
        _suspended = !Visible;
        if (_loading.IsCancellationRequested) { _loading.Dispose(); _loading = new CancellationTokenSource(); }
        QueueNearbyThumbnails(); Invalidate();
    }
    private void ClearImages() { foreach (var item in _thumbnails.Values) item.Dispose(); _thumbnails.Clear(); _lru.Clear(); }
    internal void ReleaseThumbnails() { _hoverPreview.Stop(this); CancelQueuedThumbnails(); ClearImages(); }
    protected override void OnVisibleChanged(EventArgs args)
    {
        base.OnVisibleChanged(args);
        if (!Visible)
        {
            StopReflow(); _hoverPreview?.Stop(this); ResetPress(); _scrollMotion.Stop(); _hoverMotion.Stop(); _hoverLevels.Clear(); _hover = -1; _suspended = true; CancelQueuedThumbnails();
            _edgeSource?.Dispose(); _edgeSource = null; _edgeBlur?.Dispose(); _edgeBlur = null; _edgePixels = null;
            foreach (var item in _thumbnails.Values) item.ReleaseDerived();
        }
        else { _suspended = false; if (_loading.IsCancellationRequested) { _loading.Dispose(); _loading = new CancellationTokenSource(); } QueueNearbyThumbnails(); Invalidate(); }
    }
    protected override void Dispose(bool disposing)
    { if (disposing) { _edgeSource?.Dispose(); _edgeBlur?.Dispose(); _fileDragPreview?.Dispose(); _selectionMotion.Dispose();_unreadMotion.Dispose();_reflowMotion.Dispose(); _hoverPreview.Stop(this); _pressMotion.Dispose(); _scrollMotion.Dispose(); _hoverMotion.Dispose(); CancelQueuedThumbnails(); _loading.Dispose(); ClearImages(); } base.Dispose(disposing); }
    protected override AccessibleObject CreateAccessibilityInstance() => new GalleryAccessibility(this);
    private sealed class GalleryAccessibility(ClipGallery owner) : ControlAccessibleObject(owner)
    {
        public override AccessibleRole Role => AccessibleRole.List;
        public override AccessibleStates State => base.State | (owner.SelectionMode ? AccessibleStates.MultiSelectable : 0);
        public override int GetChildCount() => owner._clips.Count;
        public override AccessibleObject? GetChild(int index) => index >= 0 && index < owner._clips.Count ? new CardAccessibility(owner, owner._clips[index], this) : null;
    }
    private sealed class CardAccessibility(ClipGallery owner, SavedClip clip, AccessibleObject parent) : AccessibleObject
    {
        private int Index => owner._clips.ToList().FindIndex(item => item.Path == clip.Path);
        public override string? Name { get => clip.Name; set { } }
        public override AccessibleRole Role => AccessibleRole.ListItem;
        public override AccessibleObject Parent => parent;
        public override string DefaultAction => owner.SelectionMode ? "Toggle selection" : "Open clip";
        public override AccessibleStates State => AccessibleStates.Selectable | AccessibleStates.Focusable |
            ((owner.SelectionMode ? owner._marked.Contains(clip.Path) : clip.Path == owner._selected) ? AccessibleStates.Selected : 0) | (Index < 0 ? AccessibleStates.Unavailable : 0) |
            (!owner.ClientRectangle.IntersectsWith(owner.RectangleToClient(Bounds)) ? AccessibleStates.Offscreen : 0);
        public override Rectangle Bounds { get { var index = Index; if (index < 0 || owner.IsDisposed) return Rectangle.Empty; var rect = owner.CardBounds(index); rect.Offset(0, owner.AutoScrollPosition.Y); return owner.RectangleToScreen(rect); } }
        public override void DoDefaultAction() { if (!owner.IsDisposed) owner.SelectPath(clip.Path, true); }
        public override void Select(AccessibleSelection flags)
        {
            if (owner.IsDisposed || Index < 0) return;
            owner.SelectPath(clip.Path);
            if (!owner.SelectionMode) return;
            if ((flags & AccessibleSelection.TakeSelection) != 0) owner._marked.Clear();
            if ((flags & (AccessibleSelection.TakeSelection | AccessibleSelection.AddSelection)) != 0) owner._marked.Add(clip.Path);
            if ((flags & AccessibleSelection.RemoveSelection) != 0) owner._marked.Remove(clip.Path);
            owner.SelectionChanged?.Invoke(); owner.Invalidate();
        }
    }
}

