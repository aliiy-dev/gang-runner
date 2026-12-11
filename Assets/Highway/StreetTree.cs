using System.Collections.Generic;
using UnityEngine;

namespace HighwayHeat
{
    sealed class StreetTree
    {
        readonly Mesh trunk, canopy;
        readonly Material bark, foliage;

        public StreetTree(Shader shader)
        {
            bark = HighwayWorld.Paint(shader, new Color32(145, 132, 113, 255), "TreeBark", 0.23f);
            foliage = HighwayWorld.Paint(shader, new Color32(181, 206, 146, 255), "TreeLeaf", 0.25f);
            if (HighwayStyle.Ready)
            {
                // Cartoon trees: flat bark and a juicy green crown with an ink outline.
                bark = HighwayWorld.Paint(shader, new Color32(150, 98, 62, 255), null, 0.1f);
                foliage = HighwayStyle.Outline(HighwayWorld.Paint(shader, new Color32(92, 198, 74, 255), null, 0.2f), 0.3f);
            }
            foliage.SetFloat("_Cull", 0f);
            var branches = new TreeMesh();
            var leaves = new TreeMesh();
            var random = new System.Random(2811);
            float Range(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());
            Vector3 Base(float y) => new(0.10f * Mathf.Sin(y * 0.83f), y, 0.078f * Mathf.Sin(y));
            for (int section = 0; section < 5; section++)
            {
                float start = section * 0.7f;
                branches.Branch(Base(start), Base(start + 0.7f), 0.135f - section * 0.020f, 0.114f - section * 0.020f, 8);
            }

            for (int arm = 0; arm < 10; arm++)
            {
                float angle = arm * 2.399963f;
                Vector3 outward = new(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 lateral = Vector3.Cross(Vector3.up, outward);
                Vector3 start = Base(1.40f + 0.193f * arm);
                Vector3 fork = start + outward * Range(0.49f, 0.79f) + Vector3.up * Range(0.48f, 0.71f);
                Vector3 tip = start + outward * Mathf.Lerp(1.56f, 0.69f, arm / 10f) + Vector3.up * Range(1.03f, 1.24f);
                branches.Branch(start, fork, 0.058f, 0.036f, 6);
                branches.Branch(fork, tip, 0.036f, 0.013f, 5);
                for (int twig = -1; twig <= 2; twig++)
                {
                    Vector3 twigStart = Vector3.Lerp(fork, tip, Range(0.04f, 0.69f));
                    Vector3 twigEnd = twigStart + outward * Range(0.37f, 0.61f)
                        + lateral * (twig - 0.5f) * Range(0.33f, 0.67f) + Vector3.up * Range(0.15f, 0.50f);
                    branches.Branch(twigStart, twigEnd, 0.019f, 0.006f, 4);
                    for (int leaf = 0; leaf < 11; leaf++)
                    {
                        float along = 0.16f + leaf * 0.076f;
                        Vector3 node = Vector3.Lerp(twigStart, twigEnd, along)
                            + Vector3.up * Range(-0.14f, 0.12f);
                        float sign = leaf % 2 == 0 ? 1f : -1f;
                        Vector3 direction = (outward * Range(0.06f, 0.81f) + lateral * sign
                            + Vector3.up * Range(-0.49f, 0.40f)).normalized;
                        leaves.Leaf(node, direction, Range(0.27f, 0.48f), Range(0.115f, 0.23f));
                    }
                }
            }

            trunk = branches.Finish("Street tree branches");
            canopy = leaves.Finish("Street tree canopy");
        }

        public void Place(Transform parent, Vector3 position, Quaternion rotation, float size)
        {
            var tree = new GameObject("Broadleaf street tree");
            tree.transform.SetParent(parent, false);
            tree.transform.SetPositionAndRotation(position, rotation);
            tree.transform.localScale = Vector3.one * size;
            AddPart(tree.transform, trunk, bark);
            AddPart(tree.transform, canopy, foliage);
        }

        static void AddPart(Transform parent, Mesh mesh, Material material)
        {
            var part = new GameObject(mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
            part.transform.SetParent(parent, false);
            part.GetComponent<MeshFilter>().sharedMesh = mesh;
            part.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        sealed class TreeMesh
        {
            readonly List<Vector3> vertices = new();
            readonly List<Vector2> uv = new();
            readonly List<int> faces = new();

            public void Branch(Vector3 a, Vector3 b, float startWidth, float endWidth, int sides)
            {
                Vector3 forward = (b - a).normalized;
                Vector3 right = Vector3.Cross(forward, Vector3.forward).normalized;
                Vector3 up = Vector3.Cross(forward, right);
                int start = vertices.Count;
                for (int i = 0; i <= sides; i++)
                {
                    float phase = i / (float)sides;
                    float angle = phase * 2f * Mathf.PI;
                    Vector3 direction = right * Mathf.Cos(angle) + up * Mathf.Sin(angle);
                    vertices.Add(a + direction * startWidth);
                    vertices.Add(b + direction * endWidth);
                    uv.Add(new Vector2(phase, a.y * 0.54f));
                    uv.Add(new Vector2(phase, b.y * 0.54f));
                    if (i == sides) continue;
                    int v = start + 2 * i;
                    faces.Add(v); faces.Add(v + 2); faces.Add(v + 1);
                    faces.Add(v + 1); faces.Add(v + 2); faces.Add(v + 3);
                }
            }

            public void Leaf(Vector3 node, Vector3 direction, float length, float width)
            {
                Vector3 lateral = Vector3.Cross(direction, Vector3.up).normalized * width;
                Vector3 stem = direction * length;
                int v = vertices.Count;
                vertices.Add(node);
                vertices.Add(node + stem * 0.32f - lateral * 0.48f);
                vertices.Add(node + stem * 0.64f - lateral * 0.36f);
                vertices.Add(node + stem + Vector3.up * 0.016f);
                vertices.Add(node + stem * 0.65f + lateral * 0.37f);
                vertices.Add(node + stem * 0.32f + lateral * 0.49f);
                vertices.Add(node + stem * 0.46f + Vector3.up * 0.035f);
                uv.Add(new Vector2(0.02f, 0.5f));
                uv.Add(new Vector2(0.32f, 0.015f));
                uv.Add(new Vector2(0.64f, 0.14f));
                uv.Add(new Vector2(0.98f, 0.5f));
                uv.Add(new Vector2(0.65f, 0.86f));
                uv.Add(new Vector2(0.32f, 0.985f));
                uv.Add(new Vector2(0.46f, 0.5f));
                for (int edge = 0; edge < 6; edge++)
                {
                    faces.Add(v + 6); faces.Add(v + (edge + 1) % 6); faces.Add(v + edge);
                }
            }

            public Mesh Finish(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(vertices);
                mesh.SetUVs(0, uv);
                mesh.SetTriangles(faces, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateTangents();
                return mesh;
            }
        }
    }
}
