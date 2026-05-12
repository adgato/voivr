using UnityEngine;
using System;

public class VisualiseAlbedoLightMapWeighting : MonoBehaviour
{
    [SerializeField] private Material previewMat;
    [SerializeField] private int size = 256;
    [SerializeField] private int numLayers = 4;
    [SerializeField] private Vector2Int target = new Vector2Int(128, 128);

    public void Visualise()
    {
        // Contribution counts for base layer pixels
        int[][] counts = new int[size][];
        for (int i = 0; i < size; i++)
        {
            counts[i] = new int[size];
        }

        // DOWN PASS: Trace contributions from coarsest to finest
        for (int layer = numLayers - 1; layer >= 0; layer--)
        {
            // Find which coarse pixel contains the target at this layer
            Vector2Int coarsePos = new Vector2Int(
                target.x >> layer,
                target.y >> layer
            );

            // Increment count for the pixel itself and its 8 neighbors (including diagonals)
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    IncrementCount(counts, coarsePos.x + dx, coarsePos.y + dy, layer);
                }
            }
        }

        // Create heat map texture
        Texture2D heatMap = CreateHeatMap(counts, size);
        
        // Apply to material
        if (previewMat != null)
        {
            previewMat.mainTexture = heatMap;
        }
    }

    private void IncrementCount(int[][] counts, int x, int y, int layer)
    {
        if (layer == 0)
        {
            counts[y][x] = 0;
        }
        else
        {
            int scale = 1 << layer; // 2^layer
            int baseX = x * scale;
            int baseY = y * scale;
            
            for (int dy = 0; dy < scale; dy++)
            {
                for (int dx = 0; dx < scale; dx++)
                {
                    int finalX = baseX + dx;
                    int finalY = baseY + dy;
                    if (finalX < size && finalY < size)
                    {
                        counts[finalY][finalX] += (1 << (4 * (numLayers - 1 - layer)));
                    }
                }
            }
        }
    }

    private Texture2D CreateHeatMap(int[][] counts, int size)
    {
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGB24, false)
        {
            filterMode = FilterMode.Point
        };

        // Find max count for normalization
        int maxCount = 0;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                maxCount = Mathf.Max(maxCount, counts[y][x]);
            }
        }

        // Collect count frequencies
        System.Collections.Generic.Dictionary<int, int> countFrequency = new System.Collections.Generic.Dictionary<int, int>();

        // Create heat map colors
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int count = counts[y][x];
                countFrequency.TryAdd(count, 0);
                countFrequency[count]++;

                float normalized = (float)count / maxCount;
                Color color = GetHeatMapColor(normalized);
                texture.SetPixel(x, y, color);
            }
        }

        // Calculate and log count * frequency (normalized)
        var sortedCounts = new System.Collections.Generic.List<int>(countFrequency.Keys);
        sortedCounts.Sort();

        int total = 0;
        foreach (int count in sortedCounts)
            total += count * countFrequency[count];

        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        foreach (int count in sortedCounts)
        {
            int frequency = countFrequency[count];
            float normalizedValue = (float)(count * frequency) / total;
            sb.Append($"{normalizedValue:F6}, ");
        }
        Debug.Log(sb.ToString());

        texture.Apply();
        return texture;
    }

    private Color GetHeatMapColor(float value)
    {
        // Heat map: black -> blue -> cyan -> green -> yellow -> red
        if (value < 0.2f)
        {
            return Color.Lerp(Color.black, Color.blue, value / 0.2f);
        }
        else if (value < 0.4f)
        {
            return Color.Lerp(Color.blue, Color.cyan, (value - 0.2f) / 0.2f);
        }
        else if (value < 0.6f)
        {
            return Color.Lerp(Color.cyan, Color.green, (value - 0.4f) / 0.2f);
        }
        else if (value < 0.8f)
        {
            return Color.Lerp(Color.green, Color.yellow, (value - 0.6f) / 0.2f);
        }
        else
        {
            return Color.Lerp(Color.yellow, Color.red, (value - 0.8f) / 0.2f);
        }
    }
}