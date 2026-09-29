/*
 * Diagnostics.cs - part of CNC Core library
 *
 * v1.0 / 2026-06-20 / Io Engineering (Terje Io) — mod
 *
 * Global diagnostics infrastructure for:
 *   - WPF binding trace collection
 *   - LibStrings loading state tracking
 *   - General trace logging with file output
 */

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace CNC.Core
{
    public static class Diagnostics
    {
        private static readonly object _lock = new object();
        private static readonly List<TraceEntry> _entries = new List<TraceEntry>();
        private static string _logFilePath;
        private static bool _initialized;

        public struct TraceEntry
        {
            public DateTime Timestamp;
            public string Category;
            public string Message;
        }

        public struct LibStringsState
        {
            public string Module;
            public string Locale;
            public string FilePath;
            public bool FileExists;
            public bool LoadSuccess;
            public int KeyCount;
            public string Error;
        }

        public static List<LibStringsState> LibStringsStates { get; } = new List<LibStringsState>();
        public static IReadOnlyList<TraceEntry> Entries => _entries.AsReadOnly();
        public static string LogFilePath => _logFilePath;
        public static bool EnableBindingTrace { get; set; }

        /// <summary>Initialize diagnostics: set up log file and WPF binding trace.</summary>
        public static void Initialize(string baseDirectory)
        {
            if (_initialized) return;
            lock (_lock)
            {
                if (_initialized) return;
                _initialized = true;

                string logDir = Path.Combine(baseDirectory, "Logs");
                Directory.CreateDirectory(logDir);
                _logFilePath = Path.Combine(logDir, string.Format("ioSender_diag_{0:yyyyMMdd_HHmmss}.log", DateTime.Now));

                try
                {
                    // WPF binding trace — collect to our own listener
                    if (EnableBindingTrace)
                    {
                        PresentationTraceSources.Refresh();
                        PresentationTraceSources.DataBindingSource.Listeners.Clear();
                        PresentationTraceSources.DataBindingSource.Listeners.Add(new DiagnosticsTraceListener());
                        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Warning;
                    }
                }
                catch { }

                Write("Diagnostics", "Initialized. Log: " + _logFilePath);
            }
        }

        /// <summary>Record a trace entry.</summary>
        public static void Write(string category, string message)
        {
            var entry = new TraceEntry
            {
                Timestamp = DateTime.Now,
                Category = category,
                Message = message
            };

            lock (_lock) { _entries.Add(entry); }

            // Also write to log file
            if (_logFilePath != null)
            {
                try
                {
                    File.AppendAllText(_logFilePath,
                        string.Format("{0:HH:mm:ss.fff} [{1}] {2}\n", entry.Timestamp, category, message));
                }
                catch { }
            }
        }

        /// <summary>Record LibStrings loading state.</summary>
        public static void RecordLibStrings(string module, string locale, string filePath, bool fileExists, bool loadSuccess, int keyCount, string error)
        {
            var state = new LibStringsState
            {
                Module = module,
                Locale = locale,
                FilePath = filePath,
                FileExists = fileExists,
                LoadSuccess = loadSuccess,
                KeyCount = keyCount,
                Error = error ?? ""
            };

            lock (_lock) { LibStringsStates.Add(state); }

            Write("LibStrings", string.Format("{0}: locale={1} file={2} exists={3} load={4} keys={5} err={6}",
                module, locale, Path.GetFileName(filePath), fileExists, loadSuccess, keyCount, error ?? ""));
        }

        /// <summary>Dump all diagnostic info to a string.</summary>
        public static string DumpReport()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== Diagnostics Report ===");
            sb.AppendLine(string.Format("Log file: {0}", _logFilePath ?? "(none)"));
            sb.AppendLine(string.Format("Trace entries: {0}", _entries.Count));
            sb.AppendLine();

            sb.AppendLine("--- LibStrings States ---");
            foreach (var s in LibStringsStates)
            {
                sb.AppendLine(string.Format("  {0}: locale={1} path={2}", s.Module, s.Locale, s.FilePath));
                sb.AppendLine(string.Format("    exists={0} success={1} keys={2} err={3}", s.FileExists, s.LoadSuccess, s.KeyCount, string.IsNullOrEmpty(s.Error) ? "none" : s.Error));
            }
            sb.AppendLine();

            sb.AppendLine("--- Recent Traces (last 50) ---");
            int start = Math.Max(0, _entries.Count - 50);
            for (int i = start; i < _entries.Count; i++)
            {
                var e = _entries[i];
                sb.AppendLine(string.Format("  {0:HH:mm:ss.fff} [{1}] {2}", e.Timestamp, e.Category, e.Message));
            }

            return sb.ToString();
        }

        /// <summary>
        /// Centralized fatal error handler. Writes full details to Console.Error (for agent/test visibility),
        /// logs to diagnostics file, then optionally shows a MessageBox.
        /// In test mode (IO_MODE=test), MessageBox is suppressed and the process exits immediately
        /// so that the calling agent can detect failure from the exit code and stderr.
        /// </summary>
        /// <param name="title">Short category/title for the error (e.g. "DispatcherException").</param>
        /// <param name="ex">The exception (null if not applicable).</param>
        /// <param name="message">Additional context message.</param>
        /// <param name="showMessageBox">Whether to show a GUI MessageBox (ignored in test mode).</param>
        /// <param name="exitCode">If non-negative, calls Environment.Exit after reporting.</param>
        public static void FatalError(string title, Exception ex = null, string message = null, bool showMessageBox = true, int exitCode = -1)
        {
            bool isTestMode = string.Equals(Environment.GetEnvironmentVariable("IO_MODE"), "test", StringComparison.OrdinalIgnoreCase);

            var sb = new System.Text.StringBuilder();
            sb.AppendLine(string.Format("=== FATAL ERROR [{0}] ===", title));
            sb.AppendLine(string.Format("Timestamp: {0:yyyy-MM-dd HH:mm:ss.fff}", DateTime.Now));
            if (!string.IsNullOrEmpty(message))
            {
                sb.AppendLine(string.Format("Message: {0}", message));
            }
            if (ex != null)
            {
                sb.AppendLine(string.Format("Exception Type: {0}", ex.GetType().FullName));
                sb.AppendLine(string.Format("Exception Message: {0}", ex.Message));
                sb.AppendLine("--- Full Stack Trace ---");
                sb.AppendLine(ex.ToString());
                if (ex.InnerException != null)
                {
                    sb.AppendLine("--- Inner Exception ---");
                    sb.AppendLine(ex.InnerException.ToString());
                }
            }
            sb.AppendLine("=== END FATAL ERROR ===");

            // Always write to stderr for agent/test visibility
            Console.Error.WriteLine(sb.ToString());
            Console.Error.Flush();

            // Also log to diagnostics file
            Write("Fatal", sb.ToString());

            // Show GUI dialog if requested (suppressed in test mode)
            if (!isTestMode && showMessageBox)
            {
                try
                {
                    string boxMsg = ex != null
                        ? string.Format("{0}\n\n{1}: {2}", message ?? "", ex.GetType().Name, ex.Message)
                        : (message ?? "Unknown fatal error");
                    System.Windows.MessageBox.Show(boxMsg, title,
                        System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
                }
                catch { }
            }

            if (exitCode >= 0)
                Environment.Exit(exitCode);
        }
    }

    /// <summary>TraceListener that feeds into Diagnostics.</summary>
    public class DiagnosticsTraceListener : TraceListener
    {
        public override void Write(string message)
        {
            Console.Write(message);
            Diagnostics.Write("WPF", message);
        }

        public override void WriteLine(string message)
        {
            Console.WriteLine(message);
            Diagnostics.Write("WPF", message);
        }
    }
}
