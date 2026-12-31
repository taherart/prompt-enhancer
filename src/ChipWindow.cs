using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace PromptEnhancer
{
    /// <summary>The small Enhance button shown beside the right-click menu. MouseWatcher detects clicks on it.</summary>
    internal sealed class ChipWindow : Window
    {
        private readonly MouseWatcher watcher;
        private readonly DispatcherTimer timeout = new DispatcherTimer();

        public ChipWindow(MouseWatcher watcher)
        {
            this.watcher = watcher;
            Title = "Enhance prompt";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = null;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            Left = Top = -32000;
            Ui.Load(this, @"Background='{DynamicResource Accent}' CornerRadius='7' Padding='10,6' Cursor='Hand'>
  <StackPanel Orientation='Horizontal'>
    <Path Data='" + Ui.Sparkle + @"' Fill='{DynamicResource OnAccent}' Width='14' Height='14' Stretch='Uniform' VerticalAlignment='Center'/>
    <TextBlock Text='Enhance' Margin='7,0,0,0' FontWeight='SemiBold' Foreground='{DynamicResource OnAccent}' VerticalAlignment='Center'/>
  </StackPanel>
</Border>");
            IntPtr h = Ui.Handle(this);
            Native.MakeNoActivate(h);
            HwndSource.FromHwnd(h).AddHook(delegate(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
            {
                if (msg != Native.WM_MOUSEACTIVATE) return IntPtr.Zero;
                handled = true;
                return new IntPtr(3); // MA_NOACTIVATE
            });
            timeout.Interval = TimeSpan.FromSeconds(10);
            timeout.Tick += delegate { Dismiss(); };
        }

        /// <summary>Shows the button up and to the left of the pointer, where a context menu does not open.</summary>
        public void ShowAt(Native.POINT pt)
        {
            Show();
            UpdateLayout();
            IntPtr h = Ui.Handle(this);
            Native.RECT area = Native.WorkArea(pt), r = new Native.RECT();
            for (int pass = 0; pass < 2; pass++)
            {
                Native.GetWindowRect(h, out r);
                int width = r.Right - r.Left, height = r.Bottom - r.Top;
                int x = pt.X - width - 6, y = pt.Y - height - 6;
                if (x < area.Left) x = Math.Min(pt.X + 6, area.Right - width);
                if (y < area.Top) { y = area.Top; x = Math.Max(area.Left, pt.X - width - 6); }
                Native.MoveTopmost(h, x, y);
            }
            Native.GetWindowRect(h, out r);
            watcher.SetChip(true, r);
            timeout.Stop();
            timeout.Start();
        }

        public void Dismiss()
        {
            timeout.Stop();
            watcher.SetChip(false, new Native.RECT());
            if (IsVisible) Hide();
        }
    }
}
