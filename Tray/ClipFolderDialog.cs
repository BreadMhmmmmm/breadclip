namespace InstantReplay.Tray;

internal sealed class ClipFolderDialog : Form
{
    private readonly ComboBox _drives = new ModernComboBox { Dock = DockStyle.Top, AccessibleName = "Drive" };
    private readonly TextBox _path = new() { Dock = DockStyle.Top, AccessibleName = "Folder path" };
    private readonly ListBox _folders = new() { Dock = DockStyle.Fill, IntegralHeight = false, BorderStyle = BorderStyle.None, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 29, AccessibleName = "Subfolders" };
    private readonly GlassLabel _status = new() { Dock = DockStyle.Bottom, Height = 24 };
    private readonly RoundedButton _choose = new("Use this folder", true);
    private string _current = "";
    private bool _loading;
    internal string SelectedPath => _current;

    internal ClipFolderDialog(string initial)
    {
        Text = "Change clip folder location";
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        ShowInTaskbar = MinimizeBox = MaximizeBox = false;
        ClientSize = new(570, 440);
        Padding = new(18);

        var description = new GlassLabel { Text = "Choose where new Bread Clip recordings will be saved.", Dock = DockStyle.Top, Height = 32 };
        var actions = new GlassFlow { Dock = DockStyle.Bottom, Height = 45, FlowDirection = FlowDirection.RightToLeft };
        var cancel = new RoundedButton("Cancel") { DialogResult = DialogResult.Cancel };
        var up = new RoundedButton("Up one level");
        var go = new RoundedButton("Go to path");
        actions.Controls.AddRange([_choose, cancel, up, go]);
        Controls.AddRange([_folders, _status, actions, _path, _drives, description]);
        CancelButton = cancel;
        _drives.Items.AddRange(Directory.GetLogicalDrives());
        _drives.SelectedIndexChanged += (_, _) => { if (!_loading && _drives.SelectedItem is string root) Navigate(root); };
        _folders.DrawItem += DrawFolder;
        _folders.DoubleClick += (_, _) => OpenSelected();
        _folders.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; OpenSelected(); } };
        up.Click += (_, _) => { if (Directory.GetParent(_current) is { } parent) Navigate(parent.FullName); };
        go.Click += (_, _) => Navigate(_path.Text);
        _path.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Navigate(_path.Text); } };
        _choose.Click += (_, _) => { if (Navigate(_path.Text)) DialogResult = DialogResult.OK; };
        WindowTheme.Apply(this);
        _folders.BackColor = WindowTheme.Input;
        if (!Navigate(initial)) Navigate(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
    }

    private void DrawFolder(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _folders.Items.Count) return;
        var selected = (e.State & DrawItemState.Selected) != 0;
        using var fill = new SolidBrush(selected ? WindowTheme.HoverSurface : WindowTheme.Input);
        e.Graphics.FillRectangle(fill, e.Bounds);
        AppIcons.Draw(e.Graphics, "\uE8B7", new Rectangle(e.Bounds.X + 8, e.Bounds.Y + 5, 22, 20), WindowTheme.Accent);
        var label = new Rectangle(e.Bounds.X + 38, e.Bounds.Y, Math.Max(1, e.Bounds.Width - 42), e.Bounds.Height);
        WindowTheme.DrawText(e.Graphics, _folders.Items[e.Index]?.ToString() ?? "", Font, label, WindowTheme.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private void OpenSelected()
    {
        if (_folders.SelectedItem is string name) Navigate(Path.Combine(_current, name));
    }

    private bool Navigate(string path)
    {
        try
        {
            if (!Path.IsPathFullyQualified(path.Trim())) throw new ArgumentException();
            var full = Path.GetFullPath(path.Trim());
            var folders = Directory.EnumerateDirectories(full)
                .Select(directory => (object)Path.GetFileName(directory))
                .OrderBy(name => name.ToString(), StringComparer.CurrentCultureIgnoreCase).ToArray();
            _current = full;
            _path.Text = full;
            _loading = true;
            try { _drives.SelectedItem = Path.GetPathRoot(full); }
            finally { _loading = false; }
            _folders.BeginUpdate();
            try { _folders.Items.Clear(); _folders.Items.AddRange(folders); }
            finally { _folders.EndUpdate(); }
            _status.Text = folders.Length == 0 ? "This folder has no subfolders." : "";
            _choose.Enabled = true;
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _status.Text = "This folder couldn't be opened. Choose another location.";
            return false;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WindowTheme.DarkTitleBar(this);
    }
}
