namespace PocketPDF.Presentation.ViewModels;

public sealed record Option<T>(string Label, T Value)
{
    public override string ToString() => Label;
}
