using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using Object = UnityEngine.Object;

namespace HighwayHeat
{
    sealed class RunnerRig : IDisposable
    {
        static readonly string[] Models = { "rook", "jade" };
        internal static int Count => Models.Length;
        static readonly string[] States = { "idle", "run", "jump", "land", "slide", "fly", "fall" };
        readonly Dictionary<Material, Material> materials = new(), skinMaterials = new();
        readonly List<Material> outfitMaterials = new();
        readonly List<Mesh> outfitMeshes = new();
        Material thiefBlack, thiefCanvas, thiefGold, gearRed, gearChrome, gearFlame, gearShoe;
        Transform leftHand, rightHand, bagGear, magnetGear, jetpackGear, flames, cashGear;
        float holdWeight;
        bool holding;
        readonly Transform[] shoeGear = new Transform[2];
        float rideWeight;
        readonly Transform root;
        readonly Shader lit;
        PlayableGraph graph;
        AnimationMixerPlayable mixer;
        AnimationClipPlayable[] players;
        float[] weights;
        GameObject model;
        SkinnedMeshRenderer footwear;
        Transform leftArm, rightArm, leftElbow, rightElbow;
        Transform pelvis, spine, chest, neck;
        Transform leftHip, rightHip, leftKnee, rightKnee, leftFoot, rightFoot;
        Vector3 modelOffset, plantedPosition;
        // Cartoon run: swing of each limb around the clip's average pose, and the gain applied to it.
        Transform[] styleBones;
        Quaternion[] meanPose;
        static readonly float[] StyleGain = { 1.35f, 1.35f, 1.3f, 1.3f, 1.55f, 1.55f, 1.25f, 1.25f };
        int plantedStep = -1;
        internal int ContactSamples { get; private set; }
        internal float UncorrectedSlip { get; private set; }
        internal float CorrectedSlip { get; private set; }
        int outfit = -1;
        int state = -1;
        bool airborneBefore;
        float landing, bankLean;
        int lastContact;

        public RunnerRig(Transform root, Shader lit)
        {
            this.root = root;
            this.lit = lit;
        }

        public bool Load(int index)
        {
            if (outfit == index) return model != null;
            ReleaseModel();
            outfit = index;
            string path = "Characters/" + Models[index];
            GameObject prefab = Resources.Load<GameObject>(path);
            if (prefab == null) return false;
            AnimationClip[] clips = Resources.LoadAll<AnimationClip>(path);
            var selected = new AnimationClip[States.Length];
            for (int i = 0; i < States.Length; i++)
                selected[i] = Array.Find(clips, clip => string.Equals(clip.name, States[i], StringComparison.OrdinalIgnoreCase));
            if (Array.Exists(selected, clip => clip == null))
            {
                Debug.LogWarning($"Incomplete animation set for {path}");
                return false;
            }

            model = Object.Instantiate(prefab, root);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            SkinnedMeshRenderer[] meshes = model.GetComponentsInChildren<SkinnedMeshRenderer>();
            if (meshes.Length == 0)
            {
                ReleaseModel();
                return false;
            }

            footwear = Array.Find(meshes, mesh => mesh.name.IndexOf("shoe", StringComparison.OrdinalIgnoreCase) >= 0);
            Bounds bounds = meshes[0].bounds;
            foreach (SkinnedMeshRenderer renderer in meshes)
            {
                bounds.Encapsulate(renderer.bounds);
                Material[] sources = renderer.sharedMaterials;
                // The skin mesh is the plain "Human" renderer; clothes, hair, eyes and shoes are "Human.<part>".
                bool skin = renderer.name.IndexOf('.') < 0 || renderer.name.IndexOf("body", StringComparison.OrdinalIgnoreCase) >= 0;
                for (int i = 0; i < sources.Length; i++)
                    if (sources[i] != null) sources[i] = ConvertSurface(sources[i], skin);
                renderer.sharedMaterials = sources;
            }

            float scale = 1.78f / Mathf.Max(0.01f, bounds.size.y);
            model.transform.localScale *= scale;
            modelOffset = Vector3.up * ((root.position.y - bounds.min.y) * scale);
            model.transform.localPosition = modelOffset;
            Transform[] joints = model.GetComponentsInChildren<Transform>();
            leftArm = Array.Find(joints, joint => joint.name == "upperarm_l");
            rightArm = Array.Find(joints, joint => joint.name == "upperarm_r");
            leftElbow = Array.Find(joints, joint => joint.name == "lowerarm_l");
            rightElbow = Array.Find(joints, joint => joint.name == "lowerarm_r");
            Transform Joint(string name) => Array.Find(joints, joint => joint.name == name);
            pelvis = Joint("pelvis");
            spine = Joint("spine_01");
            chest = Joint("spine_03");
            neck = Joint("neck_01");
            leftHip = Joint("thigh_l");
            rightHip = Joint("thigh_r");
            leftKnee = Joint("calf_l");
            rightKnee = Joint("calf_r");
            leftFoot = Joint("foot_l");
            rightFoot = Joint("foot_r");
            leftHand = Joint("hand_l");
            rightHand = Joint("hand_r");
            DressConcept(index, meshes, Joint("head"));
            DressThief(index, Joint("head"), chest, meshes);
            BuildGear(chest);
            // TryGetComponent, not "??": in the Editor a missing component is a fake-null object that "??" doesn't catch.
            if (!model.TryGetComponent(out Animator animator)) animator = model.AddComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            graph = PlayableGraph.Create("Runner animation");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            mixer = AnimationMixerPlayable.Create(graph, selected.Length);
            players = new AnimationClipPlayable[selected.Length];
            weights = new float[selected.Length];
            for (int i = 0; i < selected.Length; i++)
            {
                players[i] = AnimationClipPlayable.Create(graph, selected[i]);
                graph.Connect(players[i], 0, mixer, i);
            }
            var output = AnimationPlayableOutput.Create(graph, "Runner", animator);
            output.SetSourcePlayable(mixer);
            MeasureRunPose();
            graph.Play();
            state = -1;
            airborneBefore = false;
            landing = bankLean = 0f;
            lastContact = plantedStep = -1;
            return true;
        }

