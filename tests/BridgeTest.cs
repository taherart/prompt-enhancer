using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace PromptEnhancer
{
    /// <summary>
    /// Checks reading, copying and pasting against a window of its own. Keys are sent only while that window is in front.
    /// The clipboard text is put back at the end.
    /// </summary>
    internal static class BridgeTest
    {
        /// <summary>Takes the focus but has no text that Windows can read and ignores Ctrl+C.</summary>
        private sealed class UnreadableBox : Forms.Control
        {
            public UnreadableBox() { SetStyle(Forms.ControlStyles.Selectable | Forms.ControlStyles.UserPaint, true); TabStop = true; }
        }

        private static readonly StringBuilder Report = new StringBuilder();
        private static int failures;
        private static string only;

        [STAThread]
        private static int Main(string[] args)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Startup += async delegate
            {
                only = args.Length > 1 ? args[1] : "";
                try { await RunAsync(); }
                catch (Exception ex) { failures++; Report.AppendLine("CRASH " + ex); }
                app.Shutdown();
            };
            app.Run();
            File.WriteAllText(args[0], Report.ToString(), new UTF8Encoding(false));
            return failures;
        }

        private static async Task RunAsync()
        {
            string original = await ReadClipboardAsync();
            Exception error = null;
            try { await CheckAllAsync(); }
            catch (Exception ex) { error = ex; } // the clipboard must be put back first
            if (!string.IsNullOrEmpty(original)) await TextBridge.SetTextAsync(original, true);
            if (error != null) throw error;
        }

        private static async Task<string> ReadClipboardAsync()
        {
            for (int i = 0; i < 20; i++)
            {
                try { return Clipboard.GetText(); }
                catch (System.Runtime.InteropServices.ExternalException) { }
                await Task.Delay(50);
            }
            return "<clipboard busy>";
        }

        private static async Task CheckAllAsync()
        {
            var bridge = new TextBridge();
            if ("direct route: ".StartsWith(only)) // reads through UI Automation; the Edge page below covers Ctrl+C
            {
                const string name = "direct route: ";
                var box = new Forms.TextBox();
                box.Multiline = true;
                box.Dock = Forms.DockStyle.Fill;
                box.Text = "first line\r\nاكتب خطة قهوة\r\nlast line";
                var form = new Forms.Form { Text = "Prompt Enhancer self-test", Width = 420, Height = 200, TopMost = true };
                form.StartPosition = Forms.FormStartPosition.CenterScreen;
                form.Controls.Add(box);
                form.Show();
                Native.ForceForeground(form.Handle);
                box.Focus();
                await Task.Delay(300);
                if (Native.GetForegroundWindow() != form.Handle) { Check(name + "window in front", false); form.Close(); return; }

                Check(name + "test text placed on clipboard", await TextBridge.SetTextAsync("KEEP ME", true));
                box.Select(12, 13);
                Check(name + "reads Arabic selection", await bridge.CaptureAsync(form.Handle, At(box), true) == "اكتب خطة قهوة");
                string left = await ReadClipboardAsync();
                Check(name + "clipboard kept after reading (" + left + ")", left == "KEEP ME");
                bool pasted = await bridge.ReplaceAsync(form.Handle, At(box), "اكتب خطة قهوة", "NEW نص", false);
                Check(name + "replaces selection (returned " + pasted + ", box: " + box.Text.Replace("\r\n", "|") + ")", pasted && box.Text == "first line\r\nNEW نص\r\nlast line");
                left = await ReadClipboardAsync();
                Check(name + "clipboard kept after replacing (" + left + ")", left == "KEEP ME");
                box.Select(0, 0);
                Check(name + "nothing selected gives null", await bridge.CaptureAsync(form.Handle, At(box), false) == null);
                form.Close();
            }
            if ("wrong focus: ".StartsWith(only)) await CheckWrongFocusAsync(bridge, false);
            if ("wrong focus, edited: ".StartsWith(only)) await CheckWrongFocusAsync(bridge, true);
            if ("copied by hand: ".StartsWith(only)) await CheckByHandAsync(bridge);
            if ("Chromium: ".StartsWith(only)) await CheckChromiumAsync(bridge);
        }

        private static Native.POINT At(Forms.Control c)
        {
            System.Drawing.Point p = c.PointToScreen(new System.Drawing.Point(c.Width / 2, c.Height / 2));
            return new Native.POINT { X = p.X, Y = p.Y };
        }

        /// <summary>A program that ignores simulated copying: the panel must wait for the user's own copy.</summary>
        private static async Task CheckByHandAsync(TextBridge bridge)
        {
            const string name = "copied by hand: ";
            var panel = new PanelWindow(new Settings(), new DeepSeekClient(), bridge, delegate { });
            var box = new UnreadableBox { Dock = Forms.DockStyle.Fill };
            var form = new Forms.Form { Text = "Prompt Enhancer self-test", Width = 420, Height = 200, TopMost = true };
            form.StartPosition = Forms.FormStartPosition.CenterScreen;
            form.Controls.Add(box);
            form.Show();
            Native.ForceForeground(form.Handle);
            box.Focus();
            await TextBridge.SetTextAsync("COPIED EARLIER", false);
            await Task.Delay(500);
            string read = await bridge.CaptureAsync(form.Handle, At(box), true);
            Check(name + "cannot be read automatically", read == null);
            Task open = panel.OpenAsync(read, form.Handle, At(box));
            var content = (FrameworkElement)panel.Content;
            var status = (System.Windows.Controls.TextBlock)content.FindName("Status");
            await Task.Delay(600);
            Check(name + "asks for Ctrl+C and ignores what was copied earlier", panel.Draft == null && status.Text.Contains("Ctrl+C"));
            Check(name + "offers Copy instead of Replace", ((UIElement)content.FindName("Replace")).Visibility == Visibility.Collapsed);
            await TextBridge.SetTextAsync("PASSWORD", true);
            await Task.Delay(600);
            Check(name + "ignores text marked private", panel.Draft == null);
            await TextBridge.SetTextAsync("نص منسوخ", false);
            await Task.Delay(600);
            Check(name + "uses what the user copies (" + panel.Draft + ")", panel.Draft == "نص منسوخ");
            Check(name + "still leaves the focus alone", Native.GetForegroundWindow() == form.Handle && box.Focused);
            await TextBridge.SetTextAsync("LATER", false);
            await Task.Delay(400);
            Check(name + "stops watching after that", panel.Draft == "نص منسوخ");

            await panel.OpenAsync(null, form.Handle, At(box));
            var elsewhere = new Forms.Form { Text = "Prompt Enhancer self-test, other window", TopMost = true };
            elsewhere.Show();
            Native.ForceForeground(elsewhere.Handle);
            await Task.Delay(300);
            await TextBridge.SetTextAsync("FROM ANOTHER WINDOW", false);
            await Task.Delay(500);
            Check(name + "ignores a copy made in another window", panel.Draft == null);
            elsewhere.Close();
            panel.Hide();
            form.Close();
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern void mouse_event(uint flags, int dx, int dy, uint data, IntPtr extra);

        /// <summary>Clicks the middle of a control with the real mouse, only if that spot belongs to the given window.</summary>
        private static async Task<bool> ClickAsync(Window window, FrameworkElement control)
        {
            Native.POINT back, at;
            Native.GetCursorPos(out back);
            Point p = control.PointToScreen(new Point(control.ActualWidth / 2, control.ActualHeight / 2));
            at.X = (int)p.X;
            at.Y = (int)p.Y;
            IntPtr hit = Native.WindowFromPoint(at);
            if (hit != Ui.Handle(window))
            {
                Report.AppendLine("note: click at " + at.X + "," + at.Y + " skipped, covered by class " + Native.ClassOf(hit) + ", panel visible: " + window.IsVisible);
                return false;
            }
            SetCursorPos(at.X, at.Y);
            await Task.Delay(80);
            mouse_event(2, 0, 0, 0, IntPtr.Zero);
            await Task.Delay(60);
            mouse_event(4, 0, 0, 0, IntPtr.Zero);
            await Task.Delay(300);
            Native.POINT now;
            Native.GetCursorPos(out now);
            if (now.X != at.X || now.Y != at.Y) Report.AppendLine("note: the mouse was moved by someone else during a click");
            SetCursorPos(back.X, back.Y);
            return true;
        }

        /// <summary>
        /// A window that gives the focus to the wrong child each time it is activated, as Electron apps with several
        /// web views do. With edited = true the panel is made active first, as when the user edits the result.
        /// </summary>
        private static async Task CheckWrongFocusAsync(TextBridge bridge, bool edited)
        {
            string name = edited ? "wrong focus, edited: " : "wrong focus: ";
            // The panel is the real one. Without a key it shows a message instead of calling DeepSeek.
            var panel = new PanelWindow(new Settings(), new DeepSeekClient(), bridge, delegate { });
            var other = new Forms.TextBox { Dock = Forms.DockStyle.Top };
            var box = new Forms.TextBox();
            box.Multiline = true;
            box.HideSelection = false;
            box.Dock = Forms.DockStyle.Fill;
            box.Text = "first line\r\nاكتب خطة قهوة\r\nlast line";
            var form = new Forms.Form { Text = "Prompt Enhancer self-test", Width = 420, Height = 200, TopMost = true };
            form.StartPosition = Forms.FormStartPosition.CenterScreen;
            form.Controls.Add(box);
            form.Controls.Add(other);
            form.Activated += delegate { form.BeginInvoke(new Action(delegate { other.Focus(); })); };
            form.Show();
            Native.ForceForeground(form.Handle);
            await Task.Delay(300);
            box.Focus();
            box.Select(12, 13);

            string read = await bridge.CaptureAsync(form.Handle, At(box), true);
            Check(name + "reads selection (" + read + ")", read == "اكتب خطة قهوة");
            Task open = panel.OpenAsync(read, form.Handle, At(box));
            await Task.Delay(400);
            Check(name + "panel is shown and leaves the focus alone", panel.IsVisible && Native.GetForegroundWindow() == form.Handle && box.Focused);
            var english = (System.Windows.Controls.RadioButton)((FrameworkElement)panel.Content).FindName("LangEnglish");
            Check(name + "a real click on English works and leaves the focus alone",
                await ClickAsync(panel, english) && english.IsChecked == true && !panel.IsActive && Native.GetForegroundWindow() == form.Handle && box.Focused);
            if (edited)
            {
                await ClickAsync(panel, (FrameworkElement)((FrameworkElement)panel.Content).FindName("Result"));
                Check(name + "panel can become active", panel.IsActive);
            }
            panel.Hide();
            bool pasted = await bridge.ReplaceAsync(form.Handle, At(box), read ?? "", "NEW نص", edited);
            Check(name + "replaces selection (returned " + pasted + ", box: " + box.Text.Replace("\r\n", "|") + ", other: " + other.Text + ")",
                pasted && box.Text == "first line\r\nNEW نص\r\nlast line" && other.Text == "");
            form.Close();
        }

        /// <summary>The same checks on a text box in an Edge window with an empty temporary profile.</summary>
        private static async Task CheckChromiumAsync(TextBridge bridge)
        {
            const string title = "Prompt Enhancer self-test page";
            string dir = Path.Combine(Path.GetTempPath(), "PromptEnhancerTest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string page = Path.Combine(dir, "page.html");
            File.WriteAllText(page, "<!doctype html><meta charset=utf-8><title>" + title + "</title><textarea id=t rows=6 cols=40></textarea><script>"
                + "t.value='first line\\nاكتب خطة قهوة\\nlast line';t.focus();t.setSelectionRange(11,24);"
                + "t.oninput=function(){document.title=t.value=='first line\\nNEW نص\\nlast line'?'PASTED OK':'PASTED WRONG'}</script>", new UTF8Encoding(true));
            Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\Edge\Application\msedge.exe"),
                "--user-data-dir=\"" + Path.Combine(dir, "profile") + "\" --no-first-run --no-default-browser-check --window-size=520,360 --app=\"" + new Uri(page).AbsoluteUri + "\"");

            Process edge = null;
            for (int i = 0; i < 60 && edge == null; i++)
            {
                await Task.Delay(250);
                edge = Array.Find(Process.GetProcessesByName("msedge"), delegate(Process p) { return p.MainWindowTitle.StartsWith(title); });
            }
            Check("Chromium: page opened", edge != null);
            if (edge == null) return;
            IntPtr window = edge.MainWindowHandle;
            await Task.Delay(1000);
            Native.ForceForeground(window);
            await Task.Delay(300);
            Check("Chromium: test text placed on clipboard", await TextBridge.SetTextAsync("KEEP ME", true));
            string read = await bridge.CaptureAsync(window, new Native.POINT(), true);
            Check("Chromium: reads Arabic selection (" + read + ")", read == "اكتب خطة قهوة");
            Check("Chromium: replaces selection returned true", await bridge.ReplaceAsync(window, new Native.POINT(), "اكتب خطة قهوة", "NEW نص", false));
            edge.Refresh();
            Check("Chromium: page received the text (" + edge.MainWindowTitle + ")", edge.MainWindowTitle.StartsWith("PASTED OK"));
            string left = await ReadClipboardAsync();
            Check("Chromium: clipboard kept (" + left + ")", left == "KEEP ME");
            edge.CloseMainWindow();
            await Task.Delay(1500);
            try { Directory.Delete(dir, true); }
            catch (Exception) { Report.AppendLine("note: temporary folder still in use: " + dir); }
        }

        private static void Check(string name, bool ok)
        {
            if (!ok) failures++;
            Report.AppendLine((ok ? "PASS " : "FAIL ") + name);
        }
    }
}
