namespace InstantReplay.Tray;

internal sealed partial class PreviewEditor
{
    private readonly Dictionary<string,EditorToolGroup> _toolGroups = [];
    // Which rail tool shows each card in the shared Video and Audio columns.
    private readonly Dictionary<Control,EditorTool> _toolOwners = [];
    private static EditorTool ToolFor(string title)=>title switch
    {
        "Crop" or "Magnify" or "Frame" or "Trim & frame" or "Precise framing"=>EditorTool.Crop,
        "Trim"=>EditorTool.Trim,"Zoom" or "Motion" or "Smoothing"=>EditorTool.Zoom,"Slow motion & speed"=>EditorTool.Speed,
        "Filters" or "Style" or "Filter controls"=>EditorTool.Filters,"Highlights" or "Trim around a marker"=>EditorTool.Highlights,
        "Master volume (%)" or "Source levels" or "Voice & mix protection"=>EditorTool.Audio,"Sound effects"=>EditorTool.Sounds,
        "Local AI captions" or "Transcript"=>EditorTool.Captions,_=>EditorTool.Export
    };
    // One quiet disclosure per tool holds its less common controls.
    private EditorToolGroup AdvancedGroup(FlowLayoutPanel column,string title,string glyph,IEnumerable<Control> controls)
    {
        var group=new EditorToolGroup(title,glyph,controls,false){FlatSection=true,Padding=new(0,4,0,4),Margin=new(0,10,0,0)};
        group.AnimateWith(expanded=>AnimateToolGroupAsync(column,group,expanded));
        return group;
    }
    private void GroupTools(FlowLayoutPanel column)
    {
        var sections=new List<(string Key,List<Control> Controls)>();string? key=null;
        foreach(var control in column.Controls.Cast<Control>().ToArray())
        {
            if(control is Label title&&title.Font.Bold){key=title.Text;sections.Add((key,[]));column.Controls.Remove(title);title.Dispose();}
            else if(key is not null)sections[^1].Controls.Add(control);
        }
        if(column==_tools)
        {
            BuildGuidedVideoTools(sections); return;
        }
        var cards=new List<EditorToolGroup>();
        foreach(var section in sections)
        {
            var (name,icon)=section.Key switch
            {
                "Trim & frame"=>("Trim & frame","\uE7A8"),"Zoom"=>("Zoom","\uE8A3"),"Slow motion & speed"=>("Speed","\uE917"),
                "Filters"=>("Filters","\uE71C"),"Highlights"=>("Highlights","\uE734"),"Master volume (%)"=>("Master volume","\uE767"),
                "Source levels"=>("Audio sources","\uE9E9"),"Voice & mix protection"=>("Voice and protection","\uE1D6"),
                "Sharing presets"=>("Sharing presets","\uE74E"),"File details"=>("File details","\uE946"),"Track options"=>("Track options","\uE9E9"),_=>(section.Key,"\uE8F2")
            };
            var advanced=section.Key is "Voice & mix protection" or "Transcript";
            var card=advanced?AdvancedGroup(column,name,icon,section.Controls)
                :new EditorToolGroup(name,icon,section.Controls,true){Bare=true,Padding=Padding.Empty,Margin=new(0,0,0,4)};
            cards.Add(card);_toolGroups[section.Key]=card;
        }
        column.SuspendLayout();
        try{if(column==_captionTools&&cards.Count==2){cards[0].AddControl(cards[1]);column.Controls.Add(cards[0]);}else foreach(var card in cards)column.Controls.Add(card);}
        finally{column.ResumeLayout(true);}
    }
    internal void OpenTool(string title)
    {
        if(!_toolGroups.TryGetValue(title,out var card))return;
        ++_motionToolRequest;
        var tool=ToolFor(title);_sectionTool[SectionOf(tool)]=tool;
        if(tool!=_tool&&SectionOf(tool)==_section)
        {
            if(_preparingTool){_requestedTool=tool;ApplyTool(tool);}else SettleTool(tool);
        }
        for(var ancestor=card.Parent;ancestor is not null;ancestor=ancestor.Parent)
            if(ancestor is EditorToolGroup group)group.SetExpanded(true,animate:false);
        card.SetExpanded(true,animate:false);
        if(title=="Magnify")_frameDetails?.SetExpanded(true,animate:false);
        for(var parent=card.Parent;parent is not null;parent=parent.Parent)
        {
            if(parent is not ScrollableControl {AutoScroll:true} scroll)continue;
            var top=scroll.PointToClient(card.PointToScreen(Point.Empty)).Y-scroll.AutoScrollPosition.Y;
            FloatingScrollSurface.UpdateScroll(scroll,()=>scroll.AutoScrollPosition=new Point(-scroll.AutoScrollPosition.X,Math.Max(0,top-8)));
            break;
        }
    }
    // Reserve the native scrollbar gutter so expanding a tool cannot resize every field.
    private static int ToolColumnWidth(Control viewport)=>Math.Max(180,viewport.Width-SystemInformation.VerticalScrollBarWidth-8);
    private void SizeToolColumn(FlowLayoutPanel column,int width)
    {
        column.MinimumSize = new(width,0); column.MaximumSize = new(width,0);
        foreach (Control control in column.Controls)
        {
            if (control is EditorToolGroup or EditorToolPair) control.Width = width;
            if(control==_voice)control.Width=width-8;
            if (control is Label label) label.MaximumSize = new(width-label.Margin.Horizontal,0);
        }
        if (column == _exportTools)
        {
            _sharingPreset.Width=width-8;
            SizeShareDock(Math.Max(1,width-8));
            _shareFooter.Width=width;
        }
    }
}
