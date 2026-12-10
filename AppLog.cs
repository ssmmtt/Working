using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Working
{
    internal static class AppLog
    {
        private const uint SC_CLOSE = 0xF060;
        private const uint MF_BYCOMMAND = 0x00000000;

        internal static bool Enabled { get; private set; }

        [DllImport("kernel32.dll")] private static extern bool AllocConsole();
        [DllImport("kernel32.dll")] private static extern bool AttachConsole(int pid);
        [DllImport("kernel32.dll")] private static extern IntPtr GetConsoleWindow();
        [DllImport("user32.dll")] private static extern IntPtr GetSystemMenu(IntPtr hWnd, bool bRevert);
        [DllImport("user32.dll")] private static extern bool DeleteMenu(IntPtr hMenu, uint uPosition, uint uFlags);

        public static void Initialize(string[]? args = null, IniConfig? config = null)
        {
            bool argDebug = args != null && args.Any(a =>
                string.Equals(a, "--debug", StringComparison.OrdinalIgnoreCase));
            bool cfgDebug = config != null && config.FileExist() &&
                string.Equals(config.ReadKey("debug"), "true", StringComparison.OrdinalIgnoreCase);

            Enabled = argDebug || cfgDebug;
            if (!Enabled) return;
            if (Debugger.IsAttached) return;

            bool attached = AttachConsole(-1);
            bool allocated = !attached && AllocConsole();
            if (attached || allocated)
            {
                try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }
                if (allocated)
                    DisableConsoleCloseButton();
            }
        }

        public static void Print(string category, string message)
        {
            if (!Enabled) return;
            string line = $"[{DateTime.Now:HH:mm:ss}] [{category}] {message}";
            Debug.WriteLine(line);
            try { Console.WriteLine(line); } catch { }
        }

        private static void DisableConsoleCloseButton()
        {
            IntPtr hwnd = GetConsoleWindow();
            if (hwnd == IntPtr.Zero) return;
            IntPtr menu = GetSystemMenu(hwnd, false);
            if (menu != IntPtr.Zero)
                DeleteMenu(menu, SC_CLOSE, MF_BYCOMMAND);
        }
    }
}
