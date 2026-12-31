using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace PromptEnhancer
{
    internal enum PromptLanguage { Same, English, Arabic }
    internal enum PromptLength { Short, Medium, Long }

    /// <summary>User settings, kept in settings.json beside the program.</summary>
    internal sealed class Settings
    {
        public const string DefaultBaseUrl = "https://api.deepseek.com";
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunName = "PromptEnhancer";

        /// <summary>API key encrypted by Windows for this user account only.</summary>
        public string ProtectedKey { get; set; }
        public string Model { get; set; }
        public string BaseUrl { get; set; }
        public string Hotkey { get; set; }
        public bool RightClickButton { get; set; }
        public PromptLanguage Language { get; set; }
        public PromptLength Length { get; set; }

        public Settings()
        {
            Model = "deepseek-flash";
            BaseUrl = DefaultBaseUrl;
            Hotkey = "Ctrl+Alt+E";
            RightClickButton = true;
            Language = PromptLanguage.Same;
            Length = PromptLength.Medium;
        }

        public static string Folder { get { return Path.GetDirectoryName(ExePath); } }
        private static string ExePath { get { return Assembly.GetExecutingAssembly().Location; } }
        private static string FilePath { get { return Path.Combine(Folder, "settings.json"); } }

        public static Settings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    return new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(FilePath, Encoding.UTF8)) ?? new Settings();
            }
            catch (Exception ex) { Log.Write("Settings unreadable, using defaults: " + ex.Message); }
            return new Settings();
        }

        public void Save()
        {
            string temp = FilePath + ".tmp";
            File.WriteAllText(temp, new JavaScriptSerializer().Serialize(this), new UTF8Encoding(false));
            if (File.Exists(FilePath)) File.Replace(temp, FilePath, null);
            else File.Move(temp, FilePath);
        }

        public string GetApiKey()
        {
            if (string.IsNullOrEmpty(ProtectedKey)) return "";
            try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(ProtectedKey), null, DataProtectionScope.CurrentUser)); }
            catch (Exception) { return ""; } // copied from another PC or account
        }

        public void SetApiKey(string key)
        {
            key = (key ?? "").Trim();
            ProtectedKey = key.Length == 0 ? "" : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(key), null, DataProtectionScope.CurrentUser));
        }

        public static bool StartsWithWindows
        {
            get
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
                    return k != null && string.Equals(k.GetValue(RunName) as string, "\"" + ExePath + "\"", StringComparison.OrdinalIgnoreCase);
            }
            set
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) k.SetValue(RunName, "\"" + ExePath + "\"");
                    else k.DeleteValue(RunName, false);
                }
            }
        }
    }

    /// <summary>Error log beside the program. Never contains prompts or the API key.</summary>
    internal static class Log
    {
        private static readonly object Gate = new object();

        public static void Write(string message)
        {
            try
            {
                lock (Gate)
                {
                    string path = Path.Combine(Settings.Folder, "error.log");
                    if (File.Exists(path) && new FileInfo(path).Length > 200000) File.Delete(path);
                    File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + message + Environment.NewLine);
                }
            }
            catch (Exception) { }
        }
    }
}
