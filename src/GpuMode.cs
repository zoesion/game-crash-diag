using System;
using System.Management;

// 显卡模式判断：有 NVIDIA 独显走 NVML；只有核显则走 LHM（Intel/AMD）。
public static class GpuMode
{
    public static string Kind = "unknown";     // nvidia | igpu | unknown
    public static string Vendor = "";         // nvidia | intel | amd
    public static string Name = "";
    public static string FaultProvider = "nvlddmkm";

    public static bool IsIGpu { get { return Kind == "igpu"; } }
    public static bool IsNvidia { get { return Kind == "nvidia"; } }

    public static void Detect()
    {
        bool nv = false, intel = false, amd = false;
        string nvName = "", igName = "";
        try
        {
            using (var s = new ManagementObjectSearcher("SELECT Name FROM Win32_VideoController"))
            {
                foreach (ManagementObject o in s.Get())
                {
                    string name = Convert.ToString(o["Name"]) ?? "";
                    if (name.Length == 0) continue;
                    if (name.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0) { nv = true; nvName = name; }
                    else if (name.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0) { intel = true; igName = name; }
                    else if (name.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             name.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0) { amd = true; igName = name; }
                }
            }
        }
        catch { }

        if (nv)
        {
            Kind = "nvidia"; Vendor = "nvidia"; Name = nvName; FaultProvider = "nvlddmkm";
        }
        else if (intel || amd)
        {
            Kind = "igpu"; Vendor = intel ? "intel" : "amd"; Name = igName;
            FaultProvider = intel ? "igfx" : "amdkmdag";
        }
        else
        {
            Kind = "unknown"; Vendor = ""; Name = ""; FaultProvider = "nvlddmkm";
        }
    }
}
