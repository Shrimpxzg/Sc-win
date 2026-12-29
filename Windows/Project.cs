using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace DogSC {
    public class Clip {
        public double Start, End;
        public double Speed = 1;
        public double Length { get { return (End - Start)/Speed; } }
        public double At(double source) { return (source-Start)/Speed; }
        public double Source(double local) { return Start+Math.Max(0,Math.Min(Length,local))*Speed; }
        public bool Contains(double source) { return source>=Start && source<End; }
        public Clip() {}
        public Clip(double a, double b) { Start = a; End = b; }
    }

    // Same coordinates and field names as RecorderCore/ZoomAnimation.swift.
    public class Location { public double x, y; }
    public class Click {
        public double time;
        public Location location;
        public string kind;
        public bool SkipZoom;
        public string[] modifiers = new string[0];
        public bool Valid() {
            return time >= 0 && location != null && location.x >= 0 && location.x <= 1 &&
                location.y >= 0 && location.y <= 1 && (kind == "leftClick" || kind == "rightClick");
        }
    }
    public class Caption : Clip { public string Text; }

    public class Asset {
        public string File, Name;
        public double Origin, Duration;
        public bool Audio, HasPointer, SeparateAudio;
        public static bool Safe(string file) {
            return file != null && Regex.IsMatch(file,@"^[a-zA-Z0-9_-]+\.(mp4|png|m4a|wav)$");
        }
    }
    public class Layer : Clip {
        public string Kind, File, Label;
        public double X=.68, Y=.65, Size=.28, Aspect=1.77778, Volume=1, Offset;
        public bool Hidden, Mirror;
        public int Shape;
        public double TitleSize=100, TitleBg;
        public string TitleColor="#FFFFFF";
        public bool TitleShadow=true;
        public int TitleAnim;
        public double Blur=18;
        public double Outline;
        public string OutlineColor="#FFFFFF";
        public bool LayerShadow;
        public bool Sound { get { return Kind=="audio"; } }
        public bool Valid() {
            return (Kind=="mask" || Kind=="title" || Kind=="spot" || Kind=="blur" || ((Sound || Kind=="video" || Kind=="image") && Asset.Safe(File)))
                && Start>=0 && End>Start && Offset>=0 && X>=0 && X<=1 && Y>=0 && Y<=1 &&
                Shape>=0 && Shape<=3 && Size>=.03 && Size<=1 && Aspect>=.01 && Aspect<=100 && Volume>=0 && Volume<=2 && Label!=null;
        }
    }

    public class ZoomShot {
        public double Start, End, X=.5, Y=.5, Scale=1.6, Enter=.5, Exit=.5;
        public int Easing=4;
        internal ZoomShot InRange(double offset,double length) {
            double start=Math.Max(0,Start-offset),end=Math.Min(length,End-offset);
            if(end-start<=.01) return null;
            var copy=(ZoomShot)MemberwiseClone();
            copy.Start=start; copy.End=end;
            return copy;
        }
        public bool Valid() {
            return Start>=0 && End>Start+.01 && End-Start<=60 && X>=0 && X<=1 && Y>=0 && Y<=1 && Scale>=1 && Scale<=3
                && Enter>=.05 && Enter<=2 && Exit>=.05 && Exit<=2 && Easing>=0 && Easing<=4;
        }
    }

    public class Project {
        public List<Asset> Assets = new List<Asset>();
        public List<Layer> Layers = new List<Layer>();
        public int Shape, Theme;
        public string Wallpaper;
        public double Margin, Radius, Volume=1, CaptionSize=4.4, CaptionBottom=6, CaptionOpacity=78;
        public double Vignette;
        public double CropX, CropY, CropW = 1, CropH = 1;
        public int CropW_Pixels(int width) { return Math.Max(2, Math.Min(width, 2 * (int)Math.Round(width * CropW / 2))); }
        public int CropH_Pixels(int height) { return Math.Max(2, Math.Min(height, 2 * (int)Math.Round(height * CropH / 2))); }
        public int CropX_Pixels(int width, int cropWidth) { return Math.Max(0, Math.Min(width - cropWidth, 2 * (int)Math.Round(width * CropX / 2))); }
        public int CropY_Pixels(int height, int cropHeight) { return Math.Max(0, Math.Min(height - cropHeight, 2 * (int)Math.Round(height * CropY / 2))); }
        public string DisplayName;
        public string PointerStyle;
        public double IdleDelay=1.2, ClickOpacity=.9, ClickScale=1;
        public bool Shadow=true, Bilingual=true, Flip, Pointer, Smooth=true, HideIdle;
        public double PointerSize=1.25, PointerDelay;
        public int Feedback=1;
        public int ExportHeight,ExportRate;
        public int Mockup, ClickSound, ZoomSound;
        public double SoundFxVolume=60;
        public double SoftFocus;
        public bool IntroFade;
        public Asset Find(double time) {
            int lo=0,hi=Assets.Count;
            while(lo<hi) {
                int mid=lo+(hi-lo)/2;
                if(Assets[mid].Origin<=time+.0000001) lo=mid+1; else hi=mid;
            }
            return lo==0?null:Assets[lo-1];
        }
        public double Extent(double duration) { return Assets.Count==0 ? duration : Assets.Last().Origin+Assets.Last().Duration; }
        // The fallback mix in a recording belongs to its source, not to the whole timeline.
        public bool SeparateAudio;
        public bool PrimaryAudio(Asset asset,bool original) {
            return Volume>0 && (asset==null ? original && !SeparateAudio : asset.Audio && !asset.SeparateAudio);
        }
        public bool HasAudio(bool original) { return !Mute && (original || Assets.Any(a=>a.Audio) || Layers.Any(x=>x.Sound && !x.Hidden)); }
        public Project Clone() { return Json().Deserialize<Project>(Json().Serialize(this)); }
        public int Version = 2;
        public int Fps = 30;
        public double Zoom = 1.6;
        public int Easing = 4;
        public double ZoomEnter = .7, ZoomExit = .7;
        public bool Follow = true;
        public bool Mute;
        public List<Clip> Clips = new List<Clip>();
        public List<double> Marks = new List<double>();
        public List<Click> Clicks = new List<Click>();
        public List<ZoomShot> Shots = new List<ZoomShot>();
        public List<Caption> Captions = new List<Caption>();
        public double Duration { get { return Offset(Clips.Count); } }

        public static JavaScriptSerializer Json() { return new JavaScriptSerializer { MaxJsonLength = 32000000 }; }
        public static Project Load(string data, double duration) {
            var p = Json().Deserialize<Project>(data);
            if (p != null) {
                if (p.ZoomEnter <= 0) p.ZoomEnter = .7;
                if (p.ZoomExit <= 0) p.ZoomExit = .7;
                if (p.Easing < 0 || p.Easing > 4) p.Easing = 4;
                if (p.Vignette < 0 || p.Vignette > 100) p.Vignette = 0;
                if (p.Shots == null) p.Shots = new List<ZoomShot>();
                p.Shots.RemoveAll(z => z == null || !z.Valid());
                if(p.IdleDelay<.2 || p.IdleDelay>5) p.IdleDelay=1.2;
                if(p.ClickOpacity<.05 || p.ClickOpacity>1) p.ClickOpacity=.9;
                if(p.ClickScale<.4 || p.ClickScale>3) p.ClickScale=1;
                if(p.PointerStyle!="arrow" && p.PointerStyle!="hand") p.PointerStyle=null;
                p.Mockup = Math.Max(0, Math.Min(2, p.Mockup));
                p.ClickSound = Math.Max(0, Math.Min(3, p.ClickSound));
                p.ZoomSound = Math.Max(0, Math.Min(2, p.ZoomSound));
                if (p.SoundFxVolume < 0 || p.SoundFxVolume > 100) p.SoundFxVolume = 60;
                if (p.SoftFocus < 0 || p.SoftFocus > 100) p.SoftFocus = 0;
                if (p.CropW <= 0 || p.CropH <= 0) { p.CropX = 0; p.CropY = 0; p.CropW = 1; p.CropH = 1; }
                p.CropX = Math.Max(0, Math.Min(.95, p.CropX));
                p.CropY = Math.Max(0, Math.Min(.95, p.CropY));
                p.CropW = Math.Max(.05, Math.Min(1, p.CropW));
                p.CropH = Math.Max(.05, Math.Min(1, p.CropH));
                if (p.CropX + p.CropW > 1) p.CropW = 1 - p.CropX;
                if (p.CropY + p.CropH > 1) p.CropH = 1 - p.CropY;
                if (p.Layers != null) foreach (var layer in p.Layers) {
                    if (layer == null) continue;
                    if (layer.TitleSize <= 0) layer.TitleSize = 100;
                    if (string.IsNullOrEmpty(layer.TitleColor)) layer.TitleColor = "#FFFFFF";
                    if (string.IsNullOrEmpty(layer.OutlineColor)) layer.OutlineColor = "#FFFFFF";
                }
            }
            double last = duration;
            if (p == null || (p.Version != 1 && p.Version != 2) || (p.Fps != 30 && p.Fps != 60) || !(p.Zoom >= 1 && p.Zoom <= 3)
                || p.Layers==null || p.Layers.Any(x=>x==null || !x.Valid()) || p.Assets==null
                || !(p.PointerSize>=.25 && p.PointerSize<=4 && p.PointerDelay>=-1 && p.PointerDelay<=1) || p.Feedback<0 || p.Feedback>4
                || p.Easing<0 || p.Easing>4 || !(p.ZoomEnter>=.05 && p.ZoomEnter<=3) || !(p.ZoomExit>=.05 && p.ZoomExit<=3)
                || !(p.Vignette>=0 && p.Vignette<=100)
                || !(p.CropX>=0 && p.CropY>=0 && p.CropW>=.05 && p.CropH>=.05 && p.CropW<=1 && p.CropH<=1 && p.CropX+p.CropW<=1.00001 && p.CropY+p.CropH<=1.00001)
                || p.Mockup<0 || p.Mockup>2 || p.ClickSound<0 || p.ClickSound>3 || p.ZoomSound<0 || p.ZoomSound>2 || !(p.SoundFxVolume>=0 && p.SoundFxVolume<=100)
                || !(p.SoftFocus>=0 && p.SoftFocus<=100)
                || !new[]{0,30,60}.Contains(p.ExportRate) || !new[]{0,1080,1440,2160}.Contains(p.ExportHeight)
                || (p.Wallpaper!=null && !Asset.Safe(p.Wallpaper)) || p.Theme<0 || p.Theme>4 || p.Shape<0 || p.Shape>5 || !(p.Margin>=0 && p.Margin<=24 && p.Radius>=0 && p.Radius<=20 && p.Volume>=0 && p.Volume<=2)
                || !(p.CaptionSize>=2 && p.CaptionSize<=10 && p.CaptionBottom>=0 && p.CaptionBottom<=45 && p.CaptionOpacity>=0 && p.CaptionOpacity<=100)
                || p.Clips == null || p.Clips.Count == 0 || p.Marks == null || p.Clicks == null || p.Captions == null
                || p.Clicks.Any(x => x == null || !x.Valid()) || p.Captions.Any(x => x == null || x.Text == null || !(x.Start >= 0 && x.End > x.Start)))
                throw new InvalidDataException("无法读取 Windows 工程。");
            p.Version=2;
            foreach(var a in p.Assets) {
                if (a==null || !Asset.Safe(a.File) || Math.Abs(a.Origin-last)>.00001 || !(a.Duration>0))
                    throw new InvalidDataException("素材索引无效。");
                last+=a.Duration;
            }
            foreach (var c in p.Clips) {
                if (c == null || !(c.Start >= 0 && c.End <= last + 0.00001 && c.Speed>=.25 && c.Speed<=4 && c.Length > 0 && p.Find(c.Start)==p.Find(c.End-.00001)))
                    throw new InvalidDataException("剪辑区间与素材不匹配。");

            }
            double timelineEnd=p.Duration;
            foreach(var shot in p.Shots) shot.End=Math.Min(shot.End,timelineEnd);
            p.Shots.RemoveAll(z=>z.End-z.Start<=.04);
            // Early v2 recordings zeroed the entire main track when creating these stems.
            if(!p.SeparateAudio && p.Volume==0 && p.Layers.Any(l=>l.Sound && (l.File=="mic.m4a" || l.File=="system.m4a"))
                && !data.Contains("\"SeparateAudio\"")) {
                p.SeparateAudio=true;
                p.Volume=1;
                for(int i=0;i<p.Assets.Count;i++) {
                    var a=p.Assets[i];
                    if(a.Audio && a.Name=="续录 "+(i+1)) a.SeparateAudio=true;
                }
            }
            return p;
        }

        // Read-only view for the export dialog. Only the render job needs a deep copy.
        internal Project ExportView(int segment) {
            if(segment<0) return this;
            var view=(Project)MemberwiseClone();
            var clip=Clips[segment];
            view.Clips=new List<Clip>{clip};
            double offset=Offset(segment);
            view.Shots=new List<ZoomShot>();
            foreach(var shot in Shots) {
                var part=shot.InRange(offset,clip.Length);
                if(part!=null) view.Shots.Add(part);
            }
            return view;
        }
        public Project ExportCopy(int segment) { return ExportView(segment).Clone(); }

        public void Save(string file) { WriteSnapshot(file,Json().Serialize(this)); }
        internal static void WriteSnapshot(string file,string snapshot) {
            string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(temp, snapshot, new UTF8Encoding(false));
            if (File.Exists(file)) File.Replace(temp, file, null);
            else File.Move(temp, file);
        }

        public static List<Click> ReadEvents(string file) {
            var result = new List<Click>();
            var json = Json();
            foreach (string line in File.ReadLines(file)) {
                if (!line.Contains("Click")) continue;
                var ev = json.Deserialize<Click>(line);
                if (ev != null && ev.Valid()) result.Add(ev);
            }
            return result.OrderBy(e => e.time).ToList();
        }

        public double Offset(int i) {
            double offset=0;
            for(int n=0;n<i && n<Clips.Count;n++) offset+=Clips[n].Length;
            return offset;
        }
        public int Index(double t) {
            double offset;
            return Index(t,out offset);
        }
        public int Index(double t,out double offset) {
            offset=0;
            for (int i = 0; i < Clips.Count - 1; i++) {
                double length=Clips[i].Length;
                if (t < length - 0.000001) return i;
                t-=length; offset+=length;
            }
            return Clips.Count - 1;
        }
        public double Source(double t) {
            double offset;
            return Clips[Index(t,out offset)].Source(t-offset);
        }
        public double Output(double source) {
            double t = 0;
            foreach (var c in Clips) {
                if (source >= c.Start && source < c.End) return t + c.At(source);
                t += c.Length;
            }
            return -1;
        }
        public bool Cut(double t, string key) {
            double offset;
            int i = Index(t,out offset);
            var c = Clips[i];
            if (key == "D") {
                if (Clips.Count == 1) return false;
                Clips.RemoveAt(i);
                return true;
            }
            double at = Math.Round(c.Source(t-offset) * Fps) / Fps;
            if (at <= c.Start + 0.00001 || at >= c.End - 0.00001) return false;
            if (key == "S") Clips.Insert(i + 1, new Clip(at, c.End) {Speed=c.Speed});
            if (key == "Q") c.Start = at;
            else c.End = at;
            return true;
        }

        public static string Stamp(double t) {
            return TimeSpan.FromSeconds(Math.Max(0,t)).ToString(@"hh\:mm\:ss\,fff");
        }
        // Captions use source time internally so ripple deletes also trim text.
        public IEnumerable<Caption> MapCaptions(bool toSource, IEnumerable<Caption> input) {
            var items=input as Caption[] ?? input.ToArray();
            double offset = 0;
            foreach (var clip in Clips) {
                double start = toSource ? offset : clip.Start;
                foreach (var item in items) {
                    double a = Math.Max(item.Start, start), b = Math.Min(item.End, start + (toSource?clip.Length:clip.End-clip.Start));
                    if (b <= a) continue;
                    Func<double,double> map = value => toSource ? clip.Start + (value-offset)*clip.Speed : offset+clip.At(value);
                    yield return new Caption { Start = map(a), End = map(b), Text = item.Text };
                }
                offset += clip.Length;
            }
        }
        public string Srt() {
            int n = 0;
            var text = new StringBuilder();
            foreach (var c in MapCaptions(false, Captions.OrderBy(x => x.Start))) {
                text.AppendLine((++n).ToString()).AppendLine(Stamp(c.Start) + " --> " + Stamp(c.End))
                    .AppendLine(c.Text).AppendLine();
            }
            return text.ToString();
        }
        public List<Caption> ParseSrt(string data) {
            var items = new List<Caption>();
            foreach (string block in Regex.Split(data.Replace("\r","").Trim(), @"\n[ \t]*\n+")) {
                var match = Regex.Match(block, @"^(?:\d+\n)?(\d\d:\d\d:\d\d[,.]\d{3})\s+-->\s+(\d\d:\d\d:\d\d[,.]\d{3})[^\n]*\n([\s\S]+)$");
                if (!match.Success) throw new InvalidDataException("字幕格式错误，请选择 UTF-8 编码的 SRT 文件。");
                var c = new Caption {Text = match.Groups[3].Value.Trim()};
                c.Start = TimeSpan.Parse(match.Groups[1].Value.Replace(',','.'),CultureInfo.InvariantCulture).TotalSeconds;
                c.End = TimeSpan.Parse(match.Groups[2].Value.Replace(',','.'),CultureInfo.InvariantCulture).TotalSeconds;
                if (c.End > c.Start) items.Add(c);
            }
            var result = MapCaptions(true,items).ToList();
            if (result.Count == 0) throw new InvalidDataException("字幕不在当前时间线范围内。");
            return result;
        }
    }
}
