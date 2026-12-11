using System;
using System.Collections.Generic;
using UnityEngine;

namespace HighwayHeat
{
    sealed class TrafficFleet
    {
        static readonly string[] Names = { "sedan", "suv", "sports_car", "taxi", "bus", "van", "box_truck", "minibus", "police_sedan", "street_tram" };
        static readonly Vector3[] Size = {
            new(1.88f, 1.45f, 4.76f), new(2.03f, 1.82f, 4.91f), new(2.0f, 1.2f, 4.66f),
            new(1.88f, 1.65f, 4.76f), new(2.8f, 3.1f, 11.16f), new(2.25f, 2.15f, 5.16f), new(2.7f, 3.35f, 7.56f),
            new(2.26f, 2.53f, 5.82f), new(1.95f, 1.75f, 4.75f), new(2.49f, 3.32f, 14.4f)
        };
        // Cartoon replacements from the CC0 Kenney Car Kit; null keeps the original model (bus, tram).
        static readonly string[] CartoonNames = { "sedan", "suv", "sedan-sports", "taxi", null, "van", "truck", "delivery", "police", null };
        readonly bool[] cartoon = new bool[Names.Length];
        Texture2D cartoonPalette;
        readonly Dictionary<Material, Material> surfaces = new();
        readonly GameObject[] prefabs = new GameObject[Names.Length];
        readonly Stack<Vehicle>[] idle = new Stack<Vehicle>[Names.Length];
        readonly Transform parent;
        readonly Shader shader;
        readonly AudioClip engineLoop, busEngine, tramRoll, tramBell, acceleration, brake;
        public const int RoadVehicleCount = 8;
        const int BusKind = 4;
        public const int PoliceKind = 8;
        public const int TramKind = 9;

        internal bool AudioReady => engineLoop != null && busEngine != null && tramRoll != null && tramBell != null
            && acceleration != null && brake != null;

        public TrafficFleet(Transform parent, Shader shader)
        {
            this.parent = parent;
            this.shader = shader;
            engineLoop = Resources.Load<AudioClip>("Audio/traffic-engine");
            busEngine = Resources.Load<AudioClip>("Audio/bus-engine");
            tramRoll = Resources.Load<AudioClip>("Audio/tram-roll");
            tramBell = Resources.Load<AudioClip>("Audio/tram-bell");
            acceleration = Resources.Load<AudioClip>("Audio/traffic-acceleration");
            brake = Resources.Load<AudioClip>("Audio/traffic-brake");
            for (int i = 0; i < Names.Length; i++)
            {
                prefabs[i] = Resources.Load<GameObject>("Vehicles/" + Names[i]);
                if (HighwayStyle.Ready && CartoonNames[i] != null)
                {
                    GameObject toy = Resources.Load<GameObject>("Vehicles/Kenney/" + CartoonNames[i]);
                    if (toy != null)
                    {
                        prefabs[i] = toy;
                        cartoon[i] = true;
                    }
                }
                idle[i] = new Stack<Vehicle>();
            }
        }

        public bool Ready => Array.TrueForAll(prefabs, prefab => prefab != null);

        public sealed class Vehicle
        {
            public Transform View;
            public Transform[] Wheels;
            public Vector3 Size;
            public int Kind;
            public AudioSource Engine, Maneuver;
            public AudioClip Acceleration, Brake;
            float previousSpeed;
            bool braking;

            public void ResetAudio()
            {
                if (Engine != null) Engine.Stop();
                if (Maneuver != null) Maneuver.Stop();
                previousSpeed = 0f;
                braking = false;
            }

            public bool UpdateTramRoll(float crossingProgress, float mix)
            {
                if (Engine == null || mix <= 0f)
                {
                    if (Engine != null && Engine.isPlaying) Engine.Stop();
                    return false;
                }
                Engine.volume = mix * 0.58f;
                if (!Engine.isPlaying)
                {
                    Engine.time = crossingProgress * Engine.clip.length;
                    Engine.Play();
                }
                return Engine.isPlaying && Engine.timeSamples > 0;
            }

            public bool RingBell(float mix)
            {
                if (Maneuver == null || Maneuver.clip == null || mix <= 0f) return false;
                Maneuver.volume = mix * 0.55f;
                Maneuver.Play();
                return Maneuver.isPlaying;
            }

