/*
 * LanguageViewModel.cs - part of ioSender UI library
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

using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ioSender.UI.ViewModels;

/// <summary>
/// ViewModel for language selection and culture management.
/// </summary>
public partial class LanguageViewModel : ObservableObject
{
    public LanguageViewModel()
    {
        // Default to 한국어 (ko-KR)
        _selectedLanguage = Languages.Find(l => l.Code == "ko-KR");
        _currentCulture = _selectedLanguage?.Code ?? "ko-KR";
    }

    /// <summary>Available languages.</summary>
    public List<LanguageItem> Languages { get; } = new()
    {
        new LanguageItem("en-US", "English"),
        new LanguageItem("ko-KR", "한국어"),
        new LanguageItem("ja-JP", "日本語"),
        new LanguageItem("de-DE", "Deutsch"),
        new LanguageItem("fr-FR", "Français"),
        new LanguageItem("it-IT", "Italiano"),
        new LanguageItem("nl-NL", "Nederlands"),
        new LanguageItem("pt-BR", "Português"),
        new LanguageItem("ru-RU", "Русский"),
        new LanguageItem("zh-CN", "中文"),
    };

    [ObservableProperty]
    private LanguageItem? _selectedLanguage;

    [ObservableProperty]
    private string _currentCulture = "ko-KR";

    /// <summary>
    /// Change the active language culture.
    /// </summary>
    [RelayCommand]
    private void ChangeLanguage(LanguageItem lang)
    {
        if (lang is null) return;

        CurrentCulture = lang.Code;
        SelectedLanguage = lang;
        // The actual culture switch will take effect on app restart.
    }

    /// <summary>
    /// Represents a single language option with a culture code and display name.
    /// </summary>
    public partial class LanguageItem : ObservableObject
    {
        public LanguageItem(string code, string name)
        {
            Code = code;
            Name = name;
        }

        public string Code { get; }
        public string Name { get; }

        public override string ToString() => $"{Name} ({Code})";
    }
}
