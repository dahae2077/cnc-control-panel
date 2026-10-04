/*
 * LanguageViewModel.cs - part of ioSender UI library
 *
 * ViewModel for language selection and culture management.
 *
 * v0.01 / 2025-07-15 / Io Engineering (Terje Io)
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

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.AppConfig;

/// <summary>
/// ViewModel for language selection. The list is driven by
/// <see cref="ILocalizationService.SupportedCultures"/>, so the dialog can only offer
/// languages the UI can actually display, and selecting one switches immediately.
/// </summary>
public partial class LanguageViewModel : ObservableObject
{
    private readonly ILocalizationService? _localization;

    public LanguageViewModel(ILocalizationService? localization = null)
    {
        _localization = localization;

        Languages = LanguageOption.FromCultures(localization?.SupportedCultures ?? DefaultCultures);
        _selectedLanguage = Languages.FirstOrDefault();
        _currentCulture = localization?.CurrentCulture ?? _selectedLanguage?.Code ?? DefaultCulture;
    }

    /// <summary>Cultures used when no localisation service is available.</summary>
    private static readonly string[] DefaultCultures = [DefaultCulture];

    private const string DefaultCulture = "ko-KR";

    /// <summary>Available languages, in the order the localisation service supports them.</summary>
    public IReadOnlyList<LanguageOption> Languages { get; }

    [ObservableProperty]
    private LanguageOption? _selectedLanguage;

    [ObservableProperty]
    private string _currentCulture = DefaultCulture;

    /// <summary>
    /// Change the active language culture.
    /// </summary>
    [RelayCommand]
    private void ChangeLanguage(LanguageOption lang)
    {
        if (lang is null)
            return;

        SelectedLanguage = lang;
        CurrentCulture = lang.Code;
        _localization?.Apply(lang.Code);
    }

    /// <summary>Applies the culture when the selection changes (dialog use).</summary>
    partial void OnSelectedLanguageChanged(LanguageOption? value)
    {
        if (value is null || value.Code == CurrentCulture)
            return;

        CurrentCulture = value.Code;
        _localization?.Apply(value.Code);
    }
}
