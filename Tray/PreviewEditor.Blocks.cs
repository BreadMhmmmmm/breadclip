using InstantReplay.Poc.Encoding;

namespace InstantReplay.Tray;

// What can be done to the block chosen on the timeline, whichever track it is on.
internal sealed partial class PreviewEditor
{
    private readonly NumericUpDown _zoomIn = Seconds("Zoom start"), _zoomOut = Seconds("Zoom end"), _soundIn = Seconds("Sound start");
    private readonly Dictionary<int, List<Control>> _blockControls = new() { [1] = [], [2] = [], [4] = [], [5] = [], [6] = [] };
    private RoundedButton[] _trackChips = [];

    private int SelectedBlock(int lane) => lane switch
    {
        1 => _selectedZoom < _zoomRegions.Length ? _selectedZoom : -1,
        2 => _speedList.SelectedIndex < _speedSections.Length ? _speedList.SelectedIndex : -1,
        3 => _selectedFilter < _filters.Length ? _selectedFilter : -1,
        5 => _selectedText < _texts.Length ? _selectedText : -1,
        6 => _selectedBlur < _blurs.Length ? _selectedBlur : -1,
        _ => _selectedSound < _soundEffects.Length ? _selectedSound : -1
    };
    private (double Start, double End)[] Blocks(int lane) => lane switch
    {
        1 => _zoomRegions.Select(r => (r.Start, r.End)).ToArray(),
        2 => _speedSections.Select(r => (r.Start, r.End)).ToArray(),
        3 => _filters.Select(r => (r.Start, r.End)).ToArray(),
        5 => _texts.Select(r => (r.Start, r.End)).ToArray(),
        6 => _blurs.Select(r => (r.Start, r.End)).ToArray(),
        _ => _soundEffects.Select(r => (r.Start, r.End)).ToArray()
    };
    private static string BlockName(int lane) => lane switch { 1 => "Zoom", 2 => "Speed change", 3 => "Filter", 5 => "Text", 6 => "Blur", _ => "Sound" };

