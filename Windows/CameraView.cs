using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DogSC {
    partial class Studio {
        CameraPreviewWindow cameraPreview;
        void PreviewCamera() {
            if (cameraPreview != null) { cameraPreview.Close(); cameraPreview = null; return; }
            var combo = Get<ComboBox>("CameraDevice");
            string device = combo.SelectedItem as string;
            if (string.IsNullOrEmpty(device)) {
                try {
                    var devices = Recorder.Devices();
                    if (devices.Count == 0) { Status("没有找到摄像头或采集卡。"); return; }
                    if (combo.Items.Count == 0) { combo.ItemsSource = devices; combo.SelectedIndex = 0; }
                    device = combo.SelectedItem as string;
                } catch (Exception) { }
            }
            if (string.IsNullOrEmpty(device)) { Status("请先选择摄像头设备，再打开预览。"); return; }
            cameraPreview = new CameraPreviewWindow(device, settingsData != null && settingsData.CameraBeauty) { Owner = win };
            cameraPreview.Closed += (s, e) => cameraPreview = null;
            cameraPreview.Show();
        }
    }

    class CameraPreviewWindow : Window {
        Process process;
        volatile bool closing;
        public CameraPreviewWindow(string device, bool beauty) {
            Title = "摄像头实时预览 · " + device;
            Width = 560; Height = 400; MinWidth = 360; MinHeight = 260;
            Background = Ui.Brush("#111214"); WindowStartupLocation = WindowStartupLocation.CenterOwner;
            var image = new Image { Stretch = Stretch.Uniform };
            var hint = new TextBlock { Text = "正在连接摄像头…", Foreground = Brushes.White, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var host = new Grid();
            host.Children.Add(image); host.Children.Add(hint);
            Content = host;
            string filter = (beauty ? "bilateral=sigmaS=3:sigmaR=0.12,eq=brightness=0.015:contrast=1.02:saturation=1.03," : "") +
                "scale=640:-2:force_original_aspect_ratio=decrease,fps=15";
            string args = "-hide_banner -loglevel error -f dshow -rtbufsize 64M -i video=" + Media.Q(device) +
                " -vf " + Media.Q(filter) + " -f image2pipe -vcodec mjpeg -q:v 5 pipe:1";
            try {
                var info = Media.Tool("ffmpeg", args, AppDomain.CurrentDomain.BaseDirectory);
                info.RedirectStandardOutput = true;
                info.RedirectStandardError = true;
                process = Process.Start(info);
                process.ErrorDataReceived += (s, e) => { };
                process.BeginErrorReadLine();
                var reader = new Thread(() => ReadLoop(image, hint)) { IsBackground = true };
                reader.Start();
            } catch (Exception ex) {
                hint.Text = "无法启动摄像头预览：" + ex.Message;
            }
            Closing += (s, e) => {
                closing = true;
                try { if (process != null && !process.HasExited) process.Kill(); } catch (Exception) { }
            };
        }
        void ReadLoop(Image image, TextBlock hint) {
            if (process == null) return;
            try {
                var stream = process.StandardOutput.BaseStream;
                var buffer = new byte[32768];
                MemoryStream frame = null;
                int previous = -1;
                bool gotAny = false;
                int read;
                while (!closing && (read = stream.Read(buffer, 0, buffer.Length)) > 0) {
                    for (int i = 0; i < read; i++) {
                        byte value = buffer[i];
                        if (frame == null) {
                            if (previous == 0xFF && value == 0xD8) {
                                frame = new MemoryStream();
                                frame.WriteByte(0xFF); frame.WriteByte(0xD8);
                            }
                        } else {
                            frame.WriteByte(value);
                            if (previous == 0xFF && value == 0xD9) {
                                var bytes = frame.ToArray();
                                frame = null;
                                gotAny = true;
                                Dispatcher.BeginInvoke(new Action(() => {
                                    try {
                                        var bitmap = new BitmapImage();
                                        bitmap.BeginInit();
                                        bitmap.CacheOption = BitmapCacheOption.OnLoad;
                                        bitmap.StreamSource = new MemoryStream(bytes);
                                        bitmap.EndInit();
                                        bitmap.Freeze();
                                        image.Source = bitmap;
                                        hint.Visibility = Visibility.Collapsed;
                                    } catch (Exception) { }
                                }));
                            }
                        }
                        previous = value;
                    }
                }
                if (!gotAny && !closing) {
                    Dispatcher.BeginInvoke(new Action(() => {
                        if (!closing) hint.Text = "无法打开摄像头，请检查设备是否被其他程序占用。";
                    }));
                }
            } catch (Exception) {
                if (!closing) {
                    try {
                        Dispatcher.BeginInvoke(new Action(() => { if (!closing) hint.Text = "摄像头连接已中断。"; }));
                    } catch (Exception) { }
                }
            }
        }
    }
}
