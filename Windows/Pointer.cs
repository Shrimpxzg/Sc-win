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
        public string shape {get;set;}
    }
    static class PointerShapes {
        public static readonly string[] Valid={"arrow","ibeam","hand","crosshair","move","no","wait"};
        static readonly Dictionary<string,double[][]> shapes=new Dictionary<string,double[][]>();
        static readonly Dictionary<string,double[]> anchors=new Dictionary<string,double[]>();
        static double[][] Circle(double cx,double cy,double r,int n,bool reverse) {
            var pts=new double[n][];
            for(int i=0;i<n;i++) {
                double a=(reverse?-1:1)*i*2*Math.PI/n;
                pts[i]=new[]{cx+r*Math.Cos(a),cy+r*Math.Sin(a)};
            }
            return pts;
        }
        static PointerShapes() {
            shapes["arrow"]=new[]{new[]{0.0,0.0,0.0,0.85,0.2,0.66,0.36,1.0,0.5,0.93,0.33,0.59,0.68,0.59}};
            shapes["ibeam"]=new[]{
                new[]{0.42,0.02,0.58,0.02,0.58,0.98,0.42,0.98},
                new[]{0.25,0.02,0.75,0.02,0.75,0.11,0.25,0.11},
                new[]{0.25,0.89,0.75,0.89,0.75,0.98,0.25,0.98}
            };
            shapes["hand"]=new[]{new[]{0.42,0.02,0.55,0.02,0.55,0.42,0.68,0.42,0.82,0.48,0.88,0.64,0.92,0.86,0.86,1.0,0.36,1.0,0.27,0.86,0.08,0.6,0.13,0.53,0.2,0.55,0.38,0.68,0.38,0.1}};
            shapes["crosshair"]=new[]{
                new[]{0.06,0.46,0.94,0.46,0.94,0.54,0.06,0.54},
                new[]{0.46,0.06,0.54,0.06,0.54,0.94,0.46,0.94}
            };
            shapes["move"]=new[]{new[]{0.5,0.02,0.66,0.2,0.56,0.2,0.56,0.44,0.8,0.44,0.8,0.34,0.98,0.5,0.8,0.66,0.8,0.56,0.56,0.56,0.56,0.8,0.66,0.8,0.5,0.98,0.34,0.8,0.44,0.8,0.44,0.56,0.2,0.56,0.2,0.66,0.02,0.5,0.2,0.34,0.2,0.44,0.44,0.44,0.44,0.2,0.34,0.2}};
            shapes["no"]=new[]{Flatten(Circle(.5,.5,.41,20,false)),Flatten(Circle(.5,.5,.24,20,false)),new[]{0.13,0.79,0.79,0.13,0.86,0.2,0.2,0.86}};
            shapes["wait"]=new[]{Flatten(Circle(.5,.5,.41,20,false)),Flatten(Circle(.5,.5,.25,20,false))};
            anchors["arrow"]=new[]{0.0,0.0};
            anchors["ibeam"]=new[]{0.5,0.5};
            anchors["hand"]=new[]{0.48,0.02};
            anchors["crosshair"]=new[]{0.5,0.5};
            anchors["move"]=new[]{0.5,0.5};
            anchors["no"]=new[]{0.5,0.5};
            anchors["wait"]=new[]{0.5,0.5};
        }
        static double[] Flatten(double[][] pts) {
            var r=new double[pts.Length*2];
            for(int i=0;i<pts.Length;i++){r[i*2]=pts[i][0];r[i*2+1]=pts[i][1];}
            return r;
        }
        public static string Normalize(string name) {
            if (string.IsNullOrEmpty(name) || !shapes.ContainsKey(name)) return "arrow";
            return name;
        }
        public static double[][] Polygons(string name) { return shapes[Normalize(name)]; }
        public static void Anchor(string name,out double ox,out double oy) {
            var a=anchors[Normalize(name)]; ox=a[0]; oy=a[1];
        }
        public static System.Windows.Media.Geometry Geometry(string name) {
            var geo=new System.Windows.Media.StreamGeometry { FillRule=System.Windows.Media.FillRule.EvenOdd };
            using(var ctx=geo.Open()) {
                foreach(var poly in Polygons(name)) {
                    ctx.BeginFigure(new System.Windows.Point(poly[0],poly[1]),true,true);
                    for(int i=2;i+1<poly.Length;i+=2) ctx.LineTo(new System.Windows.Point(poly[i],poly[i+1]),true,false);
                }
            }
            geo.Freeze();
            return geo;
        }
        public static string AssDrawing(string name,double scale,bool reverseHoles=false) {
            var text=new StringBuilder();
            var name2=Normalize(name);
            foreach(var poly in Polygons(name2)) {
                text.Append(" m ").Append(Num(poly[0]*scale)).Append(" ").Append(Num(poly[1]*scale));
                for(int i=2;i+1<poly.Length;i+=2) text.Append(" l ").Append(Num(poly[i]*scale)).Append(" ").Append(Num(poly[i+1]*scale));
            }
            return text.ToString();
        }
        static string Num(double v) { return Math.Round(v).ToString(System.Globalization.CultureInfo.InvariantCulture); }
    }
    class PointerTrack {
        class Stroke { public int Start, End; public double Bend; }
        readonly List<PointerSample> data;
        readonly List<Stroke> strokes=new List<Stroke>();
        public bool Available {get{return data.Count!=0;}}
        public double[] MoveTimes() { return data.Where(s=>s.kind=="move").Select(s=>s.time).ToArray(); }
        public PointerTrack(string folder) { data=Read(folder); FitStrokes(); }
        void FitStrokes() {
            if(data.Count<3) return;
            int start=0;
            for(int i=1;i<data.Count;i++) {
                var a=data[i-1]; var b=data[i];
                double dt=b.time-a.time;
                bool hold=Math.Abs(a.x-b.x)<.0001 && Math.Abs(a.y-b.y)<.0001 && dt>=.045;
                bool skip=dt<=0 || dt>.12 || hold;
                if(skip || b.kind!="move" || a.kind!="move" || i==data.Count-1) {
                    int end=skip?i-1:i;
                    var stroke=FitStroke(start,end);
                    if(stroke!=null) strokes.Add(stroke);
                    start=i;
                }
            }
            strokes.Sort((x,y)=>x.End.CompareTo(y.End));
        }
        Stroke FitStroke(int start,int end) {
            if(end-start<2) return null;
            var a=data[start]; var b=data[end];
            if(a.kind!="move") return null;
            double dt=b.time-a.time;
            if(dt<.10 || dt>1.6) return null;
            double dx=b.x-a.x, dy=b.y-a.y, len2=dx*dx+dy*dy;
            if(len2<.14*.14) return null;
            bool stops=end==data.Count-1 || data[end+1].time-b.time>.12;
            bool aims=b.kind!="move" || (end+1<data.Count && data[end+1].kind!="move" && data[end+1].time-b.time<.18
                && Math.Sqrt(Math.Pow(data[end+1].x-b.x,2)+Math.Pow(data[end+1].y-b.y,2))<.012);
            if(!aims && !stops) return null;
            if(dt<.18) return null;
            double furthest=0, numerator=0, denominator=0;
            for(int i=start+1;i<end;i++) {
                double x=data[i].x-a.x, y=data[i].y-a.y;
                double along=(x*dx+y*dy)/len2, across=(y*dx-x*dy)/len2;
                if(along<furthest-.055 || along>1.055 || Math.Abs(across)>.18) return null;
                furthest=Math.Max(furthest,along);
                double w=4*along*(1-along);
                numerator+=across*w; denominator+=w*w;
            }
            double bend=Math.Min(.10,Math.Max(-.10,numerator/Math.Max(denominator,.001)));
            return new Stroke { Start=start, End=end, Bend=bend };
        }
        bool Glide(double time,int index,out double gx,out double gy) {
            gx=gy=0;
            if(strokes.Count==0) return false;
            int lo=0,hi=strokes.Count;
            while(lo<hi) { int mid=(lo+hi)/2; if(strokes[mid].End<=index) lo=mid+1; else hi=mid; }
            if(lo>=strokes.Count || strokes[lo].Start>index) return false;
            var stroke=strokes[lo];
            var a=data[stroke.Start]; var b=data[stroke.End];
            if(time<a.time || time>b.time || b.time<=a.time) return false;
            double dx=b.x-a.x, dy=b.y-a.y, dist=Math.Sqrt(dx*dx+dy*dy);
            double k=AutoZoom.CurveValue(dist>.2?.595:.61,0,dist>.2?.003:.124,1,(time-a.time)/(b.time-a.time));
            double bend=4*k*(1-k)*stroke.Bend;
            gx=Math.Min(1,Math.Max(0,a.x+dx*k-dy*bend));
            gy=Math.Min(1,Math.Max(0,a.y+dy*k+dx*bend));
            return true;
        }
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
        public class Pose {public double X,Y,Size,Ring,Opacity; public string Shape="arrow";}
        public Pose At(Project p,Composition scene,Media m,Rectangle crop,Clip clip,double source) {
            if(!Available || !p.Pointer) return null;
            var asset=p.Find(clip.Start);
            if(asset!=null && !asset.HasPointer) return null;
            double time=source-p.PointerDelay;
            int lo=0,hi=data.Count;
            while(lo<hi) {
                int mid=(lo+hi)/2;
                if(data[mid].time<=time)lo=mid+1;else hi=mid;
            }
            if(lo==0 || time<clip.Start || time>clip.End) return null;
            var last=data[lo-1];
            if(last.kind=="hide" || (p.HideIdle && time-last.time>p.IdleDelay))return null;
            double x=last.x,y=last.y,age=-1;
            for(int i=lo-1;i>=0 && data[i].time>=clip.Start && time-data[i].time<.38;i--) {
                if(data[i].kind=="hide")break;
                if(data[i].kind=="leftClick" || data[i].kind=="rightClick") {age=time-data[i].time;break;}
            }
            if(p.Smooth) {
                double gx,gy;
                if(Glide(time,lo-1,out gx,out gy)) { x=gx; y=gy; }
                else if(lo<data.Count && data[lo].kind!="hide" && data[lo].time<clip.End && data[lo].time-last.time<.11) {
                    double u=(time-last.time)/Math.Max(.000001,data[lo].time-last.time);
                    u=u*u*(3-2*u);x+=(data[lo].x-x)*u;y+=(data[lo].y-y)*u;
                }
            }
            int cw=p.CropW_Pixels(m.Width),ch=p.CropH_Pixels(m.Height);
            int cx=p.CropX_Pixels(m.Width,cw),cy=p.CropY_Pixels(m.Height,ch);
            x=(x*m.Width-cx-crop.Left)/crop.Width;y=(y*m.Height-cy-crop.Top)/crop.Height;
            if(x<0 || y<0 || x>1 || y>1)return null;
            var r=scene.Frame;
            double size=Math.Max(10,Math.Min(scene.W,scene.H)*.033*p.PointerSize);
            string shape="arrow";
            for(int i=lo-1;i>=0 && i>=Math.Max(0,lo-8);i--) { if(!string.IsNullOrEmpty(data[i].shape)) { shape=PointerShapes.Normalize(data[i].shape); break; } }
            var pose=new Pose {X=r.Left+(p.Flip?1-x:x)*r.Width,Y=r.Top+y*r.Height,Size=size,Shape=p.PointerStyle??shape};
            if(age>=0 && p.Feedback>0) {
                double u=Math.Min(1,age/new[]{1,.36,.32,.38,.22}[p.Feedback]);
                pose.Ring=size*(p.Feedback==2?.65:p.Feedback==3?.65+.28*Math.Sin(2*Math.PI*u):p.Feedback==4?1.2-u:.25+u);
                pose.Ring*=p.ClickScale;
                pose.Opacity=p.ClickOpacity*(1-u);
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
                double duration=p.Duration, offset=0;
                int index=0, frames=(int)Math.Ceiling(duration*p.Fps);
                int width=p.CropW_Pixels(m.Width),height=p.CropH_Pixels(m.Height);
                for(int i=0;i<=frames;i++) {
                    double t=i/(double)p.Fps;
                    while(index+1<p.Clips.Count && t-offset>=p.Clips[index].Length-.000001)
                        offset+=p.Clips[index++].Length;
                    var clip=p.Clips[index];
                    var pos=t>=duration?null:At(p,scene,m,camera.Frame(t,width,height),clip,clip.Source(t-offset));
                    string arrow=null;
                    if(pos!=null) {
                        drawn=true;
                        double s=pos.Size;
                        double ox,oy; PointerShapes.Anchor(pos.Shape,out ox,out oy);
                        arrow=@"{\an7\pos("+Num(pos.X-ox*s)+","+Num(pos.Y-oy*s)+@")\shad0\1c&H000000&\3c&HFFFFFF&\bord"+Num(Math.Max(1,s*.055))+@"\p1}"+PointerShapes.AssDrawing(pos.Shape,s);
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
