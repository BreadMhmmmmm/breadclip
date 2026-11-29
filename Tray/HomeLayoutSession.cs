namespace InstantReplay.Tray;

internal sealed class HomeLayoutSession(AppearancePreferences original)
{
    internal AppearancePreferences Original { get; } = original;
    internal AppearancePreferences Draft { get; private set; } = original;
    internal void Update(AppearancePreferences value) => Draft = value.Validate();
    // Merge only Home fields: a theme or recording preference changed during an edit must survive Done/Escape.
    internal AppearancePreferences Merge(AppearancePreferences current, bool cancel = false) => current with
    { Home = (cancel ? Original : Draft).Home, HomeScreen = (cancel ? Original : Draft).HomeScreen };
    internal void MoveWidget(HomeWidget source, HomeWidget target, bool after)
    {
        if (source == target) return;
        var order = Draft.Home.ToList();
        var item = order.Single(row => row.Widget == source); order.Remove(item);
        order.Insert(order.FindIndex(row => row.Widget == target) + (after ? 1 : 0), item);
        Update(Draft with { Home = order.ToArray(), HomeScreen = Draft.HomeScreen with { Interactive = true } });
    }
}
