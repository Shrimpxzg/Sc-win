using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DogSC {
    partial class Studio {
        AutoZoom.Span dragMotion,selectedAuto;
        bool HasMotion { get { return tab==4 && (selectedShot!=null || selectedAuto!=null); } }
        void SelectMotion(AutoZoom.Span span) {
            selectedShot=span.Shot; selectedAuto=span.Manual?null:span;
            selection=null; chosen=null;
            Tab(4); DrawTimeline();
        }
        double motionStart,motionEnd;
        void JumpEdit(int direction) {
            Pause();
            double best=direction>0?project.Duration:0,offset=0;
            Action<double> consider=t=>{
                if(t>=0 && direction*(t-position)>.0001 && direction*(t-best)<0) best=t;
            };
            foreach(var clip in project.Clips) {
                consider(offset);
                foreach(var mark in project.Marks.Where(clip.Contains)) consider(offset+clip.At(mark));
                offset+=clip.Length;
            }
            foreach(var span in camera.Spans) consider(span.Start);
            Seek(best);
        }
        AutoZoom.Span MotionAt(Point point) {
            if(project==null || camera==null || point.Y<motionTop+8 || point.Y>motionTop+48 || timeline.ActualWidth<=0) return null;
            double t=point.X*project.Duration/timeline.ActualWidth;
            return camera.Spans.LastOrDefault(s=>s.Start<=t && s.EffectEnd>=t);
        }
        void RemoveMotion(AutoZoom.Span span) {
            Pause(); Remember();
            if(span.Manual) project.Shots.Remove(span.Shot);
            else foreach(var click in span.Triggers) click.SkipZoom=true;
            selectedShot=null; selectedAuto=null;
            Update(); Status("已移除运镜，按 Ctrl + Z 撤销。");
        }
        void RemoveSelection() {
            if(HasMotion) {
                if(selectedAuto!=null) RemoveMotion(selectedAuto);
                else { Pause(); Remember(); project.Shots.Remove(selectedShot); selectedShot=null; Update(); }
                return;
            }
            if(tab==2 && chosen!=null) {
                Pause(); Remember(); project.Captions.Remove(chosen); chosen=null; Update(); return;
            }
            if(selection!=null) {
                Pause(); Remember(); project.Layers.Remove(selection); selection=null; Update(); return;
            }
            Cut("D");
        }
        bool HandleMotion(MouseButtonEventArgs e) {
            var pt=e.GetPosition(timeline);
            if(pt.Y<motionTop || pt.Y>=motionTop+56) return false;
            var span=MotionAt(pt);
            Pause();
            double unit=timeline.ActualWidth/project.Duration;
            Seek(pt.X/unit);
            if(span==null) {
                selectedShot=null; selectedAuto=null;
                if(e.ClickCount==2) AddZoomShot();
                else { Panels(); DrawTimeline(); }
                return true;
            }
            SelectMotion(span);
            dragMotion=span; dragX=pt.X; dragDelta=0;
            double edge=Math.Min(8,(span.End-span.Start)*unit/3);
            dragEdge=pt.X-span.Start*unit<=edge?-1:span.End*unit-pt.X<=edge?1:0;
            motionStart=span.Start; motionEnd=span.End;
            timeline.CaptureMouse();
            return true;
        }
        void DragMotion(double x) {
            dragDelta=x-dragX;
            var span=dragMotion;
            double delta=Math.Round(dragDelta*project.Duration/timeline.ActualWidth*project.Fps)/project.Fps;
            double min=Math.Min(.05,span.End-span.Start);
            if(dragEdge<0) motionStart=Math.Max(Math.Max(0,span.End-60),Math.Min(span.End-min,span.Start+delta));
            else if(dragEdge>0) motionEnd=Math.Min(Math.Min(project.Duration,span.Start+60),Math.Max(span.Start+min,span.End+delta));
            else {
                delta=Math.Max(-span.Start,Math.Min(project.Duration-span.End,delta));
                motionStart=span.Start+delta; motionEnd=span.End+delta;
            }
            double unit=timeline.ActualWidth/project.Duration;
            foreach(var box in timeline.Children.OfType<Border>().Where(b=>b.Tag==span)) {
                bool tail=box.Child is Canvas;
                Canvas.SetLeft(box,(tail?motionEnd:motionStart)*unit);
                box.Width=Math.Max(1,(tail?Math.Min(span.Exit,project.Duration-motionEnd):motionEnd-motionStart)*unit);
            }
            Status("运镜  "+ShortTime(motionStart)+" – "+ShortTime(motionEnd)+"    Esc 取消");
        }
        void FinishMotion(bool cancel) {
            var span=dragMotion; dragMotion=null;
            if(cancel || Math.Abs(dragDelta)<3 || (motionStart==span.Start && motionEnd==span.End)) { DrawTimeline(); return; }
            if(motionEnd-motionStart<.04 || motionEnd-motionStart>60) {
                DrawTimeline(); Status("手动运镜时长需在 0.04 到 60 秒之间。"); return;
            }
            Remember();
            selectedAuto=null;
            if(span.Manual) selectedShot=span.Shot;
            else {
                foreach(var click in span.Triggers) click.SkipZoom=true;
                selectedShot=new ZoomShot{X=span.X,Y=span.Y,Scale=span.Scale,Easing=span.Easing,
                    Enter=Math.Min(2,span.Enter),Exit=Math.Max(.05,Math.Min(2,span.Exit))};
                project.Shots.Add(selectedShot);
            }
            selectedShot.Start=motionStart; selectedShot.End=motionEnd;
            position=motionStart; Update();
        }
    }
}
