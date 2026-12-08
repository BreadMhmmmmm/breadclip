namespace InstantReplay.Tray;

internal sealed partial class DashboardView
{
    private AppearancePreferences _appearance = new();
    private bool _arrangingHome;
    private readonly RoundedButton _emptyReset = new("Restore Home widgets") { Name = "RestoreHomeWidgets", Visible = false };
    internal event Action<AppearancePreferences>? LayoutChanged;
    internal bool ArrangingHome => _arrangingHome;
    private bool StudioHome => HomeLayoutPlan.IsStudio(_appearance.Home) || _appearance.HomeScreen.Interactive;
    private readonly Dictionary<HomeWidget, Control> _homeWidgetControls = [];
    internal Control HomeClips => _clips;
    internal Control HomeWidgets => _widgetColumn;
    internal Control HomeWidgetControl(HomeWidget widget) => Widget(widget);
    private Control Widget(HomeWidget widget) => _homeWidgetControls[widget];
    private float WidgetDensity(HomeWidget widget, float density) => density * (_appearance.Home.Single(item => item.Widget == widget).Size == HomeWidgetSize.Compact ? .86f : 1f);
    private void BuildCustomisation()
    {
        _emptyReset.Click += (_, _) => LayoutChanged?.Invoke(HomeWidgetRegistry.Defaults(_appearance));
        _grid.Controls.Add(_emptyReset);
    }
    internal void Configure(AppearancePreferences appearance)
    {
        _appearance = appearance;
        if (_storage.Parent != _cpu) _cpu.Controls.Add(_storage);
        _storage.SurfaceOwner = _cpu; _utility.Visible = false;
        _clips.FlatSurface = StudioHome; _cpu.FlatSurface = false; _cpu.SummaryOnly = true;
        _storage.CanvasColor = null; _savedClips.FlatDashboard = StudioHome;
        foreach (var action in new[] { _changeFolder, _storage, _performancePopout })
        { action.Borderless = false; action.RaisedSurface = true; action.CornerRadius = 6; }
        _devices.HomeInline = StudioHome;
        foreach (var item in appearance.Home.Where(item => item.Widget != HomeWidget.Latest)) Widget(item.Widget).Visible = item.Visible;
        if (!appearance.Home.Single(item => item.Widget == HomeWidget.Clips).Visible) _savedClips.ReleaseThumbnails();
        PerformLayout();
    }
    internal void SetArranging(bool arranging) { _arrangingHome = arranging; Configure(_appearance); }
    private void LayoutCustomActions()
    {
        _storage.Visible = _appearance.Home.Single(item => item.Widget == HomeWidget.System).Visible;
        _storage.BringToFront();
    }
    private void LayoutCustomHome(LayoutEventArgs args)
    {
        _layingOut = true;
        try
        {
            if (StudioHome && HomeLayoutPlan.SupportsColumns(StudioReferenceWidth, PreferredHomeDensity))
            {
                LayoutWidgetColumn(args);
                return;
            }
            _widgetColumn.Visible = false;
            _cpu.SummaryDensity=WidgetDensity(HomeWidget.System,1);_specs.SetDensity(WidgetDensity(HomeWidget.Specs,1));_specs.SetMeasurementWidth(0);_devices.SetDensity(WidgetDensity(HomeWidget.Audio,1));_savedClips.SetDashboardReferenceWidth(0);
            foreach (var card in HomeWidgetRegistry.All.Select(item => Widget(item.Id)))
                if (card.Parent != _grid) _grid.Controls.Add(card);
            AutoScroll = true;
            var offset = 0;
            var width=Math.Max(300,ClientSize.Width+(VerticalScroll.Visible?SystemInformation.VerticalScrollBarWidth:0));
            var available=ClientSize.Height+(HorizontalScroll.Visible?SystemInformation.HorizontalScrollBarHeight:0)-offset;
            var plan=HomeLayoutPlan.Screen(_appearance.Home,width,available,SystemSpecsCard.CardHeight,1,width,_appearance.HomeScreen);
            var specsHeight=plan.Cards.TryGetValue(HomeWidget.Specs,out var specsBox)
                ? _specs.HeightForWidth(specsBox.Width) : SystemSpecsCard.CardHeight;
            plan=HomeLayoutPlan.Screen(_appearance.Home,width,available,specsHeight,1,width,_appearance.HomeScreen);
            if(plan.Height>available)
            {
                width=Math.Max(300,width-SystemInformation.VerticalScrollBarWidth);
                plan=HomeLayoutPlan.Screen(_appearance.Home,width,available,specsHeight,1,width,_appearance.HomeScreen);
                if(plan.Cards.TryGetValue(HomeWidget.Specs,out specsBox)) specsHeight=_specs.HeightForWidth(specsBox.Width);
                plan=HomeLayoutPlan.Screen(_appearance.Home,width,available,specsHeight,1,width,_appearance.HomeScreen);
            }
            AutoScrollMinSize = new Size(0, plan.Height + offset); _grid.SetBounds(AutoScrollPosition.X, AutoScrollPosition.Y + offset, width, plan.Height);
            foreach (var card in plan.Cards)
            {
                var box = card.Value;
                if (StudioHome && card.Key == HomeWidget.Clips)
                    box.Height = Math.Min(box.Height, Math.Max(430, available - 20));
                Widget(card.Key).Bounds = box;
            }
            _emptyReset.Visible = plan.Cards.Count == 0; _emptyReset.SetBounds(24, 24, 220, 44);
            _savedClips.SetDashboardLayout(_savedClipCount<=6&&!StudioHome);

            LayoutRecentActions();
            base.OnLayout(args);
            _grid.Location=new(AutoScrollPosition.X,AutoScrollPosition.Y+offset);
        }
        finally { _layingOut = false; }
    }

