/*
 * DiagnosticReportWindow.xaml.cs - part of GrblPilot App (WPF)
 *
 * Shared dialog for both manual firmware $DIAG exports and unhandled
 * control-panel exceptions. Shows package entries, opens individual files
 * on double-click, and exports the bundle as a ZIP archive.
 */

using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Input;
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
        EntriesList.ItemsSource = _bundle.GetPackageEntries();
    }

    private void OnNoteChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        _bundle.UserNote = NoteBox.Text ?? string.Empty;
        EntriesList.ItemsSource = _bundle.GetPackageEntries();
    }

    private void OnConsentChanged(object sender, RoutedEventArgs e)
    {
        bool consented = ConsentCheck.IsChecked == true;
        _bundle.UserConsent = consented;
        SaveButton.IsEnabled = consented;
        SendButton.IsEnabled = false;
        EntriesList.ItemsSource = _bundle.GetPackageEntries();
    }

    private void OnEntryDoubleClick(object sender, MouseButtonEventArgs e) => OpenSelectedEntry();

    private void OnOpenSelectedClick(object sender, RoutedEventArgs e) => OpenSelectedEntry();

    private void OpenSelectedEntry()
    {
        if (EntriesList.SelectedItem is not DiagnosticPackageEntry entry)
            return;

        byte[]? bytes = _bundle.GetEntryBytes(entry.RelativePath);
        if (bytes is null)
        {
            StatusText.Text = $"열 수 있는 내용이 없습니다: {entry.RelativePath} ({entry.Status})";
            return;
        }

        try
        {
            string previewPath = Path.Combine(_defaultLogDir, "preview", entry.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            string? dir = Path.GetDirectoryName(previewPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            File.WriteAllBytes(previewPath, bytes);
            Process.Start(new ProcessStartInfo(previewPath) { UseShellExecute = true });
            StatusText.Text = $"파일을 열었습니다: {entry.RelativePath}";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"파일 열기 실패: {ex.Message}";
        }
    }

    private async void OnRefreshFirmwareClick(object sender, RoutedEventArgs e)
    {
        RefreshButton.IsEnabled = false;
        StatusText.Text = "펌웨어 진단 데이터($I, $DIAG, ?/$G/$#, $$) 수집 중...";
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

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_defaultLogDir);
        var dlg = new SaveFileDialog
        {
            Title = "진단 패키지 저장",
            InitialDirectory = _defaultLogDir,
            FileName = $"diag_{DateTime.Now:yyyyMMdd_HHmmss}.zip",
            Filter = "ZIP 아카이브 (*.zip)|*.zip|모든 파일 (*.*)|*.*"
        };

        if (dlg.ShowDialog(this) != true)
            return;

        try
        {
            _bundle.WriteZipArchive(dlg.FileName);
            StatusText.Text = $"ZIP 저장 완료: {dlg.FileName}";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"저장 실패: {ex.Message}";
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
