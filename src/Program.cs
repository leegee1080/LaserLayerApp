// Program.cs - OWNER: lead (Opus). Entry point.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace LaserLayer
{
    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static int Main(string[] args)
        {
            try { SetProcessDPIAware(); } catch (Exception) { }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += OnThreadException;

            AppSettings settings = AppSettings.Load();
            MainForm form = new MainForm(settings);
            try { form.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }
            if (args.Length > 0 && File.Exists(args[0])) form.StartupFile = args[0];
            Application.Run(form);
            return 0;
        }

        private static void OnThreadException(object sender, ThreadExceptionEventArgs e)
        {
            MessageBox.Show("Something went wrong:\r\n\r\n" + e.Exception.Message, "LaserLayer",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
