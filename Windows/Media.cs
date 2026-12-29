using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;

namespace DogSC {
    class Media {
        public int Width, Height;
        public double Duration, Rate;
        public bool Audio;
        public string PathName;

        public static string Num(double v) { return v.ToString("0.######",CultureInfo.InvariantCulture); }
        public static string Q(string file) { return "\"" + file + "\""; }
        public static ProcessStartInfo Tool(string exe, string args, string dir) {
            string local = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,exe+".exe");
            return new ProcessStartInfo(File.Exists(local) ? local : exe+".exe",args) {
                WorkingDirectory = dir, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardError = true, StandardErrorEncoding = Encoding.UTF8
            };
        }
        public static void Run(string args, string dir, CancellationToken cancel = default(CancellationToken), Action<double> progress = null) {
            var info = Tool("ffmpeg", "-hide_banner -loglevel error -nostdin -n -progress pipe:1 "+args, dir);
            info.RedirectStandardOutput = true;
            using (var child = new Process {StartInfo = info}) {
                cancel.ThrowIfCancellationRequested();
                child.Start();
                using (cancel.Register(delegate {
                    try { if (!child.HasExited) child.Kill(); } catch (InvalidOperationException) { }
                })) {
                    var errors = child.StandardError.ReadToEndAsync();
                    string line;
                    while ((line = child.StandardOutput.ReadLine()) != null) {
                        long us;
                        if (progress != null && line.StartsWith("out_time_us=") && long.TryParse(line.Substring(12),out us))
                            progress(us/1000000.0);
                    }
                    child.WaitForExit();
                    cancel.ThrowIfCancellationRequested();
                    if (child.ExitCode != 0) throw new IOException("FFmpeg 处理失败\n"+errors.Result);
                }
            }
        }
        public class StreamInfo {
            public string codec_type {get;set;}
            public int width {get;set;}
            public int height {get;set;}
            public string avg_frame_rate {get;set;}
            public string duration {get;set;}
        }
        public class ProbeInfo {
            public StreamInfo[] streams {get;set;}
            public StreamInfo format {get;set;}
        }
        const string ProbeFields="stream=codec_type,width,height,duration,avg_frame_rate:format=duration";
        static Process StartProbe(string file,bool deferred) {
            string fields=deferred ? "-/show_entries pipe:0" : "-show_entries "+ProbeFields;
            var info = Tool("ffprobe","-v error -protocol_whitelist file "+fields+" -of json "+Q(file), Path.GetDirectoryName(file));
            info.RedirectStandardInput = deferred;
            info.RedirectStandardOutput = true;
            return Process.Start(info);
        }
        public static Media Probe(string file) {
            using(var child=StartProbe(file,false)) return ReadProbe(child,file);
        }
        static Media ReadProbe(Process child,string file) {
            var error = child.StandardError.ReadToEndAsync();
            string data = child.StandardOutput.ReadToEnd();
            child.WaitForExit();
            if (child.ExitCode != 0) throw new IOException("视频读取失败\n"+error.Result);
            var probe = Project.Json().Deserialize<ProbeInfo>(data);
            var v = probe.streams.FirstOrDefault(s => s.codec_type=="video");
            double duration;
            if (v == null || v.width < 16 || v.height < 16 ||
                !double.TryParse(v.duration ?? probe.format.duration, NumberStyles.Float, CultureInfo.InvariantCulture, out duration) || !(duration > 0))
                throw new IOException("未找到可用的视频轨道。");
            string[] rate = (v.avg_frame_rate ?? "0/1").Split('/');
            double fps = double.Parse(rate[0],CultureInfo.InvariantCulture)/double.Parse(rate[1],CultureInfo.InvariantCulture);
            return new Media { Width = v.width, Height = v.height, Duration = duration, PathName = file, Rate = fps,
                Audio = probe.streams.Any(s => s.codec_type=="audio") };
        }

        static volatile bool useSerialProbe;
        static Media EncodeVideo(string args,string dir,string part,CancellationToken cancel,Action<double> progress) {
            // Let ffprobe load while FFmpeg encodes. It waits for the option value
            // on stdin before opening the MP4, which must be finalized first.
            using(var check=useSerialProbe ? null : StartProbe(part,true)) {
                try {
                    Run(args,dir,cancel,progress);
                    if(check!=null && !check.HasExited) {
                        try {
                            using(var input=check.StandardInput) input.Write(ProbeFields);
                            return ReadProbe(check,part);
                        } catch(IOException) { } // Retry with ordinary arguments below.
                    }
                } finally {
                    if(check!=null && !check.HasExited) {
                        try { check.Kill(); } catch(InvalidOperationException) { }
                        check.WaitForExit();
                    }
                }
            }
            // Older ffprobe builds may reject -/show_entries. Only remember the
            // fallback if the same file passed the standard probe.
            cancel.ThrowIfCancellationRequested();
            var result=Probe(part);
            useSerialProbe=true;
            return result;
        }

        // Convert imported media to a self-contained WPF-compatible project, leaving the source untouched.
        public static Media Import(string file, string dir, int fps, string mic) {
            string output = Path.Combine(dir,"screen.mp4");
            string args = "-protocol_whitelist file -i "+Q(file);
            if (mic != null) {
                args += " -protocol_whitelist file -i "+Q(mic);
                args += Probe(file).Audio ? " -filter_complex \"[0:a][1:a]amix=inputs=2:normalize=0[a]\" -map 0:v:0 -map \"[a]\"" : " -map 0:v:0 -map 1:a:0";
            } else args += " -map 0:v:0 -map 0:a:0?";
            Run(args+" -vf \"fps="+fps+",pad=ceil(iw/2)*2:ceil(ih/2)*2,setsar=1\" -pix_fmt yuv420p -c:v libx264 -threads 4 -crf 17 -preset veryfast -c:a aac -ac 2 -ar 48000 -movflags +faststart "+Q(output),dir);
            return Probe(output);
        }

