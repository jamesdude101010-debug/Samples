using System.Windows.Input;

namespace PocketPDF.Presentation.ViewModels;

public sealed class HomeViewModel(MainViewModel main, IReadOnlyList<ActionViewModel> quickActions)
{
    /// <summary>Gives views access to the shared recent list and shell commands.</summary>
    public MainViewModel Main { get; } = main;
    public IReadOnlyList<ActionViewModel> QuickActions { get; } = quickActions;
    public ICommand OpenFileCommand => Main.OpenFileCommand;
}
