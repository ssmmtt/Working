using System.Runtime.InteropServices;

namespace Working
{
    /// <summary>
    /// 通过 powrprof.dll 读取当前活动电源方案的屏幕空闲超时（支持默认电源方案与自定义覆盖），用作自动调暗阈值。
    /// </summary>
    internal static class SystemIdleTimeout
    {
        private static readonly Guid GuidVideoSubgroup = new("7516b95f-f776-4464-8c53-06167f40cc99");
        private static readonly Guid GuidVideoPowerdownTimeout = new("3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e");
        private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(30);

        private static TimeSpan? _last;
        private static bool? _lastOnAc;
        private static DateTime _cacheUtc = DateTime.MinValue;
        private static bool _hasCache;

        [DllImport("powrprof.dll")]
        private static extern uint PowerGetActiveScheme(IntPtr userRootPowerKey, out IntPtr activePolicyGuid);

        [DllImport("powrprof.dll")]
        private static extern uint PowerReadACValueIndex(
            IntPtr rootPowerKey,
            ref Guid schemeGuid,
            ref Guid subGroupOfPowerSettingsGuid,
            ref Guid powerSettingGuid,
            out uint acValueIndex);

        [DllImport("powrprof.dll")]
        private static extern uint PowerReadDCValueIndex(
            IntPtr rootPowerKey,
            ref Guid schemeGuid,
            ref Guid subGroupOfPowerSettingsGuid,
            ref Guid powerSettingGuid,
            out uint dcValueIndex);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr hMem);

        public static void InvalidateCache() => _hasCache = false;

        public static TimeSpan? GetIdleThreshold()
        {
            bool onAc = SystemInformation.PowerStatus.PowerLineStatus != PowerLineStatus.Offline;
            var now = DateTime.UtcNow;

            if (_hasCache && _lastOnAc == onAc && now - _cacheUtc < CacheDuration)
                return _last;

            string src = onAc ? "交流电源" : "电池";
            if (!TryGetActiveScheme(out Guid scheme))
            {
                UpdateCache(null, onAc, now, "读取活动电源方案失败");
                return null;
            }

            Guid sub = GuidVideoSubgroup;
            Guid setting = GuidVideoPowerdownTimeout;
            uint err = onAc
                ? PowerReadACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref setting, out uint sec)
                : PowerReadDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref setting, out sec);

            if (err != 0)
            {
                UpdateCache(null, onAc, now, $"读取屏幕空闲超时失败（错误码 {err}，{src}）");
                return null;
            }

            if (sec == 0)
            {
                UpdateCache(null, onAc, now, $"空闲超时=从不（{src}），使用默认阈值");
                return null;
            }

            TimeSpan timeout = TimeSpan.FromSeconds(sec);
            UpdateCache(timeout, onAc, now, $"空闲超时={sec}s（{FormatDuration(timeout)}，{src}）");
            return timeout;
        }

        internal static string FormatDuration(TimeSpan t) =>
            t.TotalHours >= 1
                ? $"{(int)t.TotalHours}:{t.Minutes:D2}:{t.Seconds:D2}"
                : $"{t.Minutes:D2}:{t.Seconds:D2}";

        private static bool TryGetActiveScheme(out Guid scheme)
        {
            scheme = Guid.Empty;
            IntPtr ptr = IntPtr.Zero;
            try
            {
                if (PowerGetActiveScheme(IntPtr.Zero, out ptr) != 0 || ptr == IntPtr.Zero)
                    return false;

                scheme = Marshal.PtrToStructure<Guid>(ptr);
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (ptr != IntPtr.Zero)
                    LocalFree(ptr);
            }
        }

        private static void UpdateCache(TimeSpan? t, bool onAc, DateTime now, string msg)
        {
            bool changed = !_hasCache || _last != t || _lastOnAc != onAc;
            if (changed)
            {
                if (_hasCache)
                {
                    string old = _last == null ? "未设置" : $"{_last.Value.TotalSeconds:F0}s";
                    string neu = t == null ? "未设置" : $"{t.Value.TotalSeconds:F0}s";
                    AppLog.Print("电源", $"空闲超时变更：{old} -> {neu}（{(onAc ? "交流电源" : "电池")}）");
                }
                else
                {
                    AppLog.Print("电源", msg);
                }
            }

            _last = t;
            _lastOnAc = onAc;
            _cacheUtc = now;
            _hasCache = true;
        }
    }
}
