using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;

namespace DogSC {
    // Decode audio to a compact peak envelope for timeline drawing.
    // 60 peaks per second keeps a long recording tiny while looking like a real waveform.
    static class WaveformCache {
        public const int PeaksPerSecond = 60;
        const int SampleRate = 4800;
        const int SamplesPerPeak = SampleRate / PeaksPerSecond;
        static readonly object gate = new object();
        static readonly Dictionary<string, float[]> cache = new Dictionary<string, float[]>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> loading = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public static event Action Ready;

        public static float[] Peek(string file) {
            if (file == null) return null;
            lock (gate) {
                float[] data;
                return cache.TryGetValue(file, out data) ? data : null;
            }
        }
        public static void Ensure(string file) {
            if (string.IsNullOrEmpty(file) || !File.Exists(file)) return;
            lock (gate) {
                if (cache.ContainsKey(file) || loading.Contains(file)) return;
                loading.Add(file);
            }
            Task.Run(() => {
                float[] peaks;
                try { peaks = Extract(file); } catch (Exception) { peaks = new float[0]; }
                lock (gate) {
                    cache[file] = peaks;
                    loading.Remove(file);
                }
                var handler = Ready;
                if (handler != null) handler();
            });
        }
        public static float[] PeaksDirect(string file) { return Extract(file); }
        public static void Reset() {
            lock (gate) { cache.Clear(); loading.Clear(); }
        }
        static float[] Extract(string file) {
            string dir = Path.GetDirectoryName(file);
            var info = Media.Tool("ffmpeg", "-v error -nostdin -i " + Media.Q(file) + " -vn -ac 1 -ar " + SampleRate + " -f s16le pipe:1", dir);
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;
            var peaks = new List<float>();
            using (var process = Process.Start(info)) {
                var stream = process.StandardOutput.BaseStream;
                var errorTask = process.StandardError.ReadToEndAsync();
                var buffer = new byte[8192];
                int pending = -1, inPeak = 0, peak = 0;
                int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0) {
                    for (int i = 0; i < read; i++) {
                        if (pending < 0) { pending = buffer[i]; continue; }
                        int value = (short)(pending | (buffer[i] << 8));
                        pending = -1;
                        int amplitude = value < 0 ? -value : value;
                        if (amplitude > peak) peak = amplitude;
                        if (++inPeak >= SamplesPerPeak) {
                            float normalized = (float)Math.Min(1.0, Math.Sqrt(peak / 32768.0) * 1.05);
                            peaks.Add(normalized);
                            peak = 0; inPeak = 0;
                        }
                    }
                }
                if (inPeak > 0) peaks.Add((float)Math.Min(1.0, Math.Sqrt(peak / 32768.0) * 1.05));
                process.WaitForExit();
            }
            return peaks.ToArray();
        }
    }
}
