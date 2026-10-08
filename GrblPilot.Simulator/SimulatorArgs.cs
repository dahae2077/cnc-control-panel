using System.Globalization;

namespace GrblPilot.Simulator;

/// <summary>
/// 시뮬레이터 CLI 인자를 <see cref="SimulatorConfig"/> 에 반영한다.
/// </summary>
/// <remarks>
/// <see cref="Program"/> 이 콘솔과 수명주기에 묶여 있으면 인자 규칙을 실행으로 확인할 수 없다.
/// 그래서 "옵션이 무엇을 뜻하는가"는 여기가 소유하고, Program 은 띄우고 내리는 일만 한다.
/// </remarks>
public static class SimulatorArgs
{
    /// <summary>옵션을 설정에 반영한다.</summary>
    /// <param name="args">명령줄 인자.</param>
    /// <param name="config">반영 대상 — 실패한 옵션은 건드리지 않는다.</param>
    /// <returns>오류 메시지, 정상이면 <c>null</c>.</returns>
    public static string? Apply(string[] args, SimulatorConfig config)
    {
        for (int i = 0; i < args.Length; i++)
        {
            string option = args[i];

            switch (option)
            {
                // Program 이 먼저 처리한다(서버를 띄우지 않고 끝난다).
                case "--help":
                case "-h":
                case "--version":
                case "-v":
                    break;

                case "--port":
                case "-p":
                    if (!TryTakeNumber(args, ref i, out int port))
                        return $"{option} needs a port number.";

                    if (port is < 1 or > 65535)
                        return $"Invalid port: {port} (1-65535)";

                    config.Port = port;
                    break;

                case "--plan-buffer":
                case "-b":
                    if (!TryTakeNumber(args, ref i, out int blocks))
                        return $"{option} needs a block count.";

                    if (blocks < 1)
                        return $"Invalid plan buffer size: {blocks} (1 block or more)";

                    // 1 = 라인 단위 동기: `ok` 가 앞선 이동이 끝난 뒤에 나가므로 송신자의 진행이
                    // 축 이송과 함께 간다(수동 테스트용). 기본 15 는 실제 컨트롤러와 같다.
                    config.PlanBufferSize = blocks;
                    break;

                default:
                    return $"Unknown option: {option}";
            }
        }

        return null;
    }

    /// <summary>옵션 뒤의 숫자를 꺼낸다. 값이 없거나 숫자가 아니면 false(인덱스는 그대로).</summary>
    private static bool TryTakeNumber(string[] args, ref int index, out int value)
    {
        value = 0;

        if (index + 1 >= args.Length)
            return false;

        string text = args[++index];
        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }
}
