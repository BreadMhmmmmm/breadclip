using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Security.Cryptography;

namespace InstantReplay.Tray;

internal sealed partial class RecorderWindow
{
    private readonly AppUpdates _updates = new();
    private readonly CancellationTokenSource _updateLifetime = new();
    private CancellationTokenSource? _downloadCts;
    private UpdatePreferences _updatePrefs = new();
    private bool _checkingUpdate;
    private bool _downloadingUpdate;
    private bool _downloadPausedByUser;
    private bool _updatePopupPending, _updatePopupOpen;
    private Version? _dismissedUpdate;
    private AppRelease? _availableUpdate;
    private IReadOnlyList<AppRelease> _releaseHistory = [];
    private string? _stagedPayload;
    private AppRelease? _stagedRelease;

    private readonly UpdateStatusCard _updateCard = new();
    private readonly GlassLabel _updateStatus = new() { Name = "UpdateStatus", AutoSize = true, MaximumSize = new(680, 0), Visible = false };
    private readonly RoundedButton _checkUpdate = new("Check for updates") { Name = "CheckForUpdates" };
    private readonly RoundedButton _downloadUpdate = new("Download update", true) { Name = "DownloadUpdate", Visible = false };
    private readonly RoundedButton _installStaged = new("Restart & install", true) { Name = "InstallStagedUpdate", Visible = false };
    private readonly RoundedButton _pauseDownload = new("Pause") { Name = "PauseUpdateDownload", Visible = false };
    private readonly RoundedButton _cancelDownload = new("Cancel") { Name = "CancelUpdateDownload", Visible = false };
    private readonly RoundedButton _viewHistory = new("Release history") { Name = "ViewReleaseHistory" };

    private FormSection BuildUpdates()
    {
        _updatePrefs = UpdatePreferences.Load(_context.AppDirectory);
        var currentVer = $"{AppUpdates.Current.Major}.{AppUpdates.Current.Minor}.{AppUpdates.Current.Build}";
        var section = new FormSection("Bread Clip updates", "\uE72C");

        // Native 7-state Apple Liquid Glass update status card
        var lastResult = UpdateInstallResult.Load(_context.AppDirectory);
        if (lastResult is { Status: "succeeded" })
        {
            var verLabel = string.IsNullOrWhiteSpace(lastResult.Version) ? currentVer : lastResult.Version;
            SetUpdateState(UpdateUiState.Updated, $"Updated to Bread Clip {verLabel}",
                "Your saved clips, replay settings and shortcuts were preserved.",
                badge: _updatePrefs.Channel == UpdateChannel.Stable ? "STABLE" : "PREVIEW");
        }
        else if (lastResult is { Status: "failed" })
        {
            SetUpdateState(UpdateUiState.Failed, "Previous update did not install", lastResult.Message, badge: "RECOVERED");
        }
        else
        {
            var checkedNote = _updatePrefs.LastCheckedUtc is { } dt
                ? $"Last checked {dt.ToLocalTime():dd MMM, HH:mm} · Saved clips and settings stay intact."
                : "Updates verify SHA-256 checksums before installing. Saved clips and settings stay intact.";
            SetUpdateState(UpdateUiState.UpToDate, $"Bread Clip {currentVer}", checkedNote,
                badge: _updatePrefs.Channel == UpdateChannel.Stable ? "STABLE" : "PREVIEW");
        }

        _checkUpdate.WithIcon("\uE72C");
        _downloadUpdate.WithIcon("\uE896");
        _installStaged.WithIcon("\uE777");
        _pauseDownload.WithIcon("\uE769");
        _cancelDownload.WithIcon("\uE711");
        _viewHistory.WithIcon("\uE81C");

        _checkUpdate.Click += async (_, _) => await CheckUpdatesAsync(automatic: false);
        _downloadUpdate.Click += async (_, _) => await DownloadUpdateAsync(promptToInstall: true);
        _installStaged.Click += async (_, _) => await InstallStagedUpdateAsync();
        _pauseDownload.Click += (_, _) =>
        {
            _downloadPausedByUser = !_downloadPausedByUser;
            _pauseDownload.Text = _downloadPausedByUser ? "Resume" : "Pause";
            _pauseDownload.WithIcon(_downloadPausedByUser ? "\uE768" : "\uE769");
        };
        _cancelDownload.Click += (_, _) => _downloadCts?.Cancel();
        _viewHistory.Click += (_, _) =>
        {
            using var dialog = new UpdateHistoryDialog(_releaseHistory);
            dialog.ShowDialog(this);
        };

        var actionRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Margin = new Padding(0, 0, 0, 10)
        };
        foreach (var btn in new[] { _installStaged, _downloadUpdate, _pauseDownload, _cancelDownload, _checkUpdate, _viewHistory })
        {
            btn.Margin = new Padding(0, 0, 8, 6);
            actionRow.Controls.Add(btn);
        }

