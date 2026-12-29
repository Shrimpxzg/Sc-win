using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows.Controls;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using System.Speech.Recognition;
using Microsoft.Win32;

namespace DogSC {
    partial class Studio {
        string NewAsset(string ext) { return "asset-"+Guid.NewGuid().ToString("N").Substring(0,14)+ext; }
        async void ImportTrack(string kind,string file) {
            if(busy) return;
            Pause();
            if(file==null) {
                var open=new OpenFileDialog {Filter=kind=="audio"?"音频|*.aac;*.mp3;*.wav;*.m4a;*.flac;*.ogg":
                    kind=="main"?"视频或录屏工程|*.mp4;*.mov;*.avi;*.mkv;*.webm;edit.dogscwin":
                    "图片或视频|*.png;*.jpg;*.jpeg;*.bmp;*.webp;*.mp4;*.mov;*.avi;*.mkv;*.webm"};
                if(open.ShowDialog(win)!=true) return;
                file=open.FileName;
                if(Path.GetExtension(file)==".dogscwin") file=Path.Combine(Path.GetDirectoryName(file),"screen.mp4");
            }
            bool picture=kind=="overlay" && Regex.IsMatch(file,@"\.(png|jpe?g|bmp|webp)$",RegexOptions.IgnoreCase);
            string name=NewAsset(picture?".png":kind=="audio"?".m4a":".mp4");
            string path=Path.Combine(Folder,name);
            double start=kind=="main"?0:project.Source(position);
            if(kind!="main" && position>=project.Duration-.001) { Status("请先定位到片尾之前。");return; }
            Wait("正在准备工程素材…");
            try {
                var folder=Folder;
                double length=project.Extent(media.Duration)-start;
                double aspect=1;
                Media source=null;
                await Task.Run(()=>{
                    string args="-protocol_whitelist file -i "+Media.Q(file)+" ";
                    if(kind=="audio") {
                        Media.Run(args+"-vn -ac 2 -ar 48000 -c:a aac -b:a 192k "+Media.Q(path),folder);
                        length=Math.Min(length,AudioDuration(path));
                    } else if(picture) {
                        Media.Run(args+"-frames:v 1 -update 1 "+Media.Q(path),folder);
                        using(var image=System.Drawing.Image.FromFile(path)) aspect=image.Width/(double)image.Height;
                        length=Math.Min(length,5);
                    } else {
                        string size=media.Width+":"+media.Height;
                        string fit=kind=="main"? "scale="+size+":force_original_aspect_ratio=decrease,pad="+size+":(ow-iw)/2:(oh-ih)/2":"pad=ceil(iw/2)*2:ceil(ih/2)*2";
                        Media.Run(args+"-vf \""+fit+",setsar=1,fps="+project.Fps+"\" -c:v libx264 -crf 17 -threads 4 -preset veryfast -pix_fmt yuv420p "+
                            (kind=="main"?"-c:a aac -ac 2 -ar 48000":"-an")+" "+Media.Q(path),folder);
                        source=Media.Probe(path);
                        length=Math.Min(length,source.Duration); aspect=source.Width/(double)source.Height;
                    }
                });
                Remember();
                if(kind=="main") {
                    double at=project.Extent(media.Duration);
                    project.Assets.Add(new Asset {File=name,Name=Path.GetFileNameWithoutExtension(file),Origin=at,Duration=source.Duration,Audio=source.Audio});
                    position=project.Duration;
                    project.Clips.Add(new Clip(at,at+source.Duration));
                    selection=null; tab=0; LoadFilmstrip();
                } else {
                    selection=new Layer {File=name,Kind=picture?"image":kind=="audio"?"audio":"video",Start=start,End=start+length,Aspect=aspect,
                        Label=Path.GetFileNameWithoutExtension(file),Volume=kind=="audio"?.35:1};
                    tab=selection.Sound?3:0;
                    project.Layers.Add(selection);
                }
                Update(); Status("已复制到工程，原始文件可独立保留。");
            } catch(Exception e) { Error(e); }
            finally { Wait(null); }
        }
        static double AudioDuration(string file) {
            var info=Media.Tool("ffprobe","-v error -show_entries format=duration -of csv=p=0 "+Media.Q(file),Path.GetDirectoryName(file));
            info.RedirectStandardOutput=true;
            using(var p=Process.Start(info)) {
                string text=p.StandardOutput.ReadToEnd();p.WaitForExit();
                return double.Parse(text,System.Globalization.CultureInfo.InvariantCulture);
            }
        }
        Sound voice;
        Stopwatch voiceTime;
        double voiceStart;
        void ToggleVoice() {
            if(voice!=null) { StopVoice(); return; }
            if(busy || project==null) return;
            Pause();
            if(position>project.Duration-.15) Seek(0);
            if(project.Clips.Any(c=>c.Speed!=1)) {Status("请在调整片段速度前补录旁白。");return;}
            try {
                voiceStart=position;
                voiceTime=new Stopwatch();
                voice=new Sound(false,Folder,voiceTime,NewAsset(".wav"),settingsData.MicId);
                voiceTime.Start(); Ui.SetIcon(Get<Button>("Voice"),"stop",17,"#D9463B"); Get<Button>("Voice").ToolTip="停止旁白";
                Status("正在录制麦克风，按空格停止并添加旁白。"); TogglePlay();
            } catch(Exception e) {Error(e);}
        }
        void StopVoice() {
            if(voice==null) return;
            var input=voice;voice=null;voiceTime.Stop();Pause();
            Ui.SetIcon(Get<Button>("Voice"),"mic",17,"#55565B"); Get<Button>("Voice").ToolTip="从播放头补录旁白";
            try {
                input.Dispose();
                if(input.Error!=null) throw input.Error;
                double seconds=Math.Min(AudioDuration(input.FileName),project.Duration-voiceStart);
                if(seconds<.1) {Status("旁白太短，请重试。");return;}
                Remember();
                double offset=0;
                foreach(var c in project.Clips) {
                    double a=Math.Max(offset,voiceStart),b=Math.Min(offset+c.Length,voiceStart+seconds);
                    if(b>a) {
                        selection=new Layer {File=Path.GetFileName(input.FileName),Kind="audio",Label="旁白",Start=c.Start+a-offset,End=c.Start+b-offset,Offset=a-voiceStart};
                        project.Layers.Add(selection);
                    }
                    offset+=c.Length;
                }
                tab=3;position=voiceStart;Update();Status("已添加旁白。");
            } catch(Exception e) { Error(e); }
            finally {Preview();}
        }

