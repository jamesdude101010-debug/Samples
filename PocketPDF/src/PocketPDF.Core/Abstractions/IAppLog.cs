namespace PocketPDF.Core.Abstractions;

/// <summary>Implementations must never throw. Do not pass document text or passwords.</summary>
public interface IAppLog
{
    void Info(string message);
    void Warn(string message);
    void Error(string message, Exception? exception = null);
}
