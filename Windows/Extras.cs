using System;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Windows.Controls;
using Microsoft.Win32;

namespace DogSC {
    partial class Studio {
        static string UserData(string file) {
            string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DogSC-Windows");
            Directory.CreateDirectory(path);return Path.Combine(path,file);
        }
        Window memo;
        bool memoExcluded;
        void Notes() {
            if(memo!=null) {memo.Activate();return;}
            string doc=UserData("notes.txt");
            var panel=new DockPanel {Margin=new Thickness(12)};
            var controls=new DockPanel {Margin=new Thickness(0,0,0,8)};
            var run=new Button {Content="开始滚动",Padding=new Thickness(8,5,8,5)};
            var smaller=new Button {Content="A−",Width=38};
            var larger=new Button {Content="A＋",Width=38};
            var speed=new Slider {Minimum=5,Maximum=90,Value=24,VerticalAlignment=VerticalAlignment.Center,ToolTip="滚动速度"};
            controls.Children.Add(run);controls.Children.Add(smaller);controls.Children.Add(larger);controls.Children.Add(speed);
            DockPanel.SetDock(controls,Dock.Top);panel.Children.Add(controls);
            var box=new TextBox {AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,FontSize=24,Background=Ink("#151D2B"),
                Foreground=Ink("#FCFCFF"),CaretBrush=Ink("#FFFFFF"),BorderThickness=new Thickness(0),VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                Text=File.Exists(doc)?File.ReadAllText(doc):""};
            panel.Children.Add(box);
            memo=new Window {Title="DogSC   ·   提词器",Content=panel,Topmost=true,Width=394,Height=400,MinWidth=260,MinHeight=140,
                Owner=win,Background=Ink("#151D2B"),Left=SystemParameters.WorkArea.Right-436,Top=90};
            var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(40)};
            double y=0;
            timer.Tick+=(s,e)=>{
                y+=speed.Value*.04;box.ScrollToVerticalOffset(y);
                if(y>=box.ExtentHeight-box.ViewportHeight) {timer.Stop(); run.Content="开始滚动";}
            };
            run.Click+=(s,e)=>{
                if(timer.IsEnabled) {timer.Stop(); run.Content="开始滚动";return;}
                y=box.VerticalOffset>=box.ExtentHeight-box.ViewportHeight-1?0:box.VerticalOffset;
                timer.Start();run.Content="暂停滚动";
            };
            smaller.Click+=(s,e)=>box.FontSize=Math.Max(14,box.FontSize-2);
            larger.Click+=(s,e)=>box.FontSize=Math.Min(68,box.FontSize+2);
            memo.Closed+=(s,e)=>{timer.Stop();memo=null;File.WriteAllText(doc,box.Text);};
            memo.Show();
            memoExcluded=SetWindowDisplayAffinity(new WindowInteropHelper(memo).Handle,0x11);
            box.Focus();
        }

        void ChooseWallpaper() {
            var d=new OpenFileDialog {Filter="图片|*.png;*.bmp;*.jpg;*.jpeg"};
            if(d.ShowDialog(win)!=true) return;
            string name=NewAsset(".png");
            using(var image=System.Drawing.Image.FromFile(d.FileName))
                image.Save(Path.Combine(Folder,name),System.Drawing.Imaging.ImageFormat.Png);
            Remember();project.Wallpaper=name;if(project.Margin==0)project.Margin=6;Update();
        }
        void Scene(bool save) {
            string path=UserData("scene.json");
            var style=project;
            if(!save) {
                if(!File.Exists(path)) {Status("请先保存一个场景。");return;}
                style=Project.Load(File.ReadAllText(path),1);
                Remember();
            }
            var target=save?new Project():project;
            target.Margin=style.Margin;target.Radius=style.Radius;target.Shadow=style.Shadow;
            target.Theme=style.Theme;target.Shape=style.Shape;target.Zoom=style.Zoom;target.Follow=style.Follow;
            target.CaptionSize=style.CaptionSize;target.CaptionBottom=style.CaptionBottom;target.CaptionOpacity=style.CaptionOpacity;
            target.Feedback=style.Feedback;target.PointerSize=style.PointerSize;target.Wallpaper=null;
            if(style.Wallpaper!=null) {
                string file=save?"scene.png":NewAsset(".png");
                File.Copy(save?Path.Combine(Folder,style.Wallpaper):UserData("scene.png"),save?UserData(file):Path.Combine(Folder,file),save);
                target.Wallpaper=file;
            }
            if(save) {
                target.Clips.Add(new Clip(0,1));target.Save(path);
                Status("已保存场景，可在其他工程中套用。");
            } else {Update();Status("已套用场景。");}
        }
    }
}
