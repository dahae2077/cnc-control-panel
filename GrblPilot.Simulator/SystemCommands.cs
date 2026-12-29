namespace GrblPilot.Simulator;

/// <summary>
/// The <c>$</c> commands a client sends: the information and settings reports, the unlock/home/check
/// switches, jog, and the settings write — the dispatch table a line is read against once it starts with
/// <c>$</c>.
/// </summary>
/// <remarks>
/// Kept out of <see cref="GrblSession"/> because it is a table of names rather than session state: what it
/// needs from the session is only "send this line", "home", "jog", and the machine it reports on. The two
/// motion commands are handed in rather than run here — they go through the planner, which is the
/// session's.
/// </remarks>
internal sealed class SystemCommands
{
    private readonly VirtualMachine _machine;
    private readonly ResponseBuilder _responses;
    private readonly Action<string> _sendLine;
    private readonly Func<Task> _home;
    private readonly Func<string, Task> _jog;
    private readonly OtaSimulator? _ota;

    /// <param name="machine">The machine the answers are about.</param>
    /// <param name="responses">Builds the report bodies.</param>
    /// <param name="sendLine">Puts one line on the client's wire.</param>
    /// <param name="home">Runs a homing cycle.</param>
    /// <param name="jog">Runs the arguments of a <c>$J=</c> jog.</param>
    /// <param name="ota">Optional OTA bootloader simulator for <c>$OTA:*</c> commands.</param>
    public SystemCommands(VirtualMachine machine, ResponseBuilder responses, Action<string> sendLine,
                          Func<Task> home, Func<string, Task> jog, OtaSimulator? ota = null)
    {
        _machine = machine;
        _responses = responses;
        _sendLine = sendLine;
        _home = home;
        _jog = jog;
        _ota = ota;
    }

    /// <summary>Run one line that starts with <c>$</c>.</summary>
    /// <param name="cmd">The whole line, dollar sign first.</param>
    public void Handle(string cmd)
    {
        string response;

        switch (cmd)
        {
            case "$I":
                response = _responses.InfoLegacy;
                _sendLine(response);
                _sendLine("ok");
                break;

            case "$I+":
                foreach (var line in _responses.InfoExtended)
                    _sendLine(line);
                break;

            case "$$":
                foreach (var line in _responses.GetSettings())
                    _sendLine(line);
                break;

            case "$+": // Extended settings (same as $$ for now)
                foreach (var line in _responses.GetSettings())
                    _sendLine(line);
                break;

            case "$ES": // Settings metadata
                foreach (var line in _responses.GetSettingsDetails())
                    _sendLine(line);
                break;

            case "$EG": // Settings groups
                foreach (var line in ResponseBuilder.GetSettingsGroups())
                    _sendLine(line);
                break;

            case "$EA": // Alarm codes
                foreach (var line in ResponseBuilder.GetAlarmCodes())
                    _sendLine(line);
                break;

            case "$EE": // Error codes
                foreach (var line in ResponseBuilder.GetErrorCodes())
                    _sendLine(line);
                break;

            case "$SPINDLESH": // Spindle definitions
                foreach (var line in ResponseBuilder.GetSpindleDefinitions())
                    _sendLine(line);
                break;

            case "$G":
                _sendLine(_responses.ParserState);
                _sendLine("ok");
                break;

            case "$#":
                foreach (var line in _responses.GetNgcParameters())
                    _sendLine(line);
                break;

            case "$N":
                foreach (var line in _responses.StartupLines)
                    _sendLine(line);
                break;

            case "$X": // Unlock
                _machine.SetState(GrblState.Idle);
                _sendLine("ok");
                break;

            case "$H": // Home
                _ = _home();
                break;

            case "$C": // Check mode
                if (_machine.State == GrblState.Check)
                    _machine.SetState(GrblState.Idle);
                else
                    _machine.SetState(GrblState.Check);
                _sendLine("ok");
                break;

            default:
                // OTA bootloader commands: $OTA:*
                if (cmd.StartsWith("$OTA:", StringComparison.OrdinalIgnoreCase) && _ota is not null)
                {
                    _ota.Handle(cmd);
                    return;
                }

                // Jog command: $J=G91 <axis><distance> F<rate>
                if (cmd.StartsWith("$J="))
                {
                    _ = _jog(cmd[3..]);
                    return;
                }

                // SD card commands are not supported: this simulator has no filesystem. They are named
                // explicitly because "$F=" and "$FD=" carry an "=" and would otherwise be read as a
                // settings write and acknowledged with "ok" — a command that did nothing must not be
                // answered as if it had.
                if (cmd.StartsWith("$F"))
                {
                    _sendLine("error:20"); // Unsupported or invalid command
                    return;
                }

                // Settings write: $N=value
                if (cmd.Length > 2 && cmd[1] != '$' && cmd.Contains('='))
                {
                    _sendLine("ok");
                }
                // Other unknown $ commands
                else
                {
                    _sendLine("error:20"); // Unsupported or invalid command
                }
                break;
        }
    }
}
