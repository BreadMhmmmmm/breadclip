namespace InstantReplay.Tray;

internal sealed record GameFpsState(string Game = "", string Caption = "Waiting for a game", double? Fps = null)
{
    internal string ExecutablePath { get; init; } = "";
    internal double? Baseline { get; init; }
    internal bool Recording { get; init; }
    internal string Display => Fps is{} fps ? $"{fps:F0} FPS" : "— FPS";
}

// Shares the pinned observer with the explicit comparison. Passive samples never
// toggle recording or discard history. Focus/configuration changes cancel a sample.
internal sealed class AutomaticGameMetrics
{
    private CancellationTokenSource? _cancel;
    private Task _job = Task.CompletedTask;
    private int _version;
    private string _request = "";
    private string _gamePath = "";
    private readonly Dictionary<string, string?> _access = [];
    private (string Key, DateTimeOffset At, GameFrameSample Sample)? _baseline;
    internal GameFpsState State { get; private set; } = new();
    internal event Action? Changed;
    internal void Update(GameTarget? game, bool foreground, bool recording, string configuration, bool enabled, bool suspended)
    {
        var identity = game is null ? "" : $"{game.Id}:{game.Started.Ticks}";
        var request = $"{identity}|{foreground}|{recording}|{configuration}|{enabled}|{suspended}";
        if (_request == request) return;
        _request = request;_gamePath=game?.ExecutablePath??""; if(!enabled)_access.Clear(); _cancel?.Cancel(); var cancel = _cancel = new(); var version = ++_version;
        State = new(game?.Title ?? "", !enabled ? "Automatic FPS is off" : game is null ? "Waiting for a game" : suspended ? "Comparison in progress" : "Checking game FPS…"){ExecutablePath=_gamePath}; Changed?.Invoke();
        _job = RunAsync(_job, game, identity, foreground, recording, configuration, enabled && !suspended, version, cancel);
    }
    private void Set(GameFpsState state, int version) { if (version != _version) return; State = state with{ExecutablePath=state.Game.Length==0?"":_gamePath}; Changed?.Invoke(); }
    private async Task RunAsync(Task previous, GameTarget? game, string identity, bool foreground, bool recording, string configuration, bool enabled, int version, CancellationTokenSource cancel)
    {
        try
        {
            await previous;
            var token = cancel.Token; token.ThrowIfCancellationRequested();
            if (!enabled || game is null) return;
            if (!game.Alive) { Set(new(),version); return; }
            if (!_access.TryGetValue(identity, out var blocked))
            {
                await GameFrameObserver.ValidateToolAsync(token);
                try { await GameFrameObserver.MeasureAsync(game.Id, 1, true, token); }
                catch (IOException error) { blocked=error.Message; }
                if (_access.Count >= 8) _access.Clear(); _access[identity] = blocked;
            }
            if (blocked is not null) { Set(new(game.Title,blocked.Contains("blocked frame tracing",StringComparison.OrdinalIgnoreCase)?"FPS unavailable \u00b7 tracing blocked":"FPS unavailable \u00b7 details"),version); return; }
            if (!foreground) { Set(new(game.Title,"Switch to game to measure FPS"),version); return; }
            var baselineKey = identity + "|" + configuration;
            double? Baseline() => _baseline is{} off && off.Key==baselineKey && DateTimeOffset.UtcNow-off.At<TimeSpan.FromMinutes(5) ? off.Sample.Fps : null;
            var progress = new Progress<GameFrameSample>(sample =>
            {
                if (version != _version || token.IsCancellationRequested) return;
                var baseline=Baseline();
                var caption = !recording ? "Learning recording-off baseline…" : baseline is{} fps ? $"vs off sample: {(sample.Fps/fps-1)*100:+0.0;-0.0;0.0}%" : "Impact needs baseline · check";
                Set(new(game.Title,caption,sample.Fps){Baseline=baseline,Recording=recording},version);
            });
            while (true)
            {
                token.ThrowIfCancellationRequested();
                if (!game.Alive) { Set(new(),version); return; }
                var sample = (await GameFrameObserver.MeasureAsync(game.Id,20,false,token,progress))!;
                if (!recording) _baseline=(baselineKey,DateTimeOffset.UtcNow,sample);
                var baseline=Baseline();
                Set(new(game.Title,!recording?"Recording-off baseline ready":baseline is{} fps?$"vs off sample: {(sample.Fps/fps-1)*100:+0.0;-0.0;0.0}%":"Impact needs baseline · check",sample.Fps){Baseline=baseline,Recording=recording},version);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception error)
        { if (version==_version) { if(game is not null)_access[identity]=error.Message;Set(new(game?.Title??"","FPS unavailable · details"),version); } }
        finally { if(ReferenceEquals(_cancel,cancel))_cancel=null;cancel.Dispose(); }
    }
    internal async Task StopAsync() { _version++; _cancel?.Cancel(); await _job; _cancel=null; }
}
