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
        Func<InputDevice,bool,CameraPreviewWindow> createPreview=(d,b)=>new CameraPreviewWindow(d,b);
        void ClosePreview() {
            var previous=cameraPreview;
            cameraPreview=null;
            if(previous!=null) previous.Close();
        }
        void PreviewCamera() {
            if(cameraPreview!=null) { ClosePreview(); return; }
            EnableCamera(true);
        }
        void ShowPreview(InputDevice device) {
            ClosePreview();
            var window=createPreview(device,settingsData.CameraBeauty);
            window.Owner=quickWin.IsVisible?quickWin:win;
            cameraPreview=window;
            window.Closed+=(s,e)=>{ if(cameraPreview==window) cameraPreview=null; };
            window.Show();
            SetWindowDisplayAffinity(new System.Windows.Interop.WindowInteropHelper(window).Handle,0x11);
        }
    }

    class CameraPreviewWindow : Window {
        Process process;
        volatile bool closing;
        public CameraPreviewWindow(InputDevice device, bool beauty,ProcessStartInfo source=null) {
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
            string args = "-hide_banner -loglevel error -f dshow -rtbufsize 64M -i video=" + Media.Q(device.Id) +
                " -vf " + Media.Q(filter) + " -f image2pipe -vcodec mjpeg -q:v 5 pipe:1";
            try {
                var info = source ?? Media.Tool("ffmpeg", args, AppDomain.CurrentDomain.BaseDirectory);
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
                try { if(process!=null && !process.HasExited) { process.Kill(); process.WaitForExit(1000); } }
                catch(InvalidOperationException) { }
                finally { if(process!=null) process.Dispose(); }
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
                                    if(closing) return;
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
                if (!closing) {
                    Dispatcher.BeginInvoke(new Action(() => {
                        if (!closing) { hint.Visibility=Visibility.Visible; hint.Text = gotAny?"摄像头连接已中断。":"无法打开摄像头，请检查权限或设备占用。"; }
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
