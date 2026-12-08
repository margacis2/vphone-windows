using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace VPhoneLauncher {
    internal sealed class CoreInfo {
        public ulong Mask;
        public ushort Group;
        public byte EfficiencyClass;
    }

    internal sealed class HostHardware {
        public string CpuName;
        public string GpuName;
        public double TotalRamGb;
        public double FreeRamGb;
        public uint MemoryLoadPct;
        public int PhysicalCores;
        public int LogicalCores;
        public ulong RecommendedAffinityMask;
        public string TierName;
    }

    internal sealed class Profile {
        public string Name;
        public string MemArg;
        public int MemGb;
        public int MaxVcpus;
        public int TbSizeMb;
        public bool AutoTrimDefault;

        public int ResolveSmp(int physicalCores) {
            int hostReserve = physicalCores >= 6 ? 2 : (physicalCores >= 3 ? 1 : 0);
            int safeMax = Math.Max(2, physicalCores - hostReserve);
            return Math.Min(MaxVcpus, safeMax);
        }

        public double EstimatedHostGb {
            get { return (MemGb * 0.65) + (TbSizeMb / 1024.0) + 0.4; }
        }

        public override string ToString() {
            return Name;
        }
    }

    internal static class SystemProfiler {
        internal static readonly Profile[] Presets = new[] {
            new Profile {
                Name = "Low-End / 8 GB PC — 4 GB Guest, 4 vCPU max, 512 MB JIT + Auto-Trim",
                MemArg = "4G", MemGb = 4, MaxVcpus = 4, TbSizeMb = 512, AutoTrimDefault = true
            },
            new Profile {
                Name = "Smooth Low-RAM (8–16 GB PC) — 4 GB Guest, 6 vCPU max, 768 MB JIT + Auto-Trim",
                MemArg = "4G", MemGb = 4, MaxVcpus = 6, TbSizeMb = 768, AutoTrimDefault = true
            },
            new Profile {
                Name = "Balanced (16 GB Dedicated) — 5 GB Guest, 6 vCPU max, 1 GB JIT + Auto-Trim",
                MemArg = "5G", MemGb = 5, MaxVcpus = 6, TbSizeMb = 1024, AutoTrimDefault = true
            },
            new Profile {
                Name = "Stock Workstation (24+ GB) — 8 GB Guest, 8 vCPU max, 2 GB JIT",
                MemArg = "8G", MemGb = 8, MaxVcpus = 8, TbSizeMb = 2048, AutoTrimDefault = false
            }
        };

        public static HostHardware ProbeHardware() {
            var hw = new HostHardware {
                CpuName = ReadCpuName(),
                GpuName = ReadPrimaryGpuName(),
                LogicalCores = Environment.ProcessorCount
            };

            var mem = new NativeWin32.MEMORYSTATUSEX();
            if (NativeWin32.GlobalMemoryStatusEx(mem)) {
                hw.TotalRamGb = mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
                hw.FreeRamGb = mem.ullAvailPhys / (1024.0 * 1024.0 * 1024.0);
                hw.MemoryLoadPct = mem.dwMemoryLoad;
            }

            List<CoreInfo> cores = QueryPhysicalCores();
            hw.PhysicalCores = cores.Count > 0 ? cores.Count : Math.Max(2, hw.LogicalCores / 2);
            hw.RecommendedAffinityMask = ComputePhysicalCoreMask(cores, hw.PhysicalCores);

            if (hw.TotalRamGb <= 10.5 || hw.PhysicalCores <= 4) {
                hw.TierName = "Low-End PC";
            } else if (hw.TotalRamGb < 24.0) {
                hw.TierName = "Standard Laptop (16 GB)";
            } else {
                hw.TierName = "Workstation (24+ GB)";
            }
            return hw;
        }

        public static int SelectDefaultPresetIndex(HostHardware hw) {
            if (hw.TotalRamGb <= 10.5 || hw.PhysicalCores <= 4 || hw.FreeRamGb < 4.8) return 0;
            if (hw.TotalRamGb < 24.0) return 1;
            return 3;
        }

        private static List<CoreInfo> QueryPhysicalCores() {
            var list = new List<CoreInfo>();
            uint len = 0;
            NativeWin32.GetLogicalProcessorInformationEx(NativeWin32.RelationProcessorCore, IntPtr.Zero, ref len);
            if (Marshal.GetLastWin32Error() != NativeWin32.ERROR_INSUFFICIENT_BUFFER || len == 0) {
                return list;
            }

            IntPtr buf = Marshal.AllocHGlobal((int)len);
            try {
                if (!NativeWin32.GetLogicalProcessorInformationEx(NativeWin32.RelationProcessorCore, buf, ref len)) {
                    return list;
                }
                int offset = 0;
                while (offset < (int)len) {
                    IntPtr ptr = new IntPtr(buf.ToInt64() + offset);
                    int rel = Marshal.ReadInt32(ptr, 0);
                    int size = Marshal.ReadInt32(ptr, 4);
                    if (size <= 0) break;
                    if (rel == NativeWin32.RelationProcessorCore) {
                        byte eff = Marshal.ReadByte(ptr, 9);
                        ushort groupCount = (ushort)Marshal.ReadInt16(ptr, 30);
                        if (groupCount > 0) {
                            ulong mask = (ulong)Marshal.ReadInt64(ptr, 32);
                            ushort grp = (ushort)Marshal.ReadInt16(ptr, 40);
                            if (grp == 0 && mask != 0) {
                                list.Add(new CoreInfo { Mask = mask, Group = grp, EfficiencyClass = eff });
                            }
                        }
                    }
                    offset += size;
                }
            } finally {
                Marshal.FreeHGlobal(buf);
            }
            return list;
        }

        private static ulong ComputePhysicalCoreMask(List<CoreInfo> cores, int physicalCores) {
            if (cores.Count < 2 || Environment.ProcessorCount > 64) return 0;
            // Sort highest efficiency cores first so hybrid P-cores are prioritized over E-cores.
            cores.Sort((a, b) => b.EfficiencyClass.CompareTo(a.EfficiencyClass));
            int reserveForHost = physicalCores >= 6 ? 2 : (physicalCores >= 3 ? 1 : 0);
            int take = Math.Max(2, cores.Count - reserveForHost);
            ulong combined = 0;
            for (int i = 0; i < take && i < cores.Count; i++) {
                // Keep only one logical thread (lowest bit) per physical core to avoid SMT contention.
                ulong m = cores[i].Mask;
                ulong oneThread = m & (~m + 1UL);
                combined |= oneThread;
            }
            return combined;
        }

        public static void ApplyQemuTuning(int qemuPid, HostHardware hw) {
            try {
                using (Process p = Process.GetProcessById(qemuPid)) {
                    p.PriorityClass = hw.PhysicalCores >= 6
                        ? ProcessPriorityClass.AboveNormal
                        : ProcessPriorityClass.Normal;
                    if (hw.RecommendedAffinityMask != 0) {
                        p.ProcessorAffinity = new IntPtr(unchecked((long)hw.RecommendedAffinityMask));
                    }
                }
            } catch {}
        }

        public static string ReclaimUnusedMemory(int qemuPid) {
            double beforeWsMb = 0;
            double afterWsMb = 0;
            try {
                if (qemuPid > 0) {
                    using (Process q = Process.GetProcessById(qemuPid)) {
                        beforeWsMb = q.WorkingSet64 / (1024.0 * 1024.0);
                        NativeWin32.EmptyWorkingSet(q.Handle);
                        q.Refresh();
                        afterWsMb = q.WorkingSet64 / (1024.0 * 1024.0);
                    }
                }
                using (Process self = Process.GetCurrentProcess()) {
                    NativeWin32.EmptyWorkingSet(self.Handle);
                }
            } catch {}
            double saved = Math.Max(0, beforeWsMb - afterWsMb);
            return saved > 1.0
                ? string.Format("Trimmed {0:F0} MB unused working-set pages", saved)
                : "Working set trimmed cleanly";
        }

        public static double GetWslMemoryGb() {
            Process[] wsl = Process.GetProcessesByName("vmmemWSL");
            try {
                if (wsl.Length == 0) return 0;
                return wsl[0].WorkingSet64 / (1024.0 * 1024.0 * 1024.0);
            } finally {
                foreach (Process p in wsl) p.Dispose();
            }
        }

        public static void ShutdownWslIfRunning() {
            if (GetWslMemoryGb() <= 0) return;
            var psi = new ProcessStartInfo("wsl.exe", "--shutdown") {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using (Process p = Process.Start(psi)) {
                p.WaitForExit(15000);
            }
            System.Threading.Thread.Sleep(800);
        }

        public static void EnsureGpuPreference(string qemuExe) {
            try {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences")) {
                    if (key != null && key.GetValue(qemuExe) == null) {
                        key.SetValue(qemuExe, "GpuPreference=2;", RegistryValueKind.String);
                    }
                }
            } catch {}
        }

        private static string ReadCpuName() {
            try {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0")) {
                    if (k != null) {
                        object v = k.GetValue("ProcessorNameString");
                        if (v != null) return v.ToString().Trim();
                    }
                }
            } catch {}
            return "x86-64 CPU";
        }

        private static string ReadPrimaryGpuName() {
            try {
                using (RegistryKey cls = Registry.LocalMachine.OpenSubKey(
                    @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}")) {
                    if (cls != null) {
                        foreach (string sub in cls.GetSubKeyNames()) {
                            if (sub == "Properties") continue;
                            using (RegistryKey adapter = cls.OpenSubKey(sub)) {
                                if (adapter == null) continue;
                                object desc = adapter.GetValue("DriverDesc");
                                if (desc != null && !string.IsNullOrWhiteSpace(desc.ToString())) {
                                    return desc.ToString().Trim();
                                }
                            }
                        }
                    }
                }
            } catch {}
            return "Vulkan GPU";
        }
    }
}
