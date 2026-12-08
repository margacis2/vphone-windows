using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml;

namespace VPhoneLauncher {
    internal sealed class LaunchSession {
        public int QemuPid;
        public int GuestMemGb;
        public bool AutoTrim;
        public bool WaitForBoot;
    }

    internal sealed class LauncherForm : Form {
        private readonly string _installDir;
        private readonly string _savedVmFile;
        private readonly string _presetFile;
        private readonly HostHardware _hw;
        private readonly TextBox _vmBox;
        private readonly ComboBox _presetBox;
        private readonly CheckBox _stopWslCheck;
        private readonly CheckBox _autoTrimCheck;
        private readonly CheckBox _pinCoresCheck;
        private readonly Label _hwLabel;
        private readonly Label _ramLabel;
        private readonly Label _wslLabel;
        private readonly Label _statusLabel;
        private readonly Button _launchBtn;
        private readonly Button _stopBtn;
        private readonly Button _trimBtn;
        private readonly Timer _pollTimer;
        private readonly bool _autoLaunch;
        private bool _busy;

        public LaunchSession ResultSession { get; private set; }

        public LauncherForm(string installDir, string initialVm, HostHardware hw, bool autoLaunch) {
            _installDir = installDir;
            _hw = hw;
            _autoLaunch = autoLaunch;
            string appDataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "vphone-windows");
            _savedVmFile = Path.Combine(appDataDir, "vm-folder.txt");
            _presetFile = Path.Combine(appDataDir, "launcher-preset.txt");

            Text = "vphone-windows";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9.5f);
            ClientSize = new Size(585, 390);

            string icoPath = Path.Combine(_installDir, "vphone.ico");
            if (File.Exists(icoPath)) {
                try { Icon = new Icon(icoPath); } catch {}
            }

            var title = new Label {
                Text = "vphone-windows  •  " + _hw.TierName,
                Font = new Font("Segoe UI", 12.0f, FontStyle.Bold),
                Location = new Point(18, 14),
                AutoSize = true
            };

            _hwLabel = new Label {
                Location = new Point(18, 42),
                Size = new Size(548, 22),
                ForeColor = SystemColors.GrayText,
                Text = string.Format("{0} ({1}P/{2}T)  |  {3}",
                    _hw.CpuName, _hw.PhysicalCores, _hw.LogicalCores, _hw.GpuName)
            };

            var vmLbl = new Label { Text = "VM Folder:", Location = new Point(18, 76), AutoSize = true };
            _vmBox = new TextBox {
                Text = initialVm,
                Location = new Point(110, 73),
                Size = new Size(364, 24),
                ReadOnly = true
            };
            var browseBtn = new Button { Text = "Browse...", Location = new Point(482, 72), Size = new Size(84, 26) };
            browseBtn.Click += (s, e) => BrowseVmFolder();

            var presetLbl = new Label { Text = "Profile:", Location = new Point(18, 112), AutoSize = true };
            _presetBox = new ComboBox {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new Point(110, 109),
                Size = new Size(456, 26)
            };
            foreach (Profile p in SystemProfiler.Presets) _presetBox.Items.Add(p);
            _presetBox.SelectedIndex = LoadOrSelectPreset();
            _presetBox.SelectedIndexChanged += (s, e) => {
                Profile p = (Profile)_presetBox.SelectedItem;
                if (p != null) _autoTrimCheck.Checked = p.AutoTrimDefault;
            };

            _ramLabel = new Label { Location = new Point(18, 146), Size = new Size(548, 22) };
            _wslLabel = new Label { Location = new Point(18, 170), Size = new Size(548, 22) };

            _stopWslCheck = new CheckBox {
                Text = "Shut down background WSL2 before launch (frees vmmemWSL RAM)",
                Location = new Point(18, 198),
                AutoSize = true,
                Checked = true
            };
            _autoTrimCheck = new CheckBox {
                Text = "Auto-Trim unused QEMU memory pages in background (keeps RAM low)",
                Location = new Point(18, 222),
                AutoSize = true,
                Checked = ((Profile)_presetBox.SelectedItem).AutoTrimDefault
            };
            _pinCoresCheck = new CheckBox {
                Text = "Pin vCPUs to physical cores (reduces stuttering & keeps host responsive)",
                Location = new Point(18, 246),
                AutoSize = true,
                Checked = true
            };

