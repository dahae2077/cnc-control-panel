using Microsoft.Extensions.Configuration;

namespace GrblSimulator;

/// <summary>
/// Configuration loaded from appsettings.json.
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
    public int AutoReportIntervalMs { get; set; } = 200;
    public bool EnableAutoReporting { get; set; } = false;

    public static SimulatorConfig Load()
    {
        var config = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true)
            .Build();

        var simConfig = new SimulatorConfig();
        config.GetSection("GrblSimulator").Bind(simConfig);
        return simConfig;
    }
}