    // The first space at or after a time, shortened to what is free.
    private (double Start, double End)? FreeSpace(int lane, double from, double length)
    {
        var duration = _preview.Duration.TotalSeconds; var least = Math.Min(Math.Min(length, .1), duration);
        if (from > duration - least) from = Math.Max(0, duration - length);
        var start = from;
        foreach (var block in Blocks(lane))
        {
            if (block.End <= start + 1e-9) continue;
            if (block.Start - start >= least) return (start, Math.Min(block.Start, start + length));
            start = block.End;
        }
        return duration - start >= least - 1e-9 ? (start, Math.Min(duration, start + length)) : null;
    }
    private void AddBlock(int lane)
    {
        if (!CanEditCreator()) return;
        _preview.Pause(); ShowTrack(lane); var at = _preview.Position.TotalSeconds;
        var here = Array.FindIndex(Blocks(lane), block => at >= block.Start && at < block.End);
        if (here < 0)
        {
            if (FreeSpace(lane, at, 2) is not { } space) { _status.Text = $"There is no room left for another {BlockName(lane).ToLowerInvariant()}."; return; }
            ChangeTimelineEffect(lane, -1, new(space.Start, space.End, "")); here = Array.FindIndex(Blocks(lane), block => Math.Abs(block.Start - space.Start) < 1e-6);
        }
        if (here < 0) return;
        Timeline.SelectMotion(lane, here); Timeline.ShowCloseUp(lane, here, onlyIfSmall: true);
    }
    private void DuplicateBlock(int lane)
    {
        var index = SelectedBlock(lane); if (index < 0 || !CanEditCreator()) return;
        if (lane >= 5) { DuplicateOverlay(lane, index); return; }
        var block = Blocks(lane)[index]; var length = block.End - block.Start; double start;
        if (lane == 4)
        {
            var sound = _soundEffects[index]; start = Math.Min(sound.End, _preview.Duration.TotalSeconds - sound.Duration); if (start <= sound.Start + 1e-6) { _status.Text = "There is no room after this sound."; return; }
            FlushHistory(); SetSounds(_soundEffects.Append(sound with { Start = start }).OrderBy(clip => clip.Start).ToArray()); RecordEdit(); FlushHistory();
        }
        else
        {
            if (FreeSpace(lane, block.End, length) is not { } space) { _status.Text = $"There is no room for another {BlockName(lane).ToLowerInvariant()} after this one."; return; }
            start = space.Start; FlushHistory();
            var done = lane switch
            {
                1 => TryEffects(_zoomRegions.Append(_zoomRegions[index] with { Start = space.Start, End = space.End }).OrderBy(r => r.Start).ToArray(), _speedSections, _filters),
                2 => TryEffects(_zoomRegions, _speedSections.Append(_speedSections[index] with { Start = space.Start, End = space.End }).OrderBy(r => r.Start).ToArray(), _filters),
                _ => TryEffects(_zoomRegions, _speedSections, _filters.Append(_filters[index] with { Start = space.Start, End = space.End }).OrderBy(r => r.Start).ToArray())
            };
            FlushHistory(); if (!done) return;
        }
        var copy = Array.FindLastIndex(Blocks(lane), value => Math.Abs(value.Start - start) < 1e-6); if (copy >= 0) Timeline.SelectMotion(lane, copy);
    }
    internal bool DeleteSelection()
    {
        if (!CanEditCreator() || Timeline.MotionHeld) return false;
        var (lane, index) = Timeline.SelectedMotion;
        if (lane > 0 && index >= 0) { Timeline.DeleteSelectedMotion(); _status.Text = $"{BlockName(lane)} deleted. Ctrl+Z brings it back."; return true; }
        if (_tool == EditorTool.Highlights && _paneExpanded && _markerList.SelectedIndex >= 0) { _removeMarker.PerformClick(); return true; }
        return false;
    }
    // Place one end of the chosen block and show that frame. Steps in a row make one undo.
    private void PlaceEdge(int lane, bool end, double time, bool step)
    {
        var index = SelectedBlock(lane); if (index < 0 || !CanEditCreator()) return;
        var blocks = Blocks(lane); var block = blocks[index]; var duration = _preview.Duration.TotalSeconds; var least = Timeline.ShortestBlock;
        if (lane == 4) { var length = block.End - block.Start; block.Start = Math.Clamp(time, 0, Math.Max(0, duration - length)); block.End = block.Start + length; }
        else if (end) block.End = Math.Clamp(time, block.Start + least, lane < 4 && index + 1 < blocks.Length ? blocks[index + 1].Start : duration);
        else block.Start = Math.Clamp(time, lane < 4 && index > 0 ? blocks[index - 1].End : 0, block.End - least);
        _preview.Pause(); ChangeTimelineEffect(lane, index, new(block.Start, block.End, ""), keepOpen: step);
        if (lane >= 5) index = SelectedBlock(lane);
        if (lane == 4) index = Array.FindIndex(Blocks(4), value => Math.Abs(value.Start - block.Start) < 1e-6);
        Timeline.SelectMotion(lane, index, quiet: true); if (lane == 4) SelectSound(index);
        ShowEdge(end ? block.End : block.Start); SyncSelectedMotionFields();
    }
    private void ShowEdge(double seconds) { var view = Timeline.ViewFraction; _preview.Seek(TimeSpan.FromSeconds(seconds)); Timeline.ViewFraction = view; }

