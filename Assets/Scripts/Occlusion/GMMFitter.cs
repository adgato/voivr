
using UnityEngine;

namespace Occlusion
{
    public class GMMFitter
    {
        private readonly float lr;
        private int n;
        private float weight1;
        private Vector3
            mean,
            mean1, var1,
            mean2, var2;

        public GMMFitter(float lr = 0.01f)
        {
            this.lr = lr;
            weight1 = 0.5f;
            n = 0;

            const float kindaLarge = 99999;

            mean1 = new Vector3(kindaLarge, kindaLarge, kindaLarge);
            mean2 = new Vector3(-kindaLarge, -kindaLarge, -kindaLarge);
            mean = Vector3.zero;
            var1 = Vector3.zero;
            var2 = Vector3.zero;
        }

        private static float GaussianPDF(float diff, float var)
        {
            var = Mathf.Max(1E-6f, var);
            return 1f / Mathf.Sqrt(2 * Mathf.PI * var) * Mathf.Exp(-0.5f * (diff * diff) / var);
        }

        private static float Average(Vector3 colour) => (colour.x + colour.y + colour.z) * (1f / 3f);

        public void Update(Vector3 x)
        {
            float gamma1;
            float gamma2;

            float avgX = Average(x);
            float avgMean1 = Average(mean1);
            float avgMean2 = Average(mean2);

            if (avgX < avgMean1)
            {
                gamma1 = 1;
                gamma2 = 0;
            }
            else if (avgX > avgMean2)
            {
                gamma1 = 0;
                gamma2 = 1;
            }
            else
            {
                float avgVar1 = Average(var1);
                float avgVar2 = Average(var2);
                float p1 = weight1 * GaussianPDF(avgX - avgMean1, avgVar1);
                float p2 = (1 - weight1) * GaussianPDF(avgX - avgMean2, avgVar2);
                float total = p1 + p2 + 1E-8f;
                gamma1 = p1 / total;
                gamma2 = p2 / total;
            }

            Vector3 diff1 = x - mean1;
            Vector3 diff2 = x - mean2;

            mean += (x - mean) / ++n;

            mean1 += lr * gamma1 * diff1;
            mean2 += lr * gamma2 * diff2;
            mean1 = Vector3.Min(mean1, mean);
            mean2 = Vector3.Max(mean2, mean);

            var1 += lr * gamma1 * (Vector3.Scale(diff1, diff1) - var1);
            var2 += lr * gamma2 * (Vector3.Scale(diff2, diff2) - var2);
            var1 = Vector3.Max(var1, new Vector3(1E-6f, 1E-6f, 1E-6f));
            var2 = Vector3.Max(var2, new Vector3(1E-6f, 1E-6f, 1E-6f));

            weight1 += lr * (gamma1 - weight1);
            weight1 = Mathf.Clamp(weight1, 0.01f, 0.99f);
        }

        public Vector3 Mean() => mean;
        public Vector3 LowMean() => mean1;
        public Vector3 HighMean() => mean2;
    }
}