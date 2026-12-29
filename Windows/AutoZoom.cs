using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;

namespace DogSC {
    // Port of RecorderCore/AutoZoomPlanner.swift + ZoomAnimation easing.
    // Groups clicks into stable spatial regions, clamps each envelope to the retained clip,
    // keeps holds alive while the pointer is still active, and samples the same
    // eased viewport for preview, timeline and FFmpeg export.
    class AutoZoom {
        public class Span {
            public double Start, End, Exit, X, Y, Scale, Enter;
            public int Easing;
            public bool Manual;
            public double EffectEnd { get { return End + Exit; } }
        }
        List<Span> spans = new List<Span>();
        readonly double scale;
        const double TransitionDefault = 0.7, Hold = 0.9, Gap = 1.4, SafeInset = 0.12, Anticipation = 0.18;
        const double Adjacency = 1.0 / 120.0;
        double enterDuration = TransitionDefault, exitDuration = TransitionDefault;
        int easing = 4;

        public IList<Span> Spans { get { return spans; } }
        public double EnterDuration { get { return enterDuration; } }
        public double ExitDuration { get { return exitDuration; } }
        public int Easing { get { return easing; } }

        public AutoZoom(Project p, IEnumerable<double> pointerActivity = null) {
            scale = Math.Max(1, Math.Min(6, p.Zoom));
            enterDuration = p.ZoomEnter > .05 ? Math.Min(3, p.ZoomEnter) : TransitionDefault;
            exitDuration = p.ZoomExit > .05 ? Math.Min(3, p.ZoomExit) : TransitionDefault;
            easing = p.Easing < 0 || p.Easing > 4 ? 4 : p.Easing;
            if (!p.Follow || scale <= 1.0001) return;
            var activity = pointerActivity == null ? null : pointerActivity.Where(t => t >= 0 && !double.IsNaN(t)).OrderBy(t => t).ToArray();
            double offset = 0;
            foreach (var clip in p.Clips) {
                double clipStart = offset, clipEnd = offset + clip.Length;
                offset = clipEnd;
                var clicks = p.Clicks.Where(c => c.time >= clip.Start - .000001 && c.time < clip.End - .000001)
                    .Where(c => c.Valid()).Select(c => {
                        double localX=(c.location.x-p.CropX)/p.CropW, localY=(c.location.y-p.CropY)/p.CropH;
                        return new { Click = c, LocalX = Math.Min(1,Math.Max(0,localX)), LocalY = Math.Min(1,Math.Max(0,localY)),
                            Inside = localX >= -.001 && localX <= 1.001 && localY >= -.001 && localY <= 1.001 };
                    }).Where(x => x.Inside).OrderBy(x => x.Click.time).Select(x => new ZoomClick {
                        Time = clipStart + clip.At(x.Click.time), X = x.LocalX, Y = x.LocalY, SourceTime = x.Click.time
                    }).ToList();
                // The last click of a recording is normally the stop button. Remove it only when
                // it really sits at the tail of the retained clip, so imported click tracks keep
                // their real final interaction.
                if (clicks.Count > 0 && clicks[clicks.Count - 1].SourceTime >= clip.End - .65) clicks.RemoveAt(clicks.Count - 1);
                if (clicks.Count == 0) continue;
                var clipActivity = activity == null ? null : activity.Where(t => t >= clip.Start && t <= clip.End)
                    .Select(t => clipStart + clip.At(Math.Min(clip.End, Math.Max(clip.Start, t)))).ToArray();

                var temporal = new List<List<ZoomClick>>();
                foreach (var click in clicks) {
                    if (temporal.Count > 0 && click.Time - temporal[temporal.Count - 1].Last().Time <= Gap) temporal[temporal.Count - 1].Add(click);
                    else temporal.Add(new List<ZoomClick> { click });
                }
                var clipSpans = new List<Span>();
                double earliestNextStart = clipStart;
                foreach (var group in temporal) {
                    var focusGroups = SpatialGroups(group, 1.0 / scale * .50, 1.0 / scale * .70);
                    var starts = new List<double>();
                    starts.Add(Math.Max(group[0].Time - enterDuration * Anticipation, Math.Max(earliestNextStart, clipStart)));
                    for (int i = 1; i < focusGroups.Count; i++) {
                        double minimum = starts[i - 1] + .16;
                        starts.Add(Math.Max(focusGroups[i][0].Time - enterDuration, minimum));
                    }
                    for (int i = 0; i < focusGroups.Count; i++) {
                        var fg = focusGroups[i];
                        double start = starts[i];
                        bool last = i == focusGroups.Count - 1;
                        double end = last ? Math.Max(group[group.Count - 1].Time + Hold, start + enterDuration)
                                          : starts[i + 1];
                        if (!last && end <= start + .01) continue;
                        double minX = fg.Min(c => c.X), maxX = fg.Max(c => c.X);
                        double minY = fg.Min(c => c.Y), maxY = fg.Max(c => c.Y);
                        double focusX = Math.Min(1 - SafeInset, Math.Max(SafeInset, (minX + maxX) / 2));
                        double focusY = Math.Min(1 - SafeInset, Math.Max(SafeInset, (minY + maxY) / 2));
                        var span = new Span {
                            Start = Math.Max(clipStart, start), End = end, Exit = last ? exitDuration : 0, X = focusX, Y = focusY,
                            Scale = scale, Enter = enterDuration, Easing = easing
                        };
                        if (span.End > clipEnd) span.End = clipEnd;
                        if (span.End - span.Start <= .01) continue;
                        clipSpans.Add(span);
                    }
                    earliestNextStart = clipSpans.Count == 0 ? clipStart : clipSpans[clipSpans.Count - 1].EffectEnd;
                }
                // Keep the final automatic hold alive while the pointer is still busy, then
                // leave a short settle before the authored return transition.
                if (clipActivity != null && clipActivity.Length > 0) {
                    for (int i = 0; i < clipSpans.Count; i++) {
                        var span = clipSpans[i];
                        if (span.Exit <= .001) continue;
                        var lastClick = clicks.LastOrDefault(c => c.Time <= span.End + .0001);
                        if (lastClick == null || lastClick.Time < span.Start - .0001) continue;
                        double nextStart = i + 1 < clipSpans.Count ? clipSpans[i + 1].Start : clipEnd;
                        double previous = lastClick.Time, activityEnd = lastClick.Time;
                        foreach (double t in clipActivity) {
                            if (t <= lastClick.Time) continue;
                            if (t >= nextStart - .0001) break;
                            if (t - previous > Gap) break;
                            previous = t; activityEnd = t;
                        }
                        if (activityEnd <= lastClick.Time + .0001) continue;
                        double extended = Math.Min(Math.Max(span.End, activityEnd + .55), nextStart);
                        if (extended <= span.End + .0001) continue;
                        span.End = extended;
                        span.Exit = Math.Min(span.Exit, Math.Max(0, clipEnd - extended));
                    }
                }
                // Clamp the return transition to the retained clip and drop anything outside it.
                foreach (var span in clipSpans) {
                    span.Start = Math.Max(clipStart, Math.Min(clipEnd, span.Start));
                    span.End = Math.Max(span.Start, Math.Min(clipEnd, span.End));
                    span.Exit = Math.Max(0, Math.Min(span.Exit, Math.Max(0, clipEnd - span.End)));
                    if (span.End - span.Start > .01) spans.Add(span);
                }
            }
            spans = MergeConnected(spans);
            if (p.Shots != null && p.Shots.Count > 0) {
                var manual = new List<Span>();
                double duration = p.Duration;
                foreach (var shot in p.Shots) {
                    if (shot == null || !shot.Valid()) continue;
                    double start = Math.Max(0, Math.Min(duration, shot.Start));
                    double end = Math.Max(start, Math.Min(duration, shot.End));
                    if (end - start <= .01) continue;
                    manual.Add(new Span {
                        Start = start, End = end, Exit = Math.Max(0, Math.Min(shot.Exit, Math.Max(0, duration - end))),
                        X = Math.Min(1, Math.Max(0, shot.X)), Y = Math.Min(1, Math.Max(0, shot.Y)),
                        Scale = Math.Max(1, Math.Min(3, shot.Scale)), Enter = Math.Max(.05, Math.Min(2, shot.Enter)),
                        Easing = shot.Easing < 0 || shot.Easing > 4 ? 4 : shot.Easing, Manual = true
                    });
                }
                if (manual.Count > 0) {
                    spans.RemoveAll(s => manual.Any(m => s.Start < m.EffectEnd - .001 && s.EffectEnd > m.Start + .001));
                    spans.AddRange(manual);
                    spans = spans.OrderBy(s => s.Start).ToList();
                }
            }
        }

