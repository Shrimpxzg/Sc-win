using System;
using System.Linq;
using System.Windows.Controls;

namespace DogSC {
    sealed class ExportOptions {
        public const string NoAudio="没有可导出的声音，请取消静音或选择有声片段。";
        public static readonly int[] Heights={0,1080,1440,2160};
        public static readonly int[] Rates={0,30,60};

        public readonly double Duration;
        public readonly bool Sound;
        public ExportOptions(Project p,bool original,AutoZoom plan,double[] activity) {
            Duration=p.Duration;
            Sound=HasSound(p,original,plan,activity);
        }

        // Check routed, nonzero-gain sources without decoding or reading any media.
        public static bool HasSound(Project p,bool original,AutoZoom plan,double[] activity=null) {
            if(p.Mute) return false;
            if(p.Volume>0 && (original || p.Assets.Count>0)) {
                foreach(var clip in p.Clips)
                    if(p.PrimaryAudio(p.Find(clip.Start),original)) return true;
            }
            foreach(var layer in p.Layers) {
                if(!layer.Sound || layer.Hidden || layer.Volume<=0) continue;
                foreach(var clip in p.Clips)
                    if(layer.Start<clip.End && layer.End>clip.Start) return true;
            }
            if(p.SoundFxVolume<=0) return false;
            if(p.ClickSound>0 && p.Clicks.Any(c=>p.Output(c.time)>=0)) return true;
            if(p.ZoomSound<=0) return false;
            if(plan==null) plan=new AutoZoom(p,activity);
            double duration=p.Duration;
            return plan.Spans.Any(s=>s.Start>=0 && s.Start<duration);
        }

        public static string Size(double seconds,Composition canvas,int fps,bool hevc,bool sound) {
            // AAC targets 192 kb/s. CRF video varies with content; use a per-pixel estimate.
            double bits=sound?192000:0;
            if(canvas!=null) bits+=(double)canvas.W*canvas.H*fps*(hevc ? .07 : .1);
            double bytes=bits*seconds/8;
            if(bytes<1e6) return Math.Max(1,Math.Ceiling(bytes/1000))+" KB";
            if(bytes<1e9) return (bytes/1e6).ToString("0.0")+" MB";
            return (bytes/1e9).ToString("0.00")+" GB";
        }
    }

    partial class Studio {
        ExportOptions fullOptions,clipOptions;
        ExportOptions CurrentOptions { get { return exSegment?clipOptions:fullOptions; } }

        void ResetExportRange() {
            fullOptions=clipOptions=null;
            var check=Get<CheckBox>("ExSegment");
            check.IsEnabled=project.Clips.Count>1;
            if(project.Clips.Count<2) exSegment=false;
            check.IsChecked=exSegment;
        }

        void UpdateExportSummary() {
            if(CurrentOptions==null) {
                if(exSegment) clipOptions=new ExportOptions(project.ExportView(active),media.Audio,null,activityTimes);
                else fullOptions=new ExportOptions(project,media.Audio,camera,activityTimes);
            }
            var options=CurrentOptions;
            bool audioOnly=exCodec==2;
            int fps=exRate==0?project.Fps:ExportOptions.Rates[exRate];
            var canvas=audioOnly?null:new Composition(project,media,false,ExportOptions.Heights[exSize]);
            string format=audioOnly?"M4A":canvas.W+" × "+canvas.H+" · "+fps+" FPS";
            string audio=project.Mute?Loc.T("静音"):Loc.T(options.Sound?"音轨已启用":"无有效音源");
            bool blocked=audioOnly && !options.Sound;
            string size=blocked?"":"  ·  ≈ "+ExportOptions.Size(options.Duration,canvas,fps,exCodec==1,options.Sound);
            Text("ExSummary",ShortTime(options.Duration)+"  ·  "+format+"  ·  "+audio+size);
            Get<Button>("ExConfirm").IsEnabled=!blocked;
            ExportNote(blocked?Loc.T(ExportOptions.NoAudio):"");
        }

        void ExportNote(string message,string detail=null) {
            var note=Get<TextBlock>("ExportSub");
            if(note.Text==message && Equals(note.ToolTip,detail)) return;
            note.Text=message;
            note.ToolTip=detail;
            note.Visibility=message.Length>0?System.Windows.Visibility.Visible:System.Windows.Visibility.Collapsed;
        }
    }
}
