using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Forms = System.Windows.Forms;

namespace DogSC {
    public class AppSettings {
        public int RecordFps, CountdownIndex = 1;
        public string SaveRoot = "";
        public int ExportCodec, ExportSize, ExportRate;
        public bool ExportHardware;
        public bool McpEnabled;
        public bool CameraBeauty;
        public string Language = "zh";
        public string WhisperExe = "", WhisperModel = "";
        public bool ExportCache = true;
        public Dictionary<string, string> Shortcuts = new Dictionary<string, string>();
        public static string Folder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DogSC-Windows"); } }
        public static string PathName { get { return Path.Combine(Folder, "settings.json"); } }
        public static AppSettings Load() {
            AppSettings s = null;
            try {
                if (File.Exists(PathName)) s = Project.Json().Deserialize<AppSettings>(File.ReadAllText(PathName));
            } catch (Exception) { }
            if (s == null) s = new AppSettings();
            if (s.Shortcuts == null) s.Shortcuts = new Dictionary<string, string>();
            s.RecordFps = Math.Max(0, Math.Min(1, s.RecordFps));
            s.CountdownIndex = Math.Max(0, Math.Min(2, s.CountdownIndex));
            s.ExportCodec = Math.Max(0, Math.Min(2, s.ExportCodec));
            s.ExportSize = Math.Max(0, Math.Min(3, s.ExportSize));
            s.ExportRate = Math.Max(0, Math.Min(2, s.ExportRate));
            if (s.SaveRoot == null) s.SaveRoot = "";
            if (s.Language != "en") s.Language = "zh";
            if (s.WhisperExe == null) s.WhisperExe = "";
            if (s.WhisperModel == null) s.WhisperModel = "";
            return s;
        }
        public void Save() {
            try {
                Directory.CreateDirectory(Folder);
                File.WriteAllText(PathName, Project.Json().Serialize(this));
            } catch (Exception) { }
        }
    }

