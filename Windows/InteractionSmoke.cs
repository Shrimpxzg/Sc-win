using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace DogSC {
    partial class Studio {
        void Press(string name) { Get<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
        ContextMenu OpenInputMenu(string name) {
            var button=Get<Button>(name);
            button.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Right){RoutedEvent=Mouse.MouseUpEvent});
            for(int i=0;i<50 && button.ContextMenu!=null && button.ContextMenu.Items.Count<2;i++) Pump(20);
            return button.ContextMenu;
        }
        void TestInputs() {
            var original=enumerateInputs; var preview=createPreview;
            var devices=InputDevice.ParseCameras("\"USB Camera\" (video)\nAlternative name \"cam-a\"\n\"USB Camera\" (video)\nAlternative name \"cam-b\"\n\"Mic\" (audio)\nAlternative name \"mic\"");
            Assert(devices.Count==2 && devices[1].Id=="cam-b" && devices[0].Name!=devices[1].Name,"same-name cameras have distinct DirectShow paths");
            enumerateInputs=c=>c?devices:new List<InputDevice>{new InputDevice{Name="系统默认麦克风"},new InputDevice{Name="USB 麦克风",Id="mic-b"}};
            string opened=null;
            createPreview=(device,beauty)=>{
                opened=device.Id;
                return new CameraPreviewWindow(device,beauty,Media.Tool("ffmpeg","-v error -re -f lavfi -i color=c=blue:s=320x180:r=12 -t 6 -f image2pipe -vcodec mjpeg -threads 1 pipe:1",AppDomain.CurrentDomain.BaseDirectory));
            };
            var menu=OpenInputMenu("QuickMic");
            Assert(menu!=null && menu.IsOpen && menu.Items.Count==2 && ((MenuItem)menu.Items[0]).IsChecked,"right-click microphone shows checked device menu");
            ((MenuItem)menu.Items[1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); menu.IsOpen=false; Pump(50);
            Assert(Checked("Mic") && AppSettings.Load().MicId=="mic-b","choosing microphone enables and persists endpoint");
            Press("QuickMic");
            menu=OpenInputMenu("QuickCam");
            ((MenuItem)menu.Items[1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); menu.IsOpen=false;
            Pump(440);
            var first=cameraPreview;
            Assert(first!=null && first.IsVisible && opened=="cam-b" && AppSettings.Load().CameraId==opened && selectedCamera.Id==opened,
                "right-click camera selects exact preview and recording device");
            var image=(Image)((Grid)first.Content).Children[0];
            for(int i=0;i<40 && image.Source==null;i++) Pump(50);
            Assert(image.Source!=null,"synthetic camera preview decodes live MJPEG");
            menu=OpenInputMenu("QuickCam");
            Assert(((MenuItem)menu.Items[1]).IsChecked,"reopening camera menu checks current device");
            ((MenuItem)menu.Items[0]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); menu.IsOpen=false; Pump(100);
            Assert(!first.IsVisible && opened=="cam-a" && cameraPreview.IsVisible,"camera change replaces preview");
            Press("QuickCam");
            Assert(cameraPreview==null && Get<ComboBox>("CameraMode").SelectedIndex==0,"left-click camera off closes preview");
            Press("CamPreview");
            for(int k=0;k<50 && cameraPreview==null;k++) Pump(20);
            Assert(cameraPreview!=null && Get<ComboBox>("CameraMode").SelectedIndex==0,"standalone preview leaves camera recording disabled");
            Press("CamPreview");
            Layout(false); Pump(60);
            Press("CameraDevice"); menu=Get<Button>("CameraDevice").ContextMenu;
            for(int i=0;i<50 && menu.Items.Count<2;i++) Pump(20);
            Assert(menu.IsOpen && menu.Items.Count==2 && ((MenuItem)menu.Items[0]).IsChecked,"camera device menu accessible with recording off");
            menu.IsOpen=false; Compact(); quickWin.Left=-12000;
            enumerateInputs=c=>new List<InputDevice>{devices[1]};
            menu=OpenInputMenu("QuickCam");
            Assert(menu.Items.Count==2 && !((MenuItem)menu.Items[0]).IsEnabled && !((MenuItem)menu.Items[1]).IsChecked,"disconnected camera is not silently replaced");
            menu.IsOpen=false;
            enumerateInputs=original; createPreview=preview;
            settingsData.CameraId=settingsData.CameraName=settingsData.MicId=settingsData.MicName=null; SaveInputs();
        }
        void TestExportOptions(string dir) {
            var saved=project; int clip=active, codec=exCodec, size=exSize, rate=exRate;
            bool segment=exSegment;
            try {
                project=new Project{Mute=true,Shape=2,Volume=0};
                project.Clips.Add(new Clip(0,1));
                project.Clips.Add(new Clip(1,3){Speed=2});
                active=1; exCodec=2; exSegment=false;
                ShowExportDialog();
                var path=Get<TextBox>("ExportPath");
                path.Text=System.IO.Path.Combine(dir,"mute.m4a");
                ConfirmExport();
                Assert(exportDialog && !busy && !Get<Button>("ExConfirm").IsEnabled,"mute blocks M4A including Enter");
                project.Mute=false;
                Assert(!ExportOptions.HasSound(project,true,null),"zero main volume excludes the original audio stream");
                project.Layers.Add(new Layer{Kind="audio",File="voice.m4a",Start=0,End=1,Volume=1});
                ShowExportDialog();
                var summary=Get<TextBlock>("ExSummary");
                Assert(Get<Button>("ExConfirm").IsEnabled && summary.Text.Contains("00:02"),"full export counts a retained audio layer and clip speed");
                var part=Get<CheckBox>("ExSegment");
                part.IsChecked=true; part.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                Assert(!Get<Button>("ExConfirm").IsEnabled && summary.Text.Contains("00:01"),"segment excludes audio touching only its boundary");
                Press("ExCodec0"); Press("ExSize1"); Press("ExRate1");
                string first=summary.Text;
                Press("ExRate2");
                Assert(Get<Button>("ExConfirm").IsEnabled && first.Contains("1080 × 1920") && first!=summary.Text &&
                    project.ExportHeight==0 && project.ExportRate==0,"portrait output and estimate follow options without editing project");
                project.Shots.Add(new ZoomShot{Start=.8,End=1.5});
                project.ZoomSound=1;
                var snapshot=project.ExportCopy(1);
                snapshot.Clips[0].Speed=1;
                Assert(snapshot.Shots.Single().Start==0 && snapshot.Shots[0].End==.5 &&
                    ExportOptions.HasSound(snapshot,false,null) && project.Clips[1].Speed==2 && project.Shots[0].Start==.8,
                    "clipped zoom effect is audible without mutating the source project");
            } finally {
                CloseExportDialog(); project=saved; active=clip; exCodec=codec; exSize=size; exRate=rate; exSegment=segment;
            }
        }
        void TestEditorInteractions(string dir,Media video) {
            string oldRoot=root;
            root=System.IO.Directory.CreateDirectory(System.IO.Path.Combine(dir,"项目库")).FullName;
            var folder=System.IO.Directory.CreateDirectory(System.IO.Path.Combine(root,"样片")).FullName;
            string file=System.IO.Path.Combine(folder,"screen.mp4");
            System.IO.File.Copy(video.PathName,file);
            var edit=new Project{Follow=false};
            edit.Clips.Add(new Clip(0,2)); edit.Clips.Add(new Clip(2,5));
            edit.Marks.Add(.65);
            Load(Media.Probe(file),edit); Pump(200);
            Remember(); project.DisplayName="first"; Pump(300);
            ScheduleSave(); project.DisplayName="latest"; Pump(300);
            Assert(dirty && !System.IO.File.Exists(EditPath),"autosave waits for 500 ms of inactivity");
            for(int k=0;k<60 && dirty;k++) Pump(50);
            Assert(!dirty && Project.Load(System.IO.File.ReadAllText(EditPath),5).DisplayName=="latest","autosave persists newest edit without manual save");
            Undo();
            for(int k=0;k<60 && dirty;k++) Pump(50);
            Assert(!dirty && string.IsNullOrEmpty(Project.Load(System.IO.File.ReadAllText(EditPath),5).DisplayName),"undo schedules autosave");
            Redo(); AutoSave();
            Remember(); project.DisplayName="manual";
            Assert(Save(),"manual save joins outstanding autosave"); Pump(80);
            Assert(!dirty && Project.Load(System.IO.File.ReadAllText(EditPath),5).DisplayName=="manual","late autosave cannot replace manual save");
            using(var locked=System.IO.File.Open(EditPath,System.IO.FileMode.Open,System.IO.FileAccess.Read,System.IO.FileShare.Read)) {
                Remember(); project.DisplayName="retry"; AutoSave();
                for(int k=0;k<60 && pendingWrite!=null;k++) Pump(50);
                Assert(dirty && Get<TextBlock>("SaveState").Text.Contains("失败"),"locked project reports failed autosave and remains dirty");
            }
            Assert(Save() && Project.Load(System.IO.File.ReadAllText(EditPath),5).DisplayName=="retry","manual retry after unlocking persists edits");
            bool protectedOpen=false,protectedRoot=false;
            var priorRecycle=recycleFolder;
            string recycledPath=null;
            recycleFolder=(directory,owner)=>recycledPath=directory;
            try { RecycleProject(root,folder); } catch(System.IO.IOException) { protectedOpen=true; }
            try { RecycleProject(dir,folder); } catch(System.IO.IOException) { protectedRoot=true; }
            Assert(protectedOpen && protectedRoot && recycledPath==null,"library guards open project and directories outside save root");
            recycleFolder=priorRecycle;
            Press("Next"); Assert(Math.Abs(position-.65)<.001,"next edit stops at marker");
            Press("Next"); Press("Prev"); Assert(Math.Abs(position-.65)<.001,"previous edit from split returns to marker");
            var flag=timeline.Children.OfType<System.Windows.Shapes.Path>().First(x=>x.ToolTip!=null);
            flag.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Right){RoutedEvent=Mouse.MouseDownEvent});
            Assert(project.Marks.Count==0 && project.Clips.Count==2,"right-click removes only marker");
            Undo();
            project.Clicks.Add(new Click{time=.5,kind="leftClick",location=new Location{x=.3,y=.4}});
            project.Follow=true; Update();
            SelectMotion(camera.Spans.Single()); Press("Remove");
            Assert(camera.Spans.Count==0 && project.Clicks.Single().SkipZoom && project.Clips.Count==2,"remove automatic motion keeps click and both video clips");
            project.Follow=false; Update();
            Tab(2); AddCaption(); Press("Remove");
            Assert(project.Captions.Count==0 && project.Clips.Count==2,"delete selected subtitle retains main clips");
            Tab(0); AddGraphic("mask","test"); Press("Remove");
            Assert(project.Layers.Count==0 && project.Clips.Count==2,"delete selected overlay retains main clips");
            Seek(.25); AddZoomShot(.3,.65);
            Assert(project.Shots.Single().X==.3 && project.Shots.Single().Y==.65 && !project.Follow && project.Clicks.Count==1,"manual focus does not inject a click or enable automatic follow");
            Press("Remove");
            Seek(2.25); Press("AddZoomShot");
            Assert(camera.Spans.Count==1 && camera.Spans[0].Manual,"manual motion works with automatic follow disabled");
            var scale=props.Children.OfType<Slider>().First(x=>x.Minimum==1 && x.Maximum==3);
            scale.Value=2;
            Assert(camera.Frame(3,640,360).Width==320,"motion inspector updates sampled preview immediately");
            dragMotion=camera.Spans[0]; dragEdge=0; dragX=0;
            DragMotion(timeline.ActualWidth*.1); FinishMotion(false);
            var part=project.ExportCopy(1);
            Assert(Math.Abs(part.Shots[0].Start-.75)<.001 && Math.Abs(project.Shots[0].Start-2.75)<.001,
                "motion drag and segment-local export timing");
            Press("Remove");
            Assert(project.Clips.Count==2 && project.Shots.Count==0,"delete selected motion retains main clips");
            Undo(); Assert(project.Shots.Count==1,"undo restores removed motion");
            var extended=new Project();
            extended.Clips.Add(new Clip(0,5){Speed=.5});
            extended.Shots.Add(new ZoomShot{Start=7,End=9});
            Assert(Project.Load(Project.Json().Serialize(extended),5).Shots.Single().Start==7,"retimed motion reload uses output duration");
            AssignShortcut("split","Q","S");
            Assert(ShortcutCombo("split")=="Q" && ShortcutCombo("trimStart")=="S","shortcut collision swaps both actions");
            AssignShortcut("split","S","Q");
            win.Dispatcher.BeginInvoke(new Action(()=>{
                var dialog=Application.Current.Windows.OfType<Window>().First(w=>w.Title=="修改项目名称");
                var panel=(StackPanel)dialog.Content;
                ((TextBox)panel.Children[0]).Text="测试名称";
                ((Button)panel.Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }),DispatcherPriority.ApplicationIdle);
            RenameProject();
            Assert(Project.Load(System.IO.File.ReadAllText(EditPath),5).DisplayName=="测试名称" && System.IO.File.Exists(file),"rename saved without moving footage");
            Setup(); quickWin.Left=-12000;
            var priorConfirm=confirmRecycle;
            recycleFolder=(target,owner)=>recycledPath=target;
            confirmRecycle=(owner,message)=>false;
            bool cancelled=false,removed=false;
            win.Dispatcher.BeginInvoke(new Action(()=>{
                var dialog=Application.Current.Windows.OfType<Window>().First(w=>w.Title=="项目库");
                try {
                    var cards=(WrapPanel)((ScrollViewer)((DockPanel)dialog.Content).Children[1]).Content;
                    for(int k=0;k<80 && cards.Children.Count==0;k++) Pump(25);
                    var row=(MenuItem)((Button)cards.Children[0]).ContextMenu.Items[1];
                    row.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    cancelled=cards.Children.Count==1 && recycledPath==null;
                    confirmRecycle=(owner,message)=>true;
                    row.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    removed=cards.Children.Count==0 && recycledPath==folder;
                } finally { dialog.Close(); }
            }),DispatcherPriority.ApplicationIdle);
            Press("QuickOpen");
            confirmRecycle=priorConfirm; recycleFolder=priorRecycle;
            Assert(cancelled && removed && System.IO.File.Exists(file),"project menu cancel and simulated recycle refresh only selected card");
            bool hasCover=false;
            win.Dispatcher.BeginInvoke(new Action(()=>{
                var dialog=Application.Current.Windows.OfType<Window>().First(w=>w.Title=="项目库");
                try {
                    var cards=(WrapPanel)((ScrollViewer)((DockPanel)dialog.Content).Children[1]).Content;
                    for(int k=0;k<100 && !hasCover;k++) {
                        Pump(50);
                        if(cards.Children.Count==0) continue;
                        var stack=(StackPanel)((Button)cards.Children[0]).Content;
                        hasCover=((Image)((Border)stack.Children[0]).Child).Source!=null;
                    }
                    Snapshot(dialog,"library.png");
                    if(cards.Children.Count>0) ((Button)cards.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                } finally { if(dialog.IsVisible) dialog.Close(); }
            }),DispatcherPriority.ApplicationIdle);
            Press("QuickOpen");
            for(int k=0;k<120 && busy;k++) Pump(50);
            Assert(hasCover && project!=null && project.DisplayName=="测试名称","project library loads cover and opens selected project");
            root=oldRoot;
            TestExportOptions(dir);
            Seek(3); Press("Export");
            Get<TextBox>("ExportPath").Text=""; Press("ExConfirm");
            Assert(exportDialog && !busy && Get<TextBlock>("ExportSub").Text.Contains("路径"),"invalid output path reported inside export dialog");
            string path=System.IO.Path.Combine(dir,"dialog.mp4");
            Get<TextBox>("ExportPath").Text=path;
            Get<CheckBox>("ExSegment").IsChecked=true; Get<CheckBox>("ExSegment").RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Press("ExConfirm"); Press("Cancel");
            for(int k=0;k<120 && busy;k++) Pump(50);
            Assert(!busy && exportDialog && Checked("ExSegment") && Get<TextBox>("ExportPath").Text==path &&
                !System.IO.File.Exists(path),"cancelling restores export options without publishing");
            string invalid=System.IO.Path.Combine(dir,"absent","dialog.mp4");
            Get<TextBox>("ExportPath").Text=invalid; Press("ExConfirm");
            for(int k=0;k<120 && busy;k++) Pump(50);
            Assert(!busy && exportDialog && Checked("ExSegment") && Get<TextBox>("ExportPath").Text==invalid &&
                Get<TextBlock>("ExportSub").Text.Length>0,"failed export keeps the path and range for retry");
            Get<TextBox>("ExportPath").Text=path;
            var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(100)};
            bool completed=false;
            timer.Tick+=(s,e)=>{
                var dialog=Application.Current.Windows.OfType<Window>().FirstOrDefault(w=>w.Title=="导出完成");
                if(dialog==null) return;
                timer.Stop(); completed=((TextBlock)((StackPanel)dialog.Content).Children[0]).Text.Contains("00:");
                var actions=(StackPanel)((StackPanel)dialog.Content).Children[2];
                ((Button)actions.Children[2]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            };
            timer.Start(); Press("ExConfirm");
            for(int k=0;k<240 && busy;k++) Pump(100);
            timer.Stop();
            Assert(completed && !busy && Math.Abs(Media.Probe(path).Duration-3)<.1,"export confirmation renders current clip and offers completion actions");
        }
        void TestPicker(CaptureArea area) {
            var saved=windowSources;
            int count=0, previews=0;
            windowSources=()=>{ count++; return new List<CaptureArea>{area}; };
            bool refreshed=false;
            win.Dispatcher.BeginInvoke(new Action(()=>{
                var picker=Application.Current.Windows.OfType<WindowPicker>().Single();
                try {
                    var body=(DockPanel)picker.Content;
                    var refresh=(Button)((DockPanel)body.Children[0]).Children[0];
                    var cards=(WrapPanel)((ScrollViewer)body.Children[1]).Content;
                    for(int j=0;j<2;j++) {
                        for(int i=0;i<80 && (!refresh.IsEnabled || cards.Children.Count==0);i++) Pump(25);
                        Pump(100);
                        if(j==0) refresh.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    }
                    refreshed=count==2 && cards.Children.Count==1;
                    previews=picker.PreviewCount;
                    ((Button)cards.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                } finally { if(picker.IsVisible) picker.Close(); }
            }),DispatcherPriority.ApplicationIdle);
            Press("QuickWindow");
            Assert(refreshed && Get<ComboBox>("Sources").SelectedItem==area,"window picker refresh and card selection route to capture source");
            Assert(previews==1,"DWM accepted the live test-window preview");
            windowSources=saved;
        }
    }
}
