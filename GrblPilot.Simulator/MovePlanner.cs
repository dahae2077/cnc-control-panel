namespace GrblPilot.Simulator;

/// <summary>
/// 모션 planner. 받아들인 이동을 **백그라운드에서** 순서대로 실행한다.
/// </summary>
/// <remarks>
/// 실제 컨트롤러(`agent/specs/grbl-protocol.md` §6, §7)를 흉내내는 핵심 세 가지:
/// <list type="number">
/// <item>줄은 **planner 버퍼에 자리가 있으면 즉시** 받아들여지고 그때 `ok` 가 나간다 —
/// 이동이 끝난 시점이 아니다(§6.2). 그래서 송신자는 버퍼 깊이만큼 앞서 나갈 수 있다.</item>
/// <item>위치는 시간에 따라 보간되어 상태 보고가 **현재 값**을 보여준다(§7.1).</item>
/// <item>피드 홀드는 진행을 그 자리에서 멈추고, 사이클 시작이 **남은 구간**을 잇는다(§7.3).</item>
/// </list>
/// 실행은 이 클래스의 pump 가 하고, 프로토콜을 다루는 세션은 여기에 기대지 않는다(§6.3).
/// </remarks>
public sealed class MovePlanner : IDisposable
{
    /// <summary>보간 간격. 상태 보고가 "지금 어디쯤"을 보여줄 만큼 촘촘하면 된다.</summary>
    private const int TickMilliseconds = 10;

    private readonly VirtualMachine _machine;
    private readonly SimulatorConfig _config;
    private readonly Queue<Move> _queue = new();
    private readonly object _gate = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _pump;
    private readonly SemaphoreSlim _work = new(0);

    private Move? _current;
    private double _elapsed;
    private bool _held;

    /// <summary>`Clear()` 마다 올라간다. 세대가 다른 이동은 진행 중이어도 버린다.</summary>
    private int _generation;

    /// <summary>자리가 날 때까지 기다리는 쪽(세션의 줄 실행기)이 쓰는 신호.</summary>
    private readonly SemaphoreSlim _free = new(0);

    public MovePlanner(VirtualMachine machine, SimulatorConfig config)
    {
        _machine = machine;
        _config = config;
        PlannedPosition = (machine.X, machine.Y, machine.Z);
        _pump = Task.Run(PumpAsync);
    }

    /// <summary>
    /// 프로그램이 (큐에 쌓인 것까지 포함해) 도달할 위치. 절대/상대 좌표 해석의 기준이며,
    /// 기계 위치가 아니다 — 아직 실행되지 않은 이동도 여기에 반영된다.
    /// </summary>
    public (double X, double Y, double Z) PlannedPosition { get; private set; }

    /// <summary>planner 버퍼 여유 블록 수. 상태 보고의 `Bf:` 첫 값(§5.2).</summary>
    public int FreeBlocks
    {
        get
        {
            lock (_gate)
                return Math.Max(0, _config.PlanBufferSize - (_queue.Count + (_current is null ? 0 : 1)));
        }
    }

    /// <summary>실행 중이거나 대기 중인 이동이 있는가.</summary>
    public bool IsBusy
    {
        get
        {
            lock (_gate)
                return _current is not null || _queue.Count > 0;
        }
    }

    /// <summary>피드 홀드로 멈춰 있는가.</summary>
    public bool IsHeld
    {
        get
        {
            lock (_gate)
                return _held;
        }
    }