        class ZoomClick { public double Time, X, Y, SourceTime; }

        static List<List<ZoomClick>> SpatialGroups(List<ZoomClick> clicks, double maxSpanX, double maxSpanY) {
            var groups = new List<List<ZoomClick>>();
            foreach (var click in clicks) {
                if (groups.Count > 0) {
                    var last = groups[groups.Count - 1];
                    double minX = last.Min(c => c.X), maxX = last.Max(c => c.X);
                    double minY = last.Min(c => c.Y), maxY = last.Max(c => c.Y);
                    if (Math.Max(maxX, click.X) - Math.Min(minX, click.X) <= maxSpanX &&
                        Math.Max(maxY, click.Y) - Math.Min(minY, click.Y) <= maxSpanY) {
                        last.Add(click);
                        continue;
                    }
                }
                groups.Add(new List<ZoomClick> { click });
            }
            return groups;
        }

        static List<Span> MergeConnected(List<Span> input) {
            var result = new List<Span>();
            foreach (var span in input.OrderBy(s => s.Start)) {
                if (result.Count > 0) {
                    var prev = result[result.Count - 1];
                    if (!prev.Manual && !span.Manual && prev.Exit <= Adjacency && Math.Abs(prev.End - span.Start) <= Adjacency &&
                        Math.Abs(prev.X - span.X) < .0005 && Math.Abs(prev.Y - span.Y) < .0005) {
                        prev.End = Math.Max(prev.End, span.End);
                        prev.Exit = span.Exit;
                        continue;
                    }
                }
                result.Add(span);
            }
            return result;
        }

