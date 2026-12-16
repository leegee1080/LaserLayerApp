// TestMain.cs - OWNER: lead (Opus). Tiny test runner: bin\LaserLayerTests.exe [sample image] [--ui-shots]
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace LaserLayer.Tests
{
    /// <summary>Assertion helper passed to every suite.</summary>
    public sealed class T
    {
        public int Passed;
        public int Failed;
        public string SamplePath;        // path to original.jpg (may be null)
        public string ExamplesDir;       // folder with more example inputs (the sample's folder; may be null)
        public bool UiShots;             // write UI screenshots to bin\shots\
        public string OutDir;            // bin\testout\ (created)
        private string section = "";

        public void Section(string name)
        {
            section = name;
            Console.WriteLine("== " + name);
        }

        public void Check(bool condition, string name)
        {
            if (condition) { Passed++; }
            else { Failed++; Console.WriteLine("  FAIL [" + section + "] " + name); }
        }

        public void Equal<TV>(TV expected, TV actual, string name)
        {
            bool ok = EqualityComparer<TV>.Default.Equals(expected, actual);
            if (ok) Passed++;
            else { Failed++; Console.WriteLine("  FAIL [" + section + "] " + name + ": expected <" + expected + "> got <" + actual + ">"); }
        }

        public void Near(double expected, double actual, double tolerance, string name)
        {
            if (Math.Abs(expected - actual) <= tolerance) Passed++;
            else { Failed++; Console.WriteLine("  FAIL [" + section + "] " + name + ": expected " + expected + " +/- " + tolerance + " got " + actual); }
        }

        /// <summary>Fails if the action does not finish within maxMs. Returns elapsed ms.</summary>
        public long Timed(string name, long maxMs, Action action)
        {
            Stopwatch sw = Stopwatch.StartNew();
            action();
            sw.Stop();
            Console.WriteLine("  time " + name + ": " + sw.ElapsedMilliseconds + " ms");
            Check(sw.ElapsedMilliseconds <= maxMs, name + " within " + maxMs + " ms");
            return sw.ElapsedMilliseconds;
        }
    }

    public static class TestMain
    {
        [STAThread]
        public static int Main(string[] args)
        {
            T t = new T();
            // UI errors during tests are logged and counted as failures, never shown as a dialog on the screen
            System.Windows.Forms.Application.SetUnhandledExceptionMode(System.Windows.Forms.UnhandledExceptionMode.CatchException);
            System.Windows.Forms.Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs e)
            {
                t.Failed++;
                Console.WriteLine("  FAIL [UI thread] unhandled exception: " + e.Exception);
            };
            foreach (string a in args)
            {
                if (a == "--ui-shots") t.UiShots = true;
                else if (File.Exists(a)) t.SamplePath = Path.GetFullPath(a);
            }
            if (t.SamplePath != null) t.ExamplesDir = Path.GetDirectoryName(t.SamplePath);
            else Console.WriteLine("== No sample image given: tests that need _exampleinputs\\original.jpg are skipped");
            // Never pop message boxes on the user's screen during automated runs: MainForm.Unattended (when the
            // UI defines it) turns its dialogs into recorded errors / default answers.
            System.Reflection.FieldInfo unattended = typeof(MainForm).GetField("Unattended",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            if (unattended != null) unattended.SetValue(null, true);
            bool skipUi = Environment.GetEnvironmentVariable("LASERLAYER_SKIP_UI") == "1" || unattended == null;
            string binDir = AppDomain.CurrentDomain.BaseDirectory;
            t.OutDir = Path.Combine(binDir, "testout");
            Directory.CreateDirectory(t.OutDir);

            Run(t, "Imaging", delegate { ImagingTests.Run(t); });
            Run(t, "Regions", delegate { RegionsTests.Run(t); });
            Run(t, "Settings", delegate { SettingsTests.Run(t); });
            Run(t, "Layers", delegate { LayerTests.Run(t); });
            if (skipUi) Console.WriteLine("== UI suites skipped (no MainForm.Unattended, or LASERLAYER_SKIP_UI=1)");
            else
            {
                Run(t, "UI", delegate { UiTests.Run(t); });
                Run(t, "UI flow", delegate { UiFlowTests.Run(t); });
            }

            Console.WriteLine();
            Console.WriteLine((t.Failed == 0 ? "ALL PASSED" : "FAILURES") + ": " + t.Passed + " passed, " + t.Failed + " failed");
            return t.Failed == 0 ? 0 : 1;
        }

        private static void Run(T t, string suite, Action body)
        {
            try { body(); }
            catch (NotImplementedException) { Console.WriteLine("  (suite " + suite + " skipped: not implemented yet)"); }
            catch (Exception ex)
            {
                t.Failed++;
                Console.WriteLine("  FAIL [" + suite + "] exception: " + ex);
            }
        }
    }
}
