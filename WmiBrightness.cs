using System.Management;

namespace Working
{
    /// <summary>
    /// 笔记本内置屏亮度控制（WMI root\WMI，System.Management）。
    /// </summary>
    internal sealed class WmiBrightness
    {
        private const string WmiPath = @"root\WMI";
        private const string ChannelName = "内置屏 WMI";
        private const string DisplayLabel = "笔记本内置屏";
        private const int MaxRestoreRetries = 10;
        private const int VerifyRetryDelayMs = 150;

        private byte? _saved;
        private int _consecutiveRestoreFailures;

        public bool IsDimmed => _saved != null;

        public byte? SavedBrightness => _saved;

        public bool IsSupported()
        {
            try
            {
                var scope = TryConnect(logFailure: AppLog.Enabled);
                if (scope == null) return false;

                if (AppLog.Enabled)
                    LogProbe(scope);

                return TryQueryBrightnessInfo(scope, out _, out _, logDetail: false);
            }
            catch (Exception ex)
            {
                AppLog.Print("亮度", $"[内置屏] 支持检测异常：{FormatError(ex)}");
                return false;
            }
        }

        public bool DimToMinimum()
        {
            var outcome = DimToMinimumDetailed();
            return outcome != null && outcome.Status is DisplayDimStatus.Succeeded or DisplayDimStatus.SucceededUnverified;
        }

        public DisplayDimOutcome? DimToMinimumDetailed()
        {
            if (IsDimmed)
                return new DisplayDimOutcome(
                    DisplayLabel, ChannelName, DisplayDimStatus.Succeeded, _saved!.Value, 0, null);

            ManagementScope? scope;
            byte current;
            byte minLevel;
            try
            {
                scope = TryConnect(logFailure: true);
                if (scope == null) return null;

                if (!TryQueryBrightnessInfo(scope, out current, out minLevel, logDetail: true))
                {
                    AppLog.Print("亮度", "[内置屏] 调暗跳过：无法读取当前亮度");
                    return null;
                }
            }
            catch (Exception ex)
            {
                // 台式机或无 WMI 亮度接口的设备在查询阶段会抛出 ManagementException(NotSupported)，属于无内置屏而非写入失败
                AppLog.Print("亮度", $"[内置屏] 不支持或查询跳过：{FormatError(ex)}");
                return null;
            }

            try
            {
                AppLog.Print("亮度", $"[内置屏] 准备调暗，当前亮度 {current}，硬件最低档 {minLevel}");

                if (current <= minLevel)
                {
                    AppLog.Print("亮度", "[内置屏] 已为最低");
                    return new DisplayDimOutcome(
                        DisplayLabel, ChannelName, DisplayDimStatus.AlreadyMinimum, current, minLevel, current);
                }

                if (SetBrightness(
                    scope,
                    minLevel,
                    "调暗",
                    isDimming: true,
                    minLevel,
                    currentForLog: current,
                    out bool invoked,
                    out byte? after))
                {
                    _saved = current;
                    _consecutiveRestoreFailures = 0;
                    AppLog.Print("亮度", $"[内置屏] {current} -> {after ?? minLevel}");
                    return new DisplayDimOutcome(
                        DisplayLabel,
                        ChannelName,
                        after != null ? DisplayDimStatus.Succeeded : DisplayDimStatus.SucceededUnverified,
                        current,
                        minLevel,
                        after);
                }

                AppLog.Print("亮度", "[内置屏] 调暗失败：WmiSetBrightness 未生效");
                var failStatus = invoked && after != null && after.Value >= current
                    ? DisplayDimStatus.IgnoredByMonitor
                    : DisplayDimStatus.WriteFailed;
                string failDetail = failStatus == DisplayDimStatus.IgnoredByMonitor
                    ? $"WmiSetBrightness 返回后回读仍为 {after}（原 {current}）"
                    : "WmiSetBrightness 未能修改亮度";
                return new DisplayDimOutcome(
                    DisplayLabel, ChannelName, failStatus, current, minLevel, after, failDetail);
            }
            catch (Exception ex)
            {
                AppLog.Print("亮度", $"[内置屏] 调暗失败：{FormatError(ex)}");
                return new DisplayDimOutcome(
                    DisplayLabel, ChannelName, DisplayDimStatus.WriteFailed, current, minLevel, null, FormatError(ex));
            }
        }

