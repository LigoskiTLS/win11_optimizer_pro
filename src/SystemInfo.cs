using System;
using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace OtimizadorWin11
{
    public enum GpuVendor
    {
        Unknown,
        AMD,
        NVIDIA,
        Intel
    }

    public class HardwareSnapshot
    {
        public string CpuName { get; set; }
        public bool IsRyzenX3D { get; set; }
        public string GpuName { get; set; }
        public GpuVendor GpuVendor { get; set; }
        public double TotalRamGB { get; set; }
        public ulong TotalRamKB { get; set; }
        public double UsedRamGB { get; set; }
        public int ProcessCount { get; set; }
        public string OsBuild { get; set; }
        public bool IsTamperProtectionOn { get; set; }
        public bool IsDefenderRunning { get; set; }
    }

    public static class SystemInfo
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private class MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;

            public MEMORYSTATUSEX()
            {
                dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);

        public static HardwareSnapshot CaptureLiveCounters()
        {
            var snap = new HardwareSnapshot();
            try
            {
                var mem = new MEMORYSTATUSEX();
                if (GlobalMemoryStatusEx(mem))
                {
                    snap.TotalRamKB = mem.ullTotalPhys / 1024UL;
                    snap.TotalRamGB = Math.Round(mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0), 1);
                    ulong usedBytes = mem.ullTotalPhys - mem.ullAvailPhys;
                    snap.UsedRamGB = Math.Round(usedBytes / (1024.0 * 1024.0 * 1024.0), 1);
                }
            }
            catch { }

            try
            {
                snap.ProcessCount = Process.GetProcesses().Length;
            }
            catch { }

            return snap;
        }

        public static HardwareSnapshot Capture()
        {
            var snap = new HardwareSnapshot
            {
                CpuName = "Desconhecido",
                GpuName = "Desconhecida",
                GpuVendor = GpuVendor.Unknown,
                OsBuild = Environment.OSVersion.Version.Build.ToString()
            };

            try
            {
                var mem = new MEMORYSTATUSEX();
                if (GlobalMemoryStatusEx(mem))
                {
                    snap.TotalRamKB = mem.ullTotalPhys / 1024UL;
                    snap.TotalRamGB = Math.Round(mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0), 1);
                    ulong usedBytes = mem.ullTotalPhys - mem.ullAvailPhys;
                    snap.UsedRamGB = Math.Round(usedBytes / (1024.0 * 1024.0 * 1024.0), 1);
                }
            }
            catch { }

            try
            {
                snap.ProcessCount = Process.GetProcesses().Length;
                snap.IsDefenderRunning = Process.GetProcessesByName("MsMpEng").Length > 0;
            }
            catch { }

            try
            {
                using (var searcher = new ManagementObjectSearcher("SELECT Name FROM Win32_Processor"))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        var name = (obj["Name"] ?? "").ToString().Trim();
                        if (!string.IsNullOrEmpty(name))
                        {
                            snap.CpuName = name;
                            snap.IsRyzenX3D = name.IndexOf("X3D", StringComparison.OrdinalIgnoreCase) >= 0;
                            break;
                        }
                    }
                }
            }
            catch { }

            try
            {
                using (var searcher = new ManagementObjectSearcher("SELECT Name, AdapterCompatibility FROM Win32_VideoController"))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        var name = (obj["Name"] ?? "").ToString().Trim();
                        if (string.IsNullOrEmpty(name)) continue;

                        if (name.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            snap.GpuName = name;
                            snap.GpuVendor = GpuVendor.NVIDIA;
                            break;
                        }
                        if (name.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            name.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            snap.GpuName = name;
                            snap.GpuVendor = GpuVendor.AMD;
                            break;
                        }
                        if (name.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0 && snap.GpuVendor == GpuVendor.Unknown)
                        {
                            snap.GpuName = name;
                            snap.GpuVendor = GpuVendor.Intel;
                        }
                    }
                }
            }
            catch { }

            try
            {
                using (var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows Defender\Features"))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("TamperProtection");
                        if (val != null)
                        {
                            int tp = Convert.ToInt32(val);
                            // 5 = On, 0 or 4 = Off
                            snap.IsTamperProtectionOn = (tp == 5 || tp == 1);
                        }
                    }
                }
            }
            catch { }

            return snap;
        }
    }
}
