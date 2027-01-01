/*
 * DiagnosticReportWindow.xaml.cs - part of GrblPilot App (WPF)
 *
 * Shared dialog for both manual firmware $DIAG exports and unhandled
 * control-panel exceptions.
 */

using System.IO;
using System.Text;
using System.Windows;
using GrblPilot.App.Services;
using GrblPilot.Core.Diagnostics;
using Microsoft.Win32;

namespace GrblPilot.App.Features.Diagnostics;

public partial class DiagnosticReportWindow : Window
{
    private DiagnosticReportBundle _bundle;
    private readonly DiagnosticReportService _service;
    private readonly string _defaultLogDir;

    public DiagnosticReportWindow(
        DiagnosticReportBundle bundle,
        DiagnosticReportService service,
        string defaultLogDir)
    {
        InitializeComponent();
        _bundle = bundle;
        _service = service;
        _defaultLogDir = defaultLogDir;
        ApplyBundle();
    }

    private void ApplyBundle()
    {
        SourceBadgeText.Text = _bundle.SourceLabel;
        TitleText.Text = _bundle.Title;
        SummaryText.Text = _bundle.Summary;
        RefreshButton.IsEnabled = _service.IsControllerConnected;
        PreviewBox.Text = _bundle.BuildTextReport();
    }

    private void OnNoteChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        _bundle.UserNote = NoteBox.Text ?? string.Empty;
        PreviewBox.Text = _bundle.BuildTextReport();
    }

    private void OnConsentChanged(object sender, RoutedEventArgs e)
    {
        bool consented = ConsentCheck.IsChecked == true;
        _bundle.UserConsent = consented;
        CopyButton.IsEnabled = consented;
        SaveButton.IsEnabled = consented;
        // Send button stays disabled until a transport endpoint is wired.
        SendButton.IsEnabled = false;
        PreviewBox.Text = _bundle.BuildTextReport();
    }

    private async void OnRefreshFirmwareClick(object sender, RoutedEventArgs e)
    {
        RefreshButton.IsEnabled = false;
        StatusText.Text = "펌웨어 진단 데이터($I, $DIAG, $$) 수집 중...";
        try
        {
            var refreshed = await _service.CollectAsync(
                _bundle.Source == DiagnosticReportSource.App && _service.IsControllerConnected
                    ? DiagnosticReportSource.Combined
                    : _bundle.Source,
                _bundle.Title,
                _bundle.Summary,
                exception: null);

            refreshed.UnhandledExceptionText = _bundle.UnhandledExceptionText;
            refreshed.UserNote = _bundle.UserNote;
            refreshed.UserConsent = _bundle.UserConsent;
            _bundle = refreshed;
            ApplyBundle();
            StatusText.Text = _bundle.FirmwareCollectError is null
                ? "펌웨어 진단 데이터 갱신 완료."
                : $"일부 수집 실패: {_bundle.FirmwareCollectError}";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"수집 실패: {ex.Message}";
        }
        finally
        {
            RefreshButton.IsEnabled = _service.IsControllerConnected;
        }
    }

    private void OnCopyClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(_bundle.BuildTextReport());
            StatusText.Text = "클립보드에 복사했습니다.";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"복사 실패: {ex.Message}";
        }
    }

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_defaultLogDir);
        var dlg = new SaveFileDialog
        {
            Title = "진단 리포트 저장",
            InitialDirectory = _defaultLogDir,
            FileName = $"diag_{DateTime.Now:yyyyMMdd_HHmmss}.txt",
            Filter = "텍스트 파일 (*.txt)|*.txt|모든 파일 (*.*)|*.*"
        };

        if (dlg.ShowDialog(this) != true)
            return;

        try
        {
            File.WriteAllText(dlg.FileName, _bundle.BuildTextReport(), Encoding.UTF8);
            StatusText.Text = $"저장 완료: {dlg.FileName}";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"저장 실패: {ex.Message}";
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
