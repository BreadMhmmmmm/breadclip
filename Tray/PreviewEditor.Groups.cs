namespace InstantReplay.Tray;

internal sealed partial class PreviewEditor
{
    private readonly Dictionary<string,EditorToolGroup> _toolGroups = [];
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
                "Source levels"=>("Audio sources","\uE9E9"),"Voice & mix protection"=>("Mix protection","\uE1D6"),
                "Sharing presets"=>("Sharing presets","\uE74E"),"File details"=>("File details","\uE946"),"Track options"=>("Track options","\uE9E9"),_=>(section.Key,"\uE8F2")
            };
            var open=cards.Count==0||section.Key=="Source levels"||column==_captionTools;
            var card=new EditorToolGroup(name,icon,section.Controls,open) { SectionTint=column==_audioTools?StudioAudio:StudioCaptions, Padding = new(14,8,14,10),Margin=new(0,0,0,20),ShowHeader=true };cards.Add(card);_toolGroups[section.Key]=card;
            card.AnimateWith(expanded=>AnimateToolGroupAsync(column,card,expanded));
            if(section.Key=="Trim & frame")foreach(var alias in new[]{"Trim","Magnify","Crop"})_toolGroups[alias]=card;
        }
        column.SuspendLayout();try{if(column==_captionTools&&cards.Count==2)column.Controls.Add(new EditorToolPair("CaptionSettingsAndTranscript",cards[0],cards[1]));else foreach(var card in cards)column.Controls.Add(card);}finally{column.ResumeLayout(true);}
    }
    internal void OpenTool(string title)
    {
        if(!_toolGroups.TryGetValue(title,out var card))return;
        ++_motionToolRequest;
        if(title is "Crop" or "Magnify" or "Trim")_preview.PickFocus=false;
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
    private Task OpenVisibleToolAsync(string title)
    {
        if(!_toolGroups.ContainsKey(title))return Task.CompletedTask;
        var column=new[]{_exportTools,_tools,_audioTools,_captionTools}[_section];
        // Expansion and scrolling share one disclosure, including its destination snapshot.
        return AnimateToolLayoutAsync(column,()=>OpenTool(title));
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
        }
    }
}