        public static double CurveValue(double x1,double y1,double x2,double y2,double time) { return Bezier(x1,y1,x2,y2,time); }
        public static double EasingValue(int preset, double value) {
            double t = Math.Min(1, Math.Max(0, value));
            switch (preset) {
                case 0: return t;
                case 1: return Bezier(.45, 0, .55, 1, t);
                case 2: return Bezier(.65, 0, .35, 1, t);
                case 3: return Bezier(.82, 0, .18, 1, t);
                default: return Spring(t, 2.4, 210, 42);
            }
        }
        static double Bezier(double x1, double y1, double x2, double y2, double time) {
            double tx = Math.Min(1, Math.Max(0, time));
            if (tx <= 0 || tx >= 1) return tx;
            Func<double, double> px = p => { double q = 1 - p; return 3 * q * q * p * x1 + 3 * q * p * p * x2 + p * p * p; };
            Func<double, double> py = p => { double q = 1 - p; return 3 * q * q * p * y1 + 3 * q * p * p * y2 + p * p * p; };
            Func<double, double> dx = p => { double q = 1 - p; return 3 * q * q * x1 + 6 * q * p * (x2 - x1) + 3 * p * p * (1 - x2); };
            double param = tx;
            for (int i = 0; i < 7; i++) {
                double err = px(param) - tx;
                if (Math.Abs(err) < .00001) return py(param);
                double d = dx(param);
                if (Math.Abs(d) < .00001) break;
                double next = param - err / d;
                if (next < 0 || next > 1) break;
                param = next;
            }
            double lo = 0, hi = 1; param = tx;
            for (int i = 0; i < 18; i++) {
                double x = px(param);
                if (Math.Abs(x - tx) < .00001) return py(param);
                if (x < tx) lo = param; else hi = param;
                param = (lo + hi) / 2;
            }
            return py(param);
        }
        static double Spring(double value, double mass, double stiffness, double damping) {
            double t = Math.Min(1, Math.Max(0, value));
            if (t <= 0 || t >= 1) return t;
            double m = Math.Max(.01, mass), k = Math.Max(.01, stiffness), c = Math.Max(.01, damping);
            double omega0 = Math.Sqrt(k / m);
            double zeta = Math.Min(c / (2 * Math.Sqrt(k * m)), .9999);
            double omegaD = omega0 * Math.Sqrt(Math.Max(1 - zeta * zeta, double.Epsilon));
            const double duration = .72;
            Func<double, double> response = seconds => {
                double envelope = Math.Exp(-zeta * omega0 * seconds);
                double oscillation = Math.Cos(omegaD * seconds) + (zeta * omega0 / omegaD) * Math.Sin(omegaD * seconds);
                return 1 - envelope * oscillation;
            };
            return Math.Min(1, Math.Max(0, response(t * duration) / response(duration)));
        }

