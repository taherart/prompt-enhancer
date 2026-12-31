using System;
using System.Drawing;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

[assembly: AssemblyTitle("Prompt Enhancer")]
[assembly: AssemblyProduct("Prompt Enhancer")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace PromptEnhancer
{
    internal sealed class App : Application
    {
        public const string NoHotkey = "None";
        public static readonly string[] Hotkeys = { "Ctrl+Alt+E", "Ctrl+Alt+P", "Ctrl+Shift+F9", NoHotkey };

        private readonly Settings settings = Settings.Load();
        private readonly DeepSeekClient client = new DeepSeekClient();
        private readonly MouseWatcher watcher = new MouseWatcher();
        private readonly EventWaitHandle showSignal;
        private TextBridge bridge;
        private ChipWindow chip;
        private PanelWindow panel;
        private SettingsWindow settingsWindow;
        private Forms.NotifyIcon tray;
        private HwndSource hotkeyWindow;
        private IntPtr chipTarget;
        private Native.POINT chipPoint;
        private Task<bool> selectionCheck;
        private bool busy;

        private App(EventWaitHandle showSignal) { this.showSignal = showSignal; }

        [STAThread]
        private static void Main()
        {
            bool first;
            using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\PromptEnhancer.Show", out first))
            {
                if (!first) { signal.Set(); return; } // already running: that copy opens its settings
                System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
                var app = new App(signal);
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                app.Run();
            }
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            DispatcherUnhandledException += delegate(object s, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs args)
            {
                Log.Write("Unhandled: " + args.Exception);
                args.Handled = true;
            };

            bridge = new TextBridge();
            chip = new ChipWindow(watcher);
            panel = new PanelWindow(settings, client, bridge, OpenSettings);
            CreateTray();

            hotkeyWindow = new HwndSource(new HwndSourceParameters("PromptEnhancerHotkey") { Width = 0, Height = 0, WindowStyle = 0 });
            hotkeyWindow.AddHook(delegate(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
            {
                if (msg == Native.WM_HOTKEY) { handled = true; OnHotkey(); }
                return IntPtr.Zero;
            });
            if (!ApplyHotkey())
                tray.ShowBalloonTip(6000, "Shortcut not available", "Another program uses " + settings.Hotkey + ". Choose another one in Settings.", Forms.ToolTipIcon.Warning);

            watcher.RightDown += delegate(Native.POINT pt)
            {
                IntPtr front = Native.GetForegroundWindow();
                // Browsers slow down when asked through UI Automation; the text pointer is enough there.
                selectionCheck = settings.RightClickButton && !TextBridge.IsBrowser(front) ? TextBridge.HasSelectionAsync(pt) : null;
            };
            watcher.RightUp += delegate(Native.POINT pt, bool likely, bool onText) { Dispatcher.BeginInvoke(new Action(delegate { OnRightClick(pt, likely, onText); })); };
            watcher.ChipClicked += delegate { Dispatcher.BeginInvoke(new Action(OnChip)); };
            watcher.DismissChip += delegate { Dispatcher.BeginInvoke(new Action(chip.Dismiss)); };
            watcher.Start();
            TextBridge.HasSelectionAsync(new Native.POINT()); // the first call loads UI Automation, which is slow

            ThreadPool.RegisterWaitForSingleObject(showSignal, delegate { Dispatcher.BeginInvoke(new Action(OpenSettings)); }, null, -1, false);
            if (settings.GetApiKey().Length == 0) OpenSettings();
        }

        private async void OnRightClick(Native.POINT pt, bool likely, bool onText)
        {
            if (!settings.RightClickButton || busy) return;
            IntPtr target = Native.GetForegroundWindow();
            bool show = likely;
            if (!show && TextBridge.IsBrowser(target)) show = onText; // covers Ctrl+A, then right-click
            Task<bool> check = selectionCheck;
            if (!show && check != null)
                show = await Task.WhenAny(check, Task.Delay(800)) == check && check.Result;
            if (!show || busy) return;
            chipTarget = target;
            chipPoint = pt;
            chip.ShowAt(pt);
        }

        private async void OnChip()
        {
            chip.Dismiss();
            await RunAsync(chipTarget, chipPoint, true);
        }

        private async void OnHotkey()
        {
            chip.Dismiss();
            Native.POINT pt;
            Native.GetCursorPos(out pt);
            IntPtr target = Native.GetForegroundWindow();
            if (target == IntPtr.Zero || Native.ProcessOf(target) == (uint)System.Diagnostics.Process.GetCurrentProcess().Id) return;
            await RunAsync(target, pt, false);
        }

        private async Task RunAsync(IntPtr target, Native.POINT pt, bool viaButton)
        {
            if (busy) return;
            busy = true;
            string text;
            try { text = await bridge.CaptureAsync(target, pt, viaButton); }
            finally { busy = false; }
            await panel.OpenAsync(text, target, pt);
        }

        private bool ApplyHotkey()
        {
            Native.UnregisterHotKey(hotkeyWindow.Handle, 1);
            if (settings.Hotkey == NoHotkey) return true;
            uint mods = Native.MOD_NOREPEAT, key = 0;
            foreach (string part in (settings.Hotkey ?? "").Split('+'))
            {
                if (part == "Ctrl") mods |= Native.MOD_CONTROL;
                else if (part == "Alt") mods |= Native.MOD_ALT;
                else if (part == "Shift") mods |= Native.MOD_SHIFT;
                else
                {
                    Forms.Keys parsed;
                    if (Enum.TryParse(part, true, out parsed)) key = (uint)parsed;
                }
            }
            return key != 0 && Native.RegisterHotKey(hotkeyWindow.Handle, 1, mods, key);
        }

        private void OpenSettings()
        {
            if (settingsWindow != null) { settingsWindow.Activate(); return; }
            settingsWindow = new SettingsWindow(settings, client);
            settingsWindow.Saved = delegate
            {
                UpdateTray();
                Task retry = panel.SettingsChangedAsync(); // reports its own errors in the panel
                return ApplyHotkey();
            };
            settingsWindow.Closed += delegate { settingsWindow = null; };
            settingsWindow.Show();
            Native.ForceForeground(Ui.Handle(settingsWindow));
        }

        private void CreateTray()
        {
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Settings", null, delegate { OpenSettings(); });
            menu.Items.Add("Exit", null, delegate { tray.Visible = false; Shutdown(); });
            tray = new Forms.NotifyIcon();
            tray.Icon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += delegate { OpenSettings(); };
            tray.Visible = true;
            UpdateTray();
        }

        private void UpdateTray()
        {
            tray.Text = settings.Hotkey == NoHotkey ? "Prompt Enhancer" : "Prompt Enhancer (" + settings.Hotkey + ")";
        }
    }
}
