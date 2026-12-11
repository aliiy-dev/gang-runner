using UnityEngine;

namespace HighwayHeat
{
    public sealed class RunnerAvatar
    {
        readonly Transform[] thigh = new Transform[2], calf = new Transform[2], shoe = new Transform[2];
        readonly Transform[] arm = new Transform[2], forearm = new Transform[2];
        readonly Transform torso, head, pack;
        readonly Material jacket, skin, denim, shoes, bag;
        readonly Transform[] hairStyles = new Transform[3];
        readonly Color[] complexions = { new Color32(173, 108, 76, 255), new Color32(228, 175, 132, 255), new Color32(115, 70, 52, 255) };
        readonly Color[] trousers = { new Color32(34, 47, 73, 255), new Color32(40, 56, 61, 255), new Color32(53, 40, 70, 255) };
        readonly Color[] outfits = { new Color32(240, 133, 48, 255), new Color32(23, 184, 163, 255), new Color32(197, 73, 143, 255) };
        public readonly Transform Root;
        readonly RunnerRig rig;
        readonly Transform[] primitiveParts;
        public bool RigActive { get; private set; }
        float phase;

        public RunnerAvatar(Transform parent, Shader shader)
        {
            Root = new GameObject("Runner avatar").transform;
            Root.SetParent(parent, false);
            jacket = HighwayWorld.Paint(shader, outfits[0]);
            denim = HighwayWorld.Paint(shader, new Color32(34, 47, 73, 255));
            skin = HighwayWorld.Paint(shader, new Color32(162, 101, 71, 255));
            Material dark = HighwayWorld.Paint(shader, new Color32(37, 29, 28, 255));
            shoes = HighwayWorld.Paint(shader, new Color32(243, 235, 220, 255));
            bag = HighwayWorld.Paint(shader, new Color32(48, 110, 75, 255));
            torso = Shape(PrimitiveType.Capsule, new Vector3(0.52f, 0.37f, 0.34f), jacket);
            head = Shape(PrimitiveType.Sphere, new Vector3(0.32f, 0.37f, 0.30f), skin);
            hairStyles[0] = HighwayWorld.Shape(head, PrimitiveType.Sphere, new Vector3(0, 0.30f, -0.09f),
                new Vector3(1.03f, 0.64f, 1.01f), dark);
            hairStyles[1] = HighwayWorld.Shape(head, PrimitiveType.Sphere, new Vector3(0, 0.32f, -0.08f),
                new Vector3(1.04f, 0.54f, 1.04f), jacket);
            HighwayWorld.Shape(hairStyles[1], PrimitiveType.Sphere, new Vector3(0, -0.34f, 0.52f),
                new Vector3(0.87f, 0.20f, 0.84f), jacket);
            hairStyles[2] = HighwayWorld.Shape(head, PrimitiveType.Sphere, new Vector3(0, 0.33f, -0.14f),
                new Vector3(1.13f, 0.73f, 1.06f), dark);
            HighwayWorld.Shape(hairStyles[2], PrimitiveType.Sphere, new Vector3(0.18f, -0.19f, -0.55f),
                new Vector3(0.61f, 1.27f, 0.50f), dark);
            for (int side = -1; side <= 1; side += 2)
            {
                HighwayWorld.Shape(head, PrimitiveType.Sphere, new Vector3(side * 0.17f, 0.03f, 0.455f),
                    new Vector3(0.085f, 0.064f, 0.07f), dark);
                HighwayWorld.Shape(torso, PrimitiveType.Capsule, new Vector3(side * 0.25f, 0.12f, 0.40f),
                    new Vector3(0.092f, 0.41f, 0.11f), dark);
            }
            HighwayWorld.Shape(head, PrimitiveType.Sphere, new Vector3(0, -0.06f, 0.46f), new Vector3(0.14f, 0.11f, 0.19f), skin);
            HighwayWorld.Shape(torso, PrimitiveType.Capsule, new Vector3(0, 0.08f, 0.49f), new Vector3(0.047f, 0.38f, 0.055f), shoes);
            pack = Shape(PrimitiveType.Capsule, new Vector3(0.37f, 0.27f, 0.25f), bag);
            HighwayWorld.Shape(pack, PrimitiveType.Sphere, new Vector3(0, -0.28f, -0.41f),
                new Vector3(0.78f, 0.58f, 0.44f), dark);
            for (int i = 0; i < 2; i++)
            {
                thigh[i] = Shape(PrimitiveType.Capsule, Vector3.one, denim);
                calf[i] = Shape(PrimitiveType.Capsule, Vector3.one, denim);
                shoe[i] = Shape(PrimitiveType.Sphere, new Vector3(0.16f, 0.14f, 0.31f), shoes);
                arm[i] = Shape(PrimitiveType.Capsule, Vector3.one, jacket);
                forearm[i] = Shape(PrimitiveType.Capsule, Vector3.one, skin);
            }
            primitiveParts = new Transform[Root.childCount];
            for (int i = 0; i < primitiveParts.Length; i++) primitiveParts[i] = Root.GetChild(i);
            rig = new RunnerRig(Root, shader);
        }

        public void Dispose() => rig.Dispose();

        internal float PreviewSoleHeight() => RigActive ? rig.PreviewSoleHeight() : Root.position.y;

        internal bool VerifyFootPlant()
        {
            int samples = rig.ContactSamples;
            float before = 100f * rig.UncorrectedSlip / Mathf.Max(1, samples);
            float after = 100f * rig.CorrectedSlip / Mathf.Max(1, samples);
            Debug.Log($"[Highway foot plant] samples={samples} meanUncorrectedCm={before:F2} meanCorrectedCm={after:F2}");
            return samples >= 20 && after < before * 0.85f;
        }

