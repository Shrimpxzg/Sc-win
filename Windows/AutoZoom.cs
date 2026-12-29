using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;

namespace DogSC {
    // Port of the temporal and spatial grouping in RecorderCore/AutoZoomPlanner.swift.
    // Evaluate on the retained timeline for both WPF and FFmpeg.
    class AutoZoom {
        class Region {
            public double Start, End, Limit, X, Y;
            public bool First, Last;
        }
        readonly List<Region> regions = new List<Region>();
        readonly double scale;
        const double Transition = 0.7, Hold = 0.9, Gap = 1.4;
        public AutoZoom(Project p) {
            scale = p.Zoom;
            if (!p.Follow || scale <= 1) return;
            double offset = 0;
            foreach (var clip in p.Clips) {
                var clicks = p.Clicks.Where(c => c.time >= clip.Start && c.time < clip.End).OrderBy(c => c.time).ToArray();
                double shift = offset - clip.Start/clip.Speed, earliest = offset;
                offset += clip.Length;
                for (int i = 0; i < clicks.Length;) {
                    int end = i + 1;
                    while (end < clicks.Length && clicks[end].time - clicks[end - 1].time <= Gap) end++;
                    Region prev = null;
                    while (i < end) {
                        var first = clicks[i++];
                        double l = first.location.x, r = l, top = first.location.y, bottom = top;
                        while (i < end) {
                            var pt = clicks[i].location;
                            if (Math.Max(r,pt.x) - Math.Min(l,pt.x) > .5 / scale ||
                                Math.Max(bottom,pt.y) - Math.Min(top,pt.y) > .7 / scale) break;
                            l = Math.Min(l,pt.x); r = Math.Max(r,pt.x);
                            top = Math.Min(top,pt.y); bottom = Math.Max(bottom,pt.y);
                            i++;
                        }
                        var region = new Region {
                            X = Math.Min(.88, Math.Max(.12, (l+r)/2)),
                            Y = Math.Min(.88, Math.Max(.12, (top+bottom)/2)),
                            First = prev == null, Last = i == end, Limit = offset,
                            Start = prev == null ? Math.Max(earliest,first.time/clip.Speed+shift-Transition*.18)
                                : Math.Max(prev.Start+.16, first.time/clip.Speed+shift-Transition)
                        };
                        if (prev != null) prev.End = region.Start;
                        region.End = Math.Max(clicks[i-1].time/clip.Speed+shift+Hold, region.Start+Transition);
                        if (region.Start < offset) regions.Add(region);
                        prev = region;
                        earliest = region.End+Transition;
                    }
                }
            }
        }

        static double Ease(double u) {
            u = Math.Min(1,Math.Max(0,u));
            return u*u*(3-2*u);
        }
        public Rectangle Frame(double time, int width, int height) {
            int lo = 0, hi = regions.Count;
            while (lo < hi) {
                int mid = (lo + hi) / 2;
                if (regions[mid].Start <= time) lo = mid+1;
                else hi = mid;
            }
            var full = new Rectangle(0,0,width,height);
            if (lo == 0) return full;
            var region = regions[lo-1];
            if (time >= region.Limit || time >= region.End+Transition) return full;
            double u = Ease((time-region.Start)/Math.Min(Transition,region.End-region.Start));
            double amount = region.First ? u : 1;
            if (region.Last && time > region.End) amount = 1-Ease((time-region.End)/Transition);
            double x = region.X, y = region.Y;
            if (!region.First) {
                var from = regions[lo-2];
                x = from.X + u*(x-from.X); y = from.Y + u*(y-from.Y);
            }
            double zoom = 1+(scale-1)*amount;
            int w = 2*(int)Math.Round(width/zoom/2), h = 2*(int)Math.Round(height/zoom/2);
            // Ease the centre as well, so the viewport never jumps at the screen edges.
            double ratio = (1-1/zoom)/(1-1/scale);
            return new Rectangle(Origin(x,width,w,ratio), Origin(y,height,h,ratio), w,h);
        }
        int Origin(double focus, int size, int view, double ratio) {
            double target = Math.Min(1-1/scale, Math.Max(0,focus-.5/scale));
            return Math.Min(size-view,2*(int)Math.Round(target*size*ratio/2));
        }

        // Precompute only changed crop rectangles. The file avoids Windows command length limits.
        public bool WriteCommands(string file, Project p, int w, int h) {
            if (regions.Count == 0) return false;
            var previous = new Rectangle(0,0,w,h);
            bool changed = false;
            using (var output = new StreamWriter(file,false,new UTF8Encoding(false))) {
                for (int i = 0; i < p.Duration*p.Fps; i++) {
                    double t = (double)i/p.Fps;
                    var frame = Frame(t,w,h);
                    if (frame == previous) continue;
                    output.WriteLine("{0} crop w {1},crop h {2},crop x {3},crop y {4};",
                        Media.Num(Math.Max(0,t-.001)), frame.Width, frame.Height, frame.X, frame.Y);
                    previous = frame;
                    changed = true;
                }
            }
            return changed;
        }
    }
}
