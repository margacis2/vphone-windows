using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace VPhoneLauncher {
    internal sealed class PhoneShellForm : Form {
        private readonly string _installDir;
        private readonly VphonedClient _client;
        private readonly int _guestMemGb;
        private readonly bool _autoTrim;
        private readonly Panel _view;
        private readonly MenuStrip _menu;
        private readonly StatusStrip _bar;
        private readonly ToolStripStatusLabel _stateLabel;
        private readonly ToolStripStatusLabel _ramLabel;
        private readonly ToolStripStatusLabel _zoomLabel;
        private readonly Timer _statusTimer;
        private readonly Timer _adoptTimer;

        private int _qemuPid;
        private IntPtr _phoneHwnd = IntPtr.Zero;
        private int _nativeW = 860;
        private int _nativeH = 1864;
        private bool _ready;
        private int _unlockLeft;
        private int _ticks;
        private bool _initialBootTrimDone;
        private DateTime _readySinceUtc = DateTime.MinValue;
        private bool _checkingHealth;
        private bool _closing;
        private bool _forceCloseNow;
        private Icon _largeIcon;
        private Icon _smallIcon;

        public PhoneShellForm(string installDir, int qemuPid, int guestMemGb, bool autoTrim, bool waitForBoot) {
            _installDir = installDir;
            _qemuPid = qemuPid;
            _guestMemGb = guestMemGb;
            _autoTrim = autoTrim;
            _ready = !waitForBoot;
            _client = new VphonedClient(4456);

            Text = "vphone-windows";
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.Black;

            string icoPath = Path.Combine(_installDir, "vphone.ico");
            if (File.Exists(icoPath)) {
                try {
                    _largeIcon = new Icon(icoPath, 256, 256);
                    _smallIcon = new Icon(icoPath, 32, 32);
                    Icon = _smallIcon;
                } catch {}
            }

            float k = 1.0f;
            using (Graphics g = CreateGraphics()) { k = g.DpiX / 96.0f; }
            var font = new Font("Segoe UI", 12.0f * k, FontStyle.Regular, GraphicsUnit.Pixel);

            _menu = new MenuStrip { Font = font };
            _bar = new StatusStrip {
                SizingGrip = false,
                Font = font,
                BackColor = SystemColors.Control,
                ForeColor = SystemColors.ControlText
            };

            _stateLabel = new ToolStripStatusLabel {
                Spring = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Text = waitForBoot ? "iOS is starting (about a minute)" : "Ready"
            };
            _ramLabel = new ToolStripStatusLabel { Text = "" };
            _zoomLabel = new ToolStripStatusLabel { Text = "" };
            _bar.Items.Add(_stateLabel);
            _bar.Items.Add(_ramLabel);
            _bar.Items.Add(_zoomLabel);

            BuildMenus(font);

            _view = new Panel { Dock = DockStyle.Fill, BackColor = Color.Black };
            Controls.Add(_view);
            Controls.Add(_bar);
            Controls.Add(_menu);
            MainMenuStrip = _menu;

            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(430, 1000);
            int chrome = _menu.Height + _bar.Height;
            double startScale = Math.Min(1.0, (area.Height * 0.86 - (Height - ClientSize.Height) - chrome) / 1864.0);
            ClientSize = new Size((int)(860 * startScale), (int)(1864 * startScale) + chrome);
            Location = new Point(
                area.Left + (area.Width - Width) / 2,
                area.Top + (area.Height - Height) / 2);

            _view.Resize += (s, e) => PlaceAdoptedWindow();
            Move += (s, e) => PlaceAdoptedWindow();
            ResizeEnd += (s, e) => SnapAspectOnResizeEnd();
            FormClosing += OnShellClosing;
            Shown += (s, e) => {
                if (_largeIcon != null) NativeWin32.SendMessage(Handle, 0x80, (IntPtr)1, _largeIcon.Handle);
                if (_smallIcon != null) NativeWin32.SendMessage(Handle, 0x80, (IntPtr)0, _smallIcon.Handle);
            };

            _statusTimer = new Timer { Interval = 3000 };
            _statusTimer.Tick += async (s, e) => await OnStatusTickAsync();
            _statusTimer.Start();

            _adoptTimer = new Timer { Interval = 100 };
            _adoptTimer.Tick += (s, e) => TryAdoptQemuWindow();
            _adoptTimer.Start();
            UpdateMemoryStatus();
        }

        private void BuildMenus(Font font) {
            var mPhone = new ToolStripMenuItem("&Phone");
            AddActionItem(mPhone, "&Home", Keys.Control | Keys.H, () => {
                var st = _client.Rpc("notify.state",
                    new Dictionary<string, object> { { "name", "com.apple.springboard.lockstate" } }, 10000);
                bool locked = st.ContainsKey("state") && Convert.ToInt64(st["state"]) != 0;
                if (locked) _client.Rpc("screen.unlock", null, 10000);
                else _client.Rpc("input.button", new Dictionary<string, object> { { "name", "home" } }, 10000);
                return "Home";
            });
            AddActionItem(mPhone, "&Lock / Wake", Keys.Control | Keys.L, () => {
                var st = _client.Rpc("notify.state",
                    new Dictionary<string, object> { { "name", "com.apple.springboard.hasBlankedScreen" } }, 10000);
                bool off = st.ContainsKey("state") && Convert.ToInt64(st["state"]) != 0;
                _client.Rpc("input.button", new Dictionary<string, object> { { "name", off ? "wake" : "power" } }, 10000);
                return "Lock / Wake";
            });
            mPhone.DropDownItems.Add(new ToolStripSeparator());
            AddActionItem(mPhone, "Volume &up", Keys.Control | Keys.Up, () => SendVolumeButton("volume-up"));
            AddActionItem(mPhone, "Volume &down", Keys.Control | Keys.Down, () => SendVolumeButton("volume-down"));
            AddActionItem(mPhone, "&Mute", Keys.Control | Keys.M, () => {
                _client.Rpc("input.button", new Dictionary<string, object> { { "name", "mute" } }, 10000);
                return "Mute switched";
            });
            mPhone.DropDownItems.Add(new ToolStripSeparator());
            AddActionItem(mPhone, "&Screenshot", Keys.Control | Keys.S, () => {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "vphone");
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, "vphone-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".jpg");
                _client.SaveScreenshot(file);
                return "Saved " + Path.GetFileName(file);
            });
            var openShots = new ToolStripMenuItem("Open screenshot &folder");
            openShots.Click += (s, e) => {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "vphone");
                Directory.CreateDirectory(dir);
                Process.Start("explorer.exe", dir);
            };
            mPhone.DropDownItems.Add(openShots);
            mPhone.DropDownItems.Add(new ToolStripSeparator());

            var trimItem = new ToolStripMenuItem("Free &Unused RAM", null, (s, e) => {
                string msg = SystemProfiler.ReclaimUnusedMemory(_qemuPid);
                UpdateMemoryStatus();
                _stateLabel.Text = msg;
            }) { ShortcutKeys = Keys.Control | Keys.R };
            mPhone.DropDownItems.Add(trimItem);

            mPhone.DropDownItems.Add(new ToolStripSeparator());
            var quit = new ToolStripMenuItem("Shut &down");
            quit.Click += (s, e) => Close();
            mPhone.DropDownItems.Add(quit);

            var mView = new ToolStripMenuItem("&View");
            AddZoomItem(mView, "&Actual size", 1.0, Keys.Control | Keys.D1);
            AddZoomItem(mView, "&75%", 0.75, Keys.Control | Keys.D2);
            AddZoomItem(mView, "&50%", 0.50, Keys.Control | Keys.D3);
            AddZoomItem(mView, "&Fit to screen", 0.0, Keys.Control | Keys.D0);

            foreach (ToolStripMenuItem m in new[] { mPhone, mView }) {
                _menu.Items.Add(m);
                m.DropDown.Font = font;
                foreach (ToolStripItem sub in m.DropDownItems) sub.Font = font;
            }
        }

        private string SendVolumeButton(string name) {
            Dictionary<string, object> r = _client.Rpc("input.button",
                new Dictionary<string, object> { { "name", name } }, 10000);
            if (r.ContainsKey("active_volume")) {
                return string.Format("Volume {0:P0}", Convert.ToDouble(r["active_volume"]));
            }
            return name;
        }

        private void AddActionItem(ToolStripMenuItem parent, string text, Keys shortcut, Func<string> action) {
            var item = new ToolStripMenuItem(text) { ShortcutKeys = shortcut };
            item.Click += async (s, e) => {
                if (!_ready) {
                    _stateLabel.Text = "iOS is still starting";
                    return;
                }
                try {
                    string result = await Task.Run(action);
                    _stateLabel.Text = result;
                } catch (Exception ex) {
                    _stateLabel.Text = "Did not work: " + ex.Message;
                }
            };
            parent.DropDownItems.Add(item);
        }

        private void AddZoomItem(ToolStripMenuItem parent, string text, double scale, Keys shortcut) {
            var item = new ToolStripMenuItem(text) { ShortcutKeys = shortcut };
            item.Click += (s, e) => SetScale(scale);
            parent.DropDownItems.Add(item);
        }

        private void SetScale(double s) {
            Rectangle area = Screen.FromControl(this).WorkingArea;
            int chrome = _menu.Height + _bar.Height;
            int frame = Height - ClientSize.Height;
            double most = (area.Height - frame - chrome) / (double)_nativeH;
            if (s <= 0 || s > most) s = most;
            WindowState = FormWindowState.Normal;
            ClientSize = new Size((int)Math.Round(_nativeW * s), (int)Math.Round(_nativeH * s) + chrome);
            if (Bottom > area.Bottom) Top = Math.Max(area.Top, area.Bottom - Height);
            if (Right > area.Right) Left = Math.Max(area.Left, area.Right - Width);
        }

        private void PlaceAdoptedWindow() {
            if (_phoneHwnd != IntPtr.Zero && WindowState != FormWindowState.Minimized) {
                Rectangle r = _view.RectangleToScreen(_view.ClientRectangle);
                NativeWin32.SetWindowPos(_phoneHwnd, IntPtr.Zero, r.X, r.Y, r.Width, r.Height, 0x4014);
            }
            if (_view.ClientSize.Height > 0) {
                _zoomLabel.Text = string.Format("{0:P0}", _view.ClientSize.Height / (double)_nativeH);
            }
        }

        private void SnapAspectOnResizeEnd() {
            if (WindowState != FormWindowState.Normal || _view.ClientSize.Height <= 0) return;
            int targetW = (int)Math.Round(_view.ClientSize.Height * _nativeW / (double)_nativeH);
            if (Math.Abs(targetW - _view.ClientSize.Width) > 2) {
                int chrome = _menu.Height + _bar.Height;
                ClientSize = new Size(targetW, _view.ClientSize.Height + chrome);
            }
        }

        private void TryAdoptQemuWindow() {
            if (_phoneHwnd != IntPtr.Zero) {
                if (!NativeWin32.IsWindow(_phoneHwnd)) _phoneHwnd = IntPtr.Zero;
                return;
            }
            Process q = GetQemuProcess();
            if (q == null) return;
            using (q) {
                if (q.MainWindowHandle == IntPtr.Zero) return;
                _qemuPid = q.Id;
                IntPtr h = q.MainWindowHandle;
                NativeWin32.RECT rc;
                if (NativeWin32.GetClientRect(h, out rc) && rc.R > 100 && rc.B > 100) {
                    _nativeW = rc.R;
                    _nativeH = rc.B;
                }
                NativeWin32.ShowWindowAsync(h, 0);
                long style = NativeWin32.GetWindowLongPtr(h, -16).ToInt64();
                NativeWin32.SetWindowLongPtr(h, -16, new IntPtr((style & ~0x00CF0000L) | 0x80000000L));
                long ex = NativeWin32.GetWindowLongPtr(h, -20).ToInt64();
                NativeWin32.SetWindowLongPtr(h, -20, new IntPtr(ex & ~0x00040000L));
                NativeWin32.SetWindowLongPtr(h, -8, Handle);
                _phoneHwnd = h;
                Rectangle r = _view.RectangleToScreen(_view.ClientRectangle);
                NativeWin32.SetWindowPos(h, IntPtr.Zero, r.X, r.Y, r.Width, r.Height, 0x4074);
                PlaceAdoptedWindow();
            }
        }

        private Process GetQemuProcess() {
            try {
                if (_qemuPid > 0) return Process.GetProcessById(_qemuPid);
            } catch {}
            Process[] all = Process.GetProcessesByName("qemu-system-aarch64");
            if (all.Length == 0) return null;
            for (int i = 1; i < all.Length; i++) all[i].Dispose();
            return all[0];
        }

        private void UpdateMemoryStatus() {
            var mem = new NativeWin32.MEMORYSTATUSEX();
            double hostFreeGb = NativeWin32.GlobalMemoryStatusEx(mem)
                ? mem.ullAvailPhys / (1024.0 * 1024.0 * 1024.0) : 0;
            double vmGb = 0;
            using (Process q = GetQemuProcess()) {
                if (q != null) vmGb = q.WorkingSet64 / (1024.0 * 1024.0 * 1024.0);
            }
            _ramLabel.Text = string.Format("VM: {0:F2} GB | Host Free: {1:F2} GB", vmGb, hostFreeGb);
        }

        private async Task OnStatusTickAsync() {
            using (Process q = GetQemuProcess()) {
                if (q == null) {
                    _forceCloseNow = true;
                    Close();
                    return;
                }
            }
            UpdateMemoryStatus();

            if (!_ready && !_checkingHealth) {
                _checkingHealth = true;
                bool up = await Task.Run(() => _client.TestReady(1500));
                _checkingHealth = false;
                if (up) {
                    _ready = true;
                    _readySinceUtc = DateTime.UtcNow;
                    _unlockLeft = 10;
                    _stateLabel.Text = "Ready";
                    var ignored = Task.Run(() => { try { _client.SyncClock(); } catch {} });
                }
            }

            if (_ready && _unlockLeft > 0) {
                _unlockLeft--;
                bool unlocked = await Task.Run(() => {
                    try { return _client.TryUnlock(); } catch { return false; }
                });
                if (unlocked) _unlockLeft = 0;
            }

            _ticks++;
            if (_ticks % 200 == 0 && _ready) {
                var ignored = Task.Run(() => { try { _client.SyncClock(); } catch {} });
            }

            if (_autoTrim && _ready) {
                if (!_initialBootTrimDone && _readySinceUtc != DateTime.MinValue &&
                    (DateTime.UtcNow - _readySinceUtc).TotalSeconds >= 75) {
                    _initialBootTrimDone = true;
                    SystemProfiler.ReclaimUnusedMemory(_qemuPid);
                    UpdateMemoryStatus();
                } else if (_ticks % 15 == 0) {
                    var mem = new NativeWin32.MEMORYSTATUSEX();
                    bool lowHost = NativeWin32.GlobalMemoryStatusEx(mem) &&
                        (mem.ullAvailPhys / (1024.0 * 1024.0 * 1024.0)) < 3.0;
                    double vmGb = 0;
                    using (Process q = GetQemuProcess()) {
                        if (q != null) vmGb = q.WorkingSet64 / (1024.0 * 1024.0 * 1024.0);
                    }
                    if (lowHost || vmGb > _guestMemGb + 0.35) {
                        SystemProfiler.ReclaimUnusedMemory(_qemuPid);
                        UpdateMemoryStatus();
                    }
                }
            }
        }

        private async void OnShellClosing(object sender, FormClosingEventArgs e) {
            if (_forceCloseNow) return;
            using (Process q = GetQemuProcess()) {
                if (q == null) return;
                e.Cancel = true;
                if (_closing) return;

                if (_ready) {
                    if (MessageBox.Show(this, "Shut iOS down and close?", "vphone-windows",
                        MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) {
                        return;
                    }
                    _closing = true;
                    _stateLabel.Text = "iOS is shutting down...";
                    bool sent = await Task.Run(() => _client.Shutdown());
                    if (!sent) {
                        _stateLabel.Text = "Clean shutdown did not answer; stopping QEMU.";
                        try { q.Kill(); } catch {}
                        _forceCloseNow = true;
                        Close();
                        return;
                    }
                    await Task.Run(() => {
                        for (int i = 0; i < 45; i++) {
                            Process[] rem = Process.GetProcessesByName("qemu-system-aarch64");
                            bool alive = rem.Length > 0;
                            foreach (Process p in rem) p.Dispose();
                            if (!alive) break;
                            System.Threading.Thread.Sleep(1000);
                        }
                    });
                    _forceCloseNow = true;
                    Close();
                } else {
                    if (MessageBox.Show(this, "iOS has not finished starting. Stop it now?", "vphone-windows",
                        MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) {
                        return;
                    }
                    _forceCloseNow = true;
                    try { q.Kill(); } catch {}
                    Close();
                }
            }
        }

        protected override void Dispose(bool disposing) {
            if (disposing) {
                if (_statusTimer != null) _statusTimer.Dispose();
                if (_adoptTimer != null) _adoptTimer.Dispose();
                if (_largeIcon != null) _largeIcon.Dispose();
                if (_smallIcon != null) _smallIcon.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
