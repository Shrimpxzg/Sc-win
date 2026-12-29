using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;

namespace DogSC {
    public class PointerSample {
        public double time,x,y;
        public string kind {get;set;}
    }
    class PointerTrack {
        readonly List<PointerSample> data;
        public bool Available {get{return data.Count!=0;}}
        public double[] MoveTimes() { return data.Where(s=>s.kind=="move").Select(s=>s.time).ToArray(); }
        public PointerTrack(string folder) { data=Read(folder); }
        static List<PointerSample> Read(string folder) {
            string file=Path.Combine(folder,"cursor.jsonl");
            if(!File.Exists(file)) return new List<PointerSample>();
            var json=Project.Json();
            return File.ReadLines(file).Where(s=>s.Length>0).Select(s=>json.Deserialize<PointerSample>(s))
                .Where(x=>x!=null && x.time>=0 && x.x>=0 && x.x<=1 && x.y>=0 && x.y<=1).OrderBy(x=>x.time).ToList();
        }
        public static void Save(string folder,IEnumerable<PointerSample> points) {
            var json=Project.Json();
            File.WriteAllLines(Path.Combine(folder,"cursor.jsonl"),points.Select(pt=>json.Serialize(pt)),new UTF8Encoding(false));
        }
        public static void Append(string folder,string other,double shift) {
            var second=Read(other);if(second.Count==0) return;
            foreach(var sample in second) sample.time+=shift;
            var all=Read(folder);
            all.Add(new PointerSample {time=shift,kind="hide"});all.AddRange(second);Save(folder,all);
        }
        public class Pose {public double X,Y,Size,Ring,Opacity;}
        public Pose At(Project p,Composition scene,Media m,Rectangle crop,double t) {
            if(!Available || !p.Pointer) return null;
            var clip=p.Clips[p.Index(t)];
            double time=p.Source(t)-p.PointerDelay;
            int lo=0,hi=data.Count;
            while(lo<hi) {
                int mid=(lo+hi)/2;
                if(data[mid].time<=time)lo=mid+1;else hi=mid;
            }
            if(lo==0 || time<clip.Start || time>clip.End || (p.Find(clip.Start)!=null && !p.Find(clip.Start).HasPointer)) return null;
            var last=data[lo-1];
            if(last.kind=="hide" || (p.HideIdle && time-last.time>1.2))return null;
            double x=last.x,y=last.y,age=-1;
            for(int i=lo-1;i>=0 && data[i].time>=clip.Start && time-data[i].time<.38;i--) {
                if(data[i].kind=="hide")break;
                if(data[i].kind=="leftClick" || data[i].kind=="rightClick") {age=time-data[i].time;break;}
            }
            if(p.Smooth && lo<data.Count && data[lo].kind!="hide" && data[lo].time<clip.End && data[lo].time-last.time<.11) {
                double u=(time-last.time)/Math.Max(.000001,data[lo].time-last.time);
                u=u*u*(3-2*u);x+=(data[lo].x-x)*u;y+=(data[lo].y-y)*u;
            }
            int cw=p.CropW_Pixels(m.Width),ch=p.CropH_Pixels(m.Height);
            int cx=p.CropX_Pixels(m.Width,cw),cy=p.CropY_Pixels(m.Height,ch);
            x=(x*m.Width-cx-crop.Left)/crop.Width;y=(y*m.Height-cy-crop.Top)/crop.Height;
            if(x<0 || y<0 || x>1 || y>1)return null;
            var r=scene.Frame;
            double size=Math.Max(10,Math.Min(scene.W,scene.H)*.033*p.PointerSize);
            var pose=new Pose {X=r.Left+(p.Flip?1-x:x)*r.Width,Y=r.Top+y*r.Height,Size=size};
            if(age>=0 && p.Feedback>0) {
                double u=Math.Min(1,age/new[]{1,.36,.32,.38,.22}[p.Feedback]);
                pose.Ring=size*(p.Feedback==2?.65:p.Feedback==3?.65+.28*Math.Sin(2*Math.PI*u):p.Feedback==4?1.2-u:.25+u);
                pose.Opacity=.9*(1-u);
            }
            return pose;
        }
        static string Stamp(double t){return TimeSpan.FromSeconds(Math.Max(0,t)).ToString(@"h\:mm\:ss\.ff");}
        static string Num(double x){return Math.Round(x).ToString();}
        public bool Write(string file,Project p,Composition scene,Media m,AutoZoom camera) {
            if(!p.Pointer || !Available) return false;
            bool drawn=false;
            using(var w=new StreamWriter(file,false,new UTF8Encoding(true))) {
                w.WriteLine("[Script Info]\nScriptType: v4.00+\nPlayResX: "+scene.W+"\nPlayResY: "+scene.H+"\n[V4+ Styles]");
                w.WriteLine("Format: Name,Fontname,Fontsize,PrimaryColour,SecondaryColour,OutlineColour,BackColour,Bold,Italic,Underline,StrikeOut,ScaleX,ScaleY,Spacing,Angle,BorderStyle,Outline,Shadow,Alignment,MarginL,MarginR,MarginV,Encoding");
                w.WriteLine("Style: Cursor,Arial,18,&H00000000,&H00000000,&H00FFFFFF,&H80000000,0,0,0,0,100,100,0,0,1,1,0,7,0,0,0,1");
                w.WriteLine("[Events]\nFormat: Layer,Start,End,Style,Name,MarginL,MarginR,MarginV,Effect,Text");
                string previous=null; double begin=0;
                for(int i=0;i<=Math.Ceiling(p.Duration*p.Fps);i++) {
                    double t=i/(double)p.Fps;
                    var pos=t>=p.Duration?null:At(p,scene,m,camera.Frame(t,p.CropW_Pixels(m.Width),p.CropH_Pixels(m.Height)),t);
                    string arrow=null;
                    if(pos!=null) {
                        drawn=true;
                        double s=pos.Size;
                        arrow=@"{\an7\pos("+Num(pos.X)+","+Num(pos.Y)+@")\bord"+Num(Math.Max(1,s*.055))+@"\p1}m 0 0 l 0 "+Num(s*.85)+" "+Num(s*.2)+" "+Num(s*.66)+" "+Num(s*.36)+" "+Num(s)+" "+Num(s*.5)+" "+Num(s*.93)+" "+Num(s*.33)+" "+Num(s*.59)+" "+Num(s*.68)+" "+Num(s*.59);
                        if(pos.Opacity>0) {
                            double r=pos.Ring;
                            var ring=new StringBuilder();
                            for(int j=0;j<=24;j++) {
                                double a=j*Math.PI/12;
                                ring.Append(j==0?"m ":j==1?" l ":" ").Append(Num(r+r*Math.Cos(a))+" "+Num(r+r*Math.Sin(a)));
                            }
                            string alpha=((int)(255*(1-pos.Opacity))).ToString("X2");
                            w.WriteLine("Dialogue: 0,"+Stamp(t)+","+Stamp(t+1.0/p.Fps)+@",Cursor,,0,0,0,,{\an7\pos("+Num(pos.X-r)+","+Num(pos.Y-r)+@")\1a&HFF&\3c&HFF9430&\3a&H"+alpha+@"&\bord"+Num(Math.Max(1,s*.07))+@"\p1}"+ring);
                        }
                    }
                    if(arrow==previous)continue;
                    if(previous!=null)w.WriteLine("Dialogue: 1,"+Stamp(begin)+","+Stamp(t)+",Cursor,,0,0,0,,"+previous);
                    previous=arrow;begin=t;
                }
            }
            return drawn;
        }
    }
}
