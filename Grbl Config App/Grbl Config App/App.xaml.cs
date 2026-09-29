using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Markup;
using System.Xml;

namespace Grbl_Config_App
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            string[] args = Environment.GetCommandLineArgs();

            int p = 0, lng = 0;
            while (p < args.GetLength(0)) switch (args[p++])
            {
                case "-locale":
                    if (p < args.GetLength(0))
                        lng = p;
                    break;
            }

            if (lng > 0)
            {
                SetLanguage(args[lng]);
            }
            else
            {
                // Try to read saved language from config file
                string lang = ReadLanguageFromIni();
                if (!string.IsNullOrEmpty(lang))
                {
                    SetLanguage(lang);
                }
                else
                {
                    // Auto-detect from system UI language
                    string systemLang = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
                    switch (systemLang)
                    {
                        case "ko": SetLanguage("ko-KR"); break;
                        case "ja": SetLanguage("ja-JP"); break;
                        case "zh": SetLanguage("zh-CN"); break;
                        case "de": SetLanguage("de-DE"); break;
                        case "fr": SetLanguage("fr-FR"); break;
                        case "it": SetLanguage("it-IT"); break;
                        case "es": SetLanguage("es-ES"); break;
                        case "pt": SetLanguage("pt-BR"); break;
                        case "ru": SetLanguage("ru-RU"); break;
                    }
                }
            }

            base.OnStartup(e);
        }

        private static void SetLanguage(string culture)
        {
            try
            {
                var ci = new CultureInfo(culture);
                Thread.CurrentThread.CurrentUICulture =
                 Thread.CurrentThread.CurrentCulture =
                  CultureInfo.DefaultThreadCurrentCulture =
                   CultureInfo.DefaultThreadCurrentUICulture = ci;

                CNC.Core.Resources.Locale = culture;
                FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(ci.IetfLanguageTag)));
            }
            catch { }
        }

        private static string ReadLanguageFromIni()
        {
            try
            {
                string iniPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "App.config");
                if (!File.Exists(iniPath)) return null;

                using (var reader = XmlReader.Create(iniPath))
                {
                    while (reader.Read())
                    {
                        if (reader.NodeType == XmlNodeType.Element && reader.Name == "Language")
                        {
                            reader.Read();
                            return reader.Value;
                        }
                    }
                }
            }
            catch { }
            return null;
        }
    }
}
