using System.Diagnostics;
using System.Drawing;
using DualSenseApp.Config;
using DualSenseApp.Hid;
using DualSenseApp.Mapping;
using DualSenseApp.Services;
using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Targets;

namespace DualSenseApp.Engine
{
    public sealed class ControllerEngine : IDisposable
    {
        private const int OutputRefreshMs = 2000;

        private readonly AppConfig _config;
        private readonly object _stateLock = new();
        private readonly object _vigemLock = new();
        private readonly InputMapper _mapper = new();

        private ViGEmClient? _vigem;
        private IXbox360Controller? _xbox; // owned by the polling thread
        private Thread? _worker;
        private volatile bool _running;
        private volatile bool _installing;
        private volatile bool _disconnectRequested;
        private volatile bool _connectRequested;
        private volatile bool _connectionPaused;
        private volatile byte _rumbleLeft, _rumbleRight;
        private byte _outSeq;
        private int _lightbarArgb;
        private int _lastOutputHash;
        private long _lastOutputTick;
        private PadState _hud = new();
        private string? _lastHidPath;

        public volatile bool XboxModeActive = true;
        public volatile bool VigemInstalled;
        public volatile bool IsConnected;
        public volatile bool VirtualPadConnected;
        public volatile string DeviceName = "No controller";
        public volatile string StatusText = "Starting…";
        public volatile string DetailText = "";
        public Color LightbarFallback = Color.FromArgb(255, 42, 133);

        public bool IsInstalling => _installing;
        public bool IsRunning => _running;
        public bool IsPausedByUser => _connectionPaused;

        public event Action? Changed;

        public ControllerEngine(AppConfig config)
        {
            _config = config;
            XboxModeActive = config.ActiveProfile.XboxMode;
            _lightbarArgb = config.ResolveLightbar(LightbarFallback).ToArgb();
        }

        public OutputMode Mode
        {
            get => XboxModeActive ? OutputMode.Xbox360 : OutputMode.PlayStation;
            set => XboxModeActive = value == OutputMode.Xbox360;
        }

        public PadState Snapshot()
        {
            lock (_stateLock)
                return _hud.Clone();
        }

        public void Start()
        {
            TryInitVigem();

            if (_running)
                return;
            _running = true;
            _worker = new Thread(PollingLoop)
            {
                IsBackground = true,
                Name = "SonyPadPoll",
                Priority = ThreadPriority.AboveNormal
            };
            _worker.Start();
        }

        /// <summary>Connects to the ViGEmBus driver. Safe to call again after installing it.</summary>
        public bool TryInitVigem()
        {
            lock (_vigemLock)
            {
                if (_vigem != null)
                    return true;
                try
                {
                    _vigem = new ViGEmClient();
                    VigemInstalled = true;
                }
                catch
                {
                    _vigem = null;
                    VigemInstalled = false;
                }
                Changed?.Invoke();
                return VigemInstalled;
            }
        }

        public void Stop()
        {
            _running = false;
            try { _worker?.Join(1500); } catch { }
            _worker = null;
            SyncVirtualPad(false);
            lock (_vigemLock)
            {
                try { _vigem?.Dispose(); } catch { }
                _vigem = null;
            }
        }

        public void ApplyHidHide(bool forceAdmin = false)
        {
            bool cloak = XboxModeActive && _config.AutoHidHide;
            HidHideService.ApplyAsync(cloak, _lastHidPath, forceAdmin);
        }

        public async Task InstallDriversAsync(bool vigem, bool hidHide)
        {
            if (_installing)
                return;

            _installing = true;
            StatusText = "Installing drivers…";
            DetailText = "Approve the Windows administrator prompt to continue";
            Changed?.Invoke();

            bool completed = false;
            bool rebootRequired = false;
            try
            {
                rebootRequired = await Task.Run(() => DriverInstallerService.Install(vigem, hidHide));
                completed = true;
            }
            catch (Exception ex)
            {
                StatusText = "Driver installation failed";
                DetailText = ex.GetBaseException().Message;
                throw;
            }
            finally
            {
                _installing = false;
                if (completed)
                {
                    if (vigem && !rebootRequired)
                        TryInitVigem();

                    if (rebootRequired)
                    {
                        StatusText = "Restart Windows to finish driver setup";
                        DetailText = "The driver installer asked for a reboot";
                    }
                    else if (vigem && !VigemInstalled)
                    {
                        StatusText = "ViGEmBus installed";
                        DetailText = "Restart Windows if the driver is not ready yet";
                    }
                    else
                    {
                        StatusText = "Driver setup completed";
                        DetailText = "Official Nefarius packages installed";
                    }
                }
                Changed?.Invoke();
            }
        }

