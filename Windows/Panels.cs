using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Controls.Primitives;
using System.Collections.Generic;

namespace DogSC {
    partial class Studio {
        readonly string[] tabs={"素材","标题","字幕","声音","画面","助手"};
        int tab;
        Layer selection;
        Caption chosen;
        StackPanel list,props;
        void BindPanels() {
            win.PreviewMouseDown+=(s,e)=>{
                if(voice!=null && !Get<Button>("Voice").IsMouseOver) e.Handled=true;
            };
            list=Get<StackPanel>("Items"); props=Get<StackPanel>("Properties");
            for(int i=0;i<tabs.Length;i++) {
                int n=i;
                Clicked("Nav"+n,()=>{
                    if(n==tab && Get<Border>("Library").IsVisible) Visible("Library",false);
                    else { selection=null; Tab(n); }
                });
                int shape=n;
                Clicked("Ratio"+shape,()=>ChangeShape(shape));
            }
            Clicked("Collapse",()=>Visible("Library",false));
            BindCrop();
            Clicked("Prev",()=>{ Pause(); Seek(position-1.0/project.Fps); });
            Clicked("Next",()=>{ Pause(); Seek(position+1.0/project.Fps); });
            Clicked("Guide",()=>Visible("Guides",!Get<UniformGrid>("Guides").IsVisible));
            Clicked("FocusMode",FocusView);
            Clicked("Copy",()=>MoveClip(0)); Clicked("Left",()=>MoveClip(-1)); Clicked("Right",()=>MoveClip(1));
            Clicked("Redo",Redo); Clicked("AddSub",AddCaption); Clicked("Assist",()=>Tab(5)); Clicked("Voice",ToggleVoice);
            Clicked("Speech",()=>Analyze(true));
            Get<Slider>("Monitor").ValueChanged+=(s,e)=>Preview();
            var scroll=Get<ScrollViewer>("TimeScroll");
            Action zoom=()=>{
                timeline.Width=Math.Max(1,scroll.ActualWidth*Get<Slider>("TimeZoom").Value);
                if(project!=null) scroll.ScrollToHorizontalOffset(timeline.Width*position/project.Duration-scroll.ActualWidth/2);
            };
            scroll.ScrollChanged+=(s,e)=>{
                Get<TranslateTransform>("TrackShift").Y=-e.VerticalOffset;
            };
            scroll.SizeChanged+=(s,e)=>zoom();
            Get<Slider>("TimeZoom").ValueChanged+=(s,e)=>zoom();
        }
        void ChangeShape(int shape) {
            if(project==null) return;
            Pause(); Remember(); project.Shape=shape; Update();
        }
        void RatioState(int shape) {
            for(int i=0;i<6;i++) {
                var b=Get<Button>("Ratio"+i);
                bool on=i==shape;
                b.Background=on?Ui.Brush("#1D1D1F"):Brushes.Transparent;
                b.Foreground=on?Brushes.White:Ui.Brush("#55565B");
            }
        }
        void Tab(int n) {
            tab=n;
            if(focused) FocusView();
            Visible("Library",true); Panels();
        }
        void Redo() {
            if(redo.Count==0) return;
            Pause(); history.Add(Project.Json().Serialize(project));
            project=Project.Load(redo.Pop(),media.Duration); dirty=true;
            selection=null; chosen=null; Update(); Status("已重做。");
        }
        void MoveClip(int delta) {
            Pause();
            int dst=active+delta;
            if(dst<0 || dst>=project.Clips.Count) return;
            Remember();
            var c=project.Clips[active];
            if(delta==0) project.Clips.Insert(++dst,new Clip(c.Start,c.End){Speed=c.Speed});
            else {project.Clips.RemoveAt(active); project.Clips.Insert(dst,c);}
            position=project.Offset(dst); Update();
        }
        void Label(StackPanel panel,string name,bool strong=false) {
            panel.Children.Add(new TextBlock {Text=name,TextWrapping=TextWrapping.Wrap,FontSize=strong?13:12,
                Margin=new Thickness(2,strong?16:8,0,6),FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,
                Foreground=Ui.Brush(strong?"#1D1D1F":"#55565B")});
        }
        Button ActionRow(StackPanel panel,string title,Action act,bool selected=false) {
            var row=new Button {
                Style=(Style)win.FindResource("RowBtn"),
                Content=new TextBlock {Text=title,TextTrimming=TextTrimming.CharacterEllipsis,TextAlignment=TextAlignment.Left,FontSize=12.5},
                Height=34,Margin=new Thickness(0,0,0,5),ToolTip=title,
                HorizontalContentAlignment=HorizontalAlignment.Left,Foreground=Ui.Brush(selected?"#6B4A16":"#35363A")
            };
            if(selected) row.Background=Ui.Brush("#EFE3CC");
            row.Click+=(s,e)=>act(); panel.Children.Add(row); return row;
        }
        void Switch(string name,bool value,Action<bool> change) {
            var box=new CheckBox {Content=name,IsChecked=value,Style=(Style)win.FindResource("Switch"),Margin=new Thickness(0,7,0,7)};
            box.Click+=(s,e)=>{ Remember(); change(box.IsChecked==true); Update(); };
            props.Children.Add(box);
        }
        void Choice(StackPanel panel,string label,string[] options,int current,Action<int> act) {
            Label(panel,label);
            var combo=new ComboBox {ItemsSource=options,SelectedIndex=current,Height=34,Margin=new Thickness(0,0,0,10)};
            combo.SelectionChanged+=(s,e)=>{ if(combo.SelectedIndex>=0) {Pause();Remember();act(combo.SelectedIndex);Update();} };
            panel.Children.Add(combo);
        }
        void Slide(string title,double value,double min,double max,double step,Action<double> apply) {
            var header=new DockPanel {Margin=new Thickness(0,11,0,6)};
            var pill=new Border {Background=Ui.Brush("#F6F6F4"),CornerRadius=new CornerRadius(9),Padding=new Thickness(9,3,9,3),VerticalAlignment=VerticalAlignment.Center};
            var text=new TextBlock {Text=value.ToString("0.##"),Foreground=Ui.Brush("#1D1D1F"),FontSize=12,FontWeight=FontWeights.SemiBold};
            pill.Child=text;
            DockPanel.SetDock(pill,Dock.Right); header.Children.Add(pill);
            header.Children.Add(new TextBlock {Text=title,FontSize=12.5,Foreground=Ui.Brush("#55565B"),VerticalAlignment=VerticalAlignment.Center});
            var slider=new Slider {Minimum=min,Maximum=max,Value=value,TickFrequency=step,IsSnapToTickEnabled=true,Margin=new Thickness(0,0,0,6)};
            bool begun=false;
            slider.PreviewMouseLeftButtonDown+=(s,e)=>begun=false;
            slider.ValueChanged+=(s,e)=>{
                if(!begun) { Remember(); begun=true; }
                text.Text=e.NewValue.ToString("0.##"); apply(e.NewValue);
                Preview();
            };
            slider.LostMouseCapture+=(s,e)=>{begun=false; DrawTimeline();};
            props.Children.Add(header); props.Children.Add(slider);
        }
        void EditField(string title,string value,Action<string> setter) {
            Label(props,title);
            var input=new TextBox {Text=value,TextWrapping=TextWrapping.Wrap,MinHeight=34,AcceptsReturn=false,Margin=new Thickness(0,0,0,6)};
            bool changed=false;
            input.TextChanged+=(s,e)=>{ if(!changed) Remember(); changed=true; setter(input.Text); Preview(); };
            input.LostKeyboardFocus+=(s,e)=>{if(changed) {changed=false; DrawTimeline(); RefreshList();}};
            input.KeyDown+=(s,e)=>{ if(e.Key==Key.Enter){ Keyboard.ClearFocus(); e.Handled=true; }};
            props.Children.Add(input);
        }
        void Timing(Clip item) {
            Label(props,"素材起止时间（秒）");
            var row=new System.Windows.Controls.Primitives.UniformGrid { Columns=2, Margin=new Thickness(0,0,0,6)};
            var a=new TextBox {Text=item.Start.ToString("0.###"),Margin=new Thickness(0,0,3,0)};
            var b=new TextBox {Text=item.End.ToString("0.###"),Margin=new Thickness(3,0,0,0)};
            row.Children.Add(a); row.Children.Add(b); props.Children.Add(row);
            ActionRow(props,"应用起止时间",()=>{
                double start,end;
                if(!double.TryParse(a.Text,out start) || !double.TryParse(b.Text,out end) || !(start>=0 && end>start && end<=project.Extent(media.Duration)+.001)) {
                    Status("时间需在原始素材时长内，结束时间应大于开始时间。"); return;
                }
                Remember(); item.Start=start; item.End=end; Update();
            });
        }
        void AddCaption() {
            Pause(); double t=project.Source(position); var c=project.Clips[active];
            if(t>=c.End-.01) return;
            Remember(); chosen=new Caption {Text="新字幕",Start=t,End=Math.Min(c.End,t+2*c.Speed)};
            project.Captions.Add(chosen); Update();
        }
        void AddGraphic(string kind,string name) {
            Pause();
            var c=project.Clips[active];
            double at=Math.Min(c.End-.001,project.Source(position));
            Remember();
            selection=new Layer {Kind=kind,Label=name,Start=at,End=Math.Min(c.End,at+3*c.Speed),X=.34,Y=.4,Size=.33,Aspect=3};
            project.Layers.Add(selection); Update();
        }
        void RefreshList() {
            list.Children.Clear();
            if(tab==0) {
                ActionRow(list,"＋  追加到主画面",()=>ImportTrack("main",null));
                ActionRow(list,"＋  图片 / 视频画中画",()=>ImportTrack("overlay",null));
                ActionRow(list,"＋  遮挡隐私",()=>AddGraphic("mask","隐私遮挡"));
                ActionRow(list,"＋  聚光",()=>AddGraphic("spot","聚光"));
                Label(list,"主画面",true);
                for(int i=0;i<project.Clips.Count;i++) {
                    int index=i; var clip=project.Clips[i]; var a=project.Find(clip.Start);
                    ActionRow(list,(i+1).ToString("00")+"    "+(a==null?"原始录屏":a.Name)+"    "+ShortTime(clip.Length),()=>{
                        Pause();selection=null; Seek(project.Offset(index));Panels();
                    },selection==null && i==active);
                }
            } else if(tab==1) {
                ActionRow(list,"＋  居中标题",()=>AddGraphic("title","输入标题"));
                Label(list,"标题独立于字幕，显示在画面中央。");
            } else if(tab==2) {
                foreach(var c in project.Captions.OrderBy(x=>x.Start)) {
                    var cap=c;
                    double t=project.Output(c.Start);
                    if(t<0) {
                        var clip=project.Clips.FirstOrDefault(x=>x.Start>=cap.Start && x.Start<cap.End);
                        if(clip==null) continue; t=project.Output(clip.Start);
                    }
                    ActionRow(list,ShortTime(t)+"   "+c.Text.Split('\n')[0],()=>{
                        Pause(); chosen=cap; Seek(t); Panels(); DrawTimeline();
                    },chosen==c);
                }
            } else if(tab==3) {
                ActionRow(list,"＋  导入配乐或音效",()=>ImportTrack("audio",null));
                ActionRow(list,"●  从播放头录旁白",ToggleVoice);
                Label(list,"原版配乐与音效",true);
                foreach(string name in new[]{"Drift","NightRadio","Glass","Sweep"}) {
                    var file=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Soundtrack",name+".m4a");
                    if(File.Exists(file)) ActionRow(list,"＋   "+name,()=>ImportTrack("audio",file));
                }
            } else if(tab==4) {
                Choice(list,"画布比例",new[]{"适应素材","16 ∶ 9   横屏","9 ∶ 16   竖屏","1 ∶ 1   方形","4 ∶ 3","2.39 ∶ 1"},project.Shape,i=>project.Shape=i);
                Label(list,"取景",true);
                ActionRow(list,cropMode?"正在裁剪取景…":"裁剪画面",()=>{ if(!cropMode) BeginCrop(); },cropMode);
                if(project.CropW<.999 || project.CropH<.999 || project.CropX>.001 || project.CropY>.001)
                    ActionRow(list,"恢复完整画面",()=>{ if(cropMode) CancelCrop(); Remember(); project.CropX=project.CropY=0; project.CropW=project.CropH=1; Update(); });
                Label(list,"场景背景",true);
                string[] names={"深海","暮光","松石","暖阳","素白"};
                for(int j=0;j<names.Length;j++) {
                    int n=j; var colors=Composition.Colors[n];
                    var button=ActionRow(list,(n==project.Theme?"✓   ":"")+names[n],()=>{
                        Remember();project.Wallpaper=null;project.Theme=n; if(project.Margin==0) {project.Margin=6;project.Radius=3;}Update();
                    });
                    button.Height=42; button.Foreground=n==4?Brushes.Black:Brushes.White;
                    button.Background=new LinearGradientBrush(Ui.Brush(colors[0]).Color,Ui.Brush(colors[1]).Color,30);
                }
                ActionRow(list,"选择背景图片",ChooseWallpaper);
                ActionRow(list,"保存为我的场景",()=>Scene(true));
                ActionRow(list,"套用我的场景",()=>Scene(false));
                ActionRow(list,"恢复原片比例与边距",()=>{Remember(); project.Margin=project.Radius=project.Shape=0; Update();});
            } else {
                Label(list,"本机剪辑助手",true);
                ActionRow(list,"识别人声并生成字幕",()=>Analyze(true));
                ActionRow(list,"检测并剪除长停顿",()=>Analyze(false));
                ActionRow(list,"恢复自动运镜",()=>{Remember();project.Follow=true;project.Zoom=1.6;Update();});
                Label(list,"停顿检测保留两端的呼吸时间。剪辑完成后可用 Ctrl + Z 整体撤销。");
            }
            if(tab==0 || tab==1 || tab==3) {
                var layers=project.Layers.Where(l=>tab==3?l.Sound:tab==1?l.Kind=="title":!l.Sound && l.Kind!="title").ToArray();
                if(layers.Length>0) Label(list,tab==3?"声音轨道":"叠加轨道",true);
                foreach(var layer in layers) {
                    var l=layer;
                    ActionRow(list,(l.Hidden?"已隐藏   ":"")+l.Label,()=>{
                        selection=l; Pause(); double t=project.Output(l.Start); if(t>=0) Seek(t); Panels();DrawTimeline();
                    },l==selection);
                }
            }
        }
        void Panels() {
            if(project==null || active>=project.Clips.Count) return;
            if(!project.Layers.Contains(selection)) selection=null;
            if(!project.Captions.Contains(chosen)) chosen=project.Captions.FirstOrDefault();
            for(int i=0;i<6;i++) {
                var btn=Get<Button>("Nav"+i);
                btn.Background=i==tab?Ui.Brush("#E9F3EC"):Brushes.Transparent;
                btn.Foreground=Ui.Brush(i==tab?"#1D1D1F":"#8A8B90");
                btn.FontWeight=i==tab?FontWeights.SemiBold:FontWeights.Normal;
            }
            RatioState(project.Shape);
            Text("LibraryName",tabs[tab]); Text("InspectorName",tabs[tab]);
            Visible("SubTools",tab==2); Visible("Lens",tab==4 || tab==5 || (tab==0 && selection==null));
            RefreshList(); props.Children.Clear();
            if(tab==2) {
                var cap=chosen;
                if(cap!=null) {
                    var parts=cap.Text.Replace("\r","").Split(new[]{'\n'},2);
                    string first=parts[0],second=parts.Length==2?parts[1]:"";
                    Action update=()=>cap.Text=first+(second.Length==0?"":"\n"+second);
                    EditField("文本",first,x=>{first=x;update();});
                    EditField("第二语言",second,x=>{second=x;update();});
                    Timing(cap);
                    ActionRow(props,"删除字幕",()=>{Remember();project.Captions.Remove(cap);chosen=null;Update();}).Foreground=Ui.Brush(Ui.DangerHex);
                }
                Label(props,"全字幕样式",true);
                Slide("字号  %",project.CaptionSize,2,10,.1,x=>project.CaptionSize=x);
                Slide("底框  %",project.CaptionOpacity,0,100,1,x=>project.CaptionOpacity=x);
                Slide("离底部  %",project.CaptionBottom,0,45,1,x=>project.CaptionBottom=x);
                Switch("显示第二语言",project.Bilingual,x=>project.Bilingual=x);
            } else if(tab==4) {
                Slide("边距  %",project.Margin,0,24,1,x=>project.Margin=x);
                Slide("圆角  %",project.Radius,0,20,.5,x=>project.Radius=x);
                Slide("暗角  %",project.Vignette,0,100,1,x=>project.Vignette=x);
                Switch("投影",project.Shadow,x=>project.Shadow=x);
                Switch("水平镜像",project.Flip,x=>project.Flip=x);
                if(pointers!=null && pointers.Available) {
                    Label(props,"光标与点击",true);
                    Switch("显示光标",project.Pointer,x=>project.Pointer=x);
                    Switch("平滑移动",project.Smooth,x=>project.Smooth=x);
                    Switch("静止后隐藏",project.HideIdle,x=>project.HideIdle=x);
                    Slide("光标大小",project.PointerSize,.25,4,.05,x=>project.PointerSize=x);
                    Slide("时间校准（秒）",project.PointerDelay,-1,1,.01,x=>project.PointerDelay=x);
                    Choice(props,"点击反馈",new[]{"无","涟漪","定点光圈","弹性脉冲","聚焦微闪"},project.Feedback,i=>project.Feedback=i);
                }
            } else if(tab==5) {
                Label(props,"声音分析在本机执行。识别使用 Windows 已安装的语音引擎，会替换当前字幕。",true);
            } else if(selection!=null) {
                var l=selection;
                Text("InspectorName",l.Label);
                if(l.Kind=="title") {
                    EditField("标题内容",l.Label,x=>l.Label=x);
                    Slide("字号  %",l.TitleSize,50,200,1,x=>l.TitleSize=x);
                    string[] colorNames={"白色","米金","黑色","浅蓝","暖橘","草绿"};
                    string[] colors={"#FFFFFF","#F5E4C3","#111111","#8FC7FF","#FFB46B","#9BE3B0"};
                    int colorIndex=Array.FindIndex(colors,c=>string.Equals(c,l.TitleColor,StringComparison.OrdinalIgnoreCase));
                    Choice(props,"文字颜色",colorNames,Math.Max(0,colorIndex),i=>l.TitleColor=colors[i]);
                    Slide("底框  %",l.TitleBg,0,100,1,x=>l.TitleBg=x);
                    Switch("文字阴影",l.TitleShadow,x=>l.TitleShadow=x);
                    Choice(props,"入场动效",new[]{"无","淡入淡出","上滑淡入","缩放入场"},l.TitleAnim,i=>l.TitleAnim=i);
                }
                if(l.Sound) Slide("轨道音量  %",l.Volume*100,0,100,1,x=>l.Volume=x/100);
                else if(l.Kind!="title") {
                    Slide("宽度  %",l.Size*100,3,100,1,x=>l.Size=x/100);
                    Slide("水平位置  %",l.X*100,0,100,1,x=>l.X=x/100);
                    Slide("垂直位置  %",l.Y*100,0,100,1,x=>l.Y=x/100);
                    if(l.Kind=="spot" || l.Kind=="mask") Slide("宽高比",l.Aspect,.25,8,.05,x=>l.Aspect=x);
                    else {
                        Choice(props,"外形",new[]{"原始比例","正方形","圆形","圆角矩形"},l.Shape,i=>l.Shape=i);
                        Switch("水平镜像",l.Mirror,x=>l.Mirror=x);
                    }
                }
                Timing(l);Switch(l.Sound?"静音":"隐藏",l.Hidden,x=>l.Hidden=x);
                ActionRow(props,"移除这条素材",()=>{Remember();project.Layers.Remove(l);selection=null;Update();}).Foreground=Ui.Brush(Ui.DangerHex);
            } else if(tab==1) Label(props,"从左侧添加标题，或点选时间线上的标题。");
            else {
                var c=project.Clips[active]; Text("InspectorName",tab==3?"全片声音":"片段  "+(active+1));
                if(tab==0) {
                    ActionRow(props,"导出当前片段  Alt + X",()=>Export(true));
                    double[] speeds={.25,.5,.75,1,1.25,1.5,2,3,4};
                    Choice(props,"片段速度",speeds.Select(x=>x+" ×").ToArray(),Array.IndexOf(speeds,c.Speed),i=>{
                        var at=project.Source(position); c.Speed=speeds[i];position=project.Offset(active)+c.At(at);
                    });
                }
                if(tab==3) {
                    Switch("全片静音",project.Mute,x=>project.Mute=x);
                    Label(props,"点击左侧音轨单独调音。分轨录制的主画面包含备份混音，默认音量为零。");
                }
                Slide("主画面原声  %",project.Volume*100,0,100,1,x=>project.Volume=x/100);
            }
        }
    }
}
