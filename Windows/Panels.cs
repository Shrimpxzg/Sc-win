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
        ZoomShot selectedShot;
        string styleClipboard;
        StackPanel list,props;
        readonly List<Button> clipRows=new List<Button>();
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
            Clicked("Prev",()=>JumpEdit(-1));
            Clicked("Next",()=>JumpEdit(1));
            Get<ScrollViewer>("TimeScroll").PreviewMouseWheel+=(s,e)=>{
                if(project==null || Keyboard.Modifiers!=ModifierKeys.Control) return;
                var slider=Get<Slider>("TimeZoom");
                slider.Value=Math.Max(slider.Minimum,Math.Min(slider.Maximum,slider.Value+Math.Sign(e.Delta)));
                e.Handled=true;
            };
            Clicked("Redo",Redo); Clicked("AddSub",AddCaption); Clicked("Assist",()=>Tab(5)); Clicked("Voice",ToggleVoice);
            Clicked("Speech",()=>Analyze(true));
            Clicked("AddZoomShot",AddZoomShot);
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
        void AddZoomShot() { AddZoomShot(.5,.5); }
        void AddZoomShot(double x,double y) {
            if(project==null) return;
            Pause();
            double start=Math.Min(Math.Max(0,position),Math.Max(0,project.Duration-.3));
            double end=Math.Min(project.Duration,start+2);
            if(end-start<.2) { start=Math.Max(0,project.Duration-2); end=project.Duration; }
            if(end-start<.2) { Status("时间线太短，无法添加手动运镜。"); Update(); return; }
            Remember();
            double span=end-start;
            var shot=new ZoomShot {
                Start=start,End=end,X=x,Y=y,Scale=project.Zoom<=1?1.6:project.Zoom,
                Enter=Math.Min(Math.Max(.15,project.ZoomEnter),Math.Max(.05,span*.4)),
                Exit=Math.Min(Math.Max(.15,project.ZoomExit),Math.Max(.05,span*.4)),Easing=project.Easing
            };
            project.Shots.Add(shot); selectedShot=shot; selectedAuto=null; selection=null; tab=4; Visible("Library",true);
            Update();
            Status("已添加手动运镜，可在右侧调整焦点、倍率、缓动与进出时长。");
        }
        void RenderZoomShots() {
            var listShots=Get<StackPanel>("ZoomShotList");
            listShots.Children.Clear();
            if(project==null) return;
            foreach(var shot in project.Shots.OrderBy(s=>s.Start)) {
                var item=shot;
                var row=new Button {
                    Style=(Style)win.FindResource("RowBtn"), Height=30, Margin=new Thickness(0,0,0,4),
                    Foreground=Ui.Brush(shot==selectedShot?"#6B4A16":"#35363A"),
                    Content=new TextBlock { Text=ShortTime(shot.Start)+" – "+ShortTime(shot.End)+"   "+shot.Scale.ToString("0.0")+"×", FontSize=12, TextTrimming=TextTrimming.CharacterEllipsis }
                };
                if(shot==selectedShot) row.Background=Ui.Brush("#EFE3CC");
                row.Click += (s,e)=>{ Pause(); selectedShot=item; selectedAuto=null; selection=null; Seek(Math.Min(project.Duration,item.Start)); Panels(); DrawTimeline(); };
                listShots.Children.Add(row);
            }
            if(project.Shots.Count==0) listShots.Children.Add(new TextBlock { Text="还没有手动运镜，可在播放头位置添加。", FontSize=11.5, Foreground=Ui.Brush("#8A8B90"), TextWrapping=TextWrapping.Wrap, Margin=new Thickness(2,2,0,4) });
        }
        void Tab(int n) {
            tab=n;
            if(tab!=4) { selectedShot=null; selectedAuto=null; }
            if(focused) FocusView();
            Visible("Library",true); Panels();
        }
        void Redo() {
            if(redo.Count==0) return;
            Pause(); history.Add(Project.Json().Serialize(project));
            project=Project.Load(redo.Pop(),media.Duration); ScheduleSave();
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
            panel.Children.Add(new TextBlock {Text=Loc.T(name),TextWrapping=TextWrapping.Wrap,FontSize=strong?13:12,
                Margin=new Thickness(2,strong?16:8,0,6),FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,
                Foreground=Ui.Brush(strong?"#1D1D1F":"#55565B")});
        }
        static void SelectRow(Button row,bool selected) {
            row.Foreground=Ui.Brush(selected?"#6B4A16":"#35363A");
            if(selected) row.Background=Ui.Brush("#EFE3CC");
            else row.ClearValue(Control.BackgroundProperty);
        }
        Button ActionRow(StackPanel panel,string title,Action act,bool selected=false) {
            string shown=Loc.T(title);
            var row=new Button {
                Style=(Style)win.FindResource("RowBtn"),
                Content=new TextBlock {Text=shown,TextTrimming=TextTrimming.CharacterEllipsis,TextAlignment=TextAlignment.Left,FontSize=12.5},
                Height=34,Margin=new Thickness(0,0,0,5),ToolTip=shown,
                HorizontalContentAlignment=HorizontalAlignment.Left
            };
            SelectRow(row,selected);
            row.Click+=(s,e)=>act(); panel.Children.Add(row); return row;
        }
        void Switch(string name,bool value,Action<bool> change) {
            var box=new CheckBox {Content=Loc.T(name),IsChecked=value,Style=(Style)win.FindResource("Switch"),Margin=new Thickness(0,7,0,7)};
            box.Click+=(s,e)=>{ Remember(); change(box.IsChecked==true); Update(); };
            props.Children.Add(box);
        }
        void Choice(StackPanel panel,string label,string[] options,int current,Action<int> act) {
            Label(panel,label);
            var combo=new ComboBox {ItemsSource=options.Select(Loc.T).ToArray(),SelectedIndex=current,Height=34,Margin=new Thickness(0,0,0,10)};
            combo.SelectionChanged+=(s,e)=>{ if(combo.SelectedIndex>=0) {Pause();Remember();act(combo.SelectedIndex);Update();} };
            panel.Children.Add(combo);
        }
        void Slide(string title,double value,double min,double max,double step,Action<double> apply) {
            var header=new DockPanel {Margin=new Thickness(0,11,0,6)};
            var pill=new Border {Background=Ui.Brush("#F6F6F4"),CornerRadius=new CornerRadius(9),Padding=new Thickness(9,3,9,3),VerticalAlignment=VerticalAlignment.Center};
            var text=new TextBlock {Text=value.ToString("0.##"),Foreground=Ui.Brush("#1D1D1F"),FontSize=12,FontWeight=FontWeights.SemiBold};
            pill.Child=text;
            DockPanel.SetDock(pill,Dock.Right); header.Children.Add(pill);
            header.Children.Add(new TextBlock {Text=Loc.T(title),FontSize=12.5,Foreground=Ui.Brush("#55565B"),VerticalAlignment=VerticalAlignment.Center});
            var slider=new Slider {Minimum=min,Maximum=max,Value=value,TickFrequency=step,IsSnapToTickEnabled=true,Margin=new Thickness(0,0,0,6)};
            bool begun=false;
            slider.PreviewMouseLeftButtonDown+=(s,e)=>begun=false;
            slider.ValueChanged+=(s,e)=>{
                if(!begun) { Remember(); begun=true; } else ScheduleSave();
                text.Text=e.NewValue.ToString("0.##"); apply(e.NewValue);
                if(tab==4 && selectedShot!=null) {
                    camera=new AutoZoom(project,activityTimes);
                    DrawTimeline(); RenderZoomShots();
                }
                Preview();
            };
            slider.LostMouseCapture+=(s,e)=>{begun=false; DrawTimeline();};
            props.Children.Add(header); props.Children.Add(slider);
        }
        void EditField(string title,string value,Action<string> setter) {
            Label(props,title);
            var input=new TextBox {Text=value,TextWrapping=TextWrapping.Wrap,MinHeight=34,AcceptsReturn=false,Margin=new Thickness(0,0,0,6)};
            bool changed=false;
            input.TextChanged+=(s,e)=>{ if(!changed) Remember(); else ScheduleSave(); changed=true; setter(input.Text); Preview(); };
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
            list.Children.Clear(); clipRows.Clear();
            if(tab==0) {
                ActionRow(list,"＋  追加到主画面",()=>ImportTrack("main",null));
                ActionRow(list,"＋  图片 / 视频画中画",()=>ImportTrack("overlay",null));
                ActionRow(list,"＋  遮挡隐私",()=>AddGraphic("mask","隐私遮挡"));
                ActionRow(list,"＋  局部模糊",()=>AddGraphic("blur","局部模糊"));
                ActionRow(list,"＋  聚光",()=>AddGraphic("spot","聚光"));
                Label(list,"主画面",true);
                for(int i=0;i<project.Clips.Count;i++) {
                    int index=i; var clip=project.Clips[i]; var a=project.Find(clip.Start);
                    clipRows.Add(ActionRow(list,(i+1).ToString("00")+"    "+(a==null?"原始录屏":a.Name)+"    "+ShortTime(clip.Length),()=>{
                        Pause(); Seek(project.Offset(index));
                        if(selection!=null) { selection=null; Panels(); DrawTimeline(); }
                    },selection==null && i==active));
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
                Choice(list,"样机外框",new[]{"无","笔记本电脑","手机边框"},project.Mockup,i=>{
                    project.Mockup=i; if(i>0 && project.Margin<4) {project.Margin=6; if(project.Radius==0)project.Radius=3;} Update();
                });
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
        void CopyLayerStyle(Layer l) {
            var style=new Layer {Kind=l.Kind, X=l.X, Y=l.Y, Size=l.Size, Aspect=l.Aspect, Shape=l.Shape, Mirror=l.Mirror,
                Volume=l.Volume, Offset=l.Offset, Outline=l.Outline, OutlineColor=l.OutlineColor, LayerShadow=l.LayerShadow,
                TitleSize=l.TitleSize, TitleBg=l.TitleBg, TitleColor=l.TitleColor, TitleShadow=l.TitleShadow, TitleAnim=l.TitleAnim, Blur=l.Blur};
            styleClipboard=Project.Json().Serialize(style);
            Status("已复制素材样式，可粘贴到同类素材。");
        }
        void PasteLayerStyle(Layer source) {
            if(string.IsNullOrEmpty(styleClipboard)) return;
            Layer style;
            try { style=Project.Json().Deserialize<Layer>(styleClipboard); } catch(Exception) { return; }
            var targets=project.Layers.Where(x=>x.Kind==source.Kind && x!=source).ToList();
            if(targets.Count==0) { Status("没有其他同类型素材可粘贴。"); return; }
            Remember();
            foreach(var t in targets) {
                t.X=style.X; t.Y=style.Y; t.Size=style.Size; t.Aspect=style.Aspect; t.Shape=style.Shape; t.Mirror=style.Mirror;
                t.Volume=style.Volume; t.Outline=style.Outline; t.OutlineColor=style.OutlineColor; t.LayerShadow=style.LayerShadow;
                t.TitleSize=style.TitleSize; t.TitleBg=style.TitleBg; t.TitleColor=style.TitleColor; t.TitleShadow=style.TitleShadow;
                t.TitleAnim=style.TitleAnim; t.Blur=style.Blur;
            }
            Update();
            Status("已把样式应用到 "+targets.Count+" 条同类素材，可按 Ctrl+Z 撤销。");
        }
        void Panels(int previousClip=-1) {
            if(project==null || active>=project.Clips.Count) return;
            if(!project.Layers.Contains(selection)) selection=null;
            if(tab!=2) chosen=null;
            else if(!project.Captions.Contains(chosen)) chosen=project.Captions.FirstOrDefault();
            if(selectedShot!=null && !project.Shots.Contains(selectedShot)) selectedShot=null;
            if(selectedAuto!=null && !camera.Spans.Contains(selectedAuto)) selectedAuto=null;
            Get<Button>("Remove").IsEnabled=project.Clips.Count>1 || HasMotion || selection!=null || chosen!=null;
            for(int i=0;i<6;i++) {
                var btn=Get<Button>("Nav"+i);
                btn.Background=i==tab?Ui.Brush("#E9F3EC"):Brushes.Transparent;
                btn.Foreground=Ui.Brush(i==tab?"#1D1D1F":"#8A8B90");
                btn.FontWeight=i==tab?FontWeights.SemiBold:FontWeights.Normal;
            }
            RatioState(project.Shape);
            Text("LibraryName",Loc.T(tabs[tab])); Text("InspectorName",Loc.T(tabs[tab]));
            Visible("SubTools",tab==2); Visible("Lens",tab==4 || tab==5 || (tab==0 && selection==null));
            if(previousClip>=0 && previousClip<clipRows.Count && clipRows.Count==project.Clips.Count) {
                SelectRow(clipRows[previousClip],false);
                SelectRow(clipRows[active],true);
            } else RefreshList();
            props.Children.Clear();
            if(tab==2) {
                var cap=chosen;
                if(cap!=null) {
                    var parts=cap.Text.Replace("\r","").Split(new[]{'\n'},2);
                    string first=parts[0],second=parts.Length==2?parts[1]:"";
                    Action update=()=>cap.Text=first+(second.Length==0?"":"\n"+second);
                    EditField("文本",first,x=>{first=x;update();});
                    EditField("第二语言",second,x=>{second=x;update();});
                    Timing(cap);
                    ActionRow(props,"删除字幕",RemoveSelection).Foreground=Ui.Brush(Ui.DangerHex);
                }
                Label(props,"全字幕样式",true);
                Slide("字号  %",project.CaptionSize,2,10,.1,x=>project.CaptionSize=x);
                Slide("底框  %",project.CaptionOpacity,0,100,1,x=>project.CaptionOpacity=x);
                Slide("离底部  %",project.CaptionBottom,0,45,1,x=>project.CaptionBottom=x);
                Switch("显示第二语言",project.Bilingual,x=>project.Bilingual=x);
            } else if(tab==4) {
                Slide("边距  %",project.Margin,0,24,1,x=>project.Margin=x);
                Slide("圆角  %",project.Radius,0,20,.5,x=>project.Radius=x);
                Slide("柔焦 / 景深  %",project.SoftFocus,0,100,1,x=>project.SoftFocus=x);
                Slide("暗角  %",project.Vignette,0,100,1,x=>project.Vignette=x);
                Switch("开场淡入",project.IntroFade,x=>project.IntroFade=x);
                Switch("投影",project.Shadow,x=>project.Shadow=x);
                Switch("水平镜像",project.Flip,x=>project.Flip=x);
                if(pointers!=null && pointers.Available) {
                    Label(props,"光标与点击",true);
                    Switch("显示光标",project.Pointer,x=>project.Pointer=x);
                    Choice(props,"光标样式",new[]{"跟随录制","箭头","手型"},project.PointerStyle=="hand"?2:project.PointerStyle=="arrow"?1:0,
                        i=>project.PointerStyle=i==0?null:i==1?"arrow":"hand");
                    Switch("平滑移动",project.Smooth,x=>project.Smooth=x);
                    Switch("静止后隐藏",project.HideIdle,x=>project.HideIdle=x);
                    if(project.HideIdle) Slide("隐藏前等待（秒）",project.IdleDelay,.2,5,.1,x=>project.IdleDelay=x);
                    Slide("光标大小",project.PointerSize,.25,4,.05,x=>project.PointerSize=x);
                    Slide("时间校准（秒）",project.PointerDelay,-1,1,.01,x=>project.PointerDelay=x);
                    Choice(props,"点击反馈",new[]{"无","涟漪","定点光圈","弹性脉冲","聚焦微闪"},project.Feedback,i=>project.Feedback=i);
                    if(project.Feedback!=0) {
                        Slide("点击反馈不透明度 %",project.ClickOpacity*100,5,100,1,x=>project.ClickOpacity=x/100);
                        Slide("点击反馈大小",project.ClickScale,.4,3,.05,x=>project.ClickScale=x);
                    }
                }
                ActionRow(props,"按点击重新生成自动运镜",()=>{
                    Remember(); foreach(var click in project.Clicks) click.SkipZoom=false;
                    project.Follow=true; if(project.Zoom<=1) project.Zoom=1.6; Update();
                });
                ActionRow(props,"清除全部运镜",()=>{
                    Pause(); Remember(); project.Shots.Clear(); selectedShot=null; project.Follow=false; Update();
                });
                RenderZoomShots();
                if(selectedShot!=null) {
                    var shot=selectedShot;
                    Text("InspectorName","手动运镜");
                    Label(props,"手动运镜片段",true);
                    Slide("开始时间（秒）",shot.Start,0,project.Duration,.01,x=>shot.Start=Math.Max(shot.End-60,Math.Min(x,Math.Max(0,shot.End-.05))));
                    Slide("结束时间（秒）",shot.End,0,project.Duration,.01,x=>shot.End=Math.Min(shot.Start+60,Math.Max(x,Math.Min(project.Duration,shot.Start+.05))));
                    Slide("焦点 X %",shot.X*100,0,100,1,x=>shot.X=x/100);
                    Slide("焦点 Y %",shot.Y*100,0,100,1,x=>shot.Y=x/100);
                    Slide("缩放倍率",shot.Scale,1,3,.1,x=>shot.Scale=x);
                    Choice(props,"缓动曲线",new[]{"线性","二次方缓动","三次方缓动","五次平滑","弹簧"},shot.Easing,i=>shot.Easing=i);
                    Slide("进入时长（秒）",shot.Enter,.05,2,.05,x=>shot.Enter=x);
                    Slide("退出时长（秒）",shot.Exit,.05,2,.05,x=>shot.Exit=x);
                    ActionRow(props,"移除这个手动运镜",RemoveSelection).Foreground=Ui.Brush(Ui.DangerHex);
                } else Text("InspectorName",Loc.T("画面"));
            } else if(tab==5) {
                BuildAssistantPanel();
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
                    if(l.Kind=="blur") Slide("模糊强度",l.Blur,2,60,1,x=>l.Blur=x);
                    if(l.Kind=="spot" || l.Kind=="mask" || l.Kind=="blur") Slide("宽高比",l.Aspect,.25,8,.05,x=>l.Aspect=x);
                    if(l.Kind=="image" || l.Kind=="video") {
                        Choice(props,"外形",new[]{"原始比例","正方形","圆形","圆角矩形"},l.Shape,i=>l.Shape=i);
                        Switch("水平镜像",l.Mirror,x=>l.Mirror=x);
                        Slide("描边  %",l.Outline,0,8,.5,x=>l.Outline=x);
                        string[] edgeNames={"白色","黑色","米金","浅蓝","暖橘"};
                        string[] edgeColors={"#FFFFFF","#111111","#DCCBA7","#8FC7FF","#FFB46B"};
                        int edgeIndex=Array.FindIndex(edgeColors,c=>string.Equals(c,l.OutlineColor,StringComparison.OrdinalIgnoreCase));
                        Choice(props,"描边颜色",edgeNames,Math.Max(0,edgeIndex),i=>l.OutlineColor=edgeColors[i]);
                        Switch("投影",l.LayerShadow,x=>l.LayerShadow=x);
                    }
                }
                Timing(l);Switch(l.Sound?"静音":"隐藏",l.Hidden,x=>l.Hidden=x);
                ActionRow(props,"复制此素材样式",()=>CopyLayerStyle(l));
                if(!string.IsNullOrEmpty(styleClipboard))
                    ActionRow(props,"粘贴样式到同类素材",()=>PasteLayerStyle(l));
                ActionRow(props,"移除这条素材",RemoveSelection).Foreground=Ui.Brush(Ui.DangerHex);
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
                    Choice(props,"操作音效",new[]{"无","轻点","清脆","木质"},project.ClickSound,i=>project.ClickSound=i);
                    Choice(props,"运镜音效",new[]{"无","轻微","明显"},project.ZoomSound,i=>project.ZoomSound=i);
                    Slide("音效音量  %",project.SoundFxVolume,0,100,1,x=>project.SoundFxVolume=x);
                    Label(props,"点击左侧音轨单独调音。分轨录屏只播放独立音轨，追加视频的原声可在下方调节。操作与运镜音效在导出时混入成片。");
                }
                Slide("主画面原声  %",project.Volume*100,0,100,1,x=>project.Volume=x/100);
            }
        }
    }
}
