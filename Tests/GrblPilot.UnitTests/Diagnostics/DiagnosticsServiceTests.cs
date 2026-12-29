/*
 * DiagnosticsServiceTests.cs - part of ioSender Core test library
 *
 * v0.01 / 2025-06-20
 */

using GrblPilot.Core.Diagnostics;
using Microsoft.Extensions.Logging;

namespace GrblPilot.UnitTests.Diagnostics;

public class DiagnosticsServiceTests
{
    private static ILogger<DiagnosticsService> CreateLogger()
    {
        return Substitute.For<ILogger<DiagnosticsService>>();
    }

    // ── LogTrace ──────────────────────────────────────────────────

    [Fact]
    public void LogTrace_AddsEntryToBuffer()
    {
        var logger = CreateLogger();
        var svc = new DiagnosticsService(logger);

        svc.LogTrace("hello");

        var entries = svc.GetEntries();
        entries.Should().ContainSingle()
            .Which.Should().EndWith("[TRACE] hello");
    }

    [Fact]
    public void LogTrace_LogsToILogger()
    {
        var logger = CreateLogger();
        var svc = new DiagnosticsService(logger);

        svc.LogTrace("test message");

        logger.Received(1).Log(
            LogLevel.Trace,
            Arg.Any<EventId>(),
            Arg.Is<object>(o => o.ToString()!.Contains("test message")),
            Arg.Any<Exception?>(),
            Arg.Any<Func<object, Exception?, string>>());
    }

    // ── LogWarning ────────────────────────────────────────────────

    [Fact]
    public void LogWarning_AddsEntryToBuffer()
    {
        var logger = CreateLogger();
        var svc = new DiagnosticsService(logger);

        svc.LogWarning("disk full");

        var entries = svc.GetEntries();
        entries.Should().ContainSingle()
            .Which.Should().EndWith("[WARN]  disk full");
        svc.WarningCount.Should().Be(1);
    }

    [Fact]
    public void LogWarning_LogsToILogger()
    {
        var logger = CreateLogger();
        var svc = new DiagnosticsService(logger);

        svc.LogWarning("low memory");

        logger.Received(1).Log(
            LogLevel.Warning,
            Arg.Any<EventId>(),
            Arg.Is<object>(o => o.ToString()!.Contains("low memory")),
            Arg.Any<Exception?>(),
            Arg.Any<Func<object, Exception?, string>>());
    }

    // ── FatalError ────────────────────────────────────────────────