        var automatic = new ModernCheckBox
        {
            Text = "Check for updates when Bread Clip opens",
            SettingRowStyle = true, IconGlyph = "\uE895",
            Description = "Automatically check GitHub releases on launch.",
            AutoSize = false, Width = 520, Height = 64, Anchor = AnchorStyles.Left | AnchorStyles.Top, Margin = new Padding(0, 8, 0, 8),
            Name = "AutomaticUpdates", Checked = _updatePrefs.CheckAutomatically
        };
        var autoDownload = new ModernCheckBox
        {
            Text = "Download updates automatically in the background",
            SettingRowStyle = true, IconGlyph = AppIcons.SaveReplay,
            Description = "Stage verified update packages quietly in the background.",
            AutoSize = false, Width = 520, Height = 64, Anchor = AnchorStyles.Left | AnchorStyles.Top, Margin = new Padding(0, 0, 0, 8),
            Name = "AutoDownloadUpdates", Checked = _updatePrefs.AutoDownload
        };
        var pauseInGame = new ModernCheckBox
        {
            Text = "Pause update downloads and popups while gaming",
            SettingRowStyle = true, IconGlyph = "\uE7FC",
            Description = "Pause downloads while fullscreen gameplay is detected.",
            AutoSize = false, Width = 520, Height = 64, Anchor = AnchorStyles.Left | AnchorStyles.Top, Margin = new Padding(0, 0, 0, 8),
            Name = "PauseUpdatesInGame", Checked = _updatePrefs.PauseDuringGameplay
        };

        var channelCombo = new ModernComboBox { Name = "UpdateChannelSelector", DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
        channelCombo.Items.AddRange(["Preview (Early access)", "Stable (Recommended)"]);
        channelCombo.SelectedIndex = _updatePrefs.Channel == UpdateChannel.Stable ? 1 : 0;

        void SaveUpdatePrefs(Func<UpdatePreferences, UpdatePreferences> transform)
        {
            try { _updatePrefs = transform(_updatePrefs); _updatePrefs.Save(_context.AppDirectory); }
            catch (Exception error) { _updateStatus.Text = "Could not save update preference: " + error.Message; }
        }

        automatic.CheckedChanged += (_, _) => SaveUpdatePrefs(p => p with { CheckAutomatically = automatic.Checked });
        autoDownload.CheckedChanged += (_, _) => SaveUpdatePrefs(p => p with { AutoDownload = autoDownload.Checked });
        pauseInGame.CheckedChanged += (_, _) => SaveUpdatePrefs(p => p with { PauseDuringGameplay = pauseInGame.Checked });
        channelCombo.SelectedIndexChanged += async (_, _) =>
        {
            var next = channelCombo.SelectedIndex == 1 ? UpdateChannel.Stable : UpdateChannel.Preview;
            if (next == _updatePrefs.Channel) return;
            SaveUpdatePrefs(p => p with { Channel = next, CachedEtag = null });
            await CheckUpdatesAsync(automatic: false);
        };

        section.Full(_updateCard);
        section.Full(actionRow);
        section.Full(_updateStatus);
        section.Add("Release channel", channelCombo);
        section.Full(automatic);
        section.Full(autoDownload);
        section.Full(pauseInGame);

        Shown += async (_, _) =>
        {
            _ = Task.Run(() => AppUpdates.CleanupOldStagingAndRollbacks(AppContext.BaseDirectory, keepStage: null));
            if (_updatePrefs.CheckAutomatically && lastResult?.Status != "failed")
            {
                await _context.LaunchPresentation;
                await Task.Yield();
                if (!IsDisposed) await CheckUpdatesAsync(automatic: true);
            }
        };
        Activated += async (_, _) => { if (_updatePopupPending) await ShowUpdatePopupAsync(); };
        Disposed += ReleaseUpdateResources;
        return section;
    }

