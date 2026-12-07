using System.Windows.Media;
using System.Windows.Media.Imaging;
using InstantReplay.Poc.Audio;
using InstantReplay.Poc.Diagnostics;
using InstantReplay.Poc.Encoding;

namespace InstantReplay.Tray;

// Connects the tools drawn on the video to the same edits the pane makes.
internal sealed partial class PreviewEditor : IOnVideoEdits
{
    private OnVideoLayer? _onVideo;
    private ImageSource[] _film = [];
    private bool _gesture, _frameShown, _frameHidden;
    private double _captionPlace = 1;
    internal OnVideoLayer? OnVideo => _onVideo;

    private void BuildOnVideo()
    {
        _preview.MediaLoaded += () => { _frameHidden = false; SyncOnVideo(); };
        _preview.MediaReleased += () => { _film = []; _onVideo?.SetFilm(_film); _onVideo?.Get<AudioOrbitTool>().Reset(); SyncOnVideo(); };
        _preview.PlayingChanged += SyncOnVideo; BusyChanged += SyncOnVideo;
        // A finished drawing, Esc or a chosen zoom shows the cropped result instead of the frame.
        _preview.CropChanged += _ => { if (_frameShown && !Busy && !_preview.CropMode) { _frameShown = false; _frameHidden = true; } };
        _drawCrop.CheckedChanged += (_, _) => { if (_syncing) return; _frameHidden = !_drawCrop.Checked; _frameShown = _drawCrop.Checked; };
        // The timeline redraws for every edit and every new position. The layer shows the same facts.
        Timeline.Invalidated += (_, _) => _onVideo?.Refresh();
        _speedList.SelectedIndexChanged += (_, _) => _onVideo?.Refresh(); _markerList.SelectedIndexChanged += (_, _) => _onVideo?.Refresh();
    }

    // One place decides what is on the video: the open tool, while its settings are open.
    private void SyncOnVideo()
    {
        if (IsDisposed || Disposing) return;
        EditorTool? tool = _paneExpanded && CanEditCreator() && !_preview.IsFullscreen ? _tool : null;
        if (_onVideo is null && tool is not null and not EditorTool.Crop and not EditorTool.Export)
        { _onVideo = new(_preview, this); _onVideo.SetFilm(_film); _preview.AddOnVideo(_onVideo); }
        _onVideo?.Show(tool);
        _preview.LensOpen = tool == EditorTool.Zoom && !_preview.IsPlaying;
        var frame = tool == EditorTool.Crop && !_preview.IsPlaying && !_frameHidden;
        if (_preview.CropDragging || frame == _preview.CropMode || !frame && !_frameShown) return;
        _frameShown = frame; _preview.ShowCropFrame(frame);
        var syncing = _syncing; _syncing = true;
        try { _drawCrop.Checked = _preview.CropMode; SyncGuidedTools(); } finally { _syncing = syncing; }
    }

    private void SetOnVideoFilm(IReadOnlyList<ClipThumbnail> frames)
    {
        _film = frames.Select(frame =>
        {
            var image = BitmapSource.Create(frame.Width, frame.Height, 96, 96, PixelFormats.Bgr32, null, frame.Bgra, frame.Width * 4);
            image.Freeze(); return (ImageSource)image;
        }).ToArray();
        _onVideo?.SetFilm(_film);
    }

    double IOnVideoEdits.Duration => CanEditCreator() ? _preview.Duration.TotalSeconds : 0;
    double IOnVideoEdits.Position => _preview.Position.TotalSeconds;
    bool IOnVideoEdits.Playing => _preview.IsPlaying;
    void IOnVideoEdits.BeginGesture() { FlushHistory(); _gesture = true; }
    void IOnVideoEdits.EndGesture() { _gesture = false; RecordEdit(); FlushHistory(); }
    void IOnVideoEdits.SeekTo(double seconds) { if (_preview.IsPlaying) _preview.Pause(); _preview.Seek(TimeSpan.FromSeconds(seconds)); }

    (double Start, double End) IOnVideoEdits.Trim => _pendingTrim is { } trim ? (trim.Start.TotalSeconds, trim.End.TotalSeconds) : ((double)_start.Value, (double)_end.Value);
    void IOnVideoEdits.SetTrim(double start, double end, bool final)
    {
        if (!CanEditCreator()) return;
        var trim = (Start: TimeSpan.FromSeconds(start), End: TimeSpan.FromSeconds(end)); if (trim.End > _preview.Duration) trim.End = _preview.Duration;
        _pendingTrim = trim; FollowTrim(trim.Start, trim.End); _preview.SetTrimRange(trim.Start, trim.End); Timeline.SetTrim(trim.Start, trim.End);
        if (final) CommitPendingTrim();
    }