        double Sample(double time, out double focusX, out double focusY) {
            focusX = .5; focusY = .5;
            Span active = null;
            int activeIndex = -1;
            for (int i = 0; i < spans.Count; i++) {
                var span = spans[i];
                if (span.Start > time + .000001) break;
                if (time <= span.EffectEnd + .000001) { active = span; activeIndex = i; }
            }
            if (active == null) return 1;
            double fromScale = 1, fromX = .5, fromY = .5;
            double targetScale=active.Scale, enter=Math.Max(.0001,active.Enter);
            int ease=active.Easing;
            if (activeIndex > 0) {
                var prev = spans[activeIndex - 1];
                if (prev.Exit <= Adjacency && Math.Abs(prev.EffectEnd - active.Start) <= Adjacency) {
                    fromScale=prev.Scale; fromX = prev.X; fromY = prev.Y;
                }
            }
            if (time < active.Start + enter) {
                double p = EasingValue(ease, (time - active.Start) / enter);
                focusX = fromX + (active.X - fromX) * p;
                focusY = fromY + (active.Y - fromY) * p;
                return fromScale + (targetScale - fromScale) * p;
            }
            focusX = active.X; focusY = active.Y;
            if (time <= active.End + .00001) return targetScale;
            if (time < active.End + active.Exit) {
                double p = EasingValue(ease, (time - active.End) / Math.Max(.0001, active.Exit));
                focusX = active.X + (.5 - active.X) * p;
                focusY = active.Y + (.5 - active.Y) * p;
                return targetScale + (1 - targetScale) * p;
            }
            focusX = .5; focusY = .5;
            return 1;
        }

        public Rectangle Frame(double time, int width, int height) {
            var full = new Rectangle(0, 0, width, height);
            if (spans.Count == 0) return full;
            double fx, fy;
            double zoom = Sample(time, out fx, out fy);
            if (zoom <= 1.0001) return full;
            zoom = Math.Min(6, zoom);
            int w = Math.Max(2, Math.Min(width, 2 * (int)Math.Round(width / zoom / 2)));
            int h = Math.Max(2, Math.Min(height, 2 * (int)Math.Round(height / zoom / 2)));
            double left = fx * width - w / 2.0, top = fy * height - h / 2.0;
            left = Math.Min(width - w, Math.Max(0, left));
            top = Math.Min(height - h, Math.Max(0, top));
            int x = 2 * (int)Math.Round(left / 2), y = 2 * (int)Math.Round(top / 2);
            x = Math.Max(0, Math.Min(width - w, x)); y = Math.Max(0, Math.Min(height - h, y));
            return new Rectangle(x, y, w, h);
        }

        // Precompute only changed crop rectangles. The file avoids Windows command length limits.
        public bool WriteCommands(string file, Project p, int width, int height) {
            if (spans.Count == 0) return false;
            var previous = new Rectangle(0, 0, 0, 0);
            bool changed = false;
            int count = (int)Math.Ceiling(p.Duration * p.Fps);
            using (var output = new StreamWriter(file, false, new UTF8Encoding(false))) {
                for (int i = 0; i < count; i++) {
                    double t = (double)i / p.Fps;
                    var frame = Frame(t, width, height);
                    if (frame == previous) continue;
                    output.WriteLine("{0} crop w {1},crop h {2},crop x {3},crop y {4};",
                        Media.Num(Math.Max(0, t - .001)), frame.Width, frame.Height, frame.X, frame.Y);
                    previous = frame;
                    changed = true;
                }
            }
            return changed;
        }
    }
}
