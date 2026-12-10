using System.Runtime.InteropServices;

namespace Working
{
    /// <summary>
    /// 基于精简原生 WASAPI COM 接口的系统音频输出检测。
    /// 仅只读枚举渲染端点与活跃会话，不注册音频通知回调，并确定性释放全部 COM 对象。
    /// </summary>
    internal static class MediaPlaybackGuard
    {
        private const int DataFlowRender = 0;
        private const uint DeviceStateActive = 0x00000001;
        private const uint ClsCtxAll = 0x17;
        private const int SessionStateActive = 1;

        private const float PeakThreshold = 0.0001f;
        private const int RequiredConsecutiveSamples = 2;

        /// <summary>已确认播放的活跃会话在静音片段期间的最长保护时间。</summary>
        private static readonly TimeSpan SilentGapHold = TimeSpan.FromMinutes(3);

        private static readonly int OwnPid = Environment.ProcessId;
        private static readonly Type? DeviceEnumeratorType = Type.GetTypeFromCLSID(new("BCDE0395-E52F-467C-8E3D-C4579291692E"));
        private static readonly Guid IidEndpointVolume = new("5CDF2C82-841E-4546-9722-0CF74078229A");
        private static readonly Guid IidSessionManager2 = new("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");

        private sealed class SessionTrack
        {
            public int ConsecutiveAudible;
            public bool Confirmed;
            public DateTime LastAudibleUtc;
        }

        private static readonly Dictionary<uint, SessionTrack> _tracks = new();

        public static void Reset() => _tracks.Clear();

        public static bool IsActive()
        {
            object? enumeratorObj = null;
            IAudioDeviceCollection? devices = null;

            try
            {
                if (DeviceEnumeratorType == null) return false;

                enumeratorObj = Activator.CreateInstance(DeviceEnumeratorType);
                if (enumeratorObj is not IAudioDeviceEnumerator enumerator)
                    return false;

                if (enumerator.EnumAudioEndpoints(DataFlowRender, DeviceStateActive, out devices) != 0 || devices == null)
                    return false;

                if (devices.GetCount(out int deviceCount) != 0 || deviceCount <= 0)
                {
                    _tracks.Clear();
                    return false;
                }

                var activePids = new HashSet<uint>();
                var audiblePeaks = new Dictionary<uint, float>();

                for (int i = 0; i < deviceCount; i++)
                {
                    IAudioDevice? device = null;
                    try
                    {
                        if (devices.Item(i, out device) != 0 || device == null)
                            continue;

                        ScanDevice(device, activePids, audiblePeaks);
                    }
                    finally
                    {
                        ReleaseCom(device);
                    }
                }

                return EvaluatePlayback(DateTime.UtcNow, activePids, audiblePeaks);
            }
            catch (Exception ex)
            {
                AppLog.Print("媒体", $"检测失败：{ex.Message}");
                return false;
            }
            finally
            {
                ReleaseCom(devices);
                ReleaseCom(enumeratorObj);
            }
        }

        private static void ScanDevice(
            IAudioDevice device,
            HashSet<uint> activePids,
            Dictionary<uint, float> audiblePeaks)
        {
            if (IsDeviceMuted(device))
                return;

            object? managerObj = null;
            IAudioSessionList? sessionList = null;

            try
            {
                Guid iid = IidSessionManager2;
                if (device.Activate(ref iid, ClsCtxAll, IntPtr.Zero, out managerObj) != 0
                    || managerObj is not IAudioSessionMgr2 manager)
                    return;

                if (manager.GetSessionEnumerator(out sessionList) != 0 || sessionList == null)
                    return;

                if (sessionList.GetCount(out int sessionCount) != 0 || sessionCount <= 0)
                    return;

                for (int i = 0; i < sessionCount; i++)
                {
                    IAudioSessionCtl? session = null;
                    try
                    {
                        if (sessionList.GetSession(i, out session) != 0 || session == null)
                            continue;

                        InspectSession(session, activePids, audiblePeaks);
                    }
                    finally
                    {
                        ReleaseCom(session);
                    }
                }
            }
            finally
            {
                ReleaseCom(sessionList);
                ReleaseCom(managerObj);
            }
        }

        private static bool IsDeviceMuted(IAudioDevice device)
        {
            object? volumeObj = null;
            try
            {
                Guid iid = IidEndpointVolume;
                if (device.Activate(ref iid, ClsCtxAll, IntPtr.Zero, out volumeObj) != 0
                    || volumeObj is not IAudioEndpointVol endpointVolume)
                    return false;

                return endpointVolume.GetMute(out bool muted) == 0 && muted;
            }
            catch
            {
                return false;
            }
            finally
            {
                ReleaseCom(volumeObj);
            }
        }

