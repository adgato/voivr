using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace Test
{
    public class Timings
    {
        private readonly int iterations;
        private readonly List<(string name, long time)> legs = new();

        public Timings(int iterations)
        {
            this.iterations = iterations;
            Time(null, "baseline");
        }

        public void Time(Func<RenderTexture> action, string name)
        {
            RenderTexture backup = RenderTexture.GetTemporary(1, 1);
            Texture2D syncTex = new Texture2D(1, 1);
            Stopwatch sw = Stopwatch.StartNew();
            for (int i = 0; i < iterations; ++i)
            {
                RenderTexture output = action?.Invoke();
                RenderTexture.active = output ? output : backup;
                syncTex.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);
                RenderTexture.active = null;
            }

            sw.Stop();
            legs.Add((name, sw.ElapsedMilliseconds));
            RenderTexture.ReleaseTemporary(backup);
        }

        public string Results(string header)
        {
            long baseline = legs[0].time;
            long total = -baseline * (legs.Count - 1);
            for (int i = 1; i < legs.Count; ++i)
                total += legs[i].time;

            string result = $"{header}\n";
            for (int i = 1; i < legs.Count; ++i)
            {
                result += $"  {legs[i].name}\t {100 * (double)(legs[i].time - baseline) / total:F1} %\t ({legs[i].time}ms)\n";
            }

            return result;
        }
    }
}