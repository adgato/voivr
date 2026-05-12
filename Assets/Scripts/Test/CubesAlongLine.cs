using System.Collections.Generic;
using UnityEngine;

namespace Test
{
    public class CubesAlongLine3D : MonoBehaviour
    {
        public Transform startTransform;
        public Transform endTransform;

        public GameObject cubePrefab;
        public float cubeSize = 1f;

        private readonly List<GameObject> instantiatedCubes = new();

        private void Update()
        {
            if (startTransform.hasChanged || endTransform.hasChanged)
            {
                startTransform.hasChanged = false;
                endTransform.hasChanged = false;
                GenerateCubesAlongLine(startTransform, endTransform);
            }

            Debug.DrawLine(startTransform.position, endTransform.position, Color.magenta);
        }

        private void GenerateCubesAlongLine(Transform start, Transform end)
        {
            Vector3 startPos = start.position;
            Vector3 endPos = end.position;

            Vector3Int[] gridCubes = GetAllCubes(startPos, endPos);

            for (int i = 0; i < gridCubes.Length; i++)
            {
                Vector3Int gridPos = gridCubes[i];
                Vector3 worldPos = new Vector3(gridPos.x + 0.5f, gridPos.y + 0.5f, gridPos.z + 0.5f);

                if (i >= instantiatedCubes.Count)
                {
                    GameObject cube = Instantiate(cubePrefab, worldPos, Quaternion.identity, transform);
                    cube.SetActive(true);
                    cube.transform.localScale = Vector3.one * cubeSize;
                    cube.name = $"GridCube_{i}_({gridPos.x},{gridPos.y},{gridPos.z})";
                    instantiatedCubes.Add(cube);
                }
                else
                {
                    instantiatedCubes[i].gameObject.SetActive(true);
                    instantiatedCubes[i].transform.position = worldPos;
                }
            }

            for (int i = gridCubes.Length; i < instantiatedCubes.Count; i++)
                instantiatedCubes[i].gameObject.SetActive(false);

            Debug.Log($"Generated {gridCubes.Length} cubes along the line");
        }


        private static Vector3Int GetIthCube(Vector3 start, Vector3 end, int i)
        {
            Vector3 diff = end - start;

            Vector3Int n = Vector3Int.FloorToInt(end) - Vector3Int.FloorToInt(start);
            n = new Vector3Int(Mathf.Abs(n.x), Mathf.Abs(n.y), Mathf.Abs(n.z));

            int mode = i < n.x ? 0 : i < n.x + n.y ? 1 : 2;

            i -= mode switch
            {
                0 => 0,
                1 => n.x,
                _ => n.x + n.y
            };

            float o = mode switch
            {
                0 => start.x,
                1 => start.y,
                _ => start.z
            };

            float d = mode switch
            {
                0 => diff.x,
                1 => diff.y,
                _ => diff.z
            };

            int first = Mathf.FloorToInt(o) + (d >= 0 ? 1 : 0);

            int s = first + Sign(d) * i;

            float t = (s - o) / d;

            Vector3Int onLine = Vector3Int.FloorToInt(start + diff * t);
            int onLine_w = s - (d < 0 ? 1 : 0);

            Vector3Int offset = mode switch
            {
                0 => new Vector3Int(onLine_w, onLine.y, onLine.z),
                1 => new Vector3Int(onLine.x, onLine_w, onLine.z),
                _ => new Vector3Int(onLine.x, onLine.y, onLine_w)
            };

            return offset;
        }

        private static Vector3Int[] GetAllCubes(Vector3 start, Vector3 end)
        {
            int nX = Mathf.Abs(Mathf.FloorToInt(end.x) - Mathf.FloorToInt(start.x));
            int nY = Mathf.Abs(Mathf.FloorToInt(end.y) - Mathf.FloorToInt(start.y));
            int nZ = Mathf.Abs(Mathf.FloorToInt(end.z) - Mathf.FloorToInt(start.z));
            int total = nX + nY + nZ;

            Vector3Int[] cubes = new Vector3Int[total];
            for (int i = 0; i < total; i++)
                cubes[i] = GetIthCube(start, end, i);

            return cubes;
        }

        private static int Sign(float x) => x > 0 ? 1 : x < 0 ? -1 : 0;
    }
}