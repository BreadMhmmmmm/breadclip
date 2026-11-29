namespace InstantReplay.Tray;

// Compact native, keyboard-accessible choices using the application's sliding selection.
internal sealed class CompressionChoices : GlassPanel
{
    private readonly NavigationSidebar _choices=new(horizontal:true){Dock=DockStyle.Fill,Segmented=true};
    private readonly Font _choiceFont=new(UiFonts.Family,8.5f,FontStyle.Bold);
    private object[] _items=[];
    private int _selectedIndex=-1;
    internal IReadOnlyList<object> Items=>_items;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<object,string> FormatItem {get;set;}=item=>item.ToString()??"";
    internal Func<int, Action<Graphics, Rectangle, Color>?>? TrailingIcon;
    internal Color? AccentTint;
    private bool _keepSelectedReadable;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool KeepSelectedReadable
    {
        get => _keepSelectedReadable;
        set { _keepSelectedReadable = value; UpdateSelectedAppearance(); }
    }
    private void UpdateSelectedAppearance()
    {
        for (var i = 0; i < _choices.Controls.Count; i++)
        {
            var button = (RoundedButton)_choices.Controls[i];
            button.StableDisabledAppearance = _keepSelectedReadable && i == _selectedIndex;
            button.Invalidate();
        }
    }
    internal event EventHandler? SelectedIndexChanged;
    internal event EventHandler? SelectionCommitted;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int SelectedIndex
    {
        get=>_selectedIndex;
        set
        {
            if(value<-1||value>=_items.Length)throw new ArgumentOutOfRangeException(nameof(value));
            if(_selectedIndex==value)return;
            _selectedIndex=value;
            UpdateSelectedAppearance();
            if(value>=0)_choices.Select(_choices.Controls[value]);else _choices.ClearSelection();
            SelectedIndexChanged?.Invoke(this,EventArgs.Empty);
        }
    }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal object? SelectedItem
    {
        get=>_selectedIndex<0?null:_items[_selectedIndex];
        set=>SelectedIndex=Array.IndexOf(_items,value);
    }
    internal CompressionChoices(){Controls.Add(_choices);}
    protected override void Dispose(bool disposing){if(disposing)_choiceFont.Dispose();base.Dispose(disposing);}
    internal void SetOptions(IEnumerable<object> items)
    {
        _selectedIndex=-1;
        _items=items.ToArray();
        foreach(var control in _choices.Controls.Cast<Control>().ToArray())control.Dispose();
        _choices.ClearSelection();
        for(var i=0;i<_items.Length;i++)
        {
            var index=i;
            var button=new RoundedButton(FormatItem(_items[i]))
            {
                AccentTint=AccentTint,NavigationStyle=true,AutoSize=false,MinimumSize=Size.Empty,
                Font=_choiceFont,AccessibleName=FormatItem(_items[i])
            };
            button.TrailingIconPainter = TrailingIcon?.Invoke(index);
            button.Click+=(_,_)=>{SelectedIndex=index;SelectionCommitted?.Invoke(this,EventArgs.Empty);};
            _choices.Controls.Add(button);
        }
        WindowTheme.Apply(this);_choices.PerformLayout();
    }
}
