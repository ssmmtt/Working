using System.Text;

namespace Working
{
    internal enum DisplayDimStatus
    {
        Succeeded,
        SucceededUnverified,
        AlreadyMinimum,
        IgnoredByMonitor,
        WriteFailed,
    }

    internal sealed record DisplayDimOutcome(
        string DisplayName,
        string Channel,
        DisplayDimStatus Status,
        uint OriginalBrightness,
        uint TargetBrightness,
        uint? VerifiedBrightness,
        string? Detail = null);

    internal sealed record DimAttemptResult(
        bool AnyDimmed,
        IReadOnlyList<DisplayDimOutcome> Outcomes)
    {
        public bool HasSupportedDisplay => Outcomes.Count > 0;

        public bool AllAlreadyMinimum =>
            Outcomes.Count > 0 && Outcomes.All(o => o.Status == DisplayDimStatus.AlreadyMinimum);

        public bool HasIgnoredOrFailed =>
            Outcomes.Any(o => o.Status is DisplayDimStatus.IgnoredByMonitor or DisplayDimStatus.WriteFailed);

        public bool AllFailedOrIgnored => !AnyDimmed && HasIgnoredOrFailed;

        public IReadOnlyList<DisplayDimOutcome> FailedOutcomes =>
            Outcomes.Where(o => o.Status is DisplayDimStatus.IgnoredByMonitor or DisplayDimStatus.WriteFailed).ToList();
    }

    internal sealed record DisplaySupportSummary(
        bool DdcSupported,
        int DdcCount,
        bool WmiSupported)
    {
        public bool AnySupported => DdcSupported || WmiSupported;

        public string FormatBrief()
        {
            if (DdcSupported && WmiSupported)
                return DdcCount > 1
                    ? $"内置屏 + 外接屏({DdcCount}台) 可用"
                    : "内置屏 + 外接屏 可用";
            if (DdcSupported)
                return DdcCount > 1 ? $"外接屏 DDC/CI ({DdcCount}台) 可用" : "外接屏 DDC/CI 可用";
            if (WmiSupported)
                return "内置屏 WMI 可用";
            return "未检测到支持自动调暗的显示器";
        }
    }

    internal sealed record DimTestDisplayResult(
        string DisplayName,
        string Channel,
        DisplayDimStatus DimStatus,
        bool Restored,
        uint OriginalBrightness,
        uint TargetBrightness,
        uint? DimmedReadback,
        uint? RestoredReadback,
        string? Detail = null);

    internal sealed record DimTestReport(
        bool AnySucceeded,
        bool HasFailure,
        bool AllAlreadyMinimum,
        bool NoSupportedDisplay,
        IReadOnlyList<DimTestDisplayResult> Items)
    {
        public bool HasRestoreFailure => Items.Any(item => !item.Restored);

        public static string TroubleshootingGuide =>
            "常见排查方向：\n"
            + "1. 外接显示器按实体按键打开 OSD 菜单，检查「亮度」选项是否为灰色不可调：\n"
            + "   • 将「省电模式 / Eco Mode」改为「标准（Standard）」\n"
            + "   • 关闭「DCR / 动态对比度」、「低蓝光 / 护眼模式」与显示器自带「HDR 模式」\n"
            + "   • 确认「DDC/CI」处于开启状态，且未开启 OSD 锁定\n"
            + "2. 在 Windows「系统 → 显示」中确认未开启系统 HDR（HDR 开启时多数外接屏会锁定亮度控制）。\n"
            + "3. 若仍无效，可将显示器拔掉电源线彻底断电 30 秒后重插，或绕过扩展坞/KVM 改为直连（优先 DisplayPort）。";

        public string SummaryTitle
        {
            get
            {
                if (NoSupportedDisplay) return "未检测到支持自动调暗的显示器";
                if (AllAlreadyMinimum) return "当前屏幕已处于最低亮度";
                if (HasRestoreFailure) return "未能确认所有屏幕恢复原亮度";
                if (AnySucceeded && !HasFailure) return "测试通过：屏幕可正常调暗与恢复";
                if (AnySucceeded && HasFailure) return "部分屏幕测试通过，部分屏幕未生效";
                return "测试失败：屏幕调暗未生效";
            }
        }

        public string BuildDetailMessage()
        {
            var sb = new StringBuilder();
            if (NoSupportedDisplay)
            {
                sb.AppendLine("当前未检测到支持 DDC/CI（外接屏）或 WMI（笔记本内置屏）亮度控制的显示器。");
                sb.AppendLine();
                sb.Append(TroubleshootingGuide);
                return sb.ToString();
            }

            if (AllAlreadyMinimum)
            {
                sb.AppendLine("所有受支持显示器当前均已处于硬件最低亮度，无法继续向下调暗。");
                sb.AppendLine("请先适当调高屏幕亮度后，再重新点击「测试调暗」。");
                sb.AppendLine();
            }
            else if (HasRestoreFailure)
            {
                sb.AppendLine("以下屏幕中有亮度恢复未确认的情况，请核对逐屏结果。");
                sb.AppendLine();
            }
            else if (AnySucceeded && !HasFailure)
            {
                sb.AppendLine("受支持显示器均已成功调暗至硬件最低亮度并自动恢复原亮度：");
                sb.AppendLine();
            }
            else if (AnySucceeded && HasFailure)
            {
                sb.AppendLine("部分显示器工作正常，但存在显示器未响应调暗，详情如下：");
                sb.AppendLine();
            }
            else
            {
                sb.AppendLine("未能成功调暗屏幕，详情如下：");
                sb.AppendLine();
            }

            foreach (var item in Items)
            {
                sb.Append("• [").Append(item.Channel).Append("] ").Append(item.DisplayName).Append("：");
                switch (item.DimStatus)
                {
                    case DisplayDimStatus.Succeeded:
                        sb.Append($"调暗成功（{item.OriginalBrightness} -> {item.DimmedReadback ?? item.TargetBrightness}），");
                        sb.AppendLine(item.Restored
                            ? $"已恢复原亮度（{item.RestoredReadback ?? item.OriginalBrightness}）"
                            : $"恢复可能未完成（目标 {item.OriginalBrightness}，当前 {item.RestoredReadback?.ToString() ?? "未知"}）");
                        break;

                    case DisplayDimStatus.SucceededUnverified:
                        sb.Append($"已下发调暗（{item.OriginalBrightness} -> {item.TargetBrightness}，设备不支持回读确认），");
                        sb.AppendLine(item.Restored ? "已下发恢复指令" : $"未确认恢复（目标 {item.OriginalBrightness}）");
                        break;

                    case DisplayDimStatus.AlreadyMinimum:
                        sb.AppendLine($"当前已为最低亮度（{item.OriginalBrightness}），已跳过");
                        break;

                    case DisplayDimStatus.IgnoredByMonitor:
                        sb.AppendLine($"写入被显示器忽略（写入 {item.TargetBrightness} 返回成功，但回读仍为 {item.DimmedReadback ?? item.OriginalBrightness}）");
                        break;

                    case DisplayDimStatus.WriteFailed:
                        sb.AppendLine($"写入失败（{item.Detail ?? "硬件接口拒绝或通信异常"}）");
                        break;
                }
            }

            if (HasFailure)
            {
                sb.AppendLine();
                sb.Append(TroubleshootingGuide);
            }

            return sb.ToString().TrimEnd();
        }
    }
}
