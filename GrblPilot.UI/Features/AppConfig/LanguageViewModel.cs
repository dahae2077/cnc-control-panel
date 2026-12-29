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

using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.AppConfig;

/// <summary>
/// Menu entry for one selectable UI language, carrying its own command and active state so a
/// submenu popup can bind directly without walking back up the visual tree.
/// </summary>
public sealed partial class LanguageMenuItem : ObservableObject
{
    public LanguageMenuItem(LanguageOption option, ICommand selectCommand)
    {
        Option = option;
        SelectCommand = selectCommand;
    }

    public LanguageOption Option { get; }

    public string Code => Option.Code;

    public string Name => Option.Name;

    public string AutomationId => $"shell.menu.settings.language.{Option.Code}";

    public ICommand SelectCommand { get; }

    [ObservableProperty]
    private bool _isActive;

    /// <summary>Re-raises <see cref="IsActive"/> so a checkable MenuItem cannot drop its mark.</summary>
    internal void RefreshActiveState() => OnPropertyChanged(nameof(IsActive));
}

/// <summary>
/// ViewModel for language selection. The list is driven by
/// <see cref="ILocalizationService.SupportedCultures"/>, so the dialog and menu can only offer
/// languages the UI can actually display, and selecting one switches immediately.
/// </summary>
public partial class LanguageViewModel : ObservableObject
{
    private readonly ILocalizationService? _localization;

    public LanguageViewModel(ILocalizationService? localization = null)
    {
        _localization = localization;

        Languages = LanguageOption.FromCultures(localization?.SupportedCultures ?? DefaultCultures);
        string initialCulture = localization?.CurrentCulture ?? Languages.FirstOrDefault()?.Code ?? DefaultCulture;
        _selectedLanguage = FindByCulture(initialCulture) ?? Languages.FirstOrDefault();
        _currentCulture = initialCulture;

        MenuItems = Languages
            .Select(lang => new LanguageMenuItem(lang, ChangeLanguageCommand))
            .ToList();
        UpdateActiveMenuItems();

        if (_localization is not null)
            _localization.CultureChanged += OnCultureChanged;
    }

    /// <summary>Cultures used when no localisation service is available.</summary>
    private static readonly string[] DefaultCultures = [DefaultCulture];

    private const string DefaultCulture = "ko-KR";

    /// <summary>Available languages, in the order the localisation service supports them.</summary>
    public IReadOnlyList<LanguageOption> Languages { get; }

    /// <summary>Menu entries for the settings language submenu.</summary>
    public IReadOnlyList<LanguageMenuItem> MenuItems { get; }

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

        bool changed = !string.Equals(CurrentCulture, lang.Code, StringComparison.OrdinalIgnoreCase);
        CurrentCulture = lang.Code;
        SelectedLanguage = lang;
        UpdateActiveMenuItems(notifyAll: true);
        if (changed)
            _localization?.Apply(lang.Code);
    }

    /// <summary>Applies the culture when the selection changes (dialog use).</summary>
    partial void OnSelectedLanguageChanged(LanguageOption? value)
    {
        if (value is null || value.Code == CurrentCulture)
            return;

        CurrentCulture = value.Code;
        UpdateActiveMenuItems();
        _localization?.Apply(value.Code);
    }

    private void OnCultureChanged(object? sender, string culture)
    {
        CurrentCulture = culture;
        var match = FindByCulture(culture);
        if (match is not null)
            SelectedLanguage = match;
        UpdateActiveMenuItems();
    }

    private LanguageOption? FindByCulture(string culture) =>
        Languages.FirstOrDefault(l => string.Equals(l.Code, culture, StringComparison.OrdinalIgnoreCase));

    private void UpdateActiveMenuItems(bool notifyAll = false)
    {
        foreach (var item in MenuItems)
        {
            bool active = string.Equals(item.Code, CurrentCulture, StringComparison.OrdinalIgnoreCase);
            if (item.IsActive != active)
                item.IsActive = active;
            else if (notifyAll)
                item.RefreshActiveState();
        }
    }
}
