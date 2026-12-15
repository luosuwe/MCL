using System.Text;

namespace Mcl.App;

internal static class Program
{
    private static readonly string? BootLogPath = Environment.GetEnvironmentVariable("MCL_BOOT_LOG");

    private static void Boot(string message)
    {
        if (string.IsNullOrEmpty(BootLogPath)) return;
        try { File.AppendAllText(BootLogPath, $"[{DateTime.Now:O}] {message}{Environment.NewLine}", Encoding.UTF8); }
        catch { }
    }

    [STAThread]
    private static void Main()
    {
        Boot("Main enter");
        try
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Boot("HighDpiMode set");
            try { Application.EnableVisualStyles(); }
            catch (Exception ex) { Boot("EnableVisualStyles skipped: " + ex.Message); }
            try { Application.SetCompatibleTextRenderingDefault(false); }
            catch (Exception ex) { Boot("SetCompatibleTextRenderingDefault skipped: " + ex.Message); }
            Application.ThreadException += (s, e) =>
            {
                Boot("ThreadException: " + e.Exception);
                WriteCrash(e.Exception);
                try
                {
                    MessageBox.Show("MCL 界面发生未处理异常：\n" + e.Exception.Message + "\n\n详情已写入日志目录。",
                        "MCL", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                catch { }
            };
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                Boot("UnhandledException: " + e.ExceptionObject);
                if (e.ExceptionObject is Exception ex) WriteCrash(ex);
            };
            Boot("Before Application.Run");
            Application.Run(new MainForm());
            Boot("After Application.Run");
        }
        catch (Exception ex)
        {
            Boot("Caught in Main: " + ex);
            WriteCrash(ex);
            try
            {
                MessageBox.Show("MCL 启动失败：\n" + ex.Message, "MCL", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch { }
        }
    }

    private static void WriteCrash(Exception ex)
    {
        try
        {
            string path = Path.Combine(Core.AppPaths.LogsDirectory, "crash.log");
            File.AppendAllText(path, $"[{DateTime.Now:O}] {ex}{Environment.NewLine}{Environment.NewLine}", Encoding.UTF8);
        }
        catch { }
    }
}