    private void SetUpdateState(UpdateUiState state, string headline, string detail, string badge = "", double progress = 0, string progressCaption = "", bool pausedForGame = false)
    {
        _updateStatus.Text = string.IsNullOrWhiteSpace(detail) ? headline : detail;
        _updateCard.SetState(state, headline, detail, badge, progress, progressCaption, pausedForGame);
    }

    private bool IsGameplayActiveForUpdates =>
        _updatePrefs.PauseDuringGameplay && (_context.DetectedGameTarget is not null);

    private void ReleaseUpdateResources(object? sender, EventArgs args)
    {
        Disposed -= ReleaseUpdateResources;
        _downloadCts?.Cancel();
        _downloadCts?.Dispose();
        _updateLifetime.Cancel();
        _updates.Dispose();
        _updateLifetime.Dispose();
    }

    private async Task CheckUpdatesAsync(bool automatic)
    {
        if (_checkingUpdate || _downloadingUpdate || IsDisposed) return;
        _checkingUpdate = true;
        _checkUpdate.Enabled = false;
        try
        {
            SetUpdateState(UpdateUiState.Checking, "Checking for updates…", "Contacting GitHub Releases securely over HTTPS.",
                badge: _updatePrefs.Channel == UpdateChannel.Stable ? "STABLE" : "PREVIEW");

            var result = await _updates.CheckDetailedAsync(_updatePrefs.Channel, _updatePrefs.CachedEtag, _updateLifetime.Token);
            if (IsDisposed) return;

            _availableUpdate = result.Latest;
            _releaseHistory = result.History;
            try
            {
                _updatePrefs = _updatePrefs with { CachedEtag = result.ETag, LastCheckedUtc = DateTimeOffset.UtcNow };
                _updatePrefs.Save(_context.AppDirectory);
            }
            catch { }

            if (_availableUpdate is { } release)
            {
                var verStr = $"{release.Version.Major}.{release.Version.Minor}.{release.Version.Build}";
                var alreadyStaged = _stagedRelease?.Version == release.Version && _stagedPayload is not null && Directory.Exists(_stagedPayload);
                _downloadUpdate.Visible = !alreadyStaged;
                _installStaged.Visible = alreadyStaged;
                if (alreadyStaged)
                {
                    SetUpdateState(UpdateUiState.ReadyToInstall, $"Bread Clip {verStr} is ready to install",
                        "Verified & staged. Click Restart & install whenever you're ready.", badge: $"v{verStr}");
                }
                else
                {
                    SetUpdateState(UpdateUiState.Available, $"Bread Clip {verStr} is available",
                        $"{release.Bytes / 1_000_000.0:F0} MB · Verified SHA-256 package · Saved clips and settings stay intact.",
                        badge: release.Prerelease ? "PREVIEW" : "STABLE");
                    _updatePopupPending = !automatic || (_dismissedUpdate != release.Version && !IsGameplayActiveForUpdates);
                }
            }
            else
            {
                _downloadUpdate.Visible = false;
                _installStaged.Visible = false;
                var cur = $"{AppUpdates.Current.Major}.{AppUpdates.Current.Minor}.{AppUpdates.Current.Build}";
                SetUpdateState(UpdateUiState.UpToDate, $"Bread Clip {cur} is up to date",
                    $"Checked just now · {(_updatePrefs.Channel == UpdateChannel.Stable ? "Stable" : "Preview")} channel.",
                    badge: _updatePrefs.Channel == UpdateChannel.Stable ? "STABLE" : "PREVIEW");
                _updatePopupPending = false;
            }
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed) SetUpdateState(UpdateUiState.Failed, "Update check timed out", "Check your internet connection and try again.", badge: "TIMEOUT");
        }
        catch (Exception error)
        {
            if (!IsDisposed) SetUpdateState(UpdateUiState.Failed, "Could not check for updates", error.Message, badge: "RETRY");
        }
        finally
        {
            _checkingUpdate = false;
            if (!IsDisposed) _checkUpdate.Enabled = true;
        }

