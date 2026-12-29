using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DogSC {
    // Synthesizes short local click / zoom whoosh cues for export. No external assets needed.
    static class SoundFx {
        const int Rate = 48000;
        public static void WriteClick(string file, int style) {
            int styleIndex = Math.Max(1, Math.Min(3, style));
            double duration = styleIndex == 1 ? .07 : styleIndex == 2 ? .05 : .10;
            double freq = styleIndex == 1 ? 920 : styleIndex == 2 ? 1560 : 520;
            var samples = new List<double>((int)(duration * Rate));
            int count = (int)(duration * Rate);
            for (int i = 0; i < count; i++) {
                double t = i / (double)Rate;
                double env = Math.Exp(-t / (duration * (styleIndex == 2 ? .14 : .22)));
                double fade = Math.Min(1.0, (duration - t) / .008);
                double value = Math.Sin(2 * Math.PI * freq * t) * env;
                if (styleIndex == 2) value += Math.Sin(2 * Math.PI * freq * 2.35 * t) * Math.Exp(-t / .01) * .35;
                if (styleIndex == 3) value += Math.Sin(2 * Math.PI * freq * .5 * t) * env * .4;
                samples.Add(value * .55 * Math.Max(0, fade));
            }
            Write(file, samples);
        }
        public static void WriteZoom(string file, int style) {
            int styleIndex = Math.Max(1, Math.Min(2, style));
            double duration = styleIndex == 1 ? .32 : .48;
            double start = styleIndex == 1 ? 300 : 190, end = styleIndex == 1 ? 520 : 760;
            int count = (int)(duration * Rate);
            var samples = new List<double>(count);
            double phase = 0;
            var random = new Random(17);
            double noise = 0;
            for (int i = 0; i < count; i++) {
                double t = i / (double)Rate, u = t / duration;
                double freq = start + (end - start) * u;
                phase += 2 * Math.PI * freq / Rate;
                double env = Math.Pow(Math.Sin(Math.PI * u), 1.6);
                noise += ((random.NextDouble() * 2 - 1) - noise) * .08;
                double tone = Math.Sin(phase) * .55 + Math.Sin(phase * 2.01) * .12;
                samples.Add((tone * .45 + noise * .25) * env * (styleIndex == 1 ? .55 : .75));
            }
            Write(file, samples);
        }
        static void Write(string file, List<double> samples) {
            using (var stream = new FileStream(file, FileMode.Create, FileAccess.Write))
            using (var writer = new BinaryWriter(stream)) {
                int dataBytes = samples.Count * 4;
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(36 + dataBytes);
                writer.Write(Encoding.ASCII.GetBytes("WAVE"));
                writer.Write(Encoding.ASCII.GetBytes("fmt "));
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)2);
                writer.Write(Rate);
                writer.Write(Rate * 4);
                writer.Write((short)4);
                writer.Write((short)16);
                writer.Write(Encoding.ASCII.GetBytes("data"));
                writer.Write(dataBytes);
                foreach (double sample in samples) {
                    short value = (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, sample * 32767));
                    writer.Write(value); writer.Write(value);
                }
            }
        }
    }
}
