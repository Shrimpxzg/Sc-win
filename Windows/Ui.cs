using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace DogSC {
    // 统一的配色、图标与轻量控件工厂：界面所有动态生成的元素都从这里取样式。
    static class Ui {
        public const string InkHex = "#1D1D1F";
        public const string SoftHex = "#55565B";
        public const string MutedHex = "#8A8B90";
        public const string AccentHex = "#B9812F";
        public const string AccentSoftHex = "#EFE3CC";
        public const string PanelSoftHex = "#F6F6F4";
        public const string DangerHex = "#D9463B";
        public const string OkHex = "#3FA66B";

        public static SolidColorBrush Brush(string hex) {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        }

        static string Data(string name) {
            switch (name) {
                case "play": return "M8,5.5 L19,12 L8,18.5 Z";
                case "pause": return "M8,5.5 V18.5 M16,5.5 V18.5";
                case "stop": return "M8,7 H16 A1,1 0 0 1 17,8 V16 A1,1 0 0 1 16,17 H8 A1,1 0 0 1 7,16 V8 A1,1 0 0 1 8,7 Z";
                case "record": return "M12,5.5 A6.5,6.5 0 1 0 12,18.5 A6.5,6.5 0 1 0 12,5.5 Z";
                case "mic": return "M9,6 A3,3 0 0 1 15,6 V11 A3,3 0 0 1 9,11 Z M5.5,11 A6.5,6.5 0 0 0 18.5,11 M12,17.5 V21";
                case "folder": return "M3,7.5 A1.5,1.5 0 0 1 4.5,6 H8.5 L10.5,8 H19.5 A1.5,1.5 0 0 1 21,9.5 V17.5 A1.5,1.5 0 0 1 19.5,19 H4.5 A1.5,1.5 0 0 1 3,17.5 Z";
                case "close": return "M6,6 L18,18 M18,6 L6,18";
                case "plus": return "M12,5 V19 M5,12 H19";
                case "check": return "M5,12.5 L9.5,17 L19,7.5";
                case "canvas": return "M5.5,5 H18.5 A2.5,2.5 0 0 1 21,7.5 V16.5 A2.5,2.5 0 0 1 18.5,19 H5.5 A2.5,2.5 0 0 1 3,16.5 V7.5 A2.5,2.5 0 0 1 5.5,5 Z M3,15 L7.5,11 L11.5,14.5 L14.5,12 L21,16";
                case "captions": return "M5,5 H19 A1,1 0 0 1 20,6 V18 A1,1 0 0 1 19,19 H5 A1,1 0 0 1 4,18 V6 A1,1 0 0 1 5,5 Z M7,11 H11 M13,11 H17 M7,14.5 H15";
                case "copy": return "M9,7 H18 A2,2 0 0 1 20,9 V18 A2,2 0 0 1 18,20 H9 A2,2 0 0 1 7,18 V9 A2,2 0 0 1 9,7 Z";
                case "speaker": return "M4,10 V14 H7 L12,18 V6 L7,10 Z M15.5,9.5 A3.5,3.5 0 0 1 15.5,14.5 M18,7 A7,7 0 0 1 18,17";
                case "motion": return "M4,9 V5 H8 M20,9 V5 H16 M4,15 V19 H8 M20,15 V19 H16";
                case "flag": return "M6,21 V4 M6,5 H17 L15,8.5 L17,12 H6";
                case "trash": return "M4,7 H20 M9,7 V5 H15 V7 M6.5,7 L7.5,19.5 H16.5 L17.5,7 M10,11 V16 M14,11 V16";
                case "wand": return "M5,19 L15,9 M14,5 L14.7,6.8 L16.5,7.5 L14.7,8.2 L14,10 L13.3,8.2 L11.5,7.5 L13.3,6.8 Z M18.5,12 L19,13.2 L20.2,13.7 L19,14.2 L18.5,15.4 L18,14.2 L16.8,13.7 L18,13.2 Z";
                case "chevron": return "M7,10 L12,15 L17,10";
                case "title": return "M5,6 V4 H19 V6 M12,4 V20 M9,20 H15";
                case "music": return "M9,18 V5 L19,3 V16 M9,18 A2.5,2.5 0 1 1 4,18 A2.5,2.5 0 1 1 9,18 Z M19,16 A2.5,2.5 0 1 1 14,16 A2.5,2.5 0 1 1 19,16 Z M9,9 L19,7";
                case "grid": return "M4,4 H20 V20 H4 Z M4,9.33 H20 M4,14.67 H20 M9.33,4 V20 M14.67,4 V20";
                case "loop": return "M17,3 L20,6 L17,9 M20,6 H8 A4,4 0 0 0 4,10 V12 M7,21 L4,18 L7,15 M4,18 H16 A4,4 0 0 0 20,14 V12";
                default: return "";
            }
        }

        public static FrameworkElement Icon(string name, double size, string color) {
            bool fill = name == "play" || name == "record" || name == "stop";
            var path = new Path {
                Data = Geometry.Parse(Data(name)),
                Stroke = fill ? Brushes.Transparent : Brush(color),
                Fill = fill ? Brush(color) : Brushes.Transparent,
                StrokeThickness = name == "pause" ? 2.6 : 1.7,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
                SnapsToDevicePixels = true
            };
            var canvas = new Canvas { Width = 24, Height = 24 };
            canvas.Children.Add(path);
            return new Viewbox { Width = size, Height = size, Child = canvas, SnapsToDevicePixels = true };
        }

        public static void SetIcon(Button button, string name, double size, string color) {
            button.Content = Icon(name, size, color);
        }
    }
}