        public bool Animate(float speed, float dt, bool airborne, bool sliding, bool flying, bool falling, float lean, bool riding = false)
        {
            // Sliding on the motorcycle is a duck over the tank, not the floor slide.
            bool onBike = riding && !flying && !falling;
            float travel = speed;
            if (onBike) speed = 0f;
            if (!graph.IsValid()) return false;
            if (airborneBefore && !airborne && speed > 0.1f) landing = 0.16f;
            airborneBefore = airborne;
            landing = Mathf.Max(0f, landing - dt);
            int target = falling ? 6 : flying ? 5 : sliding ? 4 : airborne ? 2 : landing > 0f ? 3 : speed > 0.1f ? 1 : 0;
            if (target != state)
            {
                players[target].SetTime(0d);
                lastContact = plantedStep = -1;
                state = target;
            }

            players[1].SetSpeed(Mathf.Lerp(1.19f, 1.63f, Mathf.InverseLerp(7f, 24f, speed)));
            float blend = dt <= 0f ? 1f : Mathf.Clamp01(dt / 0.12f);
            float total = 0f;
            for (int i = 0; i < weights.Length; i++)
            {
                weights[i] = Mathf.Lerp(weights[i], i == target ? 1f : 0f, blend);
                total += weights[i];
            }
            for (int i = 0; i < weights.Length; i++)
                mixer.SetInputWeight(i, weights[i] / Mathf.Max(total, 0.001f));

            model.transform.localPosition = modelOffset;
            graph.Evaluate(dt);
            float runWeight = weights[1] / Mathf.Max(total, 0.001f);
            if (runWeight > 0.01f) Stylize(runWeight);
            float idleWeight = weights[0] / Mathf.Max(total, 0.001f);
            if (idleWeight > 0.01f)
            {
                RelaxArm(leftArm, leftElbow, idleWeight);
                RelaxArm(rightArm, rightElbow, idleWeight);
            }
            holdWeight = Mathf.MoveTowards(holdWeight, holding ? idleWeight : 0f, dt <= 0f ? 1f : dt * 5f);
            if (holdWeight > 0.01f) HoldPose(holdWeight);

            float response = dt > 0f ? 1f - Mathf.Exp(-dt * 14f) : 1f;
            bankLean = Mathf.Lerp(bankLean, lean, response);
            model.transform.localRotation = Quaternion.Euler(0f, 0f, bankLean);
            float slideWeight = weights[4] / Mathf.Max(total, 0.001f);
            if (slideWeight > 0.005f && !onBike) LowerSlidePose(slideWeight);
            float flyWeight = weights[5] / Mathf.Max(total, 0.001f);
            if (flyWeight > 0.005f) FlightPose(flyWeight);
            rideWeight = Mathf.MoveTowards(rideWeight, onBike ? 1f : 0f, dt * 6f);
            if (onBike && sliding && spine != null) spine.rotation = Quaternion.AngleAxis(26f * slideWeight, root.right) * spine.rotation;
            if (rideWeight > 0.005f) BikePose(rideWeight);
            if (ponytail != null)
            {
                // The ponytail swings with the stride and streams back at speed.
                float swing = travel > 0.1f ? Mathf.Sin(Time.time * 9f) : 0f;
                ponytail.localRotation = ponytailRest * Quaternion.Euler(-Mathf.InverseLerp(0f, 20f, travel) * 25f, 0f, swing * 7f);
            }
            if (flames != null && flames.gameObject.activeInHierarchy)
                flames.localScale = new Vector3(1f, 0.85f + 0.3f * Mathf.Sin(Time.time * 41f), 1f);
            if (target != 1 || weights[1] < 0.48f) return false;

            // CMU 35-17 heel strikes occur at frames 36 and 81 in the 36–128 frame loop.
            double cycle = players[1].GetTime() / players[1].GetAnimationClip().length;
            // The visible sole settles one baked sample before each original strike marker.
            PlantFoot(cycle + 1d / 23d, Mathf.Clamp01((weights[1] - 0.48f) / 0.37f));
            int wholeCycles = (int)Math.Floor(cycle);
            int contact = wholeCycles * 2 + (cycle - wholeCycles >= 45d / 92d ? 1 : 0);
            bool newContact = contact != lastContact;
            lastContact = contact;
            return newContact;
        }

        // Jetpack flight, head first: the game tips the whole body forward, so here the body is kept straight
        // with the legs together behind and both arms reaching ahead like a superhero.
        void FlightPose(float weight)
        {
            Aim(leftHip, leftKnee, new Vector3(-0.06f, -1f, -0.06f), weight);
            Aim(rightHip, rightKnee, new Vector3(0.06f, -1f, -0.02f), weight);
            Aim(leftKnee, leftFoot, new Vector3(-0.04f, -1f, -0.16f), weight);
            Aim(rightKnee, rightFoot, new Vector3(0.04f, -1f, -0.1f), weight);
            Aim(leftArm, leftElbow, new Vector3(-0.22f, 0.95f, 0.18f), weight);
            Aim(rightArm, rightElbow, new Vector3(0.22f, 0.95f, 0.18f), weight);
            Aim(leftElbow, leftHand, new Vector3(-0.12f, 1f, 0.12f), weight);
            Aim(rightElbow, rightHand, new Vector3(0.12f, 1f, 0.12f), weight);
            if (neck != null) neck.rotation = Quaternion.AngleAxis(-35f * weight, root.right) * neck.rotation;
        }

        // Motorcycle: seated, leaning over the tank, knees gripping it, feet on the pegs and hands on the bars.
        void BikePose(float weight)
        {
            if (spine != null) spine.rotation = Quaternion.AngleAxis(24f * weight, root.right) * spine.rotation;
            if (neck != null) neck.rotation = Quaternion.AngleAxis(-16f * weight, root.right) * neck.rotation;
            Aim(leftHip, leftKnee, new Vector3(-0.2f, -0.28f, 0.94f), weight);
            Aim(rightHip, rightKnee, new Vector3(0.2f, -0.28f, 0.94f), weight);
            Aim(leftKnee, leftFoot, new Vector3(-0.03f, -0.9f, -0.44f), weight);
            Aim(rightKnee, rightFoot, new Vector3(0.03f, -0.9f, -0.44f), weight);
            Aim(leftArm, leftElbow, new Vector3(-0.32f, -0.42f, 0.85f), weight);
            Aim(rightArm, rightElbow, new Vector3(0.32f, -0.42f, 0.85f), weight);
            Aim(leftElbow, leftHand, new Vector3(-0.05f, -0.22f, 0.97f), weight);
            Aim(rightElbow, rightHand, new Vector3(0.05f, -0.22f, 0.97f), weight);
            if (pelvis == null) return;
            // Sit the hips on the saddle.
            Vector3 hips = root.InverseTransformPoint(pelvis.position);
            model.transform.localPosition += new Vector3(0f, BikeSeat + 0.1f - hips.y, BikeHips - hips.z) * weight;
        }

