namespace InstantReplay.Tray;

internal sealed partial class RecorderWindow
{
    private bool _deletingClips;
    internal static void PaintSeenTick(Graphics graphics, Rectangle bounds, Color color)
    {
        var x = bounds.Left + bounds.Width / 2f;
        var y = bounds.Top + bounds.Height / 2f;
        var state = graphics.Save();
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var stroke = new Pen(color, 1.5f)
        {
            StartCap = System.Drawing.Drawing2D.LineCap.Round,
            EndCap = System.Drawing.Drawing2D.LineCap.Round,
            LineJoin = System.Drawing.Drawing2D.LineJoin.Round
        };
        graphics.DrawLines(stroke, new PointF[] { new(x - 5, y), new(x - 1, y + 4), new(x + 6, y - 4) });
        graphics.Restore(state);
    }
    private readonly RoundedButton _libraryMarkSeen = new RoundedButton("Mark all as seen")
        { Name = "MarkAllClipsSeen", Borderless = true, HoverGrow = true, AutoSize = false, Size = new(188, 30), Cursor = Cursors.Hand, Margin = Padding.Empty }.WithIcon("\uE73E");
    private readonly RoundedButton _dateView = new RoundedButton("Group clips by date") { Name = "ClipsDateView" }.WithIcon("\uE787", true);
    private readonly RoundedButton _gridView = new RoundedButton("Continuous clip grid") { Name = "ClipsGridView" }.WithIcon("\uE80A", true);
    private readonly RoundedButton _gameView = new RoundedButton("Sort clips by game") { Name = "ClipsGameView" }.WithIcon("\uE990", true);
    private readonly RoundedButton _listView = new RoundedButton("Compact clip list") { Name = "ClipsListView" }.WithIcon("\uE8FD", true);
    private bool _sortLibraryByGame, _listLibraryView;
    private readonly Dictionary<string, Bitmap?> _gameFilterIcons = new(StringComparer.OrdinalIgnoreCase);

