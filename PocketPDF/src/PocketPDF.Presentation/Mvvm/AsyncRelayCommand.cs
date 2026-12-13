using System.Windows.Input;

namespace PocketPDF.Presentation.Mvvm;

/// <summary>Async command that blocks re-entry and reports failures instead of crashing.</summary>
public sealed class AsyncRelayCommand(Func<object?, Task> execute, Action<Exception> onError) : ICommand
{
    private bool _running;

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => !_running;

    public async void Execute(object? parameter) => await ExecuteAsync(parameter);

    public async Task ExecuteAsync(object? parameter = null)
    {
        if (_running) return;
        SetRunning(true);
        try { await execute(parameter); }
        catch (OperationCanceledException) { }
        catch (Exception ex) { onError(ex); }
        finally { SetRunning(false); }
    }

    private void SetRunning(bool value)
    {
        _running = value;
        CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
