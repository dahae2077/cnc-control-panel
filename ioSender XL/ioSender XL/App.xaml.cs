/*
 * App.xaml.cs - part of Grbl Code Sender
 *
 * v0.37 / 2022-02-20 / Io Engineering (Terje Io)
 *
 */

/*

Copyright (c) 2019-2022, Io Engineering (Terje Io)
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

using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Xml;
using CNC.Core;

namespace GCode_Sender
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        [DllImport("kernel32.dll")]
        private static extern bool AllocConsole();

        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int dwProcessId);

        private const int ATTACH_PARENT_PROCESS = -1;

        public App()
        {
            // Attach to parent console if available, otherwise allocate a new one
            if (!AttachConsole(ATTACH_PARENT_PROCESS))
                AllocConsole();

            Console.WriteLine("ioSender starting...");

            AppDomain.CurrentDomain.UnhandledException += CurrentDomainOnUnhandledException;
            Application.Current.DispatcherUnhandledException += DispatcherOnUnhandledException;
            TaskScheduler.UnobservedTaskException += TaskSchedulerOnUnobservedTaskException;
        }

        public ResourceDictionary ThemeDictionary
        {
            // You could probably get it via its name with some query logic as well.
            get { return Resources.MergedDictionaries[0]; }
        }

        public void ChangeTheme(Uri uri)
        {
            ThemeDictionary.MergedDictionaries.Clear();
            ThemeDictionary.MergedDictionaries.Add(new ResourceDictionary() { Source = uri });
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            try
            {
            // Initialize diagnostics early
            Diagnostics.EnableBindingTrace = true;
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            Diagnostics.Initialize(baseDir);

            string[] args = Environment.GetCommandLineArgs();

            int p = 0, lng = 0;
            while (p < args.GetLength(0)) switch (args[p++])
            {
                case "-locale":
                    if (p < args.GetLength(0))
                        lng = p;
                    break;
                case "-diag":
                    Diagnostics.EnableBindingTrace = true;
                    break;
                default: break;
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

            Diagnostics.Write("Startup", string.Format("Locale={0} EnableBindingTrace={1}", CNC.Core.Resources.Locale, Diagnostics.EnableBindingTrace));
            Console.WriteLine(string.Format("[Startup] Locale={0} EnableBindingTrace={1}", CNC.Core.Resources.Locale, Diagnostics.EnableBindingTrace));

            base.OnStartup(e);
            }
            catch (Exception ex)
            {
                Console.WriteLine(string.Format("[FATAL] OnStartup failed: {0}", ex.ToString()));
                Diagnostics.Write("Fatal", ex.ToString());
                CNC.Core.MessageBoxBridge.Show(string.Format("Fatal startup error:\n{0}\n\nCheck console and Logs\\ for details.", ex.Message), "Startup Error");
                Environment.Exit(-1);
            }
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
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string iniPath = System.IO.Path.Combine(baseDir, "App.config");
                if (!File.Exists(iniPath))
                {
                    iniPath = System.IO.Path.Combine(baseDir, "ioSender.dll.config");
                    if (!File.Exists(iniPath))
                        return null;
                }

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

        private void LogException(string source, Exception ex)
        {
            string msg = string.Format("[{0}] {1}", source, ex.ToString());
            Console.WriteLine(msg);
            Diagnostics.Write("Exception", msg);
        }

        private void CurrentDomainOnUnhandledException(object sender, UnhandledExceptionEventArgs args)
        {
            Exception ex = args.ExceptionObject as Exception;
            LogException("CurrentDomain", ex);

            string msg = "Unhandled exception occured: " + ex.Message;
            msg += "\n\nDetails logged to console and log file.";
            CNC.Core.MessageBoxBridge.Show(msg, "CurrentDomainException");
        }

        private void DispatcherOnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs args)
        {
            args.Handled = true;

            Exception ex = args.Exception;
            LogException("Dispatcher", ex);

            string msg = "Unhandled exception occured: " + ex.Message;
            msg += "\n\nDetails logged to console and log file.";
            CNC.Core.MessageBoxBridge.Show(msg, "DispatcherException");
            Environment.Exit(-1);
        }

        private void TaskSchedulerOnUnobservedTaskException(object sender, UnobservedTaskExceptionEventArgs args)
        {
            args.SetObserved();

            Exception ex = args.Exception.GetBaseException();
            LogException("TaskScheduler", ex);

            string msg = "Unhandled exception occured: " + ex.Message;
            msg += "\n\nDetails logged to console and log file.";
            CNC.Core.MessageBoxBridge.Show(msg, "TaskSchedulerException");
        }
    }
}
