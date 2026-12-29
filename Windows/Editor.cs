using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;
using Path = System.IO.Path;

namespace DogSC {
    partial class Studio {
        Media media;
        Project project;
        AutoZoom camera;
        MediaElement player;
        Slider seek;
        Canvas timeline;
        Line head;
        readonly List<string> history = new List<string>();
        readonly Stack<string> redo=new Stack<string>();
        bool playing, syncing, dirty, shortcutOpen;
        string capturingAction;
        double[] activityTimes;
        double position;
        int active;
        string EditPath { get { return Path.Combine(Path.GetDirectoryName(media.PathName),"edit.dogscwin"); } }
        void BindEditor() {
            player=Get<MediaElement>("Player"); seek=Get<Slider>("Seek"); timeline=Get<Canvas>("Timeline");
            player.MediaOpened += (s,e) => { if (project!=null) Seek(position); };
            player.MediaFailed += (s,e) => Status("系统播放器无法预览这段视频。请检查 Windows 媒体功能。");
            player.MediaEnded += (s,e) => { if (playing) Advance(); };
            Get<Grid>("Viewport").SizeChanged += (s,e) => Preview();
            WaveformCache.Ready += () => {
                try {
                    win.Dispatcher.BeginInvoke(new Action(() => { if(project!=null) DrawTimeline(); }));
                } catch(Exception) {}
            };
            timeline.SizeChanged += (s,e) => DrawTimeline();
            var screen=Get<Grid>("Screen");
            screen.MouseLeftButtonDown += (s,e) => {
                if (project==null || e.ClickCount!=2) return;
                Pause();
                Point point=e.GetPosition(screen);
                if (project.Flip) point.X=screen.ActualWidth-point.X;
                var rect=camera.Frame(position,media.Width,media.Height);
                Remember();
                project.Follow=true;
                project.Clicks.Add(new Click { time=project.Source(Math.Min(position,Math.Max(0,project.Duration-1.0/project.Fps))),kind="leftClick",
                    location=new Location {x=(rect.Left+rect.Width*point.X/screen.ActualWidth)/media.Width,
                        y=(rect.Top+rect.Height*point.Y/screen.ActualHeight)/media.Height} });
                Update(); Status("已添加运镜焦点，在时间线上右击蓝线可删除。");
            };
            timeline.MouseRightButtonDown += (s,e) => {
                if (project==null || timeline.ActualWidth<=0) return;
                double laneY=e.GetPosition(timeline).Y;
                if (laneY<motionTop || laneY>motionTop+56) return;
                double x=e.GetPosition(timeline).X;
                Func<double,double> gap=t=>Math.Abs(t*timeline.ActualWidth/project.Duration-x);
                var closest=project.Clicks.Where(c=>project.Output(c.time)>=0).OrderBy(c=>gap(project.Output(c.time))).FirstOrDefault();
                double best=closest==null?double.MaxValue:gap(project.Output(closest.time));
                ZoomShot hitShot=null;
                foreach(var shot in project.Shots) {
                    double distance=Math.Min(gap(shot.Start),Math.Min(gap(shot.End),gap(shot.Start+(shot.End-shot.Start)/2)));
                    if(distance<best) { best=distance; hitShot=shot; closest=null; }
                }
                if (best>10) return;
                Pause(); Remember();
                if(hitShot!=null) {
                    project.Shots.Remove(hitShot);
                    if(selectedShot==hitShot) selectedShot=null;
                    Update(); Status("已移除手动运镜，可按 Ctrl + Z 撤销。");
                    return;
                }
                project.Clicks.Remove(closest);
                Update(); Status("已移除焦点，可按 Ctrl + Z 撤销。");
            };
            timeline.MouseLeftButtonDown += (s,e) => {
                if (HandleTrack(e)) return;
                if (e.GetPosition(timeline).Y>=30 && e.GetPosition(timeline).Y<=122) { selection=null; Tab(0); }
                Pause(); timeline.CaptureMouse();
                Seek(e.GetPosition(timeline).X/timeline.ActualWidth*project.Duration);
                if (e.ClickCount==2) ToggleMark();
            };
            timeline.MouseMove += (s,e) => {
                if (timeline.IsMouseCaptured && !DragTrack(e.GetPosition(timeline).X)) Seek(e.GetPosition(timeline).X/timeline.ActualWidth*project.Duration);
            };
            timeline.MouseLeftButtonUp += (s,e) => { FinishTrack(false); timeline.ReleaseMouseCapture(); };
            timeline.LostMouseCapture += (s,e)=> FinishTrack(true);
            seek.ValueChanged += (s,e) => { if (!syncing && project!=null) { Pause(); Seek(seek.Value); } };
            Clicked("Play",TogglePlay); Clicked("Split",()=>Cut("S")); Clicked("TrimStart",()=>Cut("Q"));
            Clicked("TrimEnd",()=>Cut("W")); Clicked("Remove",()=>Cut("D")); Clicked("Undo",Undo);
            Clicked("Mark",ToggleMark); Clicked("Save",()=>Save()); Clicked("Export",Export);
            Clicked("ImportSrt",ImportSrt); Clicked("SaveSrt",SaveSrt);
            Clicked("ExCancel",CloseExportDialog); Clicked("ExConfirm",ConfirmExport); Clicked("ExBrowse",BrowseExport);
            Clicked("Shortcut",()=>ToggleShortcuts()); Clicked("ShortcutClose",CloseShortcuts);
            Get<Border>("ShortcutDialog").MouseLeftButtonDown += (s,e) => { if(e.OriginalSource==s) CloseShortcuts(); };
            for(int i=0;i<3;i++) { int n=i; Clicked("ExCodec"+n,()=>SetCodec(n)); Clicked("ExRate"+n,()=>{ exRate=n; UpdateExportChips(); }); }
            for(int i=0;i<4;i++) { int n=i; Clicked("ExSize"+n,()=>{ exSize=n; UpdateExportChips(); }); }
            Get<CheckBox>("ExSegment").Click += (s,e) => { exSegment=Checked("ExSegment"); };
            Get<CheckBox>("ExHardware").Click += (s,e) => { exHardware=Checked("ExHardware"); };
            Get<CheckBox>("Follow").Click += (s,e) => { Remember(); project.Follow=Checked("Follow"); Update(); };
            var easing=Get<ComboBox>("Easing");
            easing.ItemsSource=new[]{"线性","二次方缓动","三次方缓动","五次平滑","弹簧"};
            easing.SelectedIndex=4;
            easing.SelectionChanged += (s,e) => {
                if(syncing || project==null || easing.SelectedIndex<0) return;
                Remember(); project.Easing=easing.SelectedIndex; Update();
            };
            Action<string,Action<double>> bindTime=(name,set)=>{
                var slider=Get<Slider>(name);
                bool begun=false;
                slider.PreviewMouseLeftButtonDown += (s,e) => begun=false;
                slider.ValueChanged += (s,e) => {
                    if(syncing || project==null) return;
                    if(!begun) { Remember(); begun=true; }
                    set(e.NewValue); Update();
                };
                slider.LostMouseCapture += (s,e) => { begun=false; };
            };
            bindTime("EnterTime",v=>project.ZoomEnter=v);
            bindTime("ExitTime",v=>project.ZoomExit=v);
            Get<Slider>("Zoom").ValueChanged += (s,e) => {
                if (!syncing && project!=null) { Remember(); project.Zoom=e.NewValue; Update(); }
            };
            win.PreviewKeyDown += (s,e) => {
                if (project==null || busy || settingsOpen) return;
                if(capturingAction!=null) {
                    Key captured=e.Key==Key.System?e.SystemKey:e.Key;
                    bool modifierOnly=captured==Key.LeftCtrl || captured==Key.RightCtrl || captured==Key.LeftAlt || captured==Key.RightAlt
                        || captured==Key.LeftShift || captured==Key.RightShift || captured==Key.LWin || captured==Key.RWin;
                    if(captured==Key.Escape && Keyboard.Modifiers==ModifierKeys.None) {
                        capturingAction=null; SetShortcutTip("已取消修改。点击按键可继续修改。"); BuildShortcutList();
                    } else if(!modifierOnly) {
                        string combo=CaptureCombo(e);
                        if(combo==null) SetShortcutTip("该按键用于固定操作，请换一个组合键。");
                        else {
                            string action=capturingAction; string old=ShortcutCombo(action);
                            capturingAction=null; AssignShortcut(action,combo,old); BuildShortcutList();
                        }
                    }
                    e.Handled=true; return;
                }
                if(cropMode) {
                    if(e.Key==Key.Enter) { ApplyCrop(); e.Handled=true; }
                    else if(e.Key==Key.Escape) { CancelCrop(); e.Handled=true; }
                    else e.Handled=true;
                    return;
                }
                if(voice!=null) { if(e.Key==Key.Space || e.Key==Key.Escape) StopVoice(); e.Handled=true; return; }
                if (Keyboard.FocusedElement is TextBox) return;
                if(shortcutOpen) { if(e.Key==Key.Escape || e.Key==Key.F1) { CloseShortcuts(); e.Handled=true; } return; }
                if(e.Key==Key.F1) { ToggleShortcuts(); e.Handled=true; return; }
                if(e.Key==Key.Escape && dragItem!=null) {FinishTrack(true); timeline.ReleaseMouseCapture(); e.Handled=true; return;}
                if (e.Key==Key.Escape && focused) { FocusView(); e.Handled=true; return; }
                if (exportDialog) { if(e.Key==Key.Escape) CloseExportDialog(); return; }
                if(HandleShortcut(e)) { e.Handled=true; return; }
                if (Keyboard.Modifiers==ModifierKeys.Control) {
                    if (e.Key==Key.Z) Undo();
                    else if (e.Key==Key.Y) Redo();
                    else if (e.Key==Key.D) MoveClip(0);
                    else if (e.Key==Key.C) { clipboardClip=project.Clips[active]; Status("已复制当前片段。"); }
                    else if (e.Key==Key.V && clipboardClip!=null) {
                        Pause();Remember();position=project.Offset(active+1);
                        project.Clips.Insert(active+1,new Clip(clipboardClip.Start,clipboardClip.End){Speed=clipboardClip.Speed});
                        Update();
                    }
                    else return;
                } else if (Keyboard.Modifiers==ModifierKeys.None) {
                    switch (e.Key) {
                        case Key.Space: TogglePlay(); break;
                        case Key.Left: case Key.Right: Pause(); Seek(position+(e.Key==Key.Left?-1.0:1.0)/project.Fps); break;
                        case Key.Delete: Cut("D"); break;
                        case Key.Up: Pause(); Seek(project.Offset(Math.Max(0,active-1))); break;
                        case Key.Down: Pause(); Seek(project.Offset(active+1)); break;
                        default: return;
                    }
                } else return;
                e.Handled=true;
            };
        }

