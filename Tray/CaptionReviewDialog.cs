namespace InstantReplay.Tray;

internal sealed class CaptionReviewDialog : Form
{
    private readonly DataGridView _grid = new() { Dock = DockStyle.Fill, AutoGenerateColumns = false, AllowUserToAddRows = false,
        AllowUserToDeleteRows = true, RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false, Name = "CaptionReviewGrid" };
    internal IReadOnlyList<CaptionCue> Cues { get; private set; }
    internal CaptionReviewDialog(IReadOnlyList<CaptionCue> cues)
    {
        Cues = cues;
        Text = "Review captions"; StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false;
        ClientSize = new Size(780, 540); MinimumSize = new Size(640, 440); AutoScaleMode = AutoScaleMode.Dpi;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(18), ColumnCount = 1, RowCount = 4 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.Controls.Add(new Label { Text = "Correct the text or speaker labels. Select a row and press Delete to remove it.", Dock = DockStyle.Fill }, 0, 0);
        var names = new ModernComboBox { Width = 140, AccessibleName = "Speaker to rename" };
        names.Items.AddRange(cues.Select(c => c.Speaker).Distinct().Cast<object>().ToArray()); if (names.Items.Count > 0) names.SelectedIndex = 0;
        var name = new TextBox { Width = 160, MaxLength = 80, AccessibleName = "New speaker name" };
        var rename = new RoundedButton("Rename speaker");
        var row = new FlowLayoutPanel { Dock = DockStyle.Fill }; row.Controls.AddRange([names, name, rename]); layout.Controls.Add(row, 0, 1);
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Time", Width = 88, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Speaker", Width = 120, MaxInputLength = 80 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Caption", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, MaxInputLength = 500 });
        foreach (var cue in cues) { var index = _grid.Rows.Add(TimeSpan.FromSeconds(cue.Start).ToString(@"h\:mm\:ss"), cue.Speaker, cue.Text); _grid.Rows[index].Tag = cue; }
        rename.Click += (_, _) =>
        {
            _grid.EndEdit(); var updated = name.Text.Trim(); if (updated.Length == 0 || names.SelectedItem is not string old) return;
            foreach (DataGridViewRow item in _grid.Rows) if ((string?)item.Cells[1].Value == old) item.Cells[1].Value = updated;
            names.Items[names.SelectedIndex] = updated;
        };
        layout.Controls.Add(_grid, 0, 2);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        var save = new RoundedButton("Apply captions", true); var cancel = new RoundedButton("Cancel") { DialogResult = DialogResult.Cancel };
        actions.Controls.AddRange([save, cancel]); layout.Controls.Add(actions, 0, 3); Controls.Add(layout); AcceptButton = save; CancelButton = cancel;
        save.Click += (_, _) =>
        {
            _grid.EndEdit();
            var updated = _grid.Rows.Cast<DataGridViewRow>().Select(item => ((CaptionCue)item.Tag!) with
                { Speaker = Convert.ToString(item.Cells[1].Value)?.Trim() ?? "", Text = Convert.ToString(item.Cells[2].Value)?.Trim() ?? "" }).ToArray();
            try { LocalCaptionService.Validate(updated, cues.Count == 0 ? 0 : cues.Max(c => c.End)); }
            catch (InvalidDataException error) { MessageBox.Show(this, error.Message, "Check captions", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            Cues = updated; DialogResult = DialogResult.OK; Close();
        };
        WindowTheme.Apply(this);
        _grid.BackgroundColor = WindowTheme.Surface; _grid.BorderStyle = BorderStyle.None; _grid.EnableHeadersVisualStyles = false;
        _grid.DefaultCellStyle.BackColor = WindowTheme.Input; _grid.DefaultCellStyle.ForeColor = WindowTheme.Text;
        _grid.DefaultCellStyle.SelectionBackColor = WindowTheme.AccentSurface; _grid.DefaultCellStyle.SelectionForeColor = WindowTheme.Text;
        _grid.ColumnHeadersDefaultCellStyle.BackColor = WindowTheme.SurfaceLight; _grid.ColumnHeadersDefaultCellStyle.ForeColor = WindowTheme.Secondary;
        _grid.GridColor = WindowTheme.Border;
    }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); WindowTheme.DarkTitleBar(this); }
}
