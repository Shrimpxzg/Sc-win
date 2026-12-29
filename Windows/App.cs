using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace DogSC {
    partial class Studio {
        readonly Window win;
        Window quickWin;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(33) };
        readonly IntPtr hwnd;
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),"DogSC");
        bool busy, counting,skipCountdown,abortCountdown;
        Recorder recorder;
        CancellationTokenSource export;
        bool keyStop, keyMark;
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h,int id,uint modifiers,uint key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h,int id);
        [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint affinity);
        T Get<T>(string name) where T:class { return (T)win.FindName(name); }
        void Visible(string name,bool show) { Get<UIElement>(name).Visibility = show ? Visibility.Visible : Visibility.Collapsed; }
        bool Checked(string name) { return Get<CheckBox>(name).IsChecked == true; }
        void Text(string name,string value) { Get<TextBlock>(name).Text = value; }
        readonly DispatcherTimer statusTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(4)};
        void Status(string value) {
            lastStatus=Loc.T(value); Text("Status",lastStatus);
            Visible("StatusHost",true); statusTimer.Stop();
            if(project!=null) statusTimer.Start();
        }
        void Clicked(string name,Action action) { Get<Button>(name).Click += (s,e) => action(); }
        static Stream Resource(string name) { return Assembly.GetExecutingAssembly().GetManifestResourceStream(name); }
        void Error(Exception e) { MessageBox.Show(win,e.Message,"DogSC",MessageBoxButton.OK,MessageBoxImage.Warning); }
        static string ShortTime(double seconds) {
            var t = TimeSpan.FromSeconds(Math.Max(0,seconds));
            return t.ToString(t.TotalHours >= 1 ? @"hh\:mm\:ss" : @"mm\:ss\.ff");
        }
        int Fps { get { return Get<ComboBox>("Rate").SelectedIndex == 0 ? 30 : 60; } }

        [STAThread]
        static int Main(string[] args) {
            Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
            bool test = args.Length == 1 && args[0]=="--test";
            try {
                if(test) AppSettings.TestFolder=TestFile("profile-"+Guid.NewGuid().ToString("N").Substring(0,8));
                var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                var studio = new Studio();
                app.MainWindow = studio.win;
                if(test) {
                    SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(app.Dispatcher));
                    return studio.Test();
                }
                app.DispatcherUnhandledException += (s,e) => { e.Handled = true; studio.Error(e.Exception); };
                return app.Run();
            } catch (Exception ex) {
                if (test) File.AppendAllText(TestFile("test.log"),ex.ToString());
                else MessageBox.Show(ex.ToString(),"DogSC");
                return 1;
            }
        }

        Studio() {
            using (var data = Resource("Studio.xaml")) win = (Window)XamlReader.Load(data);
            using (var data = Resource("icon.png")) {
                var icon = BitmapFrame.Create(data,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
                win.Icon = icon; Get<Image>("Logo").Source = icon;
            }
            try {
                string fontDir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Fonts");
                if(Directory.Exists(fontDir))
                    win.FontFamily=new FontFamily(new Uri("file:///"+fontDir.Replace('\\','/').TrimStart('/')+"/"),"./#Alibaba PuHuiTi 3.0");
            } catch(Exception) {}
            quickWin = new Window {
                WindowStyle=WindowStyle.None, AllowsTransparency=true, Background=Brushes.Transparent,
                ResizeMode=ResizeMode.NoResize, ShowInTaskbar=true, Title="DogSC", WindowStartupLocation=WindowStartupLocation.Manual,
                Width=996, Height=112, FontFamily=win.FontFamily, Icon=win.Icon
            };
            var host=new Grid { Background=Brushes.Transparent };
            var quick=(UIElement)win.FindName("Quick"); var bar=(UIElement)win.FindName("Bar");
            ((Grid)win.FindName("Root")).Children.Remove(quick);
            ((Grid)win.FindName("Root")).Children.Remove(bar);
            host.Children.Add(quick); host.Children.Add(bar);
            quickWin.Content=host;
            bool exiting=false;
            quickWin.Closing += (s,e) => {
                if(exiting) return;
                e.Cancel=true;
                if(counting) { abortCountdown=true; return; }
                // WPF forbids hiding or closing this window again inside Closing.
                if(Recording) RequestStop();
                else if(!busy) win.Dispatcher.BeginInvoke(new Action(()=>{
                    if(!exiting && !busy && !Recording) win.Close();
                }));
            };
            hwnd = new WindowInteropHelper(win).EnsureHandle();
            HwndSource.FromHwnd(hwnd).AddHook(HotKey);
            statusTimer.Tick+=(s,e)=>{ statusTimer.Stop(); Visible("StatusHost",false); };
            saveDelay.Tick+=(s,e)=>AutoSave();
            LoadSettings();
            win.PreviewKeyDown += (s,e) => { if(settingsOpen && e.Key==Key.Escape) { CloseSettings(); e.Handled=true; } };
            Get<ComboBox>("Sources").SelectionChanged += (s,e) => {
                var area = Get<ComboBox>("Sources").SelectedItem as CaptureArea;
                Text("Hint",area != null && area.Window != IntPtr.Zero ?
                    "跟随窗口客户区。请勿缩放或最小化，硬件加速窗口若黑屏请改用框选区域。" :
                    "开启运镜会记录区域内的点击。显示光标时同时保存光标轨迹，供剪辑台调整。");
            };
            Clicked("Refresh",Refresh);
            Clicked("Region",PickRegion);
            Clicked("ChooseWindow",PickWindow);
            Clicked("Change",delegate {
                using (var dialog = new Forms.FolderBrowserDialog { Description="选择录屏工程保存位置", SelectedPath=root }) {
                    if (dialog.ShowDialog()==Forms.DialogResult.OK) { root=dialog.SelectedPath; Text("Directory",root); RememberRecordDefaults(); }
                }
            });
            Action reveal=delegate {
                string folder = media == null ? root : Path.GetDirectoryName(media.PathName);
                Directory.CreateDirectory(folder);
                Process.Start("explorer.exe",Media.Q(folder));
            };
            Clicked("Folder",reveal); Clicked("SetupFolder",reveal);
            Clicked("Open",ShowLibrary); Clicked("SetupOpen",Open);
            Get<TextBlock>("Title").MouseLeftButtonDown+=(s,e)=>RenameProject();
            Clicked("Start",Start); Clicked("Stop",Stop); Clicked("Hold",Hold); Clicked("AddMark",AddMark);
            BindCompletion();
            Clicked("CamPreview",PreviewCamera);
            Clicked("New",delegate { if (Save()) Setup(); });
            Clicked("Cancel",delegate { if (export != null) export.Cancel(); });
            win.Closing += (s,e) => {
                if(counting) { e.Cancel=true; abortCountdown=true; return; }
                if (voice!=null) { e.Cancel=true; StopVoice(); return; }
                if (Recording) { e.Cancel=true; RequestStop(); return; }
                if (busy) { e.Cancel=true; return; }
                if (!Save() && MessageBox.Show(win,"无法保存。仍要退出吗？","DogSC",MessageBoxButton.YesNo)!=MessageBoxResult.Yes) {
                    e.Cancel=true; return;
                }
                cameraRequest++; ClosePreview(); timer.Stop(); ResetLayers(); StopMcp(); CloseSettings();
                player.Close();
            };
            win.Closed += (s,e) => { exiting=true; quickWin.Close(); };
            timer.Tick += (s,e) => {
                if (recorder != null && !busy && !confirmingDiscard) {
                    Text("RecTime",ShortTime(recorder.Time+(firstEdit==null?0:firstEdit.Duration)));
                    if (recorder.Exited) Stop();
                } else if (playing) Tick();
            };
            BindInputs();
            win.PreviewKeyDown+=(s,e)=>{
                if(!counting) return;
                if(e.Key==Key.Escape) abortCountdown=true;
                if(e.Key==Key.Enter) skipCountdown=true;
                e.Handled=true;
            };
            Get<ComboBox>("Rate").SelectionChanged+=(s,e)=>QuickState();
            BindEditor();
            BindPanels(); BindQuick(); BindSettings(); Clicked("Notes",Notes);Clicked("Memo",Notes);
            if(settingsData.McpEnabled) StartMcp();
            Setup();
            ApplyLanguage();
            timer.Start();
        }
        void Refresh() {
            var list = Get<ComboBox>("Sources");
            var prior=list.SelectedItem as CaptureArea;
            var areas=CaptureArea.Available().ToList();
            if(prior!=null && AreaKind(prior)=="area") areas.Add(prior);
            list.Items.Clear();
            foreach(var item in areas) list.Items.Add(item);
            if(prior!=null) {
                var match=areas.FirstOrDefault(a=>prior.Window!=IntPtr.Zero ? a.Window==prior.Window && a.ProcessId==prior.ProcessId : a.Name==prior.Name && a.Bounds==prior.Bounds);
                if(match!=null) { list.SelectedItem=match; return; }
                if(prior.Window!=IntPtr.Zero) {
                    Text("Hint","目标窗口已关闭或最小化，请重新选择录制范围。");
                    return;
                }
            }
            list.SelectedIndex = 0;
        }
        void Layout(bool editing) {
            Visible("Quick",false); Visible("Bar",false); Visible("Shell",true); Visible("Mini",!editing); Visible("Memo",!editing);
            if(quickWin!=null) { quickWin.Topmost=false; quickWin.Hide(); }
            win.Topmost=false;
            if(!win.IsVisible) win.Show();
            win.Activate();
            Visible("Setup",!editing);
            foreach (var name in new[]{"Save","Export","Editor"}) Visible(name,editing);
            Visible("EditorActions",editing); Visible("SetupActions",!editing);
            if(!editing && quickWin!=null) { try { CloseExportDialog(); } catch(Exception) { } try { CloseShortcuts(); } catch(Exception) { } try { ExitCrop(); } catch(Exception) { } }
            Visible("Logo",!editing); Visible("Brand",!editing); Visible("Open",editing); Visible("SaveState",editing);
            Get<TextBlock>("Title").ToolTip=editing?"点击修改项目名称":null;
            Get<TextBlock>("Title").Cursor=editing?Cursors.Hand:Cursors.Arrow;
            Get<TextBlock>("Title").FontSize=editing?15:13;
            Get<TextBlock>("Title").FontWeight=editing?FontWeights.SemiBold:FontWeights.Normal;
            Get<TextBlock>("Title").Foreground=Ui.Brush(editing?"#1D1D1F":"#55565B");
            Get<TextBlock>("Title").Margin=editing?new Thickness(0,0,0,0):new Thickness(14,0,0,0);
            var area = SystemParameters.WorkArea;
            double timelineHeight=editing?Math.Max(248,Math.Min(326,area.Height-548)):260;
            Get<Border>("CutPanel").Height=timelineHeight;
            Get<Border>("StatusHost").Margin=editing?new Thickness(0,0,0,timelineHeight+52):new Thickness(0,0,0,16);
            win.WindowState = WindowState.Normal;
            win.ResizeMode = editing ? ResizeMode.CanResize : ResizeMode.CanMinimize;
            win.MinWidth = editing ? 1040 : 0; win.MinHeight = editing ? 720 : 0;
            win.Width = Math.Min(area.Width,editing ? 1380 : 860);
            win.Height = Math.Min(area.Height,editing ? 875 : 640);
            win.Left = area.Left+(area.Width-win.Width)/2;
            win.Top = area.Top+(area.Height-win.Height)/2;
        }
        void Setup() {
            if(media!=null) { recent=media; recentTime=position; }
            Pause(); ResetLayers(); ResetPreviews(); player.Close(); media = null; project = null;
            Layout(false);
            Refresh(); Text("Directory",root); Text("Title","录制");
            Status("Ctrl + Alt + R  停止录制      Ctrl + Alt + M  添加标记");
            Compact();
        }
        void Wait(string label) {
            busy = label != null;
            Visible("Busy",busy); Visible("Cancel",export != null);
            Get<UIElement>("Shell").IsEnabled = !busy;
            Get<UIElement>("Quick").IsEnabled = !busy;
            Get<ProgressBar>("Progress").IsIndeterminate = export == null;
            Get<ProgressBar>("Progress").Value = 0;
            Text("Message",label ?? "");
        }
        string NewFolder() {
            string folder = Path.Combine(root, DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss")+" "+Guid.NewGuid().ToString("N").Substring(0,5));
            Directory.CreateDirectory(folder);
            return folder;
        }

        IntPtr HotKey(IntPtr h,int msg,IntPtr key,IntPtr data,ref bool handled) {
            if (msg==0x312 && Recording && !busy) {
                if (key.ToInt32()==1 && !confirmingDiscard) Stop();
                if (key.ToInt32()==2) AddMark();
                handled=true;
            }
            return IntPtr.Zero;
        }
        void AddMark() {
            if(recorder==null || busy) return;
            recorder.Edit.Marks.Add(recorder.Time);
            Text("BarStatus","标记 "+(recorder.Edit.Marks.Count+(firstEdit==null?0:firstEdit.Marks.Count)));
        }
        void Bar(bool on) {
            Visible("Quick",false); Visible("Bar",on);
            if (on) {
                Visible("RecordingControls",true); Visible("DoneControls",false);
                Get<Button>("LiveNotes").IsEnabled=memoExcluded || memo==null;
                if(memo!=null && !memoExcluded)memo.Hide();
                win.Hide();
                quickWin.Width=Math.Min(720,SystemParameters.WorkArea.Width); quickWin.Height=112;
                quickWin.Top=SystemParameters.WorkArea.Top+18;
                quickWin.Left=SystemParameters.WorkArea.Left+(SystemParameters.WorkArea.Width-quickWin.Width)/2;
                quickWin.ShowInTaskbar=true;
                quickWin.Topmost=true;
                if(!quickWin.IsVisible) quickWin.Show();
                quickWin.Activate();
                Get<FrameworkElement>("Bar").MouseLeftButtonDown += Drag;
                Text("RecTime","00:00.00"); Text("BarStatus","正在录制");
                if (!SetWindowDisplayAffinity(new WindowInteropHelper(quickWin).Handle,0x11) && keyStop) quickWin.WindowState=WindowState.Minimized;
            } else {
                if(memo!=null) memo.Show();
                SetWindowDisplayAffinity(new WindowInteropHelper(quickWin).Handle,0);
                Get<FrameworkElement>("Bar").MouseLeftButtonDown -= Drag;
                quickWin.Topmost=false;
                quickWin.Hide();
                quickWin.WindowState=WindowState.Normal;
                Layout(false);
                if (keyStop) UnregisterHotKey(hwnd,1);
                if (keyMark) UnregisterHotKey(hwnd,2);
                win.Activate();
            }
        }
        void Drag(object sender, MouseButtonEventArgs e) { if (e.LeftButton == MouseButtonState.Pressed) quickWin.DragMove(); }
        async void Start() {
            if (busy || Recording) return;
            string folder = null;
            try {
                RememberRecordDefaults();
                var area = Get<ComboBox>("Sources").SelectedItem as CaptureArea;
                int mode=Get<ComboBox>("CameraMode").SelectedIndex;
                if(mode!=2 && area==null) throw new IOException("请先选择录制范围。");
                string device=mode==0 || selectedCamera==null ? null : selectedCamera.Id;
                string micId=settingsData.MicId;
                if(mode!=0 && device==null) throw new IOException("请选择可用的摄像头。");
                var rect = mode==2 ? new System.Drawing.Rectangle(0,0,640,480) : area.Resolve();
                keyStop = RegisterHotKey(hwnd,1,0x4003,0x52);
                keyMark = RegisterHotKey(hwnd,2,0x4003,0x4D);
                if (!keyStop || !keyMark) MessageBox.Show(win,"部分快捷键已被占用，请用悬浮条操作。","DogSC");
                bool compact=Get<Border>("Quick").IsVisible;
                int seconds=new[]{0,3,5}[Get<ComboBox>("Countdown").SelectedIndex];
                if(compact) Layout(false);
                Wait("准备录制…");
                counting=true; abortCountdown=skipCountdown=false;
                for(int k=seconds*10;k>0 && !abortCountdown && !skipCountdown;k--) {
                    Text("Message",((k+9)/10)+" 秒后开始   ·   Enter 跳过，Esc 取消"); await Task.Delay(100);
                }
                if(!abortCountdown) {
                    ClosePreview();
                    Bar(true); Visible("Busy",false);
                    await Task.Delay(250);
                }
                counting=false;
                if(abortCountdown) { Bar(false); Wait(null); return; }
                folder = NewFolder();
                capturePart=dir=>{
                    if(mode!=2) rect=area.Resolve();
                    recorder=new Recorder(dir,rect,Fps,mode==2?IntPtr.Zero:area.Window,settingsData!=null && settingsData.CameraBeauty);
                    recorder.Start(Checked("Loopback"),Checked("Mic"),Checked("Cursor"),Checked("Track"),new WindowInteropHelper(quickWin).Handle,device,mode==2,micId);
                };
                capturePart(folder);
                Wait(null);
            } catch (Exception e) {
                if (recorder!=null) recorder.Dispose();
                counting=false; recorder=null; Bar(false); Wait(null); Error(e);
            }
        }
        void Open() {
            if (busy || !Save()) return;
            Pause();
            var dialog = new OpenFileDialog { Title="打开 Windows 工程、旧版工程的 project.json 或视频",
                Filter="DogSC 工程与视频|*.dogscwin;project.json;*.mp4;*.mov;*.mkv;*.webm;*.avi|Windows 工程|*.dogscwin|Mac 或社区版工程|project.json|视频|*.mp4;*.mov;*.mkv;*.webm;*.avi" };
            if (Directory.Exists(root)) dialog.InitialDirectory=root;
            if(dialog.ShowDialog(quickWin.IsVisible?quickWin:win)==true) OpenFile(dialog.FileName);
        }
        async void OpenFile(string file) {
            cameraRequest++; ClosePreview();
            if(Get<Border>("Quick").IsVisible) Layout(false);
            Wait("正在读取素材…");
            try {
                string dir = Path.GetDirectoryName(file);
                if (Path.GetFileName(file).Equals("edit.dogscwin",StringComparison.OrdinalIgnoreCase)) {
                    var src = await Task.Run(() => Media.Probe(Path.Combine(dir,"screen.mp4")));
                    Load(src,Project.Load(File.ReadAllText(file),src.Duration));
                    return;
                }
                bool mac = Path.GetFileName(file).Equals("project.json",StringComparison.OrdinalIgnoreCase);
                string mic = null;
                var p = new Project { Fps=Fps };
                if(mac && File.Exists(Path.Combine(dir,"media","screen.mp4"))) {
                    string dest=NewFolder();
                    Media imported=null;
                    var legacy=await Task.Run(()=>Community.Import(file,dest,out imported));
                    Load(imported,legacy);
                    Status("社区版工程已另存。保留剪辑和可用轨道，运镜按原始点击重新生成。");
                    return;
                }
                if (mac) {
                    file = new[]{"screen-0001.mp4","screen-0001.mov","device-0001.mov","camera-0001.mov"}
                        .Select(x => Path.Combine(dir,"media",x)).FirstOrDefault(File.Exists);
                    if (file==null) throw new IOException("没有找到原版工程的主视频。");
                    string events = Path.Combine(dir,"events","pointer.jsonl");
                    if (File.Exists(events)) p.Clicks=await Task.Run(() => Project.ReadEvents(events));
                    string audio = Path.Combine(dir,"media","microphone.m4a");
                    if (File.Exists(audio)) mic=audio;
                }
                string folder=NewFolder();
                Text("Message","正在创建独立的 Windows 工程…");
                var video = await Task.Run(() => Media.Import(file,folder,p.Fps,mic));
                p.Clips.Add(new Clip(0,video.Duration));
                p.Save(Path.Combine(folder,"edit.dogscwin"));
                Load(video,p);
                if (mac) Status("已导入原始主视频和可用点击记录，未迁移 Mac 剪辑和特效。");
            } catch (Exception e) { Error(e); }
            finally { Wait(null); }
        }
    }
}
