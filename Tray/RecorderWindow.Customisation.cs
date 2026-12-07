namespace InstantReplay.Tray;

internal sealed partial class RecorderWindow
{
    private async Task ChangeClipsFolderAsync()
    {
        if (!_canConfigure || !CanChangeClipsDirectory) return;
        using var dialog = ClipFolderPicker.Create(_context.ClipsDirectory);
        if (dialog.ShowDialog(this) == DialogResult.OK)
            await _context.ChangeClipsDirectoryAsync(dialog.SelectedPath);
    }
    private readonly RoundedButton _customisationNav = new RoundedButton("Customisation").WithIcon("\uE790");
    private readonly RoundedButton _arrangeHome = new RoundedButton("Edit widgets") { Name = "ArrangeHomeLayout", Borderless = true }.WithIcon("\uE70F", true);
    private HomeScreenEditor? _homeEditor;
    private CustomisationPage? _customisationPage;
    private LatestClipWindow? _latestWindow;
    private bool _applyingLayout;
    private CustomisationPage EnsureCustomisationPage()
    {
        if (_customisationPage is not null) return _customisationPage;
        var page = _customisationPage = new CustomisationPage(_context) { Visible = false };
        page.ArrangeRequested += async () => await ArrangeHomeAsync();
        _pages.Controls.Add(page);
        WindowTheme.Apply(page);
        page.ApplyUiScale();
        return page;
    }
    private string NavigationTitle(Control? page)
    {
        if (page == _editorPage) return "Edit clip";
        if (page == _settingsPage) return "Settings";
        if (_customisationPage is not null && page == _customisationPage) return "Customisation";
        if (page == _storagePage) return "Storage";
        if (page == _dashboard) return "Home";
        return page == _helpPage ? "Help & shortcuts" : "Clips";
    }
    private RoundedButton SidebarButtonFor(Control? page)
    {
        var clips = page == _libraryPage || page == _editorPage;
        return page == _helpPage ? _helpNav : (_customisationPage is not null && page == _customisationPage) ? _customisationNav : page == _settingsPage ? _settingsNav : clips ? _clipsNav : _homeNav;
    }
    // A page built on its first visit takes a moment. The highlight does not wait for it.
    private void PressNavigation(RoundedButton button)
    {
        if (EditorBusy || _activePage == _editorPage) return;
        foreach (var other in new[] { _settingsNav, _homeNav, _clipsNav, _helpNav, _customisationNav }) other.Emphasized = other == button;
        _sidebar.Select(button);
    }
    private void HighlightNavigation(Control page)
    {
        var clips=page==_libraryPage || page==_editorPage;
        _settingsNav.Emphasized=page==_settingsPage;_homeNav.Emphasized=page==_dashboard || page==_storagePage;
        _clipsNav.Emphasized=clips;_helpNav.Emphasized=page==_helpPage;_customisationNav.Emphasized=_customisationPage is not null && page==_customisationPage;
        _sidebar.Select(SidebarButtonFor(page));
    }
    private void WindowsAppearanceChanged(object sender, Microsoft.Win32.UserPreferenceChangedEventArgs args)
    {
        if (IsDisposed || _disposingResources || !IsHandleCreated) return;
        try { BeginInvoke(() => { if (!IsDisposed && !_disposingResources && _context.Appearance.Theme == AppTheme.System) { _transition.ResetPalette(); WindowTheme.Configure(_context.Appearance); } }); }
        catch (InvalidOperationException) { }
    }
    private void AppearanceChanged()
    {
        if (IsDisposed || _disposingResources) return;
        if (_changingLibraryView) { SyncLibraryViews(updateGallery: false); return; }
        if (!_applyingLayout) _transition.ResetPalette();
        SyncLibraryViews(); FilterGallery();
        ApplyHomePreview(_homeEditor is { Editing: true } edit ? edit.Draft with { Theme = _context.Appearance.Theme, Accent = _context.Appearance.Accent, Background = _context.Appearance.Background } : _context.Appearance); _customisationPage?.Reload();
    }
    private void ApplyHomeLayout(AppearancePreferences preferences)
    {
        AnimateLayoutChange(() =>
        {
            _applyingLayout = true;
            try { _context.SetAppearance(preferences); }
            catch (Exception error) { ReportError("home_layout_save_failed", error); }
            finally { _applyingLayout = false; }
        });
    }
    private async Task ArrangeHomeAsync()
    {
        await Navigate(_dashboard); await _transition.Completion;
        if (_homeEditor is { Editing: true }) _homeEditor.Finish(false); else _homeEditor?.Begin();
    }
    private void BuildHomeEditor()
    {
        _arrangeHome.IconPainter = (graphics, bounds, color) =>
        {
            var icon = Rectangle.Inflate(bounds, -4, -4);
            icon.Offset(0, -1);
            AppIcons.Draw(graphics, "\uE70F", icon, color);
        };
        _dashboard.Layout += (_, _) => PositionWidgetEditButton();
        _dashboard.VisibleChanged += (_, _) => PositionWidgetEditButton();
        _arrangeHome.LocationChanged += (_, _) => { if (_dashboard.Visible) PositionWidgetEditButton(); };
        _homeEditor = new HomeScreenEditor(_mainSurface, _dashboard, () => _context.Appearance, ApplyHomePreview,
            preferences =>
            {
                try { _context.SetAppearance(preferences); return true; }
                catch (Exception error) { ReportError("home_layout_save_failed", error); return false; }
            });
        _homeEditor.EditingChanged += () =>
        {
            _arrangeHome.Emphasized = _homeEditor.Editing;
            _arrangeHome.AccessibleDescription = _homeEditor.Editing ? "Done saves your Home layout; Escape cancels." : "Rearrange the widgets in the Home panel.";
        };
        _dashboard.VisibleChanged += (_, _) => { if (!_dashboard.Visible && _homeEditor.Editing) _homeEditor.Finish(true); };
        Resize += (_, _) => _homeEditor.RefreshVisibility();
        VisibleChanged += (_, _) => _homeEditor.RefreshVisibility();
    }
    private void PositionWidgetEditButton()
    {
        if (!_dashboard.Visible) return;
        _arrangeHome.AutoSize = false;
        _arrangeHome.MinimumSize = Size.Empty;
        var size = UiScale.Px(34, 28);
        _arrangeHome.Size = new Size(size, size);
        _arrangeHome.Margin = new Padding(0, Math.Max(0, (_capturePopoutButton.Height - size) / 2), UiScale.Px(6, 4), 0);
        if (_homeEditor is not null && _arrangeHome.IsHandleCreated && _mainSurface.IsHandleCreated)
            _homeEditor.PositionAddButton(_mainSurface.RectangleToClient(_arrangeHome.RectangleToScreen(_arrangeHome.ClientRectangle)));
    }
    private void ApplyHomePreview(AppearancePreferences preferences)
    {
        _dashboard.Configure(preferences);
    }
    internal void ShowLatestClipWindow()
    {
        if (_latestWindow is not null)
        { if (_latestWindow.WindowState == FormWindowState.Minimized) _latestWindow.WindowState = FormWindowState.Normal; _latestWindow.Activate(); return; }
        var window = _latestWindow = new LatestClipWindow(_context.ClipsDirectory, _context.ReportUiError);
        window.EditRequested += clip => { _context.ShowWindow(); OpenClip(clip); };
        window.FormClosed += (_, _) => _latestWindow = null;
        window.Show();
    }
}
