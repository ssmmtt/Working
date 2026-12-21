namespace Working
{
    /// <summary>
    /// 统一的亮度管理：同时驱动外接显示器（DDC/CI）和笔记本内置屏（WMI）。
    /// 不论台式机多显示器，还是笔记本（内置屏 + 任意数量外接屏），都会全部调暗 / 恢复。
    /// </summary>
    internal sealed class MonitorBrightness
    {
        private const int DimTestHoldMs = 1500;

        private readonly object _sync = new();
        private readonly DdcBrightness _ddc = new();
        private readonly WmiBrightness _wmi = new();

        public bool IsDimmed
        {
            get
            {
                lock (_sync)
                    return _ddc.IsDimmed || _wmi.IsDimmed;
            }
        }

        public DisplaySupportSummary ProbeSupport()
        {
            lock (_sync)
            {
                var (ddcSupported, ddcCount) = _ddc.ProbeSupport();
                bool wmiSupported = _wmi.IsSupported();
                AppLog.Print("亮度", $"外接屏(DDC/CI)：{(ddcSupported ? $"可用({ddcCount})" : "不可用")}，内置屏(WMI)：{(wmiSupported ? "可用" : "不可用")}");
                return new DisplaySupportSummary(ddcSupported, ddcCount, wmiSupported);
            }
        }

        public bool IsSupported() => ProbeSupport().AnySupported;

        public bool DimToMinimum() => DimToMinimumDetailed().AnyDimmed;

        public DimAttemptResult DimToMinimumDetailed()
        {
            lock (_sync)
            {
                return DimToMinimumLocked();
            }
        }

        public void Restore()
        {
            lock (_sync)
            {
                RestoreLocked();
            }
        }

        /// <summary>
        /// 异步执行一键测试调暗：将所有受支持显示器调暗至硬件最低亮度、保持约 1.5 秒并自动恢复，返回逐屏诊断报告。
        /// </summary>
        public async Task<DimTestReport> RunDimTestAsync(CancellationToken cancellationToken)
        {
            DimAttemptResult attempt;
            lock (_sync)
            {
                // 确保测试从清晰未调暗状态开始
                if (_ddc.IsDimmed || _wmi.IsDimmed)
                    RestoreLocked();

                attempt = DimToMinimumLocked();
            }

            Dictionary<string, (bool Restored, uint? Readback)> ddcRestore = new();
            (bool Restored, uint? Readback) wmiRestore = (true, null);

            if (attempt.AnyDimmed)
            {
                bool retryDdc;
                try
                {
                    await Task.Delay(DimTestHoldMs, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    // 外部取消/退出时立即进入 finally 还原亮度
                }
                finally
                {
                    lock (_sync)
                    {
                        wmiRestore = _wmi.RestoreWithDetails();
                        ddcRestore = _ddc.RestoreWithDetails();
                        retryDdc = _ddc.IsDimmed;
                        PersistLocked();
                    }
                }

                // 暂停 Working 时没有空闲轮询，测试本身也要给暂时不可达的屏幕一次重试机会。
                if (retryDdc && !cancellationToken.IsCancellationRequested)
                {
                    await Task.Delay(1000).ConfigureAwait(false);
                    lock (_sync)
                    {
                        foreach (var result in _ddc.RestoreWithDetails())
                            ddcRestore[result.Key] = result.Value;
                        PersistLocked();
                    }
                }
            }

            var items = new List<DimTestDisplayResult>(attempt.Outcomes.Count);
            foreach (var o in attempt.Outcomes)
            {
                bool restored = true;
                uint? restoredReadback = null;

                if (o.Status is DisplayDimStatus.Succeeded or DisplayDimStatus.SucceededUnverified)
                {
                    if (o.Channel.Contains("WMI", StringComparison.OrdinalIgnoreCase))
                    {
                        restored = wmiRestore.Restored;
                        restoredReadback = wmiRestore.Readback;
                    }
                    else
                    {
                        (restored, restoredReadback) = ddcRestore.GetValueOrDefault(o.DisplayName);
                    }
                }

                items.Add(new DimTestDisplayResult(
                    o.DisplayName,
                    o.Channel,
                    o.Status,
                    restored,
                    o.OriginalBrightness,
                    o.TargetBrightness,
                    o.VerifiedBrightness,
                    restoredReadback,
                    o.Detail));
            }

            bool noSupported = items.Count == 0;
            bool anySucceeded = items.Any(i => i.DimStatus is DisplayDimStatus.Succeeded or DisplayDimStatus.SucceededUnverified);
            bool hasFailure = items.Any(i => i.DimStatus is DisplayDimStatus.IgnoredByMonitor or DisplayDimStatus.WriteFailed);
            bool allAlreadyMinimum = !noSupported && items.All(i => i.DimStatus == DisplayDimStatus.AlreadyMinimum);

            return new DimTestReport(
                anySucceeded,
                hasFailure,
                allAlreadyMinimum,
                noSupported,
                items);
        }

        /// <summary>
        /// 启动时恢复上次异常关机前未恢复的亮度。
        /// </summary>
        public bool RestoreFromPreviousSession()
        {
            lock (_sync)
            {
                if (!BrightnessState.TryLoad(out var ddc, out byte? wmi))
                    return false;

                if (ddc.Count > 0)
                    _ddc.LoadSaved(ddc);
                if (wmi != null)
                    _wmi.LoadSaved(wmi.Value);

                AppLog.Print("亮度", "检测到上次未恢复的调暗状态，正在恢复");
                RestoreLocked();
                return true;
            }
        }

        private DimAttemptResult DimToMinimumLocked()
        {
            var outcomes = new List<DisplayDimOutcome>();

            var wmiOutcome = _wmi.DimToMinimumDetailed();
            if (wmiOutcome != null)
                outcomes.Add(wmiOutcome);

            var ddcAttempt = _ddc.DimToMinimumDetailed();
            if (ddcAttempt.Outcomes.Count > 0)
                outcomes.AddRange(ddcAttempt.Outcomes);

            bool anyDimmed = _wmi.IsDimmed || _ddc.IsDimmed;
            if (!anyDimmed)
                AppLog.Print("亮度", "本次调暗：外接屏与内置屏均未成功或已为最低");
            else
                PersistLocked();

            return new DimAttemptResult(anyDimmed, outcomes);
        }

        private void RestoreLocked()
        {
            _wmi.Restore();
            _ddc.Restore();
            PersistLocked();
        }

        private void PersistLocked()
        {
            if (!_ddc.IsDimmed && !_wmi.IsDimmed)
            {
                BrightnessState.Clear();
                return;
            }

            BrightnessState.Save(
                _ddc.IsDimmed ? _ddc.SavedBrightness : null,
                _wmi.SavedBrightness);
        }
    }
}
