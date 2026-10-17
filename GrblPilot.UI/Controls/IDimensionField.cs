/*
 * IDimensionField.cs - part of ioSender UI library
 *
 * What a drawn dimension box offers the panel that places it — the shape the lathe and milling wizard
 * field view models share.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

using System.ComponentModel;

namespace GrblPilot.UI.Controls;

/// <summary>
/// 그림 위에 얹히는 치수 상자 하나가 패널에 제공하는 것.
/// </summary>
/// <remarks>
/// 선반 마법사와 밀링 마법사의 숫자 상자는 같은 일을 한다 — 자기 이름과 값을 들고, 지금 조작의
/// 그림이 그 치수를 그리는지를 안다. 그 셋만 계약으로 꺼내 두면 상자를 배치하는 패널 코드가 하나가 된다
/// (<see cref="GrblPilot.UI.Controls"/> 쪽 계약, 구현은 WPF 헤드의 <c>DimensionFieldPanel</c>).
/// 배치가 바뀌면(<see cref="IsPlaced"/>) 패널이 다시 배치해야 하므로 변경 통지도 계약에 든다.
/// </remarks>
public interface IDimensionField : INotifyPropertyChanged
{
    /// <summary>시나리오가 이 상자를 찾는 ID.</summary>
    string AutomationId { get; }

    /// <summary>상자 앞에 붙는 이름(예: 지름, 길이).</summary>
    string Name { get; }

    /// <summary>
    /// 운용자가 고치는 값. 문자열인 것은 의도다 — 커밋 시점(Enter, 상자를 벗어남)은 상자가 정하고,
    /// "100" 을 치는 동안 세 번 바뀌지 않는다.
    /// </summary>
    string Value { get; set; }

    /// <summary>지금 조작의 그림이 이 치수를 그리는가. 거짓이면 상자를 화면에서 감춘다.</summary>
    bool IsPlaced { get; }
}