    private void BuildLibraryViews(FlowLayoutPanel row)
    {
        foreach (var button in new[] { _dateView, _gridView, _gameView, _listView })
        {
            button.AutoSize = false; button.MinimumSize = Size.Empty; button.Size = new(36, 32);
            button.Margin = new Padding(0, 0, 4, 0); button.Outlined = false; button.Borderless=true;
            row.Controls.Add(button);
        }
        _selectClips.Dock = DockStyle.None;
        _selectClips.AutoSize = false;
        _selectClips.MinimumSize = Size.Empty;
        _selectClips.WithIcon("\uE762", true);
        _selectClips.MinimumSize = Size.Empty;
        _selectClips.Size = new Size(36, 32);
        _selectClips.Margin = new Padding(8, 0, 0, 0);
        _gameView.IconPainter = (graphics, bounds, color) =>
            {
                var state = graphics.Save();
                graphics.TranslateTransform(bounds.X + bounds.Width / 2f, bounds.Y + bounds.Height / 2f);
                graphics.ScaleTransform(1.10f, 1.22f);
                graphics.TranslateTransform(-bounds.X - bounds.Width / 2f, -bounds.Y - bounds.Height / 2f);
                AppIcons.Draw(graphics, "\uE990", bounds, color);
                graphics.Restore(state);
            };
        _listView.IconPainter = (graphics, bounds, color) => { var st = graphics.Save(); graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; var cx = bounds.X + bounds.Width / 2f; var cy = bounds.Y + bounds.Height / 2f; using var pen = new Pen(color, 1.7f) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round }; using var dot = new SolidBrush(color); foreach (var dy in new[] { -5f, 0f, 5f }) { graphics.FillEllipse(dot, cx - 7.5f, cy + dy - 1.1f, 2.2f, 2.2f); graphics.DrawLine(pen, cx - 3f, cy + dy, cx + 7f, cy + dy); } graphics.Restore(st); };
        _libraryMarkSeen.Click += (_, _) => MarkAllClipsSeen();
        _libraryMarkSeen.IconPainter = PaintSeenTick;
        _dateView.Click += (_, _) => SetLibraryView(true);
        _gridView.Click += (_, _) => SetLibraryView(false);
        _gameView.Click += (_, _) =>
        {
            var wasList = _listLibraryView;
            _listLibraryView = false; _sortLibraryByGame = !_sortLibraryByGame;
            SyncLibraryViews(updateGallery: false);
            FilterGallery(animateGameView: true, listMode: false);
        };
        _listView.Click += (_, _) =>
        {
            if (_listLibraryView) return;
            _listLibraryView = true;
            var wasGame = _sortLibraryByGame;
            _sortLibraryByGame = false;
            SyncLibraryViews(updateGallery: false);
            if (wasGame) FilterGallery(animateGameView: true, groupByDate: false, listMode: true);
            else _gallery.SetListMode(true);
        };
        _gameFilter.DropDownWidth = 284;
        _gameFilter.ItemArtwork = item =>
        {
            if (item is not GameChoice { Tag: { } game }) return null;
            if (_gameFilterIcons.TryGetValue(game, out var cached)) return cached;
            var clip = _allClips.FirstOrDefault(clip => game.Equals(clip.Game, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(clip.Executable));
            var icon = ClipApplicationIcon.Load(game, clip?.Executable);
            _gameFilterIcons[game] = icon;
            return icon;
        };
        SyncLibraryViews();
    }
    private bool _changingLibraryView;
    private void SetLibraryView(bool grouped)
    {
        var wasList = _listLibraryView;
        var wasGame = _sortLibraryByGame;
        _listLibraryView = false;
        _sortLibraryByGame = false;
        // Persist preference BEFORE starting the gallery reflow clock so file I/O never
        // consumes frame 0 of the 420 ms animation.
        if (_context.Appearance.GroupClipsByDate != grouped)
        {
            try { _changingLibraryView = true; _context.SetAppearance(_context.Appearance with { GroupClipsByDate = grouped }); }
            catch (Exception error) { ReportError("library_view_save_failed", error); }
            finally { _changingLibraryView = false; }
        }
        SyncLibraryViews(updateGallery: false);
        if (wasGame || _sort.SelectedIndex >= 2) FilterGallery(animateGameView: true, groupByDate: grouped, listMode: false);
        else if (wasList || _gallery.GroupByDate != grouped) _gallery.SetDateGrouping(grouped);
    }
    private void SyncLibraryViews(bool updateGallery = true)
    {
        var grouped = _context.Appearance.GroupClipsByDate;
        _gridView.Visible = true;
        if (updateGallery && !_sortLibraryByGame && !_listLibraryView) _gallery.SetDateGrouping(grouped);
        _dateView.Emphasized = grouped && !_sortLibraryByGame && !_listLibraryView;
        _gridView.Emphasized = !grouped && !_sortLibraryByGame && !_listLibraryView;
        _gameView.Emphasized = _sortLibraryByGame && !_listLibraryView; _listView.Emphasized = _listLibraryView;
        _dateView.Invalidate();_gridView.Invalidate();_gameView.Invalidate();_listView.Invalidate();
        _dateView.AccessibleDescription = grouped ? "Selected view" : "Show date sections";
        _gridView.AccessibleDescription = !grouped ? "Selected view" : "Show one continuous grid";
    }
    private readonly ModernComboBox _gameFilter = new() { Name = "GameFilter", AccessibleName = "Filter clips by game", Dock = DockStyle.Fill };
    private Rectangle[] LibrarySidebarStrips(int sidebarWidth)
    {
        if (_sort.Parent?.Parent is not TableLayoutPanel { Visible: true } toolbar) return [];
        var bounds = _shell.RectangleToClient(toolbar.RectangleToScreen(toolbar.ClientRectangle));
        var columns = toolbar.GetColumnWidths();
        var rows = toolbar.GetRowHeights();
        if (columns.Length != 4 || rows.Length < 2) return [];
        var edges = new[] { sidebarWidth, bounds.Left + columns[0],
            bounds.Left + columns[0] + columns[1], bounds.Right - columns[3], _shell.Width };
        if (edges.Zip(edges.Skip(1)).Any(pair => pair.First >= pair.Second)) return [];
        var rowTop = bounds.Top + rows[0];
        var strips = edges.Zip(edges.Skip(1), (left, right) =>
            Rectangle.FromLTRB(left, bounds.Top, right, rowTop)).ToList();
        var viewRow = toolbar.GetControlFromPosition(0, 1);
        var viewRight = viewRow is null ? edges[2] : bounds.Left + viewRow.Left +
            viewRow.Controls.Cast<Control>().Where(control => control.Visible)
                .Select(control => control.Right + control.Margin.Right).DefaultIfEmpty(0).Max();
        var viewLeft = bounds.Left + (viewRow?.Left ?? 0);
        var secondRowEdges = viewLeft > sidebarWidth && viewRight > viewLeft && viewRight < edges[2]
            ? new[] { sidebarWidth, viewLeft, viewRight, edges[2], edges[3], edges[4] }
            : new[] { sidebarWidth, edges[2], edges[3], edges[4] };
        strips.AddRange(secondRowEdges.Zip(secondRowEdges.Skip(1), (left, right) =>
            Rectangle.FromLTRB(left, rowTop, right, rowTop + rows[1])));
        return strips.ToArray();
    }
    private static Control HostLibraryFilter(ModernComboBox filter)
    {
        var host = new Panel
        {
            Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = filter.Margin, BackColor = Color.Transparent
        };
        filter.Dock = DockStyle.Top;
        filter.Margin = Padding.Empty;
        host.Controls.Add(filter);
        filter.CoverNativeFrame(host, embedded: false);
        return host;
    }
    private sealed record GameChoice(string Label, string? Tag = null, bool Untagged = false, bool GamesOnly = false, bool ApplicationsOnly = false) { public override string ToString() => Label; }
    private static readonly string[] KnownAppKeywords =
    [
        "chrome", "msedge", "edge", "firefox", "brave", "opera", "vivaldi", "arc",
        "discord", "slack", "teams", "zoom", "skype", "telegram", "whatsapp",
        "spotify", "vlc", "itunes", "foobar", "audacity", "obs", "streamlabs",
        "code", "devenv", "rider", "notepad", "explorer", "powershell", "windowsterminal", "cmd",
        "photoshop", "premiere", "afterfx", "blender", "figma", "winword", "excel", "powerpnt",
        "desktop", "bread clip", "instantreplay", "steamwebhelper"
    ];
    private static bool IsLikelyApplication(SavedClip clip)
    {
        if (string.IsNullOrWhiteSpace(clip.Game)) return true;
        foreach (var kw in KnownAppKeywords)
        {
            if (clip.Game.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                (clip.Executable is { Length: > 0 } exe && exe.Contains(kw, StringComparison.OrdinalIgnoreCase)))
                return true;
        }
        return false;
    }
    private bool _syncingGames;
    private readonly RoundedButton _createReel = new("Create reel…") { Name = "CreateHighlightReel" };
    private HighlightReelDialog? _reelDialog;
    private async Task CreateReelAsync()
    {
        if (_deletingClips || EditorBusy || _reelDialog is not null) return;
        var clips = _gallery.MarkedClips.OrderBy(c => c.SavedAt).ToArray();
        if (clips.Length is < 2 or > 30) { MessageBox.Show(this, "Select 2–30 clips for a reel.", "Highlight reel"); return; }
        _hoverPreview.Stop();
        using var dialog = new HighlightReelDialog(_context, clips); _reelDialog = dialog;
        try { dialog.ShowDialog(this); }
        finally { _reelDialog = null; }
        await RefreshClipsAsync(); if (dialog.ResultPath is { } path) _gallery.SelectPath(path);
    }
    private void SyncGameFilter()
    {
        var selected = _gameFilter.SelectedItem as GameChoice;
        var tags = new[]
        {
            new GameChoice("All"),
            new GameChoice("Games only", GamesOnly: true),
            new GameChoice("Applications only", ApplicationsOnly: true),
            new GameChoice("Untagged", Untagged: true)
        }.Concat(_allClips.Select(c => c.Game).Where(g => g.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(g => g, StringComparer.CurrentCultureIgnoreCase).Select(g => new GameChoice(g,g))).ToArray();
        if (_gameFilter.Items.Cast<GameChoice>().SequenceEqual(tags)) return;
        _syncingGames = true;
        try { _gameFilter.Items.Clear(); _gameFilter.Items.AddRange(tags); _gameFilter.SelectedItem = selected is not null && tags.Contains(selected) ? selected : tags[0]; }
        finally { _syncingGames = false; }
    }
    private readonly RoundedButton _selectClips = new("Select") { Name = "SelectClips" };
    private readonly RoundedButton _selectAllClips = new("Select all") { Name = "SelectAllClips", HoverGrow = true };
    private readonly RoundedButton _selectNonEdited = new("Select all non-edited") { Name = "SelectNonEditedClips" };
    private readonly RoundedButton _clearClipSelection = new("Clear selection") { Name = "ClearClipSelection" };
    private readonly RoundedButton _deleteClips = new RoundedButton("Delete selected") { Name = "DeleteSelectedClips" }.WithIcon("\uE74D");
    private string _deleteCountText = "";
    private readonly FlowLayoutPanel _selectionActions = new GlassFlow
    { Name = "ClipSelectionActions", FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 10), Visible = false };