    partial class Studio {
        AppSettings settingsData;
        bool settingsOpen;
        public static readonly Dictionary<string, string> DefaultShortcuts = new Dictionary<string, string> {
            {"split","S"}, {"trimStart","Q"}, {"trimEnd","W"}, {"remove","D"}, {"mark","M"}, {"resetZoom","F"},
            {"save","Ctrl+S"}, {"export","Ctrl+E"}, {"exportSegment","Alt+X"}, {"open","Ctrl+O"}, {"assist","Ctrl+K"}
        };
        static readonly Dictionary<string, string> ShortcutLabels = new Dictionary<string, string> {
            {"split","在播放头分割"}, {"trimStart","裁掉开头"}, {"trimEnd","裁掉结尾"}, {"remove","删除当前片段"},
            {"mark","添加 / 移除标记"}, {"resetZoom","时间轴缩放复位"}, {"save","保存工程"}, {"export","导出成片"},
            {"exportSegment","导出当前片段"}, {"open","打开工程或视频"}, {"assist","打开剪辑助手"}
        };
        void LoadSettings() {
            settingsData = AppSettings.Load();
            Loc.Language = settingsData.Language == "en" ? "en" : "zh";
            if (!string.IsNullOrEmpty(settingsData.SaveRoot)) root = settingsData.SaveRoot;
            Get<ComboBox>("Rate").SelectedIndex = settingsData.RecordFps;
            Get<ComboBox>("Countdown").SelectedIndex = settingsData.CountdownIndex;
            exCodec = settingsData.ExportCodec; exSize = settingsData.ExportSize; exRate = settingsData.ExportRate;
            exHardware = settingsData.ExportHardware;
            whisperExe = settingsData.WhisperExe ?? ""; whisperModel = settingsData.WhisperModel ?? "";
        }
        void RememberRecordDefaults() {
            if (settingsData == null) return;
            settingsData.RecordFps = Math.Max(0, Get<ComboBox>("Rate").SelectedIndex);
            settingsData.CountdownIndex = Math.Max(0, Get<ComboBox>("Countdown").SelectedIndex);
            settingsData.SaveRoot = root;
            settingsData.Save();
        }
        void RememberExportDefaults() {
            if (settingsData == null) return;
            settingsData.ExportCodec = exCodec; settingsData.ExportSize = exSize; settingsData.ExportRate = exRate;
            settingsData.ExportHardware = exHardware;
            settingsData.Save();
        }
        void OpenSettings() {
            if (settingsData == null || busy) return;
            if (cropMode) ApplyCrop();
            CloseExportDialog(); CloseShortcuts();
            Get<ComboBox>("SFps").SelectedIndex = settingsData.RecordFps;
            Get<ComboBox>("SCountdown").SelectedIndex = settingsData.CountdownIndex;
            Get<TextBox>("SSaveRoot").Text = root;
            Get<ComboBox>("SCodec").SelectedIndex = settingsData.ExportCodec;
            Get<ComboBox>("SSize").SelectedIndex = settingsData.ExportSize;
            Get<ComboBox>("SRate").SelectedIndex = settingsData.ExportRate;
            Get<CheckBox>("SHardware").IsChecked = settingsData.ExportHardware;
            Get<CheckBox>("SEnableMcp").IsChecked = settingsData.McpEnabled;
            Get<CheckBox>("SBeauty").IsChecked = settingsData.CameraBeauty;
            Get<ComboBox>("SLang").SelectedIndex = settingsData.Language == "en" ? 1 : 0;
            Get<TextBox>("SWhisperExe").Text = settingsData.WhisperExe ?? "";
            Get<TextBox>("SWhisperModel").Text = settingsData.WhisperModel ?? "";
            Get<CheckBox>("SCache").IsChecked = settingsData.ExportCache;
            settingsOpen = true;
            Visible("SettingsDialog", true);
        }
        void CloseSettings() {
            settingsOpen = false;
            Visible("SettingsDialog", false);
        }
        void ResetSettingsForm() {
            var defaults = new AppSettings();
            Get<ComboBox>("SFps").SelectedIndex = defaults.RecordFps;
            Get<ComboBox>("SCountdown").SelectedIndex = defaults.CountdownIndex;
            Get<TextBox>("SSaveRoot").Text = "";
            Get<ComboBox>("SCodec").SelectedIndex = defaults.ExportCodec;
            Get<ComboBox>("SSize").SelectedIndex = defaults.ExportSize;
            Get<ComboBox>("SRate").SelectedIndex = defaults.ExportRate;
            Get<CheckBox>("SHardware").IsChecked = false;
            Get<CheckBox>("SEnableMcp").IsChecked = false;
            Get<CheckBox>("SBeauty").IsChecked = false;
            Get<ComboBox>("SLang").SelectedIndex = 0;
            Get<TextBox>("SWhisperExe").Text = "";
            Get<TextBox>("SWhisperModel").Text = "";
            Get<CheckBox>("SCache").IsChecked = true;
            Status("已填入默认值，点击保存设置后生效。");
        }
        void BrowseSettingFile(string boxName, string filter) {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = filter };
            string current = Get<TextBox>(boxName).Text;
            if (!string.IsNullOrEmpty(current) && Directory.Exists(Path.GetDirectoryName(current))) dialog.InitialDirectory = Path.GetDirectoryName(current);
            if (dialog.ShowDialog(win) == true) Get<TextBox>(boxName).Text = dialog.FileName;
        }
        void BrowseSettingsRoot() {
            using (var dialog = new Forms.FolderBrowserDialog { Description = "选择录屏工程默认保存位置", SelectedPath = Get<TextBox>("SSaveRoot").Text }) {
                if (dialog.ShowDialog() == Forms.DialogResult.OK) Get<TextBox>("SSaveRoot").Text = dialog.SelectedPath;
            }
        }
        void SaveSettingsForm() {
            if (settingsData == null) return;
            settingsData.RecordFps = Math.Max(0, Get<ComboBox>("SFps").SelectedIndex);
            settingsData.CountdownIndex = Math.Max(0, Get<ComboBox>("SCountdown").SelectedIndex);
            string chosen = Get<TextBox>("SSaveRoot").Text.Trim();
            if (chosen.Length > 0 && !Directory.Exists(chosen)) {
                try { Directory.CreateDirectory(chosen); } catch (Exception) { Status("保存位置无法创建，已保留原目录。"); chosen = root; }
            }
            if (chosen.Length > 0) root = chosen;
            settingsData.SaveRoot = root;
            settingsData.ExportCodec = Math.Max(0, Get<ComboBox>("SCodec").SelectedIndex);
            settingsData.ExportSize = Math.Max(0, Get<ComboBox>("SSize").SelectedIndex);
            settingsData.ExportRate = Math.Max(0, Get<ComboBox>("SRate").SelectedIndex);
            settingsData.ExportHardware = Get<CheckBox>("SHardware").IsChecked == true;
            settingsData.McpEnabled = Get<CheckBox>("SEnableMcp").IsChecked == true;
            settingsData.CameraBeauty = Get<CheckBox>("SBeauty").IsChecked == true;
            settingsData.Language = Get<ComboBox>("SLang").SelectedIndex == 1 ? "en" : "zh";
            settingsData.WhisperExe = Get<TextBox>("SWhisperExe").Text.Trim();
            settingsData.WhisperModel = Get<TextBox>("SWhisperModel").Text.Trim();
            whisperExe = settingsData.WhisperExe; whisperModel = settingsData.WhisperModel;
            settingsData.ExportCache = Get<CheckBox>("SCache").IsChecked == true;
            settingsData.Save();
            if (settingsData.McpEnabled) StartMcp(); else StopMcp();
            Get<ComboBox>("Rate").SelectedIndex = settingsData.RecordFps;
            Get<ComboBox>("Countdown").SelectedIndex = settingsData.CountdownIndex;
            Text("Directory", root);
            exCodec = settingsData.ExportCodec; exSize = settingsData.ExportSize; exRate = settingsData.ExportRate;
            exHardware = settingsData.ExportHardware;
            CloseSettings();
            ApplyLanguage();
            if (project != null) Update(); else QuickState();
            Status("设置已保存。");
        }
        void BindSettings() {
            Clicked("Settings", OpenSettings); Clicked("SetupSettings", OpenSettings);
            Clicked("SCancel", CloseSettings); Clicked("SSave", SaveSettingsForm); Clicked("SReset", ResetSettingsForm); Clicked("SBrowse", BrowseSettingsRoot);
            Clicked("SWhisperExeBrowse", () => BrowseSettingFile("SWhisperExe", "可执行文件|*.exe|所有文件|*.*"));
            Clicked("SWhisperModelBrowse", () => BrowseSettingFile("SWhisperModel", "Whisper 模型|*.bin;*.gguf|所有文件|*.*"));
            Get<Border>("SettingsDialog").MouseLeftButtonDown += (s,e) => { if (e.OriginalSource == s) CloseSettings(); };
            if (settingsData == null) settingsData = AppSettings.Load();
        }
        string ShortcutCombo(string action) {
            string value;
            if (settingsData != null && settingsData.Shortcuts != null && settingsData.Shortcuts.TryGetValue(action, out value) && !string.IsNullOrEmpty(value)) return value;
            string fallback;
            return DefaultShortcuts.TryGetValue(action, out fallback) ? fallback : "";
        }
        static string PrettyCombo(string combo) {
            if (string.IsNullOrEmpty(combo)) return "";
            return combo.Replace("Ctrl+", "Ctrl + ").Replace("Alt+", "Alt + ").Replace("Shift+", "Shift + ").Replace("+", " + ").Replace("  +  ", " + ");
        }
        static bool ParseCombo(string combo, out Key key, out ModifierKeys mods) {
            key = Key.None; mods = ModifierKeys.None;
            if (string.IsNullOrEmpty(combo)) return false;
            string[] parts = combo.Split('+');
            for (int i = 0; i < parts.Length - 1; i++) {
                string token = parts[i].Trim();
                if (token.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || token.Equals("Control", StringComparison.OrdinalIgnoreCase)) mods |= ModifierKeys.Control;
                else if (token.Equals("Alt", StringComparison.OrdinalIgnoreCase)) mods |= ModifierKeys.Alt;
                else if (token.Equals("Shift", StringComparison.OrdinalIgnoreCase)) mods |= ModifierKeys.Shift;
                else return false;
            }
            return Enum.TryParse<Key>(parts[parts.Length - 1].Trim(), true, out key);
        }
        static bool IsReservedKey(Key key, ModifierKeys mods) {
            if (mods != ModifierKeys.None) return false;
            return key == Key.Space || key == Key.Left || key == Key.Right || key == Key.Up || key == Key.Down
                || key == Key.Escape || key == Key.Return || key == Key.Enter || key == Key.Delete || key == Key.Back
                || key == Key.Tab || key == Key.F1;
        }
        static string CaptureCombo(KeyEventArgs e) {
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftAlt || key == Key.RightAlt
                || key == Key.LeftShift || key == Key.RightShift || key == Key.LWin || key == Key.RWin) return null;
            if (key == Key.None) return null;
            ModifierKeys mods = Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift);
            if (IsReservedKey(key, mods)) return null;
            var parts = new List<string>();
            if ((mods & ModifierKeys.Control) != 0) parts.Add("Ctrl");
            if ((mods & ModifierKeys.Alt) != 0) parts.Add("Alt");
            if ((mods & ModifierKeys.Shift) != 0) parts.Add("Shift");
            parts.Add(key.ToString());
            return string.Join("+", parts);
        }
        bool MatchesShortcut(KeyEventArgs e, string action) {
            Key want; ModifierKeys wantMods;
            if (!ParseCombo(ShortcutCombo(action), out want, out wantMods)) return false;
            Key actual = e.Key == Key.System ? e.SystemKey : e.Key;
            ModifierKeys mods = Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift);
            return actual == want && mods == wantMods;
        }
        void SetShortcutTip(string text) {
            var tip = win.FindName("ShortcutTip") as TextBlock;
            if (tip != null) tip.Text = text;
        }
        void AssignShortcut(string action, string combo, string oldCombo) {
            string pretty = PrettyCombo(combo);
            foreach (string other in new List<string>(settingsData.Shortcuts.Keys.Concat(DefaultShortcuts.Keys).Distinct())) {
                if (other == action) continue;
                if (string.Equals(ShortcutCombo(other), combo, StringComparison.OrdinalIgnoreCase) && ShortcutLabels.ContainsKey(other)) {
                    settingsData.Shortcuts[other] = string.IsNullOrEmpty(oldCombo) ? DefaultShortcuts[action] : oldCombo;
                    SetShortcutTip("已与「" + ShortcutLabels[other] + "」交换快捷键：" + ShortcutLabels[action] + " = " + pretty + "。");
                    settingsData.Save();
                    return;
                }
            }
            settingsData.Shortcuts[action] = combo;
            settingsData.Save();
            SetShortcutTip("已更新：" + (ShortcutLabels.ContainsKey(action) ? ShortcutLabels[action] : action) + " = " + pretty + "。");
        }
    }
}