    /// <summary>
    /// 이동을 planner 에 넣는다. 버퍼가 가득 차 있으면 자리가 날 때까지 기다린다
    /// (`ok` 는 넣은 뒤에 나가므로, 기다리는 동안 송신자는 다음 줄을 보낼 수 없다 — §6.2).
    /// </summary>
    /// <param name="x">목표 X (기계 좌표).</param>
    /// <param name="y">목표 Y.</param>
    /// <param name="z">목표 Z.</param>
    /// <param name="feedRate">이송 속도(mm/min). 0 이면 래피드로 취급.</param>
    /// <param name="isRapid">래피드 여부.</param>
    /// <returns>이 이동에 걸리는 예상 시간(ms).</returns>
    public async Task<double> AcceptAsync(double x, double y, double z, double feedRate, bool isRapid)
    {
        (double X, double Y, double Z) from = PlannedPosition;
        double milliseconds = MillisecondsFor(from, (x, y, z), feedRate, isRapid);

        while (true)
        {
            bool accepted;

            lock (_gate)
            {
                int used = _queue.Count + (_current is null ? 0 : 1);

                if (used < _config.PlanBufferSize)
                {
                    _queue.Enqueue(new Move(from, (x, y, z), milliseconds, _generation));
                    PlannedPosition = (x, y, z);
                    accepted = true;
                }
                else
                {
                    accepted = false;
                }
            }

            if (accepted)
            {
                _work.Release();
                return milliseconds;
            }

            await _free.WaitAsync(_cts.Token).ConfigureAwait(false);
        }
    }

    /// <summary>이동 없이 시간만 흘려보낸다(G4 등).</summary>
    public Task<double> AcceptDwellAsync(double milliseconds)
    {
        (double X, double Y, double Z) here = PlannedPosition;

        lock (_gate)
        {
            _queue.Enqueue(new Move(here, here, milliseconds, _generation));
        }

        _work.Release();

        return Task.FromResult(milliseconds);
    }

    /// <summary>피드 홀드: 진행을 지금 위치에서 멈춘다(§7.3).</summary>
    public void Hold()
    {
        lock (_gate)
            _held = true;
    }

    /// <summary>사이클 시작: 멈춘 자리에서 남은 구간을 잇는다(§7.3).</summary>
    public void Resume()
    {
        lock (_gate)
            _held = false;
    }

    /// <summary>
    /// 리셋/정지/조그 취소: 대기 중인 이동을 버리고 진행 중인 이동을 끊는다.
    /// 기계는 **지금 자리에 그대로** 선다(끝점으로 점프하지 않는다 — §7.3).
    /// </summary>
    public void Clear()
    {
        lock (_gate)
        {
            _queue.Clear();
            _current = null;
            _elapsed = 0;
            _held = false;

            // 진행 중인 이동을 세대 차이로 끊는다: 기계는 지금 자리에 그대로 선다.
            _generation++;

            // 다시 계획하는 기준은 기계가 실제로 서 있는 자리다.
            PlannedPosition = (_machine.X, _machine.Y, _machine.Z);
        }

        for (int i = 0; i < _config.PlanBufferSize; i++)
            _free.Release();
    }

    /// <summary>대기 중인 이동이 모두 끝날 때까지 기다린다(테스트·동기화용).</summary>
    public async Task WaitUntilIdleAsync(TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(10));