    private void BuildSelectionActions()
    {
        _deleteClips.AccentTint=Color.FromArgb(226,115,117);_deleteClips.Emphasized=true;_deleteClips.RaisedSurface=true;
        _deleteClips.AutoSize=false;_deleteClips.MinimumSize=Size.Empty;_deleteClips.Size=new Size(144,38);
        _selectAllClips.Text="Select All";_selectAllClips.WithIcon("\uE762");
        _selectNonEdited.Text="Select Unedited";_selectNonEdited.WithIcon("\uE7C3");
        _clearClipSelection.Text="Clear";_clearClipSelection.WithIcon("\uE711");
        _createReel.Text="Reel";_createReel.WithIcon("\uE714");
        _selectNonEdited.AccessibleName="Select all unedited clips";
        _selectAllClips.AccessibleName="Select all clips";_clearClipSelection.AccessibleName="Clear selection";
        _selectionActions.Controls.AddRange([_deleteClips, _selectNonEdited, _selectAllClips]);
        _selectClips.Click += async (_, _) => await ToggleLibrarySelectionAsync();
        _selectAllClips.Click += (_, _) => {if(_gallery.Clips.Count>0&&_gallery.MarkedClips.Count==_gallery.Clips.Count)_gallery.ClearSelection();else _gallery.SelectAll();};
        _selectNonEdited.Click += (_, _) => _gallery.ToggleUnedited();
        _clearClipSelection.Click += (_, _) => _gallery.ClearSelection();
        _deleteClips.Click += async (_, _) => await DeleteMarkedClipsAsync();
        _createReel.Click += async (_, _) => await CreateReelAsync();
        _gallery.DeleteRequested += async () => await DeleteMarkedClipsAsync();
        _gallery.SelectionChanged += UpdateLibrarySelection;
        UpdateLibrarySelection();
    }