        public void LoadSaved(byte value)
        {
            _saved = value;
            _consecutiveRestoreFailures = 0;
        }

        public void Restore()
        {
            RestoreWithDetails();
        }

        internal (bool Restored, uint? Readback) RestoreWithDetails()
        {
            if (_saved == null) return (true, null);

            bool restored = false;
            byte? after = null;
            try
            {
                var scope = TryConnect(logFailure: true);
                if (scope != null
                    && SetBrightness(
                        scope,
                        _saved.Value,
                        "恢复",
                        isDimming: false,
                        minLevel: 0,
                        currentForLog: null,
                        out _,
                        out after))
                {
                    AppLog.Print("亮度", $"[内置屏] 恢复为 {_saved}");
                    restored = true;
                }
            }
            catch (Exception ex)
            {
                AppLog.Print("亮度", $"[内置屏] 恢复失败：{FormatError(ex)}");
            }

            if (restored)
            {
                _saved = null;
                _consecutiveRestoreFailures = 0;
                return (true, after);
            }

            _consecutiveRestoreFailures++;
            if (_consecutiveRestoreFailures >= MaxRestoreRetries)
            {
                AppLog.Print("亮度", $"[内置屏] 连续恢复失败 {_consecutiveRestoreFailures} 次，放弃残留状态");
                _saved = null;
                _consecutiveRestoreFailures = 0;
                return (false, after);
            }

            AppLog.Print("亮度", $"[内置屏] 本次恢复未成功（{_consecutiveRestoreFailures}/{MaxRestoreRetries}），将在后续重试");
            return (false, after);
        }

        private static void LogProbe(ManagementScope scope)
        {
            int brightnessCount = CountInstances(scope, "WmiMonitorBrightness");
            int methodsCount = CountInstances(scope, "WmiMonitorBrightnessMethods");
            AppLog.Print("亮度", $"[内置屏] WMI 探测：Brightness={brightnessCount}，Methods={methodsCount}");
        }

        private static ManagementScope? TryConnect(bool logFailure = false)
        {
            var scope = new ManagementScope($@"\\.\{WmiPath}");
            try
            {
                scope.Connect();
                return scope;
            }
            catch (Exception ex)
            {
                if (logFailure) AppLog.Print("亮度", $"[内置屏] WMI 连接失败：{FormatError(ex)}");
                return null;
            }
        }

        private static bool TryQueryBrightnessInfo(
            ManagementScope scope,
            out byte current,
            out byte minLevel,
            bool logDetail = false)
        {
            current = 0;
            minLevel = 0;

            using var searcher = new ManagementObjectSearcher(scope,
                new ObjectQuery("SELECT CurrentBrightness, Level FROM WmiMonitorBrightness"));
            using ManagementObjectCollection results = searcher.Get();

            int index = 0;
            foreach (ManagementBaseObject item in results)
            {
                using (item)
                {
                    try
                    {
                        current = Convert.ToByte(item["CurrentBrightness"]);
                        minLevel = ExtractMinLevel(item["Level"]);
                        if (logDetail)
                            AppLog.Print("亮度", $"[内置屏] Brightness#{index} CurrentBrightness={current}, MinLevel={minLevel}");
                        return true;
                    }
                    catch (Exception ex)
                    {
                        if (logDetail)
                            AppLog.Print("亮度", $"[内置屏] Brightness#{index} 读取失败：{FormatError(ex)}");
                    }
                }

                index++;
            }

            if (logDetail) AppLog.Print("亮度", "[内置屏] 未读到任何 CurrentBrightness");
            return false;
        }

        private static byte ExtractMinLevel(object? levelObj)
        {
            if (levelObj is byte[] levels && levels.Length > 0)
            {
                byte min = levels[0];
                for (int i = 1; i < levels.Length; i++)
                {
                    if (levels[i] < min) min = levels[i];
                }
                return min;
            }
            return 0;
        }