        // Saddle height above the road and the hips' place along the motorcycle.
        public const float BikeSeat = 0.82f, BikeHips = -0.16f;

        public void SetGear(bool magnet, bool jetpack, bool sneakers)
        {
            if (magnetGear != null) magnetGear.gameObject.SetActive(magnet);
            if (jetpackGear != null) jetpackGear.gameObject.SetActive(jetpack);
            if (bagGear != null) bagGear.gameObject.SetActive(!jetpack);
            foreach (Transform shoe in shoeGear)
                if (shoe != null) shoe.gameObject.SetActive(sneakers);
        }

        // Power-up gear worn on the rig so it follows the animation: a magnet in hand, a jetpack and glowing sneakers.
        void BuildGear(Transform back)
        {
            Transform frame = model.transform;
            gearRed ??= HighwayStyle.Outline(HighwayWorld.Paint(lit, new Color32(226, 38, 48, 255), gloss: 0.5f), 0.25f);
            gearChrome ??= HighwayStyle.Outline(HighwayWorld.Paint(lit, new Color32(215, 222, 235, 255), gloss: 0.8f), 0.25f);
            gearFlame ??= HighwayWorld.Paint(lit, new Color32(255, 150, 30, 255), null, 0.6f, true);
            gearShoe ??= HighwayStyle.Outline(HighwayWorld.Paint(lit, new Color32(255, 60, 90, 255), null, 0.6f, true), 0.25f);

            if (rightHand != null)
            {
                magnetGear = Group(rightHand, rightHand.position + frame.forward * 0.06f - frame.up * 0.06f);
                for (int joint = 0; joint <= 6; joint++)
                {
                    float angle = Mathf.Lerp(Mathf.PI, 2f * Mathf.PI, joint / 6f);
                    Part(magnetGear, PrimitiveType.Sphere, new Vector3(0.09f * Mathf.Cos(angle), 0.09f * Mathf.Sin(angle), 0.06f),
                        Vector3.one * 0.075f, gearRed);
                }
                for (int side = -1; side <= 1; side += 2)
                    Part(magnetGear, PrimitiveType.Cube, new Vector3(side * 0.09f, 0.045f, 0.06f), new Vector3(0.075f, 0.05f, 0.075f), gearChrome);
                magnetGear.gameObject.SetActive(false);

                cashGear = Group(rightHand, rightHand.position + frame.forward * 0.05f + frame.up * 0.02f);
                Part(cashGear, PrimitiveType.Cube, Vector3.zero, new Vector3(0.21f, 0.07f, 0.11f), CashPaper());
                Part(cashGear, PrimitiveType.Cube, Vector3.zero, new Vector3(0.05f, 0.075f, 0.115f), thiefGold);
                cashGear.gameObject.SetActive(holding);
            }

            if (back != null)
            {
                jetpackGear = Group(back, back.position - frame.forward * 0.12f - frame.up * 0.05f);
                for (int side = -1; side <= 1; side += 2)
                {
                    Part(jetpackGear, PrimitiveType.Capsule, new Vector3(side * 0.1f, 0f, 0f), new Vector3(0.15f, 0.22f, 0.15f), gearChrome);
                    Part(jetpackGear, PrimitiveType.Sphere, new Vector3(side * 0.1f, 0.21f, 0f), Vector3.one * 0.12f, gearRed);
                    Part(jetpackGear, PrimitiveType.Cylinder, new Vector3(side * 0.1f, -0.23f, 0f), new Vector3(0.1f, 0.04f, 0.1f), gearRed);
                }
                flames = new GameObject("Flames").transform;
                flames.SetParent(jetpackGear, false);
                flames.localPosition = new Vector3(0f, -0.27f, 0f);
                for (int side = -1; side <= 1; side += 2)
                    Part(flames, PrimitiveType.Sphere, new Vector3(side * 0.1f, -0.17f, 0f), new Vector3(0.09f, 0.36f, 0.09f), gearFlame);
                jetpackGear.gameObject.SetActive(false);
            }

            Transform[] feet = { leftFoot, rightFoot };
            for (int i = 0; i < 2; i++)
            {
                if (feet[i] == null) continue;
                shoeGear[i] = Group(feet[i], feet[i].position + frame.forward * 0.06f - frame.up * 0.045f);
                Part(shoeGear[i], PrimitiveType.Sphere, Vector3.zero, new Vector3(0.14f, 0.12f, 0.3f), gearShoe);
                Part(shoeGear[i], PrimitiveType.Cube, new Vector3(0f, -0.05f, 0f), new Vector3(0.13f, 0.035f, 0.29f), gearChrome);
                shoeGear[i].gameObject.SetActive(false);
            }
        }

        // An empty pivot on a bone, aligned with the model so parts can be laid out in body space.
        Transform Group(Transform bone, Vector3 position)
        {
            Transform group = new GameObject("Gear").transform;
            group.SetPositionAndRotation(position, model.transform.rotation);
            group.SetParent(bone, true);
            return group;
        }

        Transform Part(Transform group, PrimitiveType type, Vector3 local, Vector3 size, Material material)
        {
            Transform part = GameObject.CreatePrimitive(type).transform;
            Object.Destroy(part.GetComponent<Collider>());
            part.GetComponent<Renderer>().sharedMaterial = material;
            part.SetParent(group, false);
            part.localPosition = local;
            part.localRotation = Quaternion.identity;
            // Sizes are in metres regardless of the bone's scale.
            Vector3 lossy = group.lossyScale;
            part.localScale = new Vector3(size.x / lossy.x, size.y / lossy.y, size.z / lossy.z);
            return part;
        }

        // Outfit colours from the owner's concept sheets.
        // 0 boy: red jacket over a grey hoodie, black cargo pants, red sneakers, black beanie, fingerless gloves.
        // 1 girl: yellow/black jacket over a white crop top, black pants, yellow sneakers, backwards cap, headphones.
        enum Slot { Jacket, Inner, Pants, Shoe, Sole, Hat, Glove, Accent }
        static readonly Color32[][] Palette =
        {
            new Color32[] { new(184, 36, 46, 255), new(206, 200, 190, 255), new(46, 42, 54, 255), new(210, 42, 54, 255),
                new(244, 240, 232, 255), new(40, 38, 50, 255), new(36, 34, 44, 255), new(244, 240, 232, 255) },
            new Color32[] { new(250, 194, 30, 255), new(242, 238, 230, 255), new(42, 38, 50, 255), new(252, 202, 40, 255),
                new(246, 244, 238, 255), new(36, 34, 46, 255), new(36, 34, 44, 255), new(34, 32, 42, 255) }
        };
        readonly Material[][] palettes = new Material[2][];
        // Height of the waistband above the soles for the 1.78 m runners.
        const float Waist = 0.985f;

