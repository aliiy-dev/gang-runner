using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace HighwayHeat
{
    public sealed class HighwayWorld
    {
        public enum Hazard { Vehicle, Barrier, Sign, Construction, Cones, Pothole, Divider, Cash, Star, Gift, Sneakers, Jetpack, Magnet }
        internal sealed class Item
        {
            public Transform View;
            public float Distance;
            public float Lane;
            public float Speed;
            public float CruiseSpeed;
            public TrafficFleet.Vehicle Vehicle;
            public Vector3 CollisionSize => Vehicle?.Size ?? new Vector3(2.12f, 1.51f, 4.55f);
            public float StartDistance;
            public bool Hit;
            public bool Pulling;
            public Vector3 PullPosition;
            public bool Collectible => Kind >= Hazard.Cash;
            public Hazard Kind;
            public bool Used;
            // Extra height of a coin still dropping out of the getaway van.
            public float Drop;
        }

        readonly Dictionary<int, GameObject> chunks = new();
        sealed class Intersection
        {
            public GameObject Root;
            public TrafficFleet.Vehicle Crossing;
            public GameObject[,] Bulbs = new GameObject[2, 3];
            public float Entry;
            public float CrossingX = -42f;
            public bool Started, BellRang;
            public float StopLine => Crossing?.Kind == TrafficFleet.TramKind ? 114f : 94f;
            public int Phase = -1;
        }

        readonly Dictionary<int, Intersection> intersections = new();
        readonly HighwayRoute route;
        readonly System.Random random = new(383);
        readonly Dictionary<Material, List<CombineInstance>> scenery = new();
        readonly List<Material> pendingMaterials = new();
        Transform pendingScenery;
        int nextMaterial;
        const int MaterialBatchesPerFrame = 4;
        readonly List<Mesh> temporarySceneryMeshes = new();
        readonly Stack<MeshFilter> spareScenery = new();
        readonly List<MeshFilter> sectionFilters = new();
        const int SceneryPoolCapacity = 96;
        internal int SceneryReuses { get; private set; }
        internal int DeferredSceneryFrames { get; private set; }
        internal bool HasRoadAt(float distance)
        {
            int index = Mathf.FloorToInt(distance / HighwayRoute.ChunkLength);
            return chunks.TryGetValue(index, out GameObject chunk)
                && (chunk.transform != pendingScenery || nextMaterial > 0);
        }
        readonly Mesh boxMesh;
        Mesh pickupStar;
        readonly Transform root;
        readonly Material road, concrete, white, amber, rubber, glass, policeBlue, policeRed, planter, chrome;
        readonly Material[] buildings, traffic, signals;
        readonly Material water, grass, timber, foundation;
        readonly Material brickWall, tileWall;
        readonly Material canopyCanvas, mullion, warmGlass;
        readonly StreetTree tree;
        readonly Font citySignFont;
        internal int CrossingsCleared { get; private set; }
        internal int TramsCleared { get; private set; }
        internal bool TramRollPlayed { get; private set; }
        internal bool TramBellPlayed { get; private set; }
        internal bool CityMaterialsReady => HighwayStyle.Ready
            || (brickWall.GetTexture("_BumpMap") != null && tileWall.GetTexture("_BumpMap") != null);
        internal int BridgeSections { get; private set; }
        internal int Underpasses { get; private set; }
        internal int BendMarkerSections { get; private set; }
        int nextChunk = -1;
        int lastSceneryFrame = -1;
        internal readonly List<Item> Items = new();
        internal int ActiveSections => chunks.Count;
        internal int ActiveCrossings => intersections.Count;
        readonly TrafficFleet fleet;
        readonly Stack<Item> spareItems = new();
        readonly Dictionary<(Hazard, int), Stack<Transform>> spareViews = new();
        internal bool TrafficArtReady => fleet.Ready;
        internal bool TrafficAudioReady => fleet.AudioReady;

        public HighwayWorld(Transform root, Shader shader, HighwayRoute route)
        {
            this.root = root;
            this.route = route;
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            boxMesh = box.GetComponent<MeshFilter>().sharedMesh;
            box.SetActive(false);
            Object.Destroy(box);
            fleet = new TrafficFleet(root, shader);
            road = HighwayStyle.Ready ? Paint(shader, new Color32(84, 90, 112, 255), gloss: 0.05f)
                : Resources.Load<Material>("Art/AsphaltPbr") ?? Paint(shader, new Color32(65, 74, 87, 255), "asphalt", 0.26f);
            concrete = Paint(shader, new Color32(154, 145, 132, 255), "concrete", 0.14f);
            white = Paint(shader, new Color32(238, 244, 242, 255));
            amber = Paint(shader, new Color32(255, 186, 62, 255));
            rubber = Paint(shader, new Color32(28, 31, 40, 255));
            glass = Paint(shader, new Color32(37, 64, 89, 255), null, 0.78f);
            glass.SetFloat("_Metallic", 0.28f);
            policeBlue = Paint(shader, new Color32(37, 116, 255, 255), null, 0.6f, true);
            policeRed = Paint(shader, new Color32(252, 43, 74, 255), null, 0.6f, true);

            planter = Paint(shader, new Color32(110, 93, 113, 255));
            chrome = Paint(shader, new Color32(193, 211, 220, 255), null, 0.63f);
            signals = new[] {
                policeRed,
                Paint(shader, new Color32(255, 173, 36, 255), emission: true),
                Paint(shader, new Color32(28, 231, 127, 255), emission: true)
            };
            Shader waterShader = Resources.Load<Shader>("Art/CanalWater");
            water = waterShader != null ? new Material(waterShader) : Paint(shader, new Color32(38, 98, 125, 255), gloss: 0.91f);
            tree = new StreetTree(shader);
            citySignFont = Resources.Load<Font>("Fonts/BarlowSemiCondensed-Regular")
                ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            foundation = Paint(shader, new Color32(99, 105, 111, 255), gloss: 0.08f);
            grass = Paint(shader, new Color32(87, 122, 68, 255), gloss: 0.12f);
            timber = Paint(shader, new Color32(133, 95, 69, 255), gloss: 0.28f);
            brickWall = FacadeMaterial(shader, "Brick");
            tileWall = FacadeMaterial(shader, "Facade");
            canopyCanvas = Paint(shader, new Color32(139, 53, 44, 255), gloss: 0.21f);
            mullion = Paint(shader, new Color32(72, 78, 81, 255), gloss: 0.43f);
            warmGlass = Paint(shader, new Color32(128, 114, 88, 255), gloss: 0.58f);
            buildings = new[] {
                Paint(shader, new Color32(109, 148, 172, 255)),
                Paint(shader, new Color32(204, 143, 117, 255)),
                Paint(shader, new Color32(172, 169, 192, 255)),
                Paint(shader, new Color32(105, 124, 163, 255))
            };
            traffic = new[] {
                Paint(shader, new Color32(210, 67, 65, 255), null, 0.68f),
                Paint(shader, new Color32(226, 156, 45, 255), null, 0.68f),
                Paint(shader, new Color32(34, 139, 147, 255), null, 0.68f),
                Paint(shader, new Color32(37, 48, 77, 255), null, 0.68f)
            };
            if (HighwayStyle.Ready)
            {
                ApplyCartoonPalette();
                streetBlocks = LoadCartoonBuildings(shader, "building-", "abcdefghijkl");
                towerBlocks = LoadCartoonBuildings(shader, "building-skyscraper-", "abcde");
            }
        }

        // ---- CC0 Kenney City Kit buildings, merged into the per-section scenery batches ----
        sealed class CartoonBuilding
        {
            public Mesh[] Meshes;
            public Material[] Materials;
            public int[] Submeshes;
            public Matrix4x4[] Parts;
            public Bounds Bounds;
        }

        CartoonBuilding[] streetBlocks, towerBlocks;
        Texture2D cityPalette;
        readonly Dictionary<Material, Material> cityMaterials = new();

        CartoonBuilding[] LoadCartoonBuildings(Shader shader, string prefix, string variants)
        {
            var result = new List<CartoonBuilding>();
            foreach (char variant in variants)
            {
                GameObject prefab = Resources.Load<GameObject>("City/" + prefix + variant);
                if (prefab == null) continue;
                var meshes = new List<Mesh>();
                var materials = new List<Material>();
                var submeshes = new List<int>();
                var parts = new List<Matrix4x4>();
                bool any = false;
                var bounds = new Bounds();
                Matrix4x4 toRoot = prefab.transform.worldToLocalMatrix;
                foreach (MeshFilter filter in prefab.GetComponentsInChildren<MeshFilter>(true))
                {
                    Mesh mesh = filter.sharedMesh;
                    var renderer = filter.GetComponent<MeshRenderer>();
                    if (mesh == null || renderer == null || !mesh.isReadable) continue;
                    Matrix4x4 local = toRoot * filter.transform.localToWorldMatrix;
                    Material[] shared = renderer.sharedMaterials;
                    for (int sub = 0; sub < mesh.subMeshCount; sub++)
                    {
                        meshes.Add(mesh);
                        submeshes.Add(sub);
                        parts.Add(local);
                        materials.Add(CityMaterial(shader, shared.Length > 0 ? shared[Mathf.Min(sub, shared.Length - 1)] : null));
                    }
                    Bounds b = mesh.bounds;
                    for (int corner = 0; corner < 8; corner++)
                    {
                        Vector3 point = local.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents,
                            new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1)));
                        if (!any) { bounds = new Bounds(point, Vector3.zero); any = true; }
                        else bounds.Encapsulate(point);
                    }
                }
                if (!any) continue;
                result.Add(new CartoonBuilding
                {
                    Meshes = meshes.ToArray(), Materials = materials.ToArray(), Submeshes = submeshes.ToArray(),
                    Parts = parts.ToArray(), Bounds = bounds
                });
            }
            return result.Count > 0 ? result.ToArray() : null;
        }

        Material CityMaterial(Shader shader, Material source)
        {
            Material key = source != null ? source : white;
            if (cityMaterials.TryGetValue(key, out Material material)) return material;
            material = HighwayStyle.Cartoon(key, shader, saturation: 1.2f, outline: false, rim: 0.15f);
            if (material.GetTexture("_BaseMap") == null)
            {
                cityPalette ??= Resources.Load<Texture2D>("City/colormap");
                if (cityPalette != null)
                {
                    material.SetTexture("_BaseMap", cityPalette);
                    material.SetColor("_BaseColor", Color.white);
                }
            }
            material.SetFloat("_Smoothness", 0.2f);
            cityMaterials.Add(key, material);
            return material;
        }

        // Places a building whose front (+Z in the kit) faces frame -Z, scaled to the footprint with natural height.
        bool PlaceCartoonBuilding(CartoonBuilding[] set, int pick, Matrix4x4 frame, float width, float depth, float heightBias)
        {
            if (set == null) return false;
            CartoonBuilding building = set[((pick % set.Length) + set.Length) % set.Length];
            Bounds b = building.Bounds;
            float sx = width / Mathf.Max(0.01f, b.size.x);
            float sz = depth / Mathf.Max(0.01f, b.size.z);
            float sy = (sx + sz) * 0.5f * heightBias;
            Matrix4x4 place = frame * Matrix4x4.Rotate(Quaternion.Euler(0f, 180f, 0f))
                * Matrix4x4.Scale(new Vector3(sx, sy, sz))
                * Matrix4x4.Translate(new Vector3(-b.center.x, -b.min.y, -b.center.z));
            for (int i = 0; i < building.Meshes.Length; i++)
                SceneryGroup(building.Materials[i]).Add(new CombineInstance
                {
                    mesh = building.Meshes[i], subMeshIndex = building.Submeshes[i], transform = place * building.Parts[i]
                });
            return true;
        }

        // Flat, saturated colours read better with toon lighting than photographic textures.
        void ApplyCartoonPalette()
        {
            void Set(Material material, Color32 color, float gloss = 0.15f)
            {
                material.SetTexture("_BaseMap", null);
                material.SetColor("_BaseColor", color);
                material.SetFloat("_Smoothness", gloss);
            }

            Set(concrete, new Color32(232, 220, 200, 255));
            Set(white, new Color32(255, 255, 250, 255));
            Set(amber, new Color32(255, 196, 38, 255), 0.45f);
            Set(rubber, new Color32(52, 50, 66, 255));
            Set(glass, new Color32(118, 204, 250, 255), 0.65f);
            Set(planter, new Color32(186, 116, 82, 255));
            Set(chrome, new Color32(214, 226, 240, 255), 0.6f);
            Set(foundation, new Color32(126, 196, 98, 255));
            Set(grass, new Color32(104, 206, 84, 255));
            Set(timber, new Color32(196, 128, 76, 255));
            Set(canopyCanvas, new Color32(240, 78, 92, 255));
            Set(mullion, new Color32(250, 246, 236, 255));
            Set(warmGlass, new Color32(255, 220, 132, 255), 0.5f);
            Set(brickWall, new Color32(234, 122, 92, 255));
            brickWall.SetTexture("_BumpMap", null);
            Set(tileWall, new Color32(248, 232, 196, 255));
            tileWall.SetTexture("_BumpMap", null);
            Color32[] towers = {
                new(98, 190, 238, 255), new(255, 150, 120, 255), new(186, 150, 236, 255), new(255, 206, 92, 255)
            };
            for (int i = 0; i < buildings.Length; i++) Set(buildings[i], towers[i]);
            Color32[] cars = {
                new(240, 64, 72, 255), new(255, 178, 30, 255), new(30, 196, 196, 255), new(54, 92, 220, 255)
            };
            for (int i = 0; i < traffic.Length; i++)
            {
                Set(traffic[i], cars[i], 0.55f);
                HighwayStyle.Outline(traffic[i]);
            }
            HighwayStyle.Outline(amber, 0.25f);
            HighwayStyle.Outline(policeBlue, 0.25f);
            HighwayStyle.Outline(policeRed, 0.25f);
        }

        public static Material Paint(Shader shader, Color color, string texture = null, float gloss = 0.33f, bool emission = false)
        {
            var material = new Material(shader);
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", gloss);
            if (texture != null) material.SetTexture("_BaseMap", Resources.Load<Texture2D>("Art/" + texture));
            if (emission)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", color.linear * 1.5f);
            }
            return material;
        }

        static Material FacadeMaterial(Shader shader, string key)
        {
            var material = Paint(shader, Color.white, gloss: 0.43f);
            Texture2D baseMap = Resources.Load<Texture2D>("Art/" + key + "Albedo");
            Texture2D normal = Resources.Load<Texture2D>("Art/" + key + "Normal");
            Texture2D surface = Resources.Load<Texture2D>("Art/" + key + "Surface");
            if (baseMap != null) material.SetTexture("_BaseMap", baseMap);
            if (normal != null)
            {
                material.SetTexture("_BumpMap", normal);
                material.EnableKeyword("_NORMALMAP");
            }
            if (surface != null)
            {
                material.SetTexture("_MetallicGlossMap", surface);
                material.SetTexture("_OcclusionMap", surface);
                material.SetFloat("_OcclusionStrength", 0.82f);
                material.SetFloat("_Smoothness", 0.80f);
                material.EnableKeyword("_METALLICSPECGLOSSMAP");
                material.EnableKeyword("_OCCLUSIONMAP");
            }
            return material;
        }

        public void Reset()
        {
            ClearPendingScenery();
            DeferredSceneryFrames = 0;
            foreach (GameObject chunk in chunks.Values) DropChunk(chunk);
            foreach (Item item in Items) Release(item);
            foreach (Intersection intersection in intersections.Values) DropIntersection(intersection);
            CrossingsCleared = TramsCleared = BridgeSections = Underpasses = BendMarkerSections = 0;
            TramRollPlayed = TramBellPlayed = false;
            intersections.Clear();
            chunks.Clear();
            Items.Clear();
            nextChunk = -1;
            lastSceneryFrame = -1;
        }

        // keepFrom: in a race the slowest runner can be far behind the leader; scenery is kept from there onwards.
        public void Stream(float distance, bool immediate = false, float keepFrom = float.NaN)
        {
            int frame = Time.frameCount;
            bool canBuild = immediate || frame != lastSceneryFrame;
            if (canBuild && pendingScenery != null)
            {
                CombineScenery(immediate ? int.MaxValue : MaterialBatchesPerFrame);
                lastSceneryFrame = frame;
                canBuild = immediate;
            }

            float upcoming = route.NextJunction;
            if (canBuild && upcoming <= distance + 145f)
            {
                int junctionIndex = Mathf.RoundToInt(upcoming / HighwayRoute.ChunkLength);
                if (!intersections.ContainsKey(junctionIndex))
                {
                    intersections.Add(junctionIndex, MakeIntersection(upcoming));
                    CombineScenery(immediate ? int.MaxValue : MaterialBatchesPerFrame);
                    lastSceneryFrame = frame;
                    canBuild = immediate;
                }
            }

            float limit = Mathf.Min(distance + 145f, upcoming);
            // Start the road surface immediately, then spread the remaining materials across frames.
            while (canBuild && nextChunk * HighwayRoute.ChunkLength < limit)
            {
                chunks.Add(nextChunk, MakeChunk(nextChunk));
                nextChunk++;
                CombineScenery(immediate ? int.MaxValue : MaterialBatchesPerFrame);
                lastSceneryFrame = frame;
                canBuild = immediate;
            }

            float tail = float.IsNaN(keepFrom) ? distance : Mathf.Min(distance, keepFrom);
            int expired = Mathf.FloorToInt(tail / HighwayRoute.ChunkLength) - 3;
            // Drop everything behind the tail (several at once when a race tail jumps forward).
            for (int index = expired; index >= expired - 3; index--)
            {
                if (chunks.Remove(index, out GameObject chunk)) DropChunk(chunk);
                if (intersections.Remove(index, out Intersection intersection)) DropIntersection(intersection);
            }
        }

        void DropIntersection(Intersection intersection)
        {
            if (intersection.Crossing != null) fleet.Return(intersection.Crossing);
            DropChunk(intersection.Root);
        }

        public void TickIntersections(float playerDistance, float dt, float sfx)
        {
            foreach (Intersection intersection in intersections.Values)
            {
                float remaining = intersection.Entry - playerDistance;
                TrafficFleet.Vehicle vehicle = intersection.Crossing;
                if (vehicle != null && !intersection.Started && remaining <= intersection.StopLine)
                {
                    intersection.Started = true;
                    vehicle.View.gameObject.SetActive(true);
                }
                if (vehicle != null && intersection.Started)
                {
                    bool tram = vehicle.Kind == TrafficFleet.TramKind;
                    float speed = tram ? 20f : 17f;
                    float advance = speed * dt;
                    intersection.CrossingX += advance;
                    if (intersection.CrossingX >= 42f || remaining < 14f)
                    {
                        if (intersection.CrossingX >= 42f)
                        {
                            CrossingsCleared++;
                            if (tram) TramsCleared++;
                        }
                        fleet.Return(vehicle);
                        intersection.Crossing = null;
                    }
                    else
                    {
                        Transform frame = intersection.Root.transform;
                        vehicle.View.SetPositionAndRotation(
                            frame.TransformPoint(new Vector3(intersection.CrossingX, 0f, HighwayRoute.TurnRadius - 2.3f)),
                            frame.rotation * Quaternion.Euler(0f, 90f, 0f));
                        vehicle.Roll(advance);
                        if (tram)
                        {
                            float progress = Mathf.InverseLerp(-42f, 42f, intersection.CrossingX);
                            TramRollPlayed |= vehicle.UpdateTramRoll(progress, sfx);
                            if (!intersection.BellRang && intersection.CrossingX > -13f)
                            {
                                intersection.BellRang = true;
                                TramBellPlayed |= vehicle.RingBell(sfx);
                            }
                        }
                        else
                            vehicle.UpdateAudio(Vector3.Distance(vehicle.View.position, route.Point(playerDistance)), speed, sfx);
                    }
                }

                int phase = intersection.Crossing != null ? 0 : remaining > 43f ? 1 : 2;
                if (phase == intersection.Phase) continue;
                intersection.Phase = phase;
                for (int side = 0; side < 2; side++)
                    for (int bulb = 0; bulb < 3; bulb++)
                        intersection.Bulbs[side, bulb].SetActive(bulb == phase);
            }
        }

        public void SilenceTraffic()
        {
            foreach (Item item in Items) item.Vehicle?.UpdateAudio(0f, 0f, 0f);
            foreach (Intersection intersection in intersections.Values)
                intersection.Crossing?.ResetAudio();
        }

        void DropChunk(GameObject chunk)
        {
            chunk.GetComponentsInChildren(false, sectionFilters);
            foreach (MeshFilter filter in sectionFilters)
            {
                Mesh mesh = filter.sharedMesh;
                if (mesh == null || mesh.name != "Highway scenery") continue;
                if (spareScenery.Count >= SceneryPoolCapacity)
                {
                    Object.Destroy(mesh);
                    continue;
                }

                filter.gameObject.SetActive(false);
                filter.transform.SetParent(root, false);
                spareScenery.Push(filter);
            }

            sectionFilters.Clear();
            Object.Destroy(chunk);
        }

        GameObject MakeChunk(int index)
        {
            var chunk = new GameObject("Highway section");
            chunk.transform.SetParent(root, false);
            float start = index * HighwayRoute.ChunkLength;
            Strip(start, -5.2f, 5.2f, 0f, road);
            if (HighwayRoute.IsJunction(start))
            {
                PrepareScenery(chunk.transform);
                return chunk;
            }

            Strip(start, -8.1f, -5.2f, 0.11f, concrete);
            Strip(start, 5.2f, 8.1f, 0.11f, concrete);
            Strip(start, -4.64f, -4.52f, 0.014f, amber);
            Strip(start, 4.52f, 4.64f, 0.014f, amber);

            for (int i = 0; i < 5; i++)
            {
                float s = start + i * 6f + 2f;
                PlaceBox(chunk.transform, s, -1.4f, 0.018f, new Vector3(0.1f, 0.018f, 2.4f), white);
                PlaceBox(chunk.transform, s, 1.4f, 0.018f, new Vector3(0.1f, 0.018f, 2.4f), white);
            }
            int layout = ((index % 6) + 6) % 6;
            if (index > 0 && layout == 0)
            {
                MakeBridge(chunk.transform, start);
                PrepareScenery(chunk.transform);
                return chunk;
            }
            Strip(start, -71f, 71f, -0.20f, foundation);
            bool underpass = index > 0 && layout == 2;
            if (underpass) MakeUnderpass(chunk.transform, start);
            int bendDirection = HighwayRoute.BendDirectionAtStart(start);
            if (bendDirection != 0) MakeBendMarkers(chunk.transform, start, bendDirection);

            for (int side = -1; side <= 1; side += 2)
            {
                float s = start + (side == 1 ? 21f : 8f);
                PlaceBox(chunk.transform, s, side * 6.0f, 2.85f, new Vector3(0.14f, 5.5f, 0.14f), glass);
                PlaceBox(chunk.transform, s, side * 5.36f, 5.58f, new Vector3(1.4f, 0.15f, 0.3f), white);
                float garden = start + (side == 1 ? 8f : 22f);
                if (index != 0)
                {
                    PlaceBox(chunk.transform, garden, side * 7.2f, 0.31f, new Vector3(1.24f, 0.42f, 1.62f), planter);
                    PlantTree(chunk.transform, garden, side * 7.2f, 0.52f, 0.71f);
                }
                for (int backdrop = 0; backdrop < 2; backdrop++)
                {
                    float depth = side * (32f + backdrop * 19f);
                    float distance = start + 8f + backdrop * 12f;
                    float height = 10f + 4f * ((index + side + backdrop * 3) & 3);
                    Quaternion orientation = route.Rotation(distance) * Quaternion.Euler(0f, side * 90f, 0f);
                    Matrix4x4 frame = chunk.transform.worldToLocalMatrix
                        * Matrix4x4.TRS(route.Point(distance, depth), orientation, Vector3.one);
                    MakeSkylineBuilding(frame, height, 16f, 13f, (index + side + backdrop + 16) & 3);
                }

                if (layout == 1 && index > 1 && side > 0)
                {
                    MakePark(chunk.transform, start);
                    continue;
                }
                if (layout == 3 && side > 0) MakeBusStop(chunk.transform, start + 13f);
                for (int row = 0; row < 2; row++)
                {
                    // Keep the side street left of the bank open: the police car swings in from there in the opening.
                    if (index == -1 && row == 1 && side < 0) continue;
                    s = start + 7.5f + row * 15f;
                    int type = random.Next(buildings.Length);
                    float h = 8f + random.Next(15);
                    MakeStreetFacade(chunk.transform, index, row, side, s, type, h);
                }
            }
            PrepareScenery(chunk.transform);
            if (underpass) AddUnderpassSign(chunk.transform, start + 6.17f);
            return chunk;
        }

        void MakeBendMarkers(Transform parent, float start, int direction)
        {
            BendMarkerSections++;
            for (int marker = 0; marker < 4; marker++)
            {
                float s = start + 3f + marker * 6f;
                int arrow = marker < 2 ? direction : -direction;
                float lane = -arrow * 6.28f;
                PlaceBox(parent, s, lane, 0.88f, new Vector3(0.095f, 1.55f, 0.095f), chrome);
                PlaceBox(parent, s, lane, 1.63f, new Vector3(0.80f, 0.51f, 0.09f), rubber);
                PlaceBox(parent, s - 0.051f, lane, 1.63f, new Vector3(0.73f, 0.43f, 0.018f), amber);
                Quaternion frame = route.Rotation(s);
                for (int arm = -1; arm <= 1; arm += 2)
                {
                    Vector3 location = route.Point(s - 0.064f, lane, 1.63f + arm * 0.093f);
                    Quaternion tilt = frame * Quaternion.Euler(0f, 0f, -arrow * arm * 42f);
                    SceneryGroup(rubber).Add(new CombineInstance
                    {
                        mesh = boxMesh,
                        transform = parent.worldToLocalMatrix * Matrix4x4.TRS(location, tilt, new Vector3(0.28f, 0.076f, 0.017f))
                    });
                }
            }
        }

        void MakeStreetFacade(Transform parent, int index, int row, int side, float s, int style, float height)
        {
            if (streetBlocks != null)
            {
                // Frame -Z must face the road: rotate the route frame so its back points across the street.
                Quaternion facing = route.Rotation(s) * Quaternion.Euler(0f, side * 90f, 0f);
                Matrix4x4 lot = parent.worldToLocalMatrix * Matrix4x4.TRS(route.Point(s, side * 14.6f, 0f), facing, Vector3.one);
                if (PlaceCartoonBuilding(streetBlocks, index * 7 + row * 3 + side + style, lot, 13.6f, 11.2f,
                        0.85f + 0.1f * ((index + row) & 3))) return;
            }
            bool masonry = style < 2;
            bool storefront = (index + row + side + 9) % 3 == 0;
            float depth = masonry ? 10.35f : 9.8f;
            float frontage = 14f - depth * 0.5f;
            float frame = side * (frontage - 0.10f);
            float pane = side * (frontage - 0.043f);
            FacadeBox(parent, route.Point(s, side * 14f, height * 0.5f), route.Rotation(s),
                new Vector3(depth, height, 13.4f), masonry ? brickWall : tileWall, 2.45f);
            PlaceBox(parent, s, side * 14f, height, new Vector3(depth + 0.40f, 0.27f, 13.8f), masonry ? concrete : mullion);
            if ((index + row + side) % 3 == 0)
            {
                PlaceBox(parent, s, side * 14.9f, height + 0.92f, new Vector3(5.7f, 1.62f, 7.5f), buildings[style]);
                PlaceBox(parent, s + 2.1f, side * 14.9f, height + 1.84f, new Vector3(2.8f, 0.20f, 2.5f), chrome);
            }

            for (int bay = -2; bay <= 2; bay++)
            {
                float z = s + bay * 2.45f;
                PlaceBox(parent, z, frame, 1.55f, new Vector3(0.17f, 2.65f, 2.12f), mullion);
                PlaceBox(parent, z, pane - side * 0.16f, 1.54f,
                    new Vector3(0.055f, 2.45f, 1.91f), (bay + index + row + 5) % 5 == 0 ? warmGlass : glass);
                PlaceBox(parent, z, frame - side * 0.16f, 0.31f, new Vector3(0.11f, 0.13f, 2.15f), concrete);
                if (storefront)
                {
                    PlaceBox(parent, z, side * (frontage - 0.54f), 2.96f, new Vector3(1.03f, 0.19f, 2.34f), canopyCanvas);
                    PlaceBox(parent, z, side * (frontage - 1.03f), 2.86f, new Vector3(0.09f, 0.28f, 2.34f), canopyCanvas);
                    for (int stripe = -1; stripe <= 1; stripe++)
                        PlaceBox(parent, z + stripe * 0.71f, side * (frontage - 1.084f), 2.85f,
                            new Vector3(0.021f, 0.25f, 0.23f), concrete);
                }
            }

            for (int floor = 0; floor < (height - 4.7f) / 2.52f; floor++)
            {
                float y = 4.28f + floor * 2.52f;
                if (masonry)
                {
                    for (int bay = -2; bay <= 2; bay++)
                    {
                        float z = s + bay * 2.42f;
                        PlaceBox(parent, z, frame, y, new Vector3(0.15f, 1.76f, 1.56f), concrete);
                        PlaceBox(parent, z, pane - side * 0.15f, y, new Vector3(0.065f, 1.51f, 1.29f), glass);
                        PlaceBox(parent, z, frame - side * 0.14f, y - 0.87f, new Vector3(0.25f, 0.13f, 1.68f), concrete);
                    }
                }
                else
                {
                    PlaceBox(parent, s, frame, y, new Vector3(0.16f, 1.92f, 12.72f), glass);
                    PlaceBox(parent, s, frame - side * 0.17f, y - 0.93f, new Vector3(0.20f, 0.11f, 12.78f), mullion);
                    for (int column = -4; column <= 4; column++)
                        PlaceBox(parent, s + column * 1.42f, frame - side * 0.15f, y, new Vector3(0.14f, 1.93f, 0.066f), mullion);
                }
            }
        }

        void MakeBridge(Transform parent, float start)
        {
            BridgeSections++;
            float center = start + 15f;
            PlaceBox(parent, center, 0f, -0.82f, new Vector3(16.2f, 1.5f, 30f), concrete);
            PlaceBox(parent, center, 0f, -3.2f, new Vector3(132f, 0.12f, 24f), water);

            for (int side = -1; side <= 1; side += 2)
            {
                float edge = side * 7.88f;
                PlaceBox(parent, center, edge, 0.22f, new Vector3(0.42f, 0.24f, 30f), concrete);
                PlaceBox(parent, center, edge, 1.05f, new Vector3(0.16f, 0.12f, 30f), mullion);
                PlaceBox(parent, center, edge, 0.46f, new Vector3(0.10f, 0.09f, 30f), mullion);
                PlaceBox(parent, center, side * 5.8f, -2.25f, new Vector3(1.5f, 3.8f, 3.6f), concrete);
                for (int post = 0; post < 12; post++)
                {
                    float s = start + 1.25f + 2.5f * post;
                    PlaceBox(parent, s, edge, 0.69f, new Vector3(0.12f, 0.74f, 0.12f), mullion);
                    PlaceBox(parent, s + 0.78f, edge, 0.69f, new Vector3(0.055f, 0.70f, 0.055f), mullion);
                    PlaceBox(parent, s - 0.78f, edge, 0.69f, new Vector3(0.055f, 0.70f, 0.055f), mullion);
                }

                for (int end = -1; end <= 1; end += 2)
                {
                    float s = center + end * 13.15f;
                    float tower = side * 7.70f;
                    PlaceBox(parent, s, tower, 0.32f, new Vector3(0.91f, 0.46f, 0.91f), concrete);
                    PlaceBox(parent, s, tower, 0.92f, new Vector3(0.68f, 1.41f, 0.68f), concrete);
                    PlaceBox(parent, s, tower, 1.61f, new Vector3(0.82f, 0.17f, 0.82f), concrete);
                    PlaceBox(parent, s, tower, 2.47f, new Vector3(0.13f, 1.63f, 0.13f), mullion);
                    PlaceBox(parent, s, tower - side * 0.41f, 3.28f, new Vector3(0.95f, 0.13f, 0.15f), mullion);
                    PlaceBox(parent, s, tower - side * 0.87f, 3.19f, new Vector3(0.39f, 0.07f, 0.21f), signals[1]);

                    float bank = center + end * 13.5f;
                    float walk = side * 34.5f;
                    PlaceBox(parent, bank, walk, -1.72f, new Vector3(52.3f, 3.15f, 3.0f), concrete);
                    PlaceBox(parent, bank, walk, -0.10f, new Vector3(52.3f, 0.17f, 3.15f), concrete);
                    float waterEdge = bank - end * 1.51f;
                    PlaceBox(parent, waterEdge, walk, 0.62f, new Vector3(52.2f, 0.08f, 0.085f), mullion);
                    for (int bollard = 0; bollard < 8; bollard++)
                    {
                        float x = side * (10.5f + bollard * 6.6f);
                        PlaceBox(parent, waterEdge, x, 0.27f, new Vector3(0.12f, 0.68f, 0.12f), mullion);
                    }
                }
            }

            for (int end = -1; end <= 1; end += 2)
                PlaceBox(parent, center + end * 14.83f, 0f, 0.008f, new Vector3(10.3f, 0.010f, 0.09f), mullion);
        }

        void MakeUnderpass(Transform parent, float start)
        {
            Underpasses++;
            float center = start + 15f;
            float entrance = start + 6.25f;
            PlaceBox(parent, center, 0f, 8.35f, new Vector3(44f, 1.10f, 17f), concrete);
            PlaceBox(parent, center, 0f, 8.94f, new Vector3(44f, 0.14f, 15.1f), road);
            PlaceBox(parent, entrance, 0f, 7.39f, new Vector3(16.76f, 0.94f, 0.29f), mullion);
            PlaceBox(parent, entrance - 0.18f, 0f, 7.72f, new Vector3(16.45f, 0.085f, 0.10f), chrome);
            PlaceBox(parent, entrance - 0.18f, 0f, 7.05f, new Vector3(16.45f, 0.065f, 0.10f), amber);
            for (int side = -1; side <= 1; side += 2)
            {
                float wall = side * 8.35f;
                PlaceBox(parent, center, wall, 3.94f, new Vector3(0.72f, 7.94f, 16.8f), concrete);
                PlaceBox(parent, center, side * 7.94f, 1.14f, new Vector3(0.16f, 1.87f, 16.62f), tileWall);
                PlaceBox(parent, center, side * 7.83f, 2.13f, new Vector3(0.095f, 0.13f, 16.62f), glass);
                PlaceBox(parent, center, side * 7.89f, 0.18f, new Vector3(0.14f, 0.25f, 16.62f), mullion);
                PlaceBox(parent, entrance - 0.34f, side * 7.64f, 1.9f, new Vector3(0.27f, 1.5f, 0.24f), rubber);
                for (int mark = 0; mark < 4; mark++)
                    PlaceBox(parent, entrance - 0.48f, side * 7.64f, 1.35f + 0.35f * mark,
                        new Vector3(0.22f, 0.16f, 0.04f), amber);

                PlaceBox(parent, center + side * 8.13f, 0f, 9.24f, new Vector3(44f, 0.64f, 0.29f), glass);
                for (int bay = -2; bay <= 2; bay++)
                {
                    float s = center + bay * 3.3f;
                    PlaceBox(parent, s, side * 7.92f, 4.14f, new Vector3(0.19f, 7.31f, 0.30f), concrete);
                    PlaceBox(parent, s, side * 6.14f, 7.76f, new Vector3(0.38f, 0.13f, 2.10f), glass);
                    PlaceBox(parent, s, side * 6.14f, 7.67f, new Vector3(0.26f, 0.055f, 1.88f), signals[1]);
                }
            }
        }

        Material signMaterial;

        // Lettering must follow the curved world, so it uses a bent text shader when available.
        Material SignMaterial()
        {
            if (signMaterial != null) return signMaterial;
            Shader curved = HighwayStyle.Ready ? Resources.Load<Shader>("Art/HighwayCurvedText") : null;
            if (curved == null || !curved.isSupported) return signMaterial = citySignFont.material;
            signMaterial = new Material(curved) { name = "Curved sign lettering" };
            signMaterial.SetTexture("_MainTex", citySignFont.material.mainTexture);
            return signMaterial;
        }

        void AddUnderpassSign(Transform parent, float distance)
        {
            var sign = new GameObject("Harbor underpass sign", typeof(TextMesh)).GetComponent<TextMesh>();
            sign.transform.SetParent(parent, false);
            sign.transform.SetPositionAndRotation(route.Point(distance, 0f, 7.37f), route.Rotation(distance));
            sign.text = "HARBOR UNDERPASS";
            sign.anchor = TextAnchor.MiddleCenter;
            sign.font = citySignFont;
            sign.GetComponent<MeshRenderer>().sharedMaterial = SignMaterial();
            sign.fontSize = 74;
            sign.characterSize = 0.071f;
            sign.color = new Color32(233, 239, 239, 255);
        }

        void MakePark(Transform parent, float start)
        {
            PlaceBox(parent, start + 15f, 20f, 0.03f, new Vector3(24f, 0.22f, 30f), grass);
            PlaceBox(parent, start + 15f, 13.2f, 0.16f, new Vector3(1.55f, 0.06f, 30f), concrete);
            PlaceBox(parent, start + 17f, 21f, 0.16f, new Vector3(16.7f, 0.06f, 1.7f), concrete);
            for (int tree = 0; tree < 8; tree++)
            {
                float s = start + 3f + (tree % 4) * 7.5f;
                float x = tree < 4 ? 16.2f : 26f;
                PlantTree(parent, s, x, 0.14f, 0.90f + 0.17f * Mathf.Sin(tree * 2.7f));
            }
            for (int bench = 0; bench < 3; bench++)
            {
                float s = start + 6f + 9f * bench;
                PlaceBox(parent, s, 11.6f, 0.55f, new Vector3(0.48f, 0.12f, 1.9f), timber);
                PlaceBox(parent, s, 11.85f, 0.85f, new Vector3(0.12f, 0.54f, 1.9f), timber);
                for (int side = -1; side <= 1; side += 2)
                    PlaceBox(parent, s + side * 0.66f, 11.6f, 0.31f, new Vector3(0.37f, 0.46f, 0.16f), chrome);
            }
        }

        void PlantTree(Transform parent, float s, float x, float y, float size)
        {
            tree.Place(parent, route.Point(s, x, y), Quaternion.Euler(0f, Mathf.Repeat(s * 129.7f + x * 31f, 360f), 0f), size);
        }

        void MakeBusStop(Transform parent, float s)
        {
            PlaceBox(parent, s, 7.35f, 2.79f, new Vector3(1.38f, 0.14f, 4.6f), glass);
            PlaceBox(parent, s, 7.92f, 1.7f, new Vector3(0.10f, 1.95f, 4.3f), chrome);
            PlaceBox(parent, s, 7.57f, 0.64f, new Vector3(0.48f, 0.14f, 2.5f), timber);
            for (int side = -1; side <= 1; side += 2)
                PlaceBox(parent, s + side * 2.13f, 7.45f, 1.42f, new Vector3(0.10f, 2.64f, 0.10f), glass);
            PlaceBox(parent, s - 3.1f, 6.42f, 1.4f, new Vector3(0.10f, 2.55f, 0.10f), chrome);
            PlaceBox(parent, s - 3.1f, 6.42f, 2.56f, new Vector3(0.51f, 0.43f, 0.10f), policeBlue);
        }

        Intersection MakeIntersection(float distance)
        {
            var junction = new GameObject(HighwayRoute.IsT(distance) ? "T junction" : "Four-way intersection");
            Transform frame = junction.transform;
            frame.SetParent(root, false);
            frame.SetPositionAndRotation(route.Point(distance), route.Rotation(distance));
            bool tee = HighwayRoute.IsT(distance);
            float radius = HighwayRoute.TurnRadius;
            float halfWidth = HighwayRoute.RoadWidth * 0.5f;

            float edge = radius + halfWidth;
            BatchBox(new Vector3(0f, -0.30f, 24f), new Vector3(93f, 0.16f, 48f), foundation);
            FlatRoad(-edge, edge, 0f, edge, -0.01f);
            FlatRoad(-46f, 46f, radius - halfWidth, edge, -0.025f);
            if (!tee) FlatRoad(-halfWidth, halfWidth, edge, 117f, -0.025f);
            else
            {
                for (int rail = -1; rail <= 1; rail += 2)
                {
                    float z = radius - 2.3f + rail * 0.72f;
                    BatchBox(new Vector3(0f, 0.006f, z), new Vector3(92f, 0.026f, 0.055f), chrome);
                    BatchBox(new Vector3(0f, 0.005f, z + 0.08f), new Vector3(92f, 0.021f, 0.035f), rubber);
                }
                BatchBox(new Vector3(0f, 6.35f, radius - 2.3f), new Vector3(92f, 0.025f, 0.025f), chrome);
                for (int side = -1; side <= 1; side += 2)
                    Shape(frame, PrimitiveType.Cylinder, new Vector3(side * 28f, 3.19f, radius - 5.65f), new Vector3(0.12f, 3.19f, 0.12f), glass);
            }

            for (int stripe = -4; stripe <= 4; stripe++)
                BatchBox(new Vector3(stripe * 1.08f, 0.035f, 2.2f),
                    new Vector3(0.49f, 0.02f, 2.2f), white);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * 6.35f;
                Shape(frame, PrimitiveType.Cylinder, new Vector3(x, 2f, 0.32f), new Vector3(0.13f, 2f, 0.13f), chrome);
                BatchBox(new Vector3(x, 3.85f, 0.3f), new Vector3(0.42f, 1.06f, 0.33f), rubber);
                for (int bulb = 0; bulb < 3; bulb++)
                    Shape(frame, PrimitiveType.Sphere, new Vector3(x, 4.13f - bulb * 0.28f, 0.103f),
                        new Vector3(0.23f, 0.23f, 0.07f), glass);
                for (int mark = 0; mark < 3; mark++)
                    BatchBox(new Vector3(side * (21f + mark * 5f), 0.025f, radius),
                        new Vector3(2.15f, 0.02f, 0.13f), white);
            }

            if (tee)
            {
                BatchBox(new Vector3(0f, 0.08f, edge + 1.6f), new Vector3(14.4f, 0.23f, 3.1f), concrete);
                BatchBox(new Vector3(0f, 0.50f, edge + 0.52f), new Vector3(7.7f, 0.84f, 0.44f), rubber);
                for (int stripe = -2; stripe <= 2; stripe++)
                    BatchBox(new Vector3(stripe * 1.43f, 0.50f, edge + 0.28f), new Vector3(0.57f, 0.67f, 0.06f), amber);
            }
            for (int side = -1; side <= 1; side += 2)
                MakeJunctionCorner(frame, side, edge, tee);

            for (int tower = -3; tower <= 3; tower++)
            {
                if (tower == 0 && !tee) continue;
                float x = tower * 14f;
                float z = 94f + 7f * (Mathf.Abs(tower) % 3);
                float height = 19f + 7f * ((tower + 6) % 3);
                MakeSkylineBuilding(Matrix4x4.Translate(new Vector3(x, -2f, z)),
                    height, 10f, 8f, (tower + 4) & 3);
            }

            PrepareScenery(frame);
            var intersection = new Intersection { Root = junction, Entry = distance, Crossing = fleet.Rent(tee ? TrafficFleet.TramKind : 3) };
            for (int side = 0; side < 2; side++)
                for (int bulb = 0; bulb < 3; bulb++)
                {
                    GameObject light = Shape(frame, PrimitiveType.Sphere,
                        new Vector3((side * 2 - 1) * 6.35f, 4.13f - bulb * 0.28f, 0.060f),
                        new Vector3(0.195f, 0.195f, 0.045f), signals[bulb]).gameObject;
                    intersection.Bulbs[side, bulb] = light;
                    light.SetActive(bulb == 0);
                }

            if (intersection.Crossing != null)
            {
                intersection.Crossing.View.SetPositionAndRotation(
                    frame.TransformPoint(new Vector3(intersection.CrossingX, 0f, radius - 2.3f)),
                    frame.rotation * Quaternion.Euler(0f, 90f, 0f));
                intersection.Crossing.View.gameObject.SetActive(false);
            }
            return intersection;
        }

        void MakeSkylineBuilding(Matrix4x4 frame, float height, float width, float depth, int style)
        {
            if (PlaceCartoonBuilding(towerBlocks, style + Mathf.RoundToInt(height), frame, width, depth, 0.75f)) return;
            void Detail(Vector3 center, Vector3 size, Material material)
                => BatchBox(frame, center, size, material);

            float front = -depth * 0.5f;
            float setback = style == 1 || style == 3 ? 3.15f : 0f;
            float roof = height - setback;
            Detail(new Vector3(0f, roof * 0.5f, 0f), new Vector3(width, roof, depth), buildings[style]);
            Detail(new Vector3(0f, roof - 0.17f, 0f), new Vector3(width + 0.22f, 0.34f, depth + 0.22f), mullion);
            if (setback > 0f)
            {
                Detail(new Vector3(style == 1 ? -width * 0.12f : 0f, roof + setback * 0.5f, 0.4f),
                    new Vector3(width * 0.67f, setback, depth * 0.73f), buildings[style]);
            }
            Detail(new Vector3(width * 0.22f, height + 0.40f, depth * 0.13f),
                new Vector3(width * 0.19f, 0.8f, depth * 0.26f), mullion);

            bool curtainWall = style == 0 || style == 3;
            float band = curtainWall ? width * 0.84f : width * 0.72f;
            for (float y = 3.5f; y < roof - 0.95f; y += 3.1f)
                Detail(new Vector3(0f, y, front - 0.024f),
                    new Vector3(band, curtainWall ? 1.79f : 1.23f, 0.06f), glass);

            // Long mullions subdivide the window bands while keeping the scenery batch small.
            for (int column = -2; column <= 2; column++)
                Detail(new Vector3(column * band / 5f, roof * 0.49f, front - 0.08f),
                    new Vector3(curtainWall ? 0.08f : 0.21f, roof - 0.95f, 0.09f),
                    curtainWall ? mullion : buildings[style]);

            float sideLedge = width * 0.5f + 0.024f;
            for (float y = 3.5f; y < roof - 0.95f; y += 6.2f)
                for (int side = -1; side <= 1; side += 2)
                    Detail(new Vector3(side * sideLedge, y, 0f),
                        new Vector3(0.06f, 1.23f, depth * 0.76f), glass);
        }

        void MakeJunctionCorner(Transform frame, int side, float edge, bool tee)
        {
            BatchBox(new Vector3(side * 12.5f, 0.04f, 3f), new Vector3(9.5f, 0.18f, 6f), concrete);
            BatchBox(new Vector3(side * 25.5f, 0.02f, edge + 5.1f),
                new Vector3(34f, 0.22f, 10.2f), concrete);
            BatchBox(new Vector3(side * 25.5f, 0.12f, edge + 0.18f),
                new Vector3(34f, 0.15f, 0.36f), chrome);
            for (int bollard = 0; bollard < 6; bollard++)
            {
                float x = side * (10f + bollard * 2.1f);
                BatchBox(new Vector3(x, 0.45f, edge + 0.85f), new Vector3(0.12f, 0.65f, 0.12f), mullion);
                BatchBox(new Vector3(x, 0.70f, edge + 0.85f), new Vector3(0.13f, 0.07f, 0.13f), amber);
            }

            float planterX = side * 13.2f;
            float planterZ = edge + 3.85f;
            BatchBox(new Vector3(planterX, 0.29f, planterZ), new Vector3(2.9f, 0.34f, 2.7f), planter);
            BatchBox(new Vector3(planterX, 0.46f, planterZ), new Vector3(2.6f, 0.04f, 2.4f), grass);
            tree.Place(frame, frame.TransformPoint(new Vector3(planterX, 0.47f, planterZ)),
                frame.rotation * Quaternion.Euler(0f, side * 71f, 0f), 0.86f);
            BatchBox(new Vector3(planterX, 0.55f, planterZ - 1.22f), new Vector3(2.8f, 0.10f, 0.47f), timber);

            for (int tower = 0; tower < 3; tower++)
            {
                float x = side * (17.2f + tower * 11.2f);
                float z = edge + 13.4f + tower * 5.2f;
                float height = 12.6f + tower * 4.0f + (tee ? 0f : 3.1f);
                bool masonry = tower != 1;
                float width = 10.1f - tower * 0.55f;
                float front = z - 5.5f;
                FacadeBox(frame, frame.TransformPoint(new Vector3(x, height * 0.5f, z)), frame.rotation,
                    new Vector3(width, height, 11f), masonry ? brickWall : tileWall, 2.45f);
                BatchBox(new Vector3(x, height, z), new Vector3(width + 0.42f, 0.30f, 11.35f), concrete);
                BatchBox(new Vector3(x, height + 0.77f, z + 1.6f), new Vector3(3.9f, 1.3f, 3.8f), mullion);
                BatchBox(new Vector3(x, 1.65f, front - 0.035f), new Vector3(width - 0.84f, 2.88f, 0.12f), warmGlass);
                BatchBox(new Vector3(x, 3.34f, front - 0.62f), new Vector3(width - 0.54f, 0.22f, 1.4f),
                    tower == 0 && tee ? policeBlue : canopyCanvas);
                for (int bay = -2; bay <= 2; bay++)
                    BatchBox(new Vector3(x + bay * 1.48f, 1.65f, front - 0.12f),
                        new Vector3(0.092f, 2.9f, 0.12f), mullion);
                for (float y = 4.75f; y < height - 0.9f; y += 2.62f)
                {
                    BatchBox(new Vector3(x, y - 0.82f, front - 0.13f),
                        new Vector3(width - 0.48f, 0.14f, 0.29f), concrete);
                    for (int bay = -1; bay <= 1; bay++)
                        BatchBox(new Vector3(x + bay * 2.45f, y, front - 0.07f),
                            new Vector3(1.98f, 1.54f, 0.12f), glass);
                    BatchBox(new Vector3(x - side * (width * 0.5f + 0.055f), y, z),
                        new Vector3(0.13f, 1.42f, 8.5f), glass);
                }
            }
        }

        void FlatRoad(float left, float right, float near, float far, float y)
        {
            var mesh = new Mesh {
                vertices = new[] { new Vector3(left, y, near), new Vector3(right, y, near), new Vector3(left, y, far), new Vector3(right, y, far) },
                uv = new[] { new Vector2(left, near) * 0.35f, new Vector2(right, near) * 0.35f,
                    new Vector2(left, far) * 0.35f, new Vector2(right, far) * 0.35f },
                triangles = new[] { 0, 2, 1, 1, 2, 3 }
            };
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            BatchTemporaryMesh(mesh, road, Matrix4x4.identity);
        }

        void FacadeBox(Transform parent, Vector3 center, Quaternion rotation, Vector3 size, Material material, float tile)
        {
            Mesh mesh = Object.Instantiate(boxMesh);
            Vector3[] vertices = mesh.vertices;
            Vector3[] normals = mesh.normals;
            var uv = new Vector2[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 position = Vector3.Scale(vertices[i], size);
                vertices[i] = position;
                Vector3 normal = normals[i];
                uv[i] = Mathf.Abs(normal.x) > 0.8f ? new Vector2(position.z, position.y) / tile
                    : Mathf.Abs(normal.z) > 0.8f ? new Vector2(position.x, position.y) / tile
                    : new Vector2(position.x, position.z) / tile;
            }
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            BatchTemporaryMesh(mesh, material, parent.worldToLocalMatrix * Matrix4x4.TRS(center, rotation, Vector3.one));
        }

        void BatchTemporaryMesh(Mesh mesh, Material material, Matrix4x4 transform)
        {
            SceneryGroup(material).Add(new CombineInstance { mesh = mesh, transform = transform });
            temporarySceneryMeshes.Add(mesh);
        }

        void BatchBox(Vector3 center, Vector3 size, Material material)
            => BatchBox(Matrix4x4.identity, center, size, material);

        void BatchBox(Matrix4x4 frame, Vector3 center, Vector3 size, Material material)
        {
            SceneryGroup(material).Add(new CombineInstance
            {
                mesh = boxMesh,
                transform = frame * Matrix4x4.TRS(center, Quaternion.identity, size)
            });
        }

        List<CombineInstance> SceneryGroup(Material material)
        {
            if (!scenery.TryGetValue(material, out List<CombineInstance> parts))
                scenery.Add(material, parts = new List<CombineInstance>());
            if (parts.Count == 0) pendingMaterials.Add(material);
            return parts;
        }

        void PrepareScenery(Transform chunk)
        {
            chunk.GetComponentsInChildren(false, sectionFilters);
            foreach (MeshFilter part in sectionFilters)
            {
                Material material = part.GetComponent<MeshRenderer>().sharedMaterial;
                SceneryGroup(material).Add(new CombineInstance
                {
                    mesh = part.sharedMesh,
                    transform = chunk.worldToLocalMatrix * part.transform.localToWorldMatrix
                });
                part.gameObject.SetActive(false);
                Object.Destroy(part.gameObject);
            }

            sectionFilters.Clear();
            pendingScenery = chunk;
        }

        void CombineScenery(int limit)
        {
            int end = nextMaterial + Mathf.Min(limit, pendingMaterials.Count - nextMaterial);
            for (; nextMaterial < end; nextMaterial++)
            {
                Material material = pendingMaterials[nextMaterial];
                List<CombineInstance> parts = scenery[material];
                MeshFilter filter = RentScenery(pendingScenery);
                Mesh mesh = filter.sharedMesh;
                mesh.Clear(keepVertexLayout: false);
                int vertexCount = 0;
                foreach (CombineInstance part in parts) vertexCount += part.mesh.vertexCount;
                mesh.indexFormat = vertexCount > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                mesh.CombineMeshes(parts.ToArray());
                parts.Clear();
                filter.GetComponent<MeshRenderer>().sharedMaterial = material;
                filter.gameObject.SetActive(true);
            }
            if (nextMaterial == pendingMaterials.Count) ClearPendingScenery();
            else DeferredSceneryFrames++;
        }

        void ClearPendingScenery()
        {
            foreach (Material material in pendingMaterials) scenery[material].Clear();
            pendingMaterials.Clear();
            foreach (Mesh mesh in temporarySceneryMeshes) Object.Destroy(mesh);
            temporarySceneryMeshes.Clear();
            pendingScenery = null;
            nextMaterial = 0;
        }

        MeshFilter RentScenery(Transform parent)
        {
            if (!spareScenery.TryPop(out MeshFilter filter))
            {
                var batch = new GameObject("Street geometry", typeof(MeshFilter), typeof(MeshRenderer));
                filter = batch.GetComponent<MeshFilter>();
                filter.sharedMesh = new Mesh { name = "Highway scenery" };
            }
            else SceneryReuses++;

            filter.transform.SetParent(parent, false);
            return filter;
        }

        internal void DisposeScenery()
        {
            ClearPendingScenery();
            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
                if (filter.sharedMesh != null && filter.sharedMesh.name == "Highway scenery")
                    Object.Destroy(filter.sharedMesh);
        }

        void Strip(float start, float left, float right, float height, Material material)
        {
            const int sections = 15;
            var vertices = new Vector3[(sections + 1) * 2];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[sections * 6];
            for (int i = 0; i <= sections; i++)
            {
                float distance = start + i * HighwayRoute.ChunkLength / sections;
                vertices[i * 2] = route.Point(distance, left, height);
                vertices[i * 2 + 1] = route.Point(distance, right, height);
                uv[i * 2] = new Vector2(left * 0.35f, distance * 0.35f);
                uv[i * 2 + 1] = new Vector2(right * 0.35f, distance * 0.35f);
                if (i == sections) break;
                int v = i * 2;
                int t = i * 6;
                triangles[t] = v; triangles[t + 1] = v + 2; triangles[t + 2] = v + 1;
                triangles[t + 3] = v + 1; triangles[t + 4] = v + 2; triangles[t + 5] = v + 3;
            }

            var mesh = new Mesh { vertices = vertices, triangles = triangles, uv = uv };
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            BatchTemporaryMesh(mesh, material, Matrix4x4.identity);
        }

        void PlaceBox(Transform parent, float distance, float lane, float y, Vector3 scale, Material material)
        {
            SceneryGroup(material).Add(new CombineInstance
            {
                mesh = boxMesh,
                transform = parent.worldToLocalMatrix * Matrix4x4.TRS(route.Point(distance, lane, y), route.Rotation(distance), scale)
            });
        }

        public static Transform Shape(Transform parent, PrimitiveType type, Vector3 position, Vector3 size, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            Object.Destroy(go.GetComponent<Collider>());
            Transform t = go.transform;
            t.SetParent(parent, false);
            t.localPosition = position;
            t.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = material;
            return t;
        }

        public Transform ChaseCar()
        {
            TrafficFleet.Vehicle sedan = fleet.Rent(TrafficFleet.PoliceKind);
            if (sedan == null) return Car(true);
            Transform frame = sedan.View;
            // Flashing lenses sit on the roof bar; the cartoon cruiser's roof height comes from its fitted size.
            float roof = HighwayStyle.Ready ? sedan.Size.y + 0.02f : 1.74f;
            Shape(frame, PrimitiveType.Cube, new Vector3(-0.26f, roof, 0.06f),
                new Vector3(0.40f, 0.11f, 0.27f), policeBlue).name = "Blue beacon";
            Shape(frame, PrimitiveType.Cube, new Vector3(0.26f, roof, 0.06f),
                new Vector3(0.40f, 0.11f, 0.27f), policeRed).name = "Red beacon";
            return frame;
        }

        public Transform Car(bool police)
        {
            var car = new GameObject(police ? "Police interceptor" : "Traffic car");
            Transform frame = car.transform;
            frame.SetParent(root, false);
            Material body = police ? traffic[3] : traffic[random.Next(traffic.Length)];
            Shape(frame, PrimitiveType.Sphere, new Vector3(0, 0.65f, 0), new Vector3(2.12f, 1.11f, 4.55f), body);
            Shape(frame, PrimitiveType.Cube, new Vector3(0, 0.48f, 0), new Vector3(1.80f, 0.43f, 3.34f), body);
            Shape(frame, PrimitiveType.Sphere, new Vector3(0, 1.13f, -0.15f), new Vector3(1.73f, 0.93f, 2.35f), glass);
            Shape(frame, PrimitiveType.Sphere, new Vector3(0, 1.51f, -0.16f), new Vector3(1.53f, 0.24f, 1.57f), body);
            for (int side = -1; side <= 1; side += 2)
            {
                for (int axle = -1; axle <= 1; axle += 2)
                {
                    Transform wheel = Shape(frame, PrimitiveType.Cylinder, new Vector3(side * 0.87f, 0.39f, axle * 1.35f),
                        new Vector3(0.77f, 0.16f, 0.77f), rubber);
                    wheel.localRotation = Quaternion.Euler(0, 0, 90);
                    Transform hub = Shape(frame, PrimitiveType.Cylinder, new Vector3(side * 1.035f, 0.39f, axle * 1.35f),
                        new Vector3(0.45f, 0.024f, 0.45f), chrome);
                    hub.localRotation = wheel.localRotation;
                }
                Shape(frame, PrimitiveType.Sphere, new Vector3(side * 0.64f, 0.76f, 1.75f), new Vector3(0.43f, 0.22f, 0.48f), white);
                Shape(frame, PrimitiveType.Sphere, new Vector3(side * 0.65f, 0.70f, -1.74f), new Vector3(0.38f, 0.19f, 0.38f), policeRed);
            }
            Shape(frame, PrimitiveType.Cube, new Vector3(0f, 0.52f, -2.15f), new Vector3(1.54f, 0.16f, 0.22f), rubber);
            Shape(frame, PrimitiveType.Cube, new Vector3(0f, 0.66f, -2.21f), new Vector3(0.37f, 0.15f, 0.035f), white);
            if (police)
            {
                for (int side = -1; side <= 1; side += 2)
                    Shape(frame, PrimitiveType.Sphere, new Vector3(side * 0.96f, 0.71f, 0), new Vector3(0.16f, 0.48f, 2.08f), white);
                Shape(frame, PrimitiveType.Cube, new Vector3(0, 1.57f, -0.18f), new Vector3(1.05f, 0.15f, 0.28f), white);
                Shape(frame, PrimitiveType.Cube, new Vector3(-0.28f, 1.66f, -0.18f), new Vector3(0.47f, 0.16f, 0.28f), policeBlue).name = "Blue beacon";
                Shape(frame, PrimitiveType.Cube, new Vector3(0.28f, 1.66f, -0.18f), new Vector3(0.47f, 0.16f, 0.28f), policeRed).name = "Red beacon";
            }
            return frame;
        }

        internal void Release(Item item)
        {
            if (item.Vehicle != null)
                fleet.Return(item.Vehicle);
            else if (item.Kind == Hazard.Vehicle)
                Object.Destroy(item.View.gameObject);
            else
            {
                item.View.gameObject.SetActive(false);
                ViewPool(item.Kind, Mathf.RoundToInt(item.Lane / HighwayRoute.LaneWidth)).Push(item.View);
            }

            item.Vehicle = null;
            item.View = null;
            spareItems.Push(item);
        }

        Stack<Transform> ViewPool(Hazard type, int lane)
        {
            var key = (type, type == Hazard.Sign ? lane : 0);
            if (!spareViews.TryGetValue(key, out Stack<Transform> views))
                spareViews.Add(key, views = new Stack<Transform>());
            return views;
        }

        public void Spawn(Hazard type, float distance, int lane, float speed = 0f)
        {
            Transform view;
            TrafficFleet.Vehicle vehicle = null;
            if (type == Hazard.Vehicle)
            {
                int available = distance < 180f ? 4 : TrafficFleet.RoadVehicleCount;
                vehicle = fleet.Rent(random.Next(available));
                view = vehicle == null ? Car(false) : vehicle.View;
            }
            else if (!ViewPool(type, lane).TryPop(out view))
            {
                view = new GameObject(type.ToString()).transform;
                view.SetParent(root, false);
                if (type == Hazard.Barrier)
                {
                    Shape(view, PrimitiveType.Cube, Vector3.up * 0.36f, new Vector3(2.25f, 0.62f, 0.36f), amber);
                    for (int i = -2; i <= 2; i++)
                        Shape(view, PrimitiveType.Cube, new Vector3(i * 0.43f, 0.36f, -0.187f), new Vector3(0.20f, 0.57f, 0.02f), white);
                }
                if (type == Hazard.Sign)
                {
                    float laneOffset = lane * HighwayRoute.LaneWidth;
                    Shape(view, PrimitiveType.Cube, Vector3.up * 1.56f, new Vector3(2.45f, 0.69f, 0.68f), amber);
                    Shape(view, PrimitiveType.Cube, new Vector3(0, 2.54f, 0), new Vector3(0.12f, 1.4f, 0.15f), chrome);
                    Shape(view, PrimitiveType.Cube, new Vector3(-laneOffset, 3.3f, 0), new Vector3(10.4f, 0.18f, 0.25f), chrome);
                    for (int side = -1; side <= 1; side += 2)
                        Shape(view, PrimitiveType.Cube, new Vector3(side * 5.12f - laneOffset, 1.66f, 0),
                            new Vector3(0.16f, 3.3f, 0.23f), chrome);
                }
                if (type >= Hazard.Cash) MakePickup(view, type);
                else MakeRoadHazard(view, type);
            }

            if (!spareItems.TryPop(out Item item)) item = new Item();
            item.View = view;
            item.Distance = item.StartDistance = distance;
            item.Lane = lane * HighwayRoute.LaneWidth;
            item.Speed = 0f;
            item.CruiseSpeed = speed;
            item.Kind = type;
            item.Vehicle = vehicle;
            item.Used = item.Hit = item.Pulling = false;
            item.PullPosition = Vector3.zero;
            item.Drop = 0f;
            UpdateView(item);
            view.gameObject.SetActive(true);
            Items.Add(item);
        }

        void MakeRoadHazard(Transform view, Hazard type)
        {
            switch (type)
            {
                case Hazard.Cones:
                    for (int cone = -1; cone <= 1; cone++)
                    {
                        float x = cone * 0.65f;
                        Shape(view, PrimitiveType.Cube, new Vector3(x, 0.025f, 0f), new Vector3(0.37f, 0.05f, 0.37f), rubber);
                        Shape(view, PrimitiveType.Cylinder, new Vector3(x, 0.185f, 0f), new Vector3(0.23f, 0.17f, 0.23f), amber);
                        Shape(view, PrimitiveType.Cylinder, new Vector3(x, 0.355f, 0f), new Vector3(0.16f, 0.056f, 0.16f), white);
                        Shape(view, PrimitiveType.Cylinder, new Vector3(x, 0.455f, 0f), new Vector3(0.11f, 0.05f, 0.11f), amber);
                    }
                    break;
                case Hazard.Pothole:
                    Shape(view, PrimitiveType.Sphere, new Vector3(0f, 0.012f, 0f), new Vector3(1.88f, 0.019f, 1.7f), concrete);
                    Shape(view, PrimitiveType.Sphere, new Vector3(-0.12f, 0.022f, 0.09f), new Vector3(1.6f, 0.014f, 1.26f), rubber);
                    Shape(view, PrimitiveType.Sphere, new Vector3(0.49f, 0.018f, -0.26f), new Vector3(0.92f, 0.016f, 0.84f), rubber);
                    break;
                case Hazard.Divider:
                    Shape(view, PrimitiveType.Cube, new Vector3(0f, 0.18f, 0f), new Vector3(2.3f, 0.36f, 1.3f), concrete);
                    Shape(view, PrimitiveType.Cube, new Vector3(0f, 0.50f, 0f), new Vector3(1.98f, 0.42f, 0.73f), concrete);
                    for (int stripe = -1; stripe <= 1; stripe++)
                        Shape(view, PrimitiveType.Cube, new Vector3(stripe * 0.55f, 0.57f, -0.371f), new Vector3(0.32f, 0.19f, 0.025f), amber);
                    break;
                case Hazard.Construction:
                    Shape(view, PrimitiveType.Cube, new Vector3(0f, 0.28f, 0.2f), new Vector3(2.2f, 0.55f, 1.8f), amber);
                    Shape(view, PrimitiveType.Cube, new Vector3(0f, 0.59f, -0.55f), new Vector3(2.18f, 0.36f, 0.18f), white);
                    for (int stripe = -2; stripe <= 2; stripe++)
                        Shape(view, PrimitiveType.Cube, new Vector3(stripe * 0.41f, 0.59f, -0.649f), new Vector3(0.21f, 0.30f, 0.025f), rubber);
                    for (int side = -1; side <= 1; side += 2)
                        Shape(view, PrimitiveType.Sphere, new Vector3(side * 0.85f, 0.88f, -0.55f), Vector3.one * 0.19f, signals[1]);
                    break;
            }
        }

        void MakePickup(Transform view, Hazard kind)
        {
            switch (kind)
            {
                case Hazard.Cash:
                    CashStack(view, Vector3.zero, 1.25f);
                    break;
                case Hazard.Star:
                    var star = new GameObject("Embossed star", typeof(MeshFilter), typeof(MeshRenderer));
                    star.transform.SetParent(view, false);
                    star.GetComponent<MeshFilter>().sharedMesh = pickupStar ??= BuildStar();
                    star.GetComponent<MeshRenderer>().sharedMaterial = amber;
                    break;
                case Hazard.Gift:
                    Shape(view, PrimitiveType.Cube, new Vector3(0f, -0.065f, 0f), new Vector3(0.47f, 0.39f, 0.47f), policeRed);
                    Shape(view, PrimitiveType.Cube, new Vector3(0f, 0.155f, 0f), new Vector3(0.52f, 0.13f, 0.52f), traffic[0]);
                    Shape(view, PrimitiveType.Cube, Vector3.up * 0.015f, new Vector3(0.11f, 0.47f, 0.529f), amber);
                    Shape(view, PrimitiveType.Cube, Vector3.up * 0.015f, new Vector3(0.529f, 0.47f, 0.11f), amber);
                    for (int side = -1; side <= 1; side += 2)
                        Shape(view, PrimitiveType.Sphere, new Vector3(side * 0.104f, 0.27f, 0f),
                            new Vector3(0.24f, 0.10f, 0.11f), amber).localRotation = Quaternion.Euler(0f, 0f, side * 31f);
                    break;
                case Hazard.Sneakers:
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Vector3 foot = new(side * 0.127f, side * 0.038f, 0f);
                        Shape(view, PrimitiveType.Sphere, foot - Vector3.up * 0.08f, new Vector3(0.21f, 0.09f, 0.48f), white);
                        Shape(view, PrimitiveType.Sphere, foot, new Vector3(0.20f, 0.16f, 0.46f), policeRed);
                        Shape(view, PrimitiveType.Sphere, foot + new Vector3(0f, 0.064f, -0.093f),
                            new Vector3(0.19f, 0.21f, 0.23f), policeRed);
                        for (int lace = 0; lace < 3; lace++)
                            Shape(view, PrimitiveType.Cube, foot + new Vector3(0f, 0.083f, 0.013f + lace * 0.04f),
                                new Vector3(0.122f, 0.015f, 0.021f), white);
                    }
                    break;
                case Hazard.Jetpack:
                    Shape(view, PrimitiveType.Cube, Vector3.zero, new Vector3(0.22f, 0.38f, 0.20f), glass);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float x = side * 0.17f;
                        Shape(view, PrimitiveType.Capsule, new Vector3(x, 0.015f, 0f),
                            new Vector3(0.20f, 0.27f, 0.20f), chrome);
                        Shape(view, PrimitiveType.Cylinder, new Vector3(x, -0.19f, 0f),
                            new Vector3(0.22f, 0.055f, 0.22f), glass);
                        Shape(view, PrimitiveType.Sphere, new Vector3(x, -0.27f, 0f),
                            new Vector3(0.116f, 0.18f, 0.116f), policeBlue);
                    }
                    break;
                case Hazard.Magnet:
                    for (int joint = 0; joint <= 8; joint++)
                    {
                        float angle = Mathf.Lerp(Mathf.PI, 2f * Mathf.PI, joint / 8f);
                        Shape(view, PrimitiveType.Sphere, new Vector3(0.19f * Mathf.Cos(angle), 0.19f * Mathf.Sin(angle), 0f),
                            new Vector3(0.155f, 0.155f, 0.16f), policeRed);
                    }
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Shape(view, PrimitiveType.Cube, new Vector3(side * 0.19f, 0.074f, 0f),
                            new Vector3(0.153f, 0.16f, 0.16f), policeRed);
                        Shape(view, PrimitiveType.Cube, new Vector3(side * 0.19f, 0.192f, 0f),
                            new Vector3(0.16f, 0.097f, 0.166f), chrome);
                    }
                    break;
            }
        }

        // A bundle of banknotes with a paper band: the game's currency, also used for props in the van and bank.
        internal Transform CashStack(Transform parent, Vector3 position, float scale)
        {
            var stack = new GameObject("Cash stack").transform;
            stack.SetParent(parent, false);
            stack.localPosition = position;
            stack.localScale = Vector3.one * scale;
            Shape(stack, PrimitiveType.Cube, Vector3.zero, new Vector3(0.46f, 0.13f, 0.24f), CashPaper());
            Shape(stack, PrimitiveType.Cube, new Vector3(0f, 0.068f, 0f), new Vector3(0.40f, 0.012f, 0.19f), CashFace());
            Shape(stack, PrimitiveType.Cube, Vector3.zero, new Vector3(0.10f, 0.14f, 0.25f), CashBand());
            return stack;
        }

        Material cashPaper, cashFace, cashBand;

        Material CashPaper()
        {
            if (cashPaper != null) return cashPaper;
            cashPaper = Paint(HighwayStyle.Ready ? HighwayStyle.Toon : amber.shader, new Color32(104, 186, 96, 255), null, 0.4f);
            return HighwayStyle.Outline(cashPaper, 0.3f);
        }

        Material CashFace() => cashFace ??= Paint(HighwayStyle.Ready ? HighwayStyle.Toon : amber.shader, new Color32(176, 226, 158, 255), null, 0.3f);

        Material CashBand()
        {
            if (cashBand != null) return cashBand;
            cashBand = Paint(HighwayStyle.Ready ? HighwayStyle.Toon : amber.shader, new Color32(255, 206, 32, 255), null, 0.6f, true);
            cashBand.SetColor("_EmissionColor", new Color(0.32f, 0.2f, 0.0f, 1f));
            return HighwayStyle.Outline(cashBand, 0.3f);
        }

        internal static Mesh BuildStar()
        {
            const int points = 10;
            var vertices = new Vector3[22];
            var triangles = new int[points * 12];
            for (int i = 0; i < points; i++)
            {
                float angle = Mathf.PI * 0.5f + Mathf.PI * 2f * i / points;
                float radius = i % 2 == 0 ? 0.285f : 0.135f;
                var point = new Vector3(radius * Mathf.Cos(angle), radius * Mathf.Sin(angle), -0.045f);
                vertices[i] = point;
                vertices[i + points] = point + Vector3.forward * 0.09f;
                int next = (i + 1) % points;
                int offset = i * 12;
                triangles[offset] = 20; triangles[offset + 1] = next; triangles[offset + 2] = i;
                triangles[offset + 3] = 21; triangles[offset + 4] = i + points; triangles[offset + 5] = next + points;
                triangles[offset + 6] = i; triangles[offset + 7] = next; triangles[offset + 8] = i + points;
                triangles[offset + 9] = next; triangles[offset + 10] = next + points; triangles[offset + 11] = i + points;
            }
            vertices[20] = Vector3.back * 0.082f;
            vertices[21] = Vector3.forward * 0.082f;
            var mesh = new Mesh { name = "Pickup star", vertices = vertices, triangles = triangles };
            mesh.RecalculateNormals();
            return mesh;
        }

        internal Vector3 PickupPosition(Item item, float flightHeight)
        {
            float altitude = item.Kind == Hazard.Cash ? flightHeight : 0f;
            float height = 0.9f + Mathf.Sin(Time.time * 5f + item.Distance) * 0.15f + altitude;
            return item.Pulling ? item.PullPosition : route.Point(item.Distance, item.Lane, height + item.Drop);
        }

        internal void UpdateView(Item item, float flightHeight = 0f)
        {
            Quaternion rotation = item.Collectible ? Quaternion.Euler(8f, Time.time * 100f, 4f) : route.Rotation(item.Distance);
            Vector3 point = item.Collectible ? PickupPosition(item, flightHeight) : route.Point(item.Distance, item.Lane);
            item.View.SetPositionAndRotation(point, rotation);
        }
    }
}