        private static bool SetBrightness(
            ManagementScope scope,
            byte level,
            string action,
            bool isDimming,
            byte minLevel,
            byte? currentForLog,
            out bool invoked,
            out byte? after)
        {
            invoked = false;
            after = null;

            if (AppLog.Enabled)
            {
                if (currentForLog != null)
                {
                    AppLog.Print("亮度", $"[内置屏] {action}前亮度 {currentForLog}");
                }
                else if (TryQueryBrightnessInfo(scope, out byte before, out _))
                {
                    AppLog.Print("亮度", $"[内置屏] {action}前亮度 {before}");
                }
            }

            using var searcher = new ManagementObjectSearcher(scope,
                new ObjectQuery("SELECT * FROM WmiMonitorBrightnessMethods"));
            using ManagementObjectCollection results = searcher.Get();

            int index = 0;
            foreach (ManagementBaseObject item in results)
            {
                using (item)
                {
                    if (item is not ManagementObject obj) continue;

                    try
                    {
                        string id = obj.Path?.Path ?? $"#{index}";
                        AppLog.Print("亮度", $"[内置屏] Methods#{index} 调用 WmiSetBrightness(Timeout=0, Brightness={level}) {id}");

                        using ManagementBaseObject inParams = obj.GetMethodParameters("WmiSetBrightness");
                        inParams["Timeout"] = (uint)0;
                        inParams["Brightness"] = level;
                        using ManagementBaseObject? outParams = obj.InvokeMethod("WmiSetBrightness", inParams, null);

                        invoked = true;
                        if (AppLog.Enabled)
                        {
                            string retInfo = TryReadReturnValue(outParams, out uint ret)
                                ? $"ReturnValue={ret}"
                                : "void";
                            AppLog.Print("亮度", $"[内置屏] Methods#{index} 返回 {retInfo}");
                        }
                    }
                    catch (Exception ex)
                    {
                        AppLog.Print("亮度", $"[内置屏] Methods#{index} 调用失败：{FormatError(ex)}");
                    }
                }

                index++;
            }

            if (!invoked)
            {
                AppLog.Print("亮度", $"[内置屏] {action}失败：未找到 WmiMonitorBrightnessMethods 实例");
                return false;
            }

            if (VerifyAfterSet(scope, level, isDimming, minLevel, out after))
                return true;

            // 部分笔记本驱动存在短暂渐变或异步刷新延迟，等待后复读一次
            Thread.Sleep(VerifyRetryDelayMs);
            if (VerifyAfterSet(scope, level, isDimming, minLevel, out after))
                return true;

            if (after == null)
                AppLog.Print("亮度", $"[内置屏] {action}后无法回读亮度");
            else
                AppLog.Print("亮度", $"[内置屏] {action}后回读亮度仍为 {after}（目标 {level}）");

            return false;
        }

        private static bool VerifyAfterSet(
            ManagementScope scope,
            byte target,
            bool isDimming,
            byte minLevel,
            out byte? after)
        {
            if (!TryQueryBrightnessInfo(scope, out byte readValue, out _))
            {
                after = null;
                return false;
            }

            after = readValue;
            AppLog.Print("亮度", $"[内置屏] 回读亮度 {readValue}");

            if (isDimming)
                return readValue <= Math.Min(byte.MaxValue, minLevel + 1);

            return target == 0 ? readValue == 0 : readValue >= target - 1;
        }

        private static bool TryReadReturnValue(ManagementBaseObject? outParams, out uint returnValue)
        {
            returnValue = 0;
            if (outParams == null) return false;

            foreach (PropertyData prop in outParams.Properties)
            {
                if (string.Equals(prop.Name, "ReturnValue", StringComparison.OrdinalIgnoreCase))
                {
                    if (prop.Value is uint u)
                    {
                        returnValue = u;
                        return true;
                    }
                    if (prop.Value != null)
                    {
                        returnValue = Convert.ToUInt32(prop.Value);
                        return true;
                    }
                }
            }
            return false;
        }

        private static int CountInstances(ManagementScope scope, string className)
        {
            using var searcher = new ManagementObjectSearcher(scope,
                new ObjectQuery($"SELECT * FROM {className}"));
            using ManagementObjectCollection results = searcher.Get();
            int count = 0;
            foreach (ManagementBaseObject obj in results)
            {
                obj.Dispose();
                count++;
            }
            return count;
        }

        private static string FormatError(Exception ex) =>
            ex.InnerException == null ? ex.Message : $"{ex.Message} -> {ex.InnerException.Message}";
    }
}
