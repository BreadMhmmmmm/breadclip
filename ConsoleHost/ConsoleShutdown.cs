using System.Runtime.InteropServices;

namespace InstantReplay.Poc.Platform;

internal sealed class ConsoleShutdown : IDisposable
{
    private delegate bool HandlerRoutine(uint controlType);
    private readonly HandlerRoutine _handler;
    private readonly CancellationTokenSource _cancel;
    private readonly TaskCompletionSource _finished = new(TaskCreationOptions.RunContinuationsAsynchronously);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetConsoleCtrlHandler(HandlerRoutine handler, bool add);

    public ConsoleShutdown(CancellationTokenSource cancel)
    {
        _cancel = cancel;
        _handler = OnConsoleControl;
        if (!SetConsoleCtrlHandler(_handler, true))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "Cannot register console shutdown handler.");
        Console.CancelKeyPress += OnCancelKeyPress;
    }

    private void OnCancelKeyPress(object? sender, ConsoleCancelEventArgs args)
    {
        args.Cancel = true;
        _cancel.Cancel();
    }

    private bool OnConsoleControl(uint controlType)
    {
        if (controlType is not (2 or 5 or 6)) return false;
        _cancel.Cancel();
        _finished.Task.Wait(TimeSpan.FromSeconds(4));
        return true;
    }

    public void MarkComplete() => _finished.TrySetResult();

    public void Dispose()
    {
        Console.CancelKeyPress -= OnCancelKeyPress;
        SetConsoleCtrlHandler(_handler, false);
    }
}