        void Load(Media source,Project edit) {
            Pause(); if(cropMode) ExitCrop(); clipboardClip=null; player.Close();
            media=source; project=edit; history.Clear(); redo.Clear(); tab=edit.Captions.Count>0?2:0; selection=null; chosen=null;
            if(focused) FocusView();
            Visible("Library",true); dirty=false; position=0; active=0;
            Text("Title",new DirectoryInfo(Path.GetDirectoryName(media.PathName)).Name);
            pointers=new PointerTrack(Folder);
            activityTimes=pointers.MoveTimes();
            Layout(true); LoadFilmstrip();
            player.Source = new Uri(media.PathName);
            player.Play(); player.Pause();
            Update();
            Status("空格  播放 / 暂停      ← →  逐帧      双击时间线添加或移除标记      Ctrl + E  导出");
        }
        void Update() {
            syncing=true;
            camera=new AutoZoom(project,activityTimes);
            Get<CheckBox>("Follow").IsChecked=project.Follow;
            player.IsMuted=project.Mute;
            Get<Slider>("Zoom").Value=project.Zoom;
            Get<Slider>("Zoom").IsEnabled=project.Follow;
            Get<ComboBox>("Easing").SelectedIndex=project.Easing;
            Get<Slider>("EnterTime").Value=project.ZoomEnter;
            Get<Slider>("ExitTime").Value=project.ZoomExit;
            Text("EnterValue",project.ZoomEnter.ToString("0.00")+" s");
            Text("ExitValue",project.ZoomExit.ToString("0.00")+" s");
            Text("Factor",project.Zoom.ToString("0.0")+" ×");
            Text("ClickCount","保留 "+project.Clicks.Count(x=>project.Output(x.time)>=0)+" 次点击  ·  "+project.Clips.Count+" 个片段");
            Text("SubInfo",project.Captions.Count==0 ? "导入的字幕会烧录到成片" : "已添加 "+project.Captions.Count+" 条字幕");
            Get<Button>("SaveSrt").IsEnabled=project.Captions.Count>0;
            Get<Button>("Undo").IsEnabled=history.Count>0;
            Get<Button>("Redo").IsEnabled=redo.Count>0;
            Get<Button>("Remove").IsEnabled=project.Clips.Count>1;
            seek.Maximum=project.Duration;
            Text("SaveState",Loc.T(dirty?"未保存 · Ctrl+S":"已保存"));
            syncing=false;
            BuildLayers(); Seek(position); DrawTimeline(); Panels();
        }
        void Remember() {
            redo.Clear(); history.Add(Project.Json().Serialize(project));
            Get<Button>("Undo").IsEnabled=true; Get<Button>("Redo").IsEnabled=false;
            if (history.Count>50) history.RemoveAt(0);
            dirty=true;
            Text("SaveState",Loc.T("未保存 · Ctrl+S"));
        }
        void Undo() {
            if (history.Count==0) return;
            Pause();
            redo.Push(Project.Json().Serialize(project)); selection=null; chosen=null;
            project=Project.Load(history.Last(),media.Duration);
            history.RemoveAt(history.Count-1);
            dirty=true;
            Text("SaveState",Loc.T("未保存 · Ctrl+S"));
            Update(); Status("已撤销上一步。");
        }
        bool Save() {
            if (project==null) return true;
            if (!dirty) { Status("工程已保存  "+EditPath); return true; }
            try {
                project.Save(EditPath);
                dirty=false;
                Text("SaveState",Loc.T("已保存"));
                Status("已保存  "+EditPath);
                return true;
            } catch (Exception e) { Error(e); return false; }
        }
        void Cut(string key) {
            Pause();
            double saved = position;
            double offset=project.Offset(active);
            var copy=project.Clone();
            if (!copy.Cut(position,key)) { Status("请在片段内部选择切点，并至少保留一个片段。"); return; }
            Remember(); project=copy;
            position=key=="Q" || key=="D" ? offset : key=="S"?copy.Offset(active+1):Math.Min(saved,copy.Duration);
            Update(); Status("已更新剪辑，原始录屏保留在工程内。");
        }
        void ToggleMark() {
            double t=project.Source(position);
            Remember();
            int index=project.Marks.FindIndex(x=>Math.Abs(x-t)<.12);
            if (index>=0) project.Marks.RemoveAt(index);
            else project.Marks.Add(t);
            Update();
        }
        void Pause() {
            if (playing) player.Pause();
            foreach(var item in elements.Values.OfType<MediaElement>()) item.Pause();
            running.Clear();
            playing=false; SetPlayGlyph(false);
        }
        void SetPlayGlyph(bool on) {
            var b=Get<Button>("Play");
            b.Content=Ui.Icon(on?"pause":"play",on?17:16,"#1D1D1F");
            b.ToolTip=on?"暂停  空格":"播放  空格";
        }
        void TogglePlay() {
            if (playing) { Pause(); return; }
            if (position >= project.Duration-.001) Seek(0);
            playing=true; player.Play(); Preview(); SetPlayGlyph(true);
        }
        void Seek(double t) {
            position=Math.Max(0,Math.Min(t,project.Duration));
            var clip=project.Clips[project.Index(position)];
            var asset=project.Find(clip.Start);
            var file=asset==null ? media.PathName : Path.Combine(Path.GetDirectoryName(media.PathName),asset.File);
            if(player.Source==null || player.Source.LocalPath!=file) {
                player.Source=new Uri(file); player.Play(); if(!playing) player.Pause();
            }
            player.SpeedRatio=clip.Speed;
            player.Position=TimeSpan.FromSeconds(Math.Max(0,Math.Min(project.Source(position),clip.End-.001)-(asset==null?0:asset.Origin)));
            syncTracks=true;
            Display();
        }
        void Advance() {
            if(active+1<project.Clips.Count) { Seek(project.Offset(active+1)); player.Play(); }
            else if(Checked("Loop") && voice==null) { Seek(0); player.Play(); }
            else { Pause(); Seek(project.Duration); if(voice!=null) StopVoice(); }
        }
        void Tick() {
            var clip=project.Clips[active];
            var asset=project.Find(clip.Start);
            double src=player.Position.TotalSeconds+(asset==null?0:asset.Origin);
            if (src>=clip.End-.001) { Advance(); return; }
            position=project.Offset(active)+Math.Max(0,clip.At(src));
            Display();
        }
        void Display() {
            int index=project.Index(position);
            if (active!=index) { active=index; DrawTimeline(); if(tab==0 && selection==null) Panels(); }
            syncing=true; seek.Value=position; syncing=false;
            Text("Clock",ShortTime(position)+" / "+ShortTime(project.Duration));
            if(playing && head!=null) {
                var scroller=Get<ScrollViewer>("TimeScroll");double px=timeline.ActualWidth*position/project.Duration;
                if(px<scroller.HorizontalOffset || px>scroller.HorizontalOffset+scroller.ViewportWidth) scroller.ScrollToHorizontalOffset(Math.Max(0,px-40));
            }
            if (head!=null) {
                double hx=Math.Max(1,Math.Min(timeline.ActualWidth-1,timeline.ActualWidth*position/project.Duration));
                head.X1=head.X2=hx;
                if(headKnob!=null) Canvas.SetLeft(headKnob,hx-6);
            }
            Preview();
        }
        Line AddLine(double x,double y1,double y2,Brush stroke,double thickness) {
            var line=new Line { X1=x,X2=x,Y1=y1,Y2=y2,Stroke=stroke,StrokeThickness=thickness };
            timeline.Children.Add(line);
            return line;
        }

