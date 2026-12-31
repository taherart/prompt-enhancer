using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace PromptEnhancer
{
    /// <summary>
    /// Shows the enhanced prompt with the language and length choices. It does not take the focus, so the selection
    /// in the other program stays ready to be replaced; clicking the text to edit it makes the panel active.
    /// </summary>
    internal sealed class PanelWindow : Window
    {
        private const int MaxDraft = 20000;
        private const int EscapeHotkey = 2;

        private readonly Settings settings;
        private readonly DeepSeekClient client;
        private readonly TextBridge bridge;
        private readonly Action openSettings;

        private readonly TextBox result;
        private readonly TextBlock status;
        private readonly Button replace, copy, retry, fix;

        private string draft;
        private IntPtr target;
        private Native.POINT origin;
        private CancellationTokenSource running;

        // Some programs cannot be read or typed into. Then the user copies and pastes, and the panel waits for the copy.
        private readonly DispatcherTimer copyWatch = new DispatcherTimer();
        private bool byHand;
        private uint clipboardSeen;
        private DateTime watchUntil;

        /// <summary>The text being enhanced; null while waiting for the user to copy it.</summary>
        public string Draft { get { return draft; } }

        public PanelWindow(Settings settings, DeepSeekClient client, TextBridge bridge, Action openSettings)
        {
            this.settings = settings;
            this.client = client;
            this.bridge = bridge;
            this.openSettings = openSettings;

            Title = "Prompt Enhancer";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = null;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            ResizeMode = ResizeMode.CanResizeWithGrip;
            Width = 560;
            Height = 430;
            MinWidth = 520;
            MinHeight = 320;
            Left = Top = -32000;

            FrameworkElement root = Ui.Load(this, @"Background='{DynamicResource Bg}' BorderBrush='{DynamicResource Line}' BorderThickness='1' CornerRadius='10' Padding='16,12,16,16'>
  <Grid>
    <Grid.RowDefinitions>
      <RowDefinition Height='Auto'/><RowDefinition Height='Auto'/><RowDefinition/><RowDefinition Height='Auto'/><RowDefinition Height='Auto'/>
    </Grid.RowDefinitions>
    <DockPanel x:Name='Header' Background='Transparent'>
      <Button x:Name='Close' DockPanel.Dock='Right' Style='{DynamicResource Quiet}' Content='Close' ToolTip='Close (Esc)'/>
      <Button x:Name='Gear' DockPanel.Dock='Right' Style='{DynamicResource Quiet}' Content='Settings'/>
      <Path Data='" + Ui.Sparkle + @"' Fill='{DynamicResource Accent}' Width='16' Height='16' Stretch='Uniform'/>
      <TextBlock Text='Prompt Enhancer' Margin='8,0,0,0' FontSize='14' FontWeight='SemiBold' Foreground='{DynamicResource Text}' VerticalAlignment='Center'/>
    </DockPanel>
    <DockPanel Grid.Row='1' Margin='0,12,0,12' LastChildFill='False'>
      <StackPanel>
        <TextBlock Text='Language' Foreground='{DynamicResource Muted}' Margin='0,0,0,5'/>
        <Border Background='{DynamicResource Surface}' CornerRadius='7' Padding='3'>
          <StackPanel Orientation='Horizontal'>
            <RadioButton x:Name='LangSame' GroupName='Lang' Content='Same as original'/>
            <RadioButton x:Name='LangEnglish' GroupName='Lang' Content='English'/>
            <RadioButton x:Name='LangArabic' GroupName='Lang' Content='العربية' ToolTip='Arabic'/>
          </StackPanel>
        </Border>
      </StackPanel>
      <StackPanel DockPanel.Dock='Right'>
        <TextBlock Text='Length' Foreground='{DynamicResource Muted}' Margin='0,0,0,5'/>
        <Border Background='{DynamicResource Surface}' CornerRadius='7' Padding='3'>
          <StackPanel Orientation='Horizontal'>
            <RadioButton x:Name='LenShort' GroupName='Len' Content='Short'/>
            <RadioButton x:Name='LenMedium' GroupName='Len' Content='Medium'/>
            <RadioButton x:Name='LenLong' GroupName='Len' Content='Long'/>
          </StackPanel>
        </Border>
      </StackPanel>
    </DockPanel>
    <TextBox x:Name='Result' Grid.Row='2' Style='{DynamicResource Field}' Padding='10,8' FontSize='14' TextWrapping='Wrap' AcceptsReturn='True'
             VerticalScrollBarVisibility='Auto' CaretBrush='{DynamicResource Text}' SelectionBrush='{DynamicResource Accent}' AutomationProperties.Name='Enhanced prompt'/>
    <TextBlock x:Name='Status' Grid.Row='3' Margin='0,10,0,0' TextWrapping='Wrap' Foreground='{DynamicResource Muted}'/>
    <DockPanel Grid.Row='4' Margin='0,12,0,0' LastChildFill='False'>
      <Button x:Name='Retry' Content='Try again' ToolTip='Write another version'/>
      <Button x:Name='Fix' Content='Open Settings' Margin='8,0,0,0' Visibility='Collapsed'/>
      <Button x:Name='Replace' DockPanel.Dock='Right' Style='{DynamicResource Primary}' Content='Replace selection' ToolTip='Put it in place of the selected text (Ctrl+Enter)'/>
      <Button x:Name='Copy' DockPanel.Dock='Right' Content='Copy' Margin='0,0,8,0'/>
    </DockPanel>
  </Grid>
</Border>");

            result = (TextBox)root.FindName("Result");
            status = (TextBlock)root.FindName("Status");
            replace = (Button)root.FindName("Replace");
            copy = (Button)root.FindName("Copy");
            retry = (Button)root.FindName("Retry");
            fix = (Button)root.FindName("Fix");

            copyWatch.Interval = TimeSpan.FromMilliseconds(150);
            copyWatch.Tick += async delegate { await CheckCopiedAsync(); };

            IntPtr handle = Ui.Handle(this);
            Native.MakeNoActivate(handle);
            HwndSource.FromHwnd(handle).AddHook(OnMessage);
            result.PreviewMouseDown += delegate { if (!IsActive) { Native.ForceForeground(handle); result.Focus(); } };
            Activated += delegate { SetFocusable(root, true); };
            Deactivated += delegate { SetFocusable(root, false); };
            SetFocusable(root, false);
            IsVisibleChanged += delegate
            {
                // Lets Esc close the panel while the other program still has the focus.
                if (IsVisible) Native.RegisterHotKey(handle, EscapeHotkey, Native.MOD_NOREPEAT, 0x1B);
                else { Native.UnregisterHotKey(handle, EscapeHotkey); copyWatch.Stop(); }
            };

            Choice(root, "LangSame", settings.Language == PromptLanguage.Same, delegate { settings.Language = PromptLanguage.Same; });
            Choice(root, "LangEnglish", settings.Language == PromptLanguage.English, delegate { settings.Language = PromptLanguage.English; });
            Choice(root, "LangArabic", settings.Language == PromptLanguage.Arabic, delegate { settings.Language = PromptLanguage.Arabic; });
            Choice(root, "LenShort", settings.Length == PromptLength.Short, delegate { settings.Length = PromptLength.Short; });
            Choice(root, "LenMedium", settings.Length == PromptLength.Medium, delegate { settings.Length = PromptLength.Medium; });
            Choice(root, "LenLong", settings.Length == PromptLength.Long, delegate { settings.Length = PromptLength.Long; });

            ((FrameworkElement)root.FindName("Header")).MouseLeftButtonDown += delegate { DragMove(); };
            ((Button)root.FindName("Close")).Click += delegate { Dismiss(); };
            ((Button)root.FindName("Gear")).Click += delegate { openSettings(); };
            fix.Click += delegate { openSettings(); };
            retry.Click += async delegate { await EnhanceAsync(); };
            copy.Click += async delegate { await CopyAsync(); };
            replace.Click += async delegate { await ReplaceAsync(); };
            PreviewKeyDown += async delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) { e.Handled = true; Dismiss(); }
                else if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control && replace.IsEnabled && !byHand) { e.Handled = true; await ReplaceAsync(); }
            };
            Closing += delegate(object s, System.ComponentModel.CancelEventArgs e) { e.Cancel = true; Dismiss(); };
        }

        private IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == Native.WM_HOTKEY && w.ToInt32() == EscapeHotkey) { handled = true; Dismiss(); }
            if (msg != Native.WM_MOUSEACTIVATE || IsActive) return IntPtr.Zero;
            handled = true;
            return new IntPtr(3); // MA_NOACTIVATE
        }

        /// <summary>A button that takes the focus when clicked would also activate the panel.</summary>
        private static void SetFocusable(DependencyObject parent, bool value)
        {
            foreach (object child in LogicalTreeHelper.GetChildren(parent))
            {
                var button = child as System.Windows.Controls.Primitives.ButtonBase;
                if (button != null) button.Focusable = value;
                else if (child is DependencyObject) SetFocusable((DependencyObject)child, value);
            }
        }

        private void Choice(FrameworkElement root, string name, bool selected, Action apply)
        {
            var button = (RadioButton)root.FindName(name);
            button.IsChecked = selected;
            button.Checked += async delegate
            {
                apply();
                try { settings.Save(); }
                catch (Exception ex) { Log.Write("Could not save settings: " + ex.Message); }
                await EnhanceAsync();
            };
        }

        /// <summary>Opens the panel for a piece of selected text; null means it could not be read, so the user has to copy it.</summary>
        public async Task OpenAsync(string text, IntPtr targetWindow, Native.POINT near)
        {
            draft = text;
            target = targetWindow;
            origin = near;
            byHand = text == null;
            replace.Visibility = byHand ? Visibility.Collapsed : Visibility.Visible;
            copy.Margin = new Thickness(0, 0, byHand ? 0 : 8, 0);
            if (byHand) copy.SetResourceReference(StyleProperty, "Primary");
            else copy.ClearValue(StyleProperty);
            clipboardSeen = Native.GetClipboardSequenceNumber();
            watchUntil = DateTime.UtcNow.AddMinutes(1);
            copyWatch.IsEnabled = byHand;
            Show();
            Ui.PlaceNear(this, near);
            await EnhanceAsync();
        }

        /// <summary>Tries again after the settings changed, if the panel is waiting on them.</summary>
        public async Task SettingsChangedAsync()
        {
            if (IsVisible && fix.Visibility == Visibility.Visible) await EnhanceAsync();
        }

        private async Task EnhanceAsync()
        {
            Cancel();
            result.Clear();
            SetReady(false);
            fix.Visibility = Visibility.Collapsed;
            if (draft == null)
            {
                retry.IsEnabled = false;
                Say(copyWatch.IsEnabled ? "This text could not be read automatically. With it selected, press Ctrl+C and it will be used here." : "Select some text, then choose Enhance again.", false);
                return;
            }
            if (draft.Length > MaxDraft)
            {
                retry.IsEnabled = false;
                Say("That is " + draft.Length.ToString("N0") + " characters. Select up to " + MaxDraft.ToString("N0") + ".", true);
                return;
            }

            var mine = running = new CancellationTokenSource();
            retry.IsEnabled = true;
            result.IsReadOnly = true;
            Say("Enhancing…", false);
            var all = new StringBuilder();
            try
            {
                await client.EnhanceAsync(settings, draft, delegate(string piece)
                {
                    if (mine != running) return;
                    if (all.Length == 0) piece = piece.TrimStart();
                    all.Append(piece);
                    if (all.Length < 60)
                    {
                        bool rtl = PromptText.IsArabic(all.ToString());
                        result.FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
                    }
                    result.AppendText(piece);
                }, mine.Token);
                if (mine != running) return;
                if (all.ToString().Trim().Length == 0) { Say("DeepSeek sent back an empty answer. Try again.", true); return; }
                int words = all.ToString().Split(new char[] { ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries).Length;
                Say("Ready, " + words + (words == 1 ? " word" : " words") + (byHand ? ". Choose Copy, then press Ctrl+V over the selected text." : ". You can edit it before using it."), false);
                result.IsReadOnly = false;
                SetReady(true);
            }
            catch (OperationCanceledException) { }
            catch (EnhanceException ex)
            {
                if (mine != running) return;
                Say(ex.Message, true);
                fix.Visibility = ex.OpenSettings ? Visibility.Visible : Visibility.Collapsed;
            }
            catch (Exception ex)
            {
                Log.Write("Enhance: " + ex);
                if (mine == running) Say("Something went wrong. Try again. Details are in error.log.", true);
            }
        }

        /// <summary>
        /// Uses what the user copies after the panel opened. Only a copy made in the original window counts, so
        /// something copied elsewhere is never sent.
        /// </summary>
        private async Task CheckCopiedAsync()
        {
            uint now = Native.GetClipboardSequenceNumber();
            if (now != clipboardSeen)
            {
                clipboardSeen = now;
                if (Native.GetForegroundWindow() != target || !TextBridge.CopiedBy(target)) return;
                string text = await TextBridge.ReadCopiedAsync();
                if (text == null || !copyWatch.IsEnabled) return;
                copyWatch.Stop();
                draft = text;
                await EnhanceAsync();
            }
            else if (DateTime.UtcNow > watchUntil)
            {
                copyWatch.Stop();
                if (draft == null) await EnhanceAsync(); // updates the message
            }
        }

        private async Task CopyAsync()
        {
            bool ok = await TextBridge.SetTextAsync(result.Text, false);
            Say(ok ? (byHand ? "Copied. Press Ctrl+V to put it in place of the selected text." : "Copied.") : "Another program is using the clipboard. Try again.", !ok);
        }

        private async Task ReplaceAsync()
        {
            string text = result.Text;
            bool wasActive = IsActive;
            SetReady(false);
            Hide();
            if (await bridge.ReplaceAsync(target, origin, draft, text, wasActive)) { Cancel(); return; }
            Show();
            SetReady(true);
            Say("Could not get back to the selected text. Use Copy instead.", true);
        }

        private void Dismiss()
        {
            Cancel();
            bool wasActive = IsActive;
            Hide();
            if (wasActive) Native.ForceForeground(target);
        }

        private void Cancel()
        {
            CancellationTokenSource old = running;
            running = null;
            if (old != null) old.Cancel();
        }

        private void SetReady(bool ready) { replace.IsEnabled = copy.IsEnabled = ready; }

        private void Say(string message, bool error)
        {
            status.Text = message;
            status.SetResourceReference(TextBlock.ForegroundProperty, error ? "Error" : "Muted");
        }
    }
}
