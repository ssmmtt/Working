using System.Runtime.InteropServices;

namespace Working
{
    /// <summary>
    /// 外接显示器亮度控制（DDC/CI，dxva2）。支持任意数量的物理显示器。
    /// </summary>
    internal sealed class DdcBrightness
    {
        private const int MaxRestoreRetries = 10;

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect { public int left, top, right, bottom; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct PhysicalMonitor
        {
            public IntPtr hPhysicalMonitor;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string szPhysicalMonitorDescription;
        }

        private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdc, ref Rect rect, IntPtr data);

        [DllImport("user32.dll")]
        private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc proc, IntPtr data);

        [DllImport("dxva2.dll", SetLastError = true)]
        private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, ref uint count);

        [DllImport("dxva2.dll", SetLastError = true)]
        private static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, uint count, [Out] PhysicalMonitor[] arr);

        [DllImport("dxva2.dll", SetLastError = true)]
        private static extern bool DestroyPhysicalMonitor(IntPtr hPhysicalMonitor);

        [DllImport("dxva2.dll", SetLastError = true)]
        private static extern bool GetMonitorBrightness(IntPtr h, ref uint min, ref uint current, ref uint max);

        [DllImport("dxva2.dll", SetLastError = true)]
        private static extern bool SetMonitorBrightness(IntPtr h, uint brightness);

        // key: 显示器序号+描述（区分多台同名显示器）
        private readonly Dictionary<string, uint> _saved = new();
        private int _consecutiveRestoreFailures;

        public bool IsDimmed { get; private set; }

        public bool IsSupported()
        {
            bool found = false;
            WithPhysicalMonitors(monitors =>
            {
                foreach (var (_, handle) in monitors)
                {
                    uint min = 0, cur = 0, max = 0;
                    if (GetMonitorBrightness(handle, ref min, ref cur, ref max))
                    {
                        found = true;
                        break;
                    }
                }
            });
            return found;
        }

        public bool DimToMinimum()
        {
            if (IsDimmed) return true;

            _consecutiveRestoreFailures = 0;
            WithPhysicalMonitors(monitors =>
            {
                foreach (var (key, handle) in monitors)
                {
                    uint min = 0, cur = 0, max = 0;
                    if (!GetMonitorBrightness(handle, ref min, ref cur, ref max) || cur <= min)
                        continue;

                    if (SetMonitorBrightness(handle, min))
                    {
                        _saved[key] = cur;
                        AppLog.Print("亮度", $"[{key}] {cur} -> {min}");
                    }
                }
            });

            IsDimmed = _saved.Count > 0;
            return IsDimmed;
        }

        public IReadOnlyDictionary<string, uint> SavedBrightness => _saved;

        public void LoadSaved(IReadOnlyDictionary<string, uint> saved)
        {
            _saved.Clear();
            foreach (var kv in saved)
                _saved[kv.Key] = kv.Value;
            _consecutiveRestoreFailures = 0;
            IsDimmed = _saved.Count > 0;
        }

        public void Restore()
        {
            if (!IsDimmed) return;

            WithPhysicalMonitors(monitors =>
            {
                RestoreFromTargets(
                    monitors,
                    TryRestoreWithVerify,
                    IsDimmedDdcCandidate);
            });
        }

        internal void RestoreFromTargets<THandle>(
            IReadOnlyList<(string Key, THandle Handle)> monitors,
            Func<THandle, uint, bool> tryRestore,
            Func<THandle, bool> isDimmedDdcCandidate)
        {
            if (!IsDimmed) return;

            var pending = new Dictionary<string, uint>(_saved);
            var unmatchedCandidates = new List<(string Key, THandle Handle)>();
            int success = 0;

            // 阶段 1：精确 key 匹配优先恢复并移出 pending
            foreach (var (key, handle) in monitors)
            {
                if (pending.TryGetValue(key, out uint saved))
                {
                    if (tryRestore(handle, saved))
                    {
                        AppLog.Print("亮度", $"[{key}] 恢复为 {saved}");
                        pending.Remove(key);
                        success++;
                    }
                    else
                    {
                        AppLog.Print("亮度", $"[{key}] 恢复失败（目标 {saved}）");
                    }
                    continue;
                }

                if (isDimmedDdcCandidate(handle))
                    unmatchedCandidates.Add((key, handle));
            }

            // 阶段 2：仅用尚未恢复的 pending 值对未匹配且仍暗的支持 DDC 显示器兜底，并移出 pending
            if (pending.Count > 0 && unmatchedCandidates.Count > 0)
            {
                var fallbackQueue = new Queue<KeyValuePair<string, uint>>(pending);
                foreach (var (key, handle) in unmatchedCandidates)
                {
                    if (fallbackQueue.Count == 0) break;
                    var entry = fallbackQueue.Dequeue();
                    if (tryRestore(handle, entry.Value))
                    {
                        AppLog.Print("亮度", $"[{key}] 使用兜底亮度恢复为 {entry.Value}（原 [{entry.Key}]）");
                        pending.Remove(entry.Key);
                        success++;
                    }
                    else
                    {
                        AppLog.Print("亮度", $"[{key}] 兜底恢复失败（目标 {entry.Value}）");
                    }
                }
            }

            if (pending.Count == 0)
            {
                _saved.Clear();
                _consecutiveRestoreFailures = 0;
                IsDimmed = false;
                return;
            }

            _saved.Clear();
            foreach (var kv in pending)
                _saved[kv.Key] = kv.Value;

            if (success > 0)
            {
                _consecutiveRestoreFailures = 0;
                IsDimmed = true;
                return;
            }

            _consecutiveRestoreFailures++;
            if (_consecutiveRestoreFailures >= MaxRestoreRetries)
            {
                AppLog.Print("亮度", $"外接屏连续恢复失败 {_consecutiveRestoreFailures} 次（可能已拔出或断电），放弃残留状态");
                _saved.Clear();
                _consecutiveRestoreFailures = 0;
                IsDimmed = false;
                return;
            }

            AppLog.Print("亮度", $"外接屏恢复失败（{_consecutiveRestoreFailures}/{MaxRestoreRetries}），将在后续重试");
            IsDimmed = true;
        }

        private static bool IsDimmedDdcCandidate(IntPtr handle)
        {
            uint min = 0, cur = 0, max = 0;
            if (!GetMonitorBrightness(handle, ref min, ref cur, ref max))
                return false;

            // 仅把仍处于暗屏附近（min ~ min+1）的未匹配 DDC 屏纳入兜底，避免覆盖已亮屏显示器
            return cur <= min + 1;
        }

        private static bool TryRestoreWithVerify(IntPtr handle, uint target)
        {
            if (!SetMonitorBrightness(handle, target))
                return false;

            uint min = 0, cur = 0, max = 0;
            if (!GetMonitorBrightness(handle, ref min, ref cur, ref max))
            {
                // 无法回读时保守认为成功（部分显示器回读不稳定）
                return true;
            }

            if (target <= min)
                return cur <= min;

            // 允许显示器步进差异（目标附近 ±1）
            return cur >= target - 1;
        }

        private static void WithPhysicalMonitors(Action<List<(string Key, IntPtr Handle)>> action)
        {
            var list = new List<(string Key, IntPtr Handle)>();
            int index = 0;
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, EnumCallback, IntPtr.Zero);

            try
            {
                action(list);
            }
            finally
            {
                foreach (var (_, handle) in list)
                    DestroyPhysicalMonitor(handle);
            }

            bool EnumCallback(IntPtr hMon, IntPtr _, ref Rect __, IntPtr ___)
            {
                uint n = 0;
                if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hMon, ref n) || n == 0)
                    return true;

                var arr = new PhysicalMonitor[n];
                if (!GetPhysicalMonitorsFromHMONITOR(hMon, n, arr))
                    return true;

                foreach (var pm in arr)
                    list.Add(($"外接#{index++} {pm.szPhysicalMonitorDescription}", pm.hPhysicalMonitor));
                return true;
            }
        }
    }
}
