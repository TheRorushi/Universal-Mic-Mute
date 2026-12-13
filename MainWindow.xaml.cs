
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using NAudio.CoreAudioApi;
using Application = System.Windows.Application;
using MessageBox = System.Windows.MessageBox;
using NotifyIcon = System.Windows.Forms.NotifyIcon;
using ContextMenuStrip = System.Windows.Forms.ContextMenuStrip;
using ToolStripMenuItem = System.Windows.Forms.ToolStripMenuItem;

namespace UniversalMicMute
{
    public partial class MainWindow : Window
    {
        private NotifyIcon? _trayIcon;
        private OverlayWindow? _overlay;
        private MMDeviceEnumerator? _enumerator;
        private MMDevice? _selectedDevice;
        private Settings _settings = new();
        private bool _isListeningForHotkey;
        private KeyboardHook? _hook;
        private bool _forceClose;

        public MainWindow()
        {
            InitializeComponent();
            Title = "Universal Mic Mute (UMM)";
            LoadSettings();
            InitializeAudio();
            PopulateDevices();
            InitializeTray();
            InitializeOverlay();
            StartHook();
            ApplyTheme();
            ThemeToggleButton.Content = _settings.DarkMode ? "Light Mode" : "Dark Mode";
            OpacitySlider.Value = _settings.OverlayOpacity;
            UpdateStartupButtonText();
            Hide(); // start hidden in tray
        }

        // Loads saved settings from the Windows Registry.
        private void LoadSettings()
        {
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                    @"SOFTWARE\UniversalMicMute", false);

                if (key == null)
                    return;

                _settings.DeviceId = key.GetValue("DeviceId") as string ?? "";

                _settings.HotkeyVk = Convert.ToInt32(key.GetValue("HotkeyVk") ?? 0);
                _settings.HotkeyCtrl = Convert.ToInt32(key.GetValue("HotkeyCtrl") ?? 0) != 0;
                _settings.HotkeyAlt = Convert.ToInt32(key.GetValue("HotkeyAlt") ?? 0) != 0;
                _settings.HotkeyShift = Convert.ToInt32(key.GetValue("HotkeyShift") ?? 0) != 0;
                _settings.HotkeyWin = Convert.ToInt32(key.GetValue("HotkeyWin") ?? 0) != 0;

                _settings.OverlayX = ReadDouble(key, "OverlayX", 100);
                _settings.OverlayY = ReadDouble(key, "OverlayY", 100);
                _settings.OverlayWidth = ReadDouble(key, "OverlayWidth", 80);
                _settings.OverlayHeight = ReadDouble(key, "OverlayHeight", 80);
                _settings.OverlayOpacity = ReadDouble(key, "OverlayOpacity", 0.9);

                // Preserve the default theme if no saved value exists.
                object? darkMode = key.GetValue("DarkMode");

