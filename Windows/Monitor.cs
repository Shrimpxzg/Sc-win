using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Path=System.IO.Path;

namespace DogSC {
    partial class Studio {
        readonly Dictionary<Layer,FrameworkElement> elements=new Dictionary<Layer,FrameworkElement>();
        readonly HashSet<Layer> running=new HashSet<Layer>();
        bool syncTracks,focused;
        PointerTrack pointers;
        static SolidColorBrush Ink(string hex) {return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));}
        string Folder { get { return Path.GetDirectoryName(media.PathName); } }
        static MediaElement LayerPlayer(FrameworkElement element) {
            var host=element as Border;
            return host==null?null:host.Child as MediaElement;
        }
        void ResetLayers() {
            foreach(var el in elements.Values) {
                var track=LayerPlayer(el);
                if(track!=null) track.Close();
            }
            Get<Canvas>("Overlays").Children.Clear();
            elements.Clear(); running.Clear();
        }
        static BitmapImage Bitmap(string path) {
            var img=new BitmapImage();
            img.BeginInit(); img.CacheOption=BitmapCacheOption.OnLoad; img.UriSource=new Uri(path); img.EndInit();
            img.Freeze(); return img;
        }
        void BuildLayers() {
            // Timing and style edits only change Preview. Keep the existing decoders open.
            if(elements.Keys.SequenceEqual(project.Layers.Where(l=>!l.Hidden))) return;
            ResetLayers();
            foreach(var layer in project.Layers.Where(x=>!x.Hidden)) {
                var l=layer;
                FrameworkElement el;
                if (l.Kind=="mask" || l.Kind=="spot") el=new System.Windows.Shapes.Path { Fill=l.Kind=="mask"?Brushes.Black:Ink("#88000000") };
                else if (l.Kind=="blur") {
                    var brush=new VisualBrush(Get<Grid>("Screen")){ViewboxUnits=BrushMappingMode.Absolute,Stretch=Stretch.Fill};
                    el=new Border{Background=Brushes.Black,ClipToBounds=true,
                        Child=new Border{Background=brush,Effect=new BlurEffect{KernelType=KernelType.Box}}};
                }
                else if(l.Kind=="title") {
                    var label=new TextBlock {Foreground=Brushes.White,FontWeight=FontWeights.Bold,Text=l.Label,TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap};
                    el=new Border { Child=label, CornerRadius=new CornerRadius(8), Padding=new Thickness(12,5,12,5), Background=Brushes.Transparent };
                }
                else {
                    string file=Path.Combine(Folder,l.File);
                    if(!File.Exists(file)) { Status("缺少素材  "+l.Label); continue; }
                    if(l.Kind=="image") el=new Border { Child=new Image { Source=Bitmap(file), Stretch=Stretch.UniformToFill } };
                    else {
                        var track=new MediaElement {LoadedBehavior=MediaState.Manual,UnloadedBehavior=MediaState.Manual,
                            ScrubbingEnabled=true,Stretch=Stretch.UniformToFill,IsMuted=!l.Sound,Volume=0 };
                        track.MediaFailed+=(s,e)=>Status("无法预览  "+l.Label);
                        track.MediaOpened+=(s,e)=>{ if(project!=null) {syncTracks=true; Preview();} };
                        track.Source=new Uri(file); track.Play(); track.Pause();
                        el=new Border { Child=track };
                    }
                }
                el.MouseLeftButtonDown+=(s,e)=>{
                    Pause(); selection=l; Tab(l.Sound?3:l.Kind=="title"?1:0); e.Handled=true;
                };
                elements[l]=el; Get<Canvas>("Overlays").Children.Add(el);
            }
            syncTracks=true;
        }
        void Preview() {
            if(project==null || camera==null || active>=project.Clips.Count) return;
            if(cropMode) { PreviewCrop(); return; }
            Get<Canvas>("Overlays").Visibility=Visibility.Visible;
            Get<Canvas>("PointerPlane").Visibility=Visibility.Visible;
            Get<Canvas>("MockupOverlay").Visibility=Visibility.Visible;
            var comp=new Composition(project,media,false);
            var view=Get<Grid>("Viewport"); var stage=Get<Grid>("Stage"); var screen=Get<Grid>("Screen");
            var matte=Get<Border>("Matte");
            double k=Math.Min(view.ActualWidth/comp.W,view.ActualHeight/comp.H);
            if(k<=0) return;
            double w=stage.Width=comp.W*k,h=stage.Height=comp.H*k;
            if(!playing || syncTracks || w!=lastW || h!=lastH) {
                var colors=Composition.Colors[project.Theme];
                stage.Background=new LinearGradientBrush(Ink(colors[0]).Color,Ink(colors[1]).Color,45);
                if(project.Wallpaper!=null) {
                    var path=Path.Combine(Folder,project.Wallpaper);
                    if(path!=wallpaperPath && File.Exists(path)) {
                        wallpaperPath=path;wallpaper=new ImageBrush(Bitmap(path)){Stretch=Stretch.UniformToFill};
                    }
                    if(path==wallpaperPath)stage.Background=wallpaper;
                }
                matte.Width=screen.Width=comp.Frame.Width*k; matte.Height=screen.Height=comp.Frame.Height*k;
                matte.CornerRadius=new CornerRadius(comp.Radius*k);
                matte.Effect=project.Shadow && (comp.Frame.Width!=comp.W || comp.Frame.Height!=comp.H)?
                    new DropShadowEffect {BlurRadius=h*.055,ShadowDepth=h*.012,Opacity=.45,Direction=270}:null;
                screen.Clip=new RectangleGeometry(new Rect(0,0,screen.Width,screen.Height),comp.Radius*k,comp.Radius*k);
                RenderMockup(comp,k);
                screen.Effect=project.SoftFocus>.01?new BlurEffect { Radius=Math.Max(.4,project.SoftFocus/100.0*screen.Height*.012), KernelType=KernelType.Gaussian }:null;
                lastW=w; lastH=h;
                var vignette=Get<Border>("VignetteOverlay");
                vignette.Width=screen.Width; vignette.Height=screen.Height;
                vignette.CornerRadius=new CornerRadius(comp.Radius*k);
                if(project.Vignette>.01) {
                    var radial=new RadialGradientBrush { GradientOrigin=new Point(.5,.5), Center=new Point(.5,.5), RadiusX=.72, RadiusY=.72 };
                    radial.GradientStops.Add(new GradientStop(Color.FromArgb(0,0,0,0),.42));
                    radial.GradientStops.Add(new GradientStop(Color.FromArgb((byte)Math.Min(235,project.Vignette*2.35),0,0,0),1));
                    vignette.Background=radial; vignette.Visibility=Visibility.Visible;
                } else { vignette.Background=null; vignette.Visibility=Visibility.Collapsed; }
                lastVignette=project.Vignette;
            } else if(lastVignette!=project.Vignette) {
                var vignette=Get<Border>("VignetteOverlay");
                if(project.Vignette>.01) {
                    var radial=new RadialGradientBrush { GradientOrigin=new Point(.5,.5), Center=new Point(.5,.5), RadiusX=.72, RadiusY=.72 };
                    radial.GradientStops.Add(new GradientStop(Color.FromArgb(0,0,0,0),.42));
                    radial.GradientStops.Add(new GradientStop(Color.FromArgb((byte)Math.Min(235,project.Vignette*2.35),0,0,0),1));
                    vignette.Background=radial; vignette.Visibility=Visibility.Visible;
                } else { vignette.Background=null; vignette.Visibility=Visibility.Collapsed; }
                lastVignette=project.Vignette;
            }
            int cropW=project.CropW_Pixels(media.Width),cropH=project.CropH_Pixels(media.Height);
            int cropBaseX=project.CropX_Pixels(media.Width,cropW),cropBaseY=project.CropY_Pixels(media.Height,cropH);
            var crop=camera.Frame(position,cropW,cropH);
            double left=cropBaseX+crop.Left,top=cropBaseY+crop.Top,fw=crop.Width,fh=crop.Height;
            double sx=media.Width/fw,sy=media.Height/fh;
            double tx=left*screen.Width/fw,ty=top*screen.Height/fh;
            player.RenderTransform=new MatrixTransform(project.Flip?-sx:sx,0,0,sy,project.Flip?screen.Width+tx:-tx,-ty);
            var clip=project.Clips[active];
            double source=clip.Source(position-activeOffset);
            var pointer=pointers==null?null:pointers.At(project,comp,media,crop,clip,source);
            Visible("Arrow",pointer!=null);Visible("Pulse",pointer!=null && pointer.Opacity>0);
            if(pointer!=null) {
                var arrow=Get<System.Windows.Shapes.Path>("Arrow");
                if((arrow.Tag as string)!=pointer.Shape) { arrow.Data=PointerShapes.Geometry(pointer.Shape); arrow.Tag=pointer.Shape; }
                arrow.RenderTransform=new ScaleTransform(pointer.Size*k,pointer.Size*k);
                double anchorX,anchorY; PointerShapes.Anchor(pointer.Shape,out anchorX,out anchorY);
                Canvas.SetLeft(arrow,k*pointer.X-pointer.Size*k*anchorX);
                Canvas.SetTop(arrow,k*pointer.Y-pointer.Size*k*anchorY);
                var ring=Get<Ellipse>("Pulse"); ring.Opacity=pointer.Opacity;
                ring.Width=ring.Height=2*k*pointer.Ring;ring.StrokeThickness=Math.Max(1,k*pointer.Size*.075);
                Canvas.SetLeft(ring,k*(pointer.X-pointer.Ring)); Canvas.SetTop(ring,k*(pointer.Y-pointer.Ring));
            }
            var intro=Get<Border>("IntroOverlay");
            if(project.IntroFade && position<.5) {
                double u=Math.Max(0,Math.Min(1,position/.5));
                intro.Width=w; intro.Height=h; intro.Opacity=1-(u*u*(3-2*u)); intro.Visibility=Visibility.Visible;
            } else intro.Visibility=Visibility.Collapsed;
            double volume=Get<Slider>("Monitor").Value;
            player.Volume=Math.Min(1,project.Volume*volume);
            player.IsMuted=project.Mute || voice!=null || !project.PrimaryAudio(project.Find(clip.Start),media.Audio);
            foreach(var pair in elements) {
                var l=pair.Key; var el=pair.Value;
                bool visible=l.Contains(source);
                el.Visibility=visible?Visibility.Visible:Visibility.Hidden;
                var track=LayerPlayer(el);
                if(track!=null) {
                    if(!visible) {
                        if(running.Remove(l)) track.Pause();
                        continue;
                    }
                    double local=source-l.Start+l.Offset;
                    track.Volume=Math.Min(1,volume*l.Volume); track.IsMuted=!l.Sound || project.Mute || voice!=null;
                    track.SpeedRatio=project.Clips[active].Speed;
                    if(syncTracks || !running.Contains(l) || Math.Abs(track.Position.TotalSeconds-local)>.32)
                        track.Position=TimeSpan.FromSeconds(local);
                    if(playing && running.Add(l)) track.Play();
                    if(!playing && running.Remove(l)) track.Pause();
                }
                if(!visible) continue;
                if(l.Sound) {el.Width=el.Height=1; el.Opacity=0;continue;}
                var box=comp.Box(l);
                if(l.Kind=="blur") {
                    el.Width=box.Width*k; el.Height=box.Height*k;
                    Canvas.SetLeft(el,box.X*k); Canvas.SetTop(el,box.Y*k);
                    var patch=(Border)((Border)el).Child;
                    ((VisualBrush)patch.Background).Viewbox=new Rect((box.X-comp.Frame.X)*k,(box.Y-comp.Frame.Y)*k,el.Width,el.Height);
                    ((BlurEffect)patch.Effect).Radius=Math.Min(100,Math.Max(1,l.Blur*k*2));
                } else if(l.Kind=="title") {
                    var frame=(Border)el;
                    var title=(TextBlock)frame.Child;
                    double fontSize=Math.Max(10,h*.073*l.TitleSize/100);
                    title.FontSize=fontSize; title.Text=l.Label;
                    title.Foreground=Ui.Brush(string.IsNullOrEmpty(l.TitleColor)?"#FFFFFF":l.TitleColor);
                    title.Effect=l.TitleShadow?new DropShadowEffect { BlurRadius=Math.Max(3,fontSize*.22), ShadowDepth=Math.Max(1,fontSize*.06), Opacity=.7, Color=Colors.Black }:null;
                    frame.Background=l.TitleBg>0?new SolidColorBrush(Color.FromArgb((byte)Math.Min(255,l.TitleBg*2.55),0,0,0)):Brushes.Transparent;
                    frame.Padding=new Thickness(fontSize*.34,fontSize*.12,fontSize*.34,fontSize*.16);
                    frame.Width=w;
                    frame.Measure(new Size(w,double.PositiveInfinity));
                    double frameHeight=frame.DesiredSize.Height;
                    Canvas.SetLeft(frame,0);
                    Canvas.SetTop(frame,h/2-frameHeight/2);
                    double local=source-l.Start, duration=Math.Max(.001,l.End-l.Start), edge=Math.Min(.22,Math.Max(.08,duration*.28));
                    double fade=Math.Min(1,Math.Min(local/edge,Math.Max(0,(duration-local)/edge)));
                    double slide=0, miniScale=1;
                    if(l.TitleAnim==2) {
                        double u=Math.Min(1,Math.Max(0,local/.22));
                        slide=(1-(u*(2-u)))*Math.Min(28,h*.045);
                    } else if(l.TitleAnim==3) {
                        double u=Math.Min(1,Math.Max(0,local/.22));
                        miniScale=.86+.14*(u*(2-u));
                    }
                    frame.Opacity=l.TitleAnim==0?1:Math.Max(0,Math.Min(1,fade));
                    frame.RenderTransformOrigin=new Point(.5,.5);
                    var group=new TransformGroup();
                    group.Children.Add(new ScaleTransform(miniScale,miniScale));
                    group.Children.Add(new TranslateTransform(0,slide));
                    frame.RenderTransform=group;
                } else if(l.Kind=="mask" || l.Kind=="spot") {
                    Geometry g=new RectangleGeometry(new Rect(box.X*k,box.Y*k,box.Width*k,box.Height*k));
                    if(l.Kind=="spot") g=new CombinedGeometry(GeometryCombineMode.Exclude,new RectangleGeometry(new Rect(0,0,w,h)),g);
                    ((System.Windows.Shapes.Path)el).Data=g;
                } else {
                    el.Width=box.Width*k; el.Height=box.Height*k;
                    Canvas.SetLeft(el,box.X*k); Canvas.SetTop(el,box.Y*k);
                    double corner=Composition.Corner(l,box)*k;
                    el.Clip=new RectangleGeometry(new Rect(0,0,el.Width,el.Height),corner,corner);
                    el.RenderTransform=l.Mirror?new ScaleTransform(-1,1,el.Width/2,0):null;
                    if(el is Border && (l.Kind=="image" || l.Kind=="video")) {
                        var host=(Border)el;
                        host.BorderThickness=new Thickness(l.Outline>0?Math.Max(1.5,box.Width*k*l.Outline/100.0):0);
                        host.BorderBrush=Ui.Brush(string.IsNullOrEmpty(l.OutlineColor)?"#FFFFFF":l.OutlineColor);
                        host.CornerRadius=new CornerRadius(corner);
                        host.Effect=l.LayerShadow?new DropShadowEffect { BlurRadius=Math.Max(8,box.Height*k*.16), ShadowDepth=Math.Max(2,box.Height*k*.04), Direction=270, Opacity=.45, Color=Colors.Black }:null;
                    }
                }
            }
            syncTracks=false;
            var sub=project.Captions.FirstOrDefault(x=>x.Contains(source));
            Visible("Subtitle",sub!=null);
            if(sub!=null) {
                var label=Get<TextBlock>("Subtitle");
                label.Text=project.Bilingual?sub.Text:sub.Text.Split('\n')[0];
                label.FontSize=Math.Max(8,h*project.CaptionSize/100);
                label.Background=new SolidColorBrush(Color.FromArgb((byte)(project.CaptionOpacity*2.55),0,0,0));
                label.Margin=new Thickness(5,0,5,h*project.CaptionBottom/100);
            }
        }
        Ellipse headKnob;
        double lastW,lastH,lastVignette=-1;
        string wallpaperPath;
        ImageBrush wallpaper;
        bool cropMode, cropGuides;
        Rect cropEdit = new Rect(0,0,1,1);
        int cropDrag;
        Point cropDragStart;
        Rect cropDragRect;
        void BeginCrop() {
            if(project==null || busy || cropMode) return;
            Pause();
            cropMode=true;
            cropEdit=new Rect(project.CropX,project.CropY,project.CropW,project.CropH);
            cropGuides=Get<UniformGrid>("Guides").IsVisible;
            Visible("Guides",false);
            Visible("CropBar",true);
            Get<Border>("StatusHost").Visibility=Visibility.Collapsed;
            var overlay=Get<Canvas>("CropOverlay");
            overlay.Visibility=Visibility.Visible;
            Preview();
        }
        void ExitCrop() {
            if(!cropMode) return;
            cropMode=false; cropDrag=0;
            var overlay=Get<Canvas>("CropOverlay");
            if(overlay.IsMouseCaptured) overlay.ReleaseMouseCapture();
            overlay.Visibility=Visibility.Collapsed;
            Visible("CropBar",false);
            Visible("Guides",cropGuides);
            Get<Border>("StatusHost").Visibility=Visibility.Visible;
        }
        void ApplyCrop() {
            if(!cropMode) return;
            var rect=cropEdit;
            ExitCrop();
            Remember();
            project.CropX=Math.Max(0,Math.Min(.95,rect.X));
            project.CropY=Math.Max(0,Math.Min(.95,rect.Y));
            project.CropW=Math.Max(.05,Math.Min(1,rect.Width));
            project.CropH=Math.Max(.05,Math.Min(1,rect.Height));
            if(project.CropX+project.CropW>1) project.CropW=1-project.CropX;
            if(project.CropY+project.CropH>1) project.CropH=1-project.CropY;
            Update();
            Status("裁剪已应用，可随时按 Ctrl+Z 撤销。");
        }
        void CancelCrop() {
            if(!cropMode) return;
            ExitCrop();
            if(project!=null) Update();
            Status("已取消裁剪。");
        }
        void RenderMockup(Composition comp,double k) {
            var canvas=Get<Canvas>("MockupOverlay");
            canvas.Children.Clear();
            if(project.Mockup<=0) return;
            canvas.Width=comp.W*k; canvas.Height=comp.H*k;
            var r=comp.Frame; double x=r.X*k,y=r.Y*k,w=r.Width*k,h=r.Height*k,min=Math.Min(w,h);
            if(project.Mockup==1) {
                double b=Math.Max(4,min*.055);
                var bevel=new Border { Width=w+b*2.2, Height=h+b*2.2, CornerRadius=new CornerRadius(Math.Max(4,comp.Radius*k+b*.7)),
                    Background=new LinearGradientBrush(Ui.Brush("#2C2E34").Color,Ui.Brush("#141518").Color,90), BorderBrush=Ui.Brush("#464A52"), BorderThickness=new Thickness(1) };
                Canvas.SetLeft(bevel,x-b*1.1); Canvas.SetTop(bevel,y-b*1.1); canvas.Children.Add(bevel);
                var dot=new Ellipse { Width=Math.Max(4,b*.24), Height=Math.Max(4,b*.24), Fill=Ui.Brush("#50545C") };
                Canvas.SetLeft(dot,x+w/2-b*.12); Canvas.SetTop(dot,y-b*.78); canvas.Children.Add(dot);
                double baseY=y+h+b*.65;
                var baseBar=new Border { Width=w+b*5.4, Height=Math.Max(5,b*1.15), CornerRadius=new CornerRadius(b*.32),
                    Background=new LinearGradientBrush(Ui.Brush("#E0E2E7").Color,Ui.Brush("#9497A0").Color,90) };
                Canvas.SetLeft(baseBar,x-b*2.7); Canvas.SetTop(baseBar,y+h+b*.55); canvas.Children.Add(baseBar);
                var notch=new Border { Width=baseBar.Width*.16, Height=Math.Max(2,b*.22), CornerRadius=new CornerRadius(b*.1), Background=Ui.Brush("#787C86") };
                Canvas.SetLeft(notch,x+w/2-notch.Width/2); Canvas.SetTop(notch,baseY-b*.1); canvas.Children.Add(notch);
            } else {
                double b=Math.Max(5,min*.065);
                var outer=new Border { Width=w+2*b, Height=h+b*2.25, CornerRadius=new CornerRadius(Math.Max(6,comp.Radius*k+b*.95)),
                    Background=new LinearGradientBrush(Ui.Brush("#2A2C32").Color,Ui.Brush("#101114").Color,90) };
                Canvas.SetLeft(outer,x-b); Canvas.SetTop(outer,y-b*1.15); canvas.Children.Add(outer);
                var speaker=new Border { Width=w*.22, Height=Math.Max(2,b*.2), CornerRadius=new CornerRadius(b*.1), Background=Ui.Brush("#484B54") };
                Canvas.SetLeft(speaker,x+w/2-speaker.Width/2); Canvas.SetTop(speaker,y-b*.72); canvas.Children.Add(speaker);
                var dot=new Ellipse { Width=Math.Max(4,b*.24), Height=Math.Max(4,b*.24), Fill=Ui.Brush("#545C6E") };
                Canvas.SetLeft(dot,x+w/2+w*.17-b*.12); Canvas.SetTop(dot,y-b*.76); canvas.Children.Add(dot);
                var side=new Border { Width=Math.Max(2,b*.34), Height=h*.14, CornerRadius=new CornerRadius(b*.12), Background=Ui.Brush("#34363C") };
                Canvas.SetLeft(side,x+w+b*.1); Canvas.SetTop(side,y+h*.24); canvas.Children.Add(side);
            }
        }
        void PreviewCrop() {
            var view=Get<Grid>("Viewport"); var stage=Get<Grid>("Stage"); var screen=Get<Grid>("Screen"); var matte=Get<Border>("Matte");
            double k=Math.Min(view.ActualWidth/media.Width,view.ActualHeight/media.Height);
            if(k<=0) return;
            double w=stage.Width=media.Width*k,h=stage.Height=media.Height*k;
            matte.Width=w; matte.Height=h; matte.CornerRadius=new CornerRadius(0); matte.Effect=null;
            screen.Width=w; screen.Height=h; screen.Clip=null;
            stage.Background=Brushes.Black;
            player.RenderTransform=new MatrixTransform(k,0,0,k,0,0);
            Get<Canvas>("Overlays").Visibility=Visibility.Collapsed;
            Get<TextBlock>("Subtitle").Visibility=Visibility.Collapsed;
            Get<Border>("VignetteOverlay").Visibility=Visibility.Collapsed;
            Get<Canvas>("PointerPlane").Visibility=Visibility.Collapsed;
            Get<Canvas>("MockupOverlay").Visibility=Visibility.Collapsed;
            Get<Border>("IntroOverlay").Visibility=Visibility.Collapsed;
            var overlay=Get<Canvas>("CropOverlay");
            overlay.Width=w; overlay.Height=h;
            RenderCropOverlay();
        }
        void AddCropRect(Canvas canvas,double x,double y,double w,double h,Brush fill) {
            if(w<=0 || h<=0) return;
            var rect=new System.Windows.Shapes.Rectangle { Width=w, Height=h, Fill=fill, IsHitTestVisible=false };
            Canvas.SetLeft(rect,x); Canvas.SetTop(rect,y); canvas.Children.Add(rect);
        }
        void AddCropHandle(Canvas canvas,double x,double y,double size) {
            var handle=new Border { Width=size, Height=size, Background=Brushes.White, BorderBrush=Ui.Brush("#B9812F"), BorderThickness=new Thickness(2), CornerRadius=new CornerRadius(4), IsHitTestVisible=false };
            Canvas.SetLeft(handle,x-size/2); Canvas.SetTop(handle,y-size/2); canvas.Children.Add(handle);
        }
        void RenderCropOverlay() {
            if(!cropMode) return;
            var canvas=Get<Canvas>("CropOverlay");
            double w=canvas.ActualWidth,h=canvas.ActualHeight;
            if(w<=0 || h<=0) return;
            canvas.Children.Clear();
            double x=cropEdit.X*w,y=cropEdit.Y*h,cw=cropEdit.Width*w,ch=cropEdit.Height*h;
            var dim=Ui.Brush("#8C000000");
            AddCropRect(canvas,0,0,w,y,dim);
            AddCropRect(canvas,0,y+ch,w,Math.Max(0,h-y-ch),dim);
            AddCropRect(canvas,0,y,x,ch,dim);
            AddCropRect(canvas,x+cw,y,Math.Max(0,w-x-cw),ch,dim);
            var frame=new System.Windows.Shapes.Rectangle { Width=Math.Max(1,cw), Height=Math.Max(1,ch), Stroke=Brushes.White, StrokeThickness=2, Fill=Brushes.Transparent, IsHitTestVisible=false };
            Canvas.SetLeft(frame,x); Canvas.SetTop(frame,y); canvas.Children.Add(frame);
            for(int i=1;i<=2;i++) {
                double vx=x+cw*i/3.0, hy=y+ch*i/3.0;
                canvas.Children.Add(new Line { X1=vx, X2=vx, Y1=y, Y2=y+ch, Stroke=Ui.Brush("#66FFFFFF"), StrokeThickness=1, IsHitTestVisible=false });
                canvas.Children.Add(new Line { X1=x, X2=x+cw, Y1=hy, Y2=hy, Stroke=Ui.Brush("#66FFFFFF"), StrokeThickness=1, IsHitTestVisible=false });
            }
            AddCropHandle(canvas,x,y,14); AddCropHandle(canvas,x+cw,y,14);
            AddCropHandle(canvas,x+cw,y+ch,14); AddCropHandle(canvas,x,y+ch,14);
            AddCropHandle(canvas,x+cw/2,y,8); AddCropHandle(canvas,x+cw/2,y+ch,8);
            AddCropHandle(canvas,x,y+ch/2,8); AddCropHandle(canvas,x+cw,y+ch/2,8);
        }
        void BindCrop() {
            Clicked("CropMode",()=>BeginCrop());
            Clicked("CropApply",()=>ApplyCrop());
            Clicked("CropCancel",()=>CancelCrop());
            var canvas=Get<Canvas>("CropOverlay");
            canvas.SizeChanged += (s,e)=>{ if(cropMode) RenderCropOverlay(); };
            canvas.MouseLeftButtonDown += (s,e)=>{
                if(!cropMode || canvas.ActualWidth<=0 || canvas.ActualHeight<=0) return;
                var pt=e.GetPosition(canvas);
                double u=pt.X/canvas.ActualWidth,v=pt.Y/canvas.ActualHeight;
                double tx=18/canvas.ActualWidth,ty=18/canvas.ActualHeight;
                double l=cropEdit.X,t=cropEdit.Y,r=l+cropEdit.Width,b=t+cropEdit.Height;
                cropDrag=0;
                if(Math.Abs(u-l)<=tx && Math.Abs(v-t)<=ty) cropDrag=1;
                else if(Math.Abs(u-r)<=tx && Math.Abs(v-t)<=ty) cropDrag=2;
                else if(Math.Abs(u-r)<=tx && Math.Abs(v-b)<=ty) cropDrag=3;
                else if(Math.Abs(u-l)<=tx && Math.Abs(v-b)<=ty) cropDrag=4;
                else if(u>=l && u<=r && v>=t && v<=b) cropDrag=5;
                else cropDrag=6;
                cropDragStart=new Point(u,v); cropDragRect=cropEdit;
                if(cropDrag==6) { double px=Math.Min(1,Math.Max(0,u)),py=Math.Min(1,Math.Max(0,v)); cropEdit=new Rect(px,py,0,0); }
                canvas.CaptureMouse(); e.Handled=true;
            };
            canvas.MouseMove += (s,e)=>{
                if(!cropMode || !canvas.IsMouseCaptured || cropDrag==0) return;
                if(canvas.ActualWidth<=0 || canvas.ActualHeight<=0) return;
                var pt=e.GetPosition(canvas);
                double u=Math.Min(1,Math.Max(0,pt.X/canvas.ActualWidth)),v=Math.Min(1,Math.Max(0,pt.Y/canvas.ActualHeight));
                const double min=.05;
                if(cropDrag==5) {
                    double dx=u-cropDragStart.X,dy=v-cropDragStart.Y;
                    double nl=Math.Min(1-cropDragRect.Width,Math.Max(0,cropDragRect.X+dx));
                    double nt=Math.Min(1-cropDragRect.Height,Math.Max(0,cropDragRect.Y+dy));
                    cropEdit=new Rect(nl,nt,cropDragRect.Width,cropDragRect.Height);
                } else if(cropDrag>=1 && cropDrag<=4) {
                    double l=cropDragRect.X,t=cropDragRect.Y,r=l+cropDragRect.Width,b=t+cropDragRect.Height;
                    if(cropDrag==1) { l=Math.Min(r-min,Math.Max(0,u)); t=Math.Min(b-min,Math.Max(0,v)); }
                    else if(cropDrag==2) { r=Math.Max(l+min,Math.Min(1,u)); t=Math.Min(b-min,Math.Max(0,v)); }
                    else if(cropDrag==3) { r=Math.Max(l+min,Math.Min(1,u)); b=Math.Max(t+min,Math.Min(1,v)); }
                    else { l=Math.Min(r-min,Math.Max(0,u)); b=Math.Max(t+min,Math.Min(1,v)); }
                    cropEdit=new Rect(l,t,Math.Max(min,r-l),Math.Max(min,b-t));
                } else if(cropDrag==6) {
                    double x0=Math.Min(cropDragStart.X,u),y0=Math.Min(cropDragStart.Y,v);
                    double x1=Math.Max(cropDragStart.X,u),y1=Math.Max(cropDragStart.Y,v);
                    if(x1-x0<min) x1=Math.Min(1,x0+min);
                    if(y1-y0<min) y1=Math.Min(1,y0+min);
                    if(x1-x0<min) x0=Math.Max(0,x1-min);
                    if(y1-y0<min) y0=Math.Max(0,y1-min);
                    cropEdit=new Rect(x0,y0,Math.Max(min,x1-x0),Math.Max(min,y1-y0));
                }
                RenderCropOverlay();
            };
            canvas.MouseLeftButtonUp += (s,e)=>{
                if(canvas.IsMouseCaptured) canvas.ReleaseMouseCapture();
                cropDrag=0;
            };
            canvas.LostMouseCapture += (s,e)=>{ cropDrag=0; };
        }
        void FocusView() {
            focused=!focused;
            foreach(var id in new[]{"Library","Inspector","CutPanel","Rail"}) Visible(id,!focused);
            Get<Button>("FocusMode").Content=focused?"退出预览":"专注预览";
            Get<Border>("StatusHost").Margin=focused?new Thickness(0,0,0,16):new Thickness(0,0,0,Get<Border>("CutPanel").Height+52);
        }
        readonly Dictionary<string,BitmapSource> strips=new Dictionary<string,BitmapSource>();
        int filmVersion;
        void ResetPreviews() {
            filmVersion++;
            strips.Clear(); WaveformCache.Reset();
            pointers=null; activityTimes=null; camera=null;
            wallpaperPath=null; wallpaper=null;
            timeline.Children.Clear(); clipFrames.Clear(); lanes.Clear();
            head=null; headKnob=null;
        }
        async void LoadFilmstrip() {
            int version=++filmVersion;
            string dir=Folder;
            var sources=new[]{new Asset {File="screen.mp4",Duration=media.Duration}}.Concat(project.Assets).ToArray();
            foreach(var a in sources) {
                if(version!=filmVersion || project==null) return;
                if(strips.ContainsKey(a.File)) continue;
                string file=Path.Combine(dir,a.File);
                string name=Path.Combine(Path.GetTempPath(),"dogsc-"+Guid.NewGuid().ToString("N")+".jpg");
                try {
                    double span=a.Duration;
                    await Task.Run(()=>Media.Run("-threads 2 -i "+Media.Q(file)+" -an -vf \"fps="+Media.Num(12/span)+":round=up,scale=128:72,tile=12x1\" -frames:v 1 -q:v 5 "+Media.Q(name),dir));
                    if(version==filmVersion && project!=null && File.Exists(name)) {
                        strips[a.File]=Bitmap(name); DrawTimeline();
                    }
                } catch(Exception) { /* The editor remains usable without thumbnails. */ }
                finally { if(File.Exists(name)) File.Delete(name); }
            }
        }
        static FrameworkElement TrackLabel(string name,double height,string icon) {
            var row=new StackPanel { Orientation=Orientation.Horizontal, Height=height, VerticalAlignment=VerticalAlignment.Top, Margin=new Thickness(14,0,0,0) };
            if(icon!=null) {
                var glyph=Ui.Icon(icon,16,"#8A8B90");
                glyph.Margin=new Thickness(0,0,7,0);
                glyph.VerticalAlignment=VerticalAlignment.Center;
                row.Children.Add(glyph);
            }
            string shown=Loc.T(name);
            if(Loc.English && name.StartsWith("叠加 ")) shown="Overlay "+name.Substring(3);
            else if(Loc.English && name.StartsWith("声音 ")) shown="Audio "+name.Substring(3);
            row.Children.Add(new TextBlock { Text=shown, FontSize=12, FontWeight=FontWeights.SemiBold, Foreground=Ui.Brush("#55565B"), VerticalAlignment=VerticalAlignment.Center });
            return row;
        }
        Border AddPill(double x,double y,double width,double height,string text,string background,string foreground,object tag) {
            if(width<=0.8) return null;
            var pill=new Border {
                Width=Math.Max(1,width-2), Height=height, Background=Ui.Brush(background), CornerRadius=new CornerRadius(7), Tag=tag,
                BorderBrush=Brushes.Transparent, BorderThickness=new Thickness(1.5), ClipToBounds=true,
                Child=new TextBlock { Text=text, FontSize=11, FontWeight=FontWeights.SemiBold, Foreground=Ui.Brush(foreground),
                    Margin=new Thickness(8,0,6,0), VerticalAlignment=VerticalAlignment.Center, TextTrimming=TextTrimming.CharacterEllipsis }
            };
            if(tag!=null) pill.Cursor=Cursors.SizeWE;
            Canvas.SetLeft(pill,x+1); Canvas.SetTop(pill,y); timeline.Children.Add(pill);
            return pill;
        }
        void DrawWave(Canvas canvas,float[] peaks,double audioStart,double audioSpan,double width,double height,string color) {
            if(peaks==null || peaks.Length==0 || audioSpan<=0 || width<=1 || height<=1) return;
            var geometry=new StreamGeometry();
            using(var ctx=geometry.Open()) {
                double mid=height/2, maxHalf=height/2-1;
                for(double px=0; px<=width; px+=1.8) {
                    double t=audioStart+px/width*audioSpan;
                    int idx=(int)(t*WaveformCache.PeaksPerSecond);
                    if(idx<0 || idx>=peaks.Length) continue;
                    double half=Math.Max(.6,peaks[idx]*maxHalf);
                    ctx.BeginFigure(new Point(px,mid-half),false,false);
                    ctx.LineTo(new Point(px,mid+half),true,false);
                }
            }
            canvas.Children.Add(new System.Windows.Shapes.Path {
                Data=geometry, Stroke=Ui.Brush(color), StrokeThickness=1.3, StrokeStartLineCap=PenLineCap.Round, StrokeEndLineCap=PenLineCap.Round,
                SnapsToDevicePixels=true, IsHitTestVisible=false
            });
        }
        Border AddSoundPill(double x,double y,double width,double height,string text,string background,string foreground,Layer layer,double audioStart,double audioSpan) {
            if(width<=0.8) return null;
            string file=Path.Combine(Folder,layer.File);
            var peaks=WaveformCache.GetOrLoad(file);
            var content=new Grid { ClipToBounds=true };
            var wave=new Canvas { ClipToBounds=true, IsHitTestVisible=false, Margin=new Thickness(4,3,4,3) };
            if(peaks!=null && peaks.Length>0)
                DrawWave(wave,peaks,audioStart,audioSpan,Math.Max(1,width-10),Math.Max(1,height-6),layer.Hidden?"#66A0A1A5":"#7A24633F");
            content.Children.Add(wave);
            if(!string.IsNullOrEmpty(text)) content.Children.Add(new TextBlock {
                Text=text, FontSize=10.8, FontWeight=FontWeights.SemiBold, Foreground=Ui.Brush(foreground),
                Margin=new Thickness(7,0,5,0), VerticalAlignment=VerticalAlignment.Center, TextTrimming=TextTrimming.CharacterEllipsis
            });
            var pill=new Border {
                Width=Math.Max(1,width-2), Height=height, Background=Ui.Brush(background), CornerRadius=new CornerRadius(7), Tag=layer,
                BorderBrush=Brushes.Transparent, BorderThickness=new Thickness(1.5), ClipToBounds=true, Cursor=Cursors.SizeWE, Child=content
            };
            Canvas.SetLeft(pill,x+1); Canvas.SetTop(pill,y); timeline.Children.Add(pill);
            return pill;
        }
        void AddHair(double y,double width) {
            var line=new Line { X1=0, X2=width, Y1=y, Y2=y, Stroke=Ui.Brush("#14000000"), StrokeThickness=1, IsHitTestVisible=false };
            timeline.Children.Add(line);
        }
        double motionTop=160;
        readonly Dictionary<Layer,int> lanes=new Dictionary<Layer,int>();
        int PackLayers(bool audio) {
            var ends=new List<double>();
            foreach(var l in project.Layers.Where(x=>x.Sound==audio).OrderBy(x=>x.Start)) {
                int index=ends.FindIndex(t=>t<=l.Start+.00001);
                if(index<0){index=ends.Count;ends.Add(l.End);} else ends[index]=l.End;
                lanes[l]=index;
            }
            return ends.Count;
        }
        readonly List<Border> clipFrames=new List<Border>();
        static Brush ClipBorder(bool selected) { return Ui.Brush(selected?"#B9812F":"#26000000"); }
        void DrawTimeline() {
            if(project==null || timeline.ActualWidth<=0) return;
            timeline.Children.Clear(); lanes.Clear(); clipFrames.Clear();
            int overlays=PackLayers(false),voices=PackLayers(true);
            bool hasCaps=project.Captions.Count>0;
            const double ruler=30, mainTop=30, mainBottom=122, zoomH=56, capH=34, overlayH=36, audioH=42;
            double zoomTop=mainBottom;
            double y=zoomTop+zoomH;
            double capTop=y; if(hasCaps) y+=capH;
            double overlayTop=y; y+=overlays*overlayH;
            double audioTop=y; y+=voices*audioH;
            double total=y;
            motionTop=zoomTop;
            timeline.Height=total+6;

            var labels=Get<StackPanel>("TrackLabels");
            labels.Children.Clear();
            labels.Children.Add(new TextBlock { Height=ruler });
            labels.Children.Add(TrackLabel("画面",92,"canvas"));
            labels.Children.Add(TrackLabel("运镜",zoomH,"motion"));
            if(hasCaps) labels.Children.Add(TrackLabel("字幕",capH,"captions"));
            for(int j=0;j<overlays;j++) labels.Children.Add(TrackLabel(overlays>1?"叠加 "+(j+1):"叠加",overlayH,"copy"));
            for(int j=0;j<voices;j++) labels.Children.Add(TrackLabel(voices>1?"声音 "+(j+1):"声音",audioH,"speaker"));

            double duration=project.Duration, W=timeline.ActualWidth, unit=W/duration;
            // 标尺
            int ticks=Math.Max(2,(int)(W/92));
            for(int i=0;i<ticks;i++) {
                double tx=W*i/ticks;
                var tick=new Line { X1=tx, X2=tx, Y1=0, Y2=ruler, Stroke=Ui.Brush("#1A000000"), StrokeThickness=1, IsHitTestVisible=false };
                timeline.Children.Add(tick);
                var text=new TextBlock { Text=ShortTime(duration*i/ticks), FontSize=11, Foreground=Ui.Brush("#8A8B90"), IsHitTestVisible=false };
                Canvas.SetLeft(text,tx+5); Canvas.SetTop(text,5); timeline.Children.Add(text);
                double mid=tx+W/ticks/2;
                timeline.Children.Add(new Line { X1=mid, X2=mid, Y1=18, Y2=ruler, Stroke=Ui.Brush("#0D000000"), StrokeThickness=1, IsHitTestVisible=false });
            }
            AddHair(ruler,W); AddHair(mainBottom,W); AddHair(zoomTop+zoomH,W);
            if(hasCaps) AddHair(capTop+capH,W);
            for(int j=0;j<overlays;j++) AddHair(overlayTop+(j+1)*overlayH,W);
            for(int j=0;j<voices;j++) AddHair(audioTop+(j+1)*audioH,W);

            double x=0;
            for(int i=0;i<project.Clips.Count;i++) {
                var c=project.Clips[i];
                double width=c.Length*unit;
                bool selected=i==active;
                var asset=project.Find(c.Start); string file=asset==null?"screen.mp4":asset.File;
                var inner=new Canvas { ClipToBounds=true, Background=Ui.Brush("#2A2B30") };
                BitmapSource strip;
                if(strips.TryGetValue(file,out strip)) {
                    double span=asset==null?media.Duration:asset.Duration;
                    for(double dx=0;dx<width;dx+=135) {
                        double local=c.Start-(asset==null?0:asset.Origin)+dx/unit*c.Speed;
                        int idx=Math.Max(0,Math.Min(11,(int)(12*local/span)));
                        var tile=new Image { Source=new CroppedBitmap(strip,new Int32Rect(128*idx,0,128,72)), Width=136, Height=77, Stretch=Stretch.UniformToFill };
                        Canvas.SetLeft(tile,dx); inner.Children.Add(tile);
                    }
                }
                var badge=new Border {
                    Background=Ui.Brush("#A6000000"), CornerRadius=new CornerRadius(7), Padding=new Thickness(7,2,7,2),
                    HorizontalAlignment=HorizontalAlignment.Right, VerticalAlignment=VerticalAlignment.Top, Margin=new Thickness(0,6,6,0),
                    Child=new TextBlock { Text="第 "+(i+1)+" 段  ·  "+c.Length.ToString("0.0")+"s"+(c.Speed!=1?"   ×"+c.Speed:""),
                        Foreground=Brushes.White, FontSize=11, FontWeight=FontWeights.SemiBold }
                };
                var content=new Grid { ClipToBounds=true };
                content.Children.Add(inner); content.Children.Add(badge);
                var frame=new Border {
                    Tag=c, Child=content, CornerRadius=new CornerRadius(10), ClipToBounds=true,
                    BorderThickness=new Thickness(2), BorderBrush=ClipBorder(selected),
                    Width=Math.Max(2,width-2), Height=72, Cursor=Cursors.Hand
                };
                clipFrames.Add(frame);
                Canvas.SetTop(frame,mainTop+10); Canvas.SetLeft(frame,x+1); timeline.Children.Add(frame);

                foreach(var cap in project.Captions) {
                    double a=Math.Max(c.Start,cap.Start), b=Math.Min(c.End,cap.End);
                    if(b>a) {
                        var pill=AddPill(x+c.At(a)*unit,capTop+6,(b-a)*unit/c.Speed,22,cap.Text.Split('\n')[0],
                            chosen==cap?"#B9812F":"#EFE3CC",chosen==cap?"#FFFFFF":"#6B4A16",cap);
                        if(chosen==cap && pill!=null) pill.BorderBrush=Ui.Brush("#1D1D1F");
                    }
                }
                foreach(var l in project.Layers) {
                    double a=Math.Max(c.Start,l.Start), b=Math.Min(c.End,l.End);
                    if(b<=a) continue;
                    string bg,fg;
                    if(l.Hidden) { bg="#EDEDEA"; fg="#9A9BA0"; }
                    else if(l.Sound) { bg="#E3F2E8"; fg="#24633F"; }
                    else if(l.Kind=="title") { bg="#EFE3CC"; fg="#6B4A16"; }
                    else if(l.Kind=="mask") { bg="#ECECEA"; fg="#4A4B50"; }
                    else if(l.Kind=="spot") { bg="#F7EBD6"; fg="#7A5320"; }
                    else { bg="#E3F2E8"; fg="#24633F"; }
                    double laneY=(l.Sound?audioTop+(lanes.ContainsKey(l)?lanes[l]:0)*audioH:overlayTop+(lanes.ContainsKey(l)?lanes[l]:0)*overlayH)+ (l.Sound?8:6);
                    double laneH=l.Sound?26:24;
                    string name=l.Sound && l.Hidden?"已静音   "+l.Label:l.Label;
                    Border pill;
                    if(l.Sound) {
                        double localStart=l.Offset+(a-l.Start);
                        pill=AddSoundPill(x+c.At(a)*unit,laneY,(b-a)*unit/c.Speed,laneH,name,bg,fg,l,localStart,b-a);
                    } else pill=AddPill(x+c.At(a)*unit,laneY,(b-a)*unit/c.Speed,laneH,name,bg,fg,l);
                    if(pill!=null && l==selection) pill.BorderBrush=Ui.Brush("#B9812F");
                }
                // 标记
                foreach(double mark in project.Marks.Where(c.Contains)) {
                    double mx=x+c.At(mark)*unit;
                    var flag=new System.Windows.Shapes.Path { Data=Geometry.Parse("M0,0 H9 L6.5,4.5 L9,9 H0 Z"), Fill=Ui.Brush("#D9463B"), Cursor=Cursors.Hand, ToolTip="点击跳转，右击移除标记" };
                    double target=mx/unit;
                    flag.MouseLeftButtonDown+=(s,e)=>{ e.Handled=true; Pause(); Seek(target); };
                    flag.MouseRightButtonDown+=(s,e)=>{ e.Handled=true; Pause(); Remember(); project.Marks.Remove(mark); Update(); };
                    Canvas.SetLeft(flag,mx+1); Canvas.SetTop(flag,4); timeline.Children.Add(flag);
                    timeline.Children.Add(new Line { X1=mx, X2=mx, Y1=4, Y2=15, Stroke=Ui.Brush("#D9463B"), StrokeThickness=1.6, IsHitTestVisible=false });
                }
                x+=width;
            }
            // 运镜轨：使用与实际预览 / 导出相同的自动运镜规划结果
            var plan=camera ?? new AutoZoom(project);
            foreach(var span in plan.Spans) {
                double startT=Math.Max(0,Math.Min(duration,span.Start));
                double endT=Math.Max(startT,Math.Min(duration,span.End));
                double tailEnd=Math.Min(duration,Math.Max(endT,span.EffectEnd));
                double bx=startT*unit, bw=Math.Max(1,(endT-startT)*unit);
                bool tail=tailEnd>endT+0.02;
                var body=new Border {
                    Tag=span, Cursor=Cursors.Hand, Width=Math.Max(1,bw), Height=40, Background=Ui.Brush(span.Manual?"#E7D3A4":"#DCCBA7"), ToolTip=span.Manual?"手动运镜片段，右击可移除":"点击自动运镜，右击可移除",
                    CornerRadius=new CornerRadius(10,tail?0:10,tail?0:10,10), ClipToBounds=true,
                    BorderBrush=Ui.Brush((span.Manual?span.Shot==selectedShot:span==selectedAuto)?"#724704":"#B9812F"), BorderThickness=new Thickness(span.Manual || span==selectedAuto?1.5:0),
                    Child=new TextBlock { Text=span.Scale.ToString("0.0")+"×", FontSize=12, FontWeight=FontWeights.SemiBold, Foreground=Ui.Brush("#4E3D1B"),
                        HorizontalAlignment=HorizontalAlignment.Center, VerticalAlignment=VerticalAlignment.Center }
                };
                Canvas.SetLeft(body,bx); Canvas.SetTop(body,zoomTop+8); timeline.Children.Add(body);
                if(tail) {
                    double tw=Math.Max(1,(tailEnd-endT)*unit);
                    var hatch=new Canvas { Width=tw, Height=40, ClipToBounds=true };
                    for(double d=-44; d<tw+44; d+=8) {
                        hatch.Children.Add(new Line { X1=d, Y1=40, X2=d+44, Y2=0, Stroke=Ui.Brush("#55B9812F"), StrokeThickness=3.2 });
                    }
                    var tailBox=new Border { Tag=span, Width=tw, Height=40, CornerRadius=new CornerRadius(0,10,10,0), ClipToBounds=true, Child=hatch, IsHitTestVisible=true, ToolTip="运镜退出过渡" };
                    Canvas.SetLeft(tailBox,endT*unit); Canvas.SetTop(tailBox,zoomTop+8); timeline.Children.Add(tailBox);
                }
            }
            double hue=Math.Max(1,Math.Min(W-1,position*unit));
            head=AddLine(hue,0,total,Ui.Brush("#1D1D1F"),2);
            head.IsHitTestVisible=false;
            headKnob=new Ellipse { Width=12, Height=12, Fill=Ui.Brush("#1D1D1F"), IsHitTestVisible=false };
            Canvas.SetLeft(headKnob,hue-6); Canvas.SetTop(headKnob,0); timeline.Children.Add(headKnob);
        }
        Clip dragItem,clipboardClip;
        int dragFrom,dragEdge;
        double dragX,dragDelta;
        bool DragTrack(double x) {
            if(dragMotion!=null) { DragMotion(x); return true; }
            if(dragItem==null) return false;
            dragDelta=x-dragX;
            if(Math.Abs(dragDelta)<3) return true;
            double at=Math.Min(project.Duration,Math.Max(0,x/timeline.ActualWidth*project.Duration));
            head.X1=head.X2=x;
            Status((dragEdge==0?"移动到 ":"修剪到 ")+ShortTime(at)+"    Esc 取消");
            return true;
        }
        void FinishTrack(bool cancel) {
            if(dragMotion!=null) { FinishMotion(cancel); return; }
            var item=dragItem;dragItem=null;
            if(item==null) return;
            if(cancel || Math.Abs(dragDelta)<3 || dragFrom>=project.Clips.Count) {Display();return;}
            double target=Math.Max(0,Math.Min(project.Duration,(dragX+dragDelta)/timeline.ActualWidth*project.Duration));
            var clip=project.Clips[dragFrom];
            double delta=Math.Round(dragDelta/timeline.ActualWidth*project.Duration*clip.Speed*project.Fps)/project.Fps;
            bool primary=project.Clips.Contains(item);
            if(primary && dragEdge==0) {
                int to=project.Index(target);
                if(to!=dragFrom) {
                    Remember(); project.Clips.RemoveAt(dragFrom);project.Clips.Insert(to,item);
                    position=project.Offset(to);
                }
            } else {
                var asset=project.Find(item.Start);
                double lo=asset==null?0:asset.Origin,hi=asset==null?media.Duration:asset.Origin+asset.Duration;
                double a=item.Start,b=item.End;
                if(dragEdge<0) a=Math.Max(lo,a+delta);
                else if(dragEdge>0) b=Math.Min(hi,b+delta);
                else { delta=Math.Max(-a,Math.Min(project.Extent(media.Duration)-b,delta));a+=delta;b+=delta; }
                if(b-a<1.0/project.Fps-.00001 || a<0) {Display();return;}
                Remember();
                var layer=item as Layer;
                if(layer!=null && dragEdge<0 && (layer.Sound || layer.Kind=="video")) {
                    a=Math.Max(a,item.Start-layer.Offset);
                    layer.Offset+=a-item.Start;
                }
                item.Start=a;item.End=b;
                if(primary) position=project.Offset(dragFrom);
            }
            Update();Status("时间线已更新。");
        }
        bool HandleTrack(MouseButtonEventArgs e) {
            var el=e.OriginalSource as FrameworkElement;
            while(el!=null && el!=timeline && el.Tag==null) el=VisualTreeHelper.GetParent(el) as FrameworkElement;
            if(el==null || el.Tag==null || el.Tag is AutoZoom.Span) return false;
            Pause();
            var item=el.Tag as Clip;
            double x=e.GetPosition(timeline).X;
            double at=x/timeline.ActualWidth*project.Duration;
            double relative=e.GetPosition(el).X;
            int edge=relative<=7?-1:relative>=el.ActualWidth-7?1:0;
            int from=project.Index(at);
            Seek(at);
            if(item!=null && e.ClickCount==1) {
                dragItem=item; dragFrom=from; dragEdge=edge; dragX=x; dragDelta=0;
                timeline.CaptureMouse();
                Status("拖动片段边缘修剪，拖动中部移动，Esc 取消。");
            }
            if(item!=null && project.Clips.Contains(item)) {
                if(HasMotion || selection!=null || tab==2) {
                    selectedShot=null; selectedAuto=null; selection=null;
                    if(tab==2) Tab(0); else Panels();
                    DrawTimeline();
                }
                if(e.ClickCount==2) ToggleMark();
                return true;
            }
            chosen=el.Tag as Caption; selection=el.Tag as Layer;
            Tab(chosen!=null?2:selection.Sound?3:selection.Kind=="title"?1:0);
            DrawTimeline(); return true;
        }
    }
}