        if (_availableUpdate is not null && _updatePrefs.AutoDownload && _stagedPayload is null && !IsDisposed)
        {
            await DownloadUpdateAsync(promptToInstall: false);
            return;
        }
        if (_updatePopupPending) await ShowUpdatePopupAsync();
    }

    private async Task ShowUpdatePopupAsync()
    {
        if (_updatePopupOpen || _checkingUpdate || _downloadingUpdate || !_updatePopupPending || _availableUpdate is not { } release || IsDisposed) return;
        if (IsGameplayActiveForUpdates) return; // Never interrupt fullscreen gameplay with a modal popup.
        _updatePopupOpen = true;
        try
        {
            await _context.LaunchPresentation;
            await _transition.Completion;
            if (IsDisposed || !Visible || WindowState == FormWindowState.Minimized || Opacity < 1 || EditorBusy || _captureWindow is not null) return;
            _updatePopupPending = false;
            var result = UpdateAvailableDialog.ShowOver(this, release);
            _dismissedUpdate = release.Version;
            if (result == DialogResult.Yes) await DownloadUpdateAsync(promptToInstall: true);
        }
        catch (Exception error)
        {
            if (!IsDisposed) SetUpdateState(UpdateUiState.Failed, "Could not show update details", error.Message);
        }
        finally { _updatePopupOpen = false; }
    }

    private async Task DownloadUpdateAsync(bool promptToInstall = true)
    {
        if (_availableUpdate is not { } release || _checkingUpdate || _downloadingUpdate || EditorBusy) return;
        if (_stagedRelease?.Version == release.Version && _stagedPayload is not null && Directory.Exists(_stagedPayload))
        {
            if (promptToInstall) await InstallStagedUpdateAsync();
            return;
        }

        var installation = Path.GetFullPath(AppContext.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar);
        foreach (var data in new[] { _context.AppDirectory, _context.ClipsDirectory })
        {
            if (Path.GetFullPath(data).StartsWith(installation + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                Path.GetFullPath(data).TrimEnd(Path.DirectorySeparatorChar).Equals(installation, StringComparison.OrdinalIgnoreCase))
            {
                SetUpdateState(UpdateUiState.Failed, "Data folder is inside app directory",
                    "Move saved clips/settings outside the app folder before using automatic updates. Nothing was changed.");
                return;
            }
        }

        var verStr = $"{release.Version.Major}.{release.Version.Minor}.{release.Version.Build}";
        _downloadingUpdate = true;
        _downloadPausedByUser = false;
        _downloadCts?.Dispose();
        _downloadCts = CancellationTokenSource.CreateLinkedTokenSource(_updateLifetime.Token);
        _downloadUpdate.Visible = false;
        _installStaged.Visible = false;
        _checkUpdate.Enabled = false;
        _pauseDownload.Text = "Pause";
        _pauseDownload.WithIcon("\uE769");
        _pauseDownload.Visible = true;
        _cancelDownload.Visible = true;

        try
        {
            SetUpdateState(UpdateUiState.Downloading, $"Downloading Bread Clip {verStr}…",
                "Verifying integrity in the background. You can keep using Bread Clip.", badge: "0%", progress: 0);

            var progress = new Progress<UpdateDownloadProgress>(p =>
            {
                if (IsDisposed) return;
                var speedText = p.PausedForGame
                    ? (_downloadPausedByUser ? "Paused by you" : "Paused while gaming to protect FPS")
                    : p.BytesPerSecond > 1024
                        ? $"{p.DownloadedBytes / 1_048_576.0:F1} / {p.TotalBytes / 1_048_576.0:F1} MB · {p.BytesPerSecond / 1_048_576.0:F1} MB/s"
                        : $"{p.DownloadedBytes / 1_048_576.0:F1} / {p.TotalBytes / 1_048_576.0:F1} MB";
                SetUpdateState(UpdateUiState.Downloading,
                    p.PausedForGame ? $"Update {verStr} paused" : $"Downloading Bread Clip {verStr}…",
                    p.PausedForGame ? "Will resume automatically when you leave the game." : "SHA-256 verification runs automatically once downloaded.",
                    badge: $"{p.Percent}%", progress: p.Percent / 100.0, progressCaption: speedText, pausedForGame: p.PausedForGame);
            });

            var payload = await _updates.DownloadAsync(release, installation, progress,
                shouldPause: () => _downloadPausedByUser || IsGameplayActiveForUpdates,
                cancel: _downloadCts.Token);

            // Replace any older staged payload cleanly
            if (_stagedPayload is not null && !_stagedPayload.Equals(payload, StringComparison.OrdinalIgnoreCase))
                try { Directory.Delete(Directory.GetParent(_stagedPayload)!.FullName, true); } catch { }

            _stagedPayload = payload;
            _stagedRelease = release;
            if (IsDisposed) return;

            SetUpdateState(UpdateUiState.ReadyToInstall, $"Bread Clip {verStr} is ready to install",
                "Package verified (SHA-256 & manifest passed). Click Restart & install whenever you're ready.",
                badge: $"v{verStr}");
            _installStaged.Visible = true;

            if (promptToInstall && !IsGameplayActiveForUpdates)
                await InstallStagedUpdateAsync();
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed)
            {
                SetUpdateState(UpdateUiState.Available, $"Bread Clip {verStr} is available",
                    "Download cancelled. Click Download update to resume anytime.", badge: "CANCELLED");
                _downloadUpdate.Visible = true;
            }
        }
        catch (Exception error)
        {
            if (!IsDisposed)
            {
                SetUpdateState(UpdateUiState.Failed, "Update download failed", error.Message, badge: "RETRY");
                _downloadUpdate.Visible = true;
            }
        }
        finally
        {
            _downloadingUpdate = false;
            if (!IsDisposed)
            {
                _checkUpdate.Enabled = true;
                _pauseDownload.Visible = false;
                _cancelDownload.Visible = false;
            }
        }
    }

    private async Task InstallStagedUpdateAsync()
    {
        if (_stagedPayload is not { } payload || _stagedRelease is not { } release || !Directory.Exists(payload))
        {
            _stagedPayload = null; _stagedRelease = null; _installStaged.Visible = false; _downloadUpdate.Visible = _availableUpdate is not null;
            return;
        }
        if (EditorBusy)
        {
            SetUpdateState(UpdateUiState.ReadyToInstall, "Finish export before installing",
                "Your verified update is saved and ready as soon as the current export completes.", badge: "WAITING");
            return;
        }

        using var confirm = new UpdateRestartDialog(release, _context.IsRecording);
        if (confirm.ShowDialog(this) != DialogResult.Yes)
        {
            // Keep the verified staged payload intact so the user never has to re-download!
            var verStr = $"{release.Version.Major}.{release.Version.Minor}.{release.Version.Build}";
            SetUpdateState(UpdateUiState.ReadyToInstall, $"Bread Clip {verStr} is ready to install",
                "Update postponed and kept ready. Click Restart & install whenever you're done gaming.", badge: $"v{verStr}");
            return;
        }
        if (EditorBusy) return;

        try
        {
            SetUpdateState(UpdateUiState.Installing, "Installing Bread Clip update…",
                "Finishing active recording safely, swapping files atomically, and relaunching.");
            var installation = Path.GetFullPath(AppContext.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar);
            var stage = Directory.GetParent(payload)!.FullName;
            var helper = Path.Combine(stage, "install.ps1");
            File.Copy(Path.Combine(installation, "UpdateInstaller.ps1"), helper, true);
            using var manifest = File.OpenRead(Path.Combine(payload, "manifest.json"));
            var hash = Convert.ToHexString(SHA256.HashData(manifest));

            var start = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe"))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = stage
            };
            foreach (var argument in new[]
            {
                "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass",
                "-File", helper,
                "-InstallDirectory", installation,
                "-PayloadDirectory", payload,
                "-WaitForPid", Environment.ProcessId.ToString(),
                "-ManifestSha256", hash,
                "-ResultPath", Path.Combine(_context.AppDirectory, "update-result.txt")
            })
                start.ArgumentList.Add(argument);

            using var installer = Process.Start(start) ?? throw new IOException("Could not start the update installer.");
            _stagedPayload = null;
            _stagedRelease = null;
            await _context.ExitAsync();
        }
        catch (Exception error)
        {
            if (!IsDisposed) SetUpdateState(UpdateUiState.Failed, "Could not start installer", error.Message, badge: "RETRY");
        }
    }
}