        string whisperExe="",whisperModel="";
        List<Caption> Dictate(string path) {
            if(!string.IsNullOrEmpty(whisperExe) && File.Exists(whisperExe) && !string.IsNullOrEmpty(whisperModel) && File.Exists(whisperModel))
                return DictateWhisper(path);
            var engine=SpeechRecognitionEngine.InstalledRecognizers().OrderByDescending(x=>x.Culture.Name=="zh-CN").FirstOrDefault();
            if(engine==null) throw new IOException("请先安装 Windows 桌面语音识别语言包，或导入 SRT。");
            var result=new List<Caption>();
            using(var recognizer=new SpeechRecognitionEngine(engine)) {
                recognizer.LoadGrammar(new DictationGrammar());
                recognizer.SetInputToWaveFile(path);
                using(var done=new ManualResetEvent(false)) {
                    Exception fault=null;
                    recognizer.SpeechRecognized+=(s,e)=>{
                        var r=e.Result;
                        if(r.Audio!=null && !string.IsNullOrWhiteSpace(r.Text)) result.Add(new Caption {
                            Start=r.Audio.AudioPosition.TotalSeconds,End=(r.Audio.AudioPosition+r.Audio.Duration).TotalSeconds,Text=r.Text });
                    };
                    recognizer.RecognizeCompleted+=(s,e)=>{fault=e.Error;done.Set();};
                    recognizer.RecognizeAsync(RecognizeMode.Multiple);
                    done.WaitOne();
                    if(fault!=null) throw fault;
                }
            }
            return result;
        }
        List<Caption> DictateWhisper(string wav) {
            string dir=Path.GetDirectoryName(wav),prefix=Path.Combine(dir,"whisper");
            var info=new ProcessStartInfo(whisperExe,"-m "+Media.Q(whisperModel)+" -f "+Media.Q(wav)+" -l zh -osrt -of "+Media.Q(prefix)) {
                WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=true
            };
            using(var child=Process.Start(info)) {
                string error=child.StandardError.ReadToEnd();
                child.WaitForExit();
                string srt=prefix+".srt";
                if(child.ExitCode!=0 || !File.Exists(srt)) throw new IOException("Whisper 识别失败\n"+error);
                string data=File.ReadAllText(srt);
                var parser=new Project(); parser.Fps=30;
                parser.Clips.Add(new Clip(0,Math.Max(1,AudioDuration(wav))));
                return parser.ParseSrt(data);
            }
        }
        static List<Clip> SpeechIntervals(string wav,double duration) {
            var info=Media.Tool("ffmpeg","-nostdin -hide_banner -i "+Media.Q(wav)+" -af silencedetect=noise=-38dB:d=0.75 -f null NUL",Path.GetDirectoryName(wav));
            string log;
            using(var p=Process.Start(info)) {log=p.StandardError.ReadToEnd();p.WaitForExit(); if(p.ExitCode!=0) throw new IOException(log);}
            var keep=new List<Clip>(); double at=0;
            foreach(Match m in Regex.Matches(log,@"silence_(start|end):\s*([0-9.]+)")) {
                double v=double.Parse(m.Groups[2].Value,System.Globalization.CultureInfo.InvariantCulture);
                if(m.Groups[1].Value=="start") {
                    if(v-at>.08) keep.Add(new Clip(at,Math.Min(duration,v+.14)));
                    at=duration;
                } else at=Math.Max(0,v-.14);
            }
            if(duration-at>.15) keep.Add(new Clip(at,duration));
            return keep;
        }
        static List<Clip> KeepRanges(Project p,List<Clip> ranges) {
            var result=new List<Clip>();
            double offset=0;
            foreach(var c in p.Clips) {
                foreach(var r in ranges) {
                    double a=Math.Max(r.Start,offset),b=Math.Min(r.End,offset+c.Length);
                    if(b<=a) continue;
                    double start=Math.Max(c.Start,Math.Round((c.Start+(a-offset)*c.Speed)*p.Fps)/p.Fps);
                    double end=Math.Min(c.End,Math.Round((c.Start+(b-offset)*c.Speed)*p.Fps)/p.Fps);
                    if(end>start) result.Add(new Clip(start,end){Speed=c.Speed});
                }
                offset+=c.Length;
            }
            return result;
        }
        async void Analyze(bool speech) {
            if(busy || project==null) return;
            Pause();
            if(!project.HasAudio(media.Audio)) {Status("请先添加原声或旁白，并取消全片静音。");return;}
            Wait(speech?"正在本机识别语音…":"正在分析长停顿…");
            string temp=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"DogSC-"+Guid.NewGuid().ToString("N"))).FullName;
            try {
                var edit=project.Clone();
                string audio=Path.Combine(temp,"mix.m4a"),wav=Path.Combine(temp,"speech.wav");
                List<Caption> captions=null; List<Clip> cuts=null;
                await Task.Run(()=>{
                    media.Export(edit,audio,false,false,CancellationToken.None,null);
                    Media.Run("-i mix.m4a -ar 16000 -ac 1 -c:a pcm_s16le speech.wav",temp);
                    if(speech) captions=edit.MapCaptions(true,Dictate(wav)).ToList();
                    else cuts=KeepRanges(edit,SpeechIntervals(wav,edit.Duration));
                });
                if(speech) {
                    if(captions.Count==0) {Status("未识别到人声，已保留原字幕。");return;}
                    Remember();project.Captions=captions;chosen=null;tab=2;Status("识别完成，请逐句校对。");
                } else {
                    double removed=project.Duration-cuts.Sum(x=>x.Length);
                    if(cuts.Count==0 || removed<.1) {Status("没有检测到可用的停顿剪辑点。");return;}
                    Remember();project.Clips=cuts;position=0;
                    Status("已剪去 "+removed.ToString("0.00")+" 秒停顿，可用 Ctrl + Z 还原。");
                }
                Update();
            } catch(Exception e) {Error(e);}
            finally {Wait(null);System.IO.Directory.Delete(temp,true);}
        }
    }
}
