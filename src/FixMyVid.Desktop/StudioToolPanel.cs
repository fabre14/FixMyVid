using System.Windows.Controls;

namespace FixMyVid.Next;

public class StudioToolPanel : UserControl
{
    internal event Action<bool>? Completed;
    internal event Action<string>? StatusReported;

    protected void Report(string message) => StatusReported?.Invoke(message);

    protected internal void Complete(bool accepted) => Completed?.Invoke(accepted);
}
