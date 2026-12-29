using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace DogSC {
    partial class Studio {
        Media recent;
        double recentTime;
        static string AreaKind(CaptureArea area) {
            if (area == null) return "";
            if (area.Name.StartsWith("显示器")) return "display";
            if (area.Name.StartsWith("窗口")) return "window";
            return "area";
        }
        static string AreaLabel(CaptureArea area) {
            if (area == null) return "选择录制范围";
            string name = area.Name;
            int cut = name.IndexOf("    ", StringComparison.Ordinal);
            if (cut > 0) name = name.Substring(0, cut);
            return name.Replace("  ·  ", " · ");
        }
        void Compact() {
            var area = SystemParameters.WorkArea;
            win.WindowState = WindowState.Normal;
            quickWin.Width = Math.Min(996, area.Width); quickWin.Height = 112;
            quickWin.Left = area.Left + (area.Width - quickWin.Width) / 2;
            quickWin.Top = area.Top + (area.Height - quickWin.Height) * .68;
            Visible("Quick", true); Visible("Bar", false);
            win.Hide();
            quickWin.Topmost = false;
            if(!quickWin.IsVisible) quickWin.Show();
            quickWin.Activate();
            Visible("Resume", recent != null && File.Exists(recent.PathName));
            QuickState();
        }
        void QuickState() {
            var sources = Get<ComboBox>("Sources");
            var src = sources.SelectedItem as CaptureArea;
            string kind = AreaKind(src);
            int mode = Get<ComboBox>("CameraMode").SelectedIndex;
            bool mic = Checked("Mic"), loop = Checked("Loopback"), cam = mode > 0;
            Highlight(Get<Button>("QuickDisplay"), kind == "display");
            Highlight(Get<Button>("QuickWindow"), kind == "window");
            Highlight(Get<Button>("QuickRegion"), kind == "area");
            Text("QuickLabel", Loc.T(mode == 2 ? "仅相机" : AreaLabel(src)));
            Text("QuickDetail", "H.264 · " + Fps + " FPS · " + Loc.T(mic || loop ? "含声音" : "静音") + (Loc.English ? " · Saved to " : " · 保存到 ") + root);
            ToggleState("QuickMic", "QuickMicDot", mic);
            ToggleState("QuickCam", "QuickCamDot", cam);
            ToggleState("QuickSound", "QuickSoundDot", loop);
            Get<Button>("QuickMic").ToolTip = Loc.T("麦克风 · " + (mic ? "已开启" : "已关闭"));
            Get<Button>("QuickCam").ToolTip = Loc.T("摄像头 · " + (cam ? "已开启" : "已关闭"));
            Get<Button>("QuickSound").ToolTip = Loc.T("系统声音 · " + (loop ? "已开启" : "已关闭"));
            Visible("Resume", recent != null && File.Exists(recent.PathName));
        }
        void Highlight(Button button, bool active) {
            button.Background = active ? Ui.Brush("#EFE3CC") : Brushes.Transparent;
            button.Foreground = Ui.Brush(active ? "#6B4A16" : "#55565B");
        }
        void ToggleState(string buttonName, string dotName, bool on) {
            Get<Button>(buttonName).Foreground = Ui.Brush(on ? "#1D1D1F" : "#8A8B90");
            Get<System.Windows.Shapes.Ellipse>(dotName).Fill = Ui.Brush(on ? "#3FA66B" : "#C4C5C9");
        }
        void SelectArea(CaptureArea area) {
            if (area == null) return;
            var sources = Get<ComboBox>("Sources");
            if (Get<ComboBox>("CameraMode").SelectedIndex == 2) Get<ComboBox>("CameraMode").SelectedIndex = 0;
            if (!sources.Items.Contains(area)) sources.Items.Add(area);
            sources.SelectedItem = area;
            QuickState();
        }
        void SourceMenu(Button anchor, IEnumerable<CaptureArea> items, bool refresh) {
            var menu = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Top, VerticalOffset = -10 };
            menu.Style = (Style)win.FindResource("MenuBox");
            var selected = Get<ComboBox>("Sources").SelectedItem as CaptureArea;
            foreach (var area in items) {
                var item = new MenuItem { Header = area.Name, IsChecked = area == selected };
                item.Style = (Style)win.FindResource("MenuItemBox");
                var target = area;
                item.Click += (s, e) => SelectArea(target);
                menu.Items.Add(item);
            }
            if (refresh) {
                if (menu.Items.Count > 0) menu.Items.Add(new Separator { Margin = new Thickness(4, 5, 4, 5), Background = Ui.Brush("#14000000") });
                var more = new MenuItem { Header = "刷新窗口列表" };
                more.Style = (Style)win.FindResource("MenuItemBox");
                more.Click += (s, e) => { Refresh(); QuickState(); };
                menu.Items.Add(more);
            }
            menu.IsOpen = true;
        }
        void BindQuick() {
            Get<Border>("QuickCard").MouseLeftButtonDown += Drag;
            Clicked("Mini", Compact);
            Clicked("QuickOpen", Open); Clicked("QuickStart", Start);
            Clicked("Quit", () => win.Close());
            Clicked("QuickExpand", () => Layout(false));
            Clicked("QuickCam", () => {
                var mode = Get<ComboBox>("CameraMode");
                mode.SelectedIndex = mode.SelectedIndex == 0 ? 1 : 0;
                QuickState();
            });
            Clicked("QuickSound", () => { Get<CheckBox>("Loopback").IsChecked = !Checked("Loopback"); QuickState(); });
            Clicked("QuickMic", () => { Get<CheckBox>("Mic").IsChecked = !Checked("Mic"); QuickState(); });
            Clicked("QuickRegion", () => {
                if (Get<ComboBox>("CameraMode").SelectedIndex == 2) Get<ComboBox>("CameraMode").SelectedIndex = 0;
                Get<Button>("Region").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            });
            Clicked("QuickDisplay", () => {
                var sources = Get<ComboBox>("Sources");
                var displays = sources.Items.Cast<CaptureArea>().Where(a => AreaKind(a) == "display").ToList();
                if (displays.Count == 0) { Refresh(); return; }
                var current = sources.SelectedItem as CaptureArea;
                int index = displays.IndexOf(current);
                SelectArea(displays[(index + 1) % displays.Count]);
            });
            Clicked("QuickWindow", () => {
                var sources = Get<ComboBox>("Sources");
                var windows = sources.Items.Cast<CaptureArea>().Where(a => AreaKind(a) == "window").ToList();
                SourceMenu(Get<Button>("QuickWindow"), windows, true);
            });
            Get<ComboBox>("Sources").SelectionChanged += (s, e) => QuickState();
            Get<ComboBox>("CameraMode").SelectionChanged += (s, e) => QuickState();
            Clicked("Resume", () => {
                if (recent == null) return;
                string path = Path.Combine(Path.GetDirectoryName(recent.PathName), "edit.dogscwin");
                var p = Project.Load(File.ReadAllText(path), recent.Duration);
                Load(recent, p); Seek(recentTime);
            });
            KeyEventHandler keys = (s, e) => {
                if (busy || project != null || Keyboard.FocusedElement is TextBox) return;
                if (e.Key == Key.Enter) { e.Handled = true; if (Recording) Stop(); else Start(); }
                else if (e.Key == Key.Space && Recording) { e.Handled = true; Hold(); }
                else if (e.Key == Key.Escape && !Recording && !Get<Border>("Quick").IsVisible) Compact();
            };
            win.PreviewKeyDown += keys; quickWin.PreviewKeyDown += keys;
        }
    }
}