        static HashSet<string> encoders;
        static readonly object encoderGate = new object();
        public static bool HasHardwareEncoder(bool hevc) { EnsureEncoders(); return HardwareCandidates(hevc).Count > 0; }
        static void EnsureEncoders() {
            if (encoders != null) return;
            lock (encoderGate) {
                if (encoders != null) return;
                var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                try {
                    var info = Tool("ffmpeg", "-hide_banner -encoders", AppDomain.CurrentDomain.BaseDirectory);
                    info.RedirectStandardOutput = true;
                    using (var child = Process.Start(info)) {
                        var error = child.StandardError.ReadToEndAsync();
                        string text = child.StandardOutput.ReadToEnd();
                        child.WaitForExit();
                        foreach (string line in text.Split('\n')) {
                            string[] parts = line.Trim().Split(new[]{' ','\t'}, StringSplitOptions.RemoveEmptyEntries);
                            if (parts.Length >= 2 && parts[0].Length == 6 && parts[0][0] == 'V') set.Add(parts[1]);
                        }
                    }
                } catch (Exception) { }
                encoders = set;
            }
        }
        public static List<string> HardwareCandidates(bool hevc) {
            EnsureEncoders();
            var list = new List<string>();
            foreach (string name in hevc ? new[]{"hevc_nvenc","hevc_qsv","hevc_amf"} : new[]{"h264_nvenc","h264_qsv","h264_amf"})
                if (encoders != null && encoders.Contains(name)) list.Add(name);
            return list;
        }
        static string HardwareArgs(bool hevc, string name) {
            if (name == "h264_nvenc") return "-c:v h264_nvenc -preset p4 -cq 20 -b:v 0 -pix_fmt yuv420p ";
            if (name == "hevc_nvenc") return "-c:v hevc_nvenc -preset p4 -cq 22 -b:v 0 -tag:v hvc1 -pix_fmt yuv420p ";
            if (name == "h264_qsv") return "-c:v h264_qsv -global_quality 20 -pix_fmt nv12 ";
            if (name == "hevc_qsv") return "-c:v hevc_qsv -global_quality 22 -tag:v hvc1 -pix_fmt nv12 ";
            if (name == "h264_amf") return "-c:v h264_amf -quality speed -qp_i 20 -qp_p 20 -pix_fmt yuv420p ";
            if (name == "hevc_amf") return "-c:v hevc_amf -quality speed -qp_i 22 -qp_p 22 -tag:v hvc1 -pix_fmt yuv420p ";
            return null;
        }
        public void Export(Project p, string destination, bool hevc, bool limitHD, CancellationToken cancel, Action<double> progress) {
            Export(p,destination,hevc,limitHD,false,cancel,progress);
        }
        public string Export(Project p, string destination, bool hevc, bool limitHD, bool hardware, CancellationToken cancel, Action<double> progress) {
            cancel.ThrowIfCancellationRequested();
            string dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"DogSC-"+Guid.NewGuid().ToString("N"))).FullName;
            bool audioOnly=destination.EndsWith(".m4a",StringComparison.OrdinalIgnoreCase);
            string part = destination+"."+Guid.NewGuid().ToString("N")+(audioOnly?".tmp.m4a":".tmp.mp4");
            try {
                var pipeline=new RenderGraph(this,p,dir,limitHD,audioOnly);
                string args=pipeline.Build(), tail="-movflags +faststart "+Q(part);
                var candidates=hardware && !audioOnly ? HardwareCandidates(hevc) : new List<string>();
                candidates.Add(null); // Software fallback shares the same graph, cursor and subtitles.
                string used=null;
                foreach(string encoder in candidates) {
                    string options=audioOnly ? "" : HardwareArgs(hevc,encoder) ??
                        ((hevc ? "-c:v libx265 -x265-params pools=4 -tag:v hvc1 -crf 22 " : "-c:v libx264 -threads 4 -crf 18 ")+"-preset veryfast -pix_fmt yuv420p ");
                    try {
                        if(audioOnly) Run(args+options+tail,dir,cancel,progress);
                        else {
                            var result=EncodeVideo(args+options+tail,dir,part,cancel,progress);
                            if(Math.Abs(result.Duration-p.Duration)>.15 || result.Audio!=pipeline.Audio ||
                                result.Width!=pipeline.Canvas.W || result.Height!=pipeline.Canvas.H)
                                throw new IOException("导出检查未通过，请检查素材或剪辑区间。");
                        }
                        used=encoder;
                        break;
                    } catch(IOException) {
                        if(encoder==null) throw;
                        cancel.ThrowIfCancellationRequested();
                        if(File.Exists(part)) File.Delete(part);
                    }
                }
                cancel.ThrowIfCancellationRequested();
                Publish(part,destination);
                return used;
            } finally {
                if (File.Exists(part)) File.Delete(part);
                try { Directory.Delete(dir,true); } catch (Exception) { }
            }
        }
        internal static void Publish(string part,string destination) {
            if(File.Exists(destination)) File.Replace(part,destination,null);
            else File.Move(part,destination);
        }
    }
}