    private int ZoomInUse()
    {
        if (_selectedZoom >= 0 && _selectedZoom < _zoomRegions.Length) return _selectedZoom;
        var at = _preview.Position.TotalSeconds; return Array.FindIndex(_zoomRegions, range => at >= range.Start && at < range.End);
    }
    OnVideoZoom IOnVideoEdits.Zoom => ZoomInUse() is var index && index >= 0
        ? new(_zoomRegions[index].X, _zoomRegions[index].Y, _zoomRegions[index].Zoom, true) : new(.5, .5, _motionZoom.Value / 100d, false);
    void IOnVideoEdits.SetZoom(double x, double y, double amount)
    {
        if (!CanEditCreator()) return;
        var index = ZoomInUse(); ZoomSection changed;
        if (index >= 0) changed = _zoomRegions[index] with { X = x, Y = y, Zoom = amount };
        else
        {
            // The first gesture adds two seconds of zoom at the playhead, up to the next range.
            var limit = _zoomRegions.Select(range => range.Start).Where(start => start > _preview.Position.TotalSeconds).DefaultIfEmpty(_preview.Duration.TotalSeconds).Min();
            var start = Math.Min(_preview.Position.TotalSeconds, Math.Max(0, _preview.Duration.TotalSeconds - .1)); var end = Math.Min(limit, start + 2);
            changed = new(start, end, amount, x, y, _newSmoothIn, _newSmoothOut);
        }
        var zooms = (index < 0 ? _zoomRegions.Append(changed) : _zoomRegions.Select((range, i) => i == index ? changed : range)).OrderBy(range => range.Start).ToArray();
        if (!TryEffects(zooms, _speedSections, _filters)) return;
        _selectedZoom = Array.IndexOf(zooms, changed); SyncSelectedMotionFields();
    }

    IReadOnlyList<SpeedSection> IOnVideoEdits.Speeds => _speedSections;
    int IOnVideoEdits.SelectedSpeed => _speedList.SelectedIndex;
    void IOnVideoEdits.SelectSpeed(int index) { if (index < _speedList.Items.Count) _speedList.SelectedIndex = index; }
    bool IOnVideoEdits.SetSpeed(int index, SpeedSection section)
    {
        var speeds = (index < 0 ? _speedSections.Append(section) : _speedSections.Select((value, i) => i == index ? section : value)).OrderBy(value => value.Start).ToArray();
        if (!TryEffects(_zoomRegions, speeds, _filters)) return false;
        _speedList.SelectedIndex = Array.IndexOf(speeds, section); SyncSelectedMotionFields(); return true;
    }

    IReadOnlyList<ClipMarker> IOnVideoEdits.Markers => _clipMarkers;
    int IOnVideoEdits.SelectedMarker => _markerList.SelectedIndex;
    void IOnVideoEdits.SetMarkers(ClipMarker[] markers, int selected)
    {
        // Markers live in the clip's notes, so selecting one must not write the file.
        if (!markers.SequenceEqual(_clipMarkers)) ChangeMarkers(markers);
        _markerList.SelectedIndex = selected < _markerList.Items.Count ? selected : -1;
    }

    IReadOnlyList<OnVideoTrack> IOnVideoEdits.Tracks
    {
        get
        {
            if (_waveforms is not { } data) return [];
            var gains = Timeline.TrackGains; return data.Tracks.Select(track => new OnVideoTrack(track.Stream, track.Name, gains.GetValueOrDefault(track.Stream, track.DefaultGain))).ToArray();
        }
    }
    void IOnVideoEdits.SetGain(int stream, double gain) { if (CanEditCreator()) Timeline.SetTrackGain(stream, Math.Clamp(gain, 0, 4)); }

    IReadOnlyList<SoundEffectClip> IOnVideoEdits.Sounds => _soundEffects;
    int IOnVideoEdits.SelectedSound => _selectedSound;
    private void SelectSound(int index)
    {
        _selectedSound = index; if (index < 0 || index >= _soundEffects.Length) return;
        var syncing = _syncingMotionFields; _syncingMotionFields = true;
        try { _soundGain.Value = (int)Math.Round(_soundEffects[index].Gain * 100); } finally { _syncingMotionFields = syncing; }
    }
    void IOnVideoEdits.SelectSound(int index) => SelectSound(index);
    void IOnVideoEdits.MoveSound(int index, double start)
    {
        if (!CanEditCreator() || index < 0 || index >= _soundEffects.Length) return;
        var sound = _soundEffects[index]; ChangeSound(index, new(start, start + sound.Duration, sound.Asset.Name));
        SelectSound(Array.FindIndex(_soundEffects, clip => ReferenceEquals(clip.Asset, sound.Asset) && Math.Abs(clip.Start - start) < .001));
    }
    void IOnVideoEdits.RemoveSound(int index) { if (CanEditCreator()) ChangeSound(index, null); }

    string? IOnVideoEdits.FilterAtPlayhead
    {
        get
        {
            var at = _preview.Position.TotalSeconds; var range = Array.Find(_filters, value => at >= value.Start && at < value.End);
            return range is null || range.Filter == VideoFilter.Original || range.Strength == 0 ? null : FilterName(range.Filter);
        }
    }

    double IOnVideoEdits.CaptionPlace => _captionPlace;
    void IOnVideoEdits.SetCaptionPlace(double place, bool final) => _captionPlace = Math.Clamp(place, 0, 1);
}
