namespace InstantReplay.Tray;

internal sealed record HomeLayoutPlan(int Height, IReadOnlyDictionary<HomeWidget, Rectangle> Cards)
{
    internal const int SpecsPreviewHeight = 104;
    internal static bool SupportsColumns(int width, float density) => width >= Math.Max(760, (int)Math.Ceiling(640 * density));
    internal static float DensityForWidth(int width)=>width<1240?.82f:width<1700?.92f:1f;
    private static HomeLayoutPlan Studio(int width,int available,int specsHeight,float density,int referenceWidth)
    {
        var cards=new Dictionary<HomeWidget,Rectangle>();
        if(width>=760)
        {
            var gap=(int)Math.Round(32*density);var right=Math.Clamp((int)((Math.Min(width,referenceWidth)-gap)*.36),(int)(340*density),(int)(520*density));var left=width-gap-right;
            var audio=(int)Math.Ceiling(AudioDevicesCard.InlineHeight*density);var systemHeight=(int)Math.Ceiling(DashboardTile.SummaryHeight*density);
            var topPad = density <= 1.0f ? 12 : (int)Math.Round(12 * density);
            var widgetTop = topPad + UiScale.Px(14, 9);
            var rowGap = density <= 1.0f ? 8 : Math.Max(8, (int)Math.Round(8 * density));
            var studioAudioTop = widgetTop + systemHeight + rowGap;
            // Grow Audio a little so Specs peeks in as a scroll hint. In a tall window
            // Specs takes the room instead of leaving gaps between the audio controls.
            if (available < studioAudioTop + audio + rowGap + specsHeight)
                audio = Math.Clamp(available - studioAudioTop - rowGap - SpecsPreviewHeight, audio, audio * 5 / 4);
            var studioSpecsTop = studioAudioTop + audio + rowGap;
            var height = Math.Max(available, widgetTop + systemHeight + rowGap + specsHeight + rowGap + audio + (density <= 1.0f ? 16 : (int)Math.Round(16 * density)));
            cards[HomeWidget.Clips]=new(0,topPad,left,height-topPad);
            cards[HomeWidget.System]=new(left+gap,widgetTop,right,systemHeight);
            cards[HomeWidget.Specs]=new(left+gap,studioSpecsTop,right,specsHeight);
            cards[HomeWidget.Audio]=new(left+gap,studioAudioTop,right,audio);
            return new(height,cards);
        }
        var clips=Math.Max(360,available-260);cards[HomeWidget.Clips]=new(0,0,width,clips);
        var systemTop=clips+20;var audioTop=systemTop+DashboardTile.SummaryHeight+16;var specsTop=audioTop+AudioDevicesCard.InlineHeight+16;
        cards[HomeWidget.System]=new(0,systemTop,width,DashboardTile.SummaryHeight);
        cards[HomeWidget.Specs]=new(0,specsTop,width,specsHeight);
        cards[HomeWidget.Audio]=new(0,audioTop,width,AudioDevicesCard.InlineHeight);
        return new(specsTop+specsHeight,cards);
    }
    internal static bool IsStudio(WidgetLayout[] home) => home.Where(item=>item.Widget!=HomeWidget.Latest)
        .SequenceEqual(new AppearancePreferences().Home.Where(item=>item.Widget!=HomeWidget.Latest));
    internal static HomeLayoutPlan Screen(WidgetLayout[] home, int width, int available, int specsHeight, float density, int referenceWidth, HomeScreenLayout screen)
    {
        if (!screen.Interactive && !IsStudio(home))
            return Build(home, width, available, specsHeight, density, referenceWidth);
        if (IsStudio(home) && (width < 760 || SupportsColumns(width, density)))
            return Studio(width, available, specsHeight, density, referenceWidth);
        if (HasStudioWidgets(home) && (width < 760 || SupportsColumns(width, density)))
        {
            var plan = Studio(width, available, specsHeight, density, referenceWidth);
            var cardsInOrder = new Dictionary<HomeWidget, Rectangle>(plan.Cards);
            var first = cardsInOrder[HomeWidget.System];
            var spacing = cardsInOrder[HomeWidget.Audio].Top - first.Bottom;
            var top = first.Top;
            foreach (var item in home.Where(item => HomeWidgetRegistry.IsWidget(item.Widget)))
            {
                var bounds = cardsInOrder[item.Widget];
                bounds.Y = top;
                cardsInOrder[item.Widget] = bounds;
                top = bounds.Bottom + spacing;
            }
            return new(plan.Height, cardsInOrder);
        }
        var cards = new Dictionary<HomeWidget, Rectangle>();
        var widgets = home.Where(item => item.Visible && HomeWidgetRegistry.IsWidget(item.Widget)).ToArray();
        var showClips = home.Single(item => item.Widget == HomeWidget.Clips).Visible;
        var gap = Math.Max(8, (int)Math.Round(24 * density));
        var wide = SupportsColumns(width, density);
        var columnWidth = !showClips || !wide ? width : Math.Clamp((int)(Math.Min(width, referenceWidth) * .36), (int)(300 * density), (int)(520 * density));
        var columnX = !wide || !showClips ? 0 : width - columnWidth;
        var y = 12 + UiScale.Px(14, 9);
        if (showClips)
        {
            var clipWidth = wide && widgets.Length > 0 ? width - columnWidth - gap : width;
            cards[HomeWidget.Clips] = new(0, 12, clipWidth, Math.Max(1, available - 12));
            if (!wide) y = available + gap;
        }
        foreach (var item in widgets)
        {
            var standard = HomeWidgetRegistry.Get(item.Widget).StandardHeight;
            var height = (int)Math.Ceiling(HomeWidgetRegistry.Get(item.Widget).Height(standard, item.Size) * density);
            if (item.Widget == HomeWidget.Specs) height = Math.Max(specsHeight, height);
            cards[item.Widget] = new(columnX, y, columnWidth, height);
            y += height + 8;
        }
        return new(Math.Max(available, y), cards);
    }
    internal static bool HasStudioWidgets(WidgetLayout[] home) => home.Where(item => item.Widget != HomeWidget.Latest)
        .OrderBy(item => item.Widget).SequenceEqual(new AppearancePreferences().Home.Where(item => item.Widget != HomeWidget.Latest).OrderBy(item => item.Widget));
    internal static HomeLayoutPlan Build(WidgetLayout[] home, int width, int availableHeight, int specsHeight = -1,float? density=null,int studioReferenceWidth=int.MaxValue)
    {
        var scale=density??DensityForWidth(width);
        if(specsHeight<0)specsHeight=IsStudio(home)?(int)Math.Ceiling(SystemSpecsCard.CardHeight*scale):SystemSpecsCard.CardHeight;
        if(IsStudio(home))return Studio(width,availableHeight,specsHeight,scale,studioReferenceWidth);
        const int gap = 16; var visible = home.Where(item => item.Visible && item.Widget!=HomeWidget.Latest).ToArray(); var rows = new List<WidgetLayout[]>();
        for (var i = 0; i < visible.Length; i++)
        { if (width >= 1100 && !visible[i].Wide && i + 1 < visible.Length && !visible[i + 1].Wide) rows.Add([visible[i], visible[++i]]); else rows.Add([visible[i]]); }
        int Minimum(HomeWidget widget) => widget switch { HomeWidget.Clips => width < 1100 ? 430 : 320, HomeWidget.Latest => width < 1100 ? 112 : 300, HomeWidget.System => DashboardTile.SummaryHeight, HomeWidget.Specs => specsHeight, _ => AudioDevicesCard.HomeHeight };
        var heights = rows.Select(row => row.Max(item => Minimum(item.Widget))).ToArray();
        var height = Math.Max(availableHeight, heights.Sum() + Math.Max(0, rows.Count - 1) * gap);
        var spare = height - heights.Sum() - Math.Max(0, rows.Count - 1) * gap;
        var grow = rows.FindIndex(row => row.Any(item => item.Widget == HomeWidget.Clips));
        if (grow < 0 && rows.Count>0) grow=0;
        if (grow >= 0) heights[grow] += spare;
        var cards = new Dictionary<HomeWidget, Rectangle>(); var y = 0;
        foreach (var (row, index) in rows.Select((row, index) => (row, index)))
        {
            double Weight(HomeWidget widget) => widget switch { HomeWidget.Clips => 2, HomeWidget.System => 1.6, HomeWidget.Specs => 1.4, HomeWidget.Audio => 1.2, _ => 1 };
            var first = row.Length == 1 ? width : (int)((width - gap) * Weight(row[0].Widget) / row.Sum(item => Weight(item.Widget)));
            for (var i = 0; i < row.Length; i++) cards[row[i].Widget] = new(i == 0 ? 0 : first + gap, y, i == 0 ? first : width - first - gap, heights[index]);
            y += heights[index] + gap;
        }
        return new(height, cards);
    }
}
