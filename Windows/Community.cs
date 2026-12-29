using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

namespace DogSC {
    // Import the fixed media layout of the community Electron 0.1.2-win.1 package.
    // Never follow an arbitrary path supplied by the old JSON file.
    sealed class Community {
        public class Segment {
            public double sourceStart {get;set;}
            public double sourceEnd {get;set;}
            public double speed=1;
        }
        public class EditList {public List<Segment> segments=new List<Segment>();}
        public class Channel {
            public double duration {get;set;}
            public double offset {get;set;}
            public double frameRate {get;set;}
        }
        public class Channels {
            public Channel screen {get;set;}
            public Channel microphone {get;set;}
            public Channel systemAudio {get;set;}
            public Channel camera {get;set;}
        }
        public class SoundSettings {
            public double systemVolume=.82,microphoneVolume=.9;
            public bool isSystemMuted {get;set;}
            public bool isMicrophoneMuted {get;set;}
        }
        public class CameraSettings {
            public bool isMirrored=true,isHidden=false;
            public Location position=new Location{x=.96,y=.47};
            public double size=.29;
        }
        public class CanvasSettings {
            public string aspectRatio {get;set;}
            public double padding=100,cornerRadius=24;
        }
        public class Settings {
            public string appearance {get;set;}
            public string clickEffectStyle {get;set;}
            public double size=1.25,timeOffset=0;
            public bool hideWhenIdle {get;set;}
        }
        public class Movement {
            public double defaultZoomScale=1.6;
            public string cursor {get;set;}
        }
        public class Events { public List<PointerSample> events=new List<PointerSample>(); }
        public class Package {
            public string app {get;set;}
            public Channels media {get;set;}
            public EditList timeline=new EditList();
            public List<PointerSample> markers=new List<PointerSample>();
            public CameraSettings camera=new CameraSettings();
            public CanvasSettings canvas=new CanvasSettings();
            public Settings cursorStyle=new Settings();
            public Movement motion=new Movement();
            public SoundSettings audio=new SoundSettings();
        }
        static double Bound(double x,double a=0,double b=1) {return Math.Min(b,Math.Max(a,x));}
        public static Project Import(string json,string dir,out Media source) {
            var pack=Project.Json().Deserialize<Package>(File.ReadAllText(json));
            if(pack.app!="dogsc-windows" || pack.media==null || pack.media.screen==null)
                throw new InvalidDataException("不支持此版本的工程。");
            string src=Path.Combine(Path.GetDirectoryName(json),"media");
            var p=new Project {Fps=pack.media.screen.frameRate>=50?60:30};
            source=Media.Import(Path.Combine(src,"screen.mp4"),dir,p.Fps,null);
            double duration=source.Duration;
            foreach(var s in pack.timeline.segments) {
                double a=Bound(Math.Round(s.sourceStart*p.Fps)/p.Fps,0,duration);
                double b=Bound(Math.Round(s.sourceEnd*p.Fps)/p.Fps,0,duration);
                if(b>a) p.Clips.Add(new Clip(a,b){Speed=Bound(s.speed,.25,4)});
            }
            if(p.Clips.Count==0) p.Clips.Add(new Clip(0,duration));
            p.Shape=Math.Max(0,Array.IndexOf(new[]{"adaptive","landscape","portrait","square","standard","cinema"},pack.canvas.aspectRatio));
            p.Margin=Bound(pack.canvas.padding/10.8,0,24);
            p.Radius=Bound(pack.canvas.cornerRadius/10.8,0,20);
            p.Zoom=Bound(pack.motion.defaultZoomScale,1,3);
            p.Smooth=pack.motion.cursor!="none";
            p.PointerSize=Bound(pack.cursorStyle.size,.25,4);
            p.PointerDelay=Bound(pack.cursorStyle.timeOffset,-1,1);
            p.HideIdle=pack.cursorStyle.hideWhenIdle;
            p.Feedback=Math.Max(0,Array.IndexOf(new[]{"none","ripple","glow","pulse","burst"},pack.cursorStyle.clickEffectStyle));
            p.Marks=pack.markers.Select(x=>x.time).Where(t=>t>=0 && t<=duration).ToList();
            string events=Path.Combine(src,"pointer.json");
            if(File.Exists(events)) {
                var raw=Project.Json().Deserialize<Events>(File.ReadAllText(events)).events;
                foreach(var point in raw) {
                    if(point.x<0 || point.y<0 || point.x>1 || point.y>1) point.kind="hide";
                    var click=new Click {time=point.time,kind=point.kind,location=new Location{x=point.x,y=point.y}};
                    if(click.Valid())p.Clicks.Add(click);
                    if(point.kind=="hide")point.x=point.y=0;
                }
                PointerTrack.Save(dir,raw);
                p.Pointer=pack.cursorStyle.appearance!="hidden";
            }
            Action<string,string,Channel,double,bool> add=(file,title,channel,volume,hidden)=>{
                if(channel==null || !File.Exists(Path.Combine(src,file)))return;
                bool cam=file=="camera.mp4";
                var l=new Layer {Kind=cam?"video":"audio",File=file,Label=title,Volume=Bound(volume),Hidden=hidden,
                    Start=Math.Max(0,channel.offset),End=Math.Min(duration,channel.duration+channel.offset),Offset=Math.Max(0,-channel.offset)};
                if(l.End<=l.Start)return;
                string target=Path.Combine(dir,file);
                File.Copy(Path.Combine(src,file),target);
                if(cam) {
                    var v=Media.Probe(target);
                    l.Aspect=v.Width/(double)v.Height; l.Mirror=pack.camera.isMirrored;
                    l.Size=Bound(pack.camera.size,.03,1);
                    l.X=Bound(pack.camera.position.x*(1-l.Size));l.Y=Bound(pack.camera.position.y*(1-l.Size));
                }
                p.Layers.Add(l);
            };
            add("microphone.m4a","麦克风",pack.media.microphone,pack.audio.microphoneVolume,pack.audio.isMicrophoneMuted);
            add("system.m4a","系统声音",pack.media.systemAudio,pack.audio.systemVolume,pack.audio.isSystemMuted);
            add("camera.mp4","摄像头",pack.media.camera,1,pack.camera.isHidden);
            p.Save(Path.Combine(dir,"edit.dogscwin"));
            return p;
        }
    }
}