        private static void InspectSession(
            IAudioSessionCtl session,
            HashSet<uint> activePids,
            Dictionary<uint, float> audiblePeaks)
        {
            if (session.GetState(out int state) != 0 || state != SessionStateActive)
                return;

            if (session is not IAudioSessionCtl2 session2)
                return;

            // S_OK (0) 表示系统声音会话，跳过
            if (session2.IsSystemSoundsSession() == 0)
                return;

            if (session2.GetProcessId(out uint pid) != 0 || pid == 0 || pid == (uint)OwnPid)
                return;

            if (session is IAudioSessionVol volume
                && volume.GetMute(out bool muted) == 0
                && muted)
                return;

            activePids.Add(pid);

            if (session is IAudioSessionMeter meter
                && meter.GetPeakValue(out float peak) == 0
                && peak > PeakThreshold)
            {
                if (!audiblePeaks.TryGetValue(pid, out float prev) || peak > prev)
                    audiblePeaks[pid] = peak;
            }
        }

        private static bool EvaluatePlayback(
            DateTime now,
            HashSet<uint> activePids,
            Dictionary<uint, float> audiblePeaks)
        {
            // 已暂停、已静音或已退出的进程立即移出跟踪，不保留剩余宽限期
            if (_tracks.Count > 0)
            {
                List<uint>? toRemove = null;
                foreach (uint pid in _tracks.Keys)
                {
                    if (!activePids.Contains(pid))
                        (toRemove ??= new List<uint>()).Add(pid);
                }

                if (toRemove != null)
                {
                    foreach (uint pid in toRemove)
                        _tracks.Remove(pid);
                }
            }

            bool playing = false;
            foreach (uint pid in activePids)
            {
                if (!_tracks.TryGetValue(pid, out var track))
                {
                    track = new SessionTrack();
                    _tracks[pid] = track;
                }

                if (audiblePeaks.TryGetValue(pid, out float peak))
                {
                    if (track.ConsecutiveAudible < RequiredConsecutiveSamples)
                        track.ConsecutiveAudible++;

                    if (track.ConsecutiveAudible >= RequiredConsecutiveSamples)
                    {
                        track.Confirmed = true;
                        track.LastAudibleUtc = now;
                        playing = true;
                        AppLog.Print("媒体", $"检测到持续音频输出 pid={pid} peak={peak:F3}");
                    }
                    else
                    {
                        AppLog.Print("媒体", $"检测到单次音频采样 pid={pid} peak={peak:F3}（等待连续确认）");
                    }
                }
                else if (track.Confirmed && now - track.LastAudibleUtc < SilentGapHold)
                {
                    playing = true;
                }
                else
                {
                    track.ConsecutiveAudible = 0;
                    track.Confirmed = false;
                }
            }

            return playing;
        }

        private static void ReleaseCom(object? comObject)
        {
            if (comObject != null && Marshal.IsComObject(comObject))
            {
                try { Marshal.FinalReleaseComObject(comObject); }
                catch { }
            }
        }

        [ComImport]
        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioDeviceEnumerator
        {
            [PreserveSig]
            int EnumAudioEndpoints(int dataFlow, uint stateMask, out IAudioDeviceCollection? devices);
        }

        [ComImport]
        [Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioDeviceCollection
        {
            [PreserveSig]
            int GetCount(out int count);

            [PreserveSig]
            int Item(int index, out IAudioDevice? device);
        }

        [ComImport]
        [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioDevice
        {
            [PreserveSig]
            int Activate(ref Guid iid, uint clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object? instance);
        }

        [ComImport]
        [Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioEndpointVol
        {
            void _Slot0();
            void _Slot1();
            void _Slot2();
            void _Slot3();
            void _Slot4();
            void _Slot5();
            void _Slot6();
            void _Slot7();
            void _Slot8();
            void _Slot9();
            void _Slot10();
            void _Slot11();

            [PreserveSig]
            int GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
        }

        [ComImport]
        [Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionMgr2
        {
            void _Slot0();
            void _Slot1();

            [PreserveSig]
            int GetSessionEnumerator(out IAudioSessionList? enumerator);
        }

        [ComImport]
        [Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionList
        {
            [PreserveSig]
            int GetCount(out int count);

            [PreserveSig]
            int GetSession(int index, out IAudioSessionCtl? session);
        }

        [ComImport]
        [Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionCtl
        {
            [PreserveSig]
            int GetState(out int state);
        }

        [ComImport]
        [Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionCtl2
        {
            [PreserveSig]
            int GetState(out int state);
            void _Slot1();
            void _Slot2();
            void _Slot3();
            void _Slot4();
            void _Slot5();
            void _Slot6();
            void _Slot7();
            void _Slot8();
            void _Slot9();
            void _Slot10();

            [PreserveSig]
            int GetProcessId(out uint pid);

            [PreserveSig]
            int IsSystemSoundsSession();
        }

        [ComImport]
        [Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionVol
        {
            void _Slot0();
            void _Slot1();
            void _Slot2();

            [PreserveSig]
            int GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
        }

        [ComImport]
        [Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionMeter
        {
            [PreserveSig]
            int GetPeakValue(out float peak);
        }
    }
}
