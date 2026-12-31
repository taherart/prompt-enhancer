using System;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace PromptEnhancer
{
    internal sealed class SettingsWindow : Window
    {
        /// <summary>Raised after saving. Returns false when the chosen shortcut is taken by another program.</summary>
        public Func<bool> Saved;

        public SettingsWindow(Settings settings, DeepSeekClient client)
        {
            Title = "Prompt Enhancer settings";
            SizeToContent = SizeToContent.Height;
            Width = 460;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Topmost = true;

            FrameworkElement root = Ui.Load(this, @"Background='{DynamicResource Bg}' Padding='22,18,22,20'>
  <StackPanel TextElement.Foreground='{DynamicResource Text}'>
    <DockPanel Margin='0,0,0,6'>
      <Button x:Name='GetKey' DockPanel.Dock='Right' Style='{DynamicResource Quiet}' Foreground='{DynamicResource Accent}' Padding='4,0' Content='Get a key'/>
      <TextBlock Text='DeepSeek API key'/>
    </DockPanel>
    <PasswordBox x:Name='Key' Style='{DynamicResource Field}' CaretBrush='{DynamicResource Text}' AutomationProperties.Name='DeepSeek API key'/>
    <TextBlock Margin='0,6,0,0' TextWrapping='Wrap' Foreground='{DynamicResource Muted}' Text='Stored encrypted on this PC. Selected text is sent to DeepSeek only when you choose Enhance.'/>
    <TextBlock Margin='0,18,0,6' Text='Model'/>
    <Border Background='{DynamicResource Surface}' CornerRadius='7' Padding='3' HorizontalAlignment='Left'>
      <StackPanel Orientation='Horizontal'>
        <RadioButton x:Name='Flash' GroupName='Model' Content='Flash: fast, low cost'/>
        <RadioButton x:Name='Pro' GroupName='Model' Content='Pro: stronger, costs more'/>
      </StackPanel>
    </Border>
    <TextBlock Margin='0,18,0,6' Text='Keyboard shortcut'/>
    <Border Background='{DynamicResource Surface}' CornerRadius='7' Padding='3' HorizontalAlignment='Left'>
      <StackPanel x:Name='Keys' Orientation='Horizontal'/>
    </Border>
    <CheckBox x:Name='Chip' Margin='0,20,0,0' Content='Show the Enhance button when I right-click selected text'/>
    <CheckBox x:Name='Startup' Margin='0,10,0,0' Content='Start with Windows'/>
    <TextBlock x:Name='Status' Margin='0,16,0,0' TextWrapping='Wrap' Foreground='{DynamicResource Muted}'/>
    <DockPanel Margin='0,14,0,0' LastChildFill='False'>
      <Button x:Name='Test' Content='Test key'/>
      <Button x:Name='Save' DockPanel.Dock='Right' Style='{DynamicResource Primary}' Content='Save'/>
      <Button x:Name='Cancel' DockPanel.Dock='Right' Content='Cancel' Margin='0,0,8,0'/>
    </DockPanel>
  </StackPanel>
</Border>");
            var key = (PasswordBox)root.FindName("Key");
            var flash = (RadioButton)root.FindName("Flash");
            var pro = (RadioButton)root.FindName("Pro");
            var chip = (CheckBox)root.FindName("Chip");
            var startup = (CheckBox)root.FindName("Startup");
            var status = (TextBlock)root.FindName("Status");
            var test = (Button)root.FindName("Test");
            var keys = (StackPanel)root.FindName("Keys");

            key.Password = settings.GetApiKey();
            pro.IsChecked = settings.Model == "deepseek-v4-pro";
            flash.IsChecked = pro.IsChecked != true;
            chip.IsChecked = settings.RightClickButton;
            startup.IsChecked = Settings.StartsWithWindows;
            string hotkey = settings.Hotkey;
            foreach (string name in App.Hotkeys)
            {
                string value = name;
                var option = new RadioButton { Content = value, GroupName = "Hotkey", IsChecked = value == hotkey };
                option.Checked += delegate { hotkey = value; };
                keys.Children.Add(option);
            }

            Action<string, bool> say = delegate(string message, bool error)
            {
                status.Text = message;
                status.SetResourceReference(TextBlock.ForegroundProperty, error ? "Error" : "Muted");
            };

            ((Button)root.FindName("GetKey")).Click += delegate { Process.Start("https://platform.deepseek.com/api_keys"); };
            ((Button)root.FindName("Cancel")).Click += delegate { Close(); };
            test.Click += async delegate
            {
                test.IsEnabled = false;
                say("Checking the key…", false);
                try
                {
                    var trial = new Settings { BaseUrl = settings.BaseUrl, Model = pro.IsChecked == true ? "deepseek-v4-pro" : "deepseek-flash" };
                    await client.TestAsync(trial, key.Password.Trim(), CancellationToken.None);
                    say("The key works.", false);
                }
                catch (EnhanceException ex) { say(key.Password.Trim().Length == 0 ? "Paste your API key first." : ex.Message, true); }
                catch (Exception ex) { Log.Write("Test key: " + ex); say("The check failed. Details are in error.log.", true); }
                test.IsEnabled = true;
            };
            ((Button)root.FindName("Save")).Click += delegate
            {
                try
                {
                    settings.SetApiKey(key.Password);
                    settings.Model = pro.IsChecked == true ? "deepseek-v4-pro" : "deepseek-flash";
                    settings.RightClickButton = chip.IsChecked == true;
                    settings.Hotkey = hotkey;
                    settings.Save();
                    if (Settings.StartsWithWindows != (startup.IsChecked == true)) Settings.StartsWithWindows = startup.IsChecked == true;
                }
                catch (Exception ex) { say("Could not save: " + ex.Message, true); return; }
                if (Saved != null && !Saved()) { say("Saved, but another program already uses " + hotkey + ". Choose another shortcut.", true); return; }
                Close();
            };
            PreviewKeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape) Close(); };
            Loaded += delegate { Activate(); key.Focus(); };
        }
    }
}
