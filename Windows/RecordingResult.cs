using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace DogSC {
    partial class Studio {
        Media finishedSource;
        Project finishedProject;
        bool discardRequested,confirmingDiscard;
        Func<Window,string,bool> confirmRecycle=(owner,message)=>MessageBox.Show(owner,message,
            "DogSC · 移到回收站",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;

        void BindCompletion() {
            Clicked("LiveNotes",()=>{
                Notes();
                if(!memoExcluded && memo!=null) {
                    memo.Hide();
                    Text("BarStatus","当前系统无法隐藏提词器");
                }
            });
            Clicked("Discard",()=>{
                if(!Recording || busy || confirmingDiscard) return;
                confirmingDiscard=true;
                try {
                    if(confirmRecycle(quickWin,"放弃这次录制？所有分段和录制素材会一起移到回收站。") && Recording && !busy) {
                        discardRequested=true;
                        Stop();
                    }
                } finally { confirmingDiscard=false; }
            });
            Clicked("EditFinished",EditFinished);
            Clicked("RevealFinished",()=>{
                if(finishedSource!=null)
                    Process.Start("explorer.exe","/select,"+Media.Q(finishedSource.PathName));
            });
            Clicked("Again",Again);
            Get<FrameworkElement>("DoneControls").MouseLeftButtonDown+=Drag;
        }
        void ShowFinished(Media source,Project edit,string warning) {
            finishedSource=source; finishedProject=edit;
            bool saved=source!=null && edit!=null;
            Text("DoneTitle",saved?"已保存 · "+new FileInfo(source.PathName).Directory.Name:"这次录制没有保存成功");
            string detail=warning.Length>0?warning:saved?"时长 "+ShortTime(edit.Duration)+"  ·  "+edit.Marks.Count+" 个标记":"请检查设备和保存位置";
            var status=Get<TextBlock>("DoneDetail");
            status.Foreground=Ui.Brush(warning.Length>0 || !saved?"#BE332C":"#707078");
            status.Text=detail.Replace('\n',' '); status.ToolTip=detail;
            Visible("EditFinished",saved); Visible("RevealFinished",saved);
            Visible("RecordingControls",false); Visible("DoneControls",true); Visible("Bar",true);
            win.Hide();
            var screen=SystemParameters.WorkArea;
            quickWin.Width=Math.Min(850,screen.Width);
            quickWin.Left=screen.Left+(screen.Width-quickWin.Width)/2;
            quickWin.Top=screen.Top+screen.Height*.65;
            quickWin.Show(); quickWin.Activate();
        }
        void EditFinished() {
            if(finishedSource==null) return;
            Load(finishedSource,finishedProject);
            finishedSource=null; finishedProject=null;
        }
        void Again() {
            if(finishedSource!=null) { recent=finishedSource; recentTime=0; }
            finishedSource=null; finishedProject=null;
            Compact();
        }
    }
}