        Material Swatch(int index, Slot slot)
        {
            Material[] set = palettes[index] ??= new Material[Palette[index].Length];
            int i = (int)slot;
            if (set[i] != null) return set[i];
            set[i] = HighwayStyle.Outline(HighwayWorld.Paint(lit, Palette[index][i], gloss: slot == Slot.Sole ? 0.2f : 0.32f), 0.28f);
            outfitMaterials.Add(set[i]);
            return set[i];
        }

        int bakeScaled = -1;

        void DressConcept(int index, SkinnedMeshRenderer[] meshes, Transform head)
        {
            if (index > 1) return;
            bakeScaled = -1;
            // Clothing first: it decides the bake scale used for the shoes too.
            Array.Sort(meshes, (a, b) => (b.name.IndexOf("suit", StringComparison.OrdinalIgnoreCase) >= 0 ? 1 : 0)
                - (a.name.IndexOf("suit", StringComparison.OrdinalIgnoreCase) >= 0 ? 1 : 0));
            float shoulder = rightArm != null ? Mathf.Abs(root.InverseTransformPoint(rightArm.position).x) : 0.18f;
            foreach (SkinnedMeshRenderer renderer in meshes)
            {
                string name = renderer.name.ToLowerInvariant();
                if (name.Contains("suit"))
                {
                    // Split the clothing mesh by body region and paint each region flat, like the concept art.
                    Recolor(renderer, index, p =>
                    {
                        if (p.y < Waist) return Slot.Pants;
                        bool front = p.z > 0.02f && Mathf.Abs(p.x) < (index == 0 ? 0.072f : 0.085f);
                        if (front && p.y < 1.5f) return Slot.Inner;
                        if (index == 0 && p.y > 1.46f && Mathf.Abs(p.x) < 0.11f) return Slot.Inner;  // hood around the neck
                        // Contrast stripe along the top of each sleeve.
                        if (Mathf.Abs(p.x) > shoulder + 0.06f && p.y > ShoulderHeight() + 0.035f) return Slot.Accent;
                        return Slot.Jacket;
                    });
                }
                else if (name.Contains("shoe"))
                    Recolor(renderer, index, p => p.y < 0.032f ? Slot.Sole : Slot.Shoe);
            }

            Material hat = Swatch(index, Slot.Hat), glove = Swatch(index, Slot.Glove);
            Transform frame = model.transform;
            if (head != null)
            {
                Transform cap = Group(head, head.position);
                if (index == 0)
                {
                    // Knitted beanie with a folded cuff.
                    Part(cap, PrimitiveType.Sphere, new Vector3(0f, 0.138f, -0.014f), new Vector3(0.205f, 0.165f, 0.222f), hat);
                    Part(cap, PrimitiveType.Cylinder, new Vector3(0f, 0.098f, -0.014f), new Vector3(0.214f, 0.026f, 0.23f), hat);
                }
                else
                {
                    // Baseball cap worn backwards.
                    Part(cap, PrimitiveType.Sphere, new Vector3(0f, 0.15f, -0.008f), new Vector3(0.205f, 0.15f, 0.222f), hat);
                    Part(cap, PrimitiveType.Cube, new Vector3(0f, 0.112f, -0.15f), new Vector3(0.17f, 0.016f, 0.13f), hat)
                        .localRotation = Quaternion.Euler(-12f, 0f, 0f);
                    Part(cap, PrimitiveType.Cube, new Vector3(0f, 0.15f, -0.112f), new Vector3(0.05f, 0.03f, 0.012f), Swatch(index, Slot.Jacket));
                }
            }

            // Fingerless gloves.
            foreach ((Transform hand, Transform elbow) in new[] { (leftHand, leftElbow), (rightHand, rightElbow) })
            {
                if (hand == null || elbow == null) continue;
                Vector3 along = (hand.position - elbow.position).normalized;
                Transform mitt = Group(hand, hand.position + along * 0.035f);
                Part(mitt, PrimitiveType.Sphere, Vector3.zero, new Vector3(0.088f, 0.078f, 0.088f), glove);
                Sleeve(elbow, hand, 0.84f, 1.0f, 0.036f, glove);
            }

            if (index == 1)
            {
                // The girl's jacket sleeves: yellow upper arm, black forearm; headphones around the neck.
                Sleeve(leftArm, leftElbow, 0.25f, 1.02f, 0.05f, Swatch(1, Slot.Jacket));
                Sleeve(rightArm, rightElbow, 0.25f, 1.02f, 0.05f, Swatch(1, Slot.Jacket));
                Sleeve(leftElbow, leftHand, 0f, 0.82f, 0.043f, Swatch(1, Slot.Accent));
                Sleeve(rightElbow, rightHand, 0f, 0.82f, 0.043f, Swatch(1, Slot.Accent));
                if (neck != null)
                {
                    Transform phones = Group(neck, neck.position - frame.up * 0.03f);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Part(phones, PrimitiveType.Cylinder, new Vector3(side * 0.082f, 0f, 0.035f), new Vector3(0.085f, 0.022f, 0.085f), hat)
                            .localRotation = Quaternion.Euler(0f, 0f, 90f);
                        Part(phones, PrimitiveType.Cylinder, new Vector3(side * 0.097f, 0f, 0.035f), new Vector3(0.06f, 0.008f, 0.06f), Swatch(1, Slot.Jacket))
                            .localRotation = Quaternion.Euler(0f, 0f, 90f);
                    }
                    Part(phones, PrimitiveType.Cube, new Vector3(0f, -0.01f, -0.05f), new Vector3(0.16f, 0.02f, 0.025f), hat);
                }
            }
        }

        float ShoulderHeight() => rightArm != null ? root.InverseTransformPoint(rightArm.position).y : 1.42f;