                if (darkMode != null)
                    _settings.DarkMode = Convert.ToInt32(darkMode) != 0;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"UMM settings load error: {ex}");
            }
        }

        // Reads floating-point values stored as registry strings.
        private static double ReadDouble(
            Microsoft.Win32.RegistryKey key,
            string name,
            double defaultValue)
        {
            object? value = key.GetValue(name);

            if (value == null)
                return defaultValue;

            string? text = Convert.ToString(value, CultureInfo.InvariantCulture);

            if (double.TryParse(
                text,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out double result))
            {
                return result;
            }

            return defaultValue;
        }

        // Saves all settings to the Windows Registry.
        private void SaveSettings()
        {
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(
                    @"SOFTWARE\UniversalMicMute");

                if (key == null)
                    return;

                key.SetValue("DeviceId", _settings.DeviceId ?? "");

                key.SetValue("HotkeyVk", _settings.HotkeyVk);
                key.SetValue("HotkeyCtrl", _settings.HotkeyCtrl ? 1 : 0);
                key.SetValue("HotkeyAlt", _settings.HotkeyAlt ? 1 : 0);
                key.SetValue("HotkeyShift", _settings.HotkeyShift ? 1 : 0);
                key.SetValue("HotkeyWin", _settings.HotkeyWin ? 1 : 0);

                // Registry does not directly support C# double values.
                // Store floating-point settings as invariant strings instead.
                key.SetValue(
                    "OverlayX",
                    _settings.OverlayX.ToString("R", CultureInfo.InvariantCulture),
                    Microsoft.Win32.RegistryValueKind.String);

                key.SetValue(
                    "OverlayY",
                    _settings.OverlayY.ToString("R", CultureInfo.InvariantCulture),
                    Microsoft.Win32.RegistryValueKind.String);

                key.SetValue(
                    "OverlayWidth",
                    _settings.OverlayWidth.ToString("R", CultureInfo.InvariantCulture),
                    Microsoft.Win32.RegistryValueKind.String);

                key.SetValue(
                    "OverlayHeight",
                    _settings.OverlayHeight.ToString("R", CultureInfo.InvariantCulture),
                    Microsoft.Win32.RegistryValueKind.String);

                key.SetValue(
                    "OverlayOpacity",
                    _settings.OverlayOpacity.ToString("R", CultureInfo.InvariantCulture),
                    Microsoft.Win32.RegistryValueKind.String);

                key.SetValue("DarkMode", _settings.DarkMode ? 1 : 0);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"UMM settings save error: {ex}");

                MessageBox.Show(
                    $"Could not save settings:\n\n{ex.Message}",
                    "Settings Save Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void InitializeAudio()
        {
            _enumerator = new MMDeviceEnumerator();
        }

        private void PopulateDevices()
        {
            DeviceCombo.Items.Clear();
            if (_enumerator == null) return;

            try
            {
                var devices = _enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active);
                foreach (var device in devices)
                {
                    DeviceCombo.Items.Add(new DeviceItem(device.ID, device.FriendlyName));
                }

                if (!string.IsNullOrEmpty(_settings.DeviceId))
                {
                    for (int i = 0; i < DeviceCombo.Items.Count; i++)
                    {
                        if (DeviceCombo.Items[i] is DeviceItem item && item.Id == _settings.DeviceId)
                        {
                            DeviceCombo.SelectedIndex = i;
                            break;
                        }
                    }
                }
                else if (DeviceCombo.Items.Count > 0)
                {
                    DeviceCombo.SelectedIndex = 0;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to enumerate microphones: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }

            if (DeviceCombo.SelectedItem != null)
                ApplyCurrentSelection();

            UpdateHotkeyDisplay();
        }

        private void UpdateHotkeyDisplay()
        {
            HotkeyDisplay.Text = _settings.GetHotkeyString();
        }

        private void InitializeTray()
        {
            _trayIcon = new NotifyIcon
            {
                Text = "Universal Mic Mute (UMM)",
                Visible = true
            };
            UpdateTrayIcon(false); // default to unmuted

            var menu = new ContextMenuStrip();
            menu.Items.Add(new ToolStripMenuItem("Open", null, (_, _) => ShowFromTray()));
            menu.Items.Add(new ToolStripMenuItem("Exit", null, (_, _) => ExitApp()));
            _trayIcon.ContextMenuStrip = menu;
            _trayIcon.DoubleClick += (_, _) => ShowFromTray();
        }

        private void UpdateTrayIcon(bool muted)
        {
            if (_trayIcon == null) return;
            try
            {
                string resourceName = muted ? "UniversalMicMute.OFF.png" : "UniversalMicMute.ON.png";
                using var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName);
                if (stream != null)
                {
                    using var bmp = new System.Drawing.Bitmap(stream);
                    var hIcon = bmp.GetHicon();
                    _trayIcon.Icon = System.Drawing.Icon.FromHandle(hIcon);
                }
                else
                {
                    _trayIcon.Icon = System.Drawing.SystemIcons.Application;
                }
            }
            catch
            {
                _trayIcon.Icon = System.Drawing.SystemIcons.Application;
            }
        }

        private void ShowFromTray()
        {
            Show();
            WindowState = WindowState.Normal;
            Activate();
        }

        private void InitializeOverlay()
        {
            _overlay = new OverlayWindow();
            _overlay.Left = _settings.OverlayX;
            _overlay.Top = _settings.OverlayY;
            _overlay.Width = _settings.OverlayWidth;
            _overlay.Height = _settings.OverlayHeight;
            _overlay.SetOpacity(_settings.OverlayOpacity);
            UpdateOverlayVisibility();
            _overlay.Show();
        }

        private void UpdateStartupButtonText()
        {
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", false);
                bool enabled = key?.GetValue("UniversalMicMute") != null;
                StartupButton.Content = enabled ? "Remove from Startup" : "Launch at Startup";
            }
            catch { }
        }

        private void UpdateOverlayVisibility()
        {
            if (_overlay == null || _selectedDevice == null) return;
            try
            {
                bool muted = _selectedDevice.AudioEndpointVolume.Mute;
                _overlay.SetMuted(muted);
                UpdateTrayIcon(muted);
            }
            catch { }
        }

        private void StartHook()
        {
            _hook?.Dispose();
            _hook = new KeyboardHook();
            _hook.KeyDown += Hook_KeyDown;
        }

        private void Hook_KeyDown(object? sender, KeyEventArgsEx e)
        {
            if (_isListeningForHotkey)
            {
                // Ignore pure modifier keys
                if (IsModifierKey(e.KeyCode)) return;

                _settings.HotkeyVk = e.KeyCode;
                _settings.HotkeyCtrl = (GetAsyncKeyState(0x11) & 0x8000) != 0;
                _settings.HotkeyAlt = (GetAsyncKeyState(0x12) & 0x8000) != 0;
                _settings.HotkeyShift = (GetAsyncKeyState(0x10) & 0x8000) != 0;
                _settings.HotkeyWin = (GetAsyncKeyState(0x5B) & 0x8000) != 0 || (GetAsyncKeyState(0x5C) & 0x8000) != 0;

                _isListeningForHotkey = false;
                Dispatcher.Invoke(() =>
                {
                    ListeningLabel.Text = "";
                    SetHotkeyButton.Content = "Set Hotkey";
                    UpdateHotkeyDisplay();
                });
                return;
            }

            // Check if matches configured hotkey
            if (_settings.HotkeyVk != 0 && e.KeyCode == _settings.HotkeyVk)
            {
                bool ctrl = (GetAsyncKeyState(0x11) & 0x8000) != 0;
                bool alt = (GetAsyncKeyState(0x12) & 0x8000) != 0;
                bool shift = (GetAsyncKeyState(0x10) & 0x8000) != 0;
                bool win = (GetAsyncKeyState(0x5B) & 0x8000) != 0 || (GetAsyncKeyState(0x5C) & 0x8000) != 0;

                if (ctrl == _settings.HotkeyCtrl && alt == _settings.HotkeyAlt &&
                    shift == _settings.HotkeyShift && win == _settings.HotkeyWin)
                {
                    Dispatcher.Invoke(ToggleMute);
                }
            }
        }

        private static bool IsModifierKey(int vk)
        {
            return vk is 0x10 or 0x11 or 0x12 or 0x5B or 0x5C or 0xA0 or 0xA1 or 0xA2 or 0xA3 or 0xA4 or 0xA5;
        }

        private void ToggleMute()
        {
            if (_selectedDevice == null)
            {
                ApplyCurrentSelection();
            }
            if (_selectedDevice == null) return;

            try
            {
                var vol = _selectedDevice.AudioEndpointVolume;
                vol.Mute = !vol.Mute;
                UpdateOverlayVisibility();
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        }

        private void ApplyCurrentSelection()
        {
            if (DeviceCombo.SelectedItem is DeviceItem item && _enumerator != null)
            {
                try
                {
                    _selectedDevice = _enumerator.GetDevice(item.Id);
                    _settings.DeviceId = item.Id;
                    UpdateOverlayVisibility();
                }
                catch { }
            }
        }

        private void SetHotkeyButton_Click(object sender, RoutedEventArgs e)
        {
            _isListeningForHotkey = true;
            ListeningLabel.Text = "Listening... press any key or combo now";
            SetHotkeyButton.Content = "Listening...";
        }

        private void ApplyButton_Click(object sender, RoutedEventArgs e)
        {
            ApplyCurrentSelection();

            if (_overlay != null)
            {
                _settings.OverlayX = _overlay.Left;
                _settings.OverlayY = _overlay.Top;
                _settings.OverlayWidth = _overlay.Width;
                _settings.OverlayHeight = _overlay.Height;
                _settings.OverlayOpacity = OpacitySlider.Value;
                _overlay.DisableEditMode();
            }

            SaveSettings();

            MessageBox.Show(
                "Settings applied and saved.",
                "Applied",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        private void EditLocationButton_Click(object sender, RoutedEventArgs e)
        {
            if (_overlay == null) return;
            _overlay.EnableEditMode();
            MessageBox.Show("Drag the icon to move it.\nDrag the bottom-right corner to scale it (keeps shape).\nClick Apply when finished, or click Edit Location again to continue.", "Edit Location", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void StartupButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string exePath = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName ?? "";
                if (string.IsNullOrEmpty(exePath)) return;

                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true);
                if (key == null) return;

                bool currentlyEnabled = key.GetValue("UniversalMicMute") != null;
                if (currentlyEnabled)
                {
                    key.DeleteValue("UniversalMicMute", false);
                    StartupButton.Content = "Launch at Startup";
                    MessageBox.Show("Removed from startup.", "Startup", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else
                {
                    key.SetValue("UniversalMicMute", $"\"{exePath}\"");
                    StartupButton.Content = "Remove from Startup";
                    MessageBox.Show("Added to startup.", "Startup", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Could not change startup setting: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ThemeToggleButton_Click(object sender, RoutedEventArgs e)
        {
            _settings.DarkMode = !_settings.DarkMode;
            ApplyTheme();
            ThemeToggleButton.Content = _settings.DarkMode ? "Light Mode" : "Dark Mode";
        }

        private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (OpacityValueText != null)
                OpacityValueText.Text = $"{(int)(OpacitySlider.Value * 100)}%";
            _overlay?.SetOpacity(OpacitySlider.Value);
        }

        private void ApplyTheme()
        {
            if (_settings.DarkMode)
            {
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x1E, 0x1E, 0x1E));
                Foreground = System.Windows.Media.Brushes.White;
                SetDarkTitleBar(true);
                ApplyControlTheme(true);
            }
            else
            {
                Background = System.Windows.Media.Brushes.White;
                Foreground = System.Windows.Media.Brushes.Black;
                SetDarkTitleBar(false);
                ApplyControlTheme(false);
            }
        }

        private void SetDarkTitleBar(bool dark)
        {
            try
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd == IntPtr.Zero)
                {
                    // Try again after the window is fully created
                    SourceInitialized += (_, _) => ApplyDarkTitleBar(dark);
                    return;
                }
                ApplyDarkTitleBar(dark);
            }
            catch { }
        }

        private void ApplyDarkTitleBar(bool dark)
        {
            try
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd == IntPtr.Zero) return;
                int value = dark ? 1 : 0;
                DwmSetWindowAttribute(hwnd, 20, ref value, sizeof(int)); // DWMWA_USE_IMMERSIVE_DARK_MODE
            }
            catch { }
        }

        private void ApplyControlTheme(bool dark)
        {
            var bg = dark ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x2D, 0x2D, 0x30)) : System.Windows.Media.Brushes.White;
            var fg = dark ? System.Windows.Media.Brushes.White : System.Windows.Media.Brushes.Black;
            var border = dark ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x3F, 0x3F, 0x46)) : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xAD, 0xAD, 0xAD));

            void StyleButton(System.Windows.Controls.Button btn)
            {
                btn.Background = bg;
                btn.Foreground = fg;
                btn.BorderBrush = border;
            }

            StyleButton(ApplyButton);
            StyleButton(EditLocationButton);
            StyleButton(StartupButton);
            StyleButton(SetHotkeyButton);
            StyleButton(ThemeToggleButton);
            StyleButton(UninstallButton);

            DeviceCombo.Background = bg;
            DeviceCombo.Foreground = fg;
            DeviceCombo.BorderBrush = border;

            // Force the selected text area colors
            DeviceCombo.Resources[System.Windows.SystemColors.WindowBrushKey] = bg;
            DeviceCombo.Resources[System.Windows.SystemColors.WindowTextBrushKey] = fg;

            HotkeyDisplay.Foreground = fg;
            ListeningLabel.Foreground = dark ? System.Windows.Media.Brushes.Orange : System.Windows.Media.Brushes.OrangeRed;
        }

        private void UninstallButton_Click(object sender, RoutedEventArgs e)
        {
            var result = MessageBox.Show(
                "This will remove all saved settings from the registry and close the app.\n\nDo you also want to delete the program files?",
                "Uninstall Mic Mute Toggle",
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Question);

            if (result == MessageBoxResult.Cancel) return;

            // Always remove registry settings
            try
            {
                Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"SOFTWARE\UniversalMicMute", false);
            }
            catch { }

            // Remove from startup if present
            try
            {
                using var runKey = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true);
                runKey?.DeleteValue("UniversalMicMute", false);
            }
            catch { }

            if (result == MessageBoxResult.Yes)
            {
                // Attempt to delete the exe (portable uninstall)
                try
                {
                    string? exe = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName;
                    if (!string.IsNullOrEmpty(exe))
                    {
                        // Schedule deletion after exit
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                        {
                            FileName = "cmd.exe",
                            Arguments = $"/c timeout /t 2 >nul & del /f /q \"{exe}\"",
                            CreateNoWindow = true,
                            UseShellExecute = false
                        });
                    }
                }
                catch { }
            }

            ExitApp();
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private void Window_Closing(object? sender, CancelEventArgs e)
        {
            if (!_forceClose)
            {
                e.Cancel = true;
                Hide();
            }
            else
            {
                Cleanup();
            }
        }

        private void ExitApp()
        {
            // Capture the current settings before shutting down.
            ApplyCurrentSelection();

            if (_overlay != null)
            {
                _settings.OverlayX = _overlay.Left;
                _settings.OverlayY = _overlay.Top;
                _settings.OverlayWidth = _overlay.Width;
                _settings.OverlayHeight = _overlay.Height;
                _settings.OverlayOpacity = OpacitySlider.Value;
            }

            SaveSettings();

            _forceClose = true;
            Cleanup();
            Application.Current.Shutdown();
        }

        private void Cleanup()
        {
            _hook?.Dispose();
            _trayIcon?.Dispose();
            _overlay?.Close();
            _selectedDevice?.Dispose();
            _enumerator?.Dispose();
        }

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        private class DeviceItem
        {
            public string Id { get; }
            public string Name { get; }

            public DeviceItem(string id, string name)
            {
                Id = id;
                Name = name;
            }

            public override string ToString() => Name;
        }
    }

    public class Settings
    {
        public string DeviceId { get; set; } = "";
        public int HotkeyVk { get; set; }
        public bool HotkeyCtrl { get; set; }
        public bool HotkeyAlt { get; set; }
        public bool HotkeyShift { get; set; }
        public bool HotkeyWin { get; set; }
        public double OverlayX { get; set; } = 100;
        public double OverlayY { get; set; } = 100;
        public double OverlayWidth { get; set; } = 80;
        public double OverlayHeight { get; set; } = 80;
        public double OverlayOpacity { get; set; } = 0.9;
        public bool DarkMode { get; set; } = true;

        public string GetHotkeyString()
        {
            if (HotkeyVk == 0) return "None";

            var parts = new List<string>();

            if (HotkeyCtrl) parts.Add("Ctrl");
            if (HotkeyAlt) parts.Add("Alt");
            if (HotkeyShift) parts.Add("Shift");
            if (HotkeyWin) parts.Add("Win");

            parts.Add(KeyToString(HotkeyVk));

            return string.Join(" + ", parts);
        }

        private static string KeyToString(int vk)
        {
            try
            {
                var key = KeyInterop.KeyFromVirtualKey(vk);
                return key.ToString();
            }
            catch
            {
                return $"VK_{vk:X2}";
            }
        }
    }
}
