using System.Linq;
using System.Threading.Tasks;
using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace DogSC {
    partial class Studio {
        static string TestFile(string name) {
            return Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"..\.build",name));
        }
        static void Assert(bool ok,string message) {
            if (!ok) throw new Exception(message);
            File.AppendAllText(TestFile("test.log"),"PASS  "+message+"\n");
        }
        static void Pump(int ms) {
            var frame = new DispatcherFrame();
            var delay = new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(ms) };
            delay.Tick += (s,e) => { delay.Stop(); frame.Continue=false; };
            delay.Start();
            Dispatcher.PushFrame(frame);
        }
        void Snapshot(string name) { Snapshot(win,name); }
        void Snapshot(Window target,string name) {
            target.UpdateLayout();
            var surface=new RenderTargetBitmap((int)Math.Max(1,target.ActualWidth),(int)Math.Max(1,target.ActualHeight),96,96,PixelFormats.Pbgra32);
            surface.Render(target);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(surface));
            using (var output = File.Create(TestFile(name))) png.Save(output);
        }
        void TestSplitAudio(string sample,string dir) {
            Assert(project.SeparateAudio && project.Volume==1,"recording suppresses only its own fallback mix");
            ImportTrack("main",sample);
            for(int k=0;k<150 && busy;k++) Pump(100);
            Assert(!busy && project.Clips.Count==2 && Save(),"append video with audio to recording and save");
            var edit=Project.Load(File.ReadAllText(EditPath),media.Duration);
            Load(media,edit); Pump(220);
            Seek(.2);
            bool muted=player.IsMuted;
            var stem=LayerPlayer(elements[edit.Layers[0]]);
            TogglePlay(); Pump(120); Pause();
            double paused=stem.Position.TotalSeconds;
            Pump(150);
            Assert(Math.Abs(stem.Position.TotalSeconds-paused)<.06,"pause stops wrapped audio player");
            Update();
            Assert(stem==LayerPlayer(elements[edit.Layers[0]]),"unchanged overlay keeps its decoder");
            var row=clipRows[0]; var oldHead=head;
            Seek(media.Duration+.3);
            Assert(muted && !player.IsMuted && player.Volume>0 && active==1 && oldHead==head && row==clipRows[0],
                "preview switches audio without rebuilding timeline at cut");
            var joined=edit.Clone();
            foreach(var l in joined.Layers) if(l.Sound) l.Hidden=true;
            string output=Path.Combine(dir,"joined.mp4");
            media.Export(joined,output,false,false,CancellationToken.None,null);
            var peaks=WaveformCache.PeaksDirect(output);
            Assert(peaks.Skip(8).Take(35).Max()<.01 && peaks.Skip((int)(media.Duration*60)+12).Take(60).Max()>.15,
                "muted stems have no fallback bleed and appended clip has audible samples");
            joined.Clips.Reverse();
            joined.Clips.RemoveAt(1);
            output=Path.Combine(dir,"segment.mp4");
            media.Export(joined,output,false,false,CancellationToken.None,null);
            Assert(WaveformCache.PeaksDirect(output).Max()>.15,"reordered appended segment exports audible samples");
            joined.Volume=0;
            var quiet=Project.Load(Project.Json().Serialize(joined),media.Duration);
            Assert(quiet.Volume==0 && !quiet.PrimaryAudio(quiet.Assets[0],true),"explicit zero gain survives project reload");
            var legacy=Project.Load(@"{""Volume"":0,""Clips"":[{""End"":1}],""Layers"":[{""Kind"":""audio"",""Label"":""麦克风"",""File"":""mic.m4a"",""End"":1}]}",1);
            Assert(legacy.SeparateAudio && legacy.Volume==1,"legacy split recording migration");
        }
        void TestCache(Media video,string dir,string mixed) {
            string folder=Path.Combine(dir,"cache"), file=Path.Combine(dir,"cached.mp4");
            string audio=Path.Combine(Path.GetDirectoryName(video.PathName),"check.m4a");
            File.Copy(Path.Combine(mixed,"mic.m4a"),audio);
            var edit=new Project{Volume=0};
            edit.Clips.Add(new Clip(0,1.5));
            edit.Layers.Add(new Layer{Kind="audio",File="check.m4a",Label="test",End=1.5});
            var token=CancellationToken.None;
            Func<string> run=()=>RenderCache.Export(folder,video,edit,file,false,false,token,null);
            string key=RenderCache.Key(video,edit,false,false,token);
            Assert(key!=RenderCache.Key(video,edit,false,true,token) && key!=RenderCache.Key(video,edit,true,false,token),
                "codec and hardware choices change cache key");
            run();
            Assert(run().Contains("复用") && WaveformCache.PeaksDirect(file).Skip(55).Take(15).Max()>.15,
                "unchanged render cache restores verified output");
            var entry=Path.Combine(folder,key+".mp4");
            File.WriteAllText(entry,"damaged");
            Assert(!run().Contains("复用") && Media.Probe(file).Audio,"damaged cache is rejected and rebuilt");
            File.Copy(Path.Combine(mixed,"system.m4a"),audio,true);
            Assert(!run().Contains("复用") && WaveformCache.PeaksDirect(file).Skip(55).Take(15).Max()<.01,
                "same-name audio replacement changes decoded cached export");
            var prior=File.ReadAllBytes(file);
            try {
                RenderCache.Export(folder,video,edit,file,false,false,new CancellationToken(true),null);
                throw new Exception("Cache cancellation ignored");
            } catch(OperationCanceledException) {
                Assert(prior.SequenceEqual(File.ReadAllBytes(file)),"cache cancellation preserves destination bytes");
            }
            string assets=Path.GetDirectoryName(video.PathName);
            Media.Run("-f lavfi -i color=red:s=640x360:r=30:d=1 -c:v libx264 -threads 2 red.mp4",assets);
            Media.Run("-f lavfi -i color=blue:s=640x360:r=30:d=1 -c:v libx264 -threads 2 blue.mp4",assets);
            Media.Run("-i red.mp4 -frames:v 1 red.png",assets);
            Media.Run("-i blue.mp4 -frames:v 1 blue.png",assets);
            edit=new Project();
            edit.Assets.Add(new Asset{File="red.mp4",Origin=video.Duration,Duration=1});
            edit.Clips.Add(new Clip(video.Duration,video.Duration+1));
            edit.Layers.Add(new Layer{Kind="image",File="red.png",Label="test",X=0,Y=0,Size=.5,
                Start=video.Duration,End=video.Duration+1});
            Func<string,int,System.Drawing.Color> pixel=(name,x)=>{
                run();
                Media.Run("-ss 0.3 -i cached.mp4 -frames:v 1 "+name,dir);
                using(var frame=new System.Drawing.Bitmap(Path.Combine(dir,name))) return frame.GetPixel(x,60);
            };
            Assert(pixel("before.png",100).R>200,"cache visual baseline");
            File.Copy(Path.Combine(assets,"blue.png"),Path.Combine(assets,"red.png"),true);
            Assert(pixel("image.png",100).B>200,"same-name overlay replacement changes rendered pixels");
            File.Copy(Path.Combine(assets,"blue.mp4"),Path.Combine(assets,"red.mp4"),true);
            Assert(pixel("video.png",500).B>200,"same-name appended video replacement changes rendered pixels");
        }
        int Test() {
            File.WriteAllText(TestFile("test.log"),"");
            string dir=Directory.CreateDirectory(TestFile("验证 "+Guid.NewGuid().ToString("N").Substring(0,8))).FullName;
            win.WindowStartupLocation=WindowStartupLocation.Manual;
            win.ShowInTaskbar=false;
            quickWin.ShowInTaskbar=false; quickWin.Left=-12000; quickWin.Top=-12000;
            Pump(200); Snapshot(quickWin,"quick.png"); TestInputs(); Layout(false); win.Left=-12000; Pump(120); Snapshot("setup.png");
            Assert(Get<System.Windows.Controls.ComboBox>("Sources").Items.Count>0,"WPF setup and monitor enumeration");
            using (var sample=new Forms.Form {ClientSize=new System.Drawing.Size(320,180),Text="DogSC · 采集自检",ShowInTaskbar=false,
                BackColor=System.Drawing.Color.FromArgb(18,137,85),FormBorderStyle=Forms.FormBorderStyle.FixedSingle}) {
                sample.Paint += (s,e) => e.Graphics.FillRectangle(System.Drawing.Brushes.White,60,45,130,60);
                sample.Show(); sample.Refresh(); Pump(120);
                var area = new CaptureArea { Window=sample.Handle,Name="窗口  ·  DogSC · 采集自检",Title=sample.Text };
                Compact(); TestPicker(area); Layout(false); win.Left=-12000;
                var r=area.Resolve();
                using (var rec=new Recorder(dir,r,30,area.Window)) {
                    rec.Start(false,false,false,false,hwnd);
                    Pump(1700); rec.EndInput(); sample.Hide();
                    var captured=rec.Finish();
                    Assert(captured.Width==r.Width && captured.Height==r.Height && captured.Duration>1 && Math.Abs(captured.Duration-rec.Time)<.15 && !captured.Audio,"gdigrab synthetic HWND -> MP4");
                    Media.Run("-i screen.mp4 -frames:v 1 -vf scale=320:180 check.png",dir);
                    using (var bmp=new System.Drawing.Bitmap(Path.Combine(dir,"check.png"))) {
                        var pixel=bmp.GetPixel(10,10);
                        Assert(pixel.G>100 && pixel.R<60 && bmp.GetPixel(90,75).R>215,"captured pattern pixels");
                    }
                }
            }
            using(var sample=new Forms.Form {ClientSize=new System.Drawing.Size(352,192),Text="DogSC · 暂停测试",
                BackColor=System.Drawing.Color.DarkBlue,ShowInTaskbar=false}) {
                sample.Show();sample.Refresh();Pump(100);
                var r=new CaptureArea {Window=sample.Handle};
                Bar(true);
                capturePart=take=>{recorder=new Recorder(take,r.Resolve(),30,r.Window);recorder.Start(false,false,false,false,hwnd);};
                capturePart(Directory.CreateDirectory(Path.Combine(dir,"暂停")).FullName);
                Pump(1050);AddMark();Hold();
                for(int k=0;k<100 && busy;k++)Pump(80);
                Assert(firstEdit!=null && recorder==null && firstEdit.Marks.Count==1,"pause closes capture and saves first take");
                Pump(250);Hold();Pump(1050);Stop();
                for(int k=0;k<100 && busy;k++)Pump(80);
                Assert(finishedSource!=null && Get<FrameworkElement>("DoneControls").IsVisible && finishedProject.Marks.Count==1,"stop shows recording result with marks");
                Press("EditFinished");
                Assert(project.Clips.Count==2 && project.Assets.Count==1 && !Recording && File.Exists(Path.Combine(Folder,project.Assets[0].File)),"resume and append second recording");
                Bar(true);
                recorder=new Recorder(Directory.CreateDirectory(Path.Combine(dir,"关闭")).FullName,r.Resolve(),30,r.Window);
                recorder.Start(false,false,false,false,hwnd); Pump(1100);
                quickWin.Close(); quickWin.Close();
                for(int k=0;k<100 && Recording;k++) Pump(80);
                Assert(!busy && !Recording && win.IsVisible && !quickWin.IsVisible && Path.GetFileName(Folder)=="关闭"
                    && Media.Probe(media.PathName).Duration>0,"repeated toolbar close finalizes once and shows recording");
                Bar(true);
                recorder=new Recorder(Directory.CreateDirectory(Path.Combine(dir,"暂停关闭")).FullName,r.Resolve(),30,r.Window);
                recorder.Start(false,false,false,false,hwnd); Pump(900); Hold();
                for(int k=0;k<100 && busy;k++) Pump(80);
                Assert(firstEdit!=null && recorder==null,"paused take ready to close");
                quickWin.Close(); Pump(180);
                Assert(!busy && !Recording && win.IsVisible && Path.GetFileName(Folder)=="暂停关闭","paused toolbar close reopens saved take");
                var oldRecycle=recycleFolder; var oldConfirm=confirmRecycle; var oldRoot=root;
                root=dir;
                string recycled=null;
                recycleFolder=(folder,owner)=>recycled=folder;
                confirmRecycle=(owner,message)=>false;
                string discardDir=Directory.CreateDirectory(Path.Combine(dir,"discard")).FullName;
                Bar(true);
                recorder=new Recorder(discardDir,r.Resolve(),30,r.Window);
                recorder.Start(false,false,false,false,hwnd); Pump(1050);
                Press("Discard");
                Assert(Recording && recycled==null && !busy,"cancel discard keeps session recording");
                Hold(); for(int k=0;k<100 && busy;k++) Pump(80);
                confirmRecycle=(owner,message)=>true;
                Press("Discard"); Pump(150);
                Assert(!Recording && recycled==discardDir && Get<FrameworkElement>("Quick").IsVisible,"discard paused session routes only its project to simulated recycle");
                recycleFolder=(folder,owner)=>{throw new IOException("模拟回收失败");};
                firstSource=Media.Probe(Path.Combine(discardDir,"screen.mp4"));
                firstEdit=Project.Load(File.ReadAllText(Path.Combine(discardDir,"edit.dogscwin")),firstSource.Duration);
                Bar(true); Press("Discard");
                Assert(finishedSource!=null && File.Exists(finishedSource.PathName) && Get<System.Windows.Controls.TextBlock>("DoneDetail").Text.Contains("模拟回收失败"),"failed recycle keeps saved take and shows recovery action");
                Press("Again");
                recycleFolder=oldRecycle; confirmRecycle=oldConfirm; root=oldRoot;
                ShowFinished(media,project,"模拟轨道警告");
                Assert(Get<System.Windows.Controls.TextBlock>("DoneDetail").Text.Contains("警告"),"recording result surfaces warning");
                Press("Again");
                Assert(Get<FrameworkElement>("Quick").IsVisible && !Recording && recent==media,"again returns to idle and retains recent project");
            }
            string source=Path.Combine(dir,"sample.mp4");
            Media.Run("-f lavfi -i testsrc2=size=640x360:rate=30:duration=5 -f lavfi -i sine=frequency=330:duration=5 -c:v libx264 -threads 2 -c:a aac sample.mp4",dir);
            string target=Directory.CreateDirectory(Path.Combine(dir,"剪辑")).FullName;
            var video=Media.Import(source,target,30,null);
            string mixed=Directory.CreateDirectory(Path.Combine(dir,"混音")).FullName;
            Media.Run("-f lavfi -i sine=frequency=550:duration=0.7 -ar 48000 -ac 2 -c:a pcm_f32le system.wav",mixed);
            Media.Run("-f lavfi -i sine=frequency=800:duration=1.4 -ar 44100 -ac 1 -c:a pcm_s16le mic.wav",mixed);
            using (var sample=new Forms.Form { ClientSize=new System.Drawing.Size(340,214), BackColor=System.Drawing.Color.Blue,
                ShowInTaskbar=false,Text="DogSC · 60 FPS" }) {
                sample.Show(); sample.Refresh();
                var area=new CaptureArea { Window=sample.Handle };
                Bar(true); Pump(150); Snapshot(quickWin,"bar.png");
                recorder=new Recorder(mixed,area.Resolve(),60,area.Window);
                recorder.Start(false,false,false,false,hwnd);
                Pump(800); AddMark(); Pump(800);
                Stop();
                for (int attempt=0;attempt<80 && busy;attempt++) Pump(100);
                sample.Hide();
                Snapshot(quickWin,"done.png"); Press("EditFinished");
                Assert(!busy && media != null && media.Audio && media.Duration>1 && media.Rate>59 && project.Marks.Count==1,
                    "60 FPS toolbar stop, two synthetic audio inputs, mark, reopen editor");
            }
            Assert(video.Audio && Math.Abs(video.Duration-5)<.05,"import with synthetic audio");
            TestSplitAudio(source,dir);
            TestCache(video,dir,mixed);
            string events=Path.Combine(dir,"pointer.jsonl");
            File.WriteAllText(events,"{\"time\":0.4,\"kind\":\"leftClick\",\"location\":{\"x\":0.78,\"y\":0.5}}\n"+
                "{\"time\":2.1,\"kind\":\"rightClick\",\"location\":{\"x\":0.1,\"y\":0.9}}\n");
            var p=new Project {Clicks=Project.ReadEvents(events)};
            p.Clips.Add(new Clip(0,video.Duration));
            p.Captions=p.ParseSrt("1\n00:00:00,500 --> 00:00:03,400\n测试字幕\nDogSC");
            p.Mute=true;
            Load(video,p); win.Left=-12000; Pump(550);
            Assert(player.NaturalVideoWidth==640,"WPF media playback opened");
            Seek(2); Cut("S"); Seek(3); Cut("S"); Seek(2.5); Cut("D");
            Assert(project.Clips.Count==2 && project.Duration==4 && project.Output(2.1)<0 && project.Source(2.5)==3.5,"split, ripple delete and clock mapping");
            Undo(); Assert(project.Clips.Count==3,"undo");
            Seek(2.5); Cut("D"); Seek(1.2); Pump(180);
            project.Mute=false;
            Snapshot("editor.png");
            Key parsedKey; ModifierKeys parsedMods;
            Assert(ParseCombo("Ctrl+E",out parsedKey,out parsedMods) && parsedKey==Key.E && parsedMods==ModifierKeys.Control
                && ParseCombo("Alt+X",out parsedKey,out parsedMods) && parsedKey==Key.X && parsedMods==ModifierKeys.Alt,
                "shortcut binding parse");
            var cmdTrim=ParseAssistant("剪掉开头 2.5 秒");
            var cmdZoom=ParseAssistant("倍率 1.8");
            var cmdSpeed=ParseAssistant("当前片段 2 倍速");
            var cmdSilence=ParseAssistant("自动剪掉停顿");
            Assert(cmdTrim!=null && cmdTrim.Action=="trimStart" && Math.Abs(cmdTrim.Value-2.5)<.001
                && cmdZoom!=null && cmdZoom.Action=="zoom" && Math.Abs(cmdZoom.Value-1.8)<.001
                && cmdSpeed!=null && cmdSpeed.Action=="speed" && Math.Abs(cmdSpeed.Value-2)<.001
                && cmdSilence!=null && cmdSilence.Action=="removeSilence","local editing command parsing");
            string rpcInit=McpTiny.Handle("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{}}",null,null);
            string rpcList=McpTiny.Handle("{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/list\"}",null,null);
            string rpcCall=McpTiny.Handle("{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/call\",\"params\":{\"name\":\"run_edit_command\",\"arguments\":{\"command\":\"倍率 1.8\"}}}",
                ()=>"{}",c=>"ok:"+c);
            Assert(rpcInit.Contains("protocolVersion") && rpcList.Contains("run_edit_command") && rpcCall.Contains("ok:倍率 1.8"),
                "local MCP JSON-RPC initialize, tools/list and tools/call");
            BeginCrop(); Pump(160); Snapshot("crop.png"); CancelCrop(); Pump(60);
            OpenSettings(); Pump(120); Snapshot("settings.png"); CloseSettings(); Pump(40);
            settingsData.Language="en"; ApplyLanguage(); Pump(160); Snapshot("english.png");
            Assert(Loc.T("素材")=="Media" && Loc.English,"english localization dictionary");
            settingsData.Language="zh"; ApplyLanguage(); Pump(100);
            ToggleShortcuts(); Pump(100); Snapshot("shortcuts.png"); CloseShortcuts(); Pump(40);
            Export(false); Pump(120); Snapshot("export.png"); CloseExportDialog(); Pump(60);
            int savedCodec=exCodec; bool savedHardware=exHardware;
            exHardware=true; SetCodec(0); ShowExportDialog();
            bool hwOn=Checked("ExHardware");
            SetCodec(2);
            bool disabled=!Checked("ExHardware") && !Get<System.Windows.Controls.CheckBox>("ExHardware").IsEnabled;
            SetCodec(1);
            Assert(hwOn && disabled && Checked("ExHardware"),"hardware option follows default and survives audio format switch");
            CloseExportDialog(); exHardware=false; ShowExportDialog();
            Assert(!Checked("ExHardware"),"reopened export dialog reflects disabled hardware default");
            CloseExportDialog(); exHardware=savedHardware; SetCodec(savedCodec);
            win.Width=1366; win.Height=728; Pump(160); win.UpdateLayout(); Snapshot("editor-1366.png"); win.Width=1380; win.Height=875; Pump(120);
            Assert(Save(),"save project");
            var reopened=Project.Load(File.ReadAllText(EditPath),video.Duration);
            Assert(reopened.Clicks.Count==2 && reopened.Srt().Contains("00:00:02,400"),"reopen and retime bilingual SRT");
            var plan=new AutoZoom(reopened);
            Assert(plan.Frame(1.2,640,360).Width==400 && plan.Frame(2.1,640,360).Width==640,"1.6x zoom and cut boundary");
            Assert(Math.Abs(AutoZoom.EasingValue(0,.5)-.5)<.001 && AutoZoom.EasingValue(4,.5)>.45 && AutoZoom.EasingValue(4,1)==1,"zoom easing presets");
            var cropPlan=new Project{Zoom=1.6,Follow=true,CropX=.25,CropW=.5};
            cropPlan.Clips.Add(new Clip(0,2));
            cropPlan.Clicks.Add(new Click{time=.5,kind="leftClick",location=new Location{x=.35,y=.5}});
            cropPlan.Clicks.Add(new Click{time=.8,kind="leftClick",location=new Location{x=.05,y=.5}});
            var croppedZoom=new AutoZoom(cropPlan);
            Assert(croppedZoom.Spans.Count==1 && Math.Abs(croppedZoom.Spans[0].X-.2)<.001,"crop-aware auto zoom focus and outside-click filtering");
            var manual=new Project{Fps=30,Follow=true,Zoom=1.6};
            manual.Clips.Add(new Clip(0,4));
            manual.Shots.Add(new ZoomShot{Start=1,End=2,X=.3,Y=.4,Scale=2,Enter=.2,Exit=.2,Easing=0});
            var manualPlan=new AutoZoom(manual);
            int manualHold=manualPlan.Frame(1.5,640,360).Width,manualMid=manualPlan.Frame(1.1,640,360).Width;
            Assert(manualPlan.Frame(.5,640,360).Width==640 && manualHold==320 && manualMid>400 && manualMid<450,
                "manual zoom shot scale, focus and per-shot linear easing");
            var manualReload=Project.Load(Project.Json().Serialize(manual),4);
            Assert(manualReload.Shots.Count==1 && Math.Abs(manualReload.Shots[0].Scale-2)<.001,"manual zoom shot persists through project save and reload");
            manual.Shots.Add(new ZoomShot{Start=1.3,End=1.6,Scale=1.25,Enter=.1,Exit=.1});
            var overlap=new AutoZoom(manual);
            Assert(overlap.Frame(1.5,640,360).Width==512 && overlap.Frame(1.9,640,360).Width==320,
                "overlapping manual shots return to earlier active shot");
            var spatial=new Project{Zoom=1.6,Follow=true};
            spatial.Clips.Add(new Clip(0,5));
            spatial.Clicks.Add(new Click{time=.5,kind="leftClick",location=new Location{x=.4,y=.4}});
            spatial.Clicks.Add(new Click{time=.8,kind="leftClick",location=new Location{x=.45,y=.42}});
            spatial.Clicks.Add(new Click{time=1.2,kind="leftClick",location=new Location{x=.88,y=.8}});
            var spatialPlan=new AutoZoom(spatial);
            Assert(spatialPlan.Spans.Count==2 && spatialPlan.Spans[0].Exit==0 && spatialPlan.Spans[1].Exit>0 && Math.Abs(spatialPlan.Spans[0].X-.425)<.001,
                "auto zoom spatial focus grouping and transition chain");
            spatial.Clips.Clear(); spatial.Clips.Add(new Clip(0,6));
            spatial.Clicks.Clear(); spatial.Clicks.Add(new Click{time=.5,kind="leftClick",location=new Location{x=.5,y=.5}});
            var idle=new AutoZoom(spatial);
            var active=new AutoZoom(spatial,new[]{.8,1.25,1.7});
            Assert(idle.Spans[0].End<1.6 && active.Spans[0].End>2.1 && active.Frame(1.8,640,360).Width<640,
                "auto zoom holds through continuous pointer activity");
            spatial.ZoomEnter=.3; spatial.ZoomExit=.3;
            var shortTransition=new AutoZoom(spatial);
            Assert(Math.Abs(shortTransition.Spans[0].Start-(.5-.3*.18))<.001 && Math.Abs(shortTransition.Spans[0].Exit-.3)<.001,
                "auto zoom enter and exit durations");
            string dest=Path.Combine(dir,"成片.mp4");
            video.Export(reopened,dest,false,false,CancellationToken.None,null);
            var result=Media.Probe(dest);
            Assert(result.Audio && Math.Abs(result.Duration-4)<.05 && result.Width==640,"H.264 export with audio, zoom, captions and cuts");
            Assert(Media.HardwareCandidates(false)!=null,"hardware encoder probe");
            string hardwarePath=Path.Combine(dir,"hw.mp4");
            video.Export(reopened,hardwarePath,false,false,true,CancellationToken.None,null);
            Assert(Math.Abs(Media.Probe(hardwarePath).Duration-4)<.05,"hardware encoding option with software fallback");
            var cropProject=new Project{Fps=30,CropX=.25,CropY=0,CropW=.5,CropH=1,Shape=0};
            cropProject.Clips.Add(new Clip(0,video.Duration));
            string cropPath=Path.Combine(dir,"crop.mp4");
            video.Export(cropProject,cropPath,false,false,CancellationToken.None,null);
            var cropProbe=Media.Probe(cropPath);
            Assert(cropProbe.Width==320 && cropProbe.Height==360 && Math.Abs(cropProbe.Duration-video.Duration)<.1,"cropped source export dimensions and duration");
            var wave=WaveformCache.PeaksDirect(Path.Combine(mixed,"mic.m4a"));
            Assert(wave.Length>30 && wave.Max()>0.2,"real audio waveform peaks");
            Media.Run("-ss 1.2 -i 成片.mp4 -frames:v 1 "+Media.Q(TestFile("export-"+Path.GetFileName(dir)+".png")),dir);
            reopened.Clips.Clear();
            reopened.Clips.Add(new Clip(8.0/30,32.0/30));
            reopened.Clips.Add(new Clip(47.0/30,83.0/30));
            string exact=Path.Combine(dir,"frames.mp4");
            reopened.Follow=false;
            video.Export(reopened,exact,false,false,CancellationToken.None,null);
            Assert(Math.Abs(Media.Probe(exact).Duration-2)<.001,"fractional cuts retain exactly 60 frames");
            var cancelled = new CancellationToken(true);
            try {
                video.Export(reopened,exact,false,false,cancelled,null);
                throw new Exception("Cancellation did not take effect");
            } catch (OperationCanceledException) {
                Assert(Math.Abs(Media.Probe(exact).Duration-2)<.001,"cancel preserves existing destination");
            }
              var original=File.ReadAllBytes(exact);
              using(var during=new CancellationTokenSource()) {
                  try {
                      video.Export(reopened,exact,false,false,during.Token,t=>during.Cancel());
                      throw new Exception("Expected cancellation during encoding");
                  } catch(OperationCanceledException) {
                      Assert(original.SequenceEqual(File.ReadAllBytes(exact)) && !Directory.EnumerateFiles(dir,"frames.mp4.*.tmp.mp4").Any(),
                          "cancelling a running encode keeps the destination and removes partial output");
                  }
              }
              var missing=new Media{Width=video.Width,Height=video.Height,Duration=video.Duration,PathName=Path.Combine(dir,"missing-input.mp4")};
              try {
                  missing.Export(reopened,exact,false,false,CancellationToken.None,null);
                  throw new Exception("Expected an encoding failure");
              } catch(IOException) {
                  Assert(original.SequenceEqual(File.ReadAllBytes(exact)) && !Directory.EnumerateFiles(dir,"frames.mp4.*.tmp.mp4").Any(),
                      "failed encode keeps the destination and removes partial output");
              }
            reopened.Mute=true;
            reopened.Follow=false;
            reopened.Captions.Clear();
            video.Export(reopened,Path.Combine(dir,"silent.mp4"),true,false,CancellationToken.None,null);
            Assert(!Media.Probe(Path.Combine(dir,"silent.mp4")).Audio,"HEVC silent export");
            Assert(InputDevice.Cameras()!=null,"DirectShow device enumeration without opening devices");
            var old=Project.Load("{\"Version\":1,\"Clips\":[{\"Start\":0,\"End\":5}]}",5);
            Assert(old.Version==2 && old.Clips[0].Speed==1,"version 1 project migration");
            var montage=old;
            File.Copy(source,Path.Combine(target,"piece.mp4"));
            File.Copy(Path.Combine(dir,"check.png"),Path.Combine(target,"logo.png"));
            File.Copy(Path.Combine(mixed,"mic.m4a"),Path.Combine(target,"music.m4a"));
            montage.Assets.Add(new Asset {Origin=5,Duration=5,File="piece.mp4",Name="第二段",Audio=true});
            montage.Clips.Clear();
            montage.Clips.Add(new Clip(6,8){Speed=2});
            montage.Clips.Add(new Clip(1,3){Speed=.5});
            montage.Clips.Add(new Clip(0,1));
            montage.Shape=3; montage.Margin=7;montage.Radius=6;montage.Theme=1;
            montage.Layers.Add(new Layer {Kind="image",File="logo.png",Label="图标",Start=1,End=2,X=.1,Y=.1});
            montage.Layers.Add(new Layer {Kind="video",File="piece.mp4",Label="摄像头",Start=1,End=3,Mirror=true});
            montage.Layers.Add(new Layer {Kind="audio",File="music.m4a",Label="配乐",Start=1,End=2.2,Volume=.5});
            montage.Layers.Add(new Layer {Kind="title",Label="DogSC",Start=1,End=1.8,TitleSize=118,TitleColor="#FFE29A"});
            montage.Layers.Add(new Layer {Kind="mask",Label="遮挡",Start=1,End=2,X=.4,Y=.1});
            montage.Layers.Add(new Layer {Kind="spot",Label="聚光",Start=2.2,End=2.8});
            montage.Captions.Add(new Caption {Text="剪辑验证\nWindows",Start=1,End=2});
            montage=Project.Load(Project.Json().Serialize(montage),5);
            Assert(montage.Duration==6 && Math.Abs(montage.Source(1.5)-1.25)<.001 && montage.Output(1.5)==2,"reorder and segment retiming");
            Load(video,montage);win.Left=-12000;Tab(4);Seek(1.6);Pump(680);Snapshot("canvas.png");
            MoveClip(1);Undo();Redo();Assert(project.Clips[1].Start==0,"move clip, undo and redo");
            Undo();Seek(1.6);Pump(250);montage=project;
            string full=Path.Combine(dir,"studio.mp4");
            video.Export(montage,full,false,false,CancellationToken.None,null);
            var composed=Media.Probe(full);
            Assert(composed.Audio && composed.Width==640 && composed.Height==640 && Math.Abs(composed.Duration-6)<.1,"square composition, rounded frame, overlay, mirror, privacy, title, spotlight and mix");
            Media.Run("-ss 1.6 -i studio.mp4 -frames:v 1 studio.png",dir);
            using(var frame=new System.Drawing.Bitmap(Path.Combine(dir,"studio.png"))) {
                var mask=frame.GetPixel(285,90);
                Assert(mask.R+mask.G+mask.B<32 && frame.GetPixel(74,74).G>90,"exported privacy and overlay pixel positions");
            }
            string song=Path.Combine(dir,"music-out.m4a");
            video.Export(montage,song,false,false,CancellationToken.None,null);
            Assert(Math.Abs(AudioDuration(song)-6)<.06,"mixed M4A duration");
            string fxDir=Directory.CreateDirectory(Path.Combine(dir,"效果")).FullName;
            Media.Run("-f lavfi -i color=c=white:s=320x180:r=30:d=2 -c:v libx264 -pix_fmt yuv420p plain.mp4",fxDir);
            var fxMedia=Media.Import(Path.Combine(fxDir,"plain.mp4"),fxDir,30,null);
            var fx=new Project{Fps=30,Vignette=85};
            fx.Clips.Add(new Clip(0,fxMedia.Duration));
            fx.Layers.Add(new Layer{Kind="title",Label="标题",Start=0,End=2,TitleSize=150,TitleColor="#FFCC33",TitleBg=35,TitleShadow=false,TitleAnim=1});
            fxMedia.Export(fx,Path.Combine(fxDir,"fx.mp4"),false,false,CancellationToken.None,null);
            Assert(Math.Abs(Media.Probe(Path.Combine(fxDir,"fx.mp4")).Duration-2)<.08,"vignette and styled animated title export");
            Assert(PointerShapes.Normalize("hand")=="hand" && PointerShapes.Normalize("unknown")=="arrow" && PointerShapes.Geometry("hand").Bounds.Width>0
                && PointerShapes.AssDrawing("ibeam",20).Contains("l"),"cursor shape geometry and ASS drawing");
            Media.Run("-ss 1 -i fx.mp4 -frames:v 1 fx.png",fxDir);
            using(var frame=new System.Drawing.Bitmap(Path.Combine(fxDir,"fx.png"))) {
                Func<int,int,int> lum=(x,y)=>{var px=frame.GetPixel(x,y);return (px.R+px.G+px.B)/3;};
                Assert(lum(2,2)<lum(160,20)-25 && lum(160,90)<240,"vignette corners and title styling pixels");
            string blurDir=Directory.CreateDirectory(Path.Combine(dir,"模糊")).FullName;
            Media.Run("-f lavfi -i \"color=c=white:s=320x240:r=30:d=1\" -vf \"drawbox=x=100:y=60:w=120:h=120:color=black:t=fill\" -c:v libx264 -pix_fmt yuv420p white.mp4",blurDir);
            var blurMedia=Media.Import(Path.Combine(blurDir,"white.mp4"),blurDir,30,null);
            var blurProject=new Project{Fps=30};
            blurProject.Clips.Add(new Clip(0,blurMedia.Duration));
            blurProject.Layers.Add(new Layer{Kind="blur",Label="局部模糊",Start=0,End=blurMedia.Duration,X=.1875,Y=.1667,Size=.625,Aspect=1,Blur=24});
            Load(blurMedia,blurProject); Seek(.45); Pump(250); Snapshot("blur-preview.png");
            var patch=(System.Windows.Controls.Border)((System.Windows.Controls.Border)elements[blurProject.Layers[0]]).Child;
            Assert(patch.Background is VisualBrush && patch.Effect is System.Windows.Media.Effects.BlurEffect,"local blur preview samples actual video");
            blurMedia.Export(blurProject,Path.Combine(blurDir,"blur.mp4"),false,false,CancellationToken.None,null);
            Media.Run("-ss 0.5 -i blur.mp4 -frames:v 1 blur.png",blurDir);
            using(var blurFrame=new System.Drawing.Bitmap(Path.Combine(blurDir,"blur.png"))) {
                Func<int,int,int> blurLum=(x,y)=>{var px=blurFrame.GetPixel(x,y);return (px.R+px.G+px.B)/3;};
                Assert(blurLum(95,120)<230 && blurLum(20,20)>240,"local blur privacy export pixels");
            }
            var mockProject=new Project{Fps=30,Mockup=1,Theme=4,Margin=8,Radius=2};
            mockProject.Clips.Add(new Clip(0,fxMedia.Duration));
            string mockPath=Path.Combine(fxDir,"mockup.mp4");
            fxMedia.Export(mockProject,mockPath,false,false,CancellationToken.None,null);
            Media.Run("-ss 1 -i mockup.mp4 -frames:v 1 mockup.png",fxDir);
            using(var mockFrame=new System.Drawing.Bitmap(Path.Combine(fxDir,"mockup.png"))) {
                var comp=new Composition(mockProject,fxMedia,false);
                Func<int,int,int> mLum=(x,y)=>{var px=mockFrame.GetPixel(x,y);return (px.R+px.G+px.B)/3;};
                Assert(mockFrame.Width==comp.W && mLum(comp.Frame.Left-3,comp.Frame.Top+comp.Frame.Height/2)<95,
                    "device mockup bezel export pixels");
            }
            using(var blue=new System.Drawing.Bitmap(90,90)) using(var g=System.Drawing.Graphics.FromImage(blue)) {
                g.Clear(System.Drawing.Color.FromArgb(40,90,220)); blue.Save(Path.Combine(fxDir,"blue.png"),System.Drawing.Imaging.ImageFormat.Png);
            }
            var chromeProject=new Project{Fps=30};
            chromeProject.Clips.Add(new Clip(0,fxMedia.Duration));
            chromeProject.Layers.Add(new Layer{Kind="image",File="blue.png",Label="卡片",Start=0,End=fxMedia.Duration,
                X=.25,Y=.2,Size=.3,Aspect=1,Shape=0,Outline=6,OutlineColor="#FF3030",LayerShadow=true});
            string chromePath=Path.Combine(fxDir,"chrome.mp4");
            fxMedia.Export(chromeProject,chromePath,false,false,CancellationToken.None,null);
            Media.Run("-ss 1 -i chrome.mp4 -frames:v 1 chrome.png",fxDir);
            using(var chromeFrame=new System.Drawing.Bitmap(Path.Combine(fxDir,"chrome.png"))) {
                var cBox=new Composition(chromeProject,fxMedia,false);
                var cr=cBox.Box(chromeProject.Layers[0]);
                var edge=chromeFrame.GetPixel(cr.Left+1,cr.Top+cr.Height/2);
                var below=chromeFrame.GetPixel(cr.Left+cr.Width/2,cr.Bottom+2);
                Assert(edge.R>180 && edge.G<150 && edge.B<150 && below.R<235,"layer outline and shadow export pixels");
            }
            var softProject=new Project{Fps=30,SoftFocus=100,IntroFade=true,Theme=4};
            softProject.Clips.Add(new Clip(0,blurMedia.Duration));
            string softPath=Path.Combine(blurDir,"soft.mp4");
            blurMedia.Export(softProject,softPath,false,false,CancellationToken.None,null);
            Media.Run("-ss 0.5 -i soft.mp4 -frames:v 1 soft.png",blurDir);
            using(var softFrame=new System.Drawing.Bitmap(Path.Combine(blurDir,"soft.png"))) {
                var edge=softFrame.GetPixel(96,120);
                Assert(edge.R<238,"soft focus depth-of-field blur pixels");
            }
            Media.Run("-ss 0.04 -i soft.mp4 -frames:v 1 intro0.png",blurDir);
            using(var introFrame=new System.Drawing.Bitmap(Path.Combine(blurDir,"intro0.png"))) {
                var px=introFrame.GetPixel(20,20);
                Assert((px.R+px.G+px.B)/3<160,"intro fade starts dark in export");
            }
            var fxSound=new Project{Fps=30,ClickSound=1,ZoomSound=1,SoundFxVolume=85};
            fxSound.Clips.Add(new Clip(0,fxMedia.Duration));
            fxSound.Clicks.Add(new Click{time=.5,kind="leftClick",location=new Location{x=.5,y=.5}});
            string fxSoundPath=Path.Combine(fxDir,"fx-sound.mp4");
            fxMedia.Export(fxSound,fxSoundPath,false,false,CancellationToken.None,null);
            var fxProbe=Media.Probe(fxSoundPath);
            Assert(fxProbe.Audio && Math.Abs(fxProbe.Duration-fxMedia.Duration)<.1,"operation and zoom sound effects export");
            }
            Media.Run("-f lavfi -i sine=frequency=550:duration=1 -af apad=pad_dur=1.6 -ar 16000 -ac 1 speech.wav",dir);
            var ranges=KeepRanges(old,SpeechIntervals(Path.Combine(dir,"speech.wav"),2.6));
            Assert(ranges.Count>0 && ranges[0].Length<1.3,"local silence detection");
            string spoken=Path.Combine(dir,"zh-test.wav");
            if(System.Speech.Recognition.SpeechRecognitionEngine.InstalledRecognizers().Any(x=>x.Culture.Name=="zh-CN")) {
                using(var synth=new System.Speech.Synthesis.SpeechSynthesizer()) {
                    var cn=synth.GetInstalledVoices().FirstOrDefault(x=>x.VoiceInfo.Culture.Name=="zh-CN");
                    if(cn!=null) {
                        synth.SelectVoice(cn.VoiceInfo.Name); synth.SetOutputToWaveFile(spoken);
                        synth.Speak("大家好，欢迎使用屏幕录制软件。现在我们开始测试语音识别。");
                        synth.SetOutputToNull();
                        var lines=Task.Run(()=>Dictate(spoken));
                        Assert(lines.Wait(15000) && lines.Result.Count>0 && lines.Result.All(x=>x.End>x.Start),"offline Mandarin recognition with a local synthetic voice");
                        File.AppendAllText(TestFile("test.log"),string.Join(" ",lines.Result.Select(x=>x.Text))+"\n");
                    }
                }
            }
            var legacy=Directory.CreateDirectory(Path.Combine(dir,"旧工程.dogscproject")).FullName;
            var pkg=Directory.CreateDirectory(Path.Combine(legacy,"media")).FullName;
            File.Copy(source,Path.Combine(pkg,"screen.mp4"));
            File.Copy(source,Path.Combine(pkg,"camera.mp4"));
            File.Copy(song,Path.Combine(pkg,"microphone.m4a"));
            var doc=Path.Combine(legacy,"project.json");
            File.WriteAllText(doc,@"{""app"":""dogsc-windows"",""schema"":1,""media"":{""screen"":{""frameRate"":30},""microphone"":{""duration"":4.5,""offset"":-0.2},""camera"":{""duration"":5,""offset"":0.1}},""markers"":[{""time"":2.5}],""timeline"":{""segments"":[{""sourceStart"":0,""sourceEnd"":2,""speed"":1},{""sourceStart"":3,""sourceEnd"":5,""speed"":2}]}}");
            File.WriteAllText(Path.Combine(pkg,"pointer.json"),@"{""events"":[{""time"":0,""kind"":""move"",""x"":0.1,""y"":0.2},{""time"":0.3,""kind"":""leftClick"",""x"":0.5,""y"":0.5}]}");
            string migrated=Directory.CreateDirectory(Path.Combine(dir,"新版副本")).FullName;
            Media oldMedia;var converted=Community.Import(doc,migrated,out oldMedia);
            converted=Project.Load(File.ReadAllText(Path.Combine(migrated,"edit.dogscwin")),oldMedia.Duration);
            Assert(converted.Pointer && converted.Clicks.Count==1 && converted.Marks.Count==1 && converted.Layers.Count==2 && converted.Duration==3 && converted.Layers[0].Offset==.2,"community project timeline, cursor, audio offset, markers and camera");
            converted.Layers.First(x=>x.Kind=="video").Shape=2;
            converted.Feedback=1;
            File.Copy(Path.Combine(dir,"check.png"),Path.Combine(migrated,"wall.png"));
            converted.Wallpaper="wall.png";
            converted.ExportHeight=1080; converted.ExportRate=60;
            Load(oldMedia,converted); win.Left=-12000; Tab(4); Seek(.4); Pump(450); Snapshot("pointer.png");
            string migratedVideo=Path.Combine(migrated,"export.mp4");
            oldMedia.Export(converted,migratedVideo,false,false,CancellationToken.None,null);
            var oldExport=Media.Probe(migratedVideo);
            Assert(oldExport.Width==1920 && oldExport.Height==1080 && oldExport.Rate==60 && Math.Abs(oldExport.Duration-3)<.06,"community 1080p60 export");
            Media.Run("-ss 0.4 -i export.mp4 -vf scale=768:432 -frames:v 1 cover.png",migrated);
            Media.Run("-ss 0.4 -i export.mp4 -vf crop=200:160:860:460 -frames:v 1 cursor.png",migrated);
            dragItem=project.Clips[0];dragFrom=0;dragEdge=1;dragX=0;dragDelta=-timeline.ActualWidth/6;
            FinishTrack(false); Assert(Math.Abs(project.Clips[0].End-1.5)<.001,"frame-snapped timeline edge trim");
            TestEditorInteractions(dir,video);
            File.AppendAllText(TestFile("test.log"),dir+"\n");
            int closed=0;
            win.Closed+=(s,e)=>closed++;
            quickWin.Closed+=(s,e)=>closed++;
            Setup(); quickWin.Close(); Pump(100);
            Assert(closed==2 && !Recording,"idle toolbar close shuts down both windows");
            return 0;
        }
    }
}