        // Rest-pose vertex positions of a skinned mesh in the runner's root space (metres, soles at y = 0).
        Vector3[] BakeToRoot(SkinnedMeshRenderer renderer)
        {
            var baked = new Mesh();
            renderer.BakeMesh(baked);
            Vector3[] vertices = baked.vertices;
            Object.Destroy(baked);
            // Whether the bake carries the model's import scale depends on the FBX units, so pick the mapping that
            // gives a runner-sized result: the clothing must top out between 1 and 2 m above the soles.
            Transform frame = renderer.transform;
            if (bakeScaled < 0)
            {
                Matrix4x4 scaled = root.worldToLocalMatrix * frame.localToWorldMatrix;
                float top = float.NegativeInfinity;
                foreach (Vector3 v in vertices) top = Mathf.Max(top, scaled.MultiplyPoint3x4(v).y);
                bakeScaled = top > 1f && top < 2f ? 1 : 0;
            }
            Matrix4x4 toRoot = root.worldToLocalMatrix * (bakeScaled == 1 ? frame.localToWorldMatrix
                : Matrix4x4.TRS(frame.position, frame.rotation, Vector3.one));
            for (int i = 0; i < vertices.Length; i++) vertices[i] = toRoot.MultiplyPoint3x4(vertices[i]);
            return vertices;
        }

        // Rebuilds a clothing mesh with one sub-mesh per outfit slot, chosen per triangle from its rest-pose position.
        void Recolor(SkinnedMeshRenderer renderer, int index, Func<Vector3, Slot> region)
        {
            Mesh source = renderer.sharedMesh;
            if (source == null || !source.isReadable) return;
            Vector3[] vertices = BakeToRoot(renderer);

            var groups = new Dictionary<Slot, List<int>>();
            for (int sub = 0; sub < source.subMeshCount; sub++)
            {
                int[] triangles = source.GetTriangles(sub);
                for (int t = 0; t + 2 < triangles.Length; t += 3)
                {
                    Vector3 centre = (vertices[triangles[t]] + vertices[triangles[t + 1]] + vertices[triangles[t + 2]]) / 3f;
                    Slot slot = region(centre);
                    if (!groups.TryGetValue(slot, out List<int> list)) groups.Add(slot, list = new List<int>());
                    list.Add(triangles[t]);
                    list.Add(triangles[t + 1]);
                    list.Add(triangles[t + 2]);
                }
            }

            Mesh mesh = Object.Instantiate(source);
            mesh.name = source.name + " (outfit)";
            mesh.subMeshCount = groups.Count;
            var surfaces = new Material[groups.Count];
            int next = 0;
            foreach (KeyValuePair<Slot, List<int>> group in groups)
            {
                mesh.SetTriangles(group.Value, next, false);
                surfaces[next++] = Swatch(index, group.Key);
            }
            mesh.RecalculateBounds();
            outfitMeshes.Add(mesh);
            renderer.sharedMesh = mesh;
            renderer.sharedMaterials = surfaces;
        }

        // A capsule sleeve between two bones (fractions along the bone), parented so it follows the animation.
        void Sleeve(Transform from, Transform to, float start, float end, float radius, Material material)
        {
            if (from == null || to == null) return;
            Vector3 a = Vector3.Lerp(from.position, to.position, start), b = Vector3.Lerp(from.position, to.position, end);
            Transform part = GameObject.CreatePrimitive(PrimitiveType.Capsule).transform;
            Object.Destroy(part.GetComponent<Collider>());
            part.GetComponent<Renderer>().sharedMaterial = material;
            part.SetPositionAndRotation((a + b) * 0.5f, Quaternion.FromToRotation(Vector3.up, b - a));
            float length = Vector3.Distance(a, b);
            part.localScale = new Vector3(radius * 2f, length * 0.5f + radius, radius * 2f);
            part.SetParent(from, true);
        }

        // Every runner is one of the crew: black bandit mask and the loot bag (boy) or star backpack (girl).
        void DressThief(int index, Transform head, Transform back, SkinnedMeshRenderer[] meshes)
        {
            if (head == null || back == null) return;
            Transform frame = model.transform;
            Material black = thiefBlack ??= HighwayStyle.Outline(HighwayWorld.Paint(lit, new Color32(22, 22, 28, 255), gloss: 0.35f), 0.25f);
            Material canvas = thiefCanvas ??= HighwayStyle.Outline(HighwayWorld.Paint(lit, new Color32(52, 50, 62, 255), gloss: 0.2f), 0.3f);
            Material gold = thiefGold ??= HighwayWorld.Paint(lit, new Color32(255, 196, 40, 255), null, 0.6f, true);
            SkinnedMeshRenderer eyes = Array.Find(meshes, mesh => mesh.name.IndexOf("low-poly", StringComparison.OrdinalIgnoreCase) >= 0);
            if (eyes == null || !BanditMask(head, eyes))
            {
                Transform mask = Group(head, head.position + frame.up * MaskHeight + frame.forward * 0.03f);
                Part(mask, PrimitiveType.Sphere, Vector3.zero, new Vector3(0.158f, 0.072f, 0.196f), black);
            }
            if (index == 1) LongHair(head);
            bagGear = Group(back, back.position - frame.forward * 0.17f - frame.up * 0.06f);
            if (index == 1)
            {
                // Black backpack with yellow straps and a star badge.
                Part(bagGear, PrimitiveType.Cube, Vector3.zero, new Vector3(0.3f, 0.36f, 0.15f), canvas);
                Part(bagGear, PrimitiveType.Cube, new Vector3(0f, 0.12f, -0.02f), new Vector3(0.31f, 0.12f, 0.17f), canvas);
                for (int side = -1; side <= 1; side += 2)
                    Part(bagGear, PrimitiveType.Cube, new Vector3(side * 0.1f, 0f, -0.077f), new Vector3(0.03f, 0.34f, 0.01f), gold);
                var star = new GameObject("Backpack star", typeof(MeshFilter), typeof(MeshRenderer)).transform;
                star.GetComponent<MeshFilter>().sharedMesh = backpackStar ??= HighwayWorld.BuildStar();
                star.GetComponent<MeshRenderer>().sharedMaterial = gold;
                star.SetParent(bagGear, false);
                star.localPosition = new Vector3(0f, -0.04f, -0.085f);
                star.localRotation = Quaternion.Euler(0f, 180f, 0f);
                Vector3 lossy = bagGear.lossyScale;
                star.localScale = new Vector3(0.36f / lossy.x, 0.36f / lossy.y, 0.2f / lossy.z);
                return;
            }
            // Black duffel stuffed with cash stacks.
            Part(bagGear, PrimitiveType.Capsule, Vector3.zero, new Vector3(0.36f, 0.22f, 0.22f), canvas).localRotation = Quaternion.Euler(0f, 0f, 90f);
            for (int bill = -1; bill <= 1; bill++)
                Part(bagGear, PrimitiveType.Cube, new Vector3(bill * 0.09f, 0.11f + (bill == 0 ? 0.03f : 0f), 0f), new Vector3(0.08f, 0.1f, 0.13f), CashPaper())
                    .localRotation = Quaternion.Euler(0f, 0f, bill * 18f);
            Part(bagGear, PrimitiveType.Cube, new Vector3(0f, 0.115f, 0f), new Vector3(0.3f, 0.02f, 0.035f), gold);
        }

