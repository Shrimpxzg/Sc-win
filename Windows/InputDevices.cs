using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using NAudio.CoreAudioApi;

namespace DogSC {
    sealed class InputDevice {
        public string Id,Name;
        public override string ToString() { return Name; }

        public static List<InputDevice> Microphones() {
            var result=new List<InputDevice>();
            using(var devices=new MMDeviceEnumerator()) {
                foreach(var endpoint in devices.EnumerateAudioEndPoints(DataFlow.Capture,DeviceState.Active))
                    using(endpoint) result.Add(new InputDevice{Id=endpoint.ID,Name=endpoint.FriendlyName});
            }
            DistinguishNames(result);
            if(result.Count>0) result.Insert(0,new InputDevice{Name="系统默认麦克风"});
            return result;
        }

        public static List<InputDevice> Cameras() {
            var info=Media.Tool("ffmpeg","-hide_banner -list_devices true -f dshow -i dummy",AppDomain.CurrentDomain.BaseDirectory);
            using(var proc=Process.Start(info)) {
                var log=proc.StandardError.ReadToEndAsync();
                if(!proc.WaitForExit(6000)) {
                    proc.Kill();
                    throw new IOException("读取摄像头超时，请重新选择。");
                }
                return ParseCameras(log.Result);
            }
        }

        // DirectShow's alternative path remains unambiguous for two identical USB cameras.
        internal static List<InputDevice> ParseCameras(string log) {
            var result=new List<InputDevice>();
            InputDevice current=null;
            foreach(var line in log.Split('\n')) {
                int a=line.IndexOf('"'),b=line.LastIndexOf('"');
                if(a<0 || b<=a+1) continue;
                string name=line.Substring(a+1,b-a-1);
                if(line.Contains("Alternative name")) {
                    if(current!=null) current.Id=name;
                    current=null;
                } else if(line.Contains("(video)")) {
                    current=new InputDevice{Id=name,Name=name};
                    result.Add(current);
                } else current=null;
            }
            DistinguishNames(result);
            return result;
        }
        static void DistinguishNames(List<InputDevice> result) {
            foreach(var group in result.GroupBy(x=>x.Name).Where(g=>g.Count()>1)) {
                int index=0;
                foreach(var device in group) device.Name+=" ("+(++index)+")";
            }
        }
    }

    partial class Studio {
        InputDevice selectedCamera;
        int cameraRequest;
        Func<bool,List<InputDevice>> enumerateInputs=cam=>cam?InputDevice.Cameras():InputDevice.Microphones();
        ContextMenu NewMenu(Button button) {
            return new ContextMenu { PlacementTarget=button,Placement=PlacementMode.Top,VerticalOffset=-5,
                Style=(Style)win.FindResource("MenuBox"),FontFamily=win.FontFamily };
        }
        void MenuRow(ContextMenu menu,string label,bool selected,Action choose) {
            label=Loc.T(label);
            var row=new MenuItem { Header=new TextBlock{Text=label,TextTrimming=TextTrimming.CharacterEllipsis,MaxWidth=374},
                ToolTip=label,IsChecked=selected,IsEnabled=choose!=null,Style=(Style)win.FindResource("MenuItemBox") };
            if(choose!=null) row.Click+=(s,e)=>choose();
            menu.Items.Add(row);
        }
        void SaveInputs() {
            settingsData.MicOn=Checked("Mic");
            settingsData.SystemOn=Checked("Loopback");
            settingsData.Save();
            QuickState();
        }
        void BindInputs() {
            foreach(string name in new[]{"QuickMic","QuickCam","Mic","CamPreview"}) {
                var control=Get<Control>(name);
                bool cam=name=="QuickCam" || name=="CamPreview";
                control.MouseRightButtonUp+=(s,e)=>{
                    e.Handled=true;
                    DeviceMenu(cam,control as Button ?? Get<Button>("MicDevice"));
                };
            }
            Clicked("MicDevice",()=>DeviceMenu(false,Get<Button>("MicDevice")));
            Get<CheckBox>("Loopback").Click+=(s,e)=>SaveInputs();
            Get<CheckBox>("Mic").Click+=(s,e)=>SaveInputs();
            Clicked("CameraDevice",()=>DeviceMenu(true,Get<Button>("CameraDevice")));
            var mode=Get<ComboBox>("CameraMode");
            mode.SelectionChanged+=(s,e)=>{
                Get<ComboBox>("Sources").IsEnabled=mode.SelectedIndex!=2;
                if(mode.SelectedIndex<=0) { cameraRequest++; selectedCamera=null; ClosePreview(); }
                else if(selectedCamera==null) EnableCamera(quickWin.IsVisible || cameraPreview!=null);
                QuickState();
            };
        }
        async void DeviceMenu(bool camera,Button anchor) {
            if(busy || Recording) return;
            var menu=NewMenu(anchor);
            anchor.ContextMenu=menu;
            MenuRow(menu,"正在读取设备…",false,null);
            menu.Closed+=(s,e)=>{ if(anchor.ContextMenu==menu) anchor.ContextMenu=null; };
            menu.IsOpen=true;
            try {
                var devices=await Task.Run(()=>enumerateInputs(camera));
                if(!menu.IsOpen) return;
                menu.Items.Clear();
                string id=camera?settingsData.CameraId:settingsData.MicId;
                if(devices.Count==0) MenuRow(menu,camera?"没有找到摄像头":"没有找到麦克风",false,null);
                else if(!string.IsNullOrEmpty(id) && !devices.Any(d=>d.Id==id))
                    MenuRow(menu,"上次选择的设备已断开",false,null);
                foreach(var item in devices) {
                    MenuRow(menu,item.Name,item.Id==id || (camera && id==null && item==devices[0]),()=>{
                        if(camera) SelectCamera(item,true);
                        else {
                            settingsData.MicId=item.Id; settingsData.MicName=item.Name;
                            Get<CheckBox>("Mic").IsChecked=true; SaveInputs();
                        }
                    });
                }
            } catch(Exception ex) {
                menu.Items.Clear(); MenuRow(menu,"无法读取设备："+ex.Message,false,null);
            }
        }
        async void EnableCamera(bool preview) {
            int request=++cameraRequest;
            try {
                var choices=await Task.Run(()=>enumerateInputs(true));
                if(request!=cameraRequest || busy || project!=null) return;
                var device=string.IsNullOrEmpty(settingsData.CameraId)?choices.FirstOrDefault():choices.Find(x=>x.Id==settingsData.CameraId);
                if(device==null) throw new IOException(choices.Count==0?"没有找到摄像头或采集卡。":"上次选择的摄像头已断开，请重新选择设备。");
                if(Get<ComboBox>("CameraMode").SelectedIndex<=0) {
                    if(preview) ShowPreview(device);
                } else SelectCamera(device,preview);
            } catch(Exception ex) {
                if(request!=cameraRequest) return;
                Get<ComboBox>("CameraMode").SelectedIndex=0;
                if(quickWin.IsVisible) Text("QuickDetail",ex.Message); else Status(ex.Message);
            }
        }
        void SelectCamera(InputDevice device,bool preview) {
            cameraRequest++;
            selectedCamera=device;
            settingsData.CameraId=device.Id; settingsData.CameraName=device.Name;
            var mode=Get<ComboBox>("CameraMode");
            if(mode.SelectedIndex<=0) mode.SelectedIndex=1;
            SaveInputs();
            if(preview) ShowPreview(device);
        }
    }
}
