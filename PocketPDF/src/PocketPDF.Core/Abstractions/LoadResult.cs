namespace PocketPDF.Core.Abstractions;

/// <summary>Loaded data and, when stored data had to be recovered or discarded, a warning for the user.</summary>
public sealed record LoadResult<T>(T Value, string? Warning = null);
