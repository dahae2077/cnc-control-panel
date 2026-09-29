/*
 * MessageBoxBridge.cs - part of CNC Core library
 *
 * v1.0 / 2026-06-20 / Io Engineering (Terje Io) — mod
 *
 * Centralized MessageBox wrapper that enables headless/test mode.
 * In test mode (IO_MODE=test), all dialogs are suppressed:
 *   - Content is written to Console.Error for agent visibility
 *   - Auto-answers are returned immediately (never blocks)
 *   - Default answer for Yes/No: IO_DEFAULT_ANSWER env var, or "Yes"
 *   - Duplicate messages are deduplicated (logged once per call site)
 */

using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace CNC.Core
{
    public static class MessageBoxBridge
    {
        /// <summary>Whether we're running in test (headless) mode.</summary>
        public static bool IsTestMode =>
            string.Equals(Environment.GetEnvironmentVariable("IO_MODE"), "test", StringComparison.OrdinalIgnoreCase);

        // Dedup: track hash of (caption, text, button) to avoid spam
        private static readonly HashSet<int> _seenHashes = new HashSet<int>();
        private static int _suppressedCount = 0;

        /// <summary>Default answer for Yes/No dialogs in test mode.</summary>
        private static System.Windows.MessageBoxResult DefaultAnswer
        {
            get
            {
                var answer = Environment.GetEnvironmentVariable("IO_DEFAULT_ANSWER");
                if (string.Equals(answer, "No", StringComparison.OrdinalIgnoreCase))
                    return System.Windows.MessageBoxResult.No;
                if (string.Equals(answer, "Cancel", StringComparison.OrdinalIgnoreCase))
                    return System.Windows.MessageBoxResult.Cancel;
                return System.Windows.MessageBoxResult.Yes;
            }
        }

        /// <summary>Get short stack trace (first 3 user frames) for call site identification.</summary>
        private static string GetCallSite()
        {
            var st = new StackTrace(2, true); // skip Show() and LogToStderr frames
            var frames = st.GetFrames();
            if (frames == null || frames.Length == 0) return "(unknown)";
            var parts = new List<string>();
            for (int i = 0; i < Math.Min(frames.Length, 3); i++)
            {
                var m = frames[i].GetMethod();
                if (m == null) continue;
                string file = frames[i].GetFileName();
                int line = frames[i].GetFileLineNumber();
                string loc = (file != null && line > 0)
                    ? string.Format("{0}:{1}", System.IO.Path.GetFileName(file), line)
                    : m.DeclaringType?.Name ?? "?";
                parts.Add(string.Format("{0}.{1} ({2})", m.DeclaringType?.Name ?? "?", m.Name, loc));
            }
            return string.Join(" <- ", parts);
        }

        /// <summary>Log dialog content to Console.Error for agent visibility.</summary>
        private static void LogToStderr(string caption, string text, System.Windows.MessageBoxButton button)
        {
            int hash = HashCode.Combine(caption ?? "", text ?? "", button);
            bool isNew = false;
            lock (_seenHashes)
            {
                if (!_seenHashes.Contains(hash))
                {
                    _seenHashes.Add(hash);
                    isNew = true;
                }
                else
                {
                    _suppressedCount++;
                }
            }

            if (isNew)
            {
                Console.Error.WriteLine("=== MESSAGEBOX [{0}] ===", caption ?? "(no caption)");
                Console.Error.WriteLine("CallSite: {0}", GetCallSite());
                Console.Error.WriteLine("Buttons: {0}  |  TestMode: auto-answer={1}", button, DefaultAnswerFor(button));
                Console.Error.WriteLine("Text: {0}", string.IsNullOrEmpty(text) ? "(empty)" : text);
                Console.Error.WriteLine("=== END MESSAGEBOX ===");
                Console.Error.Flush();
            }
        }

        private static string DefaultAnswerFor(System.Windows.MessageBoxButton button)
        {
            switch (button)
            {
                case System.Windows.MessageBoxButton.OK:
                    return "OK";
                case System.Windows.MessageBoxButton.OKCancel:
                    return "OK";
                case System.Windows.MessageBoxButton.YesNo:
                case System.Windows.MessageBoxButton.YesNoCancel:
                    return DefaultAnswer.ToString();
                default:
                    return "OK";
            }
        }

        /// <summary>Dump summary of suppressed duplicate dialogs. Call at process exit.</summary>
        public static void DumpSummary()
        {
            lock (_seenHashes)
            {
                if (_suppressedCount > 0)
                {
                    Console.Error.WriteLine("=== MESSAGEBOX SUMMARY: {0} unique, {1} suppressed duplicates ===", _seenHashes.Count, _suppressedCount);
                    Console.Error.Flush();
                }
            }
        }

        private static System.Windows.MessageBoxResult AutoAnswer(System.Windows.MessageBoxButton button)
        {
            switch (button)
            {
                case System.Windows.MessageBoxButton.OK:
                    return System.Windows.MessageBoxResult.OK;
                case System.Windows.MessageBoxButton.OKCancel:
                    return System.Windows.MessageBoxResult.OK;
                case System.Windows.MessageBoxButton.YesNo:
                case System.Windows.MessageBoxButton.YesNoCancel:
                    return DefaultAnswer;
                default:
                    return System.Windows.MessageBoxResult.OK;
            }
        }

        // ---- Overloads matching System.Windows.MessageBox.Show ----

        public static System.Windows.MessageBoxResult Show(string messageBoxText)
        {
            return Show(messageBoxText, "", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.None, System.Windows.MessageBoxResult.OK);
        }

        public static System.Windows.MessageBoxResult Show(string messageBoxText, string caption)
        {
            return Show(messageBoxText, caption, System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.None, System.Windows.MessageBoxResult.OK);
        }

        public static System.Windows.MessageBoxResult Show(string messageBoxText, string caption, System.Windows.MessageBoxButton button)
        {
            return Show(messageBoxText, caption, button, System.Windows.MessageBoxImage.None, button == System.Windows.MessageBoxButton.OK ? System.Windows.MessageBoxResult.OK : System.Windows.MessageBoxResult.None);
        }

        public static System.Windows.MessageBoxResult Show(string messageBoxText, string caption, System.Windows.MessageBoxButton button, System.Windows.MessageBoxImage icon)
        {
            return Show(messageBoxText, caption, button, icon, button == System.Windows.MessageBoxButton.OK ? System.Windows.MessageBoxResult.OK : System.Windows.MessageBoxResult.None);
        }

        public static System.Windows.MessageBoxResult Show(string messageBoxText, string caption, System.Windows.MessageBoxButton button, System.Windows.MessageBoxImage icon, System.Windows.MessageBoxResult defaultResult)
        {
            if (IsTestMode)
            {
                LogToStderr(caption, messageBoxText, button);
                return AutoAnswer(button);
            }

            try
            {
                return System.Windows.MessageBox.Show(messageBoxText, caption, button, icon, defaultResult);
            }
            catch
            {
                // Fallback: if GUI MessageBox fails (e.g. no display), log and return default
                LogToStderr(caption, messageBoxText, button);
                return AutoAnswer(button);
            }
        }
    }
}
