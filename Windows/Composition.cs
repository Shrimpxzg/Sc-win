using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text;

namespace DogSC {
    // Pixel geometry shared between the monitor, mouse hit testing and export.
    sealed class Composition {
        public int W,H;
        public Rectangle Frame;
        public double Radius;
        public static readonly string[][] Colors = {
            new[]{"#0F335D","#050E26"}, new[]{"#B1BDEB","#625595"}, new[]{"#D2ECE4","#42857A"},
            new[]{"#FFF2D8","#D68B66"}, new[]{"#FFFFFF","#E5E8EF"}
        };
        public Composition(Project p,Media m,bool hd) {
            double w=p.CropW_Pixels(m.Width),h=p.CropH_Pixels(m.Height);
            double ratio = new[]{w/h,16.0/9,9.0/16,1,4.0/3,2.39}[p.Shape];
            if (p.Shape!=0) {
                double side=Math.Max(w,h);
                w=ratio>=1?side:side*ratio; h=w/ratio;
            }
            double limit=p.ExportHeight>0?Math.Min((p.ExportHeight*16.0/9)/Math.Max(w,h),p.ExportHeight/Math.Min(w,h)):hd ? Math.Min(1,Math.Min(1920/w,1080/h)) : 1;
            W=Even(w*limit); H=Even(h*limit);
            double fit=Math.Min(W/w,H/h)*(1-p.Margin/50);
            int fw=Even(w*fit), fh=Even(h*fit);
            Frame=new Rectangle((W-fw)/4*2,(H-fh)/4*2,fw,fh);
            Radius=Math.Min(fw,fh)*p.Radius/100;
        }
        static int Even(double n) { return Math.Max(2,2*(int)Math.Round(n/2)); }
        public Rectangle Box(Layer l) {
            double aspect=l.Shape==1 || l.Shape==2 ? 1 : l.Aspect;
            int width=Even(Math.Min(W*l.Size,H*aspect)),height=Even(width/aspect);
            return new Rectangle((int)Math.Round(Math.Min(W-width,W*l.X)),(int)Math.Round(Math.Min(H-height,H*l.Y)),width,height);
        }
        static GraphicsPath Round(Rectangle box,double radius) {
            var path=new GraphicsPath();
            float d=(float)Math.Min(Math.Min(box.Width,box.Height),radius*2);
            if (d<1) path.AddRectangle(box);
            else {
                path.AddArc(box.Left,box.Top,d,d,180,90);
                path.AddArc(box.Right-d,box.Top,d,d,270,90);
                path.AddArc(box.Right-d,box.Bottom-d,d,d,0,90);
                path.AddArc(box.Left,box.Bottom-d,d,d,90,90);
                path.CloseFigure();
            }
            return path;
        }
        public static double Corner(Layer l,Rectangle r) {
            return Math.Min(r.Width,r.Height)*(l.Shape==2?.5:l.Shape==3?.12:0);
        }
        public static void Alpha(string path,Layer l,Rectangle r) {
            using(var b=new Bitmap(r.Width,r.Height))
            using(var g=Graphics.FromImage(b))
            using(var shape=Round(new Rectangle(0,0,r.Width,r.Height),Corner(l,r))) {
                g.Clear(Color.Black);g.SmoothingMode=SmoothingMode.AntiAlias;
                g.FillPath(Brushes.White,shape);b.Save(path,ImageFormat.Png);
            }
        }
        public void Backdrop(Project p,string file,string folder) {
            using(var bitmap=new Bitmap(W,H,PixelFormat.Format32bppArgb))
            using(var g=Graphics.FromImage(bitmap)) {
                var pair=Colors[p.Theme];
                using(var gradient=new LinearGradientBrush(new Point(0,0),new Point(W,H),ColorTranslator.FromHtml(pair[0]),ColorTranslator.FromHtml(pair[1])))
                    g.FillRectangle(gradient,0,0,W,H);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                if (p.Wallpaper!=null) {
                    using(var photo=Image.FromFile(Path.Combine(folder,p.Wallpaper))) {
                        double fill=Math.Max((double)W/photo.Width,(double)H/photo.Height);
                        int w=(int)Math.Ceiling(photo.Width*fill),h=(int)Math.Ceiling(photo.Height*fill);
                        g.DrawImage(photo,(W-w)/2,(H-h)/2,w,h);
                    }
                }
                if (p.Shadow) {
                    using(var ink=new SolidBrush(Color.FromArgb(7,0,0,0)))
                    for(int i=1;i<=16;i++) {
                        var rect=Frame;
                        int spread=(int)(i*H*.002);
                        rect.Inflate(spread,spread); rect.Offset(0,(int)(H*.012));
                        using(var path=Round(rect,Radius+spread)) g.FillPath(ink,path);
                    }
                }
                g.CompositingMode=CompositingMode.SourceCopy;
                using(var path=Round(Frame,Radius)) g.FillPath(Brushes.Transparent,path);
                bitmap.Save(file,ImageFormat.Png);
            }
        }
    }

