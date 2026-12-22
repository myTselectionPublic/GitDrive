using System;
using System.Threading;
using System.Threading.Tasks;

namespace GitDrive.Desktop;

// Keep the session leased until a cancelled scan, verification or restore has unwound.
public class InspectionPage : System.Windows.Controls.UserControl
{
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private CancellationTokenSource stop = null!;
    protected bool busy;
    protected bool closing;
    protected CancellationToken StopToken => stop.Token;
    protected void LinkLifetime(CancellationToken lifetime) =>
        stop = CancellationTokenSource.CreateLinkedTokenSource(lifetime);

    internal Task Completion => completion.Task;
    internal event Action? CloseRequested;

    protected void RequestClose() => CloseRequested?.Invoke();

    internal void Finish()
    {
        if (completion.Task.IsCompleted) return;
        closing = true;
        if (busy) stop.Cancel();
        else
        {
            stop.Dispose();
            completion.SetResult();
        }
    }
}
