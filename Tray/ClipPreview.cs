using System.Windows.Forms.Integration;
using System.Diagnostics;
using Stretch = System.Windows.Media.Stretch;
using MediaElement = System.Windows.Controls.MediaElement;
using MediaState = System.Windows.Controls.MediaState;
using InstantReplay.Poc.Encoding;
using InstantReplay.Poc.Audio;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using WpfMedia = System.Windows.Media;
using WpfAnimation = System.Windows.Media.Animation;
using WpfRect = System.Windows.Rect;

namespace InstantReplay.Tray;

// Playback is isolated from capture. No media is loaded until the user opens a clip.
internal sealed partial class ClipPreview : GlassUserControl
{
    private readonly GlassLayout _transport;
    private readonly Panel _videoContainer = new GlassPanel { Dock = DockStyle.Fill, Margin = Padding.Empty };
    private ElementHost? _host;
    private MediaElement? _media;
    private System.Windows.Controls.Image? _loadingPoster;
    private CropOverlay? _crop;
    private System.Windows.Controls.Grid? _videoLayers;
    // MediaElement measures to the video's aspect ratio. Transform its full-viewport
    // parent so framing/clip coordinates also include any letterbox margins.
    private System.Windows.Controls.Grid? _videoPlane;
    private System.Windows.Controls.TextBlock? _captionText;
    private System.Windows.Controls.Border? _captionBadge;
    private IReadOnlyList<CaptionCue> _captions = [];
    private bool _showCaptionSpeakers;
    internal void SetCaptions(IReadOnlyList<CaptionCue> cues, bool speakers, double place = 1)
    { _captions = cues; _showCaptionSpeakers = speakers; UpdateCaption(); ShowCaptionAt(place); }
    private void UpdateCaption()
    {
        if (_captionText is null || _captionBadge is null) return;
        var position = Position.TotalSeconds; var lo = 0; var hi = _captions.Count - 1; var found = -1;
        while (lo <= hi) { var middle = lo + (hi - lo) / 2; if (_captions[middle].Start <= position) { found = middle; lo = middle + 1; } else hi = middle - 1; }
        var cue = found >= 0 && position < _captions[found].End ? _captions[found] : null;
        var text = cue is null ? "" : (_showCaptionSpeakers ? cue.Speaker + ": " : "") + cue.Text;
        if (_captionText.Text != text) _captionText.Text = text;
        _captionBadge.Visibility = text.Length == 0 ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible;
    }
    private WpfMedia.ScaleTransform? _viewScale;
    private WpfMedia.TranslateTransform? _viewOffset;
    private WpfMedia.RectangleGeometry? _viewClip;
    private double? _pendingCropAspect;
    private bool _wpfReady;
    internal bool HasWpfHost => _wpfReady;
    private bool _animateFraming;
    private bool _framingEnabled = true;
    internal VideoCrop Crop => _crop?.Selection ?? new VideoCrop();
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool CropMode
    {
        get => _crop?.Editing ?? false;
        set { if (_crop is null || _crop.Editing == value) return; if (!value && _crop.Selecting) { _crop.CancelDraw(); return; } _crop.Editing = value; ApplyFraming(false); }
    }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool FramingEnabled
    {
        get => _framingEnabled;
        set { _framingEnabled = value; ApplyFraming(false); }
    }
    internal IReadOnlyDictionary<Control,Rectangle> CaptureTransport(Control root)
    {
        // A paused clip hides the bar; its stale bounds would copy a strip of video.
        if(!_transport.Visible)return new Dictionary<Control,Rectangle>();
        Rectangle Bounds(Control control)=>root.RectangleToClient(control.RectangleToScreen(control.ClientRectangle));
        var centre=_transport.Controls.OfType<RoundedButton>().Select(Bounds).Aggregate(Rectangle.Union);
        var volume=_transport.GetControlFromPosition(4,0)!;
        // Three fixed-size groups follow their left, centre and right anchors.
        return new Dictionary<Control,Rectangle>{[_time]=Bounds(_time),[_toggle]=centre,[volume]=Bounds(volume)};
    }
    internal Rectangle DisplayedPictureBounds
    {
        get
        {
            if(_host is null||_viewClip is null||_videoLayers is null||_videoPlane is null||_viewClip.Rect.IsEmpty||_videoLayers.ActualWidth<=0||_videoLayers.ActualHeight<=0)return _host?.ClientRectangle??_videoContainer.ClientRectangle;
            var box=_videoPlane.TransformToAncestor(_videoLayers).TransformBounds(_viewClip.Rect);
            return Rectangle.Intersect(_host.ClientRectangle,Rectangle.Round(new RectangleF((float)(box.X*_host.Width/_videoLayers.ActualWidth),(float)(box.Y*_host.Height/_videoLayers.ActualHeight),(float)(box.Width*_host.Width/_videoLayers.ActualWidth),(float)(box.Height*_host.Height/_videoLayers.ActualHeight))));
        }
    }
    internal double Magnification => VideoFraming.Zoom(Crop);
    internal double MaximumMagnification => _crop is null ? 1 : Math.Clamp(Math.Min(_crop.VideoWidth, _crop.VideoHeight) / 16.0, 1, 4);
    internal Size SourceSize => _crop is null ? Size.Empty : new(_crop.VideoWidth, _crop.VideoHeight);
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal double? CropAspect
    {
        get => _crop is not null ? _crop.AspectRatio : _pendingCropAspect;
        set { _pendingCropAspect = value; if (_crop is not null) _crop.AspectRatio = value; }
    }
    internal event Action? MediaLoaded;
    internal event Action? MediaReleased;
    internal event Action<TimeSpan>? PositionChanged;
    internal event Action<VideoCrop>? CropChanged;
    internal event Action? FullscreenRequested;
    private readonly RoundedButton _fullscreen = new RoundedButton("Fullscreen video (F11)") { Name = "VideoFullscreen", Borderless = true }.WithIcon("\uE740", true);
    internal void SetFullscreen(bool fullscreen)
    {
        IsFullscreen = fullscreen; PlayingChanged?.Invoke();
        _fullscreen.Text=fullscreen?"Exit fullscreen (Esc)":"Fullscreen video (F11)";
        _fullscreen.UpdateIcon(fullscreen?"\uE73F":"\uE740");
    }
    internal void ResetCrop() { CropMode = false; _crop?.Reset(); }
    internal void BeginCropDraw() { if (!_ready || !FramingEnabled || _crop is null) return; Pause(); CropMode = true; _crop.BeginDraw(); }
    internal void BeginCropAdjust() { if (!_ready || !FramingEnabled || _crop is null) return; Pause(); CropMode = true; _crop.BeginAdjust(); }
    internal void CancelCropDraw() { if (CropMode) _crop?.CancelDraw(); }
    internal void SetCrop(VideoCrop crop) { EnsureWpfHost(); _crop?.Set(crop); }
    internal void SetMagnification(double zoom)
    {
        if (!_ready || !FramingEnabled) return;
        SetFraming(VideoFraming.Magnify(Crop, Math.Min(zoom, MaximumMagnification)));
    }
    internal void SetMagnificationAt(double zoom, System.Windows.Point pointer)
    {
        if (!_ready || !FramingEnabled || _viewClip is null || _videoLayers is null || _videoPlane is null || _crop is null || _viewClip.Rect.IsEmpty) return;
        var video = VideoFraming.Fit(_videoLayers.ActualWidth, _videoLayers.ActualHeight, _crop.VideoWidth, _crop.VideoHeight);
        var inverse = _videoPlane.TransformToAncestor(_videoLayers).Inverse;
        if (video.IsEmpty || inverse is null) return;
        // Read the currently drawn transform, including an interrupted zoom animation.
        var source = inverse.Transform(pointer);
        if (!_viewClip.Rect.Contains(source)) return;
        var sourceAnchor = new System.Windows.Point(Math.Clamp((source.X - video.X) / video.Width, 0, 1), Math.Clamp((source.Y - video.Y) / video.Height, 0, 1));
        var destination = new System.Windows.Point(Math.Clamp((pointer.X - video.X) / video.Width, 0, 1), Math.Clamp((pointer.Y - video.Y) / video.Height, 0, 1));
        SetFraming(VideoFraming.MagnifyAt(Math.Min(zoom, MaximumMagnification), sourceAnchor, destination));
    }
    private void SetFraming(VideoCrop crop)
    {
        if (_crop is null) return;
        _ = crop.Pixels(_crop.VideoWidth, _crop.VideoHeight);
        CancelCropDraw();
        _crop.Editing = false;
        _animateFraming = true;
        try { _crop.Set(crop); }
        finally { _animateFraming = false; }
    }
    private readonly Label _message = new GlassLabel() { Name = "MediaMessage", Text = "Select a clip to preview", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, AutoEllipsis = true };
    private readonly Label _title = new GlassLabel() { Text = "PREVIEW", AutoSize = false, Dock = DockStyle.Fill, AutoEllipsis = true };
    private readonly Label _time = new GlassLabel() { Text = "00:00 / 00:00", AutoSize = true, Anchor = AnchorStyles.Left, AnimateChanges = false };
    private readonly RoundedButton _toggle = new RoundedButton("Play") { Name = "VideoPlayPause", Borderless = true }.WithIcon("\uE768", true);
    private readonly TrackBar _seek = new ModernSlider() { Minimum = 0, Maximum = 1000, TickStyle = TickStyle.None, Dock = DockStyle.Fill, AccessibleName = "Preview position", Enabled = false };
    private readonly TrackBar _volume = new ModernSlider() { Minimum = 0, Maximum = 100, Value = 60, TickStyle = TickStyle.None, Width = 90, AccessibleName = "Preview volume" };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 250 };
    private readonly TableLayoutPanel _layout;
    private bool _playing;
    private bool _ready;
    private bool _updatingSeek;
    private bool _disposed;
    private bool _playOnOpen;
    private bool _validTrim;
    private double _editVolume = 1;
    internal void SetEditVolume(double gain) { _editVolume = AudioMixSettings.ValidateGain(gain); UpdateVolume(); }
    private EditedClipAudio? _audio;
    private IReadOnlyList<SoundEffectClip> _soundEffects=[];
    private bool _soundAudioPreparing;
    private async Task PrepareSoundAudioAsync()
    {
        _soundAudioPreparing=true;
        try{await ConfigureAudioAsync(CancellationToken.None);}
        catch(Exception error){if(!_disposed)Fail(error);}
        finally{_soundAudioPreparing=false;}
    }
    internal void SetSoundEffects(IReadOnlyList<SoundEffectClip> sounds)
    {
        _soundEffects=sounds;
        if(_audio is not null)_audio.SoundEffects=sounds;
        else if(sounds.Count>0&&!_soundAudioPreparing)_=PrepareSoundAudioAsync();
    }
    private IReadOnlyList<ZoomKeyframe> _zoomKeys = [];
    private IReadOnlyList<SpeedSection> _speedSections = [];
    private AudioProcessing _processing = new();
    private bool HasCustomSpeed => _speedSections.Count > 0 || Math.Abs(IslandSpeeds[_islandSpeedIndex] - 1.0) > .0001;
    private IReadOnlyList<SpeedSection> EffectiveSpeeds()
    {
        var island = IslandSpeeds[_islandSpeedIndex];
        if (Math.Abs(island - 1.0) <= .0001) return _speedSections;
        var total = Math.Max(0.1, _duration.TotalSeconds);
        var defaultRate = Math.Clamp(island, 0.25, 2.0);
        if (_speedSections.Count == 0) return [new SpeedSection(0, total, defaultRate)];
        var combined = new List<SpeedSection>(_speedSections.Count * 2 + 1);
        var cursor = 0d;
        foreach (var s in _speedSections)
        {
            if (s.Start - cursor >= VideoEdit.ShortestEffect) combined.Add(new SpeedSection(cursor, s.Start, defaultRate));
            combined.Add(new SpeedSection(Math.Max(cursor, s.Start), s.End, Math.Clamp(s.Rate * island, 0.25, 2.0)));
            cursor = s.End;
        }
        if (total - cursor >= VideoEdit.ShortestEffect) combined.Add(new SpeedSection(cursor, total, defaultRate));
        return combined;
    }
    internal void ConfigureEdits(IReadOnlyList<ZoomKeyframe> zoom, IReadOnlyList<SpeedSection> speeds, AudioProcessing processing)
    {
        if(_zoomKeys.SequenceEqual(zoom)&&_speedSections.SequenceEqual(speeds)&&_processing==processing)return;
        var position = Position; var resume = _playing; if (resume) Pause();
        _zoomKeys = zoom; _speedSections = speeds; _processing = processing; _motionPosition = position;
        if (_media is not null) _media.Position = position;
        if (_audio is not null) { _audio.Speeds = EffectiveSpeeds(); _audio.Processing = processing; }
        UpdateMotion(); if (resume) Play();
    }
    private void UpdateMotion()
    {
        if (!_ready || _media is null) return;
        var effective = EffectiveSpeeds();
        var edit = new VideoEdit(TimeSpan.Zero, _duration, Crop, Zooms: _zoomKeys, Speeds: effective, ZoomRanges: _zoomRanges);
        var speed = edit.SpeedAt(Position.TotalSeconds);
        if (_speedSections.Count == 0 || !edit.Speeds!.Any(s => Position.TotalSeconds >= s.Start && Position.TotalSeconds <= s.End))
            speed = IslandSpeeds[_islandSpeedIndex];
        if (Math.Abs(_media.SpeedRatio - speed) > .0001)
        { var position = Position; _media.SpeedRatio = speed; if (HasCustomSpeed) _media.Position = position; }
        if (_playing && HasCustomSpeed && Math.Abs((_media.Position - Position).TotalSeconds) > .12 && Stopwatch.GetElapsedTime(_lastClockCorrection).TotalMilliseconds > 200)
        { _media.Position = Position; _lastClockCorrection = Stopwatch.GetTimestamp(); }
        if (_zoomKeys.Count > 0||_zoomRanges.Count>0) ApplyFraming(false);
        UpdateFilter(); UpdateOverlays();
    }
    private WasapiOut? _audioOutput;
    private TimeSpan _duration;
    private TimeSpan _trimStart, _trimEnd;
    internal TimeSpan TrimStart => _trimStart;
    internal TimeSpan TrimEnd => _trimEnd;
    internal int AudioTrackCount => _audio?.Tracks.Count ?? 0;
    internal IReadOnlyList<ClipAudioTrack> AudioTracks => _audio?.Tracks ?? [];
    private TaskCompletionSource? _opened;
    internal string? LoadedPath { get; private set; }
    internal bool IsPlaying => _playing;
    private TimeSpan _motionPosition;
    private VideoEdit? _playTiming;
    private long _playStarted, _audioClockOrigin, _lastClockCorrection;
    // The rendered audio clock owns time-stretched playback. Video, captions and
    // the playhead map that one output clock back into source time. Silent clips
    // use the monotonic clock; ordinary playback retains its existing media clock.
    internal TimeSpan Position
    {
        get
        {
            if (!_playing) return _motionPosition;
            if (!HasCustomSpeed)
                return _media is null ? _motionPosition : TimeSpan.FromTicks(Math.Clamp(_media.Position.Ticks, _motionPosition.Ticks, _trimEnd.Ticks));
            if (!_playing || _playTiming is null) return _motionPosition;
            var seconds = Stopwatch.GetElapsedTime(_playStarted).TotalSeconds;
            if (_audioOutput is { } output)
            {
                try { seconds = Math.Max(0, (output.GetPosition() - _audioClockOrigin) / (double)output.OutputWaveFormat.AverageBytesPerSecond); }
                catch (Exception error) when (error is ObjectDisposedException or System.Runtime.InteropServices.COMException) { }
            }
            return TimeSpan.FromSeconds(_playTiming.SourceAt(seconds));
        }
    }
    internal TimeSpan Duration => _duration;
    internal event Action<Exception>? PlaybackFailed;

    internal ClipPreview()
    {
        Dock = DockStyle.Fill;
        MinimumSize = new Size(320, 220);
        var layout = new GlassLayout { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(16) };
        _layout = layout;
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var video = _videoContainer;
        video.Controls.Add(_message);
        _message.BringToFront();
        var transport=_transport=new GlassLayout{Name="PreviewTransport",Dock=DockStyle.Fill,Height=44,ColumnCount=5,RowCount=1,Margin=Padding.Empty};
        transport.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        for(var i=0;i<3;i++)transport.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,36));
        transport.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        _toggle.AutoSize=false;_toggle.MinimumSize=Size.Empty;_toggle.Size=new(34,36);
        var previousFrame=new RoundedButton("Previous frame"){Name="PreviousVideoFrame",Borderless=true,AutoSize=false,MinimumSize=Size.Empty,Size=new(34,36)}.WithIcon("\uE892",true);
        var nextFrame=new RoundedButton("Next frame"){Name="NextVideoFrame",Borderless=true,AutoSize=false,MinimumSize=Size.Empty,Size=new(34,36)}.WithIcon("\uE893",true);
        previousFrame.IconPainter=(g,b,c)=>AppIcons.DrawFrameStep(g,b,c,false);
        nextFrame.IconPainter=(g,b,c)=>AppIcons.DrawFrameStep(g,b,c,true);
        previousFrame.Click+=(_,_)=>{Pause();Seek(Position-TimeSpan.FromSeconds(1/PreviewFrameRate));};
        nextFrame.Click+=(_,_)=>{Pause();Seek(Position+TimeSpan.FromSeconds(1/PreviewFrameRate));};
        var volumeTools=new GlassFlow{AutoSize=true,WrapContents=false,Anchor=AnchorStyles.Right,Margin=Padding.Empty};
        _volume.Width=150;_volume.Height=30;_volume.Margin=new(0,5,4,0);_fullscreen.AutoSize=false;_fullscreen.MinimumSize=Size.Empty;_fullscreen.Size=new(34,36);_fullscreen.Margin=Padding.Empty;
        var mutePreview=new RoundedButton("Mute preview"){Name="MutePreview",Borderless=true,AutoSize=false,MinimumSize=Size.Empty,Size=new(28,36),Margin=Padding.Empty}.WithIcon("\uE767",true);
        mutePreview.MinimumSize = Size.Empty;
        mutePreview.Size = new Size(28, 36);
        mutePreview.IconPainter=(graphics,bounds,color)=>AppIcons.DrawVolume(graphics,bounds,color,_volume.Value/100d,fullScaleIsMaximum:true);
        var rememberedVolume=_volume.Value;
        void SyncMute(){mutePreview.Text=_volume.Value==0?"Unmute preview":"Mute preview";mutePreview.UpdateIcon(_volume.Value==0?"\uE74F":"\uE767");}
        mutePreview.Click+=(_,_)=>_volume.Value=_volume.Value==0?rememberedVolume:0;
        _volume.ValueChanged+=(_,_)=>{if(_volume.Value>0)rememberedVolume=_volume.Value;SyncMute();};SyncMute();
        volumeTools.Controls.AddRange([mutePreview,_volume,_fullscreen]);
        transport.Controls.Add(_time,0,0);transport.Controls.Add(previousFrame,1,0);transport.Controls.Add(_toggle,2,0);transport.Controls.Add(nextFrame,3,0);transport.Controls.Add(volumeTools,4,0);
        _fullscreen.Click += (_, _) => FullscreenRequested?.Invoke();
        _time.Margin = new Padding(12,0,0,0);
        layout.Controls.Add(_title, 0, 0);
        layout.Controls.Add(video, 0, 1);
        layout.Controls.Add(_seek, 0, 2);
        layout.Controls.Add(transport, 0, 3);
        Controls.Add(layout);
        WindowTheme.Apply(this);
        layout.BackColor = transport.BackColor = BackColor = WindowTheme.Surface;
        _time.BackColor = _title.BackColor = _volume.BackColor=volumeTools.BackColor=WindowTheme.Surface;
        foreach (Control control in transport.Controls)
            if (control is Label) control.BackColor = WindowTheme.Surface;
        _message.BackColor = WindowTheme.MediaBackground;
        _message.ForeColor = Color.WhiteSmoke;
        _toggle.Enabled = false;
        _toggle.IconPainter=(graphics,bounds,color)=>AppIcons.DrawPlayback(graphics,bounds,color,_playing);
        _toggle.Click += (_, _) => { if (_playing) Pause(); else Play(); };
        _seek.ValueChanged += (_, _) =>
        {
            if (_updatingSeek || !_ready) return;
            Seek(TimeSpan.FromMilliseconds(_duration.TotalMilliseconds * _seek.Value / _seek.Maximum));
            UpdateTime();
        };
        _volume.ValueChanged += (_, _) => UpdateVolume();
        _timer.Tick += (_, _) => UpdatePosition();
    }

    internal void WarmLayout()
    {
        EnsureWpfHost();
        if (_host?.Child is System.Windows.UIElement root && !root.IsMeasureValid)
        {
            root.Measure(new System.Windows.Size(640, 360));
            root.Arrange(new System.Windows.Rect(0, 0, 640, 360));
        }
    }

    internal void EnsureWpfHost()
    {
        if (_wpfReady || _disposed) return;
        _wpfReady = true;
        _host = new ElementHost { Name = "VideoSurface", Dock = DockStyle.Fill, BackColor = WindowTheme.Surface };
        _media = new MediaElement
        {
            LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual,
            Stretch = Stretch.Uniform, ScrubbingEnabled = true
        };
        _loadingPoster = new System.Windows.Controls.Image { Stretch = Stretch.Uniform, IsHitTestVisible = false, Visibility = System.Windows.Visibility.Collapsed };
        _crop = new CropOverlay { AspectRatio = _pendingCropAspect };
        _videoLayers = new System.Windows.Controls.Grid { ClipToBounds = true, Background = WpfMedia.Brushes.Black };
        _videoPlane = new System.Windows.Controls.Grid();
        _captionText = new System.Windows.Controls.TextBlock
        {
            Foreground = WpfMedia.Brushes.White, FontFamily = new WpfMedia.FontFamily("Segoe UI"), FontWeight = System.Windows.FontWeights.SemiBold,
            TextWrapping = System.Windows.TextWrapping.Wrap, TextAlignment = System.Windows.TextAlignment.Center
        };
        _captionBadge = new System.Windows.Controls.Border
        {
            Background = new WpfMedia.SolidColorBrush(WpfMedia.Color.FromArgb(205, 5, 5, 7)), CornerRadius = new System.Windows.CornerRadius(8),
            Padding = new System.Windows.Thickness(12, 8, 12, 8), VerticalAlignment = System.Windows.VerticalAlignment.Top, RenderTransform = _captionOffset,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center, IsHitTestVisible = false, Visibility = System.Windows.Visibility.Collapsed
        };
        _viewScale = new WpfMedia.ScaleTransform(1, 1);
        _viewOffset = new WpfMedia.TranslateTransform();
        _viewClip = new WpfMedia.RectangleGeometry();
        if (_editorHoverTransport) _viewClip.RadiusX = _viewClip.RadiusY = 9;

        _videoContainer.Controls.Add(_host);
        _message.BringToFront();

        var view = new WpfMedia.TransformGroup(); view.Children.Add(_viewScale); view.Children.Add(_viewOffset);
        _videoPlane.RenderTransform = view; _videoPlane.Clip = _viewClip;
        _videoPlane.Children.Add(_media);
        _videoLayers.Children.Add(_videoPlane); _videoLayers.Children.Add(_loadingPoster); _videoLayers.Children.Add(_crop);
        _captionBadge.SizeChanged += (_, _) => PlaceCaption();
        _captionBadge.Child = _captionText; _videoLayers.Children.Add(_captionBadge);
        var videoBackdrop = new System.Windows.Controls.Grid { Background = new WpfMedia.SolidColorBrush(WpfMedia.Color.FromRgb(WindowTheme.Surface.R, WindowTheme.Surface.G, WindowTheme.Surface.B)) };
        videoBackdrop.Children.Add(_videoLayers); _host.Child = videoBackdrop;
        _host.BackColorChanged += (_, _) => videoBackdrop.Background = new WpfMedia.SolidColorBrush(WpfMedia.Color.FromRgb(_host.BackColor.R, _host.BackColor.G, _host.BackColor.B));
        InitializeVideoEffects();
        _videoLayers.SizeChanged += (_, _) =>
        {
            ApplyFraming(false);
            _videoLayers.Clip = new WpfMedia.RectangleGeometry(new WpfRect(0, 0, _videoLayers.ActualWidth, _videoLayers.ActualHeight), 12, 12);
            PlaceCaption();
        };
        _videoLayers.PreviewMouseWheel += (_, args) =>
        {
            if ((System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Control) == 0 || !_ready || !FramingEnabled) return;
            if (args.Delta > 0 && Magnification >= MaximumMagnification) { args.Handled = true; return; }
            if (args.Delta != 0) SetMagnificationAt(Math.Clamp(Magnification * Math.Pow(1.25, args.Delta / 120.0), 1, MaximumMagnification), args.GetPosition(_videoLayers));
            args.Handled = true;
        };
        _videoLayers.PreviewKeyDown += (_, args) =>
        {
            var modifiers = System.Windows.Input.Keyboard.Modifiers;
            var key = (Keys)System.Windows.Input.KeyInterop.VirtualKeyFromKey(args.Key);
            if (modifiers.HasFlag(System.Windows.Input.ModifierKeys.Control)) key |= Keys.Control;
            if (modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift)) key |= Keys.Shift;
            if (modifiers.HasFlag(System.Windows.Input.ModifierKeys.Alt)) key |= Keys.Alt;
            if (FindForm() is RecorderWindow owner && owner.TryEditorShortcut(key)) { args.Handled = true; return; }
            if (args.Key == System.Windows.Input.Key.Escape && CropMode) { CancelCropDraw(); args.Handled = true; }
            else if (args.Key == System.Windows.Input.Key.F11) { FullscreenRequested?.Invoke(); args.Handled = true; }
            else if (args.Key == System.Windows.Input.Key.Escape && FindForm() is VideoFullscreen) { FullscreenRequested?.Invoke(); args.Handled = true; }
            else if (args.Key is System.Windows.Input.Key.D0 or System.Windows.Input.Key.NumPad0 &&
                (System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Control) != 0)
            { SetMagnification(1); args.Handled = true; }
        };
        _crop.Changed += crop => { ApplyFraming(_animateFraming); CropChanged?.Invoke(crop); };
        _crop.SelectionFinished += () => { CropMode = false; CropChanged?.Invoke(Crop); };
        _media.Volume = Math.Clamp(_volume.Value / 100.0 * _editVolume, 0, 1);
        _media.MediaOpened += (_, _) =>
        {
            // MediaElement can round NaturalDuration down to whole seconds.
            // OpenDecoderAsync supplies the same precise duration as the timeline.
            _trimStart = TimeSpan.Zero; _trimEnd = _duration;
            _validTrim = _duration > TimeSpan.Zero;
            _media.Position = _initialPosition;
            _motionPosition = _initialPosition;
            _ready = true;
            _crop.VideoWidth = _media.NaturalVideoWidth; _crop.VideoHeight = _media.NaturalVideoHeight;
            ApplyFraming(false);
            _message.Visible = false;
            _toggle.Enabled = true;
            _seek.Enabled = _duration > TimeSpan.Zero;
            UpdatePosition();
            _opened?.TrySetResult();
            MediaLoaded?.Invoke();
            if (_initialPosition > TimeSpan.Zero) Seek(_initialPosition);
            if (_playOnOpen) Play(); else Pause();
            UpdateMinimalOverlay();
            if (!_deferPresentation) RevealDecodedPreview();
        };
        _media.MediaEnded += (_, _) => { if (_playing) PauseAt(_trimEnd); };
        _media.MediaFailed += (_, args) => Fail(args.ErrorException);
    }

    private bool _editorHoverTransport;
    private System.Windows.FrameworkElement? _dynamicIsland;
    private System.Windows.Media.TranslateTransform? _islandShift;
    private System.Windows.Controls.TextBlock? _islandPlayGlyph, _islandTimeText, _islandMuteGlyph, _islandSpeedText;
    private System.Windows.Controls.Slider? _islandVolume, _islandScrub;
    private bool _islandShown, _syncingIslandVolume, _syncingIslandScrub;
    private int _islandSpeedIndex = 2; // 1x
    private static readonly double[] IslandSpeeds = [0.25, 0.5, 1.0, 1.5, 2.0];
    private static readonly string[] IslandSpeedLabels = ["0.25×", "0.5×", "1×", "1.5×", "2×"];
    private readonly System.Windows.Forms.Timer _transportHideTimer = new() { Interval = 900 };

    private void SetEditorTransportVisible(bool visible)
    {
        if (!_editorHoverTransport || IsDisposed || _dynamicIsland is null || _islandShift is null) return;
        if (visible) _transportHideTimer.Stop();
        if (_islandShown == visible) return;
        _islandShown = visible;
        _dynamicIsland.IsHitTestVisible = visible;
        var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
        var dur = new System.Windows.Duration(TimeSpan.FromMilliseconds(visible ? 200 : 220));
        _dynamicIsland.BeginAnimation(System.Windows.UIElement.OpacityProperty,
            new System.Windows.Media.Animation.DoubleAnimation(visible ? 1.0 : 0.0, dur) { EasingFunction = ease });
        _islandShift.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty,
            new System.Windows.Media.Animation.DoubleAnimation(visible ? 0.0 : 12.0, dur) { EasingFunction = ease });
    }

    private void ScheduleEditorTransportHide()
    {
        if (!_editorHoverTransport || IsDisposed) return;
        _transportHideTimer.Stop();
        _transportHideTimer.Start();
    }

    private System.Windows.Media.ScaleTransform? _islandPlayScale;
    private System.Windows.Media.TranslateTransform? _islandSpeedShift;
    private bool? _lastIslandPlaying;
    private bool _islandScrubbing;
    private long _lastIslandSeekTick;

    private static string VolumeGlyphFor(int volume) => volume switch
    {
        <= 0 => "\uE74F",
        <= 33 => "\uE993",
        <= 66 => "\uE994",
        _ => "\uE995"
    };

    private void SyncIslandPlayState()
    {
        if (_islandPlayGlyph is null || _islandScrubbing) return;
        if (_lastIslandPlaying == _playing) return;
        _lastIslandPlaying = _playing;
        _islandPlayGlyph.Text = _playing ? "\uE769" : "\uE768";
        var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
        var dur = new System.Windows.Duration(TimeSpan.FromMilliseconds(180));
        _islandPlayGlyph.BeginAnimation(System.Windows.UIElement.OpacityProperty,
            new System.Windows.Media.Animation.DoubleAnimation(0.25, 1.0, dur) { EasingFunction = ease });
        if (_islandPlayScale is not null)
        {
            _islandPlayScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty,
                new System.Windows.Media.Animation.DoubleAnimation(0.65, 1.0, dur) { EasingFunction = ease });
            _islandPlayScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty,
                new System.Windows.Media.Animation.DoubleAnimation(0.65, 1.0, dur) { EasingFunction = ease });
        }
    }

    private static System.Windows.Controls.ControlTemplate CreateRoundedSliderTemplate(Color accent, double trackHeight, double thumbSize)
    {
        var fillHex = $"#{accent.R:X2}{accent.G:X2}{accent.B:X2}";
        var r = trackHeight / 2.0;
        var tr = thumbSize / 2.0;
        var h = Math.Max(18, thumbSize + 4);
        var xaml = $@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Slider'>
            <Grid Height='{h}' VerticalAlignment='Center'>
                <Track Name='PART_Track'>
                    <Track.DecreaseRepeatButton>
                        <RepeatButton Command='Slider.DecreaseLarge' Focusable='False'>
                            <RepeatButton.Template>
                                <ControlTemplate TargetType='RepeatButton'>
                                    <Border Height='{trackHeight}' CornerRadius='{r}' Background='{fillHex}' VerticalAlignment='Center'/>
                                </ControlTemplate>
                            </RepeatButton.Template>
                        </RepeatButton>
                    </Track.DecreaseRepeatButton>
                    <Track.IncreaseRepeatButton>
                        <RepeatButton Command='Slider.IncreaseLarge' Focusable='False'>
                            <RepeatButton.Template>
                                <ControlTemplate TargetType='RepeatButton'>
                                    <Border Height='{trackHeight}' CornerRadius='{r}' Background='#30FFFFFF' VerticalAlignment='Center'/>
                                </ControlTemplate>
                            </RepeatButton.Template>
                        </RepeatButton>
                    </Track.IncreaseRepeatButton>
                    <Track.Thumb>
                        <Thumb Focusable='False'>
                            <Thumb.Template>
                                <ControlTemplate TargetType='Thumb'>
                                    <Border x:Name='ThumbDot' Width='{thumbSize}' Height='{thumbSize}' CornerRadius='{tr}' Background='#FFFFFFFF' BorderBrush='#99FFFFFF' BorderThickness='1' RenderTransformOrigin='0.5,0.5'>
                                        <Border.RenderTransform>
                                            <ScaleTransform x:Name='ThumbScale' ScaleX='1' ScaleY='1'/>
                                        </Border.RenderTransform>
                                    </Border>
                                    <ControlTemplate.Triggers>
                                        <Trigger Property='IsMouseOver' Value='True'>
                                            <Trigger.EnterActions>
                                                <BeginStoryboard>
                                                    <Storyboard>
                                                        <DoubleAnimation Storyboard.TargetName='ThumbScale' Storyboard.TargetProperty='ScaleX' To='1.32' Duration='0:0:0.14'/>
                                                        <DoubleAnimation Storyboard.TargetName='ThumbScale' Storyboard.TargetProperty='ScaleY' To='1.32' Duration='0:0:0.14'/>
                                                    </Storyboard>
                                                </BeginStoryboard>
                                            </Trigger.EnterActions>
                                            <Trigger.ExitActions>
                                                <BeginStoryboard>
                                                    <Storyboard>
                                                        <DoubleAnimation Storyboard.TargetName='ThumbScale' Storyboard.TargetProperty='ScaleX' To='1.0' Duration='0:0:0.16'/>
                                                        <DoubleAnimation Storyboard.TargetName='ThumbScale' Storyboard.TargetProperty='ScaleY' To='1.0' Duration='0:0:0.16'/>
                                                    </Storyboard>
                                                </BeginStoryboard>
                                            </Trigger.ExitActions>
                                        </Trigger>
                                        <Trigger Property='IsDragging' Value='True'>
                                            <Trigger.EnterActions>
                                                <BeginStoryboard>
                                                    <Storyboard>
                                                        <DoubleAnimation Storyboard.TargetName='ThumbScale' Storyboard.TargetProperty='ScaleX' To='1.36' Duration='0:0:0.10'/>
                                                        <DoubleAnimation Storyboard.TargetName='ThumbScale' Storyboard.TargetProperty='ScaleY' To='1.36' Duration='0:0:0.10'/>
                                                    </Storyboard>
                                                </BeginStoryboard>
                                            </Trigger.EnterActions>
                                            <Trigger.ExitActions>
                                                <BeginStoryboard>
                                                    <Storyboard>
                                                        <DoubleAnimation Storyboard.TargetName='ThumbScale' Storyboard.TargetProperty='ScaleX' To='1.0' Duration='0:0:0.14'/>
                                                        <DoubleAnimation Storyboard.TargetName='ThumbScale' Storyboard.TargetProperty='ScaleY' To='1.0' Duration='0:0:0.14'/>
                                                    </Storyboard>
                                                </BeginStoryboard>
                                            </Trigger.ExitActions>
                                        </Trigger>
                                    </ControlTemplate.Triggers>
                                </ControlTemplate>
                            </Thumb.Template>
                        </Thumb>
                    </Track.Thumb>
                </Track>
            </Grid>
        </ControlTemplate>";
        return (System.Windows.Controls.ControlTemplate)System.Windows.Markup.XamlReader.Parse(xaml);
    }

    private void BuildEditorDynamicIsland()
    {
        if (_dynamicIsland is not null) return;
        var accent = WindowTheme.Accent;
        var accentBrush = new WpfMedia.SolidColorBrush(WpfMedia.Color.FromRgb(accent.R, accent.G, accent.B));
        var fg = new WpfMedia.SolidColorBrush(WpfMedia.Color.FromRgb(245, 247, 251));
        var muted = new WpfMedia.SolidColorBrush(WpfMedia.Color.FromArgb(215, 215, 224, 238));
        var iconFont = new WpfMedia.FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        var uiFont = new WpfMedia.FontFamily("Inter, Segoe UI");

        System.Windows.Controls.Button MakeIconBtn(string glyph, string tip, int w, int h, int radius, int fontSize, bool primary, Action onClick, out System.Windows.Controls.TextBlock tb)
        {
            tb = new System.Windows.Controls.TextBlock
            {
                Text = glyph, FontFamily = iconFont, FontSize = fontSize,
                Foreground = fg, HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = System.Windows.VerticalAlignment.Center
            };
            var bg = primary ? accentBrush : new WpfMedia.SolidColorBrush(WpfMedia.Color.FromArgb(0, 255, 255, 255));
            var hoverBg = primary
                ? new WpfMedia.SolidColorBrush(WpfMedia.Color.FromRgb((byte)Math.Min(255, accent.R + 18), (byte)Math.Min(255, accent.G + 18), (byte)Math.Min(255, accent.B + 18)))
                : new WpfMedia.SolidColorBrush(WpfMedia.Color.FromArgb(40, 255, 255, 255));
            var scale = new System.Windows.Media.ScaleTransform(1, 1);
            var border = new System.Windows.Controls.Border
            {
                Width = w, Height = h,
                CornerRadius = new System.Windows.CornerRadius(radius),
                Background = bg, Child = tb,
                RenderTransformOrigin = new System.Windows.Point(0.5, 0.5),
                RenderTransform = scale
            };
            var btn = new System.Windows.Controls.Button
            {
                Content = border, ToolTip = tip, Cursor = System.Windows.Input.Cursors.Hand,
                Background = WpfMedia.Brushes.Transparent, BorderThickness = new System.Windows.Thickness(0),
                Padding = new System.Windows.Thickness(0), Margin = new System.Windows.Thickness(2, 0, 2, 0),
                Focusable = false
            };
            btn.Template = new System.Windows.Controls.ControlTemplate(typeof(System.Windows.Controls.Button))
            {
                VisualTree = new System.Windows.FrameworkElementFactory(typeof(System.Windows.Controls.ContentPresenter))
            };
            btn.MouseEnter += (_, _) =>
            {
                border.Background = hoverBg;
                var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
                var d = new System.Windows.Duration(TimeSpan.FromMilliseconds(140));
                scale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, new System.Windows.Media.Animation.DoubleAnimation(1.10, d) { EasingFunction = ease });
                scale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, new System.Windows.Media.Animation.DoubleAnimation(1.10, d) { EasingFunction = ease });
            };
            btn.MouseLeave += (_, _) =>
            {
                border.Background = bg;
                var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
                var d = new System.Windows.Duration(TimeSpan.FromMilliseconds(160));
                scale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, new System.Windows.Media.Animation.DoubleAnimation(1.0, d) { EasingFunction = ease });
                scale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, new System.Windows.Media.Animation.DoubleAnimation(1.0, d) { EasingFunction = ease });
            };
            btn.Click += (_, _) => onClick();
            return btn;
        }

        System.Windows.Controls.Border MakeSubCard(System.Windows.UIElement child, System.Windows.HorizontalAlignment align) => new()
        {
            HorizontalAlignment = align,
            VerticalAlignment = System.Windows.VerticalAlignment.Center,
            CornerRadius = new System.Windows.CornerRadius(12),
            Padding = new System.Windows.Thickness(8, 4, 8, 4),
            Background = new WpfMedia.SolidColorBrush(WpfMedia.Color.FromArgb(26, 255, 255, 255)),
            BorderBrush = new WpfMedia.SolidColorBrush(WpfMedia.Color.FromArgb(42, 255, 255, 255)),
            BorderThickness = new System.Windows.Thickness(1),
            Child = child
        };

        // Top tier: Fixed-height 20px slot with custom Apple rounded pill scrub bar (dock height never shifts!)
        _islandScrub = new System.Windows.Controls.Slider
        {
            Minimum = 0, Maximum = 1000, Value = 0, Height = 20,
            Template = CreateRoundedSliderTemplate(accent, 6, 14),
            IsMoveToPointEnabled = true, Cursor = System.Windows.Input.Cursors.Hand,
            Focusable = false, Margin = new System.Windows.Thickness(2, 0, 2, 10)
        };
        void CommitIslandScrub(double sliderVal, bool force)
        {
            if (_syncingIslandScrub || !_ready || _duration.TotalMilliseconds <= 0) return;
            var target = TimeSpan.FromMilliseconds(_duration.TotalMilliseconds * Math.Clamp(sliderVal / 1000.0, 0, 1));
            var now = Stopwatch.GetTimestamp();
            if (!force && Stopwatch.GetElapsedTime(_lastIslandSeekTick, now).TotalMilliseconds < 16)
            {
                PositionChanged?.Invoke(target);
                return;
            }
            _lastIslandSeekTick = now;
            Seek(target);
            UpdateTime();
        }
        _islandScrub.PreviewMouseLeftButtonDown += (_, _) => _islandScrubbing = true;
        _islandScrub.PreviewMouseLeftButtonUp += (_, _) => { _islandScrubbing = false; CommitIslandScrub(_islandScrub.Value, force: true); };
        _islandScrub.LostMouseCapture += (_, _) => { if (_islandScrubbing) { _islandScrubbing = false; CommitIslandScrub(_islandScrub.Value, force: true); } };
        _islandScrub.ValueChanged += (_, args) => CommitIslandScrub(args.NewValue, force: !_islandScrubbing);

        // Left sub-card: Timecode + Playback Speed
        _islandTimeText = new System.Windows.Controls.TextBlock
        {
            Text = string.IsNullOrWhiteSpace(_time.Text) ? "00:00 / 00:00" : _time.Text,
            FontFamily = uiFont, FontSize = 12.5, FontWeight = System.Windows.FontWeights.SemiBold,
            Foreground = muted, VerticalAlignment = System.Windows.VerticalAlignment.Center,
            Margin = new System.Windows.Thickness(4, 0, 8, 0)
        };
        _islandSpeedShift = new System.Windows.Media.TranslateTransform(0, 0);
        _islandSpeedText = new System.Windows.Controls.TextBlock
        {
            Text = IslandSpeedLabels[_islandSpeedIndex],
            FontFamily = uiFont, FontSize = 12.5, FontWeight = System.Windows.FontWeights.Bold,
            Foreground = fg, HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = System.Windows.VerticalAlignment.Center,
            RenderTransform = _islandSpeedShift
        };
        var speedBg = new WpfMedia.SolidColorBrush(WpfMedia.Color.FromArgb(24, 255, 255, 255));
        var speedHover = new WpfMedia.SolidColorBrush(WpfMedia.Color.FromArgb(60, accent.R, accent.G, accent.B));
        var speedBorder = new System.Windows.Controls.Border
        {
            MinWidth = 48, Height = 32, Padding = new System.Windows.Thickness(8, 0, 8, 0),
            CornerRadius = new System.Windows.CornerRadius(9),
            Background = speedBg, ClipToBounds = true,
            BorderBrush = new WpfMedia.SolidColorBrush(WpfMedia.Color.FromArgb(36, 255, 255, 255)),
            BorderThickness = new System.Windows.Thickness(1),
            Child = _islandSpeedText
        };
        var speedBtn = new System.Windows.Controls.Button
        {
            Content = speedBorder, ToolTip = "Playback speed (click to cycle)",
            Cursor = System.Windows.Input.Cursors.Hand, Background = WpfMedia.Brushes.Transparent,
            BorderThickness = new System.Windows.Thickness(0), Padding = new System.Windows.Thickness(0), Focusable = false
        };
        speedBtn.Template = new System.Windows.Controls.ControlTemplate(typeof(System.Windows.Controls.Button))
        {
            VisualTree = new System.Windows.FrameworkElementFactory(typeof(System.Windows.Controls.ContentPresenter))
        };
        speedBtn.MouseEnter += (_, _) => speedBorder.Background = speedHover;
        speedBtn.MouseLeave += (_, _) => speedBorder.Background = speedBg;
        speedBtn.Click += (_, _) =>
        {
            var position = Position;
            var resume = _playing;
            if (resume) Pause();
            _islandSpeedIndex = (_islandSpeedIndex + 1) % IslandSpeeds.Length;
            _motionPosition = position;
            if (_audio is not null) _audio.Speeds = EffectiveSpeeds();
            UpdateMotion();
            if (resume) Play();
            if (_islandSpeedText is not null && _islandSpeedShift is not null)
            {
                _islandSpeedText.Text = IslandSpeedLabels[_islandSpeedIndex];
                var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
                var dur = new System.Windows.Duration(TimeSpan.FromMilliseconds(180));
                _islandSpeedShift.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty,
                    new System.Windows.Media.Animation.DoubleAnimation(11.0, 0.0, dur) { EasingFunction = ease });
                _islandSpeedText.BeginAnimation(System.Windows.UIElement.OpacityProperty,
                    new System.Windows.Media.Animation.DoubleAnimation(0.0, 1.0, dur) { EasingFunction = ease });
            }
        };

        var leftRow = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        leftRow.Children.Add(_islandTimeText);
        leftRow.Children.Add(speedBtn);

        // Center sub-card: Dead-centered big transport (Prev | Hero Play | Next)
        var prevBtn = MakeIconBtn("\uE892", "Previous frame", 40, 40, 11, 17, false, () => { Pause(); Seek(Position - TimeSpan.FromSeconds(1 / PreviewFrameRate)); }, out _);
        var playBtn = MakeIconBtn("\uE768", "Play / Pause", 48, 42, 12, 19, true, () => { if (_playing) Pause(); else Play(); }, out _islandPlayGlyph);
        _islandPlayScale = new System.Windows.Media.ScaleTransform(1, 1);
        _islandPlayGlyph.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);
        _islandPlayGlyph.RenderTransform = _islandPlayScale;
        var nextBtn = MakeIconBtn("\uE893", "Next frame", 40, 40, 11, 17, false, () => { Pause(); Seek(Position + TimeSpan.FromSeconds(1 / PreviewFrameRate)); }, out _);
        var centerRow = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        centerRow.Children.Add(prevBtn);
        centerRow.Children.Add(playBtn);
        centerRow.Children.Add(nextBtn);

        // Right sub-card: Mute + compact 64px Volume + Fullscreen
        var rememberedVol = Math.Max(10, _volume.Value);
        var muteBtn = MakeIconBtn(VolumeGlyphFor(_volume.Value), "Mute / Unmute", 38, 38, 10, 16, false, () =>
        {
            _volume.Value = _volume.Value == 0 ? rememberedVol : 0;
        }, out _islandMuteGlyph);

        _islandVolume = new System.Windows.Controls.Slider
        {
            Minimum = 0, Maximum = 100, Value = _volume.Value, Width = 68, Height = 18,
            Template = CreateRoundedSliderTemplate(accent, 5, 12),
            VerticalAlignment = System.Windows.VerticalAlignment.Center,
            Margin = new System.Windows.Thickness(2, 0, 4, 0),
            IsMoveToPointEnabled = true, Cursor = System.Windows.Input.Cursors.Hand, Focusable = false
        };
        _islandVolume.ValueChanged += (_, args) =>
        {
            if (_syncingIslandVolume) return;
            var v = Math.Clamp((int)Math.Round(args.NewValue), 0, 100);
            if (_volume.Value != v) _volume.Value = v;
        };
        var fullBtn = MakeIconBtn("\uE740", "Fullscreen", 38, 38, 10, 16, false, () => FullscreenRequested?.Invoke(), out _);
        var rightRow = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        rightRow.Children.Add(muteBtn);
        rightRow.Children.Add(_islandVolume);
        rightRow.Children.Add(fullBtn);

        // 3-column Grid guarantees Play button is mathematically dead-center!
        var bottomGrid = new System.Windows.Controls.Grid();
        bottomGrid.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new System.Windows.GridLength(1, System.Windows.GridUnitType.Star) });
        bottomGrid.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = System.Windows.GridLength.Auto });
        bottomGrid.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new System.Windows.GridLength(1, System.Windows.GridUnitType.Star) });

        var leftCard = MakeSubCard(leftRow, System.Windows.HorizontalAlignment.Left);
        var centerCard = MakeSubCard(centerRow, System.Windows.HorizontalAlignment.Center);
        var rightCard = MakeSubCard(rightRow, System.Windows.HorizontalAlignment.Right);
        System.Windows.Controls.Grid.SetColumn(leftCard, 0);
        System.Windows.Controls.Grid.SetColumn(centerCard, 1);
        System.Windows.Controls.Grid.SetColumn(rightCard, 2);
        bottomGrid.Children.Add(leftCard);
        bottomGrid.Children.Add(centerCard);
        bottomGrid.Children.Add(rightCard);

        var stack = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Vertical };
        stack.Children.Add(_islandScrub);
        stack.Children.Add(bottomGrid);

        _islandShift = new System.Windows.Media.TranslateTransform(0, 14);
        // More see-through Liquid Glass gradient + luminous specular top rim
        var glassGrad = new WpfMedia.LinearGradientBrush(
            WpfMedia.Color.FromArgb(148, 28, 34, 48),
            WpfMedia.Color.FromArgb(168, 14, 18, 28), 90);
        var rimGrad = new WpfMedia.LinearGradientBrush(
            WpfMedia.Color.FromArgb(115, 255, 255, 255),
            WpfMedia.Color.FromArgb(34, 255, 255, 255), 90);

        var glassBorder = new System.Windows.Controls.Border
        {
            Padding = new System.Windows.Thickness(14, 12, 14, 12),
            CornerRadius = new System.Windows.CornerRadius(18),
            Background = glassGrad,
            BorderBrush = rimGrad,
            BorderThickness = new System.Windows.Thickness(1),
            Child = stack
        };
        var islandHost = new System.Windows.Controls.Grid
        {
            Width = 670,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = System.Windows.VerticalAlignment.Bottom,
            Margin = new System.Windows.Thickness(0, 0, 0, 20),
            Opacity = 0,
            IsHitTestVisible = false,
            RenderTransform = _islandShift
        };
        foreach (var (pad, radius, alpha) in new[] { (new System.Windows.Thickness(-8, -2, -8, -12), 24d, (byte)16), (new System.Windows.Thickness(-4, 0, -4, -7), 21d, (byte)28), (new System.Windows.Thickness(-1, 1, -1, -3), 19d, (byte)42) })
        {
            islandHost.Children.Add(new System.Windows.Controls.Border
            {
                Margin = pad,
                CornerRadius = new System.Windows.CornerRadius(radius),
                Background = new WpfMedia.SolidColorBrush(WpfMedia.Color.FromArgb(alpha, 0, 0, 0)),
                IsHitTestVisible = false
            });
        }
        islandHost.Children.Add(glassBorder);
        _dynamicIsland = islandHost;
        _dynamicIsland.MouseEnter += (_, _) => SetEditorTransportVisible(true);
        _dynamicIsland.MouseLeave += (_, _) => ScheduleEditorTransportHide();
        _videoLayers?.Children.Add(_dynamicIsland);

        _time.TextChanged += (_, _) =>
        {
            if (_islandTimeText is not null) _islandTimeText.Text = _time.Text;
        };
        _volume.ValueChanged += (_, _) =>
        {
            if (_volume.Value > 0) rememberedVol = _volume.Value;
            if (_islandMuteGlyph is not null) _islandMuteGlyph.Text = VolumeGlyphFor(_volume.Value);
            if (_islandVolume is not null && Math.Abs(_islandVolume.Value - _volume.Value) > 0.5)
            {
                _syncingIslandVolume = true;
                try { _islandVolume.Value = _volume.Value; } finally { _syncingIslandVolume = false; }
            }
        };
        _timer.Tick += (_, _) =>
        {
            if (_islandScrub is not null && _ready && _duration.TotalMilliseconds > 0 && !_islandScrubbing && !_islandScrub.IsMouseCaptureWithin)
            {
                _syncingIslandScrub = true;
                try { _islandScrub.Value = Math.Clamp(Position.TotalMilliseconds / _duration.TotalMilliseconds * 1000.0, 0, 1000); }
                finally { _syncingIslandScrub = false; }
            }
        };
    }

    internal void UseEditorLayout()
    {
        EnsureWpfHost();
        MinimumSize = new Size(0,100);
        if (_viewClip is not null) _viewClip.RadiusX = _viewClip.RadiusY = 9;
        _transport.ColumnStyles[1].Width=56;_transport.ColumnStyles[2].Width=64;_transport.ColumnStyles[3].Width=56;
        _volume.Width=150;
        _time.Margin=new Padding(4,0,0,0);
        _transport.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        _editorHoverTransport = true;
        _layout.RowStyles[3].SizeType=SizeType.Absolute;_layout.RowStyles[3].Height=0;
        _transport.Visible = false;
        BuildEditorDynamicIsland();
        _toggle.Borderless=false;_toggle.RaisedSurface=true;_toggle.Emphasized=false;_toggle.HoverLift=true;_toggle.WithIcon("\uE768",true);_toggle.MinimumSize=Size.Empty;_toggle.Size=new(54,46);_toggle.AccentOnHover=true;_toggle.Outlined=true;_toggle.StrongLabel=true;_toggle.Dock=DockStyle.None;_toggle.Anchor=AnchorStyles.None;_toggle.Margin=Padding.Empty;
        foreach(var button in _transport.Controls.OfType<RoundedButton>().Where(b=>b!=_toggle)) { button.Borderless=false;button.RaisedSurface=true;button.MinimumSize=Size.Empty;button.Size=new(48,46);button.AccentOnHover=true;button.Outlined=true;button.StrongLabel=true;button.HoverLift=true;button.Anchor=AnchorStyles.None;button.Margin=Padding.Empty; }
        _fullscreen.Borderless=false;_fullscreen.RaisedSurface=true;
        _title.Visible = _seek.Visible = false;
        _layout.RowStyles[0].Height = _layout.RowStyles[2].Height = 0;
        _layout.Padding = new Padding(4); _timer.Interval = 15;
        _transportHideTimer.Tick += (_, _) =>
        {
            _transportHideTimer.Stop();
            if (IsDisposed || !_editorHoverTransport) return;
            if (_dynamicIsland is { IsMouseOver: true }) return;
            SetEditorTransportVisible(false);
        };
        if (_videoLayers is not null)
        {
            _videoLayers.MouseEnter += (_, _) => SetEditorTransportVisible(true);
            _videoLayers.MouseMove += (_, _) => SetEditorTransportVisible(true);
            _videoLayers.MouseLeave += (_, _) => ScheduleEditorTransportHide();
        }
    }

    internal void ApplyThemePalette()
    {
        void Recolour(Control control)
        {
            control.BackColor = WindowTheme.Surface;
            control.ForeColor = WindowTheme.Text;
            foreach (Control child in control.Controls)
                if (child != _host) Recolour(child);
        }
        Recolour(this);
        if (_host is not null) _host.BackColor = WindowTheme.Surface;
        if (_videoLayers is not null)
            _videoLayers.Background = new WpfMedia.SolidColorBrush(WpfMedia.Color.FromRgb(WindowTheme.Surface.R,WindowTheme.Surface.G,WindowTheme.Surface.B));
        Invalidate(true);
    }

    // Scale the drawn video into part of this control. The graphics card does it, so
    // the pane beside the video can move at the display's full rate.
    // The picture as it is drawn now, for a stage that shows it somewhere else.
    internal System.Windows.FrameworkElement? PictureLayers => _videoLayers;
    internal (WpfMedia.Visual Visual, System.Windows.Rect Area)? LivePicture
    {
        get
        {
            if (_videoLayers is not { ActualWidth: > 1, ActualHeight: > 1 } layers) return null;
            layers.UpdateLayout(); var area = PictureArea;
            return (layers, area is { IsEmpty: false, Width: > 1, Height: > 1 } ? area : new(0, 0, layers.ActualWidth, layers.ActualHeight));
        }
    }
    private Size _lastRegionSize;
    internal void RefreshRegion()
    {
        if (IsDisposed || Width < 1 || Height < 1 || _lastRegionSize == ClientSize) return;
        _lastRegionSize = ClientSize;
        using var outline = WindowTheme.Round(ClientRectangle, WindowTheme.PanelRadius);
        var previous = Region;
        Region = new Region(outline);
        previous?.Dispose();
    }
    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (Width < 1 || Height < 1) return;
        if (FindForm() is RecorderWindow { IsDragResizing: true }) return;
        RefreshRegion();
    }

    private bool _compactMinimal;
    private System.Windows.Controls.Border? _playOrb;

    private void UpdateMinimalOverlay()
    {
        if (!_compactMinimal) return;
        if (_playOrb is not null)
            _playOrb.Visibility = _ready && !_playing ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
        var showBar = _ready && (_playing || _transport.Visible);
        _transport.Visible = showBar;
        _layout.RowStyles[3].Height = showBar ? 34 : 0;
    }

    internal void ConfigureCompactControls()
    {
        EnsureWpfHost();
        _compactMinimal = true;
        MinimumSize = new Size(200, 120);
        _title.Visible = false;
        _layout.Padding = new Padding(2);
        _layout.RowStyles[0].Height = 0;
        _layout.RowStyles[2].Height = 0;
        _layout.RowStyles[3].SizeType = SizeType.Absolute;
        _layout.RowStyles[3].Height = 0;

        // Ultra-minimalistic 34px single-row Apple playback bar (revealed when playing).
        var mutePreview = _transport.Controls.Find("MutePreview", true).FirstOrDefault();
        _layout.Controls.Remove(_seek);
        _transport.SuspendLayout();
        _transport.Controls.Clear();
        _transport.RowCount = 1;
        _transport.ColumnCount = 5;
        _transport.RowStyles.Clear();
        _transport.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _transport.ColumnStyles.Clear();
        _transport.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 32));
        _transport.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _transport.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _transport.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 28));
        _transport.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 28));
        _transport.Height = 34;

        _toggle.Borderless = true; _toggle.RaisedSurface = false; _toggle.Emphasized = false;
        _toggle.MinimumSize = Size.Empty; _toggle.Size = new(28, 28); _toggle.Margin = new(2, 3, 2, 3); _toggle.Anchor = AnchorStyles.None;
        _seek.Dock = DockStyle.Fill; _seek.Margin = new(4, 2, 6, 2); _seek.Visible = true;
        _time.Font = new Font(UiFonts.Family, 8.5f); _time.Margin = new(2, 0, 6, 0); _time.Anchor = AnchorStyles.None;
        _fullscreen.Borderless = true; _fullscreen.RaisedSurface = false; _fullscreen.MinimumSize = Size.Empty;
        _fullscreen.Size = new(26, 28); _fullscreen.Margin = new(0, 3, 2, 3); _fullscreen.Anchor = AnchorStyles.None;

        _transport.Controls.Add(_toggle, 0, 0);
        _transport.Controls.Add(_seek, 1, 0);
        _transport.Controls.Add(_time, 2, 0);
        if (mutePreview is not null)
        {
            mutePreview.Parent?.Controls.Remove(mutePreview);
            mutePreview.MinimumSize = Size.Empty; mutePreview.Size = new(26, 28); mutePreview.Margin = new(0, 3, 0, 3); mutePreview.Anchor = AnchorStyles.None;
            _transport.Controls.Add(mutePreview, 3, 0);
        }
        _transport.Controls.Add(_fullscreen, 4, 0);
        _transport.Visible = false;
        _transport.ResumeLayout(true);

        // Concept C centered Apple frosted-glass Play Orb over the full-bleed video stage.
        var playGlyph = new System.Windows.Controls.TextBlock
        {
            Text = "\u25B6",
            FontSize = 18,
            Foreground = WpfMedia.Brushes.White,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = System.Windows.VerticalAlignment.Center,
            Margin = new System.Windows.Thickness(3, 0, 0, 0)
        };
        _playOrb = new System.Windows.Controls.Border
        {
            Width = 48, Height = 48,
            CornerRadius = new System.Windows.CornerRadius(24),
            Background = new WpfMedia.SolidColorBrush(WpfMedia.Color.FromArgb(165, 16, 18, 26)),
            BorderBrush = new WpfMedia.SolidColorBrush(WpfMedia.Color.FromArgb(80, 255, 255, 255)),
            BorderThickness = new System.Windows.Thickness(1),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = System.Windows.VerticalAlignment.Center,
            Cursor = System.Windows.Input.Cursors.Hand,
            Visibility = System.Windows.Visibility.Collapsed,
            Child = playGlyph
        };
        _videoLayers!.Children.Add(_playOrb);
        _videoLayers.Cursor = System.Windows.Input.Cursors.Hand;
        _videoLayers.PreviewMouseLeftButtonDown += (_, args) =>
        {
            if (!_compactMinimal || !_ready) return;
            if (_playing) Pause(); else Play();
            args.Handled = true;
        };
    }

    private void ApplyFraming(bool animate)
    {
        if (_videoLayers is null || _crop is null || _viewScale is null || _viewOffset is null || _viewClip is null) return;
        var video = VideoFraming.Fit(_videoLayers.ActualWidth, _videoLayers.ActualHeight, _crop.VideoWidth, _crop.VideoHeight);
        var framed = _ready && !CropMode && VideoFraming.Valid(Crop);
        var effective = CropMode || _lensOpen ? Crop : new VideoEdit(TimeSpan.Zero,_duration,Crop,Zooms:_zoomKeys,ZoomRanges:_zoomRanges).CropAt(Position.TotalSeconds);
        _crop.Panning = _zoomKeys.Count == 0 && _zoomRanges.Count==0 && !PickFocus && framed && Crop != new VideoCrop() && FramingEnabled;
        var source = !_ready || video.IsEmpty ? WpfRect.Empty : framed ? VideoFraming.SourceBounds(video, effective) : video;
        var matrix = source.IsEmpty ? WpfMedia.Matrix.Identity : VideoFraming.Transform(source, _videoLayers.ActualWidth, _videoLayers.ActualHeight);
        animate &= UiMotion.Enabled && !source.IsEmpty;
        var duration = new System.Windows.Duration(TimeSpan.FromMilliseconds(180));
        void Change(WpfAnimation.Animatable target, System.Windows.DependencyProperty property, double value)
        {
            var current = (double)target.GetValue(property);
            target.BeginAnimation(property, null); target.SetValue(property, value);
            if (animate) target.BeginAnimation(property, new WpfAnimation.DoubleAnimation(current, value, duration)
                { EasingFunction = new WpfAnimation.CubicEase { EasingMode = WpfAnimation.EasingMode.EaseOut }, FillBehavior = WpfAnimation.FillBehavior.Stop });
        }
        Change(_viewScale, WpfMedia.ScaleTransform.ScaleXProperty, matrix.M11);
        Change(_viewScale, WpfMedia.ScaleTransform.ScaleYProperty, matrix.M22);
        Change(_viewOffset, WpfMedia.TranslateTransform.XProperty, matrix.OffsetX);
        Change(_viewOffset, WpfMedia.TranslateTransform.YProperty, matrix.OffsetY);
        var oldClip = _viewClip.Rect;
        _viewClip.BeginAnimation(WpfMedia.RectangleGeometry.RectProperty, null); _viewClip.Rect = source;
        if (animate && !oldClip.IsEmpty) _viewClip.BeginAnimation(WpfMedia.RectangleGeometry.RectProperty,
            new WpfAnimation.RectAnimation(oldClip, source, duration)
            { EasingFunction = new WpfAnimation.CubicEase { EasingMode = WpfAnimation.EasingMode.EaseOut }, FillBehavior = WpfAnimation.FillBehavior.Stop });
        PlaceCaption(); UpdateOverlays(); _onVideo?.Refresh();
    }

    private void RevealDecodedPreview()
    {
        if(_loadingPoster?.Source is not{} poster||!UiMotion.Enabled){ClearLoadingPoster();return;}
        var fade=new WpfAnimation.DoubleAnimation(1,0,TimeSpan.FromMilliseconds(MotionTokens.DisclosureMs))
        {
            BeginTime=TimeSpan.FromMilliseconds(80),
            EasingFunction=new WpfAnimation.CubicEase{EasingMode=WpfAnimation.EasingMode.EaseInOut}
        };
        fade.Completed+=(_,_)=>{if(ReferenceEquals(_loadingPoster?.Source,poster))ClearLoadingPoster();};
        _loadingPoster.BeginAnimation(System.Windows.UIElement.OpacityProperty,fade);
    }
    private void ClearLoadingPoster()
    {
        if (_loadingPoster is null) return;
        _loadingPoster.Visibility=System.Windows.Visibility.Collapsed;
        _loadingPoster.BeginAnimation(System.Windows.UIElement.OpacityProperty,null);
        _loadingPoster.Opacity=1;_loadingPoster.Source=null;
    }
    private void SetLoadingPoster(Bitmap image)
    {
        EnsureWpfHost();
        if (_loadingPoster is null) return;
        var stride=checked(image.Width*4);var bytes=new byte[checked(stride*image.Height)];
        var data=image.LockBits(new Rectangle(Point.Empty,image.Size),System.Drawing.Imaging.ImageLockMode.ReadOnly,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try { for(var y=0;y<image.Height;y++)System.Runtime.InteropServices.Marshal.Copy(data.Scan0+y*data.Stride,bytes,y*stride,stride); }
        finally { image.UnlockBits(data); }
        var source=System.Windows.Media.Imaging.BitmapSource.Create(image.Width,image.Height,96,96,WpfMedia.PixelFormats.Bgra32,null,bytes,stride); source.Freeze();
        _loadingPoster.Source=source;_loadingPoster.Visibility=System.Windows.Visibility.Visible;_message.Visible=false;
    }

    private TimeSpan _initialPosition;
    private bool _deferPresentation;
    internal void CompleteOpenPresentation()
    {
        if(!_deferPresentation)return;
        _deferPresentation=false;RevealDecodedPreview();
    }
    internal Task OpenAsync(string path, bool autoPlay = true, Bitmap? poster = null, Task? presentation = null, CancellationToken cancellation = default, TimeSpan initialPosition = default, bool deferPresentation = false)
    {
        EnsureWpfHost();
        if (string.Equals(LoadedPath, path, StringComparison.OrdinalIgnoreCase) && _opened is not null)
        {
            _playOnOpen = autoPlay;
            if (_ready && autoPlay) Play();
            return _opened.Task;
        }
        Release();
        _initialPosition = initialPosition;
        _deferPresentation = deferPresentation;
        _playOnOpen = autoPlay;
        _opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var task = _opened.Task;
        LoadedPath = path;
        _title.Text = Path.GetFileName(path);
        _message.Text = "Loading preview…";
        if (poster is not null) SetLoadingPoster(poster);
        _ = OpenDecoderAsync(path,autoPlay,_opened,presentation??Task.CompletedTask,cancellation);
        return task;
    }
    private async Task OpenDecoderAsync(string path,bool autoPlay,TaskCompletionSource opened,Task presentation,CancellationToken cancellation)
    {
        try
        {
            // First-use codec initialization can block the UI thread. Keep it
            // outside the expansion; its cached poster remains visible meanwhile.
            var metadataTask = Task.Run(() => InstantReplay.Poc.Diagnostics.ClipMediaAnalysis.ReadMetadata(path, cancellation), cancellation);
            await presentation;
            var metadata = await metadataTask;
            if (cancellation.IsCancellationRequested) { if(ReferenceEquals(_opened,opened))opened.TrySetCanceled(cancellation); return; }
            if (_disposed || !ReferenceEquals(_opened,opened) || LoadedPath != path) return;
            _duration = metadata.Duration;
            PreviewFrameRate = metadata.FrameRate;
            if (_media is null) return;
            _media.Source = new Uri(path, UriKind.Absolute);
            _media.Position = _initialPosition;
            _playing = false;
            _toggle.Text = autoPlay ? "Pause" : "Play";
            _toggle.UpdateIcon(autoPlay ? "\uE769" : "\uE768");
            _media.Pause();
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        { if (ReferenceEquals(_opened, opened)) opened.TrySetCanceled(cancellation); }
        catch (Exception error) { if (ReferenceEquals(_opened,opened)) Fail(error); }
    }

    internal void Play()
    {
        if (!_ready || !_validTrim || _media is null) return;
        // Play sets the authoritative start below. Discard any queued paused seek.
        CancelDecoderSeek();
        var position = Position;
        if (position < _trimStart || position >= _trimEnd - TimeSpan.FromMilliseconds(1)) position = _trimStart;
        _motionPosition = position; _media.Position = position;
        try
        {
            var effective = EffectiveSpeeds();
            if (_audio is not null) _audio.Speeds = effective;
            UpdateMotion(); PrepareAudio();
            _playTiming = new(position, _trimEnd, Crop, Speeds: effective);
            _audioClockOrigin = _audioOutput?.GetPosition() ?? 0;
            _media.Play(); _audioOutput?.Play(); _playStarted = _lastClockCorrection = Stopwatch.GetTimestamp();
        }
        catch (Exception error) { Fail(error); return; }
        _playing = true; PlayingChanged?.Invoke();
        _toggle.Text = "Pause";
        _toggle.UpdateIcon("\uE769");
        SyncIslandPlayState();
        UpdateMinimalOverlay();
        UpdatePosition();
        if (_playing) _timer.Start();
    }

    internal void Pause() => PauseAt(Position);

    private void PauseAt(TimeSpan position)
    {
        _media?.Pause();
        StopAudio();
        var stopped = _playing; _playing = false; _motionPosition = position; if (stopped) PlayingChanged?.Invoke();
        if (_media is not null && HasCustomSpeed) _media.Position = position;
        _toggle.Text = "Play";
        _toggle.UpdateIcon("\uE768");
        SyncIslandPlayState();
        _timer.Stop();
        UpdateMinimalOverlay();
        UpdatePosition();
    }

    internal void Seek(TimeSpan position)
    {
        if (!_ready) return;
        var resume = _playing;
        if (resume) Pause();
        _motionPosition = TimeSpan.FromTicks(Math.Clamp(position.Ticks,_validTrim?_trimStart.Ticks:0,_validTrim?_trimEnd.Ticks:_duration.Ticks));
        QueueDecoderSeek(_motionPosition);
        if (resume) Play();
        UpdatePosition();
    }

    internal void SetTrimRange(TimeSpan start, TimeSpan end)
    {
        if (!_ready) return;
        _validTrim = start >= TimeSpan.Zero && end <= _duration && end - start >= TimeSpan.FromMilliseconds(100);
        _toggle.Enabled = _validTrim;
        if (!_validTrim) { Pause(); return; }
        var changed = start != _trimStart || end != _trimEnd;
        if (changed && _playing) Pause();
        _trimStart = start; _trimEnd = end;
        if (Position < start || Position > end)
            Seek(Position < start ? start : end);
    }

    internal void PlayRange(TimeSpan start, TimeSpan end)
    {
        if (!_ready || start < TimeSpan.Zero || end > _duration || end <= start)
            throw new ArgumentException("Choose a valid trim start and end before previewing.");
        SetTrimRange(start, end); Seek(start); Play();
    }

    internal async Task ConfigureAudioAsync(CancellationToken token)
    {
        if (LoadedPath is not { } path) return;
        var resume = _playing;
        EditedClipAudio? prepared = null;
        try
        {
            prepared = await Task.Run(() => new EditedClipAudio(path), token);
            token.ThrowIfCancellationRequested();
            if (_disposed || LoadedPath != path) return;
            var position=Position;
            StopAudio();_audio?.Dispose();
            _audio = prepared; prepared = null;
            if (_audio.Tracks.Count == 0&&_soundEffects.Count==0) { _audio.Dispose(); _audio = null; }
            if (_audio is not null) { _audio.Speeds = EffectiveSpeeds(); _audio.Processing = _processing;_audio.SoundEffects=_soundEffects; }
            if (_media is not null) _media.IsMuted = _audio is not null; UpdateVolume();
            if (resume&&_playing)
            {
                _motionPosition=position;PrepareAudio();
                _playTiming=new(position,_trimEnd,Crop,Speeds:EffectiveSpeeds());
                _audioClockOrigin=_audioOutput?.GetPosition()??0;
                _playStarted=_lastClockCorrection=Stopwatch.GetTimestamp();
                _audioOutput?.Play();
            }
        }
        catch { if (_media is not null) _media.IsMuted = _audio is not null; throw; }
        finally { prepared?.Dispose(); }
    }
    internal void SetTrackGain(int stream, double gain) => _audio?.SetGain(stream, gain);
    private void UpdateVolume()
    {
        var gain = _volume.Value / 100.0 * _editVolume;
        if (_audio is not null) _audio.MasterGain = gain;
        if (_media is not null) _media.Volume = Math.Clamp(gain, 0, 1);
    }
    private void PrepareAudio()
    {
        StopAudio();
        if (_audio is null) return;
        try
        {
            var end = _trimEnd < _audio.Duration ? _trimEnd : _audio.Duration;
            if (Position >= end) return;
            _audio.Seek(Position, end);
            var output = new WasapiOut(AudioClientShareMode.Shared, true, 60);
            _audioOutput = output;
            output.Init(_audio);
            output.PlaybackStopped += (_, args) =>
            {
                if (args.Exception is null || IsDisposed || !IsHandleCreated) return;
                try { BeginInvoke(() => { if (ReferenceEquals(_audioOutput, output)) Fail(args.Exception); }); }
                catch (InvalidOperationException) when (IsDisposed || !IsHandleCreated) { }
            };
        }
        catch { StopAudio(); throw; }
    }
    private void StopAudio()
    {
        var output = _audioOutput; _audioOutput = null;
        if (output is null) return;
        try { output.Stop(); } finally { output.Dispose(); }
    }

    internal void Release()
    {
        CancelDecoderSeek(); ClearLoadingPoster();
        SetCaptions([], false); _texts = []; _blurs = []; UpdateOverlays();
        _zoomKeys = []; _zoomRanges=[]; _filterRanges=[]; if (_media is not null) _media.Effect=null; PickFocus=false; _speedSections = []; _processing = new(); if (_media is not null) _media.SpeedRatio = 1; _playTiming = null; _motionPosition = TimeSpan.Zero;
        _timer.Stop();
        StopAudio(); _audio?.Dispose(); _audio = null; _soundEffects=[]; if (_media is not null) _media.IsMuted = false;
        _opened?.TrySetCanceled();
        _opened = null;
        _ready = _playing = false;
        _validTrim = false;
        if (_crop is not null) { _crop.Editing = false; _crop.Reset(); }
        if (_media is not null)
        {
            _media.Close();
            _media.Source = null;
        }
        LoadedPath = null;
        _duration = TimeSpan.Zero;
        _trimStart = _trimEnd = TimeSpan.Zero;
        _toggle.Text = "Play";
        _toggle.UpdateIcon("\uE768");
        SyncIslandPlayState();
        _toggle.Enabled = _seek.Enabled = false;
        _updatingSeek = true;
        _seek.Value = 0;
        _updatingSeek = false;
        _time.Text = "00:00 / 00:00";
        _title.Text = "PREVIEW";
        _message.Text = "Select a clip to preview";
        _message.Visible = true;
        MediaReleased?.Invoke();
    }

    // Failures outside the decoder, such as a load that never finishes. A clip that has already failed keeps its message.
    internal void FailPending(Exception error) { if (LoadedPath is not null) Fail(error); }
    private void Fail(Exception error)
    {
        var pending = _opened;
        _opened = null;
        Release();
        // The log keeps the technical error; the codes mean nothing on the page.
        _message.Text = "Could not preview this clip.\r\n" + (error is FileNotFoundException or DirectoryNotFoundException
            ? "The file has been moved or deleted." : "The file may be damaged, incomplete or in use by another app.");
        pending?.TrySetException(error);
        PlaybackFailed?.Invoke(error);
    }

    private void UpdatePosition()
    {
        if (!_ready) return;
        if (_playing && Position >= _trimEnd)
        {
            PauseAt(_trimEnd); return;
        }
        _updatingSeek = true;
        _seek.Value = _duration > TimeSpan.Zero ? (int)Math.Clamp(Position.TotalMilliseconds / _duration.TotalMilliseconds * _seek.Maximum, 0, _seek.Maximum) : 0;
        _updatingSeek = false;
        UpdateTime();
        UpdateCaption(); UpdateMotion();
        PositionChanged?.Invoke(Position);
    }

    private void UpdateTime() => _time.Text = InstantReplay.Poc.ReplayDuration.Clock(Position) + " / " + InstantReplay.Poc.ReplayDuration.Clock(_duration);

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            Release();
            _timer.Dispose();
            if (_host is not null) _host.Child = null;
            _disposed = true;
        }
        base.Dispose(disposing);
    }
}