        Mesh backpackStar, maskMesh;
        Material maskMaterial, hairMaterial;
        Transform ponytail;
        Quaternion ponytailRest;

        // A domino bandit mask with eye holes, shaped around the eyes found in the rest-pose eye mesh.
        bool BanditMask(Transform head, SkinnedMeshRenderer eyes)
        {
            Vector3[] points = BakeToRoot(eyes);
            Vector3 left = Vector3.zero, right = Vector3.zero;
            int leftCount = 0, rightCount = 0;
            float front = float.NegativeInfinity;
            foreach (Vector3 p in points)
            {
                if (p.x < 0f) { left += p; leftCount++; } else { right += p; rightCount++; }
                front = Mathf.Max(front, p.z);
            }
            if (leftCount == 0 || rightCount == 0) return false;
            left /= leftCount;
            right /= rightCount;
            float half = (right.x - left.x) * 0.5f, centre = (right.x + left.x) * 0.5f, eyeLevel = (left.y + right.y) * 0.5f;
            Debug.Log($"[Highway mask] eyeHalf={half:F3} eyeLevel={eyeLevel:F3} front={front:F3}");
            if (half < 0.02f || half > 0.05f) return false;

            // Root-space point on the mask surface, which wraps back around the face from the nose bridge.
            Vector3 Surface(float x, float y)
            {
                float dx = x - centre;
                return new Vector3(x, y, front + 0.015f - 3.0f * dx * dx);
            }
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            const int steps = 28;
            for (int side = -1; side <= 1; side += 2)
            {
                float cx = centre + side * half;
                int start = vertices.Count;
                for (int i = 0; i < steps; i++)
                {
                    float a = Mathf.PI * 2f * i / steps;
                    float c = Mathf.Cos(a), sn = Mathf.Sin(a);
                    // Pointed wing tips towards the temples.
                    float wing = Mathf.Pow(Mathf.Max(0f, c * side), 3f);
                    vertices.Add(Surface(cx + c * (half * 1.18f + 0.022f * wing), eyeLevel + sn * 0.025f + 0.009f * wing));
                    vertices.Add(Surface(cx + c * half * 0.5f, eyeLevel + 0.001f + sn * 0.011f));
                }
                for (int i = 0; i < steps; i++)
                {
                    int o0 = start + i * 2, i0 = o0 + 1, o1 = start + (i + 1) % steps * 2, i1 = o1 + 1;
                    triangles.AddRange(new[] { o0, i0, o1, o1, i0, i1 });
                }
            }
            // Bridge over the nose.
            int b = vertices.Count;
            float bridge = half * 0.55f;
            vertices.Add(Surface(centre - bridge, eyeLevel - 0.008f));
            vertices.Add(Surface(centre - bridge, eyeLevel + 0.016f));
            vertices.Add(Surface(centre + bridge, eyeLevel - 0.008f));
            vertices.Add(Surface(centre + bridge, eyeLevel + 0.016f));
            triangles.AddRange(new[] { b, b + 1, b + 2, b + 2, b + 1, b + 3 });

            Transform mask = new GameObject("Bandit mask", typeof(MeshFilter), typeof(MeshRenderer)).transform;
            mask.SetParent(head, false);
            // Both faces, so the winding never hides it. The back copy has its own vertices so each side keeps
            // clean normals (shared vertices averaged opposite faces into streaky shading).
            int backStart = vertices.Count, count = triangles.Count;
            vertices.AddRange(vertices.ToArray());
            for (int t = 0; t < count; t += 3)
                triangles.AddRange(new[] { triangles[t] + backStart, triangles[t + 2] + backStart, triangles[t + 1] + backStart });
            var local = new Vector3[vertices.Count];
            for (int i = 0; i < local.Length; i++) local[i] = mask.InverseTransformPoint(root.TransformPoint(vertices[i]));
            if (maskMesh != null) Object.Destroy(maskMesh);
            maskMesh = new Mesh { name = "Bandit mask", vertices = local, triangles = triangles.ToArray() };
            maskMesh.RecalculateNormals();
            maskMesh.RecalculateBounds();
            mask.GetComponent<MeshFilter>().sharedMesh = maskMesh;
            maskMaterial ??= HighwayWorld.Paint(lit, new Color32(20, 20, 26, 255), gloss: 0.4f);
            if (maskMaterial.HasProperty("_Cull")) maskMaterial.SetFloat("_Cull", 0f);
            mask.GetComponent<MeshRenderer>().sharedMaterial = maskMaterial;
            return true;
        }

        // The girl's long brown hair: a high ponytail down to the shoulder blades and locks framing the face.
        void LongHair(Transform head)
        {
            hairMaterial ??= HighwayStyle.Outline(HighwayWorld.Paint(lit, new Color32(92, 54, 34, 255), gloss: 0.35f), 0.25f);
            Transform frame = model.transform;
            Vector3 At(float x, float y, float z) => head.position + frame.right * x + frame.up * y + frame.forward * z;
            Transform back = Group(head, At(0f, 0.03f, -0.075f));
            Part(back, PrimitiveType.Sphere, Vector3.zero, new Vector3(0.18f, 0.2f, 0.12f), hairMaterial);
            ponytail = Group(head, At(0f, 0.12f, -0.1f));
            ponytailRest = ponytail.localRotation;
            Vector3[] chain = { At(0f, 0.12f, -0.1f), At(0f, 0.02f, -0.165f), At(0f, -0.12f, -0.175f), At(0f, -0.26f, -0.155f), At(0f, -0.37f, -0.12f) };
            float[] radius = { 0.05f, 0.05f, 0.044f, 0.036f };
            for (int i = 0; i < radius.Length; i++) Strand(ponytail, chain[i], chain[i + 1], radius[i], hairMaterial);
            for (int side = -1; side <= 1; side += 2)
            {
                Strand(head, At(side * 0.078f, 0.075f, 0.015f), At(side * 0.088f, -0.06f, -0.005f), 0.026f, hairMaterial);
                Strand(head, At(side * 0.088f, -0.06f, -0.005f), At(side * 0.1f, -0.19f, -0.045f), 0.022f, hairMaterial);
            }
        }

