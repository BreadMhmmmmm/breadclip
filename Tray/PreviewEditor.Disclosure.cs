namespace InstantReplay.Tray;

internal sealed partial class PreviewEditor
{
    private Task AnimateToolGroupAsync(FlowLayoutPanel column,EditorToolGroup card,bool expanded)
        =>AnimateToolLayoutAsync(column,()=>card.SetExpanded(expanded,animate:false));

    private async Task AnimateToolLayoutAsync(FlowLayoutPanel column,Action change,Action? motionStarted=null)
    {
        if(IsDisposed||Busy)return;
        var controls=new List<(Control Control,EditorToolGroup? Parent)>();
        void Collect(Control control,EditorToolGroup? parent)
        {
            if(control is EditorToolPair||control.Controls.Count==1&&control.Controls[0] is NavigationSidebar)
            {
                foreach(Control child in control.Controls)Collect(child,parent);
                return;
            }
            controls.Add((control,parent));
            if(control is EditorToolGroup group)
                foreach(var child in group.BodyControls)Collect(child,group);
        }
        foreach(Control control in column.Controls)Collect(control,null);
        var keys=controls.Select((entry,index)=>(entry.Control,Key:string.IsNullOrEmpty(entry.Control.Name)?"tool-item-"+index:entry.Control.Name))
            .ToDictionary(entry=>entry.Control,entry=>entry.Key);
        Rectangle Bounds(Control control)
        {
            var bounds=_sectionContent.RectangleToClient(control.RectangleToScreen(control.ClientRectangle));
            if(!control.Visible)bounds.Height=0;
            return bounds;
        }
        var shown=_sectionMotion.ToolBounds;
        var before=controls.ToDictionary(entry=>entry.Control,entry=>shown?.GetValueOrDefault(keys[entry.Control])??Bounds(entry.Control));
        foreach(var edge in _sectionEdges)edge.SetMotionActive(true);
        try
        {
            var version=_sectionMotion.Prepare(_sectionContent,kind:NavigationMotion.Disclosure);
            change();_sectionContent.PerformLayout();
            var items=controls.Select(entry=>new ToolDisclosureItem(keys[entry.Control],before[entry.Control],Bounds(entry.Control),
                entry.Control is EditorToolGroup group?group.HeaderExtent:0,0,
                Card:entry.Control as EditorToolGroup,ParentKey:entry.Parent is {} parent?keys[parent]:null,Navigation:entry.Control as NavigationSidebar)).ToArray();
            await _sectionMotion.RevealAsync(_sectionContent,version,tools:items,motionStarted:motionStarted);
        }
        catch(Exception error)
        {
            _sectionMotion.Cancel();
            if(!IsDisposed)change();
            _context.ReportUiError("editor_tool_disclosure_failed",error);
        }
        finally
        {
            if(!IsDisposed)foreach(var edge in _sectionEdges)edge.SetMotionActive(false);
        }
    }
}