    private async Task ToggleLibrarySelectionAsync(SavedClip? initialClip = null)
    {
        if(_transition.CoversNativeVideo)await _transition.Completion;
        var opening=!_gallery.SelectionMode;
        Rectangle Bounds(Control c)=>_libraryPage.RectangleToClient(c.RectangleToScreen(c.ClientRectangle));
        var oldGallery=Bounds(_gallery);var oldActions=Bounds(_selectionActions);
        var version=_transition.Prepare(_libraryPage,kind:NavigationMotion.Inline);
        _gallery.SetSelectionMode(opening,animate:false);
        if(opening&&initialClip is not null)_gallery.MarkPath(initialClip.Path);
        _libraryPage.PerformLayout();_selectionActions.Parent!.PerformLayout();
        var actions=Bounds(_selectionActions);var gallery=Bounds(_gallery);
        var hidden=new Rectangle(opening?actions.X:oldActions.X,opening?actions.Y-8:oldActions.Y-8,opening?actions.Width:oldActions.Width,0);
        await _transition.RevealAsync(_libraryPage,version,tools:[
            new("Selection",opening?hidden:oldActions,opening?actions:hidden,0,0,Fade:true),
            new("Gallery",oldGallery,gallery,0,0)]);
    }

    private void UpdateLibrarySelection()
    {
        var count = _gallery.MarkedClips.Count;
        _selectClips.Text = _gallery.SelectionMode ? "Cancel selection" : "Select clips";
        _selectClips.Emphasized = _gallery.SelectionMode;
        _selectClips.UpdateIcon(_gallery.SelectionMode?"\uE711":"\uE762");
        _selectionActions.Visible = _gallery.SelectionMode;
        _selectAllClips.Emphasized=count>0&&count==_gallery.Clips.Count;_selectAllClips.AccessibleName=_selectAllClips.Emphasized?"Deselect all clips":"Select all clips";
        _selectNonEdited.Emphasized = _gallery.AllUneditedMarked;
        _selectNonEdited.AccessibleName = _selectNonEdited.Emphasized ? "Deselect unedited clips" : "Select all unedited clips";
        _createReel.Enabled = !_deletingClips && count is >= 2 and <= 30;
        var deleteText = count > 0 ? $"Delete ({count})" : "Delete";
        if (_deleteCountText != deleteText)
        {
            _deleteCountText = deleteText;
            if (_deleteClips.Visible && !_transition.CoversNativeVideo) _deleteClips.TransitionContent(deleteText,"\uE74D");
            else _deleteClips.Text = deleteText;
        }
        _selectClips.Enabled = _selectAllClips.Enabled = _selectNonEdited.Enabled = !_deletingClips;
        _clearClipSelection.Enabled = _deleteClips.Enabled = !_deletingClips && count > 0;
        _libraryStatus.Text = $"{_gallery.Clips.Count} {(_gallery.Clips.Count == 1 ? "clip" : "clips")} · {_gallery.Clips.Sum(clip => clip.Bytes) / 1_000_000.0:F1} MB" +
            (_gallery.SelectionMode ? $" \u00b7 {count} selected in current results" : _sort.SelectedIndex is 3 or 4 && _gallery.GroupByDate?" \u00b7 size within dates":"");
    }

