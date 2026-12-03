using System;
using System.Runtime.InteropServices;

// 判断"现在系统是不是在放声音"。
//
// 目的：浏览器窗口化看视频、视频客户端播放时，屏幕不该因为 5 分钟没键鼠输入而关闭。
// 只看"有没有声音"是最省事又足够准的信号：
//   · 视频在播 → 一定有声音（除非静音/无声片）
//   · 暂停/停止 → 没有声音 → 允许关屏
//
// 实现走 CoreAudio 的 IAudioMeterInformation：拿默认播放设备的峰值电平。
// 不需要枚举会话、不需要知道是哪个进程，代码量和风险都小。
public static class AudioActivity
{
    private const int CLSCTX_ALL = 23;
    private const int DEVICE_STATE_ACTIVE = 1;
    private const int E_RENDER = 0;       // dataFlow = eRender
    private const int E_CONSOLE = 0;      // 系统声音用的"默认设备"
    private const int E_MULTIMEDIA = 1;   // 媒体播放用的"默认设备"（可能和上面不是同一个）

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
        int GetDevice(string id, out IMMDevice device);
        int RegisterEndpointNotificationCallback(IntPtr client);
        int UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        int Activate(ref Guid iid, int clsCtx, IntPtr activationParams,
                     [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        int OpenPropertyStore(int stgmAccess, out IntPtr properties);
        int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        int GetState(out int state);
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioMeterInformation
    {
        int GetPeakValue(out float peak);
        int GetMeteringChannelCount(out int channelCount);
        int GetChannelsPeakValues(int channelCount, [Out] float[] peakValues);
        int QueryHardwareSupport(out int hardwareSupportMask);
    }

    /// <summary>
    /// 当前的峰值电平（0.0 ~ 1.0），取"系统默认设备"和"媒体默认设备"里较大的那个。
    /// 为什么要两个：插耳机/蓝牙之后，Windows 有时只把"媒体默认设备"切过去，
    /// 系统默认设备还是原来的扬声器，只看一个会误判成没声音。
    /// 麦克风不参与判断 —— 这里读的是播放（render）方向的电平。
    /// </summary>
    public static float Peak()
    {
        float a = PeakForRole(E_CONSOLE);
        float b = PeakForRole(E_MULTIMEDIA);
        return a > b ? a : b;
    }

    private static float PeakForRole(int role)
    {
        object enumeratorObj = null;
        object deviceObj = null;
        object meterObj = null;
        try
        {
            enumeratorObj = new MMDeviceEnumerator();
            var enumerator = (IMMDeviceEnumerator)enumeratorObj;
            IMMDevice device;
            if (enumerator.GetDefaultAudioEndpoint(E_RENDER, role, out device) != 0 || device == null) return 0f;
            deviceObj = device;

            Guid iid = typeof(IAudioMeterInformation).GUID;
            object meter;
            if (device.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out meter) != 0 || meter == null) return 0f;
            meterObj = meter;

            var info = (IAudioMeterInformation)meter;
            float peak;
            if (info.GetPeakValue(out peak) != 0) return 0f;
            return peak;
        }
        catch { return 0f; }
        finally
        {
            try { if (meterObj != null) Marshal.ReleaseComObject(meterObj); } catch { }
            try { if (deviceObj != null) Marshal.ReleaseComObject(deviceObj); } catch { }
            try { if (enumeratorObj != null) Marshal.ReleaseComObject(enumeratorObj); } catch { }
        }
    }

    /// <summary>有没有声音在放（阈值很低，避免底噪误判）。</summary>
    public static bool IsPlaying(float threshold = 0.002f)
    {
        return Peak() > threshold;
    }
}
