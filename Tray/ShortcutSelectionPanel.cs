using InstantReplay.Poc.Platform;
namespace InstantReplay.Tray;

internal sealed class ShortcutSelectionPanel : UserControl
{
    private readonly ShortcutInput _input=new(){ReadOnly=true,Height=40,Dock=DockStyle.Fill,AccessibleName="Replay shortcut"};
    private readonly GlassLabel _message=new(){AutoSize=true,MaximumSize=new(360,0)};
    private readonly RoundedButton _save=new("Save shortcut",true){Name="ApplyReplayShortcut"};
    private ReplayShortcut _candidate;
    internal event Action? Applied,Cancelled;
    internal ShortcutSelectionPanel(TrayApplicationContext context)
    {
        Name="ReplayShortcutPicker";Size=new(420,300);AutoScaleMode=AutoScaleMode.Dpi;_candidate=context.Shortcut;_input.Text=_candidate.Name;
        var body=new SmoothPanel{Dock=DockStyle.Fill,Padding=Padding.Empty};var stack=new SectionStack{Padding=Padding.Empty};var section=new FormSection("Replay shortcut"){Margin=Padding.Empty,BlendSurroundWithParent=true,DrawSurface=false};
        section.Full(_input);section.Note("Press any key, including Home or F keys, alone or with modifiers. Alt+S is the default.");section.Full(_message);
        var actions=new GlassFlow{Dock=DockStyle.Fill,Height=44,WrapContents=false};var reset=new RoundedButton("Use Alt+S");var cancel=new RoundedButton("Cancel");
        actions.Controls.AddRange([_save,reset,cancel]);section.Full(actions);stack.Controls.Add(section);body.Controls.Add(stack);Controls.Add(body);
        reset.Click+=(_,_)=>{_candidate=ReplayShortcut.Default;_input.Text=_candidate.Name;_message.Text="";_save.Enabled=true;};cancel.Click+=(_,_)=>Cancelled?.Invoke();
        _input.BindingChanged+=binding=>
        {
            try{_candidate=binding.Validate();_input.Text=_candidate.Name;_message.Text="";_save.Enabled=true;}
            catch(ArgumentException error){_message.Text=error.Message;_save.Enabled=false;}
        };
        _save.Click+=async(_,_)=>
        {
            _save.Enabled=reset.Enabled=cancel.Enabled=_input.Enabled=false;
            try
            {
                if(await context.ChangeShortcutAsync(_candidate))Applied?.Invoke();
                else _message.Text="Shortcut unavailable. Your current shortcut is unchanged.";
            }
            catch(Exception error){context.ReportUiError("shortcut_change_failed",error);_message.Text="Could not change the shortcut. Try again.";}
            finally{if(!IsDisposed)_save.Enabled=reset.Enabled=cancel.Enabled=_input.Enabled=true;}
        };
        WindowTheme.Apply(this);BackColor=body.BackColor=stack.BackColor=WindowTheme.Surface;
        VisibleChanged+=(_,_)=>{if(Visible&&IsHandleCreated)BeginInvoke(()=>{if(!IsDisposed)_input.Focus();});};
    }
}