    private async Task DeleteMarkedClipsAsync()
    {
        if (_deletingClips || EditorBusy) return;
        var clips = _gallery.MarkedClips.ToArray();
        if (clips.Length == 0) return;
        var edited = clips.Count(clip => clip.IsEdited);
        if (MessageBox.Show(this, $"Move {clips.Length} selected clips ({edited} edited) to the Recycle Bin?\r\n\r\n" +
            "Only the selected files in the current results will be removed.", "Delete selected clips",
            MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
        _deletingClips = true; _hoverPreview.Stop(); UpdateClipActions(); UpdateLibrarySelection();
        _libraryStatus.Text = "Moving selected clips to the Recycle Bin…";
        _search.Enabled = _sort.Enabled = _refresh.Enabled = false;
        try
        {
            CancelAnalysis(); _preview.Release();
            await _gallery.CancelAndWaitAsync();
            using var previewPause = _latestWindow?.PauseFiles(clips.Select(clip => clip.Path));
            using var capturePause = _captureWindow?.PauseFiles(clips.Select(clip => clip.Path));
            var result = await _library.RecycleManyAsync(clips.Select(clip => clip.Path));
            foreach (var clip in clips.Where(clip => !File.Exists(clip.Path))) _thumbnailCache.Remove(clip);
            await RefreshClipsAsync();
            foreach (var failure in result.Failures) _context.ReportUiError("clip_bulk_delete_failed", failure.Error);
            if (result.Failures.Count > 0 || result.Cancelled)
                MessageBox.Show(this, $"Moved {result.Count} clips to the Recycle Bin. " +
                    (result.Cancelled ? "Deletion was cancelled." : $"{result.Failures.Count} could not be moved.") +
                    "\r\n" + string.Join("\r\n", result.Failures.Take(5).Select(item => $"{Path.GetFileName(item.Path)}: {item.Error.Message}")),
                    "Clip deletion", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception error) { ReportError("clip_bulk_delete_failed", error); }
        finally
        {
            _deletingClips = false; _gallery.ResumeThumbnails();
            _search.Enabled = _sort.Enabled = _refresh.Enabled = true;
            UpdateClipActions(); UpdateLibrarySelection();
        }
    }
}