            var statusBox = new GroupBox {
                Text = "Emulator Status",
                Location = new Point(18, 276),
                Size = new Size(548, 56)
            };
            _statusLabel = new Label {
                Location = new Point(12, 22),
                Size = new Size(524, 24),
                Text = "Checking..."
            };
            statusBox.Controls.Add(_statusLabel);

            _launchBtn = new Button { Text = "Launch iPhone", Location = new Point(18, 344), Size = new Size(165, 32) };
            _launchBtn.Font = new Font(Font, FontStyle.Bold);
            _launchBtn.Click += async (s, e) => await LaunchOrAttachAsync();

            _trimBtn = new Button { Text = "Free RAM Now", Location = new Point(193, 344), Size = new Size(125, 32) };
            _trimBtn.Click += (s, e) => {
                int qid = GetRunningQemuPid();
                _statusLabel.Text = SystemProfiler.ReclaimUnusedMemory(qid);
                RefreshStatus();
            };

            _stopBtn = new Button { Text = "Shut Down Cleanly", Location = new Point(328, 344), Size = new Size(148, 32) };
            _stopBtn.Click += async (s, e) => await StopCleanlyAsync();

            var closeBtn = new Button { Text = "Close", Location = new Point(486, 344), Size = new Size(80, 32) };
            closeBtn.Click += (s, e) => Close();

            Controls.AddRange(new Control[] {
                title, _hwLabel, vmLbl, _vmBox, browseBtn, presetLbl, _presetBox,
                _ramLabel, _wslLabel, _stopWslCheck, _autoTrimCheck, _pinCoresCheck,
                statusBox, _launchBtn, _trimBtn, _stopBtn, closeBtn
            });
            AcceptButton = _launchBtn;

            _pollTimer = new Timer { Interval = 2000 };
            _pollTimer.Tick += (s, e) => RefreshStatus();
            _pollTimer.Start();
            RefreshStatus();

