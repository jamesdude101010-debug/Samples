namespace PocketPDF.Presentation.ViewModels;

public sealed record ContextPanelViewModel(
    string Title, string Note, IReadOnlyList<PropertyRow> Rows, IReadOnlyList<ActionViewModel> Actions);
