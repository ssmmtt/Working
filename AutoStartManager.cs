using Microsoft.Win32;

namespace Working
{
    /// <summary>
    /// 基于当前用户注册表 Run 键的无 UAC 开机自动启动管理（附带 --startup 静默自启参数）。
    /// </summary>
    internal static class AutoStartManager
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "Working";

        public const string StartupArg = "--startup";

        public static string GetCurrentExecutablePath()
        {
            string? path = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(path))
                path = Application.ExecutablePath;
            return Path.GetFullPath(path);
        }

        internal static string BuildCommand(string exePath) => $"\"{exePath}\" {StartupArg}";

        internal static string? TryExtractExecutablePath(string? command)
        {
            if (string.IsNullOrWhiteSpace(command)) return null;
            string trimmed = command.Trim();
            if (trimmed.StartsWith('"'))
            {
                int close = trimmed.IndexOf('"', 1);
                return close > 1 ? trimmed[1..close] : null;
            }

            int space = trimmed.IndexOf(' ');
            return space > 0 ? trimmed[..space] : trimmed;
        }

        public static bool IsEnabled()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
                string? raw = key?.GetValue(ValueName) as string;
                return !string.IsNullOrWhiteSpace(raw);
            }
            catch (Exception ex)
            {
                AppLog.Print("自启", $"查询开机自启失败：{ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// 若开机自启已启用，检查注册表路径是否与当前可执行文件一致（含 --startup 参数）；
        /// 若程序移动了目录则自动同步更新为当前路径。返回最终开机自启状态。
        /// </summary>
        public static bool SyncPathIfNeeded()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
                string? raw = key?.GetValue(ValueName) as string;
                if (string.IsNullOrWhiteSpace(raw))
                    return false;

                string expected = BuildCommand(GetCurrentExecutablePath());
                if (!string.Equals(raw.Trim(), expected, StringComparison.OrdinalIgnoreCase))
                {
                    if (SetEnabled(true, out string? err))
                        AppLog.Print("自启", $"检测到程序路径变更，已自动更新开机自启命令：{expected}");
                    else
                        AppLog.Print("自启", $"更新开机自启路径失败：{err}");
                }

                return true;
            }
            catch (Exception ex)
            {
                AppLog.Print("自启", $"同步开机自启路径失败：{ex.Message}");
                return false;
            }
        }

        public static bool SetEnabled(bool enable, out string? error)
        {
            error = null;
            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
                if (key == null)
                {
                    error = "无法打开当前用户启动项注册表键。";
                    return false;
                }

                if (enable)
                {
                    string cmd = BuildCommand(GetCurrentExecutablePath());
                    key.SetValue(ValueName, cmd, RegistryValueKind.String);
                    AppLog.Print("自启", $"已开启开机自启：{cmd}");
                }
                else
                {
                    key.DeleteValue(ValueName, throwOnMissingValue: false);
                    AppLog.Print("自启", "已关闭开机自启");
                }

                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                AppLog.Print("自启", $"设置开机自启({enable})失败：{ex.Message}");
                return false;
            }
        }
    }
}