    [Fact]
    public void FatalError_AddsEntriesAndLogsCritical()
    {
        var logger = CreateLogger();
        var svc = new DiagnosticsService(logger);
        var ex = new InvalidOperationException("boom");

        svc.FatalError("Crash", ex, "Something went wrong");

        var entries = svc.GetEntries();
        entries.Should().HaveCount(2);
        entries[0].Should().EndWith("[FATAL] Crash: Something went wrong");
        entries[1].Should().Contain("[FATAL] Exception: System.InvalidOperationException: boom");
        svc.ErrorCount.Should().Be(1);

        logger.Received(1).Log(
            LogLevel.Critical,
            Arg.Any<EventId>(),
            Arg.Is<object>(o => o.ToString()!.Contains("Crash") && o.ToString()!.Contains("Something went wrong")),
            Arg.Is<Exception>(e => e == ex),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public void FatalError_WithoutException_StillAddsEntry()
    {
        var logger = CreateLogger();
        var svc = new DiagnosticsService(logger);

        svc.FatalError("Title", null, "message");

        var entries = svc.GetEntries();
        entries.Should().ContainSingle()
            .Which.Should().EndWith("[FATAL] Title: message");

        logger.Received(1).Log(
            LogLevel.Critical,
            Arg.Any<EventId>(),
            Arg.Is<object>(o => o.ToString()!.Contains("Title")),
            Arg.Is<Exception?>(e => e == null),
            Arg.Any<Func<object, Exception?, string>>());
    }

    [Fact]
    public void FatalError_ShowsMessageBox_WhenRegistered()
    {
        var logger = CreateLogger();
        var msgBox = Substitute.For<IMessageBoxService>();
        var svc = new DiagnosticsService(logger, messageBox: msgBox);

        svc.FatalError("Crash", null, "details");

        msgBox.Received(1).ShowError("Crash", "details");
    }

    [Fact]
    public void FatalError_DoesNotThrow_WhenMessageBoxIsNull()
    {
        var logger = CreateLogger();
        var svc = new DiagnosticsService(logger, messageBox: null);

        var act = () => svc.FatalError("Crash", null, "details");
        act.Should().NotThrow();
    }

    // ── GetEntries ────────────────────────────────────────────────

    [Fact]
    public void GetEntries_ReturnsEmptyInitially()
    {
        var logger = CreateLogger();
        var svc = new DiagnosticsService(logger);

        svc.GetEntries().Should().BeEmpty();
    }

    [Fact]
    public void GetEntries_ReturnsAllEntriesInOrder()
    {
        var logger = CreateLogger();
        var svc = new DiagnosticsService(logger);

        svc.LogTrace("first");
        svc.LogWarning("second");
        svc.LogTrace("third");

        var entries = svc.GetEntries();
        entries.Should().HaveCount(3);
        entries[0].Should().EndWith("[TRACE] first");
        entries[1].Should().EndWith("[WARN]  second");
        entries[2].Should().EndWith("[TRACE] third");
    }

    // ── Ring buffer overflow ──────────────────────────────────────

    [Fact]
    public void Buffer_CappedAt500Entries()
    {
        var logger = CreateLogger();
        var svc = new DiagnosticsService(logger);

        for (var i = 0; i < 600; i++)
            svc.LogTrace($"msg{i}");

        var entries = svc.GetEntries();
        entries.Should().HaveCount(500);
        entries[0].Should().EndWith("[TRACE] msg100");
        entries[^1].Should().EndWith("[TRACE] msg599");
    }

    // ── Constructor validation ────────────────────────────────────

    [Fact]
    public void Constructor_ThrowsOnNullLogger()
    {
        var act = () => new DiagnosticsService(null!);
        act.Should().Throw<ArgumentNullException>();
    }

    // ── Health checks ─────────────────────────────────────────────

    [Fact]
    public async Task RunHealthChecksAsync_WithNoChecks_ReturnsEmpty()
    {
        var logger = CreateLogger();
        var svc = new DiagnosticsService(logger, healthChecks: null);

        var results = await svc.RunHealthChecksAsync();

        results.Should().BeEmpty();
    }

    [Fact]
    public async Task RunHealthChecksAsync_RunsAllChecks()
    {
        var logger = CreateLogger();
        var check1 = Substitute.For<IHealthCheck>();
        check1.Name.Returns("disk");
        check1.CheckAsync(Arg.Any<CancellationToken>())
            .Returns(new HealthCheckResult("disk", true));

        var check2 = Substitute.For<IHealthCheck>();
        check2.Name.Returns("network");
        check2.CheckAsync(Arg.Any<CancellationToken>())
            .Returns(new HealthCheckResult("network", false, "timeout"));

        var svc = new DiagnosticsService(logger, healthChecks: new[] { check1, check2 });

        var results = await svc.RunHealthChecksAsync();

        results.Should().HaveCount(2);
        results[0].IsHealthy.Should().BeTrue();
        results[1].IsHealthy.Should().BeFalse();
        results[1].Message.Should().Be("timeout");
    }

    [Fact]
    public async Task RunHealthChecksAsync_CapturesThrownExceptions()
    {
        var logger = CreateLogger();
        var check = Substitute.For<IHealthCheck>();
        check.Name.Returns("failing");
        check.CheckAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromException<HealthCheckResult>(new InvalidOperationException("fail")));

        var svc = new DiagnosticsService(logger, healthChecks: new[] { check });

        var results = await svc.RunHealthChecksAsync();

        results.Should().ContainSingle();
        results[0].IsHealthy.Should().BeFalse();
        results[0].Message.Should().Be("fail");
    }

    [Fact]
    public async Task RunHealthChecksAsync_RespectsCancellation()
    {
        var logger = CreateLogger();
        var check = Substitute.For<IHealthCheck>();
        check.Name.Returns("slow");
        var svc = new DiagnosticsService(logger, healthChecks: new[] { check });

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var act = () => svc.RunHealthChecksAsync(cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        await check.DidNotReceive().CheckAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RunHealthChecksAsync_LogsResultsToEntries()
    {
        var logger = CreateLogger();
        var check = Substitute.For<IHealthCheck>();
        check.Name.Returns("memory");
        check.CheckAsync(Arg.Any<CancellationToken>())
            .Returns(new HealthCheckResult("memory", true, "OK"));

        var svc = new DiagnosticsService(logger, healthChecks: new[] { check });

        await svc.RunHealthChecksAsync();

        var entries = svc.GetEntries();
        entries.Should().ContainSingle()
            .Which.Should().EndWith("[HEALTH] PASS: memory");
    }

    // ── Thread safety ─────────────────────────────────────────────

    [Fact]
    public async Task GetEntries_IsThreadSafe()
    {
        var logger = CreateLogger();
        var svc = new DiagnosticsService(logger);

        var tasks = Enumerable.Range(0, 10).Select(i => Task.Run(() =>
        {
            for (var j = 0; j < 50; j++)
                svc.LogTrace($"t{i}-{j}");
        }));

        await Task.WhenAll(tasks);

        var entries = svc.GetEntries();
        entries.Should().HaveCount(500);
    }

    [Fact]
    public void ClearEntries_ResetsWarningAndErrorCounts()
    {
        var svc = new DiagnosticsService(CreateLogger());
        svc.LogWarning("w1");
        svc.FatalError("e1", null, "boom");
        svc.WarningCount.Should().Be(1);
        svc.ErrorCount.Should().Be(1);

        svc.ClearEntries();

        svc.WarningCount.Should().Be(0);
        svc.ErrorCount.Should().Be(0);
        svc.GetEntries().Should().BeEmpty();
    }
}
