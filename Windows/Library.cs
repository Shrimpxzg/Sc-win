using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DogSC {
    partial class Studio {
        string ProjectTitle() {
            return string.IsNullOrWhiteSpace(project.DisplayName)?new DirectoryInfo(Folder).Name:project.DisplayName;
        }
        Window DialogWindow(string title,int width,int height,UIElement body) {
            var dialog=new Window{Title=title,Owner=quickWin.IsVisible?quickWin:win,Icon=win.Icon,FontFamily=win.FontFamily,
                ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.CenterScreen,Background=Ui.Brush("#F6F6F4"),
                Width=Math.Min(SystemParameters.WorkArea.Width,width),Height=Math.Min(SystemParameters.WorkArea.Height,height),Content=body};
            dialog.PreviewKeyDown+=(s,e)=>{ if(e.Key==Key.Escape) dialog.Close(); };
            return dialog;
        }
        Button DialogButton(string text,Action action,bool primary=false) {
            var button=new Button{Content=text,Height=34,Style=(Style)win.FindResource(primary?"BtnPrimary":"Btn"),Margin=new Thickness(6,0,0,0)};
            button.Click+=(s,e)=>action();
            return button;
        }
        void RenameProject() {
            if(busy || project==null || voice!=null) return;
            Pause();
            var content=new StackPanel{Margin=new Thickness(18)};
            var dialog=DialogWindow("修改项目名称",420,170,content);
            dialog.ResizeMode=ResizeMode.NoResize;
            var box=new TextBox{Text=ProjectTitle(),MaxLength=100,Height=36,Padding=new Thickness(8),Margin=new Thickness(0,0,0,16)};
            var submit=DialogButton("保存",()=>{
                string value=box.Text.Trim();
                if(value.Length==0) { box.Focus(); return; }
                if(value!=ProjectTitle()) { Remember(); project.DisplayName=value; Text("Title",value); }
                if(Save()) dialog.Close();
            },true);
            submit.IsDefault=true; submit.HorizontalAlignment=HorizontalAlignment.Right;
            content.Children.Add(box); content.Children.Add(submit);
            dialog.Loaded+=(s,e)=>{ box.Focus(); box.SelectAll(); };
            dialog.ShowDialog();
        }

        void ShowExportResult(string path,string result) {
            var body=new StackPanel{Margin=new Thickness(20)};
            var dialog=DialogWindow("导出完成",520,220,body);
            dialog.ResizeMode=ResizeMode.NoResize;
            body.Children.Add(new TextBlock{Text=result,FontSize=17,FontWeight=FontWeights.SemiBold});
            body.Children.Add(new TextBlock{Text=path,ToolTip=path,TextTrimming=TextTrimming.CharacterEllipsis,
                Margin=new Thickness(0,14,0,24),Foreground=Ui.Brush("#55565B")});
            var actions=new StackPanel{HorizontalAlignment=HorizontalAlignment.Right,Orientation=Orientation.Horizontal};
            actions.Children.Add(DialogButton("在文件夹中显示",()=>Process.Start("explorer.exe","/select,"+Media.Q(path))));
            actions.Children.Add(DialogButton("打开",()=>Process.Start(new ProcessStartInfo(path){UseShellExecute=true})));
            actions.Children.Add(DialogButton("完成",dialog.Close,true));
            body.Children.Add(actions); dialog.ShowDialog();
        }

        static BitmapImage LibraryCover(string folder) {
            var info=Media.Tool("ffmpeg","-v error -nostdin -threads 1 -protocol_whitelist file -i screen.mp4 -frames:v 1 -vf scale=320:-2 -threads 1 -f image2pipe -vcodec png pipe:1",folder);
            info.RedirectStandardOutput=true;
            using(var process=Process.Start(info))
            using(var data=new MemoryStream()) {
                var output=process.StandardOutput.BaseStream.CopyToAsync(data);
                var errors=process.StandardError.ReadToEndAsync();
                if(!process.WaitForExit(4000)) { process.Kill(); return null; }
                Task.WaitAll(output,errors);
                if(process.ExitCode!=0 || data.Length==0) return null;
                data.Position=0;
                var image=new BitmapImage();
                image.BeginInit(); image.CacheOption=BitmapCacheOption.OnLoad; image.StreamSource=data; image.EndInit(); image.Freeze();
                return image;
            }
        }
        void ShowLibrary() {
            if(busy || Recording || voice!=null || !Save()) return;
            Pause();
            var body=new DockPanel{Margin=new Thickness(16)};
            var dialog=DialogWindow("项目库",900,620,body);
            dialog.MinWidth=580; dialog.MinHeight=240;
            var bar=new DockPanel{Margin=new Thickness(7,0,7,12)};
            DockPanel.SetDock(bar,Dock.Top); body.Children.Add(bar);
            string picked=null,folder=root;
            Action<string> select=path=>{ picked=path; dialog.Close(); };
            foreach(var btn in new[]{DialogButton("新建录制",()=>select("new"),true),DialogButton("打开工程 / 视频",()=>select("open")),
                DialogButton("打开保存目录",()=>{ Directory.CreateDirectory(folder); Process.Start("explorer.exe",Media.Q(folder)); })}) {
                DockPanel.SetDock(btn,Dock.Right); bar.Children.Add(btn);
            }
            var label=new TextBlock{Text="正在读取项目…",VerticalAlignment=VerticalAlignment.Center,FontSize=16,FontWeight=FontWeights.SemiBold};
            bar.Children.Add(label);
            var cards=new WrapPanel();
            var scroll=new ScrollViewer{Content=cards,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            scroll.SizeChanged+=(s,e)=>cards.ItemWidth=Math.Floor(scroll.ActualWidth/Math.Max(1,Math.Floor(scroll.ActualWidth/260)))-7;
            body.Children.Add(scroll);
            dialog.Loaded+=async (s,e)=>{
                try {
                    var directories=await Task.Run(()=>Directory.Exists(folder)?new DirectoryInfo(folder).EnumerateDirectories()
                        .Where(d=>File.Exists(Path.Combine(d.FullName,"edit.dogscwin")) && File.Exists(Path.Combine(d.FullName,"screen.mp4")))
                        .OrderByDescending(d=>File.GetLastWriteTimeUtc(Path.Combine(d.FullName,"edit.dogscwin"))).ToArray():new DirectoryInfo[0]);
                    if(!dialog.IsVisible) return;
                    label.Text=directories.Length==0?"还没有项目":"项目库  ·  "+directories.Length;
                    foreach(var directory in directories) {
                        string path=Path.Combine(directory.FullName,"edit.dogscwin");
                        var stack=new StackPanel();
                        var cover=new Image{Height=132,Stretch=Stretch.Uniform};
                        stack.Children.Add(new Border{Child=cover,Background=Ui.Brush("#EBEBE9"),CornerRadius=new CornerRadius(8)});
                        var heading=new TextBlock{Text=directory.Name,FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(2,8,2,4)};
                        stack.Children.Add(heading);
                        var button=new Button{Content=stack,Tag=path,ToolTip=path,Margin=new Thickness(7),Style=(Style)win.FindResource("PickerCard")};
                        button.Click+=(sender,args)=>select(path);
                        var menu=NewMenu(button);
                        MenuRow(menu,"在文件夹中显示",false,()=>Process.Start("explorer.exe",Media.Q(directory.FullName)));
                        bool editing=media!=null && SamePath(Folder,directory.FullName);
                        MenuRow(menu,editing?"正在编辑，关闭工程后可回收":"移到回收站",false,editing?null:(Action)(()=>{
                            if(!confirmRecycle(dialog,"把「"+heading.Text+"」和此文件夹内全部素材移到回收站？\n"+directory.FullName)) return;
                            try {
                                RecycleProject(folder,directory.FullName,dialog);
                                cards.Children.Remove(button);
                                label.Text=cards.Children.Count==0?"还没有项目":"项目库  ·  "+cards.Children.Count;
                            } catch(Exception ex) {
                                MessageBox.Show(dialog,ex.Message,"未移入回收站",MessageBoxButton.OK,MessageBoxImage.Warning);
                            }
                        }));
                        button.ContextMenu=menu;
                        cards.Children.Add(button);
                    }
                    foreach(var button in cards.Children.OfType<Button>().ToArray()) {
                        if(!dialog.IsVisible) break;
                        if(!cards.Children.Contains(button)) continue;
                        string path=(string)button.Tag;
                        var stack=(StackPanel)button.Content;
                        try {
                            var entry=await Task.Run(()=>Project.Json().Deserialize<Project>(File.ReadAllText(path)));
                            if(!dialog.IsVisible) break;
                            if(!string.IsNullOrWhiteSpace(entry.DisplayName)) ((TextBlock)stack.Children[1]).Text=entry.DisplayName;
                            stack.Children.Add(new TextBlock{Text=ShortTime(entry.Duration)+"   ·   "+entry.Clips.Count+" 个片段",FontSize=12,Foreground=Ui.Brush("#707078")});
                            ((Image)((Border)stack.Children[0]).Child).Source=await Task.Run(()=>LibraryCover(Path.GetDirectoryName(path)));
                        } catch(Exception) { button.ToolTip="预览不可用 · "+path; }
                    }
                } catch(Exception ex) { label.Text="无法读取目录"; label.ToolTip=ex.Message; }
            };
            dialog.ShowDialog();
            if(picked=="open") Open();
            else if(picked=="new") Setup();
            else if(picked!=null) OpenFile(picked);
        }
    }
}
