namespace PocketPDF.Core.Navigation;

/// <summary>A tool in the navigation. <see cref="Schedule"/> states the roadmap phase(s) that deliver it.</summary>
public sealed record ToolDefinition(NavPageId Id, string Title, string Description, string Schedule, IReadOnlyList<string> PlannedFeatures);
