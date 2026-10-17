/*
 * StepperCalibrationViewModel.cs - part of ioSender UI library
 *
 * Stepper steps/mm calibration wizard: jog the axis a known distance, measure how far it
 * actually moved, and write the corrected setting back to the controller.
 *
 * v0.03 / 2026-10-09 / Io Engineering (Terje Io)
 */

/*
Copyright (c) 2025, Io Engineering (Terje Io)
All rights reserved.

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

· Redistributions of source code must retain the above copyright notice, this
list of conditions and the following disclaimer.

· Redistributions in binary form must reproduce the above copyright notice, this
list of conditions and the following disclaimer in the documentation and/or
other materials provided with the distribution.

· Neither the name of the copyright holder nor the names of its contributors may
be used to endorse or promote products derived from this software without
specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Protocol;

namespace GrblPilot.UI.Features.ToolWindows;

/// <summary>
/// Stepper calibration wizard. The operator jogs an axis by a known distance, measures how far
/// the machine actually moved, and the corrected steps/mm is written back as the axis'
/// steps/mm setting: <c>corrected = current × commanded ÷ measured</c>.
/// </summary>
public partial class StepperCalibrationViewModel : ObservableObject
{
    /// <summary>First steps/mm setting: the X axis; the axes follow.</summary>
    private const int StepsPerMillimetreSettingBase = 100;

    /// <summary>Feedrate for the calibration jog — slow enough to measure by hand.</summary>
    private const int JogFeedrate = 500;

    private readonly IControllerProtocol _controller;
    private readonly IControllerSettings _settings;

    public StepperCalibrationViewModel(IControllerProtocol controller, IControllerSettings settings)
    {
        _controller = controller;
        _settings = settings;
    }

    // ── Axis selection ──────────────────────────────────

    /// <summary>Available axes for the ComboBox.</summary>
    public string[] Axes { get; } = ["X", "Y", "Z", "A", "B", "C"];

    /// <summary>Currently selected axis (default "X").</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SettingIndex))]
    private string _selectedAxis = "X";

    // ── Calibration data ────────────────────────────────

    /// <summary>Commanded move distance (mm).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CorrectedStepsPerMillimetre))]
    private double _distance = 10;

    /// <summary>Measured actual travel distance (mm).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CorrectedStepsPerMillimetre))]
    private double _measuredDistance;

    /// <summary>Steps/mm the controller reports for the selected axis (read on demand).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CorrectedStepsPerMillimetre))]
    private double _currentStepsPerMillimetre;

    /// <summary>Progress / result of the last action.</summary>
    [ObservableProperty]
    private string _statusMessage = string.Empty;

    /// <summary>
    /// The setting that holds the selected axis' steps/mm. An axis outside <see cref="Axes"/> falls
    /// back to X rather than landing on an unrelated setting.
    /// </summary>
    public int SettingIndex => StepsPerMillimetreSettingBase + Math.Max(0, Array.IndexOf(Axes, SelectedAxis));

    /// <summary>
    /// Steps/mm the axis should hold — the controller's value scaled by
    /// <c>commanded ÷ measured</c>. Zero until the current value has been read and a distance
    /// measured, so a half-filled form can never be saved.
    /// </summary>
    public double CorrectedStepsPerMillimetre =>
        CurrentStepsPerMillimetre > 0 && Distance > 0 && MeasuredDistance > 0
            ? CurrentStepsPerMillimetre * Distance / MeasuredDistance
            : 0;

    // ── Commands ────────────────────────────────────────

    /// <summary>Jog the selected axis in the positive direction by <see cref="Distance"/>.</summary>
    [RelayCommand]
    private Task GoPositiveAsync(CancellationToken ct) => JogAsync(Distance, ct);

    /// <summary>Jog the selected axis in the negative direction by <see cref="Distance"/>.</summary>
    [RelayCommand]
    private Task GoNegativeAsync(CancellationToken ct) => JogAsync(-Distance, ct);

    /// <summary>Read the selected axis' current steps/mm from the controller.</summary>
    [RelayCommand]
    private async Task ReadAsync(CancellationToken ct)
    {
        IReadOnlyList<ControllerSetting> settings = await _settings.LoadSettingsAsync(ct);
        ControllerSetting? setting = settings.FirstOrDefault(s => s.Id == SettingIndex);

        CurrentStepsPerMillimetre = setting is not null
            && double.TryParse(setting.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double steps)
                ? steps
                : 0;

        StatusMessage = CurrentStepsPerMillimetre > 0
            ? $"${SettingIndex} = {CurrentStepsPerMillimetre.ToString(CultureInfo.InvariantCulture)} steps/mm."
            : $"${SettingIndex} was not found in the controller's settings.";
    }

    /// <summary>Write the corrected steps/mm back as the axis' setting.</summary>
    [RelayCommand]
    private async Task SaveAsync(CancellationToken ct)
    {
        if (CorrectedStepsPerMillimetre <= 0)
        {
            StatusMessage = "Read the current value and enter the measured distance first.";
            return;
        }

        await _settings.SaveSettingAsync(SettingIndex, CorrectedStepsPerMillimetre, ct);

        CurrentStepsPerMillimetre = CorrectedStepsPerMillimetre;
        MeasuredDistance = 0;
        StatusMessage = $"${SettingIndex} saved as {CurrentStepsPerMillimetre.ToString(CultureInfo.InvariantCulture)} steps/mm.";
    }

    /// <summary>The correction belongs to one axis, so switching axes invalidates the reading.</summary>
    partial void OnSelectedAxisChanged(string value)
    {
        CurrentStepsPerMillimetre = 0;
        StatusMessage = string.Empty;
    }

    private Task JogAsync(double amount, CancellationToken ct) =>
        _controller.JogAsync(new JogCommand(SelectedAxis[0], amount, JogFeedrate), ct);
}