    private int StudioReferenceWidth => Math.Max(300, ClientSize.Width - Math.Max(0, UiScale.SidebarExpandedWidth - (FindForm() is RecorderWindow owner ? owner.SidebarLayoutWidth : UiScale.SidebarExpandedWidth)));
    private float PreferredHomeDensity
    {
        get
        {
            var dpi = Math.Max(1f, UiScale.DpiScale);
            var density = HomeLayoutPlan.DensityForWidth((int)Math.Round(Math.Max(1, (FindForm()?.ClientSize.Width ?? ClientSize.Width) / dpi - 80))) * dpi;
            return Math.Min(density, Math.Clamp(UiScale.LayoutScale, .68f, 1.35f));
        }
    }

    private void LayoutWidgetColumn(LayoutEventArgs args)
    {
        AutoScroll = false; AutoScrollMinSize = Size.Empty;
        _grid.SetBounds(0, 0, ClientSize.Width, ClientSize.Height);
        var dpiScale = Math.Max(1f, UiScale.DpiScale);
        var preferredDensity = PreferredHomeDensity;
        // The independently scrolling Home rail keeps 1080p widgets 25%+ larger and readable instead of crushing them to fit without scroll.
        var is1080pHome = UiScale.Mode == UiDensityMode.Automatic &&
            UiScale.LogicalViewport.Width >= 1500 &&
            UiScale.LogicalViewport.Height is >= 900 and < 1200;
        if (is1080pHome)
            preferredDensity = Math.Max(preferredDensity, 0.96f * dpiScale);

        var stableWidth = StudioReferenceWidth;
        var reference = HomeLayoutPlan.Screen(_appearance.Home, stableWidth, ClientSize.Height, SystemSpecsCard.CardHeight, preferredDensity, stableWidth, _appearance.HomeScreen);
        _savedClips.SetDashboardReferenceWidth(reference.Cards.TryGetValue(HomeWidget.Clips, out var clipReference) ? clipReference.Width : 0);
        _specs.SetMeasurementWidth(reference.Cards.TryGetValue(HomeWidget.Specs, out var specsReference) ? Math.Max(1, specsReference.Width - UiScale.Px(72, 48)) : 0);
        var fitWidgets = (DeviceDpi > 96 || FindForm()?.WindowState == FormWindowState.Maximized || UiScale.Scale < 0.99f || ClientSize.Height >= UiScale.Px(780, 560)) &&
            HomeLayoutPlan.HasStudioWidgets(_appearance.Home) && ClientSize.Width >= 760;
        var nominalHeight = DashboardTile.SummaryHeight + AudioDevicesCard.InlineHeight;
        var minDensity = is1080pHome ? preferredDensity : Math.Min(preferredDensity, 0.58f * dpiScale);
        var density = fitWidgets ? Math.Clamp((ClientSize.Height - HomeLayoutPlan.SpecsPreviewHeight - UiScale.Px(34, 22)) / (float)nominalHeight, minDensity, preferredDensity) : preferredDensity;
        HomeLayoutPlan plan;
        while (true)
        {
            var specsDensity = WidgetDensity(HomeWidget.Specs, density);
            plan = HomeLayoutPlan.Screen(_appearance.Home, ClientSize.Width, ClientSize.Height, (int)Math.Ceiling(SystemSpecsCard.CardHeight * density), density, stableWidth, _appearance.HomeScreen);
            if (plan.Cards.TryGetValue(HomeWidget.Specs, out var specsBox))
                plan = HomeLayoutPlan.Screen(_appearance.Home, ClientSize.Width, ClientSize.Height, _specs.HeightForWidth(specsBox.Width, specsDensity), density, stableWidth, _appearance.HomeScreen);
            var bottom = fitWidgets ? plan.Cards.Where(pair => HomeWidgetRegistry.IsWidget(pair.Key)).Min(pair => pair.Value.Top)
                + plan.Cards[HomeWidget.System].Height + plan.Cards[HomeWidget.Audio].Height
                + Math.Max(8, (int)Math.Round(8 * density)) : 0;
            if (!fitWidgets || bottom <= ClientSize.Height - HomeLayoutPlan.SpecsPreviewHeight - 8 || density <= minDensity) break;
            density = Math.Max(minDensity, density - 0.03f);
        }
        _specs.SetDensity(WidgetDensity(HomeWidget.Specs, density));
        _cpu.SummaryDensity=WidgetDensity(HomeWidget.System,density);
        _devices.SetDensity(WidgetDensity(HomeWidget.Audio,density));
        if (plan.Cards.TryGetValue(HomeWidget.Clips, out var clips))
            _clips.SetBounds(clips.X, clips.Y, clips.Width, Math.Max(1, ClientSize.Height - clips.Y));
        var widgetCards = plan.Cards.Where(pair => HomeWidgetRegistry.IsWidget(pair.Key)).ToArray();
        if (widgetCards.Length == 0) { _widgetColumn.Visible = false; _emptyReset.Visible = false; LayoutRecentActions(); base.OnLayout(args); return; }

        var audioMinH = _devices.RequiredInlineHeight();
        var audioIndex = Array.FindIndex(widgetCards, pair => pair.Key == HomeWidget.Audio);
        if (audioIndex >= 0 && widgetCards[audioIndex].Value.Height < audioMinH)
        {
            var audioOrig = widgetCards[audioIndex].Value;
            var delta = audioMinH - audioOrig.Height;
            for (var i = 0; i < widgetCards.Length; i++)
            {
                var pair = widgetCards[i];
                if (pair.Key == HomeWidget.Audio)
                    widgetCards[i] = new(pair.Key, new(pair.Value.X, pair.Value.Y, pair.Value.Width, audioMinH));
                else if (pair.Value.Top >= audioOrig.Bottom)
                    widgetCards[i] = new(pair.Key, new(pair.Value.X, pair.Value.Y + delta, pair.Value.Width, pair.Value.Height));
            }
        }

        var columnLeft = widgetCards.Min(pair => pair.Value.Left); var columnTop = widgetCards.Min(pair => pair.Value.Top);
        _widgetColumn.SetBounds(columnLeft, columnTop, widgetCards.Max(pair => pair.Value.Right) - columnLeft,
            Math.Max(1, ClientSize.Height - columnTop));
        foreach (var card in HomeWidgetRegistry.All.Select(item => Widget(item.Id)))
            if (card.Parent != _widgetColumn.Content) _widgetColumn.Content.Controls.Add(card);
        _widgetColumn.Visible = true;
        var contentHeight = widgetCards.Max(pair => pair.Value.Bottom) - columnTop + 16;
        _widgetColumn.SetContentHeight(contentHeight);
        var width = _widgetColumn.ContentWidth;
        foreach (var card in widgetCards)
        {
            var box = card.Value;
            var target = Widget(card.Key);
            target.SetBounds(box.X - columnLeft, box.Y - columnTop, width, box.Height);
        }
        _emptyReset.Visible = false;
        _savedClips.SetDashboardLayout(false);
        LayoutRecentActions();
        base.OnLayout(args);
    }
}