            public void UpdateAudio(float offset, float speed, float mix, float dt = 0f)
            {
                if (Engine == null || Kind == TramKind || Kind == PoliceKind) return;
                if (mix <= 0f || offset < -11f || offset > 24f)
                {
                    if (Engine.isPlaying || (Maneuver != null && Maneuver.isPlaying)) ResetAudio();
                    return;
                }

                Engine.volume = mix * Mathf.Lerp(0.055f, 0.24f, Mathf.InverseLerp(0f, 8f, speed));
                Engine.pitch = Mathf.Lerp(0.76f, 1.31f, Mathf.InverseLerp(0f, 12f, speed));
                if (!Engine.isPlaying) Engine.Play();
                if (Maneuver == null || dt <= 0f) return;
                float rate = (speed - previousSpeed) / dt;
                if (previousSpeed < 0.65f && speed >= 0.65f && rate > 1.4f && Acceleration != null)
                {
                    Maneuver.Stop();
                    Maneuver.PlayOneShot(Acceleration, mix * 0.24f);
                }
                bool slowing = rate < -1.25f && previousSpeed > 1.2f;
                if (slowing && !braking && Brake != null)
                {
                    Maneuver.Stop();
                    Maneuver.PlayOneShot(Brake, mix * 0.36f);
                }
                braking = slowing;
                previousSpeed = speed;
            }

            public void Roll(float travelled)
            {
                if (travelled <= 0f) return;
                float angle = travelled / Mathf.Max(0.28f, Size.y * 0.17f) * Mathf.Rad2Deg;
                foreach (Transform wheel in Wheels) wheel.Rotate(Vector3.right, angle, Space.Self);
            }
        }

        public Vehicle Rent(int kind)
        {
            if (prefabs[kind] == null) return null;
            if (idle[kind].TryPop(out Vehicle cached))
            {
                cached.View.gameObject.SetActive(true);
                return cached;
            }

            Vector3 size = Size[kind];
            GameObject instance = cartoon[kind] ? FitCartoon(kind, out size) : UnityEngine.Object.Instantiate(prefabs[kind], parent);
            var wheels = new List<Transform>();
            foreach (Transform part in instance.GetComponentsInChildren<Transform>())
                if (part.name.StartsWith("Wheel_", StringComparison.Ordinal)
                    || (cartoon[kind] && part.name.StartsWith("wheel", StringComparison.OrdinalIgnoreCase))) wheels.Add(part);

            foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>())
            {
                Material[] materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                    if (materials[i] != null) materials[i] = cartoon[kind] ? CartoonSurface(materials[i]) : ConvertSurface(materials[i]);
                renderer.sharedMaterials = materials;
            }

            AudioSource engine = null;
            AudioClip clip = kind == TramKind ? tramRoll : kind == BusKind ? busEngine : engineLoop;
            if (clip != null && kind != PoliceKind)
            {
                engine = instance.AddComponent<AudioSource>();
                engine.clip = clip;
                engine.loop = kind != TramKind;
                engine.playOnAwake = false;
                engine.spatialBlend = 1f;
                engine.rolloffMode = AudioRolloffMode.Linear;
                engine.minDistance = kind == TramKind ? 14f : 3f;
                engine.maxDistance = kind == TramKind ? 88f : 28f;
                engine.dopplerLevel = 0.2f;
                engine.priority = 160;
            }

            AudioSource maneuver = null;
            if (kind < RoadVehicleCount || kind == TramKind)
            {
                maneuver = instance.AddComponent<AudioSource>();
                maneuver.playOnAwake = false;
                maneuver.spatialBlend = 1f;
                maneuver.rolloffMode = AudioRolloffMode.Linear;
                maneuver.clip = kind == TramKind ? tramBell : null;
                maneuver.minDistance = kind == TramKind ? 14f : 3f;
                maneuver.maxDistance = kind == TramKind ? 88f : 23f;
                maneuver.priority = 176;
            }

            return new Vehicle
            {
                View = instance.transform, Wheels = wheels.ToArray(), Size = size, Kind = kind,
                Engine = engine, Maneuver = maneuver, Acceleration = acceleration, Brake = brake
            };
        }