internal sealed class UpdateRestartDialog : Form
{
    private readonly Font _heading = new(UiFonts.Family, 17f, FontStyle.Bold);

    internal UpdateRestartDialog(AppRelease? release = null, bool recordingActive = false)
    {
        Text = "Install Bread Clip update";
        Name = "UpdateRestartConfirmation";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new(490, recordingActive ? 276 : 244);
        Padding = new(24);
        DoubleBuffered = true;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        layout.RowStyles.Add(new(SizeType.Absolute, 42));
        layout.RowStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.Absolute, 48));

        var ver = release is not null ? $"Bread Clip {release.Version.Major}.{release.Version.Minor}.{release.Version.Build}" : "the update";
        var title = new GlassLabel { Text = $"Install {ver}?", Font = _heading, Dock = DockStyle.Top, Height = 42 };
        var warning = recordingActive
            ? "Instant replay recording is currently active. Save any clip you want first — unsaved replay buffer history clears on restart.\n\nSaved clips, shortcuts and settings stay intact. Bread Clip will reopen automatically."
            : "Bread Clip will close briefly, apply the verified update and reopen automatically.\n\nAll saved clips, shortcuts and settings stay intact.";
        var body = new GlassLabel { Text = warning, Dock = DockStyle.Fill, ForeColor = WindowTheme.Secondary };

        var row = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 46, FlowDirection = FlowDirection.RightToLeft };
        var install = new RoundedButton("Restart & install", true) { DialogResult = DialogResult.Yes, AutoSize = false, Width = 176, Height = 40 };
        var later = new RoundedButton("Later") { DialogResult = DialogResult.Cancel, AutoSize = false, Width = 100, Height = 40, Margin = new Padding(0, 0, 10, 0) };
        row.Controls.AddRange([install, later]);
        layout.Controls.Add(title, 0, 0);
        layout.Controls.Add(body, 0, 1);
        layout.Controls.Add(row, 0, 2);
        Controls.Add(layout);
        WindowTheme.Apply(this);
        CancelButton = AcceptButton = later;
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (Width < 24) return;
        using var shape = WindowTheme.Round(ClientRectangle, 16);
        var old = Region;
        Region = new Region(shape);
        old?.Dispose();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var shape = WindowTheme.Round(new RectangleF(1, 1, Width - 3, Height - 3), 15);
        using var edge = new Pen(WindowTheme.BorderHover, 1.2f);
        e.Graphics.DrawPath(edge, shape);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _heading.Dispose();
        base.Dispose(disposing);
    }
}