        void ImportSrt() {
            Pause();
            var dialog=new OpenFileDialog { Filter="字幕文件 |*.srt" };
            if (dialog.ShowDialog(win)!=true) return;
            var subs=project.ParseSrt(File.ReadAllText(dialog.FileName));
            Remember(); project.Captions=subs; Update();
        }
        void SaveSrt() {
            var dialog=new SaveFileDialog { Filter="字幕文件 |*.srt",FileName="字幕.srt" };
            if (dialog.ShowDialog(win)==true && dialog.FileName.EndsWith(".srt",StringComparison.OrdinalIgnoreCase))
                File.WriteAllText(dialog.FileName,project.Srt());
        }
        string CacheKey(Project p,int codec,int size,int rate) {
            var info=new FileInfo(media.PathName);
            string source=info.FullName+"|"+info.Length+"|"+info.LastWriteTimeUtc.Ticks+"|check:"+Project.Json().Serialize(p.Clips)+"|cap:"+Project.Json().Serialize(p.Captions);
            string full=Project.Json().Serialize(p)+"|"+codec+"|"+size+"|"+rate+"|"+source;
            using(var sha=System.Security.Cryptography.SHA256.Create()) {
                byte[] hash=sha.ComputeHash(Encoding.UTF8.GetBytes(full));
                return BitConverter.ToString(hash).Replace("-","").ToLowerInvariant();
            }
        }
        void Export() { Export(false); }
        void Export(bool segment) {
            if (busy || !Save()) return;
            Pause();
            exSegment=segment;
            ShowExportDialog();
        }
        int exCodec, exSize, exRate;
        bool exSegment, exHardware, exportDialog;
        void ShowExportDialog() {
            exportDialog=true;
            var check=Get<CheckBox>("ExSegment");
            check.IsChecked=exSegment;
            check.IsEnabled=project.Clips.Count>1;
            if(project.Clips.Count<2) { exSegment=false; check.IsChecked=false; }
            string ext=exCodec==2?".m4a":".mp4";
            string dir=Path.GetDirectoryName(media.PathName);
            string name="DogSC-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+ext;
            Get<TextBox>("ExportPath").Text=Path.Combine(dir,name);
            UpdateExportChips();
            Visible("ExportDialog",true);
        }
        void CloseExportDialog() {
            exportDialog=false; Visible("ExportDialog",false);
        }
        bool HandleShortcut(KeyEventArgs e) {
            foreach (string action in DefaultShortcuts.Keys) {
                if (!MatchesShortcut(e, action)) continue;
                switch (action) {
                    case "save": Save(); break;
                    case "export": Export(); break;
                    case "exportSegment": Export(true); break;
                    case "open": Open(); break;
                    case "assist": Tab(5); break;
                    case "split": Cut("S"); break;
                    case "trimStart": Cut("Q"); break;
                    case "trimEnd": Cut("W"); break;
                    case "remove": Cut("D"); break;
                    case "mark": ToggleMark(); break;
                    case "resetZoom": Get<Slider>("TimeZoom").Value=1; break;
                    default: return false;
                }
                return true;
            }
            return false;
        }
        void BuildShortcutList() {
            var list=Get<Grid>("ShortcutList");
            list.Children.Clear();
            var left=new List<object[]> {
                new object[]{"split","在播放头分割当前片段"}, new object[]{"trimStart","裁掉开头到播放头"},
                new object[]{"trimEnd","裁掉结尾到播放头"}, new object[]{"remove","删除当前片段"},
                new object[]{"mark","添加 / 移除标记"}, new object[]{"resetZoom","时间轴缩放复位"},
                new object[]{null,"空格","播放 / 暂停"}, new object[]{null,"← / →","逐帧移动"},
                new object[]{null,"↑ / ↓","上一段 / 下一段"}, new object[]{null,"双击预览","添加手动运镜焦点"},
                new object[]{null,"右击运镜块","移除对应焦点"}
            };
            var right=new List<object[]> {
                new object[]{"save","保存工程"}, new object[]{"export","导出成片"},
                new object[]{"exportSegment","导出当前片段"}, new object[]{"open","打开工程或视频"},
                new object[]{"assist","打开剪辑助手"}, new object[]{null,"Delete","删除当前片段"},
                new object[]{null,"Esc","取消拖动 / 退出专注预览"}, new object[]{null,"Ctrl + Z","撤销"},
                new object[]{null,"Ctrl + Y","重做"}, new object[]{null,"Ctrl + D","复制片段"},
                new object[]{null,"Ctrl + C / V","复制 / 粘贴片段"}, new object[]{null,"Ctrl + Alt + R","录制中停止"},
                new object[]{null,"Ctrl + Alt + M","录制中标记"}
            };
            for(int column=0;column<2;column++) {
                var stack=new StackPanel { Margin=new Thickness(column==0?0:14,0,column==0?14:0,0) };
                foreach(var entry in (column==0?left:right)) {
                    var row=new DockPanel { Margin=new Thickness(0,0,0,7) };
                    string action=entry[0] as string;
                    if(action!=null) {
                        string label=entry[1] as string;
                        var key=new Button {
                            Style=(Style)win.FindResource("Chip"), Height=28, MinWidth=84, Padding=new Thickness(10,0,10,0),
                            FontSize=11.5, HorizontalAlignment=HorizontalAlignment.Left, ToolTip="点击修改快捷键",
                            Content=PrettyCombo(ShortcutCombo(action))
                        };
                        key.Click += (s,e)=>{ capturingAction=action; SetShortcutTip("正在修改「"+label+"」：请按下新的快捷键，Esc 取消。"); };
                        DockPanel.SetDock(key,Dock.Left); row.Children.Add(key);
                        row.Children.Add(new TextBlock { Text=Loc.T(label), FontSize=12, Foreground=Ui.Brush("#55565B"), Margin=new Thickness(10,0,0,0), VerticalAlignment=VerticalAlignment.Center, TextWrapping=TextWrapping.Wrap });
                    } else {
                        var key=new Border { Background=Ui.Brush("#F6F6F4"), CornerRadius=new CornerRadius(7), Padding=new Thickness(8,3,8,3), MinWidth=84, HorizontalAlignment=HorizontalAlignment.Left };
                        key.Child=new TextBlock { Text=Loc.T(entry[1] as string), FontSize=11.5, FontWeight=FontWeights.SemiBold, Foreground=Ui.Brush("#1D1D1F"), HorizontalAlignment=HorizontalAlignment.Center };
                        DockPanel.SetDock(key,Dock.Left); row.Children.Add(key);
                        row.Children.Add(new TextBlock { Text=Loc.T(entry[2] as string), FontSize=12, Foreground=Ui.Brush("#55565B"), Margin=new Thickness(10,0,0,0), VerticalAlignment=VerticalAlignment.Center, TextWrapping=TextWrapping.Wrap });
                    }
                    stack.Children.Add(row);
                }
                Grid.SetColumn(stack,column);
                list.Children.Add(stack);
            }
        }
        void ToggleShortcuts() {
            if(project==null) return;
            shortcutOpen=!shortcutOpen;
            if(shortcutOpen) { CloseExportDialog(); capturingAction=null; BuildShortcutList(); SetShortcutTip("点击按键即可修改常用快捷键；按 F1 关闭面板。"); }
            Visible("ShortcutDialog",shortcutOpen);
        }
        void CloseShortcuts() {
            shortcutOpen=false; capturingAction=null; Visible("ShortcutDialog",false);
        }
        void SetCodec(int codec) {
            if(codec==exCodec) return;
            string oldExt=exCodec==2?".m4a":".mp4", newExt=codec==2?".m4a":".mp4";
            exCodec=codec;
            var box=Get<TextBox>("ExportPath");
            if(box.Text.EndsWith(oldExt,StringComparison.OrdinalIgnoreCase)) box.Text=box.Text.Substring(0,box.Text.Length-oldExt.Length)+newExt;
            UpdateExportChips();
        }
        void Chip(Button button,bool on) {
            button.Style=(Style)win.FindResource(on?"ChipOn":"Chip");
        }
        void UpdateExportChips() {
            Chip(Get<Button>("ExCodec0"),exCodec==0); Chip(Get<Button>("ExCodec1"),exCodec==1); Chip(Get<Button>("ExCodec2"),exCodec==2);
            Chip(Get<Button>("ExSize0"),exSize==0); Chip(Get<Button>("ExSize1"),exSize==1); Chip(Get<Button>("ExSize2"),exSize==2); Chip(Get<Button>("ExSize3"),exSize==3);
            Chip(Get<Button>("ExRate0"),exRate==0); Chip(Get<Button>("ExRate1"),exRate==1); Chip(Get<Button>("ExRate2"),exRate==2);
            bool video=exCodec!=2;
            for(int i=0;i<4;i++) Get<Button>("ExSize"+i).IsEnabled=video;
            for(int i=0;i<3;i++) Get<Button>("ExRate"+i).IsEnabled=video;
            Get<CheckBox>("ExHardware").IsEnabled=video;
        }
        void BrowseExport() {
            bool sound=exCodec==2;
            string ext=sound?".m4a":".mp4";
            var dialog=new SaveFileDialog { Filter=sound?"M4A 音频|*.m4a":"MP4 视频|*.mp4",DefaultExt=ext,FileName=Path.GetFileName(Get<TextBox>("ExportPath").Text) };
            string dir=Path.GetDirectoryName(Get<TextBox>("ExportPath").Text);
            if(Directory.Exists(dir)) dialog.InitialDirectory=dir;
            if(dialog.ShowDialog(win)==true) Get<TextBox>("ExportPath").Text=dialog.FileName;
        }
        async void ConfirmExport() {
            if(busy) return;
            string path=Get<TextBox>("ExportPath").Text.Trim();
            if(path.Length==0) { Status("请填写导出文件路径。"); return; }
            bool sound=exCodec==2;
            string ext=sound?".m4a":".mp4";
            try {
                string full=Path.GetFullPath(path);
                if(!full.EndsWith(ext,StringComparison.OrdinalIgnoreCase)) full+=ext;
                path=full;
            } catch(Exception) { Status("导出路径无效，请重新选择。"); return; }
            if(Path.GetFileName(path).Equals("screen.mp4",StringComparison.OrdinalIgnoreCase)
                || project.Layers.Any(l=>l.File!=null && Path.GetFileName(path).Equals(l.File,StringComparison.OrdinalIgnoreCase))
                || project.Assets.Any(a=>Path.GetFileName(path).Equals(a.File,StringComparison.OrdinalIgnoreCase))) {
                Status("请选择其他导出文件名，避免覆盖工程素材。"); return;
            }
            if(File.Exists(path) && MessageBox.Show(win,"目标文件已存在，要覆盖吗？","DogSC",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes) return;
            bool hevc=exCodec==1;
            var exportProject=project.Clone();
            if(exSegment) exportProject.Clips=new List<Clip>{exportProject.Clips[active]};
            exportProject.ExportHeight=new[]{0,1080,1440,2160}[exSize];
            exportProject.ExportRate=new[]{0,30,60}[exRate];
            CloseExportDialog();
            string cachePath=null;
            if(settingsData!=null && settingsData.ExportCache && !exSegment && !sound) {
                try {
                    string key=CacheKey(exportProject,exCodec,exSize,exRate);
                    cachePath=Path.Combine(AppSettings.Folder,"RenderCache",key+".mp4");
                    if(File.Exists(cachePath)) {
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        File.Copy(cachePath,path,true);
                        Status("已复用缓存成片  "+path);
                        return;
                    }
                } catch(Exception) { cachePath=null; }
            }
            export=new CancellationTokenSource();
            Wait("正在导出…");
            try {
                var progress=new Progress<double>(time=>{
                    if (export==null) return;
                    double pct=Math.Min(100,time*100/exportProject.Duration);
                    Get<ProgressBar>("Progress").Value=pct;
                    Text("Message","正在导出   "+pct.ToString("0")+"%");
                });
                bool hardware=exHardware && !sound;
                await Task.Run(()=>media.Export(exportProject,path,hevc,false,hardware,export.Token,((IProgress<double>)progress).Report));
                if(cachePath!=null) {
                    try {
                        Directory.CreateDirectory(Path.GetDirectoryName(cachePath));
                        File.Copy(path,cachePath,true);
                    } catch(Exception) { }
                }
                Status("导出完成  "+path);
            } catch (OperationCanceledException) { Status("已取消导出。"); }
            catch (Exception e) { Error(e); }
            finally { export.Dispose(); export=null; Wait(null); }
        }
    }
}
