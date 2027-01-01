namespace GrblPilot.Core.Communication;

/// <summary>
/// Optional interface implemented by streams that can notify the owner immediately when the
/// underlying transport drops unexpectedly (EOF, socket reset, I/O failure).
/// </summary>
public interface IConnectionLostNotifier
{
    /// <summary>
    /// Raised once when the transport stops working without an intentional <c>Close()</c>.
    /// The argument describes the failure reason.
    /// </summary>
    event EventHandler<string>? ConnectionLost;
}