        private void PollingLoop()
        {
            while (_running)
            {
                try
                {
                    PollOnce();
                }
                catch (Exception ex)
                {
                    // Never let a device error kill the polling thread (and the app).
                    Debug.WriteLine($"Polling error: {ex}");
                    ErrorLog.Write("Polling loop", ex);
                    SyncVirtualPad(false);
                    SetOffline("Controller error, retrying…", ex.GetBaseException().Message);
                    Thread.Sleep(1000);
                }
            }
            SyncVirtualPad(false);
        }

        private void PollOnce()
        {
            if (_connectRequested)
            {
                _connectRequested = false;
                _connectionPaused = false;
                _disconnectRequested = false;
            }

            if (_connectionPaused)
            {
                SyncVirtualPad(false);
                SetOffline("Disconnected", "Press Connect to resume", "Paused");
                Thread.Sleep(300);
                return;
            }

            using var pad = SonyPad.Find();
            if (pad == null)
            {
                // Xbox 360 mode also turns any other HID gamepad into a virtual Xbox pad.
                if (XboxModeActive && GenericHidPad.Find() is { } genericPad)
                {
                    using (genericPad)
                        PollGenericController(genericPad);
                    return;
                }

                SyncVirtualPad(false);
                if (!_installing)
                {
                    SetOffline(
                        "Waiting for a controller…",
                        XboxModeActive
                            ? "Connect a DualSense, DualShock 4 or any USB / Bluetooth gamepad"
                            : "Connect a DualSense or DualShock 4 via USB or Bluetooth");
                }
                Thread.Sleep(1000);
                return;
            }

            string ids = $"{pad.Device!.VendorID:X4}:{pad.Device.ProductID:X4}";
            bool isDs4 = pad.Device.ProductID is 0x05C4 or 0x09CC or 0x0BA0;
            string padName = isDs4 ? "DualShock 4" : "DualSense";

            if (!pad.TryOpen())
            {
                SyncVirtualPad(false);
                if (!_installing)
                    SetOffline($"{padName} is in use", $"Close DS4Windows, Steam Input or other controller tools · {ids}", padName);
                Thread.Sleep(1000);
                return;
            }

            _lastHidPath = pad.DevicePath;
            int maxIn = pad.Device.GetMaxInputReportLength();
            bool bluetooth = maxIn > 64;
            IsConnected = false;
            DeviceName = padName;
            StatusText = "Connecting…";
            DetailText = $"Waiting for input · {ids}";
            Changed?.Invoke();

            pad.RequestFullReports(isDs4);

            byte[] buffer = new byte[pad.InputBufferSize];
            _lastOutputHash = 0;

            while (_running && !_disconnectRequested && !_connectRequested && !_connectionPaused)
            {
                if (!pad.TryRead(buffer, out int n))
                    break;
                if (n <= 0)
                    continue;

                if (!DualSenseReports.TryParse(buffer, n, pad.Device.ProductID, out var state))
                    continue;

                state.VendorId = pad.Device.VendorID;
                state.Bluetooth = bluetooth || state.Bluetooth;
                bool firstReport = !IsConnected;
                if (firstReport)
                {
                    IsConnected = true;
                    DeviceName = padName;
                    StatusText = "Connected";
                    DetailText = $"{(state.Bluetooth ? "Bluetooth" : "USB")} · {ids}";
                    ApplyHidHide();
                    Changed?.Invoke();
                }
                lock (_stateLock)
                    _hud = state;

                var profile = _config.ActiveProfile;
                bool xboxMode = XboxModeActive;
                SyncVirtualPad(xboxMode);
                _mapper.Map(state, profile, _xbox, xboxMode && _xbox != null);
                WriteOutput(pad, state, profile, force: firstReport);
            }

            bool manuallyDisconnected = _disconnectRequested || _connectionPaused;
            _disconnectRequested = false;
            SyncVirtualPad(false);
            pad.Close();
            _mapper.ResetTransient();
            if (manuallyDisconnected)
                SetOffline("Disconnected", "Press Connect to resume", padName);
            else
                SetOffline("Waiting for a controller…", $"{padName} disconnected");
        }

        private void PollGenericController(GenericHidPad pad)
        {
            string ids = $"{pad.VendorId:X4}:{pad.ProductId:X4}";
            if (!pad.TryOpen())
            {
                SyncVirtualPad(false);
                SetOffline($"{pad.Name} is in use", $"Close other controller tools and retry · {ids}", pad.Name);
                Thread.Sleep(1000);
                return;
            }

            IsConnected = false;
            DeviceName = pad.Name;
            StatusText = "Connecting…";
            DetailText = $"HID gamepad · waiting for input · {ids}";
            Changed?.Invoke();

            var buffer = new byte[Math.Max(128, pad.InputBufferSize)];
            while (_running && XboxModeActive && !_disconnectRequested && !_connectRequested && !_connectionPaused)
            {
                if (!pad.TryRead(buffer, out int bytesRead))
                    break;
                if (bytesRead <= 0 || !pad.TryParse(buffer, bytesRead, out var state))
                    continue;

                if (!IsConnected)
                {
                    IsConnected = true;
                    StatusText = "Connected";
                    DetailText = $"HID gamepad · {(state.Bluetooth ? "Bluetooth" : "USB")} · {ids}";
                    Changed?.Invoke();
                }

                lock (_stateLock)
                    _hud = state;
                SyncVirtualPad(true);
                _mapper.Map(state, _config.ActiveProfile, _xbox, xboxMode: _xbox != null);
            }

            bool manuallyDisconnected = _disconnectRequested || _connectionPaused;
            _disconnectRequested = false;
            SyncVirtualPad(false);
            pad.Close();
            _mapper.ResetTransient();
            if (manuallyDisconnected)
                SetOffline("Disconnected", "Press Connect to resume", pad.Name);
            else
                SetOffline("Waiting for a gamepad…", $"{pad.Name} disconnected");
        }