        public void Return(Vehicle vehicle)
        {
            vehicle.ResetAudio();
            vehicle.View.gameObject.SetActive(false);
            idle[vehicle.Kind].Push(vehicle);
        }

        // Wraps a Kenney toy car so it faces +Z, sits on the road and keeps the original lane width.
        public const int VanKind = 5;

        GameObject FitCartoon(int kind, out Vector3 size)
        {
            var wrapper = new GameObject(CartoonNames[kind] + " (cartoon)");
            wrapper.transform.SetParent(parent, false);
            GameObject model = UnityEngine.Object.Instantiate(prefabs[kind], wrapper.transform);
            Transform body = model.transform;
            body.localPosition = Vector3.zero;
            body.localRotation = Quaternion.identity;

            Bounds bounds = LocalBounds(wrapper.transform, model);
            Transform front = null;
            foreach (Transform part in model.GetComponentsInChildren<Transform>())
                if (part.name.StartsWith("wheel-front", StringComparison.OrdinalIgnoreCase)) { front = part; break; }
            if (front != null && wrapper.transform.InverseTransformPoint(front.position).z < bounds.center.z)
            {
                body.localRotation = Quaternion.Euler(0f, 180f, 0f);
                bounds = LocalBounds(wrapper.transform, model);
            }

            float scale = Size[kind].x / Mathf.Max(0.01f, bounds.size.x);
            body.localScale = Vector3.Scale(body.localScale, Vector3.one * scale);
            bounds = LocalBounds(wrapper.transform, model);
            body.localPosition = new Vector3(-bounds.center.x, -bounds.min.y, -bounds.center.z);
            size = new Vector3(bounds.size.x, bounds.size.y, bounds.size.z);
            return wrapper;
        }

        static Bounds LocalBounds(Transform frame, GameObject model)
        {
            bool any = false;
            var bounds = new Bounds();
            foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == null) continue;
                Matrix4x4 toFrame = frame.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                Bounds mesh = filter.sharedMesh.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 point = mesh.center + Vector3.Scale(mesh.extents,
                        new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1));
                    point = toFrame.MultiplyPoint3x4(point);
                    if (!any) { bounds = new Bounds(point, Vector3.zero); any = true; }
                    else bounds.Encapsulate(point);
                }
            }
            return bounds;
        }

        Material CartoonSurface(Material source)
        {
            if (surfaces.TryGetValue(source, out Material material)) return material;
            material = HighwayStyle.Cartoon(source, shader, saturation: 1.15f);
            if (material.GetTexture("_BaseMap") == null)
            {
                cartoonPalette ??= Resources.Load<Texture2D>("Vehicles/Kenney/colormap");
                if (cartoonPalette != null)
                {
                    material.SetTexture("_BaseMap", cartoonPalette);
                    material.SetColor("_BaseColor", Color.white);
                }
            }
            material.SetFloat("_Smoothness", 0.55f);
            surfaces.Add(source, material);
            return material;
        }

        Material ConvertSurface(Material source)
        {
            if (surfaces.TryGetValue(source, out Material material)) return material;
            Color color = source.HasProperty("_BaseColor") ? source.GetColor("_BaseColor")
                : source.HasProperty("_Color") ? source.GetColor("_Color") : Color.white;
            color.a = 1f;
            string name = source.name.ToLowerInvariant();
            bool glass = name.Contains("glass") || name.Contains("window");
            bool paint = name.Contains("paint") || name.Contains("body");
            float gloss = glass ? 0.88f : paint ? 0.72f : 0.36f;
            material = HighwayWorld.Paint(shader, HighwayStyle.Ready ? HighwayStyle.Saturate(color, 1.35f) : color, gloss: gloss);
            if (HighwayStyle.Ready && !glass) HighwayStyle.Outline(material, 0.3f);
            material.SetFloat("_Metallic", glass ? 0.25f : paint ? 0.19f : 0.04f);
            if (name.Contains("tram"))
            {
                Texture2D diffuse = Resources.Load<Texture2D>("Vehicles/tram-diffuse");
                if (diffuse != null)
                {
                    material.SetTexture("_BaseMap", diffuse);
                    material.SetColor("_BaseColor", Color.white);
                }
            }

            material.name = source.name + " (URP)";
            surfaces.Add(source, material);
            return material;
        }
    }
}
