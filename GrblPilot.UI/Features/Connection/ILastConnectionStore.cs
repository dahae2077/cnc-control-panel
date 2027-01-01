using GrblPilot.Core.Communication;

namespace GrblPilot.UI.Features.Connection;

/// <summary>
/// Persisted snapshot of the most recent successful controller connection.
/// </summary>
public sealed record LastConnectionProfile(
    bool IsManual,
    StreamType StreamType,
    string ConnectionString,
    int BaudRate = 115200,
    bool IsSimulator = false);

/// <summary>
/// Pure-portable store for the most recent successful controller connection settings.
/// </summary>
public interface ILastConnectionStore
{
    LastConnectionProfile? Load();
    void Save(LastConnectionProfile profile);
}