        /// <summary>
        /// Plugs the virtual Xbox 360 pad in only while a physical controller is
        /// linked and an Xbox output mode is on, so games never see an idle
        /// "phantom" Xbox controller in PlayStation mode or with no pad connected.
        /// </summary>
        private void SyncVirtualPad(bool wanted)
        {
            if (wanted == (_xbox != null))
                return;

            if (wanted)
            {
                lock (_vigemLock)
                {
                    if (_vigem == null)
                        return;
                    try
                    {
                        var xbox = _vigem.CreateXbox360Controller();
                        xbox.AutoSubmitReport = false;
                        xbox.FeedbackReceived += (_, e) =>
                        {
                            _rumbleLeft = e.LargeMotor;
                            _rumbleRight = e.SmallMotor;
                        };
                        xbox.Connect();
                        _xbox = xbox;
                        VirtualPadConnected = true;
                    }
                    catch (Exception ex)
                    {
                        ErrorLog.Write("Virtual pad connect", ex);
                        _xbox = null;
                    }
                }
            }
            else
            {
                var xbox = _xbox;
                _xbox = null;
                VirtualPadConnected = false;
                _rumbleLeft = _rumbleRight = 0;
                try { xbox?.ResetReport(); xbox?.SubmitReport(); } catch { }
                try { xbox?.Disconnect(); } catch { }
                try { (xbox as IDisposable)?.Dispose(); } catch { }
            }
            Changed?.Invoke();
        }

        private void SetOffline(string status, string detail, string? deviceName = null)
        {
            bool changed = IsConnected || StatusText != status || DetailText != detail;
            IsConnected = false;
            StatusText = status;
            DetailText = detail;
            DeviceName = deviceName ?? "No controller";
            lock (_stateLock)
            {
                if (_hud.Valid)
                    changed = true;
                _hud = new PadState();
            }
            if (changed)
                Changed?.Invoke();
        }

        /// <summary>
        /// Sends LED / rumble / adaptive-trigger state only when something changed
        /// (plus a slow refresh), instead of on every input report. Constant output
        /// at input rate saturates Bluetooth and adds latency.
        /// </summary>
        private void WriteOutput(SonyPad pad, PadState state, PadProfile profile, bool force)
        {
            var color = Color.FromArgb(Volatile.Read(ref _lightbarArgb));
            byte left = ScaleRumble(_rumbleLeft, profile);
            byte right = ScaleRumble(_rumbleRight, profile);
            int hash = HashCode.Combine(left, right, color.ToArgb(), profile.TriggerPresetL, profile.TriggerPresetR, state.Bluetooth);
            long now = Environment.TickCount64;
            if (!force && hash == _lastOutputHash && now - _lastOutputTick < OutputRefreshMs)
                return;

            _lastOutputHash = hash;
            _lastOutputTick = now;
            try
            {
                if (state.Kind == SonyPadKind.DualShock4)
                {
                    pad.TryWrite(DualSenseReports.BuildDs4Output(
                        state.Bluetooth, left, right, color.R, color.G, color.B));
                }
                else
                {
                    _outSeq++;
                    pad.TryWrite(DualSenseReports.BuildDualSenseOutput(
                        state.Bluetooth,
                        left,
                        right,
                        color.R, color.G, color.B,
                        profile.TriggerPresetL,
                        profile.TriggerPresetR,
                        _outSeq));
                }
            }
            catch { }
        }

        private static byte ScaleRumble(byte value, PadProfile profile)
        {
            if (!profile.VibrationEnabled || value == 0)
                return 0;
            return (byte)Math.Clamp(value * profile.VibrationIntensity / 100, 0, 255);
        }

        public void SetLightbarColor(Color color)
        {
            Interlocked.Exchange(ref _lightbarArgb, color.ToArgb());
        }

        public void Disconnect()
        {
            _connectionPaused = true;
            _disconnectRequested = true;
        }

        public void Connect()
        {
            _connectionPaused = false;
            _connectRequested = true;
        }

        public void Dispose() => Stop();
    }
}
