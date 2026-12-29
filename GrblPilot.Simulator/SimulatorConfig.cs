using Microsoft.Extensions.Configuration;

namespace GrblPilot.Simulator;

/// <summary>
/// Configuration loaded from simulator.json.
/// </summary>
public class SimulatorConfig
{
    public int Port { get; set; } = 2323;
    public int Axes { get; set; } = 3;
    public double MaxTravelX { get; set; } = 300.0;
    public double MaxTravelY { get; set; } = 200.0;
    public double MaxTravelZ { get; set; } = 100.0;
    public double MaxFeedRate { get; set; } = 2000.0;
    public double RapidFeedRate { get; set; } = 5000.0;
    public int SpindleMaxRPM { get; set; } = 12000;
    public int PlanBufferSize { get; set; } = 15;
    public int RxBufferSize { get; set; } = 128;
    public string FirmwareVersion { get; set; } = "1.1f";
    public string FirmwareBuild { get; set; } = "20230401";
    public string Identity { get; set; } = "grblHAL";
    public string OtaBoardId { get; set; } = "cnc-controller-6x";
    public string OtaMcu { get; set; } = "stm32h743";
    public int OtaHwRevision { get; set; } = 1;
    public int OtaControlProtocolVersion { get; set; } = 1;
    public int OtaProtocolVersion { get; set; } = 1;
    public string OtaFirmwareVersion { get; set; } = "1.0.0";
    public string? OtaBackupVersion { get; set; } = "0.9.5";
    public int AutoReportIntervalMs { get; set; } = 200;
    public bool EnableAutoReporting { get; set; } = false;

    /// <summary>
    /// Machine coordinate where the probe trips on each axis — the top of the work, a tool setter, an
    /// edge finder's target.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Unset (the default) is a bench fixture that <b>always</b> trips: a probe reports contact at the
    /// end of whatever travel it was given, so the app can be exercised without setting a surface up
    /// first. Set one to exercise the real thing — contact part-way along the travel, and the
    /// <c>ALARM:4</c>/<c>ALARM:5</c> failures (probe already tripped / never tripped).
    /// </para>
    /// <para>
    /// One value per axis, not one plane: a <c>Z</c> surface says nothing about an <c>X</c> probe, and
    /// an unset axis keeps the always-trips behaviour while its neighbours go real.
    /// </para>
    /// </remarks>
    public double? ProbeSurfaceX { get; set; }
    public double? ProbeSurfaceY { get; set; }
    public double? ProbeSurfaceZ { get; set; }

    public static SimulatorConfig Load()
    {
        var config = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("simulator.json", optional: true)
            .Build();

        var simConfig = new SimulatorConfig();
        config.GetSection("GrblPilot.Simulator").Bind(simConfig);
        return simConfig;
    }
}
