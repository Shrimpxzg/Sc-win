using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace DogSC {
    partial class Studio {
        Func<List<CaptureArea>> windowSources=CaptureArea.Windows;
        void PickWindow() {
            if(busy || Recording) return;
            var picker=new WindowPicker(win,windowSources,Get<ComboBox>("Sources").SelectedItem as CaptureArea);
            picker.Owner=quickWin.IsVisible?quickWin:win;
            if(picker.ShowDialog()==true) SelectArea(picker.Selected);
        }
    }

    // DWM composites each live preview directly into the picker, without capturing the desktop.
    sealed class WindowPicker : Window {
        [StructLayout(LayoutKind.Sequential)]
        struct Box { public int Left,Top,Right,Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        struct Thumbnail {
            public uint Flags;
            public Box Destination,Source;
            public byte Opacity;
            public int Visible,ClientOnly;
        }
        [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr dest,IntPtr src,out IntPtr thumbnail);
        [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr thumbnail,ref Thumbnail properties);
        [DllImport("dwmapi.dll")] static extern int DwmQueryThumbnailSourceSize(IntPtr thumbnail,out System.Drawing.Size size);
        [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr thumbnail);

        sealed class Tile {
            public Border Preview;
            public IntPtr Handle;
            public System.Drawing.Size Size;
        }
        readonly List<Tile> tiles=new List<Tile>();
        readonly Func<List<CaptureArea>> sources;
        readonly WrapPanel cards=new WrapPanel();
        readonly ScrollViewer scroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        readonly TextBlock hint=new TextBlock{Foreground=Ui.Brush("#707078"),VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
        readonly Button refresh;
        readonly Style style;
        int version;
        internal int PreviewCount { get; private set; }
        public CaptureArea Selected { get; private set; }
        public WindowPicker(Window studio,Func<List<CaptureArea>> sources,CaptureArea selected) {
            this.sources=sources; Selected=selected;
            Title=Loc.T("选择要录制的窗口"); Icon=studio.Icon; FontFamily=studio.FontFamily;
            WindowStartupLocation=WindowStartupLocation.CenterScreen;
            Width=Math.Min(900,SystemParameters.WorkArea.Width); Height=Math.Min(620,SystemParameters.WorkArea.Height);
            MinWidth=420; MinHeight=300; ShowInTaskbar=false;
            Background=Ui.Brush("#F6F6F4");
            style=(Style)studio.FindResource("PickerCard");
            var body=new DockPanel{Margin=new Thickness(13,14,13,12)};
            var bar=new DockPanel{Margin=new Thickness(7,0,7,10)};
            refresh=new Button{Name="RefreshWindows",Content=Loc.English?"Refresh":"刷新",Style=(Style)studio.FindResource("Btn"),Height=34,MinWidth=76};
            DockPanel.SetDock(refresh,Dock.Right); bar.Children.Add(refresh);
            bar.Children.Add(new TextBlock{Text=Title,FontSize=17,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,16,0)});
            bar.Children.Add(hint); DockPanel.SetDock(bar,Dock.Top); body.Children.Add(bar);
            scroll.Content=cards; body.Children.Add(scroll); Content=body;
            refresh.Click+=(s,e)=>Reload();
            Loaded+=(s,e)=>Reload();
            Closed+=(s,e)=>{ version++; Release(); };
            PreviewKeyDown+=(s,e)=>{ if(e.Key==Key.Escape) Close(); else if(e.Key==Key.F5) Reload(); };
            scroll.ScrollChanged+=(s,e)=>ArrangeTiles();
            cards.SizeChanged+=(s,e)=>ArrangeTiles();
            scroll.SizeChanged+=(s,e)=>ArrangeTiles();
        }
        void Release() {
            foreach(var tile in tiles) if(tile.Handle!=IntPtr.Zero) DwmUnregisterThumbnail(tile.Handle);
            tiles.Clear(); cards.Children.Clear();
        }
        async void Reload() {
            int now=++version;
            Release(); scroll.ScrollToTop();
            hint.Text="正在读取窗口列表…"; refresh.IsEnabled=false;
            try {
                var areas=await Task.Run(sources);
                if(now!=version) return;
                foreach(var area in areas) Add(area);
                hint.Text=areas.Count==0?"未找到可用窗口，请还原最小化的窗口后刷新。":"点击选择窗口，录制中请勿缩放或最小化。";
                cards.UpdateLayout();
                ArrangeTiles();
            } catch(Exception ex) { hint.Text=ex.Message; }
            finally { if(now==version) refresh.IsEnabled=true; }
        }
        void Add(CaptureArea area) {
            var tile=new Tile{Preview=new Border{Height=150,CornerRadius=new CornerRadius(8),Background=Ui.Brush("#F2F2F0")}};
            IntPtr dest=new WindowInteropHelper(this).Handle;
            int register=DwmRegisterThumbnail(dest,area.Window,out tile.Handle);
            int size=register==0?DwmQueryThumbnailSourceSize(tile.Handle,out tile.Size):-1;
            if(register!=0 || size!=0 || tile.Size.Width<=0 || tile.Size.Height<=0) {
                if(tile.Handle!=IntPtr.Zero) DwmUnregisterThumbnail(tile.Handle);
                tile.Handle=IntPtr.Zero;
                tile.Preview.Child=new TextBlock{Text="预览不可用",Foreground=Ui.Brush("#85858A"),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            }
            var panel=new StackPanel();
            panel.Children.Add(tile.Preview);
            panel.Children.Add(new TextBlock{Text=area.Title,Margin=new Thickness(2,8,2,1),TextTrimming=TextTrimming.CharacterEllipsis,FontSize=13,FontWeight=FontWeights.SemiBold});
            var card=new Button{Tag=area,Content=panel,Margin=new Thickness(7),Style=style,ToolTip=area.Title};
            if(Selected!=null && Selected.Window==area.Window) { card.BorderBrush=Ui.Brush("#B9812F"); card.Background=Ui.Brush("#FFFBF3"); }
            card.Click+=(s,e)=>{
                try { area.Resolve(); }
                catch(Exception ex) { hint.Text=ex.Message; return; }
                Selected=area; DialogResult=true;
            };
            tiles.Add(tile); cards.Children.Add(card);
        }
        void ArrangeTiles() {
            if(!IsLoaded || tiles.Count==0 || scroll.ViewportWidth<=0) return;
            double width=Math.Floor(scroll.ViewportWidth/Math.Max(1,Math.Floor(scroll.ViewportWidth/264)));
            if(cards.ItemWidth!=width) {
                cards.ItemWidth=width;
                Dispatcher.BeginInvoke(new Action(ArrangeTiles),System.Windows.Threading.DispatcherPriority.Loaded);
                return;
            }
            var dpi=PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice;
            var viewport=new Rect(scroll.TranslatePoint(new Point(),this),new Size(scroll.ViewportWidth,scroll.ViewportHeight));
            PreviewCount=0;
            foreach(var tile in tiles) {
                if(tile.Handle==IntPtr.Zero || !tile.Preview.IsArrangeValid) continue;
                var area=new Rect(tile.Preview.TranslatePoint(new Point(),this),tile.Preview.RenderSize);
                double ratio=Math.Min(area.Width/tile.Size.Width,area.Height/tile.Size.Height);
                if(ratio<=0) continue;
                double w=tile.Size.Width*ratio,h=tile.Size.Height*ratio;
                var rect=new Rect(area.X+(area.Width-w)/2,area.Y+(area.Height-h)/2,w,h);
                var visible=Rect.Intersect(viewport,rect);
                var prop=new Thumbnail{Flags=8};
                if(!visible.IsEmpty && visible.Height>1 && visible.Width>1) {
                    prop.Flags=1|2|8; prop.Visible=1;
                    prop.Destination=new Box{Left=(int)(visible.Left*dpi.M11),Top=(int)(visible.Top*dpi.M22),
                        Right=(int)(visible.Right*dpi.M11),Bottom=(int)(visible.Bottom*dpi.M22)};
                    prop.Source=new Box{Left=(int)((visible.Left-rect.Left)/ratio),Top=(int)((visible.Top-rect.Top)/ratio),
                        Right=(int)Math.Round((visible.Right-rect.Left)/ratio),Bottom=(int)Math.Round((visible.Bottom-rect.Top)/ratio)};
                }
                int update=DwmUpdateThumbnailProperties(tile.Handle,ref prop);
                if(update==0 && prop.Visible!=0) PreviewCount++;
                if(update!=0) {
                    DwmUnregisterThumbnail(tile.Handle); tile.Handle=IntPtr.Zero;
                    tile.Preview.Child=new TextBlock{Text="窗口已更改，请刷新",VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
                }
            }
        }
    }
}