    // One filter graph per export. All additional tracks are anchored to source time.
    sealed class RenderGraph {
        readonly Project p;
        readonly Media main;
        readonly string folder,work;
        readonly Dictionary<string,int> inputs=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        readonly StringBuilder files=new StringBuilder(), graph=new StringBuilder();
        readonly List<string> sounds=new List<string>();
        int serial;
        public readonly Composition Canvas;
        public bool Audio;
        public RenderGraph(Media m,Project edit,string dir,bool hd) {
            p=edit; main=m; work=dir; folder=Path.GetDirectoryName(m.PathName);
            Canvas=new Composition(p,m,hd);
            Audio=p.HasAudio(m.Audio);
        }
        static string N(double v) { return Media.Num(v); }
        int Input(string file) {
            int i;
            if (inputs.TryGetValue(file,out i)) return i;
            inputs.Add(file,i=inputs.Count);
            files.Append(" -protocol_whitelist file -i "+Media.Q(file));
            return i;
        }
        string Add(string chain) {
            string id="[r"+(++serial)+"]";
            if (graph.Length>0) graph.Append(";\n");
            graph.Append(chain+id);
            return id;
        }
        static string Tempo(double speed) {
            if (speed==1) return "";
            if (speed<.5) return ",atempo=0.5,atempo="+N(speed*2);
            if (speed>2) return ",atempo=2,atempo="+N(speed/2);
            return ",atempo="+N(speed);
        }
        string Primary(bool audioOnly) {
            int fps=p.Fps;
            var video=new List<string>();
            var audio=new List<string>();
            bool raw=Audio && p.Volume>0 && (main.Audio || p.Assets.Any(a=>a.Audio));
            int n=Input(main.PathName);
            bool ordered=p.Clips.All(c=>c.Speed==1 && p.Find(c.Start)==null);
            for(int i=1;i<p.Clips.Count;i++) if(p.Clips[i-1].End>p.Clips[i].Start) ordered=false;
            if (ordered) {
                string select=string.Join("+",p.Clips.Select(c=>"gte(n,"+Math.Round(c.Start*fps)+")*lt(n,"+Math.Round(c.End*fps)+")"));
                if (!audioOnly) video.Add(Add("[0:v]fps="+fps+",select='"+select+"',setpts=N/("+fps+"*TB)"));
                if (raw && main.Audio) audio.Add(Add("[0:a]aresample=48000,apad=whole_dur="+N(main.Duration)+",asetnsamples=n="+(48000/fps)+":p=1,aselect='"+select+"',asetpts=N/SR/TB"));
            } else {
                foreach(var c in p.Clips) {
                    var asset=p.Find(c.Start);
                    n=asset==null?0:Input(Path.Combine(folder,asset.File));
                    string bounds="start="+N(p.Local(c.Start))+":duration="+N(c.End-c.Start);
                    if (!audioOnly) video.Add(Add("["+n+":v]trim="+bounds+",setpts=(PTS-STARTPTS)/"+N(c.Speed)+",setsar=1,fps="+fps+",tpad=stop_mode=clone:stop_duration=0.1,trim=duration="+N(c.Length)));
                    if (raw) {
                        string src=(asset==null?main.Audio:asset.Audio) ?
                            "["+n+":a]atrim="+bounds+",asetpts=PTS-STARTPTS,aresample=48000,aformat=channel_layouts=stereo"+Tempo(c.Speed)+",apad" :
                            "anullsrc=r=48000:cl=stereo";
                        audio.Add(Add(src+",atrim=duration="+N(c.Length)));
                    }
                }
            }
            if (audio.Count>0) sounds.Add(Add(string.Concat(audio)+"concat=n="+audio.Count+":v=0:a=1,volume="+N(p.Volume)));
            if (audioOnly) return null;
            string v=video.Count==1?video[0]:Add(string.Concat(video)+"concat=n="+video.Count+":v=1:a=0,fps="+fps);
            string filters="";
            int cropW=p.CropW_Pixels(main.Width),cropH=p.CropH_Pixels(main.Height);
            int cropX=p.CropX_Pixels(main.Width,cropW),cropY=p.CropY_Pixels(main.Height,cropH);
            if(cropW!=main.Width || cropH!=main.Height || cropX!=0 || cropY!=0)
                filters+=",crop="+cropW+":"+cropH+":"+cropX+":"+cropY;
            var pointers=new PointerTrack(folder);
            var camera=new AutoZoom(p,pointers.MoveTimes());
            if (camera.WriteCommands(Path.Combine(work,"zoom.txt"),p,cropW,cropH))
                filters+=",sendcmd=f=zoom.txt,crop="+cropW+":"+cropH+":0:0";
            var f=Canvas.Frame;
            v=Add(v+"null"+filters+",scale="+f.Width+":"+f.Height+":flags=bicubic,setsar=1"+(p.Flip?",hflip":"")+VignetteFilter(p));
            if (f.Width!=Canvas.W || f.Height!=Canvas.H || Canvas.Radius>0) {
                string path=Path.Combine(work,"frame.png");
                Canvas.Backdrop(p,path,folder);
                v=Add(v+"pad="+Canvas.W+":"+Canvas.H+":"+f.X+":"+f.Y+"[base];[base]["+Input(path)+":v]overlay=0:0");
            }
            if(p.Pointer && pointers.Write(Path.Combine(work,"cursor.ass"),p,Canvas,main,camera))
                v=Add(v+"ass=cursor.ass");
            return v;
        }
        static string VignetteFilter(Project p) {
            if(p.Vignette<=0.01) return "";
            double angle=0.15+p.Vignette/100.0*1.15;
            return ",vignette=angle="+N(angle);
        }
        class TitleRun { public Caption Run; public Layer Style; }
        string DrawLayer(string video,Layer l,double start,double length,double skip,double rate) {
            string on=":enable='between(t,"+N(start)+","+N(start+length-0.00001)+")'";
            var r=Canvas.Box(l);
            if (l.Kind=="mask") return Add(video+"drawbox=x="+r.X+":y="+r.Y+":w="+r.Width+":h="+r.Height+":color=black:t=fill"+on);
            if (l.Kind=="spot") {
                string pieces="[s"+serial+"][d"+serial+"]";
                int id=serial;
                return Add(video+"split"+pieces+";[s"+id+"]crop="+r.Width+":"+r.Height+":"+r.X+":"+r.Y+"[spot"+id+"];[d"+id+"]eq=brightness=-0.38"+on+"[dim"+id+"];[dim"+id+"][spot"+id+"]overlay="+r.X+":"+r.Y+":enable='1'[lit"+id+"];[lit"+id+"]null");
            }
            int input=Input(Path.Combine(folder,l.File));
            if (l.Sound) {
                sounds.Add(Add("["+input+":a]atrim=start="+N(skip)+":duration="+N(length*rate)+",asetpts=PTS-STARTPTS,aresample=48000"+
                    Tempo(rate)+",volume="+N(l.Volume)+",adelay="+Math.Round(start*1000)+":all=1"));
                return video;
            }
            string trim=l.Kind=="image"?"":"trim=start="+N(skip)+":duration="+N(length*rate)+",setpts=(PTS-STARTPTS)/"+N(rate)+"+"+N(start)+"/TB,";
            string fg=Add("["+input+":v]"+trim+"scale="+r.Width+":"+r.Height+":force_original_aspect_ratio=increase,crop="+r.Width+":"+r.Height+",setsar=1"+(l.Mirror?",hflip":""));
            if(l.Shape>=2) {
                string mask=Path.Combine(work,"mask"+serial+".png");
                Composition.Alpha(mask,l,r);
                string alpha=Add("["+Input(mask)+":v]format=gray");
                fg=Add(fg+alpha+"alphamerge");
            }
            return Add(video+fg+"overlay="+r.X+":"+r.Y+(l.Kind=="video"?":eof_action=pass":"")+on);
        }
        public string Build(bool audioOnly) {
            string v=Primary(audioOnly);
            var titles=new List<TitleRun>();
            foreach(var l in p.Layers.Where(l=>!l.Hidden && (l.Sound?Audio:!audioOnly))) {
                double t=0;
                foreach(var clip in p.Clips) {
                    double a=Math.Max(l.Start,clip.Start),b=Math.Min(l.End,clip.End);
                    if (b>a) {
                        double begin=t+clip.At(a),len=(b-a)/clip.Speed;
                        if (l.Kind=="title") titles.Add(new TitleRun {Run=new Caption {Start=begin,End=begin+len,Text=l.Label},Style=l});
                        else v=DrawLayer(v,l,begin,len,l.Offset+a-l.Start,clip.Speed);
                    }
                    t+=clip.Length;
                }
            }
            if (!audioOnly) {
                bool sub=WriteSubtitles(titles);
                string output=Add(v+(sub?"ass=words.ass":"null")+(p.ExportRate!=0?",fps="+p.ExportRate:"")+",format=yuv420p");
                files.Append(" -map "+Media.Q(output));
            }
            if (Audio) {
                if (sounds.Count==0) sounds.Add(Add("anullsrc=r=48000:cl=stereo,atrim=duration="+N(p.Duration)));
                string mix=Add(string.Concat(sounds)+"amix=inputs="+sounds.Count+":duration=longest:normalize=0,alimiter=limit=0.97:latency=1,apad,atrim=duration="+N(p.Duration));
                files.Append(" -map "+Media.Q(mix)+" -c:a aac -b:a 192k -ac 2");
            } else if (audioOnly) throw new InvalidOperationException("没有可导出的音频，请检查音轨和静音设置。");
            else files.Append(" -an");
            File.WriteAllText(Path.Combine(work,"graph.txt"),graph.ToString(),new UTF8Encoding(false));
            return files+" -/filter_complex graph.txt ";
        }
        static string AssTime(double sec) { return TimeSpan.FromSeconds(sec).ToString(@"h\:mm\:ss\.ff"); }
        bool WriteSubtitles(List<TitleRun> titles) {
            if (titles.Count==0 && p.Captions.Count==0) return false;
            string alpha=((int)(255*(1-p.CaptionOpacity/100))).ToString("X2");
            int size=(int)Math.Round(Canvas.H*p.CaptionSize*.012);
            var data=new StringBuilder("[Script Info]\nScriptType: v4.00+\nPlayResX: "+Canvas.W+"\nPlayResY: "+Canvas.H+"\n[V4+ Styles]\n");
            data.AppendLine("Format: Name,Fontname,Fontsize,PrimaryColour,SecondaryColour,OutlineColour,BackColour,Bold,Italic,Underline,StrikeOut,ScaleX,ScaleY,Spacing,Angle,BorderStyle,Outline,Shadow,Alignment,MarginL,MarginR,MarginV,Encoding");
            data.AppendLine("Style: Sub,Microsoft YaHei,"+size+",&H00FFFFFF,&H00FFFFFF,&H"+alpha+"000000,&H00000000,0,0,0,0,100,100,0,0,3,2,0,2,10,10,"+(int)(Canvas.H*p.CaptionBottom/100)+",1");
            data.AppendLine("Style: Title,Microsoft YaHei,"+(int)(Canvas.H*.085)+",&H00FFFFFF,&H00FFFFFF,&H60000000,&H50000000,-1,0,0,0,100,100,0,0,1,2,1,5,10,10,0,1");
            data.AppendLine("Style: TitleBox,Microsoft YaHei,"+(int)(Canvas.H*.085)+",&H00FFFFFF,&H00FFFFFF,&H00000000,&H00000000,-1,0,0,0,100,100,0,0,3,8,0,5,10,10,0,1");
            data.AppendLine("[Events]\nFormat: Layer,Start,End,Style,Name,MarginL,MarginR,MarginV,Effect,Text");
            Action<Caption,string> write=(c,style)=>{
                string text=c.Text.Replace("\r","").Replace("{","｛").Replace("}","｝").Replace("\\","＼");
                if (!p.Bilingual && style=="Sub") text=text.Split('\n')[0];
                data.AppendLine("Dialogue: 0,"+AssTime(c.Start)+","+AssTime(c.End)+","+style+",,0,0,0,,"+text.Replace("\n","\\N"));
            };
            foreach(var c in p.MapCaptions(false,p.Captions)) write(c,"Sub");
            foreach(var t in titles) {
                var l=t.Style; var c=t.Run;
                string text=c.Text.Replace("\r","").Replace("{","｛").Replace("}","｝").Replace("\\","＼");
                if(!p.Bilingual) text=text.Split('\n')[0];
                string hex=l.TitleColor??"#FFFFFF";
                string bgr="&H"+hex.Substring(5,2)+hex.Substring(3,2)+hex.Substring(1,2)+"&";
                int fontPx=(int)Math.Round(Canvas.H*.085*l.TitleSize/100.0);
                var tags=new StringBuilder();
                const int animMs=220;
                if(l.TitleAnim==2) {
                    double offset=Canvas.H*.045;
                    tags.Append("\\an5\\move("+(Canvas.W/2)+","+Math.Round(Canvas.H/2+offset)+","+(Canvas.W/2)+","+(Canvas.H/2)+",0,"+animMs+")");
                } else tags.Append("\\an5\\pos("+(Canvas.W/2)+","+(Canvas.H/2)+")");
                tags.Append("\\fs"+fontPx+"\\c"+bgr);
                if(l.TitleBg>0) {
                    string boxAlpha=((int)Math.Round(255*(1-l.TitleBg/100.0))).ToString("X2");
                    tags.Append("\\3c&H000000&\\3a&H"+boxAlpha+"&\\bord"+Math.Max(6,(int)(fontPx*.2)));
                } else tags.Append("\\3c&H000000&\\bord"+Math.Max(2,(int)(fontPx*.045)));
                if(!l.TitleShadow || l.TitleBg>0) tags.Append("\\shad0");
                if(l.TitleAnim==1 || l.TitleAnim==2) tags.Append("\\fad("+animMs+","+animMs+")");
                else if(l.TitleAnim==3) tags.Append("\\fscx86\\fscy86\\t(0,"+animMs+",\\fscx100\\fscy100)\\fad("+animMs+","+animMs+")");
                data.AppendLine("Dialogue: 0,"+AssTime(c.Start)+","+AssTime(c.End)+","+(l.TitleBg>0?"TitleBox":"Title")+",,0,0,0,{"+tags+"}"+text.Replace("\n","\\N"));
            }
            File.WriteAllText(Path.Combine(work,"words.ass"),data.ToString(),new UTF8Encoding(true));
            return true;
        }
    }
}
