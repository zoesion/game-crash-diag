using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

// NVAPI 可行性探测：能不能初始化、能不能读到功耗策略、能不能读/写 Pstates。
// 只做只读探测（不调用任何 Set 接口），避免影响现在的 Afterburner 设置。
public static class NvApiProbe
{
    [DllImport("nvapi64.dll", EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr QueryInterface(uint id);

    private const uint ID_Initialize = 0x0150E828;
    private const uint ID_Unload = 0xD22BDD7E;
    private const uint ID_EnumPhysicalGPUs = 0xE5AC921F;
    private const uint ID_GetPstates20 = 0x6FF81213;
    private const uint ID_PowerPoliciesGetInfo = 0x34206D86;
    private const uint ID_PowerPoliciesGetStatus = 0x0EF379E4;
    private const uint ID_GetGpuName = 0xCEEE8E9F;

    [StructLayout(LayoutKind.Sequential)]
    private struct NV_GPU_POWER_POLICY_ENTRY
    {
        public uint Policy;
        public uint Unknown0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NV_GPU_POWER_POLICIES_INFO
    {
        public uint Version;
        public uint Count;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)]
        public NV_GPU_POWER_POLICY_ENTRY[] Entries;
    }

    public static string Run()
    {
        var sb = new System.Text.StringBuilder();
        try
        {
            IntPtr initPtr = QueryInterface(ID_Initialize);
            sb.AppendLine("  QueryInterface(Initialize) = " + (initPtr == IntPtr.Zero ? "NULL" : "OK"));
            if (initPtr == IntPtr.Zero) return sb.ToString();

            var init = (InitializeFn)Marshal.GetDelegateForFunctionPointer(initPtr, typeof(InitializeFn));
            int rc = init();
            sb.AppendLine("  NvAPI_Initialize() = " + rc);

            IntPtr enumPtr = QueryInterface(ID_EnumPhysicalGPUs);
            var enumGpus = (EnumGpusFn)Marshal.GetDelegateForFunctionPointer(enumPtr, typeof(EnumGpusFn));
            IntPtr[] gpus = new IntPtr[64];
            int count = 0;
            rc = enumGpus(gpus, ref count);
            sb.AppendLine("  EnumPhysicalGPUs() = " + rc + "  显卡数=" + count);

            IntPtr namePtr = QueryInterface(ID_GetGpuName);
            if (namePtr != IntPtr.Zero && count > 0)
            {
                var getName = (GetNameFn)Marshal.GetDelegateForFunctionPointer(namePtr, typeof(GetNameFn));
                var name = new byte[64];
                if (getName(gpus[0], name) == 0)
                    sb.AppendLine("  GPU 名称: " + System.Text.Encoding.ASCII.GetString(name).TrimEnd('\0'));
            }

            IntPtr infoPtr = QueryInterface(ID_PowerPoliciesGetInfo);
            IntPtr statPtr = QueryInterface(ID_PowerPoliciesGetStatus);
            sb.AppendLine("  PowerPoliciesGetInfo 指针: " + (infoPtr == IntPtr.Zero ? "NULL（不可用）" : "OK"));
            sb.AppendLine("  PowerPoliciesGetStatus 指针: " + (statPtr == IntPtr.Zero ? "NULL（不可用）" : "OK"));

            if (infoPtr != IntPtr.Zero && count > 0)
            {
                var getInfo = (PowerInfoFn)Marshal.GetDelegateForFunctionPointer(infoPtr, typeof(PowerInfoFn));
                var info = new NV_GPU_POWER_POLICIES_INFO();
                info.Version = (uint)Marshal.SizeOf(typeof(NV_GPU_POWER_POLICIES_INFO)) | (1u << 16);
                info.Entries = new NV_GPU_POWER_POLICY_ENTRY[4];
                rc = getInfo(gpus[0], ref info);
                sb.AppendLine("  PowerPoliciesGetInfo(gpu) = " + rc + "  策略数=" + info.Count);
                for (int i = 0; i < info.Count && i < 4; i++)
                    sb.AppendLine("     policy[" + i + "] = 0x" + info.Entries[i].Policy.ToString("X8"));
            }

            AppDomain.CurrentDomain.ProcessExit += delegate { };
            return sb.ToString();
        }
        catch (Exception ex)
        {
            sb.AppendLine("  异常: " + ex.GetType().Name + " " + ex.Message);
            return sb.ToString();
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int InitializeFn();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int EnumGpusFn(IntPtr[] handles, ref int count);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int GetNameFn(IntPtr gpu, byte[] name);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int PowerInfoFn(IntPtr gpu, ref NV_GPU_POWER_POLICIES_INFO info);
}
