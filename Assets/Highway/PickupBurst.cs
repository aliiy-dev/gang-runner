using UnityEngine;

namespace HighwayHeat
{
    sealed class PickupBurst
    {
        const int Count = 24;
        const float Lifetime = 0.38f;
        readonly Transform[] sparks = new Transform[Count];
        readonly Vector3[] velocity = new Vector3[Count];
        readonly float[] age = new float[Count];
        int cursor;

        public PickupBurst(Transform parent, Shader shader)
        {
            Material glow = HighwayWorld.Paint(shader, new Color32(255, 199, 82, 255), null, 0.5f, true);
            for (int i = 0; i < Count; i++)
            {
                sparks[i] = HighwayWorld.Shape(parent, PrimitiveType.Sphere, Vector3.zero, Vector3.one * 0.07f, glow);
                sparks[i].gameObject.SetActive(false);
            }
        }

        public void Emit(Vector3 point, int count, Vector3 forward)
        {
            for (int i = 0; i < count; i++)
            {
                int slot = cursor++ % Count;
                sparks[slot].position = point;
                sparks[slot].localScale = Vector3.one * 0.085f;
                velocity[slot] = forward * 3.2f + Random.insideUnitSphere * 3f + Vector3.up * 1.3f;
                age[slot] = 0f;
                sparks[slot].gameObject.SetActive(true);
            }
        }

        public void Tick(float dt)
        {
            for (int i = 0; i < Count; i++)
            {
                Transform spark = sparks[i];
                if (!spark.gameObject.activeSelf) continue;
                age[i] += dt;
                if (age[i] >= Lifetime)
                {
                    spark.gameObject.SetActive(false);
                    continue;
                }
                velocity[i] += Vector3.down * (7.5f * dt);
                spark.position += velocity[i] * dt;
                spark.localScale = Vector3.one * (0.085f * (1f - age[i] / Lifetime));
            }
        }

        public void Reset()
        {
            foreach (Transform spark in sparks) spark.gameObject.SetActive(false);
            cursor = 0;
        }
    }
}
