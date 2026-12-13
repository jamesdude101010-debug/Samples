using System.Diagnostics;
using System.Text;

namespace PocketPDF.Desktop.Diagnostics;

internal sealed class BindingErrorListener : TraceListener
{
    private readonly StringBuilder _line = new();
    public List<string> Errors { get; } = [];

    public override void Write(string? message) => _line.Append(message);

    public override void WriteLine(string? message)
    {
        _line.Append(message);
        Errors.Add(_line.ToString());
        _line.Clear();
    }
}