            Shown += async (s, e) => {
                if (_autoLaunch) {
                    await LaunchOrAttachAsync();
                }
            };
        }

        private int LoadOrSelectPreset() {
            if (File.Exists(_presetFile)) {
                int idx;
                if (int.TryParse(File.ReadAllText(_presetFile).Trim(), out idx) &&
                    idx >= 0 && idx < SystemProfiler.Presets.Length) {
                    return idx;
                }
            }
            return SystemProfiler.SelectDefaultPresetIndex(_hw);
        }

        private void BrowseVmFolder() {
            using (var dlg = new FolderBrowserDialog()) {
                dlg.Description = "Choose the phone folder containing Disk.img, nvram.bin, ecid, and config.plist.";
                dlg.ShowNewFolderButton = false;
                if (Directory.Exists(_vmBox.Text)) dlg.SelectedPath = _vmBox.Text;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                string err = ValidateVmFolder(dlg.SelectedPath);
                if (err != null) {
                    MessageBox.Show(this, err, "vphone-windows", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                _vmBox.Text = dlg.SelectedPath;
                SaveVmFolder(dlg.SelectedPath);
            }
        }

        private void SaveVmFolder(string path) {
            Directory.CreateDirectory(Path.GetDirectoryName(_savedVmFile));
            File.WriteAllText(_savedVmFile, path + Environment.NewLine, new UTF8Encoding(false));
        }

        internal static string ValidateVmFolder(string vmDir) {
            if (string.IsNullOrWhiteSpace(vmDir) || !Directory.Exists(vmDir)) {
                return "Selected VM folder does not exist.";
            }
            string[] required = { "Disk.img", "nvram.bin", "ecid", "config.plist" };
            var missing = new List<string>();
            foreach (string f in required) {
                if (!File.Exists(Path.Combine(vmDir, f))) missing.Add(f);
            }
            return missing.Count == 0 ? null : "Folder is missing: " + string.Join(", ", missing.ToArray());
        }

        private static int GetRunningQemuPid() {
            Process[] qemus = Process.GetProcessesByName("qemu-system-aarch64");
            try {
                return qemus.Length > 0 ? qemus[0].Id : 0;
            } finally {
                foreach (Process p in qemus) p.Dispose();
            }
        }

        private void RefreshStatus() {
            var mem = new NativeWin32.MEMORYSTATUSEX();
            if (NativeWin32.GlobalMemoryStatusEx(mem)) {
                double totalGb = mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
                double availGb = mem.ullAvailPhys / (1024.0 * 1024.0 * 1024.0);
                _ramLabel.Text = string.Format("Host RAM: {0:F2} GB free of {1:F2} GB total ({2}% in use)",
                    availGb, totalGb, mem.dwMemoryLoad);
            }

            double wslGb = SystemProfiler.GetWslMemoryGb();
            if (wslGb > 0) {
                _wslLabel.Text = string.Format("WSL2 (vmmemWSL) is running and holding {0:F2} GB RAM", wslGb);
                _wslLabel.ForeColor = Color.DarkOrange;
            } else {
                _wslLabel.Text = "WSL2 is stopped (0 GB overhead)";
                _wslLabel.ForeColor = Color.DarkGreen;
            }

            if (_busy) return;

            Process[] qemus = Process.GetProcessesByName("qemu-system-aarch64");
            if (qemus.Length > 0) {
                double wsGb = qemus[0].WorkingSet64 / (1024.0 * 1024.0 * 1024.0);
                _statusLabel.Text = string.Format("Running (PID {0}) — Using {1:F2} GB RAM", qemus[0].Id, wsGb);
                _launchBtn.Text = "Open Phone Window";
                _launchBtn.Enabled = true;
                _stopBtn.Enabled = true;
                _trimBtn.Enabled = true;
                _presetBox.Enabled = false;
            } else {
                _statusLabel.Text = "Stopped — Ready to launch";
                _launchBtn.Text = "Launch iPhone";
                _launchBtn.Enabled = true;
                _stopBtn.Enabled = false;
                _trimBtn.Enabled = false;
                _presetBox.Enabled = true;
            }
            foreach (Process p in qemus) p.Dispose();
        }

        private async Task LaunchOrAttachAsync() {
            int existingPid = GetRunningQemuPid();
            if (existingPid > 0) {
                Profile curPreset = (Profile)_presetBox.SelectedItem;
                ResultSession = new LaunchSession {
                    QemuPid = existingPid,
                    GuestMemGb = curPreset.MemGb,
                    AutoTrim = _autoTrimCheck.Checked,
                    WaitForBoot = false
                };
                DialogResult = DialogResult.OK;
                Close();
                return;
            }

            string vmDir = _vmBox.Text.Trim();
            string err = ValidateVmFolder(vmDir);
            if (err != null) {
                MessageBox.Show(this, err, "vphone-windows", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            SaveVmFolder(vmDir);

            Profile preset = (Profile)_presetBox.SelectedItem;
            _busy = true;
            _launchBtn.Enabled = false;
            _presetBox.Enabled = false;

            try {
                if (_stopWslCheck.Checked && SystemProfiler.GetWslMemoryGb() > 0) {
                    _statusLabel.Text = "Shutting down WSL2 to reclaim RAM...";
                    await Task.Run(() => SystemProfiler.ShutdownWslIfRunning());
                }

                var mem = new NativeWin32.MEMORYSTATUSEX();
                if (NativeWin32.GlobalMemoryStatusEx(mem)) {
                    double availGb = mem.ullAvailPhys / (1024.0 * 1024.0 * 1024.0);
                    if (availGb < preset.EstimatedHostGb && _presetBox.SelectedIndex > 0) {
                        DialogResult dr = MessageBox.Show(this,
                            string.Format("Only {0:F2} GB RAM is free right now.\n\nSwitch to the Low-End PC preset (4 GB guest, 512 MB JIT + Auto-Trim) to prevent Windows lag?",
                                availGb),
                            "Low Free Memory Warning", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
                        if (dr == DialogResult.Cancel) return;
                        if (dr == DialogResult.Yes) {
                            _presetBox.SelectedIndex = 0;
                            preset = SystemProfiler.Presets[0];
                        }
                    }
                }

                Directory.CreateDirectory(Path.GetDirectoryName(_presetFile));
                File.WriteAllText(_presetFile, _presetBox.SelectedIndex.ToString());
                SystemProfiler.EnsureGpuPreference(Path.Combine(_installDir, "bin", "qemu-system-aarch64.exe"));

                int smp = preset.ResolveSmp(_hw.PhysicalCores);
                _statusLabel.Text = string.Format("Starting QEMU ({0} RAM, {1} vCPU, {2} MB JIT)...",
                    preset.MemArg, smp, preset.TbSizeMb);

                int pid = LaunchQemuDirect(_installDir, vmDir, preset, smp, _hw, _pinCoresCheck.Checked, 4455, 4456);
                ResultSession = new LaunchSession {
                    QemuPid = pid,
                    GuestMemGb = preset.MemGb,
                    AutoTrim = _autoTrimCheck.Checked,
                    WaitForBoot = true
                };
                DialogResult = DialogResult.OK;
                Close();
            } catch (Exception ex) {
                MessageBox.Show(this, "Failed to launch emulator:\n\n" + ex.Message,
                    "vphone-windows", MessageBoxButtons.OK, MessageBoxIcon.Error);
                _statusLabel.Text = "Launch failed.";
            } finally {
                _busy = false;
                RefreshStatus();
            }
        }

        private async Task StopCleanlyAsync() {
            if (GetRunningQemuPid() == 0) return;
            _busy = true;
            _stopBtn.Enabled = false;
            _statusLabel.Text = "Sending clean shutdown to iOS...";

            try {
                var client = new VphonedClient(4456);
                bool rpcSent = await Task.Run(() => client.Shutdown());
                if (!rpcSent) {
                    DialogResult dr = MessageBox.Show(this,
                        "iOS did not answer vphoned shutdown (it may still be booting). Force stop QEMU now?",
                        "vphone-windows", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                    if (dr == DialogResult.Yes) {
                        foreach (Process p in Process.GetProcessesByName("qemu-system-aarch64")) {
                            try { p.Kill(); } catch {}
                            p.Dispose();
                        }
                    }
                    return;
                }

                _statusLabel.Text = "iOS is flushing disk and powering off...";
                bool exited = await Task.Run(() => {
                    for (int i = 0; i < 45; i++) {
                        if (GetRunningQemuPid() == 0) return true;
                        System.Threading.Thread.Sleep(1000);
                    }
                    return false;
                });
                _statusLabel.Text = exited ? "Stopped cleanly" : "Still shutting down";
            } finally {
                _busy = false;
                RefreshStatus();
            }
        }

        internal static int LaunchQemuDirect(
            string installDir, string vmDir, Profile preset, int smp,
            HostHardware hw, bool pinPhysicalCores, int qmpPort, int vsockPort) {

            string binDir = Path.Combine(installDir, "bin");
            string shareDir = Path.Combine(installDir, "share");
            string qemuExe = Path.Combine(binDir, "qemu-system-aarch64.exe");
            if (!File.Exists(qemuExe)) throw new FileNotFoundException("QEMU executable not found", qemuExe);

            string ecid = File.ReadAllText(Path.Combine(vmDir, "ecid")).Trim();
            string res = File.Exists(Path.Combine(vmDir, "gfx-res"))
                ? File.ReadAllText(Path.Combine(vmDir, "gfx-res")).Trim()
                : "860x1864";

            string rom = "AVPBooter.vresearch1.bin";
            string seprom = "AVPSEPBooter.vresearch1.bin";
            ReadRomImages(Path.Combine(vmDir, "config.plist"), ref rom, ref seprom);

            string vmPosix = vmDir.Replace('\\', '/');
            string sharePosix = shareDir.Replace('\\', '/');

            var args = new List<string> {
                "-M", string.Format("vresearch101,ecid={0},sep-rom={1}/{2},gfx-device=apple-gfx-mmio,memory-backend=ram0,gfx-modes={3}@60", ecid, vmPosix, seprom, res),
                "-accel", "tcg,tb-size=" + preset.TbSizeMb,
                "-smp", string.Format("{0},maxcpus={1}", smp, smp + 1),
                "-m", preset.MemArg,
                "-bios", vmPosix + "/" + rom,
                "-drive", string.Format("file={0}/nvram.bin,if=pflash,format=raw,offset=16384,file.locking=off", vmPosix),
                "-drive", string.Format("file={0}/Disk.img,if=pflash,format=raw,file.locking=off", vmPosix),
                "-drive", string.Format("file={0}/Disk.img,if=none,id=root-pci,format=raw,file.locking=off", vmPosix),
                "-drive", string.Format("file={0}/nvram.bin,if=none,id=aux-pci,format=raw,offset=16384,file.locking=off", vmPosix),
                "-object", string.Format("memory-backend-ram,id=ram0,size={0},share=on", preset.MemArg),
                "-global", "apple-gfx-mmio.resolution=" + res,
                "-serial", string.Format("file:{0}/serial.log", vmPosix),
                "-monitor", "none",
                "-display", "none",
                "-qmp", string.Format("tcp:127.0.0.1:{0},server=on,wait=off", qmpPort)
            };
            if (File.Exists(Path.Combine(vmDir, "SEPStorage"))) {
                args.Add("-drive");
                args.Add(string.Format("file={0}/SEPStorage,if=none,id=sep-storage,format=raw,file.locking=off", vmPosix));
            }
            if (Directory.Exists(shareDir)) {
                args.Add("-L");
                args.Add(sharePosix);
            }
            if (vsockPort > 0) {
                args.Add("-device");
                args.Add("virtio-vsock-user-pci,guest-cid=3,host-port=" + vsockPort);
            }

            var cmdBuilder = new StringBuilder();
            cmdBuilder.Append(QuoteArg(qemuExe));
            foreach (string a in args) cmdBuilder.Append(' ').Append(QuoteArg(a));

            var envMap = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (System.Collections.DictionaryEntry de in Environment.GetEnvironmentVariables()) {
                envMap[(string)de.Key] = (string)de.Value;
            }
            string oldPath = envMap.ContainsKey("Path") ? envMap["Path"] : "";
            envMap["Path"] = binDir + ";" + oldPath;
            envMap["VPHONE_TARGET_PAGE_BITS"] = "14";
            envMap["VPHONE_TLB_RANGE_PAGES"] = "1";
            envMap["VPHONE_XPAGE_LINKS"] = "1";
            envMap["VPHONE_RET_PREFETCH"] = "2";
            envMap["QEMU_TLB_UNSYNCED"] = "2";
            envMap["VPHONE_XHCI_NONREMOVABLE"] = "0x1fe";
            envMap["REIMS_VGPU_WINDOW"] = "1";
            envMap["REIMS_VGPU_WINDOW_TITLE"] = "vphone-windows";

            var envBlock = new StringBuilder();
            foreach (KeyValuePair<string, string> kv in envMap) {
                envBlock.Append(kv.Key).Append('=').Append(kv.Value).Append('\0');
            }
            envBlock.Append('\0');
            byte[] envBytes = Encoding.Unicode.GetBytes(envBlock.ToString());

            var sa = new NativeWin32.SECURITY_ATTRIBUTES {
                nLength = Marshal.SizeOf(typeof(NativeWin32.SECURITY_ATTRIBUTES)),
                bInheritHandle = true
            };
            IntPtr hNull = NativeWin32.INVALID_HANDLE_VALUE;
            IntPtr hOut = NativeWin32.INVALID_HANDLE_VALUE;
            IntPtr hErr = NativeWin32.INVALID_HANDLE_VALUE;
            IntPtr envPtr = Marshal.AllocHGlobal(envBytes.Length);
            try {
                Marshal.Copy(envBytes, 0, envPtr, envBytes.Length);
                hNull = NativeWin32.CreateFile("NUL", NativeWin32.GENERIC_READ,
                    NativeWin32.FILE_SHARE_READ | NativeWin32.FILE_SHARE_WRITE,
                    ref sa, NativeWin32.OPEN_EXISTING, NativeWin32.FILE_ATTRIBUTE_NORMAL, IntPtr.Zero);
                hOut = NativeWin32.CreateFile(Path.Combine(vmDir, "qemu.out.log"), NativeWin32.GENERIC_WRITE,
                    NativeWin32.FILE_SHARE_READ | NativeWin32.FILE_SHARE_WRITE,
                    ref sa, NativeWin32.CREATE_ALWAYS, NativeWin32.FILE_ATTRIBUTE_NORMAL, IntPtr.Zero);
                hErr = NativeWin32.CreateFile(Path.Combine(vmDir, "qemu.err.log"), NativeWin32.GENERIC_WRITE,
                    NativeWin32.FILE_SHARE_READ | NativeWin32.FILE_SHARE_WRITE,
                    ref sa, NativeWin32.CREATE_ALWAYS, NativeWin32.FILE_ATTRIBUTE_NORMAL, IntPtr.Zero);

                var si = new NativeWin32.STARTUPINFO {
                    cb = Marshal.SizeOf(typeof(NativeWin32.STARTUPINFO)),
                    dwFlags = NativeWin32.STARTF_USESTDHANDLES,
                    hStdInput = hNull,
                    hStdOutput = hOut,
                    hStdError = hErr
                };
                uint prio = hw.PhysicalCores >= 6
                    ? NativeWin32.ABOVE_NORMAL_PRIORITY_CLASS
                    : NativeWin32.NORMAL_PRIORITY_CLASS;
                uint flags = NativeWin32.CREATE_NO_WINDOW | NativeWin32.CREATE_UNICODE_ENVIRONMENT | prio;
                NativeWin32.PROCESS_INFORMATION pi;
                if (!NativeWin32.CreateProcess(qemuExe, cmdBuilder.ToString(),
                    IntPtr.Zero, IntPtr.Zero, true, flags, envPtr, vmDir, ref si, out pi)) {
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                }
                int pid = pi.dwProcessId;
                NativeWin32.CloseHandle(pi.hThread);
                NativeWin32.CloseHandle(pi.hProcess);

                if (pinPhysicalCores) {
                    SystemProfiler.ApplyQemuTuning(pid, hw);
                }
                return pid;
            } finally {
                Marshal.FreeHGlobal(envPtr);
                if (hNull != NativeWin32.INVALID_HANDLE_VALUE) NativeWin32.CloseHandle(hNull);
                if (hOut != NativeWin32.INVALID_HANDLE_VALUE) NativeWin32.CloseHandle(hOut);
                if (hErr != NativeWin32.INVALID_HANDLE_VALUE) NativeWin32.CloseHandle(hErr);
            }
        }

        private static string QuoteArg(string arg) {
            string s = Regex.Replace(arg, @"(\\*)" + "\"", "$1$1\\\"");
            s = Regex.Replace(s, @"(\\+)$", "$1$1");
            return "\"" + s + "\"";
        }

        private static void ReadRomImages(string plistPath, ref string rom, ref string seprom) {
            var doc = new XmlDocument { XmlResolver = null };
            doc.Load(plistPath);
            XmlNode topDict = doc.SelectSingleNode("/plist/dict");
            if (topDict == null) return;
            XmlNodeList nodes = topDict.ChildNodes;
            for (int i = 0; i + 1 < nodes.Count; i++) {
                if (nodes[i].Name == "key" && nodes[i].InnerText == "romImages") {
                    XmlNodeList sub = nodes[i + 1].ChildNodes;
                    for (int j = 0; j + 1 < sub.Count; j++) {
                        if (sub[j].InnerText == "avpBooter") rom = sub[j + 1].InnerText;
                        if (sub[j].InnerText == "avpSEPBooter") seprom = sub[j + 1].InnerText;
                    }
                    break;
                }
            }
        }

        protected override void Dispose(bool disposing) {
            if (disposing && _pollTimer != null) _pollTimer.Dispose();
            base.Dispose(disposing);
        }
    }

    internal static class Program {
        [STAThread]
        private static void Main(string[] args) {
            NativeWin32.SetProcessDPIAware();
            NativeWin32.SetCurrentProcessExplicitAppUserModelID("AtomSprout.vphone-windows");
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string installDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            if (!File.Exists(Path.Combine(installDir, "bin", "qemu-system-aarch64.exe"))) {
                string local = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Programs", "vphone-windows");
                if (File.Exists(Path.Combine(local, "bin", "qemu-system-aarch64.exe"))) {
                    installDir = local;
                }
            }

            if (args.Length > 0 && string.Equals(args[0], "--stop", StringComparison.OrdinalIgnoreCase)) {
                new VphonedClient(4456).Shutdown();
                return;
            }

            string savedFile = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "vphone-windows", "vm-folder.txt");
            string initialVm = File.Exists(savedFile) ? File.ReadAllText(savedFile).Trim() : @"C:\vphone\ios27";
            HostHardware hw = SystemProfiler.ProbeHardware();
            bool autoLaunch = args.Length > 0 && string.Equals(args[0], "--launch", StringComparison.OrdinalIgnoreCase);

            LaunchSession session;
            using (var launcher = new LauncherForm(installDir, initialVm, hw, autoLaunch)) {
                if (launcher.ShowDialog() != DialogResult.OK || launcher.ResultSession == null) {
                    return;
                }
                session = launcher.ResultSession;
            }

            // Trim launcher setup objects right before entering the lightweight Phone Shell loop.
            SystemProfiler.ReclaimUnusedMemory(0);
            Application.Run(new PhoneShellForm(
                installDir, session.QemuPid, session.GuestMemGb, session.AutoTrim, session.WaitForBoot));
        }
    }
}