        Transform Shape(PrimitiveType type, Vector3 size, Material material)
            => HighwayWorld.Shape(Root, type, Vector3.zero, size, material);

        public void Outfit(int outfit)
        {
            outfit = Mathf.Clamp(outfit, 0, RunnerRig.Count - 1);
            RigActive = rig.Load(outfit);
            foreach (Transform part in primitiveParts) part.gameObject.SetActive(!RigActive);
            jacket.SetColor("_BaseColor", outfits[outfit]);
            skin.SetColor("_BaseColor", complexions[outfit]);
            denim.SetColor("_BaseColor", trousers[outfit]);
            shoes.SetColor("_BaseColor", Color.Lerp(Color.white, outfits[outfit], 0.18f));
            bag.SetColor("_BaseColor", Color.Lerp(trousers[outfit], outfits[outfit], 0.38f));
            for (int i = 0; i < hairStyles.Length; i++) hairStyles[i].gameObject.SetActive(i == outfit);
        }

        public void Gear(bool magnet, bool jetpack, bool sneakers)
        {
            if (RigActive) rig.SetGear(magnet, jetpack, sneakers);
        }

        public void Holding(bool hold) => rig.SetHolding(hold);

        public bool Pose(float speed, float dt, bool airborne, bool sliding, bool flying = false, bool falling = false, float lean = 0f,
            bool riding = false)
        {
            float cycle = Mathf.Lerp(0.52f, 0.37f, Mathf.InverseLerp(7f, 23f, speed));
            float oldPhase = phase;
            if (speed > 0.1f && !airborne && !sliding) phase = Mathf.Repeat(phase + dt / cycle, 1f);
            bool contact = oldPhase > phase || (oldPhase < 0.5f && phase >= 0.5f);
            if (RigActive)
            {
                return rig.Animate(speed, dt, airborne, sliding, flying, falling, lean, riding);
            }
            float bob = speed > 0.1f ? 0.025f * Mathf.Cos(4f * Mathf.PI * phase) : 0f;
            float hips = sliding ? 0.34f : 0.91f + bob;
            torso.localPosition = new Vector3(0, hips + (sliding ? 0.17f : 0.34f), sliding ? -0.08f : 0.04f);
            torso.localRotation = Quaternion.Euler(sliding ? -58f : 12f, 0, 0);
            head.localPosition = new Vector3(0, hips + (sliding ? 0.33f : 0.71f), sliding ? -0.19f : 0.11f);
            pack.localPosition = torso.localPosition + new Vector3(0f, 0.01f, -0.19f);
            pack.localRotation = torso.localRotation;

            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                float p = Mathf.Repeat(phase + i * 0.5f, 1f);
                float stance = Mathf.Clamp(0.80f / Mathf.Max(speed * cycle, 0.8f), 0.09f, 0.42f);
                float stride = speed * cycle * stance;
                float swing = Mathf.InverseLerp(stance, 1f, p);
                float z = p < stance ? stride * 0.5f - speed * cycle * p
                    : Mathf.Lerp(-stride * 0.5f, stride * 0.5f, Mathf.SmoothStep(0f, 1f, swing));
                float lift = p < stance ? 0f : Mathf.Sin(swing * Mathf.PI) * 0.30f;
                if (speed < 0.1f) z = lift = 0f;
                if (airborne) { z = i == 0 ? 0.25f : -0.22f; lift = i == 0 ? 0.36f : 0.24f; }
                if (sliding) { z = 0.64f - i * 0.10f; lift = 0f; }
                Vector3 hip = new(side * 0.13f, hips, 0);
                Vector3 foot = new(side * 0.13f, 0.085f + lift, z);
                Vector3 knee = Knee(hip, foot);
                Limb(thigh[i], hip, knee, 0.19f);
                Limb(calf[i], knee, foot, 0.145f);
                shoe[i].localPosition = foot + Vector3.forward * 0.065f;
                shoe[i].localRotation = Quaternion.Euler(lift * -55f, side * 5f, 0f);

                float drive = speed > 0.1f ? Mathf.Cos(p * Mathf.PI * 2f) : 0f;
                Vector3 shoulder = torso.localPosition + new Vector3(side * 0.245f, 0.16f, 0.018f);
                Vector3 elbow = shoulder + new Vector3(side * 0.045f, -0.26f, -drive * 0.24f);
                Vector3 hand = elbow + new Vector3(-side * 0.055f, 0.12f, 0.22f);
                Limb(arm[i], shoulder, elbow, 0.137f);
                Limb(forearm[i], elbow, hand, 0.104f);
            }
            return contact && !airborne && !sliding;
        }

        static Vector3 Knee(Vector3 hip, Vector3 foot)
        {
            Vector3 axis = foot - hip;
            float length = axis.magnitude;
            axis /= Mathf.Max(length, 0.001f);
            Vector3 forward = Vector3.ProjectOnPlane(Vector3.forward, axis).normalized;
            const float bone = 0.455f;
            float half = Mathf.Min(length * 0.5f, bone);
            return hip + axis * half + forward * Mathf.Sqrt(bone * bone - half * half);
        }

        static void Limb(Transform mesh, Vector3 start, Vector3 end, float width)
        {
            mesh.localPosition = (start + end) * 0.5f;
            mesh.localRotation = Quaternion.FromToRotation(Vector3.up, end - start);
            mesh.localScale = new Vector3(width, (Vector3.Distance(start, end) + width * 0.48f) * 0.5f, width);
        }
    }
}