    private ClipTimeInput BlockTime(int lane, NumericUpDown value, bool end, string caption, string name)
    {
        var tile = new ClipTimeInput(value, end, caption, name) { Fine = true };
        value.DecimalPlaces = 3;
        tile.Step = frames => { if (SelectedBlock(lane) is var index && index >= 0) { var block = Blocks(lane)[index]; PlaceEdge(lane, end, (end ? block.End : block.Start) + frames / Math.Clamp(Timeline.FrameRate, 1, 240), true); } };
        value.ValueChanged += (_, _) => { if (!_syncingMotionFields && !_syncing && SelectedBlock(lane) >= 0) PlaceEdge(lane, end, (double)value.Value, false); };
        return tile;
    }
    // Close up, duplicate and delete sit together under every chosen block.
    private Control[] BlockActions(int lane, RoundedButton delete, string deleteText)
    {
        var name = lane switch { 1 => "Zoom", 2 => "Speed", 5 => "Text", 6 => "Blur", _ => "Sound" };
        var close = new RoundedButton("Close up") { Name = name + "CloseUp", AccessibleDescription = "Enlarge the timeline around this block." }.WithIcon("\uE8A3");
        var copy = new RoundedButton("Duplicate") { Name = name + "Duplicate" }.WithIcon("\uE8C8");
        close.Click += (_, _) => { if (!Timeline.WholeClipShown && close.Text != "Close up") Timeline.ShowWholeClip(); else Timeline.ShowCloseUp(lane, SelectedBlock(lane)); };
        Timeline.ViewChanged += () => { var text = Timeline.WholeClipShown ? "Close up" : "Show the whole clip"; if (close.Text != text) { close.Text = text; close.Invalidate(); } };
        copy.Click += (_, _) => DuplicateBlock(lane);
        delete.Text = deleteText; delete.WithIcon("\uE74D"); delete.Danger = true;
        if (lane == 4) _blockControls[4].Add(_soundChosen);
        Control[] rows = [Pair(close, copy), Wide(delete)]; _blockControls[lane].AddRange(rows); return rows;
    }
    private void ShowBlockMenu(int lane, int index, Point at)
    {
        if (!CanEditCreator()) return;
        var menu = new ContextMenuStrip { ShowImageMargin = false, ShowCheckMargin = false };
        menu.SizeChanged += (_, _) => { using var outline = WindowTheme.Round(new Rectangle(0, 0, menu.Width, menu.Height), 10); var previous = menu.Region; menu.Region = new Region(outline); previous?.Dispose(); };
        menu.Closed += (_, _) => BeginInvoke(() => menu.Dispose());
        void Add(string label, string keys, Action action) { var item = new ToolStripMenuItem(label) { ShortcutKeyDisplayString = keys, Padding = new Padding(4, 6, 4, 6) }; item.Click += (_, _) => action(); menu.Items.Add(item); }
        Add("Close up", "Double-click", () => Timeline.ShowCloseUp(lane, index));
        Add("Duplicate", "Ctrl+D", () => DuplicateBlock(lane));
        menu.Items.Add(new ToolStripSeparator());
        Add("Delete", "Del", () => DeleteSelection());
        menu.Show(Timeline, at);
    }

    // A tool that works on a track shows that track.
    private void ShowTrack(int lane) { if (_trackChips.Length > 0 && !Timeline.Shown(lane)) _trackChips[ChipOf(lane)].PerformClick(); }
    private static int ChipOf(int lane) => lane >= 4 ? lane : lane - 1;
    // A track opened by a tool goes away again if nothing was put on it, so looking
    // through the tools does not keep shrinking the video.
    private int _borrowedTrack; private bool _holdTracks;
    private void ApplyTracks() => Timeline.SetTrackVisibility(_trackChips[0].Emphasized, _trackChips[1].Emphasized, _trackChips[2].Emphasized, _trackChips[3].Emphasized, _trackChips[4].Emphasized, _trackChips[5].Emphasized, _trackChips[6].Emphasized);
    private static int TrackOf(EditorTool tool) => tool switch { EditorTool.Zoom => 1, EditorTool.Speed => 2, EditorTool.Sounds => 4, EditorTool.Text => 5, EditorTool.Blur => 6, _ => 0 };
    private bool MovesTracks(EditorTool tool)
    {
        if (_preview.LoadedPath is null || _trackChips.Length == 0) return false; var lane = TrackOf(tool);
        return lane > 0 && !Timeline.Shown(lane) || _borrowedTrack > 0 && _borrowedTrack != lane && Timeline.Shown(_borrowedTrack) && Blocks(_borrowedTrack).Length == 0;
    }
    private void ToolOpened(EditorTool tool)
    {
        if (IsDisposed || tool != _tool || tool != _requestedTool || !_paneExpanded || _preview.LoadedPath is null) return;
        // One track leaving and another arriving is one change.
        var lane = TrackOf(tool); _holdTracks = true;
        try
        {
            if (_borrowedTrack is > 0 and var borrowed && borrowed != lane) { _borrowedTrack = 0; if (Timeline.Shown(borrowed) && Blocks(borrowed).Length == 0) _trackChips[ChipOf(borrowed)].PerformClick(); }
            if (lane > 0) { if (!Timeline.Shown(lane)) _borrowedTrack = lane; ShowTrack(lane); }
        }
        finally { _holdTracks = false; if (_trackChips.Length > 0) ApplyTracks(); }
        if (lane == 0) return;
        if (SelectedBlock(lane) >= 0 || !CanEditCreator()) return;
        var at = _preview.Position.TotalSeconds; var here = Array.FindIndex(Blocks(lane), block => at >= block.Start && at < block.End);
        if (here < 0 || lane == 4) return;
        if (lane == 1) _selectedZoom = here; else if (lane == 5) _selectedText = here; else if (lane == 6) _selectedBlur = here; else _speedList.SelectedIndex = here;
        Timeline.SelectMotion(lane, here, quiet: true); SyncSelectedMotionFields();
    }

