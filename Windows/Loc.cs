using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DogSC {
    static class Loc {
        public static string Language = "zh";
        public static bool English { get { return Language == "en"; } }
        static readonly Dictionary<string, string> map = new Dictionary<string, string> {
            {"素材","Media"},
            {"标题","Title"},
            {"字幕","Captions"},
            {"声音","Audio"},
            {"画面","Canvas"},
            {"助手","Assistant"},
            {"导出","Export"},
            {"保存","Save"},
            {"设置","Settings"},
            {"快捷键","Shortcuts"},
            {"录制","Record"},
            {"提词器","Teleprompter"},
            {"录制条","Recorder Bar"},
            {"打开工程","Open Project"},
            {"打开工程 / 视频  Ctrl+O","Open Project / Video  Ctrl+O"},
            {"打开工程 / 视频 Ctrl+O","Open Project / Video Ctrl+O"},
            {"打开工程文件夹","Open Project Folder"},
            {"打开保存文件夹","Open Folder"},
            {"文件夹","Folder"},
            {"保存 Ctrl+S","Save  Ctrl+S"},
            {"撤销 Ctrl+Z","Undo  Ctrl+Z"},
            {"重做 Ctrl+Y","Redo  Ctrl+Y"},
            {"快捷键  F1","Shortcuts  F1"},
            {"新录制","New Recording"},
            {"收起侧栏","Collapse Sidebar"},
            {"专注预览","Focus Preview"},
            {"退出预览","Exit Preview"},
            {"隐藏面板专注预览  Esc 退出","Hide panels for preview  Esc to exit"},
            {"录制范围","Capture Range"},
            {"刷新列表","Refresh List"},
            {"框选区域","Select Region"},
            {"框选屏幕区域","Select Screen Area"},
            {"30 FPS   ·   标准","30 FPS  ·  Standard"},
            {"60 FPS   ·   流畅","60 FPS  ·  Smooth"},
            {"30 FPS · 标准","30 FPS · Standard"},
            {"60 FPS · 流畅","60 FPS · Smooth"},
            {"帧率","Frame Rate"},
            {"倒计时","Countdown"},
            {"不倒计时","No countdown"},
            {"倒计时 3 秒","3 second countdown"},
            {"倒计时 5 秒","5 second countdown"},
            {"系统声音","System Audio"},
            {"麦克风","Microphone"},
            {"系统默认麦克风","System default microphone"},
            {"选择摄像头","Select camera"},
            {"选择窗口","Choose window"},
            {"选择要录制的窗口","Select a window to record"},
            {"预览摄像头 · 右键选择设备","Preview camera · Right-click to select a device"},
            {" · 右键选择设备"," · Right-click to select a device"},
            {"删除所选项  D","Delete selection  D"},
            {"正在读取设备…","Loading devices…"},
            {"没有找到摄像头","No cameras found"},
            {"没有找到麦克风","No microphones found"},
            {"上次选择的设备已断开","Previously selected device disconnected"},
            {"鼠标","Mouse"},
            {"显示光标","Show Cursor"},
            {"点击自动运镜","Auto Zoom on Clicks"},
            {"摄像头","Camera"},
            {"摄像头或采集卡","Camera or capture card"},
            {"不录相机","No camera"},
            {"相机画中画","Camera Picture-in-Picture"},
            {"仅相机","Camera Only"},
            {"设备","Device"},
            {"预览","Preview"},
            {"实时查看摄像头画面","Live camera preview"},
            {"保存位置","Save Location"},
            {"更改","Change"},
            {"开始录制","Start Recording"},
            {"录制整个显示器","Capture entire display"},
            {"录制单个窗口","Capture a single window"},
            {"摄像头 · 已关闭","Camera · Off"},
            {"摄像头 · 已开启","Camera · On"},
            {"麦克风 · 已关闭","Microphone · Off"},
            {"麦克风 · 已开启","Microphone · On"},
            {"系统声音 · 已关闭","System Audio · Off"},
            {"系统声音 · 已开启","System Audio · On"},
            {"更多录制设置","More recording settings"},
            {"继续剪辑上次的工程","Continue editing last project"},
            {"打开工程 / 视频","Open project / video"},
            {"悬浮提词器","Floating teleprompter"},
            {"退出","Quit"},
            {"正在录制","Recording"},
            {"标记","Marker"},
            {"停止","Stop"},
            {"暂停录制","Pause recording"},
            {"结束录制 Ctrl+Alt+R","Stop recording  Ctrl+Alt+R"},
            {"留下剪辑标记 Ctrl+Alt+M","Add edit marker  Ctrl+Alt+M"},
            {"选择画面","Select source"},
            {"选择录制范围","Select capture range"},
            {"静音","Muted"},
            {"含声音","With audio"},
            {"在播放头分割  S","Split at playhead  S"},
            {"裁掉片段开头  Q","Trim clip start  Q"},
            {"裁掉片段结尾  W","Trim clip end  W"},
            {"删除当前片段  D","Delete current clip  D"},
            {"添加或移除标记  M","Toggle marker  M"},
            {"复制片段  Ctrl+D","Duplicate clip  Ctrl+D"},
            {"向前移动片段","Move clip earlier"},
            {"向后移动片段","Move clip later"},
            {"从播放头补录旁白","Record voiceover from playhead"},
            {"剪辑助手  Ctrl+K","Editing Assistant  Ctrl+K"},
            {"上一帧  ←","Previous frame  ←"},
            {"下一帧  →","Next frame  →"},
            {"播放 / 暂停  空格","Play / Pause  Space"},
            {"时间线缩放  F","Timeline zoom  F"},
            {"缩放","Zoom"},
            {"裁剪画面  Enter 应用 / Esc 取消","Crop frame  Enter apply / Esc cancel"},
            {"构图参考线","Composition Guides"},
            {"在播放头添加","Add at playhead"},
            {"导入 SRT","Import SRT"},
            {"导出 SRT","Export SRT"},
            {"本机语音识别","Local Speech Recognition"},
            {"自适应","Auto"},
            {"自动运镜","Auto Zoom"},
            {"跟随点击","Follow Clicks"},
            {"缓动曲线","Easing Curve"},
            {"进入时长","Enter Duration"},
            {"退出时长","Exit Duration"},
            {"在播放头添加手动运镜","Add manual zoom at playhead"},
            {"还没有手动运镜，可在播放头位置添加。","No manual zoom shots yet. Add one at the playhead."},
            {"双击画面添加焦点，右击运镜轨上的琥珀色块可移除。","Double-click the preview to add a focus point; right-click an amber zoom block to remove it."},
            {"应用  Enter","Apply  Enter"},
            {"取消  Esc","Cancel  Esc"},
            {"文本","Text"},
            {"第二语言","Second Language"},
            {"素材起止时间（秒）","Source Time Range (s)"},
            {"应用起止时间","Apply Time Range"},
            {"删除字幕","Delete Caption"},
            {"全字幕样式","Caption Style"},
            {"字号  %","Font Size  %"},
            {"底框  %","Background  %"},
            {"离底部  %","Offset from Bottom  %"},
            {"显示第二语言","Show Second Language"},
            {"片段 速度","Clip Speed"},
            {"片段速度","Clip Speed"},
            {"导出当前片段  Alt + X","Export Current Clip  Alt + X"},
            {"主画面原声  %","Main Audio Volume  %"},
            {"全片静音","Mute All"},
            {"操作音效","Click Sound"},
            {"运镜音效","Zoom Sound"},
            {"音效音量  %","Effect Volume  %"},
            {"边距  %","Margin  %"},
            {"圆角  %","Corner Radius  %"},
            {"暗角  %","Vignette  %"},
            {"投影","Shadow"},
            {"水平镜像","Horizontal Mirror"},
            {"样机外框","Device Frame"},
            {"无","None"},
            {"笔记本电脑","Laptop"},
            {"手机边框","Phone"},
            {"场景背景","Scene Background"},
            {"取景","Framing"},
            {"裁剪画面","Crop Frame"},
            {"正在裁剪取景…","Cropping…"},
            {"恢复完整画面","Restore Full Frame"},
            {"选择背景图片","Choose Background Image"},
            {"保存为我的场景","Save as Preset"},
            {"套用我的场景","Apply Preset"},
            {"恢复原片比例与边距","Reset Aspect & Margin"},
            {"主画面","Main Track"},
            {"叠加轨道","Overlay Tracks"},
            {"声音轨道","Audio Tracks"},
            {"＋  追加到主画面","+  Append to Main"},
            {"＋  图片 / 视频画中画","+  Image / Video Overlay"},
            {"＋  遮挡隐私","+  Privacy Mask"},
            {"＋  局部模糊","+  Local Blur"},
            {"＋  聚光","+  Spotlight"},
            {"＋  居中标题","+  Centered Title"},
            {"＋  导入配乐或音效","+  Import Music / SFX"},
            {"＋  从播放头录旁白","●  Record Voiceover from Playhead"},
            {"原版配乐与音效","Built-in Music & SFX"},
            {"画布比例","Canvas Aspect"},
            {"适应素材","Match Source"},
            {"16 ∶ 9   横屏","16:9  Landscape"},
            {"9 ∶ 16   竖屏","9:16  Portrait"},
            {"1 ∶ 1   方形","1:1  Square"},
            {"4 ∶ 3","4:3"},
            {"2.39 ∶ 1","2.39:1"},
            {"深海","Deep Sea"},
            {"暮光","Twilight"},
            {"松石","Turquoise"},
            {"暖阳","Warm Sun"},
            {"素白","Soft White"},
            {"平滑移动","Smooth Motion"},
            {"静止后隐藏","Hide When Idle"},
            {"光标大小","Cursor Size"},
            {"时间校准（秒）","Time Offset (s)"},
            {"点击反馈","Click Feedback"},
            {"涟漪","Ripple"},
            {"定点光圈","Glow"},
            {"弹性脉冲","Pulse"},
            {"聚焦微闪","Burst"},
            {"线性","Linear"},
            {"二次方缓动","Quadratic"},
            {"三次方缓动","Cubic"},
            {"五次平滑","Quintic"},
            {"弹簧","Spring"},
            {"原始比例","Original"},
            {"正方形","Square"},
            {"圆形","Circle"},
            {"圆角矩形","Rounded"},
            {"描边  %","Outline  %"},
            {"描边颜色","Outline Color"},
            {"白色","White"},
            {"黑色","Black"},
            {"米金","Cream Gold"},
            {"浅蓝","Light Blue"},
            {"暖橘","Warm Orange"},
            {"草绿","Green"},
            {"标题内容","Title Text"},
            {"文字颜色","Text Color"},
            {"文字阴影","Text Shadow"},
            {"入场动效","Entrance Animation"},
            {"模糊强度","Blur Strength"},
            {"宽高比","Aspect Ratio"},
            {"轨道音量  %","Track Volume  %"},
            {"复制此素材样式","Copy Layer Style"},
            {"粘贴样式到同类素材","Paste Style to Same Kind"},
            {"移除这条素材","Remove This Layer"},
            {"移除这个手动运镜","Remove This Manual Zoom"},
            {"手动运镜片段","Manual Zoom Shot"},
            {"开始时间（秒）","Start Time (s)"},
            {"结束时间（秒）","End Time (s)"},
            {"焦点 X %","Focus X %"},
            {"焦点 Y %","Focus Y %"},
            {"缩放倍率","Zoom Scale"},
            {"从左侧添加标题，或点选时间线上的标题。","Add a title from the left panel, or select a title on the timeline."},
            {"本机剪辑指令（规则解析，不联网）","Local Editing Commands (rules, offline)"},
            {"执行指令","Run Command"},
            {"声音识别由 Windows 本机语音引擎完成，结果可逐句校对；操作不会上传到外部服务。","Speech recognition runs locally with the Windows speech engine. Review captions before export; nothing is uploaded."},
            {"导出成片","Export Video"},
            {"音轨已启用","Audio on"},
            {"无有效音源","No active audio"},
            {ExportOptions.NoAudio,"Unmute or select a clip with audio to export M4A."},
            {"请填写导出文件路径。","Enter an output path."},
            {"导出路径无效，请重新选择。","Choose a valid output path."},
            {"请选择其他导出文件名，避免覆盖工程素材。","Choose a different name to avoid replacing a project file."},
            {"导出失败，请检查素材和保存位置后重试。","Export failed. Check the media and destination, then retry."},
            {"用时","Elapsed"},
            {"格式","Format"},
            {"MP4 · H.264","MP4 · H.264"},
            {"MP4 · HEVC","MP4 · HEVC"},
            {"M4A · 音频","M4A · Audio"},
            {"M4A 音频","M4A Audio"},
            {"分辨率","Resolution"},
            {"原始尺寸","Original Size"},
            {"1080p","1080p"},
            {"1440p","1440p"},
            {"4K","4K"},
            {"保持原始帧率","Keep Source Rate"},
            {"30 FPS","30 FPS"},
            {"60 FPS","60 FPS"},
            {"仅导出当前片段","Export Current Clip Only"},
            {"硬件加速编码（NVENC / QSV / AMF，可用时）","Hardware Encoding (NVENC / QSV / AMF when available)"},
            {"开始导出","Start Export"},
            {"取消","Cancel"},
            {"这里保存的是新录制与导出的默认值，不会修改当前已打开的工程参数。","Defaults for new recordings and exports. The current project is not changed."},
            {"界面语言","Interface Language"},
            {"录制默认","Recording Defaults"},
            {"默认保存位置","Default Save Location"},
            {"导出默认","Export Defaults"},
            {"编码","Codec"},
            {"H.264","H.264"},
            {"HEVC","HEVC"},
            {"默认使用硬件加速编码（可用时）","Use hardware encoding by default when available"},
            {"摄像头美颜（新录制与实时预览）","Camera Beauty (new recordings & live preview)"},
            {"启用本机 MCP 接口（仅 127.0.0.1:17890）","Enable local MCP endpoint (127.0.0.1:17890 only)"},
            {"恢复默认","Restore Defaults"},
            {"保存设置","Save Settings"},
            {"在时间线或预览中使用，输入框聚焦时不会触发单键快捷键。","Used in timeline or preview. Single-key shortcuts are ignored while typing in a field."},
            {"点击按键即可修改；按 F1 可随时打开或关闭这个面板。","Click a key to rebind it. Press F1 to open or close this panel."},
            {"输入框聚焦时不会触发单键快捷键","Single-key shortcuts do not fire while typing"},
            {"在播放头分割当前片段","Split current clip at playhead"},
            {"裁掉开头到播放头","Trim clip start to playhead"},
            {"裁掉结尾到播放头","Trim clip end to playhead"},
            {"删除当前片段","Delete current clip"},
            {"添加 / 移除标记","Toggle marker"},
            {"时间轴缩放复位","Reset timeline zoom"},
            {"播放 / 暂停","Play / Pause"},
            {"逐帧移动","Step frame"},
            {"上一段 / 下一段","Previous / Next clip"},
            {"添加手动运镜焦点","Add manual zoom focus"},
            {"移除对应焦点","Remove focus point"},
            {"保存工程","Save Project"},
            {"导出当前片段","Export Current Clip"},
            {"打开工程或视频","Open Project or Video"},
            {"打开剪辑助手","Open Editing Assistant"},
            {"撤销","Undo"},
            {"重做","Redo"},
            {"复制片段","Duplicate Clip"},
            {"复制 / 粘贴片段","Copy / Paste Clip"},
            {"录制中停止","Stop recording"},
            {"录制中标记","Marker while recording"},
            {"取消拖动 / 退出专注预览","Cancel drag / exit focus preview"},
            {"空格","Space"},
            {"双击预览","Double-click preview"},
            {"右击运镜块","Right-click zoom block"},
            {"已保存","Saved"},
            {"未保存 · Ctrl+S","Unsaved · Ctrl+S"},
            {"已保存工程。","Project saved."},
            {"工程已保存","Project saved"},
            {"已取消导出。","Export cancelled."},
            {"导出完成","Export complete"},
            {"设置已保存。","Settings saved."},
            {"已复制素材样式，可粘贴到同类素材。","Layer style copied."},
            {"声音分析在本机执行。识别使用 Windows 已安装的语音引擎，会替换当前字幕。","Audio analysis runs locally with the installed Windows speech engine and replaces current captions."},
            {"运镜","Motion"},
            {"叠加","Overlay"},
            {"柔焦 / 景深  %","Soft Focus / Depth  %"},
            {"开场淡入","Intro Fade"},
            {"已取消裁剪。","Crop cancelled."},
            {"裁剪已应用，可随时按 Ctrl+Z 撤销。","Crop applied. Press Ctrl+Z to undo."},
        };
        static readonly Dictionary<string, string> reverse = BuildReverse();
        static Dictionary<string, string> BuildReverse() {
            var result = new Dictionary<string, string>();
            foreach (var pair in map) if (!result.ContainsKey(pair.Value)) result[pair.Value] = pair.Key;
            return result;
        }
        public static string T(string chinese) {
            if (string.IsNullOrEmpty(chinese) || !English) return chinese;
            string value;
            return map.TryGetValue(chinese, out value) ? value : chinese;
        }
        public static string L(string text) {
            if (string.IsNullOrEmpty(text)) return text;
            string value;
            if (English) return map.TryGetValue(text, out value) ? value : text;
            return reverse.TryGetValue(text, out value) ? value : text;
        }
        public static void Apply(DependencyObject root) {
            if (root == null) return;
            var seen = new HashSet<DependencyObject>();
            Walk(root, seen);
        }
        static void Walk(DependencyObject node, HashSet<DependencyObject> seen) {
            if (node == null || !seen.Add(node)) return;
            var text = node as TextBlock;
            if (text != null && !string.IsNullOrEmpty(text.Text)) text.Text = L(text.Text);
            var button = node as Button;
            if (button != null) {
                if (button.Content is string) button.Content = L((string)button.Content);
            }
            var check = node as CheckBox;
            if (check != null) {
                if (check.Content is string) check.Content = L((string)check.Content);
            }
            var item = node as ComboBoxItem;
            if (item != null) {
                if (item.Content is string) item.Content = L((string)item.Content);
            }
            var combo = node as ComboBox;
            if (combo != null) {
                foreach (object entry in combo.Items) {
                    var comboItem = entry as ComboBoxItem;
                    if (comboItem != null && comboItem.Content is string) comboItem.Content = L((string)comboItem.Content);
                }
            }
            var element = node as FrameworkElement;
            if (element != null && element.ToolTip is string) element.ToolTip = L((string)element.ToolTip);
            foreach (object child in LogicalTreeHelper.GetChildren(node)) {
                var dep = child as DependencyObject;
                if (dep != null) Walk(dep, seen);
            }
            var visual = node as Visual;
            if (visual != null) {
                int count = VisualTreeHelper.GetChildrenCount(node);
                for (int i = 0; i < count; i++) Walk(VisualTreeHelper.GetChild(node, i), seen);
            }
        }
    }

    partial class Studio {
        void ApplyLanguage() {
            Loc.Language = settingsData != null && settingsData.Language == "en" ? "en" : "zh";
            Loc.Apply(win);
            if (quickWin != null) Loc.Apply(quickWin);
            if (project != null) { Panels(); DrawTimeline(); }
            if (win.FindName("Quick") != null) { try { QuickState(); } catch (Exception) { } }
        }
    }
}