        // A capsule between two world points, parented so it follows the bone.
        static void Strand(Transform parent, Vector3 a, Vector3 b, float radius, Material material)
        {
            Transform part = GameObject.CreatePrimitive(PrimitiveType.Capsule).transform;
            Object.Destroy(part.GetComponent<Collider>());
            part.GetComponent<Renderer>().sharedMaterial = material;
            part.SetPositionAndRotation((a + b) * 0.5f, Quaternion.FromToRotation(Vector3.up, b - a));
            part.localScale = new Vector3(radius * 2f, Vector3.Distance(a, b) * 0.5f + radius, radius * 2f);
            part.SetParent(parent, true);
        }
        Material cashPaper;
        Material CashPaper() => cashPaper ??= HighwayStyle.Outline(HighwayWorld.Paint(lit, new Color32(104, 186, 96, 255), gloss: 0.3f), 0.25f);

        // The stack of banknotes the runner shows off in the bank on the home screen.
        public void SetHolding(bool hold)
        {
            holding = hold;
            if (cashGear != null) cashGear.gameObject.SetActive(hold);
        }

        // Right hand raised in front of the chest with the cash stack, left hand relaxed.
        void HoldPose(float weight)
        {
            Aim(rightArm, rightElbow, new Vector3(0.22f, -0.9f, 0.3f), weight);
            Aim(rightElbow, rightHand, new Vector3(-0.35f, 0.5f, 0.8f), weight);
        }

        // Eye level above the head bone for the bandit mask.
        const float MaskHeight = 0.044f;

        // Samples the run clip once to find each limb's average pose for the cartoon exaggeration.
        void MeasureRunPose()
        {
            styleBones = new[] { leftHip, rightHip, leftKnee, rightKnee, leftArm, rightArm, leftElbow, rightElbow };
            meanPose = null;
            if (Array.Exists(styleBones, bone => bone == null)) return;
            for (int i = 0; i < players.Length; i++) mixer.SetInputWeight(i, i == 1 ? 1f : 0f);
            var sums = new Vector4[styleBones.Length];
            float length = players[1].GetAnimationClip().length;
            const int samples = 24;
            for (int s = 0; s < samples; s++)
            {
                players[1].SetTime(length * s / samples);
                graph.Evaluate(0f);
                for (int b = 0; b < styleBones.Length; b++)
                {
                    Quaternion q = styleBones[b].localRotation;
                    var v = new Vector4(q.x, q.y, q.z, q.w);
                    if (s > 0 && Vector4.Dot(v, sums[b]) < 0f) v = -v;
                    sums[b] += v;
                }
            }
            meanPose = new Quaternion[styleBones.Length];
            for (int b = 0; b < styleBones.Length; b++)
            {
                Vector4 v = sums[b].normalized;
                meanPose[b] = new Quaternion(v.x, v.y, v.z, v.w);
            }
            players[1].SetTime(0d);
            for (int i = 0; i < players.Length; i++) mixer.SetInputWeight(i, 0f);
        }

        // Bigger strides, higher knees, pumping arms and a forward lean read better at phone size.
        void Stylize(float weight)
        {
            if (meanPose == null) return;
            for (int b = 0; b < styleBones.Length; b++)
            {
                Quaternion delta = Quaternion.Inverse(meanPose[b]) * styleBones[b].localRotation;
                if (delta.w < 0f) delta = new Quaternion(-delta.x, -delta.y, -delta.z, -delta.w);
                float gain = Mathf.Lerp(1f, StyleGain[b], weight);
                styleBones[b].localRotation = meanPose[b] * Quaternion.SlerpUnclamped(Quaternion.identity, delta, gain);
            }
            if (spine != null) spine.rotation = Quaternion.AngleAxis(9f * weight, root.right) * spine.rotation;
            if (neck != null) neck.rotation = Quaternion.AngleAxis(-6f * weight, root.right) * neck.rotation;
        }

