using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace DogSC {
    partial class Studio {
        Action<string> capturePart;
        Media firstSource;
        Project firstEdit;
        string recordingWarning="";
        bool Recording {get{return recorder!=null || firstEdit!=null;}}
        void Hold() {
            if(busy || !Recording) return;
            if(recorder!=null) { FinishPart(true); return; }
            try {
                var dir=Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(firstSource.PathName),"take-"+Guid.NewGuid().ToString("N").Substring(0,8)));
                capturePart(dir.FullName); Text("BarStatus","正在录制");
                Ui.SetIcon(Get<Button>("Hold"),"pause",18,"#1D1D1F"); Get<Button>("Hold").ToolTip="暂停录制";
                Get<Button>("AddMark").IsEnabled=true;
            } catch(Exception ex) {
                if(recorder!=null) recorder.Dispose();
                recorder=null; Error(ex);
            }
        }
        void Stop() { FinishPart(false); }
        bool stopRequested;
        void RequestStop() {
            if(stopRequested) return;
            stopRequested=true;
            if(!busy) win.Dispatcher.BeginInvoke(new Action(Stop));
        }
        // Pausing closes video, WASAPI and mouse capture. Resuming creates a new source.
        void JoinTake(Media source,Project take) {
            if(firstEdit==null) {firstSource=source;firstEdit=take;return;}
            if(source.Width!=firstSource.Width || source.Height!=firstSource.Height)
                throw new IOException("恢复录制时画面尺寸发生变化，后段已单独保存。");
            string dir=Path.GetDirectoryName(firstSource.PathName);
            var next=firstEdit.Clone();
            double at=next.Extent(firstSource.Duration);
            string name=NewAsset(".mp4");
            File.Move(source.PathName,Path.Combine(dir,name));
            next.Assets.Add(new Asset {Name="续录 "+(next.Assets.Count+1),File=name,Duration=source.Duration,Origin=at,
                Audio=source.Audio,HasPointer=take.Pointer,SeparateAudio=take.SeparateAudio});
            next.Clips.Add(new Clip(at,at+source.Duration));
            foreach(var l in take.Layers) {
                var newName=NewAsset(Path.GetExtension(l.File));
                File.Move(Path.Combine(Path.GetDirectoryName(source.PathName),l.File),Path.Combine(dir,newName));
                l.File=newName;l.Start+=at;l.End+=at;next.Layers.Add(l);
            }
            foreach(var click in take.Clicks) {click.time+=at;next.Clicks.Add(click);}
            PointerTrack.Append(dir,Path.GetDirectoryName(source.PathName),at);
            next.Marks.AddRange(take.Marks.Select(t=>t+at));
            next.Save(Path.Combine(dir,"edit.dogscwin"));
            firstEdit=next;
        }
        async void FinishPart(bool pause) {
            if(busy || !Recording) return;
            bool closing=stopRequested;
            var current=recorder;
            Get<Button>("Discard").IsEnabled=false;
            Wait("正在保存录屏…");
            Visible("Busy",false);
            Get<Button>("Stop").IsEnabled=Get<Button>("Hold").IsEnabled=Get<Button>("AddMark").IsEnabled=false;
            Text("RecTime","正在保存…"); Text("BarStatus","");
            try {
                if(current!=null) {
                    current.EndInput();
                    await Task.Run(()=>{
                        var source=current.Finish();
                        JoinTake(source,current.Edit);
                    });
                    recordingWarning+=current.Warning;
                }
            } catch(Exception ex) { recordingWarning+=ex.Message; pause=false; }
            finally {
                if(current!=null) current.Dispose();
                recorder=null;
                if(stopRequested) { closing=true; pause=false; stopRequested=false; }
                Get<Button>("Discard").IsEnabled=true;
                Get<Button>("Stop").IsEnabled=Get<Button>("Hold").IsEnabled=true;
                Get<Button>("AddMark").IsEnabled=!pause;
                Wait(null);
            }
            if(pause && firstEdit!=null) {
                Text("RecTime",ShortTime(firstEdit.Duration)); Text("BarStatus","已暂停");
                Ui.SetIcon(Get<Button>("Hold"),"play",18,"#1D1D1F"); Get<Button>("Hold").ToolTip="继续录制";
                return;
            }
            var src=firstSource;var p=firstEdit;
            firstSource=null;firstEdit=null;capturePart=null;
            Ui.SetIcon(Get<Button>("Hold"),"pause",18,"#1D1D1F"); Get<Button>("Hold").ToolTip="暂停录制";
            Bar(false);
            string warning=recordingWarning.Trim(); recordingWarning="";
            bool discard=discardRequested; discardRequested=false;
            if(discard && src!=null && warning.Length==0) {
                try {
                    RecycleProject(root,Path.GetDirectoryName(src.PathName));
                    Compact(); return;
                } catch(Exception ex) { warning="放弃失败，已保留工程。"+ex.Message; }
            }
            if(closing && src!=null && warning.Length==0) Load(src,p);
            else ShowFinished(src,p,warning);
        }
    }
}