        while (IsBusy && DateTime.UtcNow < deadline)
            await Task.Delay(5).ConfigureAwait(false);
    }

    public void Dispose()
    {
        _cts.Cancel();
        try { _pump.Wait(TimeSpan.FromSeconds(1)); } catch { }
        _cts.Dispose();
        _work.Dispose();
        _free.Dispose();
    }

    // ── Execution ────────────────────────────────────────────────────────────────

    private async Task PumpAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                await _work.WaitAsync(_cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            Move? move;

            lock (_gate)
            {
                move = _queue.Count > 0 ? _queue.Dequeue() : null;
                _current = move;
                _elapsed = 0;
            }

            if (move is null)
                continue;

            await RunAsync(move.Value).ConfigureAwait(false);

            lock (_gate)
            {
                // Clear() 가 이미 치웠으면 여기서 되살리지 않는다.
                if (_current is { } current && current.Generation == move.Value.Generation)
                    _current = null;
            }

            _free.Release();

            // The pump parks the machine only when it was the movement that took it out of Idle: a
            // pending manual tool change holds the Tool state until the operator confirms it (§8),
            // and the previous move ending must not wipe that. The `ok` for a move goes out when
            // the planner accepts it, so the M6 that parked the machine was usually interpreted
            // while that move was still running — every sender then saw Idle instead of Tool.
            // An alarm is the same kind of state: the failed probe that raised it ends its move and
            // immediately sets Alarm, and the move ending must not unlock the machine — only `$X` does.
            if (!IsBusy && !_machine.ToolChangePending && _machine.State != GrblState.Alarm)
                _machine.SetState(GrblState.Idle);
        }
    }

    private async Task RunAsync(Move move)
    {
        // 조그는 자기 상태(Jog)를 유지한다. 공구 교체 대기 중이면 그 상태가 우선이다.
        if (_machine.State != GrblState.Jog && !_machine.ToolChangePending)
            _machine.SetState(GrblState.Run);

        // 진행률은 **실제 경과 시간**으로 잰다. 틱 수를 세면(`_elapsed += 10`) 실제 틱이
        // `Task.Delay(10)` 의 해상도(~15.6ms) 때문에 길어져 이동이 명목 시간의 65% 속도로만
        // 흘러간다 — 이동 시간도 보간 위치도 실제와 어긋난다. 홀드 중에는 시간이 흐르지
        // 않으므로 진행이 그 자리에 멈추고, 사이클 시작이 남은 구간을 잇는다(§7.3).
        var clock = System.Diagnostics.Stopwatch.StartNew();
        double lastTick = 0d;

        while (!_cts.IsCancellationRequested)
        {
            double elapsed;
            bool moving;

            lock (_gate)
            {
                if (move.Generation != _generation)
                    return;   // Clear() 가 끊었다

                double now = clock.Elapsed.TotalMilliseconds;
                double sinceLastTick = now - lastTick;
                lastTick = now;

                if (!_held)
                    _elapsed += sinceLastTick;

                elapsed = _elapsed;
                moving = !_held;
            }

            if (elapsed >= move.Milliseconds)
                break;

            if (moving)
            {
                var at = At(move, move.Milliseconds <= 0d ? 1d : elapsed / move.Milliseconds);
                _machine.MoveTo(at.X, at.Y, at.Z);
            }

            await Task.Delay(TickMilliseconds, _cts.Token).ConfigureAwait(false);
        }

        lock (_gate)
        {
            if (move.Generation != _generation)
                return;
        }

        // 마지막 위치는 정확히 목표로 맞춘다(보간 오차 누적 방지).
        _machine.MoveTo(move.To.X, move.To.Y, move.To.Z);
    }

    private static (double X, double Y, double Z) At(Move move, double progress)
    {
        double t = Math.Clamp(progress, 0d, 1d);

        return (move.From.X + (move.To.X - move.From.X) * t,
                move.From.Y + (move.To.Y - move.From.Y) * t,
                move.From.Z + (move.To.Z - move.From.Z) * t);
    }

    /// <summary>이동 시간(ms): 거리 ÷ 속도. 래피드와 미지정 이송은 설정의 래피드 속도를 쓴다.</summary>
    private double MillisecondsFor((double X, double Y, double Z) from, (double X, double Y, double Z) to,
                                   double feedRate, bool isRapid)
    {
        double dx = to.X - from.X;
        double dy = to.Y - from.Y;
        double dz = to.Z - from.Z;
        double distance = System.Math.Sqrt(dx * dx + dy * dy + dz * dz);

        if (distance < 0.0001d)
            return 0d;

        double rate = (isRapid || feedRate <= 0d)
            ? _config.RapidFeedRate * (_machine.RapidOverride / 100d)
            : feedRate * (_machine.FeedOverride / 100d);

        if (rate <= 0d)
            rate = 1d;

        // mm ÷ (mm/min) × 60000 = ms. 시뮬레이터가 감당할 수 있게 30초로 자른다.
        return Math.Clamp(distance / rate * 60000d, 0d, 30000d);
    }

    private readonly record struct Move((double X, double Y, double Z) From,
                                        (double X, double Y, double Z) To,
                                        double Milliseconds,
                                        int Generation);
}