        void PlantFoot(double cycle, float blend)
        {
            const double rightStrike = 45d / 92d;
            const float contactWindow = 0.16f;
            int loop = (int)Math.Floor(cycle);
            double phase = cycle - loop;
            bool right = phase >= rightStrike;
            float stance = (float)(phase - (right ? rightStrike : 0d));
            if (stance >= contactWindow)
            {
                plantedStep = -1;
                return;
            }

            Transform hip = right ? rightHip : leftHip;
            Transform knee = right ? rightKnee : leftKnee;
            Transform foot = right ? rightFoot : leftFoot;
            if (hip == null || knee == null || foot == null) return;
            int step = loop * 2 + (right ? 1 : 0);
            if (step != plantedStep)
            {
                plantedPosition = foot.position;
                plantedStep = step;
            }

            Vector3 ankle = foot.position;
            Vector3 offset = plantedPosition - ankle;
            offset.y = 0f;
            // Release through toe-off and cap correction at arcade speeds where the full stride is unreachable.
            float release = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.065f, contactWindow, stance));
            Vector3 target = ankle + Vector3.ClampMagnitude(offset, 0.28f) * (release * blend);
            Vector3 thigh = knee.position - hip.position;
            Vector3 shin = ankle - knee.position;
            Vector3 axis = target - hip.position;
            float distance = axis.magnitude;
            if (distance < 0.001f || offset.sqrMagnitude < 0.000001f) return;

            float upper = thigh.magnitude;
            float lower = shin.magnitude;
            axis /= distance;
            distance = Mathf.Clamp(distance, Mathf.Abs(upper - lower) + 0.001f, upper + lower - 0.001f);
            float along = (upper * upper + distance * distance - lower * lower) / (2f * distance);
            Vector3 bend = Vector3.ProjectOnPlane(thigh, axis).normalized;
            if (bend.sqrMagnitude < 0.5f) return;
            Vector3 joint = axis * along + bend * Mathf.Sqrt(Mathf.Max(0f, upper * upper - along * along));
            Quaternion shoeRotation = foot.rotation;
            hip.rotation = Quaternion.FromToRotation(thigh, joint) * hip.rotation;
            Vector3 goal = hip.position + axis * distance;
            knee.rotation = Quaternion.FromToRotation(foot.position - knee.position, goal - knee.position) * knee.rotation;
            foot.rotation = shoeRotation;
            if (stance <= 0.065f && blend >= 0.95f)
            {
                Vector3 residual = plantedPosition - foot.position;
                residual.y = 0f;
                ContactSamples++;
                UncorrectedSlip += offset.magnitude;
                CorrectedSlip += residual.magnitude;
            }
        }

        void LowerSlidePose(float weight)
        {
            if (pelvis == null) return;
            Aim(spine, chest, new Vector3(0f, 0.42f, -1f), weight);
            Aim(chest, neck, new Vector3(0f, 0.72f, -0.68f), weight);
            Aim(leftHip, leftKnee, new Vector3(-0.13f, 0.03f, 1f), weight);
            Aim(rightHip, rightKnee, new Vector3(0.13f, 0.11f, 1f), weight);
            Aim(leftKnee, leftFoot, new Vector3(-0.08f, -0.66f, 0.81f), weight);
            Aim(rightKnee, rightFoot, new Vector3(0.08f, -0.72f, 0.65f), weight);
            Aim(leftArm, leftElbow, new Vector3(-0.44f, -0.29f, 0.70f), weight);
            Aim(rightArm, rightElbow, new Vector3(0.46f, -0.31f, 0.66f), weight);
            // Forearms reach forward along the legs; the trailing hand skims the asphalt.
            Aim(leftElbow, leftHand, new Vector3(-0.2f, -0.35f, 0.92f), weight);
            Aim(rightElbow, rightHand, new Vector3(0.35f, -0.9f, 0.2f), weight);
            float height = root.InverseTransformPoint(pelvis.position).y;
            model.transform.localPosition = modelOffset + Vector3.up * ((0.37f - height) * weight);
        }

        void Aim(Transform joint, Transform child, Vector3 direction, float weight)
        {
            if (joint == null || child == null) return;
            Quaternion current = joint.rotation;
            Quaternion change = Quaternion.FromToRotation(child.position - joint.position, root.TransformDirection(direction));
            joint.rotation = Quaternion.Slerp(current, change * current, weight);
        }

        void RelaxArm(Transform shoulder, Transform elbow, float idleWeight)
        {
            if (shoulder == null || elbow == null) return;
            float side = Mathf.Sign(root.InverseTransformPoint(shoulder.position).x);
            Vector3 relaxed = root.TransformDirection(new Vector3(side * 0.23f, -1f, 0.12f));
            Vector3 direction = elbow.position - shoulder.position;
            shoulder.rotation = Quaternion.Slerp(shoulder.rotation,
                Quaternion.FromToRotation(direction, relaxed) * shoulder.rotation, idleWeight * 0.85f);
        }

        Material ConvertSurface(Material source, bool skin = false)
        {
            if (source.shader == lit) return source;
            Dictionary<Material, Material> cache = skin ? skinMaterials : materials;
            if (cache.TryGetValue(source, out Material cached)) return cached;
            if (HighwayStyle.Ready)
            {
                // Runners get punchier colours, a bright rim and an ink outline like the rest of the cartoon cast.
                Material toon = HighwayStyle.Cartoon(source, lit, saturation: 1.3f, outline: true, rim: 0.45f);
                if (skin)
                {
                    // Skin in the midday sun washed out to glowing white: its own copy with a warmer, darker tint,
                    // no gloss and almost no rim light.
                    toon = new Material(toon) { name = source.name + " (runner skin)" };
                    toon.SetColor("_BaseColor", toon.GetColor("_BaseColor") * new Color(0.76f, 0.62f, 0.54f, 1f));
                    toon.SetFloat("_Smoothness", 0.1f);
                    if (toon.HasProperty("_RimStrength")) toon.SetFloat("_RimStrength", 0.08f);
                    // The toon shade is a cool lilac that turned faces ashen in the bank lobby; skin gets a warm one.
                    if (toon.HasProperty("_ShadowTint")) toon.SetColor("_ShadowTint", new Color(1f, 0.86f, 0.8f, 1f));
                }
                toon.SetFloat("_OutlineWidth", toon.GetFloat("_OutlineWidth") > 0f ? 0.28f : 0f);
                cache.Add(source, toon);
                return toon;
            }
            Color color = source.HasProperty("_Color") ? source.GetColor("_Color") : Color.white;
            Texture texture = source.HasProperty("_MainTex") ? source.GetTexture("_MainTex") : null;
            var converted = HighwayWorld.Paint(lit, color, gloss: 0.26f);
            converted.name = source.name + " (runner URP)";
            if (texture != null) converted.SetTexture("_BaseMap", texture);
            materials.Add(source, converted);
            return converted;
        }

        internal float PreviewSoleHeight()
        {
            if (footwear == null) return float.NaN;
            var baked = new Mesh();
            footwear.BakeMesh(baked);
            float lowest = float.PositiveInfinity;
            Matrix4x4 toWorld = footwear.transform.localToWorldMatrix;
            foreach (Vector3 vertex in baked.vertices)
                lowest = Mathf.Min(lowest, toWorld.MultiplyPoint3x4(vertex).y);
            Object.Destroy(baked);
            return lowest;
        }

        void ReleaseModel()
        {
            footwear = null;
            cashGear = null;
            ponytail = null;
            if (graph.IsValid()) graph.Destroy();
            if (model != null)
            {
                model.SetActive(false);
                Object.Destroy(model);
                model = null;
            }
            foreach (Mesh mesh in outfitMeshes) Object.Destroy(mesh);
            outfitMeshes.Clear();
        }

        public void Dispose()
        {
            ReleaseModel();
            // Cartoon conversions are cached by HighwayStyle and shared by every runner (multiplayer racers too),
            // so only the fallback per-rig materials are destroyed here.
            if (!HighwayStyle.Ready)
                foreach (Material material in materials.Values) Object.Destroy(material);
            foreach (Material material in skinMaterials.Values) Object.Destroy(material);
            skinMaterials.Clear();
            foreach (Material material in outfitMaterials) Object.Destroy(material);
            foreach (Material material in new[] { thiefBlack, thiefCanvas, thiefGold, gearRed, gearChrome, gearFlame, gearShoe, cashPaper })
                if (material != null) Object.Destroy(material);
            materials.Clear();
            outfitMaterials.Clear();
            if (backpackStar != null) Object.Destroy(backpackStar);
            if (maskMesh != null) Object.Destroy(maskMesh);
            if (maskMaterial != null) Object.Destroy(maskMaterial);
            if (hairMaterial != null) Object.Destroy(hairMaterial);
        }
    }
}
