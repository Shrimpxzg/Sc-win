using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using NAudio.Wave;
using NAudio.CoreAudioApi;
using Forms = System.Windows.Forms;

namespace DogSC {
    class CaptureArea {
        public string Name;
        public Rectangle Bounds;
        public IntPtr Window;
        public override string ToString() { return Name; }
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd,out RECT rect);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hwnd,ref Point pt);
        public static Point Origin(IntPtr window) {
            Point pt = Point.Empty;
            ClientToScreen(window,ref pt);
            return pt;
        }
        struct RECT {public int left, top, right, bottom;}

        public Rectangle Resolve() {
            var r = Bounds;
            if (Window != IntPtr.Zero) {
                RECT b;
                if (IsIconic(Window) || !GetClientRect(Window,out b))
                    throw new Exception("请先还原目标窗口，再刷新列表。");
                r = new Rectangle(Origin(Window),new Size(b.right,b.bottom));
            }
            if (r.Width < 32 || r.Height < 32) throw new Exception("录制区域太小或不在屏幕内。");
            return new Rectangle(r.X,r.Y,r.Width/2*2,r.Height/2*2);
        }
        public static IEnumerable<CaptureArea> Available() {
            int n = 0, current = Process.GetCurrentProcess().Id;
            foreach (var screen in Forms.Screen.AllScreens) {
                var r = screen.Bounds;
                yield return new CaptureArea { Name = "显示器 "+(++n)+(screen.Primary ? "  ·  主屏" : "")+"     "+r.Width+" × "+r.Height, Bounds = r };
            }
            foreach (var p in Process.GetProcesses()) {
                CaptureArea area = null;
                using (p) {
                    try {
                        if (p.Id != current && p.MainWindowHandle != IntPtr.Zero &&
                            !IsIconic(p.MainWindowHandle) && p.MainWindowTitle.Length > 0)
                            area = new CaptureArea {Name="窗口  ·  "+p.MainWindowTitle,Window=p.MainWindowHandle};
                    } catch (InvalidOperationException) {}
                }
                if (area != null) yield return area;
            }
        }

        public static CaptureArea Select() {
            using (var form = new Forms.Form { FormBorderStyle = Forms.FormBorderStyle.None, StartPosition = Forms.FormStartPosition.Manual,
                TopMost = true, ShowInTaskbar = false, BackColor = Color.Black, Opacity = .38, Cursor = Forms.Cursors.Cross }) {
                var desktop = Forms.SystemInformation.VirtualScreen;
                Point start = Point.Empty;
                Rectangle box = Rectangle.Empty;
                form.Shown += delegate { form.Bounds = desktop; form.Activate(); };
                form.KeyDown += (s,e) => { if (e.KeyCode == Forms.Keys.Escape) { box = Rectangle.Empty; form.Close(); } };
                form.MouseDown += (s,e) => { if (e.Button != Forms.MouseButtons.Left) form.Close(); else start = e.Location; };
                form.MouseMove += (s,e) => {
                    if (e.Button != Forms.MouseButtons.Left) return;
                    box = Rectangle.FromLTRB(Math.Min(start.X,e.X),Math.Min(start.Y,e.Y), Math.Max(start.X,e.X),Math.Max(start.Y,e.Y));
                    form.Invalidate();
                };
                form.Paint += (s,e) => {
                    if (box.IsEmpty) return;
                    using (var pen = new Pen(Color.White,4)) e.Graphics.DrawRectangle(pen,box);
                    e.Graphics.DrawString(box.Width+" × "+box.Height,SystemFonts.CaptionFont,Brushes.White,box.Left+8,box.Top+8);
                };
                form.MouseUp += (s,e) => { if (e.Button == Forms.MouseButtons.Left) form.DialogResult = Forms.DialogResult.OK; form.Close(); };
                form.ShowDialog();
                if (box.Width < 32 || box.Height < 32 || form.DialogResult != Forms.DialogResult.OK) return null;
                box.Offset(desktop.Location);
                return new CaptureArea { Name="自选区域     "+box.Width/2*2+" × "+box.Height/2*2, Bounds=box };
            }
        }
    }

    // WASAPI loopback stops sending packets during silence. Preserve that time in the mix.
    sealed class Sound : IDisposable {
        readonly WasapiCapture input;
        readonly WaveFileWriter writer;
        readonly Stopwatch clock;
        readonly byte[] zero = new byte[16384];
        public readonly string FileName;
        public Exception Error;
        public Sound(bool system, string folder, Stopwatch time,string custom=null) {
            clock = time;
            FileName = Path.Combine(folder,custom ?? (system ? "system.wav" : "mic.wav"));
            input = system ? new WasapiLoopbackCapture() : new WasapiCapture();
            try {
                writer = new WaveFileWriter(FileName,input.WaveFormat);
                input.DataAvailable += OnAudio;
                input.RecordingStopped += (s,e) => { if (e.Exception != null) Error = e.Exception; };
                input.StartRecording();
            } catch {
                input.Dispose();
                if (writer != null) writer.Dispose();
                throw;
            }
        }
        void OnAudio(object sender,WaveInEventArgs e) {
            if (!clock.IsRunning) return;
            var format = writer.WaveFormat;
            long gap = (long)(clock.Elapsed.TotalSeconds*format.AverageBytesPerSecond)-writer.Length-e.BytesRecorded;
            if (gap > .12*format.AverageBytesPerSecond) {
                gap -= gap%format.BlockAlign;
                while (gap > 0) {
                    int count = (int)Math.Min(zero.Length,gap);
                    writer.Write(zero,0,count);
                    gap -= count;
                }
            }
            writer.Write(e.Buffer,0,e.BytesRecorded);
        }
        public void Dispose() {
            input.StopRecording();
            input.Dispose();
            if (writer.Length == 0) writer.Write(zero,0,writer.WaveFormat.BlockAlign);
            writer.Dispose();
        }
    }

    // The OS closes the job handle even if the UI is terminated unexpectedly.
    // This prevents an orphaned capture process from continuing to record.
    sealed class CaptureJob : Microsoft.Win32.SafeHandles.SafeHandleZeroOrMinusOneIsInvalid {
        [StructLayout(LayoutKind.Sequential)]
        struct Limits {
            public long ProcessTime, JobTime;
            public uint Flags;
            public UIntPtr MinimumWorkingSet, MaximumWorkingSet;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint Priority, SchedulingClass;
            public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes;
            public UIntPtr ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory;
        }
        [DllImport("kernel32.dll",SetLastError=true)] static extern IntPtr CreateJobObject(IntPtr attributes,string name);
        [DllImport("kernel32.dll",SetLastError=true)] static extern bool SetInformationJobObject(CaptureJob job,int type,ref Limits data,int size);
        [DllImport("kernel32.dll",SetLastError=true)] static extern bool AssignProcessToJobObject(CaptureJob job,IntPtr process);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        protected override bool ReleaseHandle() { return CloseHandle(handle); }
        public CaptureJob(Process child) : base(true) {
            SetHandle(CreateJobObject(IntPtr.Zero,null));
            var limits = new Limits { Flags=0x2000 }; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
            if (IsInvalid || !SetInformationJobObject(this,9,ref limits,Marshal.SizeOf(limits)) ||
                !AssignProcessToJobObject(this,child.Handle))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
    }

    sealed class Recorder : IDisposable {
        [DllImport("user32.dll",SetLastError=true)] static extern IntPtr SetWindowsHookEx(int id, Hook cb, IntPtr module, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h,int code,IntPtr msg,IntPtr data);
        [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point pt);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,uint flags);
        delegate IntPtr Hook(int code,IntPtr msg,IntPtr data);
        struct CursorInfo { public int cbSize; public int flags; public IntPtr hCursor; public int x, y; }
        [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CursorInfo info);
        [DllImport("user32.dll")] static extern IntPtr LoadCursor(IntPtr instance, IntPtr id);
        static readonly int[] cursorIds={32512,32513,32514,32515,32642,32643,32644,32645,32646,32648,32649,32650};
        static readonly string[] cursorNames={"arrow","ibeam","wait","crosshair","move","move","move","move","move","no","hand","wait"};
        static IntPtr[] cursorHandles;
        static string CursorShapeName() {
            try {
                if (cursorHandles == null) {
                    cursorHandles = new IntPtr[cursorIds.Length];
                    for (int i = 0; i < cursorIds.Length; i++) cursorHandles[i] = LoadCursor(IntPtr.Zero, new IntPtr(cursorIds[i]));
                }
                var info = new CursorInfo { cbSize = Marshal.SizeOf(typeof(CursorInfo)) };
                if (!GetCursorInfo(ref info) || info.hCursor == IntPtr.Zero) return "arrow";
                for (int i = 0; i < cursorHandles.Length; i++)
                    if (cursorHandles[i] == info.hCursor) return cursorNames[i];
            } catch (Exception) { }
            return "arrow";
        }
        Hook callback;
        IntPtr hook, own, target;
        readonly List<PointerSample> path=new List<PointerSample>();
        double lastMotion=-1;
        bool drawPointer;
        readonly Stopwatch clock = new Stopwatch();
        readonly List<Sound> audio = new List<Sound>();
        readonly Rectangle bounds;
        readonly string dir;
        Process encoder;
        CaptureJob job;
        readonly StringBuilder log = new StringBuilder();
        public Project Edit;
        public bool Exited { get { return encoder != null && encoder.HasExited; } }
        public double Time { get { return clock.Elapsed.TotalSeconds; } }
        public string Warning = "";
        readonly bool beauty;
        public Recorder(string directory, Rectangle rect, int fps, IntPtr window = default(IntPtr), bool beauty = false) {
            dir = directory; bounds = rect; target = window; this.beauty = beauty;
            Edit = new Project { Fps=fps };
        }
        IntPtr Mouse(int code,IntPtr msg,IntPtr data) {
            bool move=msg.ToInt32()==0x200;
            if (code >= 0 && (msg.ToInt32()==0x201 || msg.ToInt32()==0x204 || (move && drawPointer && Time-lastMotion>=1.0/60)) && clock.IsRunning) {
                if(move) lastMotion=Time;
                var point = new Point(Marshal.ReadInt32(data),Marshal.ReadInt32(data,4));
                var area = bounds;
                if (target != IntPtr.Zero) area.Location = CaptureArea.Origin(target);
                IntPtr root = GetAncestor(WindowFromPoint(point),2);
                if (area.Contains(point) && root != own && (target == IntPtr.Zero || root == target)) {
                    if(drawPointer) path.Add(new PointerSample {time=Time,x=(point.X-area.Left)/(double)area.Width,y=(point.Y-area.Top)/(double)area.Height,kind=move?"move":msg.ToInt32()==0x201?"leftClick":"rightClick",shape=CursorShapeName()});
                    if(!move) Edit.Clicks.Add(new Click { time=Time, kind=msg.ToInt32()==0x201 ? "leftClick":"rightClick",
                        location=new Location {x=(point.X-area.Left)/(double)area.Width, y=(point.Y-area.Top)/(double)area.Height} });
                } else if(drawPointer && path.Count>0 && path.Last().kind!="hide") path.Add(new PointerSample {time=Time,kind="hide"});
            }
            return CallNextHookEx(hook,code,msg,data);
        }
        Recorder face;
        bool cameraOnly;
        public static List<string> Devices() {
            var names=new List<string>();
            var info=Media.Tool("ffmpeg","-hide_banner -list_devices true -f dshow -i dummy",AppDomain.CurrentDomain.BaseDirectory);
            using(var proc=Process.Start(info)) {
                string line;
                while((line=proc.StandardError.ReadLine())!=null) {
                    int start=line.IndexOf('"'),end=line.LastIndexOf('"');
                    if (line.Contains("(video)") && start>=0 && end>start+1)
                        names.Add(line.Substring(start+1,end-start-1));
                }
                proc.WaitForExit();
            }
            return names;
        }
        public void Start(bool system, bool mic, bool cursor, bool track, IntPtr control,string device=null,bool solo=false) {
            cameraOnly=solo;
            if (solo) track=false;
            if (!solo && device!=null) {
                face=new Recorder(Directory.CreateDirectory(Path.Combine(dir,"camera")).FullName,bounds,Edit.Fps,default(IntPtr),beauty);
                face.Start(false,false,false,false,control,device,true);
            }
            own = control;
            if (track) {
                callback = Mouse;
                hook = SetWindowsHookEx(14,callback,GetModuleHandle(null),0);
                if (hook == IntPtr.Zero) throw new IOException("无法记录鼠标点击，请关闭点击运镜重试。");
            }
            Edit.Follow = track;
            drawPointer=Edit.Pointer=track && cursor;
            if(drawPointer) cursor=false;
            if (system) audio.Add(new Sound(true,dir,clock));
            if (mic) audio.Add(new Sound(false,dir,clock));
            string source=solo?"-f dshow -rtbufsize 128M -i video="+Media.Q(device):"-f gdigrab -draw_mouse "+(cursor ? 1:0)+
                " -framerate "+Edit.Fps+" -offset_x "+(target==IntPtr.Zero?bounds.Left:0)+" -offset_y "+(target==IntPtr.Zero?bounds.Top:0)+
                " -video_size "+bounds.Width+"x"+bounds.Height+" -probesize 32 -analyzeduration 0 -i "+(target==IntPtr.Zero?"desktop":"hwnd="+target.ToInt64());
            string beautyFilter=solo && beauty ? "bilateral=sigmaS=3:sigmaR=0.12,eq=brightness=0.015:contrast=1.02:saturation=1.03," : "";
            var info = Media.Tool("ffmpeg","-hide_banner -loglevel error -n "+source+
                " -vf "+beautyFilter+"pad=ceil(iw/2)*2:ceil(ih/2)*2,fps="+Edit.Fps+" -c:v libx264 -threads 4 -preset ultrafast -tune zerolatency -crf 16 -pix_fmt yuv420p"+
                " -g "+(Edit.Fps*2)+" -movflags +frag_keyframe+empty_moov+default_base_moof capture.mp4",dir);
            info.RedirectStandardInput = true;
            encoder = new Process {StartInfo=info};
            encoder.ErrorDataReceived += (s,e) => { if (e.Data != null && log.Length < 2500) log.AppendLine(e.Data); };
            encoder.Start();
            job = new CaptureJob(encoder);
            clock.Start();
            if(drawPointer) {var pt=Forms.Cursor.Position;var box=bounds;if(target!=IntPtr.Zero)box.Location=CaptureArea.Origin(target);if(box.Contains(pt)) path.Add(new PointerSample {time=0,kind="move",x=(pt.X-box.X)/(double)box.Width,y=(pt.Y-box.Y)/(double)box.Height,shape=CursorShapeName()});}
            encoder.BeginErrorReadLine();
        }
        public void EndInput() {
            if (face!=null) face.EndInput();
            clock.Stop();
            if (hook != IntPtr.Zero) { UnhookWindowsHookEx(hook); hook = IntPtr.Zero; }
            if (encoder != null && !encoder.HasExited) {
                try {
                    var pipe = encoder.StandardInput.BaseStream;
                    pipe.WriteByte((byte)'q');
                    pipe.Flush();
                } catch (IOException) { }
            }
        }
        public Media Finish() {
            foreach (var sound in audio) {
                sound.Dispose();
                if (sound.Error != null) Warning += "音频设备中断，部分声音可能缺失。\n";
            }
            audio.Clear();
            if (!encoder.WaitForExit(15000)) { encoder.Kill(); throw new IOException("录制进程停止超时。"); }
            encoder.WaitForExit();
            if (encoder.ExitCode != 0) throw new IOException("录制失败\n"+log);
            var json = Project.Json();
            if(drawPointer) PointerTrack.Save(dir,path);
            File.WriteAllLines(Path.Combine(dir,"pointer.jsonl"),Edit.Clicks.Select(c => json.Serialize(c)),new UTF8Encoding(false));
            var files = new []{"system.wav","mic.wav"}.Where(f => File.Exists(Path.Combine(dir,f))).ToArray();
            string args = "-i capture.mp4 ";
            foreach (var file in files) args += "-i "+file+" ";
            args += "-map 0:v:0 -c:v copy ";
            if (files.Length > 0) {
                args += files.Length == 2 ? "-filter_complex \"[1:a][2:a]amix=inputs=2:normalize=0,alimiter=limit=0.95,apad[m]\" -map \"[m]\" " : "-map 1:a -af apad ";
                args += "-ac 2 -ar 48000 -c:a aac -b:a 192k -shortest ";
            }
            Media.Run(args+"-t "+Media.Num(Math.Max(Time,1.0/Edit.Fps))+" -movflags +faststart screen.mp4",dir);
            var media = Media.Probe(Path.Combine(dir,"screen.mp4"));
            Edit.Clips.Add(new Clip(0,media.Duration));
            foreach (string file in files) {
                string encoded=Path.ChangeExtension(file,".m4a");
                Media.Run("-i "+file+" -ac 2 -ar 48000 -c:a aac -b:a 192k "+encoded,dir);
                Edit.Layers.Add(new Layer {Kind="audio",File=encoded,Label=file=="mic.wav"?"麦克风":"系统声音",End=media.Duration});
                Edit.Volume=0; // preview the editable stems instead of the fallback mix
            }
            if (face!=null) {
                try {
                    var camera=face.Finish();
                    File.Move(camera.PathName,Path.Combine(dir,"camera.mp4"));
                    Edit.Layers.Add(new Layer {Kind="video",File="camera.mp4",Label="摄像头",Mirror=true,
                        Aspect=camera.Width/(double)camera.Height,End=Math.Min(camera.Duration,media.Duration)});
                } catch(Exception e) { Warning+="相机轨录制失败，已保留主画面。"+e.Message; }
            }
            if (cameraOnly) Edit.Flip=true;
            if (!cameraOnly || !dir.EndsWith("\\camera")) Edit.Save(Path.Combine(dir,"edit.dogscwin"));
            foreach (var file in files.Concat(new[]{"capture.mp4"})) File.Delete(Path.Combine(dir,file));
            return media;
        }
        public void Dispose() {
            clock.Stop();
            if (face!=null) face.Dispose();
            if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook);
            foreach (var sound in audio) sound.Dispose();
            if (encoder != null) {
                try { if (!encoder.HasExited) encoder.Kill(); } catch (InvalidOperationException) { }
                encoder.Dispose();
                if (job != null) job.Dispose();
            }
        }
    }
}
