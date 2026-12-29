using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Net;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DogSC {
    public class AssistantCommand {
        public string Action;
        public double Value;
        public bool Flag;
        public string Raw;
    }

    partial class Studio {
        string lastStatus = "";
        public static AssistantCommand ParseAssistant(string input) {
            string text = (input ?? "").Trim();
            if (text.Length == 0) return null;
            string lower = text.ToLowerInvariant();
            var match = Regex.Match(text, @"(-?\d+(?:\.\d+)?)");
            double number = match.Success ? double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
            bool hasNumber = match.Success;
            if (text.Contains("撤销") || lower.Contains("undo")) return new AssistantCommand { Action = "undo", Raw = text };
            if (text.Contains("帮助") || lower == "help") return new AssistantCommand { Action = "help", Raw = text };
            if ((text.Contains("停顿") || lower.Contains("silence")) && (text.Contains("剪") || text.Contains("删") || text.Contains("去掉") || text.Contains("去除") || lower.Contains("remove") || lower.Contains("cut")))
                return new AssistantCommand { Action = "removeSilence", Raw = text };
            if ((text.Contains("字幕") || lower.Contains("caption") || lower.Contains("subtitle")) && (text.Contains("生成") || text.Contains("识别") || text.Contains("添加") || lower.Contains("generate") || lower.Contains("recognize")))
                return new AssistantCommand { Action = "captions", Raw = text };
            if ((text.Contains("恢复") || text.Contains("开启") || text.Contains("打开") || lower.Contains("enable")) && text.Contains("运镜"))
                return new AssistantCommand { Action = "autoZoom", Value = 1, Raw = text };
            if ((text.Contains("关闭") || text.Contains("取消") || lower.Contains("disable")) && text.Contains("运镜"))
                return new AssistantCommand { Action = "autoZoom", Value = 0, Raw = text };
            if ((text.Contains("全片静音") || text.Contains("全部静音") || lower.Contains("mute all")) && !text.Contains("取消"))
                return new AssistantCommand { Action = "mute", Raw = text };
            if (text.Contains("取消静音") || text.Contains("解除静音"))
                return new AssistantCommand { Action = "unmute", Raw = text };
            if (hasNumber && (text.Contains("倍速") || text.Contains("速度") || text.Contains("倍率") || lower.Contains("speed") || lower.Contains("zoom"))) {
                if (text.Contains("倍速") || text.Contains("速度") || lower.Contains("speed"))
                    return new AssistantCommand { Action = "speed", Value = number, Raw = text };
                return new AssistantCommand { Action = "zoom", Value = number, Raw = text };
            }
            if (hasNumber && (text.Contains("开头") || text.Contains("前面") || text.Contains("开头几秒") || lower.Contains("trim start") || lower.Contains("cut start")))
                return new AssistantCommand { Action = "trimStart", Value = number, Raw = text };
            if (hasNumber && (text.Contains("结尾") || text.Contains("末尾") || text.Contains("最后") || lower.Contains("trim end") || lower.Contains("cut end")))
                return new AssistantCommand { Action = "trimEnd", Value = number, Raw = text };
            if (text.Contains("导出") || lower.Contains("export")) {
                bool segment = text.Contains("当前片段") || text.Contains("片段") || lower.Contains("segment");
                return new AssistantCommand { Action = segment ? "exportSegment" : "export", Raw = text };
            }
            return null;
        }

        void TrimTimelineSeconds(double seconds, bool fromStart) {
            if (project == null) return;
            seconds = Math.Max(0, Math.Min(project.Duration - .05, seconds));
            if (seconds <= .001) return;
            Remember();
            double remain = seconds;
            while (remain > 0.0001 && project.Clips.Count > 0) {
                var clip = fromStart ? project.Clips[0] : project.Clips[project.Clips.Count - 1];
                if (remain >= clip.Length - .001 && project.Clips.Count > 1) {
                    remain -= clip.Length;
                    if (fromStart) project.Clips.RemoveAt(0); else project.Clips.RemoveAt(project.Clips.Count - 1);
                    continue;
                }
                double cut = Math.Min(remain, Math.Max(0, clip.Length - .05));
                if (fromStart) clip.Start = Math.Min(clip.End - .05, clip.Start + cut * clip.Speed);
                else clip.End = Math.Max(clip.Start + .05, clip.End - cut * clip.Speed);
                remain -= cut;
            }
            position = fromStart ? 0 : Math.Min(position, project.Duration);
            Update();
            Status("已剪掉" + (fromStart ? "开头" : "结尾") + " " + seconds.ToString("0.##") + " 秒，可按 Ctrl+Z 撤销。");
        }

        void RunAssistantCommand(string input) {
            if (project == null || busy) return;
            var cmd = ParseAssistant(input);
            if (cmd == null) {
                Status("未理解指令。示例：剪掉开头 3 秒、剪掉结尾 2 秒、自动剪掉停顿、生成字幕、恢复自动运镜、倍率 1.8、当前片段 2 倍速、全片静音、撤销、导出。");
                return;
            }
            Pause();
            switch (cmd.Action) {
                case "trimStart": TrimTimelineSeconds(cmd.Value, true); break;
                case "trimEnd": TrimTimelineSeconds(cmd.Value, false); break;
                case "removeSilence": Analyze(false); break;
                case "captions": Analyze(true); break;
                case "autoZoom":
                    Remember(); project.Follow = cmd.Value > 0.5; Update();
                    Status(project.Follow ? "已开启自动运镜。" : "已关闭自动运镜。");
                    break;
                case "mute": Remember(); project.Mute = true; Update(); Status("已开启全片静音。"); break;
                case "unmute": Remember(); project.Mute = false; Update(); Status("已取消全片静音。"); break;
                case "zoom":
                    Remember(); project.Zoom = Math.Max(1, Math.Min(3, cmd.Value)); Update();
                    Status("自动运镜倍率已设为 " + project.Zoom.ToString("0.##") + "×。");
                    break;
                case "speed":
                    if (project.Clips.Count == 0) break;
                    Remember(); project.Clips[active].Speed = Math.Max(.25, Math.Min(4, cmd.Value)); Update();
                    Status("当前片段速度已设为 " + project.Clips[active].Speed.ToString("0.##") + "×。");
                    break;
                case "undo": Undo(); break;
                case "export": Export(); break;
                case "exportSegment": Export(true); break;
                case "help":
                    Status("可用指令：剪掉开头/结尾 N 秒、自动剪掉停顿、生成字幕、恢复/关闭自动运镜、倍率 N、当前片段 N 倍速、全片静音、取消静音、撤销、导出、导出当前片段。");
                    break;
            }
        }

        void BuildAssistantPanel() {
            Label(props, "本机剪辑指令（规则解析，不联网）", true);
            var box = new TextBox { Text = "", Margin = new Thickness(0, 0, 0, 8), AcceptsReturn = false };
            box.KeyDown += (s, e) => { if (e.Key == Key.Enter) { RunAssistantCommand(box.Text); e.Handled = true; } };
            props.Children.Add(box);
            ActionRow(props, "执行指令", () => RunAssistantCommand(box.Text));
            Label(props, "示例：剪掉开头 3 秒 · 剪掉结尾 2 秒 · 自动剪掉停顿 · 生成字幕 · 恢复自动运镜 · 倍率 1.8 · 当前片段 2 倍速 · 全片静音 · 撤销");
            Label(props, "声音识别由 Windows 本机语音引擎完成，结果可逐句校对；操作不会上传到外部服务。");
        }
    }

    // Minimal MCP (JSON-RPC 2.0) endpoint over local HTTP. Only reachable on 127.0.0.1 when enabled in Settings.
    static class McpTiny {
        public static string Handle(string body, Func<string> summary, Func<string, string> command) {
            object id = null;
            try {
                var request = Project.Json().Deserialize<Dictionary<string, object>>(body);
                if (request == null) return Error(null, -32700, "parse error");
                object idValue;
                if (request.TryGetValue("id", out idValue)) id = idValue;
                object methodValue;
                string method = request.TryGetValue("method", out methodValue) ? methodValue as string : null;
                Dictionary<string, object> parameters = null;
                object paramsValue;
                if (request.TryGetValue("params", out paramsValue)) parameters = paramsValue as Dictionary<string, object>;
                if (method == "initialize") {
                    var result = new Dictionary<string, object> {
                        {"protocolVersion","2024-11-05"},
                        {"capabilities", new Dictionary<string, object> { {"tools", new Dictionary<string, object>()} }},
                        {"serverInfo", new Dictionary<string, object> { {"name","DogSC Windows"}, {"version","0.4.3-win"} }}
                    };
                    return Response(id, result);
                }
                if (method == "notifications/initialized" || method == "ping") return Response(id, new Dictionary<string, object>());
                if (method == "tools/list") {
                    var tools = new List<Dictionary<string, object>> {
                        new Dictionary<string, object> {
                            {"name","get_project_summary"},
                            {"description","Return the current DogSC project summary (duration, clips, captions, layers, zoom, follow)."},
                            {"inputSchema", new Dictionary<string, object> { {"type","object"}, {"properties", new Dictionary<string, object>()} }}
                        },
                        new Dictionary<string, object> {
                            {"name","run_edit_command"},
                            {"description","Run a local editing command such as '剪掉开头 3 秒', '自动剪掉停顿', '生成字幕', '倍率 1.8', '全片静音', '撤销'."},
                            {"inputSchema", new Dictionary<string, object> {
                                {"type","object"},
                                {"properties", new Dictionary<string, object> { {"command", new Dictionary<string, object> { {"type","string"} }} }},
                                {"required", new object[]{"command"}}
                            }}
                        }
                    };
                    return Response(id, new Dictionary<string, object> { {"tools", tools} });
                }
                if (method == "tools/call") {
                    if (parameters == null) return Error(id, -32602, "missing params");
                    object toolNameValue;
                    string tool = parameters.TryGetValue("name", out toolNameValue) ? toolNameValue as string : null;
                    object argumentsValue;
                    Dictionary<string, object> arguments = parameters.TryGetValue("arguments", out argumentsValue) ? argumentsValue as Dictionary<string, object> : null;
                    string text;
                    if (tool == "get_project_summary") text = summary == null ? "{}" : summary();
                    else if (tool == "run_edit_command") {
                        object commandValue;
                        string line = arguments != null && arguments.TryGetValue("command", out commandValue) ? commandValue as string : null;
                        if (string.IsNullOrWhiteSpace(line)) return Error(id, -32602, "missing command");
                        text = command == null ? "" : command(line);
                    } else return Error(id, -32601, "unknown tool: " + tool);
                    var result = new Dictionary<string, object> {
                        {"content", new object[] { new Dictionary<string, object> { {"type","text"}, {"text", text ?? ""} } }}
                    };
                    return Response(id, result);
                }
                return Error(id, -32601, "method not found");
            } catch (Exception ex) {
                return Error(id, -32603, ex.Message);
            }
        }
        static string Response(object id, object result) {
            return Project.Json().Serialize(new Dictionary<string, object> { {"jsonrpc","2.0"}, {"id",id}, {"result",result} });
        }
        static string Error(object id, int code, string message) {
            return Project.Json().Serialize(new Dictionary<string, object> {
                {"jsonrpc","2.0"}, {"id",id}, {"error",new Dictionary<string, object>{ {"code",code}, {"message",message} }}
            });
        }
    }

    partial class Studio {
        TcpListener mcpListener;
        Thread mcpThread;
        bool mcpRunning;
        public const int McpPort = 17890;
        void StartMcp() {
            if (mcpRunning) return;
            try {
                mcpListener = new TcpListener(IPAddress.Loopback, McpPort);
                mcpListener.Start();
                mcpRunning = true;
                mcpThread = new Thread(() => {
                    while (mcpRunning) {
                        try {
                            using (var client = mcpListener.AcceptTcpClient()) {
                                client.ReceiveTimeout = 5000; client.SendTimeout = 5000;
                                using (var stream = client.GetStream()) {
                                    var buffer = new byte[65536];
                                    var data = new MemoryStream();
                                    int headerEnd = -1, contentLength = 0;
                                    while (true) {
                                        int read = stream.Read(buffer, 0, buffer.Length);
                                        if (read <= 0) break;
                                        data.Write(buffer, 0, read);
                                        var bytes = data.ToArray();
                                        if (headerEnd < 0) {
                                            string head = Encoding.ASCII.GetString(bytes);
                                            int idx = head.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                                            if (idx >= 0) {
                                                headerEnd = idx + 4;
                                                foreach (string line in head.Substring(0, idx).Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries))
                                                    if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                                                        int.TryParse(line.Substring(15).Trim(), out contentLength);
                                            }
                                        }
                                        if (headerEnd >= 0 && bytes.Length >= headerEnd + contentLength) break;
                                    }
                                    string responseBody = "{\"error\":\"not found\"}";
                                    int status = 404;
                                    if (headerEnd >= 0) {
                                        string headers = Encoding.ASCII.GetString(data.ToArray(), 0, headerEnd);
                                        string first = headers.Split(new[] { "\r\n" }, StringSplitOptions.None)[0];
                                        if (first.StartsWith("POST /mcp", StringComparison.OrdinalIgnoreCase)) {
                                            string body = Encoding.UTF8.GetString(data.ToArray(), headerEnd, Math.Max(0, (int)data.Length - headerEnd));
                                            responseBody = McpTiny.Handle(body,
                                                () => (string)win.Dispatcher.Invoke(new Func<string>(BuildProjectSummary)),
                                                cmd => (string)win.Dispatcher.Invoke(new Func<string>(() => {
                                                    RunAssistantCommand(cmd);
                                                    return lastStatus;
                                                })));
                                            status = 200;
                                        } else if (first.StartsWith("GET /", StringComparison.OrdinalIgnoreCase)) {
                                            responseBody = "{\"name\":\"DogSC Windows MCP\",\"endpoint\":\"/mcp\",\"enabled\":true}";
                                            status = 200;
                                        }
                                    }
                                    byte[] bodyBytes = Encoding.UTF8.GetBytes(responseBody);
                                    byte[] headerBytes = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + (status == 200 ? " OK" : " Not Found") +
                                        "\r\nContent-Type: application/json; charset=utf-8\r\nContent-Length: " + bodyBytes.Length +
                                        "\r\nConnection: close\r\n\r\n");
                                    stream.Write(headerBytes, 0, headerBytes.Length);
                                    stream.Write(bodyBytes, 0, bodyBytes.Length);
                                }
                            }
                        } catch (Exception) {
                            if (!mcpRunning) break;
                        }
                    }
                }) { IsBackground = true };
                mcpThread.Start();
                Status("本机 MCP 接口已启动：http://127.0.0.1:" + McpPort + "/mcp");
            } catch (Exception ex) {
                mcpRunning = false;
                Status("无法启动本机 MCP 接口：" + ex.Message);
            }
        }
        void StopMcp() {
            mcpRunning = false;
            try { if (mcpListener != null) mcpListener.Stop(); } catch (Exception) { }
            mcpListener = null;
        }
        string BuildProjectSummary() {
            if (project == null) return "{\"open\":false}";
            return Project.Json().Serialize(new Dictionary<string, object> {
                {"open",true},{"duration",project.Duration},{"clips",project.Clips.Count},{"captions",project.Captions.Count},
                {"layers",project.Layers.Count},{"marks",project.Marks.Count},{"zoom",project.Zoom},{"follow",project.Follow},
                {"mute",project.Mute},{"crop",new Dictionary<string,object>{{"x",project.CropX},{"y",project.CropY},{"w",project.CropW},{"h",project.CropH}}}
            });
        }
    }
}