    internal Control TimelineOptions()
    {
        var row = Row(); row.Margin = Padding.Empty; row.Padding = new(8, 0, 0, 0);
        var tools = new[] { EditorTool.Zoom, EditorTool.Speed, EditorTool.Filters, EditorTool.Audio, EditorTool.Sounds, EditorTool.Text, EditorTool.Blur };
        var names = new[] { "Zoom", "Speed", "Filters", "Audio", "SoundEffects", "Text", "Blur" }; var labels = new[] { "Zoom", "Speed", "Filters", "Audio", "Sound effects", "Text", "Blur" };
        _trackChips = tools.Select((tool, i) => new RoundedButton(labels[i], i == 3) { Name = "Show" + names[i] + "Tracks", TrackChip = true, AccentTint = EditorToolRail.Tint(tool), AutoSize = false, MinimumSize = Size.Empty }).ToArray();
        for (var i = 0; i < _trackChips.Length; i++)
        {
            var chip = _trackChips[i]; chip.WithIcon(EditorToolRail.Tools.First(entry => entry.Tool == tools[i]).Glyph); chip.MinimumSize = Size.Empty; chip.Size = new(i == 4 ? 136 : 88, 30); chip.Margin = new(0, 5, 6, 0);
            void Describe() => chip.AccessibleDescription = $"{(chip.Emphasized ? "Shown. Hide" : "Hidden. Show")} the {labels[Array.IndexOf(_trackChips, chip)].ToLowerInvariant()} track. Edits are kept.";
            chip.Click += (_, _) => { chip.Emphasized = !chip.Emphasized; Describe(); if (!_holdTracks) ApplyTracks(); };
            Describe();
        }
        // In the order of the rows below.
        foreach (var i in new[] { 0, 1, 2, 5, 6, 4, 3 }) row.Controls.Add(_trackChips[i]);
        Timeline.SetTrackVisibility(false, false, false, true);
        return row;
    }
    // How close the timeline is. The middle button always returns to the whole clip.
    internal Control TimelineZoom()
    {
        var row = Row(); row.Margin = Padding.Empty; row.AutoSize = false;
        RoundedButton Make(string name, string text, string glyph, Action click)
        { var button = new RoundedButton(text) { Name = name, TrackChip = true, AutoSize = false, MinimumSize = Size.Empty }.WithIcon(glyph, true); button.MinimumSize = Size.Empty; button.Size = new(32, 30); button.Margin = new(0, 5, 2, 0); button.Click += (_, _) => click(); row.Controls.Add(button); return button; }
        var less = Make("TimelineZoomOut", "Zoom timeline out", "\uE738", Timeline.ZoomOut); var whole = Make("TimelineWholeClip", "Show the whole clip", "\uE9A6", Timeline.ShowWholeClip); var more = Make("TimelineZoomIn", "Zoom timeline in", "\uE710", Timeline.ZoomIn);
        void Sync() { less.Enabled = whole.Enabled = !Timeline.WholeClipShown; more.Enabled = Timeline.Duration > TimeSpan.Zero && Timeline.CanZoomIn; }
        Timeline.ViewChanged += Sync; Timeline.TracksChanged += Sync; Sync(); return row;
    }
}
