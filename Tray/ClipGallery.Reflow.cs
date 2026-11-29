namespace InstantReplay.Tray;

internal sealed partial class ClipGallery
{
    private readonly UiMotion _reflowMotion = new();
    private Rectangle[]? _reflowFrom;
    private DateHeading[] _reflowOldHeadings = [];
    private double _reflowProgress = 1;
    private bool _reflowFromList, _reflowToList;
    private int _morphPrewarmCursor;
    internal bool Reflowing => _reflowMotion.Running;
    private bool ReflowMorphingMode => Reflowing && _reflowFromList != _reflowToList;
    private void StartReflow(Rectangle[] before, int scroll, DateHeading[] headings, bool fromList = false)
    {
        if (!UiMotion.Enabled || !Visible || before.Length != _cardLayout.Length || before.Length == 0) return;
        var offset = _scrollOffset - scroll;
        _reflowFromList = fromList;
        _reflowToList = ListMode;
        _reflowFrom = before.Select(r => { r.Offset(0, offset); return r; }).ToArray();
        _reflowOldHeadings = headings.Select(h => h with { Bounds = new(h.Bounds.X, h.Bounds.Y + offset, h.Bounds.Width, h.Bounds.Height) }).ToArray();
        _morphPrewarmCursor = 0;
        // Pre-warm visible destination surfaces before starting the clock so frame 0 begins
        // cleanly at t=0 without a cold-start rasterization hitch mid-animation.
        if (_reflowFromList == _reflowToList) PrewarmVisibleCards(_reflowToList, maxCount: 16);
        else PrewarmVisiblePosters();
        _reflowMotion.Start(420, t =>
        {
            _reflowProgress = t;
            if (_reflowFromList != _reflowToList && t < 0.32) PrewarmNextMorphCards(2);
            Invalidate();
        }, StopReflow, MotionTokens.PageGlideEase, interactive: true, highRefresh: true);
    }
    private Rectangle ReflowBounds(int index)
    {
        var to = _cardLayout[index];
        if (_reflowFrom is null || index >= _reflowFrom.Length) return to;
        var from = _reflowFrom[index];
        int Mix(int a, int b) => (int)Math.Round(a + (b - a) * _reflowProgress);
        return new(Mix(from.X,to.X),Mix(from.Y,to.Y),Mix(from.Width,to.Width),Mix(from.Height,to.Height));
    }
    private IEnumerable<(DateHeading Heading, Rectangle Bounds, double Opacity)> ReflowHeadings()
    {
        if (_reflowFrom is null) return _dateHeadings.Select(h => (h,h.Bounds,1d));
        // Headings enter/leave the space opened by their first card; the cards
        // themselves always travel between their old and new grid positions.
        var entering = GroupByDate || GroupByGame;
        return (entering ? _dateHeadings : _reflowOldHeadings.AsEnumerable()).Select(h =>
        {
            var index = h.FirstIndex;
            var bounds = h.Bounds;
            if (index >= 0) bounds.Y = ReflowBounds(index).Top - bounds.Height -
                (h.Game is not null ? 14 * DeviceDpi / 96 : 0);
            return (h,bounds,entering ? _reflowProgress : 1 - _reflowProgress);
        });
    }
    private void StopReflow()
    { _reflowMotion.Stop(); _reflowFrom = null; _reflowOldHeadings = []; _reflowProgress = 1; Invalidate(); }
}
