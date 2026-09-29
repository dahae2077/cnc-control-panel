
/*
 * MainWindow.xaml.cs - part of Grbl Code Sender
 *
 * v0.46 / 2025-05-15 / Io Engineering (Terje Io)
 *
 */

/*

Copyright (c) 2019-2024, Io Engineering (Terje Io)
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
using System.Windows;
using CNC.Core;
using CNC.Controls;
using System.Collections.Generic;
using System.Threading;
using System.IO;
using Microsoft.Win32;

namespace Grbl_Config_App
{

    public partial class MainWindow : Window
    {
        private const string version = "2.0.46";
        public static UIViewModel UIViewModel { get; } = new UIViewModel();

        public MainWindow()
        {
            CNC.Core.Resources.Path = AppDomain.CurrentDomain.BaseDirectory;

            InitializeComponent();
            Title = string.Format(Title, version);

            int res;
            if ((res = AppConfig.Settings.SetupAndOpen(Title, (GrblViewModel)DataContext, App.Current.Dispatcher)) == 1)
                Environment.Exit(res); // only exit on config failure, not connection failure

            CNC.Core.Grbl.GrblViewModel = (GrblViewModel)DataContext;
        }

        #region UIEvents

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            // Apply Korean UI if needed
            if (CNC.Core.Resources.Locale != "en-US")
            {
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new System.Action(() =>
                {
                    ApplyLocalizedUI();
                }));
            }

            if (Comms.com != null && Comms.com.IsOpen)
            {
                System.Threading.Thread.Sleep(50);
                Comms.com.PurgeQueue();

                using (new UIUtils.WaitCursor())
                {
                    GrblInfo.Get();
                    GrblSettings.Load();
                }

                halsettings.IsEnabled = grblsettings.IsEnabled = GrblInfo.IsGrblHAL && GrblInfo.Build >= 20210819;
                grblalarms.IsEnabled = grblerrors.IsEnabled = GrblInfo.IsGrblHAL && GrblInfo.Build >= 20210823;

                configView.Activate(true, ViewType.Startup);
            }
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            configView.Activate(false, ViewType.Shutdown);

            if (Comms.com != null)
            {
                using (new UIUtils.WaitCursor()) // disconnecting from websocket may take some time...
                {
                   Comms.com.Close();
                }
            }
        }

        private void exitMenuItem_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void Connection_Connect_Click(object sender, RoutedEventArgs e)
        {
            if (Comms.com != null && Comms.com.IsOpen)
                return;

            int res = AppConfig.Settings.OpenConnection(Title, (GrblViewModel)DataContext, App.Current.Dispatcher, true);
            if (res == 0)
            {
                menuDisconnect.IsEnabled = true;
                configView.Activate(true, ViewType.Startup);
            }
        }

        private void Connection_Disconnect_Click(object sender, RoutedEventArgs e)
        {
            if (Comms.com == null || !Comms.com.IsOpen)
                return;

            configView.Activate(false, ViewType.Shutdown);

            Comms.com.DataReceived -= (DataContext as GrblViewModel).DataReceived;
            Comms.com.Close();
            (DataContext as GrblViewModel).IsReady = false;
            menuDisconnect.IsEnabled = false;
        }

        private void Language_Click(object sender, RoutedEventArgs e)
        {
            var menuItem = sender as MenuItem;
            if (menuItem == null) return;

            string lang = menuItem.Tag as string;
            if (string.IsNullOrEmpty(lang)) return;

            if (AppConfig.Settings.Base.Language == lang) return;

            AppConfig.Settings.Base.Language = lang;
            AppConfig.Settings.Save();

            string msg = CNC.Core.Resources.Locale == "ko-KR"
                ? string.Format("언어가 {0}(으)로 변경되었습니다. 변경사항을 적용하려면 애플리케이션을 다시 시작하세요.", lang)
                : string.Format("Language changed to {0}. Please restart the application for the change to take effect.", lang);
            CNC.Core.MessageBoxBridge.Show(msg,
                CNC.Core.Resources.Locale == "ko-KR" ? "언어" : "Language", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        void aboutMenuItem_Click(object sender, RoutedEventArgs e)
        {
            About about = new About(Title) { Owner = Application.Current.MainWindow };
            about.DataContext = DataContext;
            about.ShowDialog();
        }

        #endregion

        private void ApplyLocalizedUI()
        {
            if (CNC.Core.Resources.Locale == "ko-KR")
            {
                // Top menus
                menuFile.Header = "파일(_F)";
                menuConnection.Header = "연결(_C)";
                menuLanguage.Header = "언어(_L)";

                // File menu items
                SetMenuItemHeader(menuFile, 0, "정보(_A)");
                SetMenuItemHeader(menuFile, 1, "GrblHAL 설정 정보 가져오기(_H)");
                SetMenuItemHeader(menuFile, 2, "Grbl 설정 정보 가져오기(_G)");
                SetMenuItemHeader(menuFile, 3, "Grbl 알람 정보 가져오기(_L)");
                SetMenuItemHeader(menuFile, 4, "Grbl 오류 정보 가져오기(_E)");
                SetMenuItemHeader(menuFile, 5, "종료(_X)");

                // Connection menu items
                SetMenuItemHeader(menuConnection, 0, "연결(_C)...");
                SetMenuItemHeader(menuConnection, 1, "연결 해제(_D)");
            }
        }

        private static void SetMenuItemHeader(MenuItem parent, int index, string header)
        {
            if (index < parent.Items.Count)
            {
                var item = parent.Items[index] as MenuItem;
                if (item != null && header != null)
                    item.Header = header;
            }
        }

        private void getHalSettingsItem_Click(object sender, RoutedEventArgs e)
        {
            bool getExtended = GrblInfo.ExtendedProtocol && GrblInfo.Build >= 20200716;

            var g = new Settings();

            if(g.Load(DataContext as GrblViewModel, "$ESH"))
            {
                SaveFileDialog saveDialog = new SaveFileDialog()
                {
                    Filter = "Tab separated file (*.txt)|*.txt",
                    AddExtension = true,
                    DefaultExt = ".txt",
                    ValidateNames = true,
                    Title = CNC.Core.Resources.Locale == "ko-KR" ? "GrblHAL 설정 정보를 탭으로 구분된 형식으로 저장" : "Save setting information in grblHAL tab separated format"
                };

                if (saveDialog.ShowDialog() == true)
                    g.Backup(saveDialog.FileName);
            }
        }

        private void getGrblSettingsItem_Click(object sender, RoutedEventArgs e)
        {
            bool getExtended = GrblInfo.ExtendedProtocol && GrblInfo.Build >= 20200716;

            var g = new Settings();

            if (g.Load(DataContext as GrblViewModel, "$ESG"))
            {
                SaveFileDialog saveDialog = new SaveFileDialog()
                {
                    Filter = "Comma separated file (*.csv)|*.csv",
                    AddExtension = true,
                    DefaultExt = ".csv",
                    ValidateNames = true,
                    Title = CNC.Core.Resources.Locale == "ko-KR" ? "Grbl 설정 정보를 CSV 형식으로 저장" : "Save setting information in Grbl .csv format"
                };

                if (saveDialog.ShowDialog() == true)
                    g.Backup(saveDialog.FileName);
            }
        }

        private void getGrblAlarmsItem_Click(object sender, RoutedEventArgs e)
        {
            bool getExtended = GrblInfo.ExtendedProtocol && GrblInfo.Build >= 20200716;

            var g = new Settings();

            if (g.Load(DataContext as GrblViewModel, "$EAG"))
            {
                SaveFileDialog saveDialog = new SaveFileDialog()
                {
                    Filter = "Comma separated file (*.csv)|*.csv",
                    AddExtension = true,
                    DefaultExt = ".csv",
                    ValidateNames = true,
                    Title = CNC.Core.Resources.Locale == "ko-KR" ? "Grbl 알람 코드를 CSV 형식으로 저장" : "Save alarm codes in Grbl .csv format"
                };

                if (saveDialog.ShowDialog() == true)
                    g.Backup(saveDialog.FileName);
            }
        }

        private void getGrblErrorsItem_Click(object sender, RoutedEventArgs e)
        {
            bool getExtended = GrblInfo.ExtendedProtocol && GrblInfo.Build >= 20200716;

            var g = new Settings();

            if (g.Load(DataContext as GrblViewModel, "$EEG"))
            {
                SaveFileDialog saveDialog = new SaveFileDialog()
                {
                    Filter = "Comma separated file (*.csv)|*.csv",
                    AddExtension = true,
                    DefaultExt = ".csv",
                    ValidateNames = true,
                    Title = CNC.Core.Resources.Locale == "ko-KR" ? "Grbl 오류 코드를 CSV 형식으로 저장" : "Save error codes in Grbl .csv format"
                };

                if (saveDialog.ShowDialog() == true)
                    g.Backup(saveDialog.FileName);
            }
        }
    }

    public class Settings
    {
        List<string> settings = new List<string>();

        public bool Load(GrblViewModel model, string cmd)
        {
            bool? res = null;
            CancellationToken cancellationToken = new CancellationToken();

            Comms.com.PurgeQueue();

            model.Silent = true;

                new Thread(() =>
                {
                    res = WaitFor.AckResponse<string>(
                        cancellationToken,
                        response => ProcessDetail(response),
                        a => model.OnResponseReceived += a,
                        a => model.OnResponseReceived -= a,
                        400, () => Comms.com.WriteCommand(cmd));
                }).Start();

                while (res == null)
                    EventUtils.DoEvents();

            return settings.Count > 0;
        }

        public void Backup(string filename)
        {
            if (settings.Count > 0) try
            {
                StreamWriter file = new StreamWriter(filename);
                if (file != null)
                {
                    foreach (string s in settings)
                        file.WriteLine(s);

                    file.Close();
                }
            }
            catch
            {
            }
        }

        private void ProcessDetail(string data)
        {
            if (data != "ok")
            {
                settings.Add(data);
            }
        }
    }
}
