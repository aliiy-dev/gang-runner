using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace HighwayHeat
{
    public sealed partial class HighwayGame : MonoBehaviour
    {
        [SerializeField] Shader litShader;

        public enum RunPower { None, Magnet, Jetpack, Sneakers }
        public enum Page { Home, Characters, Store, Settings, Run, Pause, Result, Missions, Daily, Scores, Checkout, Continue, Lobby, Versus, VersusResult }
        public Page CurrentPage { get; private set; }
        public string[] Runners { get; } = new[] { "Rook", "Jade" };
        public readonly int[] OutfitPrices = { 0, 120 };
        // Shop: upgradable power-ups (same order as RunPower after None), skateboard decks and the board stock.
        public static readonly string[] PowerNames = { "Cash Magnet", "Jetpack", "Super Sneakers" };
        static readonly float[] PowerBaseSeconds = { 10f, 11f, 12f };
        public static readonly int[] LevelPrices = { 100, 200, 400, 800, 1600 };
        public static readonly string[] BoardNames = { "Street", "Flame", "Neon", "Gold" };
        public static readonly int[] BoardPrices = { 0, 250, 600, 1200 };
        static readonly Color32[] BoardDecks = { new(236, 58, 196, 255), new(255, 92, 28, 255), new(32, 226, 200, 255), new(255, 200, 36, 255) };
        static readonly Color32[] BoardWheels = { new(255, 214, 40, 255), new(255, 226, 60, 255), new(176, 76, 255, 255), new(34, 32, 42, 255) };
        public const int BoardPrice = 120;
        // Ads: continue after a crash (once per run), a permanent banner and up to three "watch for cash" a day.
        public const int DailyAds = 3, AdCashReward = 100;
        public const bool AdsEnabled = false;
        const float ContinueSeconds = 6f;
        public int DailyAdsLeft => profile.adDay == PlayerProfile.Today ? DailyAds - profile.adsToday : DailyAds;
        public float ContinueLeft => continueLeft;
        public bool AdShowing { get; private set; }
        float continueLeft;
        bool revived;
        // Cash packs for real money. TEST MODE ONLY: no payment provider is connected and nothing is charged.
        public static readonly int[] CashPacks = { 1000, 5000, 15000, 50000 };
        public static readonly string[] CashPackNames = { "Cash stack", "Duffel bag", "Getaway van", "Bank vault" };
        public static readonly string[] CashPackPrices = { "9 900 so'm", "39 900 so'm", "99 900 so'm", "249 000 so'm" };
        public enum Checkout { Review, Processing, Approved }
        public int CheckoutPack { get; private set; }
        public Checkout CheckoutState { get; private set; }
        float checkoutTimer;
        public int Wallet { get; private set; }
        public int Best { get; private set; }
        public int Runner { get; private set; }
        public int PreviewRunner { get; private set; }
        public bool PreviewBack { get; private set; }
        public bool SettingsFromPause { get; private set; }
        public int ShopTab { get; private set; }
        public int Boards => profile.boards;
        public int BoardDesign => profile.boardDesign;
        public bool HasBoardDesign(int design) => (profile.boardDesigns & (1 << design)) != 0;
        public static Color BoardColor(int design) => BoardDecks[design];
        public int PowerLevel(int power) => profile.powerLevels[power];
        public float PowerSeconds(int power) => PowerBaseSeconds[power] + 2f * PowerLevel(power);
        public int Cash { get; private set; }
        public int Stars { get; private set; }
        public int RunStars { get; private set; }
        public int GiftCoins { get; private set; }
        public int RunScore => Distance + 15 * (Cash + GiftCoins) + 75 * RunStars;
        public int BestScore { get; private set; }
        public string PickupMessage { get; private set; }
        internal float GiftNoticeLeft => giftNotice ? pickupNotice : 0f;
        internal const float GiftNoticeDuration = 2.6f;
        public RunPower ActivePower { get; private set; }
        public string ActivePowerName => ActivePower == RunPower.None ? "" : PowerNames[(int)ActivePower - 1];
        public int Distance => Mathf.Max(0, Mathf.FloorToInt(distance));
        public float SfxVolume => profile.sfxVolume;
        public float MusicVolume => profile.musicVolume;
        public float SwipeSensitivity => profile.swipeSensitivity;
        public string GraphicsQuality => QualitySettings.names[QualitySettings.GetQualityLevel()];
        public long TotalDistance => profile.totalDistance;
        public int Gifts => profile.gifts;
        public bool DailyAvailable => profile.DailyAvailable(PlayerProfile.Today);
        public int DailyReward => profile.DailyReward(PlayerProfile.Today);
        public int DailyStreak => profile.dailyStreak;
        public int PersonalScore(int index) => profile.scores[index];
        public const int ScoreCount = PlayerProfile.ScoreSlots;
        public const int MissionCount = 3;

        PlayerProfile profile;
        public bool ReducedMotion { get; private set; }
        public bool Music { get; private set; }
        public float PowerLeft { get; private set; }
        public float Heat => Mathf.InverseLerp(21f, 3f, gap);
        // Opening cutscene: the runner leaves the bank, the van drives off leaking cash, the police swing in.
        public bool Intro => CurrentPage == Page.Run && introTime < IntroSeconds;
        public string IntroPrompt => !Intro ? "" : introTime >= SirenAt ? "COPS!  RUN!" : introTime >= 1.6f ? "THE VAN LEFT YOU BEHIND!" : "";
        const float IntroSeconds = 4.6f, SirenAt = 2.9f, PoliceArrive = 3.05f, PoliceArrived = 4.0f;
        // Where the runner stands in the bank on the home screen, where the intro run stops, and where the police stop.
        const float HomeSpot = -9.9f, IntroStop = 3f, PoliceStop = -2.6f;
        float introTime, launch;
        int introShot = -1;
        bool PoliceOn => CurrentPage == Page.Run && introTime >= PoliceArrive;
        // Menus before a run: the runner waits in the bank lobby.
        bool AtBank => CurrentPage != Page.Run && introTime <= 0f;
        float JunctionDistance => route.NextJunction - distance;
        public bool ChoosingRoute => JunctionDistance <= 49f && JunctionDistance > 11f;
        public bool JunctionIsT => route.NextIsT;
        public int RouteChoice => routeChoice;
        public bool PursuitAlert => !Intro && distance > PursuitStart && distance < 40f;

        const float PursuitStart = 16f;
        const float ChaseRevealEnd = 32f;
        public bool CanBoard => CurrentPage == Page.Run && !Intro && !Riding && !Crashing && Boards > 0;

        readonly HighwayRoute route = new();
        HighwayWorld world;
        int routeChoice, rowNumber;
        float pickupNotice;
        bool giftNotice;
        Transform powerVisual, sneakerVisual;
        PickupBurst pickupBurst;
        AudioSource jetpackAudio;
        RunnerAvatar avatar;
        RunnerMotion motion;
        HighwayMenus menus;
        Transform police;
        Transform leftDoor, rightDoor;
        bool tookHaul;
        int runFootfalls;
        Transform bank;
        Transform redBeacon, blueBeacon;
        Camera cameraView;
        Light previewLight;
        AudioSource effects, soundtrack, pursuitAudio, streetAudio;
        AudioClip menuTheme, chaseTheme;
        AudioClip cashCount, jump, skid, hurt, start, click, landing, vehicleImpact, rewardCue, powerCue;
        AudioClip[] steps;
        int footIndex;
        float distance, speed, nextRow, gap, cooldown, accumulator, policeOffset;
        // Crash: the run freezes against the obstacle while the runner is knocked down and the police close in.
        float crashTime, stumbleTime, shake;
        const float CrashSeconds = 1.35f, StumbleSeconds = 0.45f;
        public bool Crashing => crashTime > 0f;
        // Opening: the crew's white van races off with its back doors open, leaking cash for the runner to grab.
        TrafficFleet.Vehicle getaway;
        Transform vanDoorLeft, vanDoorRight;
        float vanDistance, vanSpeed, vanLane, vanSpill;
        const float GetawayEnd = 80f, VanParked = -1.4f;
        bool vanGone;
        int vanCoins;
        readonly System.Collections.Generic.Queue<(float distance, int lane)> vanRows = new();
        // Motorcycle: bought in the shop, switched on with a double tap; faster, flips on jumps, rides over one crash.
        Transform boardVisual;
        Transform[] bikeWheels;
        Material boardDeck, boardWheel;
        AudioSource bikeAudio;
        float lastTap = -1f, bikeLean, flightTilt;
        const float BikeBoost = 1.35f, BikeJump = 2.1f;
        Vector2 lastTapPosition;
        public float BoardLeft { get; private set; }
        public bool Riding => BoardLeft > 0f;
        const float BoardSeconds = 30f;
        bool smoke, stress, benchmark, sustainedBenchmark;
        const float BenchmarkSeconds = 70f;
        const float SustainedBenchmarkSeconds = 180f;
        int benchmarkLane;
        float benchmarkStreamMs, benchmarkUpdateMs;
        readonly System.Collections.Generic.Queue<(float distance, int lane)> stressRows = new();
        int safeLane, owned;
        bool trafficRowsValid;
        int generatedRows, obstacleHits;
        Vector2 touchStart;
        int touchFinger;
        bool touching;
        System.Random random;

        void Awake()
        {
            string[] args = Environment.GetCommandLineArgs();
            stress = Array.IndexOf(args, "-highway-stress") >= 0;
            benchmark = Array.IndexOf(args, "-highway-benchmark") >= 0;
            sustainedBenchmark = Array.IndexOf(args, "-highway-benchmark-long") >= 0;
#if UNITY_ANDROID && !UNITY_EDITOR
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var intent = activity.Call<AndroidJavaObject>("getIntent"))
            {
                benchmark |= intent.Call<bool>("getBooleanExtra", "highway_benchmark", false);
                sustainedBenchmark |= intent.Call<bool>("getBooleanExtra", "highway_benchmark_long", false);
            }
#endif
            benchmark |= sustainedBenchmark;
            versusSmoke = Array.IndexOf(args, "-highway-versus-smoke") >= 0;
            smoke = stress || benchmark || versusSmoke || Array.IndexOf(args, "-highway-smoke") >= 0;
            profile = PlayerProfile.Load(PlayerProfile.SaveKey, migrate: true);
            Wallet = profile.wallet;
            Best = profile.bestDistance;
            Stars = profile.stars;
            BestScore = profile.bestScore;
            owned = profile.outfits;
            Runner = profile.runner;
            ReducedMotion = profile.reducedMotion;
            Music = profile.music;
            if (profile.quality >= 0) QualitySettings.SetQualityLevel(profile.quality, true);
            QualitySettings.vSyncCount = 0;
#if UNITY_WEBGL && !UNITY_EDITOR
            // In the browser, frames follow the page's requestAnimationFrame (the display refresh rate).
            Application.targetFrameRate = -1;
#else
            Application.targetFrameRate = 60;
#endif

            litShader = HighwayStyle.Load(litShader);
            HighwayStyle.InstallCurve(() => CurrentPage != Page.Characters);
            CreateLighting();
            world = new HighwayWorld(transform, litShader, route);
            avatar = new RunnerAvatar(transform, litShader);
            avatar.Outfit(Runner);
            police = world.ChaseCar();
            redBeacon = police.Find("Red beacon");
            blueBeacon = police.Find("Blue beacon");
            BuildBank();
            BuildGetaway();
            BuildBoard();
            Material glow = HighwayWorld.Paint(litShader, new Color32(37, 176, 255, 255), null, 0.55f, true);
            powerVisual = new GameObject("Jetpack exhaust").transform;
            powerVisual.SetParent(avatar.Root, false);
            for (int side = -1; side <= 1; side += 2)
                HighwayWorld.Shape(powerVisual, PrimitiveType.Sphere, new Vector3(side * 0.15f, 0.76f, -0.32f),
                    new Vector3(0.12f, 0.53f, 0.14f), glow);
            powerVisual.gameObject.SetActive(false);
            sneakerVisual = new GameObject("Sneaker glow").transform;
            sneakerVisual.SetParent(avatar.Root, false);
            for (int side = -1; side <= 1; side += 2)
                HighwayWorld.Shape(sneakerVisual, PrimitiveType.Sphere, new Vector3(side * 0.15f, 0.07f, 0.04f),
                    new Vector3(0.24f, 0.12f, 0.38f), glow);
            sneakerVisual.gameObject.SetActive(false);
            pickupBurst = new PickupBurst(transform, litShader);
            effects = gameObject.AddComponent<AudioSource>();
            soundtrack = gameObject.AddComponent<AudioSource>();
            // Menu and chase music: "Sneaky Snitch" and "Run Amok" by Kevin MacLeod (incompetech.com), CC BY 4.0.
            menuTheme = Clip("menu-theme");
            chaseTheme = Clip("chase-theme");
            soundtrack.clip = menuTheme;
            soundtrack.loop = true;
            pursuitAudio = police.gameObject.AddComponent<AudioSource>();
            pursuitAudio.clip = Clip("pursuit");
            pursuitAudio.loop = true;
            pursuitAudio.playOnAwake = false;
            pursuitAudio.spatialBlend = 0.85f;
            pursuitAudio.minDistance = 6f;
            pursuitAudio.maxDistance = 44f;
            pursuitAudio.dopplerLevel = 0.2f;
            streetAudio = gameObject.AddComponent<AudioSource>();
            streetAudio.clip = Clip("city-street");
            streetAudio.loop = true;
            streetAudio.playOnAwake = false;
            jetpackAudio = gameObject.AddComponent<AudioSource>();
            jetpackAudio.clip = Clip("jetpack");
            jetpackAudio.loop = true;
            cashFlicks = new[] { Clip("cash-flick-1"), Clip("cash-flick-2"), Clip("cash-flick-3") };
            cashCount = Clip("cash-count");
            jump = Clip("jump");
            skid = Clip("skid");
            hurt = Clip("hurt");
            start = Clip("explosion");
            click = Clip("switch");
            landing = Clip("landing");
            vehicleImpact = Clip("impact-metal");
            rewardCue = Clip("reward");
            powerCue = Clip("power-cue");
            steps = new[] { Clip("step01"), Clip("step02"), Clip("step03") };
            ApplyAudio();
            menus = new HighwayMenus(this);
            ResetRun();
            Show(Page.Home);
            if (versusSmoke) StartCoroutine(VersusSmokeTest());
            else if (benchmark) StartCoroutine(RenderedBenchmark());
            else if (stress) StartCoroutine(StressTest());
            else if (smoke) StartCoroutine(SmokeTest());
        }

        static AudioClip Clip(string id) => Resources.Load<AudioClip>("Audio/" + id);

        // Cash: real banknotes (CC0 recordings). Each stack picked up is one note flicked, rotating between three
        // takes so a row of stacks sounds like money being counted; purchases and rewards play a full count.
        AudioClip[] cashFlicks;
        int flickIndex;

        void CashFlick(float volume)
        {
            Sound(cashFlicks[flickIndex], volume);
            flickIndex = (flickIndex + 1) % cashFlicks.Length;
        }
        void Sound(AudioClip clip, float volume = 1f)
        {
            if (!stress && SfxVolume > 0f && clip != null) effects.PlayOneShot(clip, volume);
        }

        void Footstep(float volume)
        {
            Sound(steps[footIndex], volume);
            footIndex = (footIndex + 1) % steps.Length;
        }

        void CreateLighting()
        {
            // Bright midday cartoon look: saturated blue sky, warm sun, cool lilac shade.
            bool cartoon = HighwayStyle.Ready;
            var sky = cartoon ? new Color32(176, 226, 255, 255) : new Color32(164, 197, 225, 255);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = cartoon ? new Color32(196, 222, 255, 255) : new Color32(180, 210, 247, 255);
            RenderSettings.ambientEquatorColor = cartoon ? new Color32(205, 205, 228, 255) : new Color32(173, 172, 189, 255);
            RenderSettings.ambientGroundColor = cartoon ? new Color32(150, 140, 170, 255) : new Color32(111, 104, 122, 255);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = sky;
            RenderSettings.fogStartDistance = cartoon ? 60f : 52f;
            RenderSettings.fogEndDistance = cartoon ? 150f : 148f;
            var sun = new GameObject("Midday sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = cartoon ? 1.2f : 1.7f;
            sun.color = cartoon ? new Color32(255, 246, 228, 255) : new Color32(255, 224, 185, 255);
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = cartoon ? 0.85f : 0.72f;
            sun.transform.rotation = cartoon ? Quaternion.Euler(52f, 150f, 0f) : Quaternion.Euler(38f, 145f, 0f);
            RenderSettings.sun = sun;

            cameraView = new GameObject("Chase camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
            cameraView.clearFlags = CameraClearFlags.SolidColor;
            Shader cartoonSky = cartoon ? Resources.Load<Shader>("Art/HighwayCartoonSky") : null;
            Shader skyShader = Resources.Load<Shader>("Art/HighwaySky");
            Texture2D panorama = Resources.Load<Texture2D>("Art/CitySky");
            if (cartoonSky != null && cartoonSky.isSupported)
            {
                RenderSettings.skybox = new Material(cartoonSky);
                cameraView.clearFlags = CameraClearFlags.Skybox;
            }
            else if (skyShader != null && panorama != null)
            {
                var skybox = new Material(skyShader);
                skybox.SetTexture("_MainTex", panorama);
                skybox.SetFloat("_Exposure", 0.78f);
                skybox.SetFloat("_Rotation", 0.29f);
                RenderSettings.skybox = skybox;
                cameraView.clearFlags = CameraClearFlags.Skybox;
            }
            Cubemap reflection = cartoon ? null : Resources.Load<Cubemap>("Art/CityReflection");
            if (reflection != null)
            {
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
                RenderSettings.customReflectionTexture = reflection;
                RenderSettings.reflectionIntensity = 0.47f;
            }

            previewLight = new GameObject("Character preview soft light").AddComponent<Light>();
            previewLight.type = LightType.Spot;
            previewLight.color = new Color32(255, 235, 214, 255);
            previewLight.intensity = 4.7f;
            previewLight.range = 6f;
            previewLight.spotAngle = 49f;
            previewLight.innerSpotAngle = 30f;
            previewLight.enabled = false;
            cameraView.backgroundColor = sky;
            cameraView.farClipPlane = 170f;
            cameraView.nearClipPlane = 0.12f;
            UniversalAdditionalCameraData cameraData = cameraView.GetUniversalAdditionalCameraData();
            cameraData.antialiasing = Application.isMobilePlatform
                ? AntialiasingMode.FastApproximateAntialiasing : AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            cameraData.renderPostProcessing = true;

            var volume = new GameObject("Color and bloom").AddComponent<Volume>();
            volume.isGlobal = true;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var bloom = profile.Add<Bloom>();
            bloom.intensity.Override(cartoon ? 0.35f : 0.22f);
            bloom.threshold.Override(cartoon ? 1.05f : 0.98f);
            var tone = profile.Add<Tonemapping>();
            tone.mode.Override(cartoon ? TonemappingMode.None : TonemappingMode.Neutral);
            if (cartoon)
            {
                var grade = profile.Add<ColorAdjustments>();
                grade.saturation.Override(16f);
                grade.contrast.Override(8f);
                grade.postExposure.Override(0f);
                var vignette = profile.Add<Vignette>();
                vignette.intensity.Override(0.16f);
                vignette.smoothness.Override(0.5f);
            }
            volume.profile = profile;
        }

        void BuildBank()
        {
            bank = new GameObject("Bank entrance").transform;
            bank.position = route.Point(-8f, 0f, 0f);
            bool cartoon = HighwayStyle.Ready;
            Material stone = cartoon ? HighwayWorld.Paint(litShader, new Color32(250, 220, 178, 255))
                : HighwayWorld.Paint(litShader, new Color32(183, 155, 127, 255), "concrete");
            Material door = HighwayWorld.Paint(litShader, cartoon ? new Color32(52, 128, 214, 255) : new Color32(35, 56, 79, 255), null, 0.69f);
            Material trim = HighwayWorld.Paint(litShader, cartoon ? new Color32(255, 240, 196, 255) : new Color32(232, 208, 161, 255));
            stone.SetTextureScale("_BaseMap", new Vector2(4f, 3f));
            for (int side = -1; side <= 1; side += 2)
                HighwayWorld.Shape(bank, PrimitiveType.Cube, new Vector3(side * 3.3f, 3.2f, -2.7f), new Vector3(3.4f, 6.4f, 4.5f), stone);
            HighwayWorld.Shape(bank, PrimitiveType.Cube, new Vector3(0f, 4.75f, -2.7f), new Vector3(3.23f, 3.30f, 4.5f), stone);
            HighwayWorld.Shape(bank, PrimitiveType.Cube, new Vector3(0f, 1.53f, -4.92f), new Vector3(3.3f, 3.06f, 0.22f), trim);
            HighwayWorld.Shape(bank, PrimitiveType.Cube, new Vector3(0f, -0.04f, -2.28f), new Vector3(3.25f, 0.15f, 4.35f), stone);
            Material lamp = HighwayWorld.Paint(litShader, new Color32(255, 223, 157, 255), emission: true);
            HighwayWorld.Shape(bank, PrimitiveType.Cube, new Vector3(0f, 2.98f, -1.75f), new Vector3(1.42f, 0.09f, 0.37f), lamp);
            leftDoor = MakeBankDoor(-1f, door, trim);
            rightDoor = MakeBankDoor(1f, door, trim);
            HighwayWorld.Shape(bank, PrimitiveType.Cube, new Vector3(0, 3.37f, 0f), new Vector3(7.4f, 0.29f, 1.7f), stone);
            for (int side = -1; side <= 1; side += 2)
                HighwayWorld.Shape(bank, PrimitiveType.Cylinder, new Vector3(side * 2.3f, 1.65f, 0.5f), new Vector3(0.48f, 1.6f, 0.48f), stone);
            HighwayWorld.Shape(bank, PrimitiveType.Cube, new Vector3(0, 5.94f, -0.41f), new Vector3(10.25f, 0.36f, 0.64f), trim);
            for (int side = -1; side <= 1; side += 2)
            {
                HighwayWorld.Shape(bank, PrimitiveType.Cube, new Vector3(side * 3.65f, 1.9f, -0.39f), new Vector3(1.25f, 1.88f, 0.22f), trim);
                HighwayWorld.Shape(bank, PrimitiveType.Cube, new Vector3(side * 3.65f, 1.9f, -0.23f), new Vector3(1.05f, 1.64f, 0.14f), door);
            }
            Material fascia = HighwayWorld.Paint(litShader, cartoon ? new Color32(36, 92, 178, 255) : new Color32(28, 46, 61, 255), gloss: 0.48f);
            Material marble = cartoon ? HighwayWorld.Paint(litShader, new Color32(140, 168, 214, 255), gloss: 0.4f)
                : HighwayWorld.Paint(litShader, new Color32(85, 96, 104, 255), "concrete", 0.58f);
            Material bronze = HighwayWorld.Paint(litShader, cartoon ? new Color32(255, 196, 64, 255) : new Color32(174, 130, 73, 255), gloss: 0.70f);
            bronze.SetFloat("_Metallic", 0.55f);
            Transform Detail(PrimitiveType type, Vector3 center, Vector3 size, Material surface)
                => HighwayWorld.Shape(bank, type, center, size, surface);

            Detail(PrimitiveType.Cube, new(0f, 3.78f, 0.77f), new(7.65f, 0.66f, 0.24f), fascia);
            for (int rim = -1; rim <= 1; rim += 2)
                Detail(PrimitiveType.Cube, new(0f, 3.78f + rim * 0.29f, 0.893f), new(7.68f, 0.038f, 0.055f), bronze);
            Detail(PrimitiveType.Cube, new(0f, 0.024f, 1.32f), new(9.7f, 0.05f, 3.06f), marble);
            Detail(PrimitiveType.Cube, new(0f, 0.060f, 0.59f), new(5.9f, 0.047f, 1.6f), stone);
            Detail(PrimitiveType.Cube, new(0f, 0.086f, -1.38f), new(3.20f, 0.036f, 2.3f), marble);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * 2.3f;
                Detail(PrimitiveType.Cube, new(x, 0.24f, 0.5f), new(0.74f, 0.33f, 0.73f), marble);
                Detail(PrimitiveType.Cube, new(x, 3.19f, 0.5f), new(0.71f, 0.20f, 0.71f), bronze);
                Detail(PrimitiveType.Cube, new(side * 1.56f, 1.56f, -0.32f), new(0.12f, 3.12f, 0.17f), bronze);
                Detail(PrimitiveType.Cube, new(side * 3.20f, 2.71f, 0.08f), new(0.24f, 0.55f, 0.23f), fascia);
                Detail(PrimitiveType.Cube, new(side * 3.20f, 2.69f, 0.212f), new(0.105f, 0.39f, 0.06f), lamp);
                Detail(PrimitiveType.Cube, new(side * 3.49f, 0.32f, 1.15f), new(1.34f, 0.42f, 0.82f), marble);
                Detail(PrimitiveType.Cube, new(side * 3.49f, 0.54f, 1.15f), new(1.27f, 0.08f, 0.74f), fascia);
            }
            Detail(PrimitiveType.Cube, new(0f, 3.08f, -0.32f), new(3.18f, 0.14f, 0.20f), bronze);
            Detail(PrimitiveType.Cube, new(0f, 4.23f, 0.10f), new(8.0f, 0.21f, 1.73f), stone);

            // The lobby behind the runner on the home screen: an open vault door and the loot piled on the floor.
            Material steel = HighwayStyle.Outline(HighwayWorld.Paint(litShader, new Color32(150, 160, 182, 255), gloss: 0.7f), 0.3f);
            Material dark = HighwayWorld.Paint(litShader, new Color32(40, 38, 50, 255), gloss: 0.2f);
            Detail(PrimitiveType.Cylinder, new(0.1f, 1.42f, -4.79f), new(1.9f, 0.04f, 1.9f), dark).localRotation = Quaternion.Euler(90f, 0f, 0f);
            Transform vault = HighwayWorld.Shape(bank, PrimitiveType.Cylinder, new Vector3(-0.85f, 1.42f, -4.0f), new Vector3(1.8f, 0.09f, 1.8f), steel);
            vault.localRotation = Quaternion.Euler(90f, -62f, 0f);
            for (int spoke = 0; spoke < 3; spoke++)
                HighwayWorld.Shape(vault, PrimitiveType.Cube, new Vector3(0f, 1.2f, 0f), new Vector3(0.75f, 1f, 0.06f), bronze)
                    .localRotation = Quaternion.Euler(0f, spoke * 60f, 0f);
            for (int i = 0; i < 9; i++)
            {
                float side = i < 5 ? 1f : -1f;
                int k = i < 5 ? i : i - 5;
                world.CashStack(bank, new Vector3(side * (1.05f - (k % 2) * 0.18f), 0.17f + (k / 2) * 0.17f, -3.2f - (k % 3) * 0.3f), 1f)
                    .localRotation = Quaternion.Euler(0f, k * 23f, 0f);
            }
            Material sack = HighwayStyle.Outline(HighwayWorld.Paint(litShader, new Color32(44, 42, 54, 255), gloss: 0.2f), 0.3f);
            HighwayWorld.Shape(bank, PrimitiveType.Sphere, new Vector3(1.05f, 0.38f, -4.15f), new Vector3(0.75f, 0.62f, 0.6f), sack);
            HighwayWorld.Shape(bank, PrimitiveType.Sphere, new Vector3(-1.1f, 0.34f, -3.6f), new Vector3(0.6f, 0.55f, 0.55f), sack);

            var sign = new GameObject("Bank lettering", typeof(TextMesh)).GetComponent<TextMesh>();
            sign.transform.SetParent(bank, false);
            sign.transform.localPosition = new Vector3(0, 3.78f, 0.90f);
            sign.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            sign.text = "MERIDIAN BANK";
            sign.anchor = TextAnchor.MiddleCenter;
            sign.font = Resources.Load<Font>("Fonts/BarlowSemiCondensed-Regular") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            sign.GetComponent<MeshRenderer>().sharedMaterial = sign.font.material;
            sign.fontSize = 68;
            sign.characterSize = 0.058f;
            sign.color = new Color32(247, 224, 173, 255);
        }

        Transform MakeBankDoor(float side, Material glass, Material metal)
        {
            Transform panel = HighwayWorld.Shape(bank, PrimitiveType.Cube, new Vector3(side * 0.74f, 1.52f, -0.38f),
                new Vector3(1.44f, 3.04f, 0.14f), glass);
            HighwayWorld.Shape(panel, PrimitiveType.Cube, new Vector3(-side * 0.31f, 0.015f, 0.63f),
                new Vector3(0.07f, 0.26f, 0.53f), metal);
            HighwayWorld.Shape(panel, PrimitiveType.Cube, new Vector3(0f, -0.42f, 0.52f),
                new Vector3(1f, 0.07f, 0.18f), metal);
            return panel;
        }

        public void Show(Page page)
        {
            Page previous = CurrentPage;
            CurrentPage = page;
            if (page == Page.Settings && previous != Page.Settings)
                SettingsFromPause = previous == Page.Pause;
            if (page == Page.Home && (previous == Page.Pause || previous == Page.Result || previous == Page.Run))
                ResetRun();
            if (page == Page.Characters && previous != Page.Characters)
            {
                PreviewRunner = Runner;
                PreviewBack = false;
            }
            previewLight.enabled = page != Page.Run && page != Page.Pause && page != Page.Result && page != Page.Versus
                && page != Page.VersusResult;
            if (page == Page.Characters) ShowRunnerPreview();
            if (previous == Page.Characters && page != Page.Characters)
            {
                avatar.Outfit(Runner);
                UpdateViews(0f, true);
            }
            touching = false;
            menus.Show(page);
            if (page != Page.Run)
            {
                pickupBurst.Reset();
                world.SilenceTraffic();
            }
            SelectTheme(page);
            UpdateStreetAudio();
            UpdatePursuitAudio();
            UpdateJetpackAudio();
            if (page != Page.Run) Sound(click, 0.28f);
        }

        public void CloseSettings() => Show(SettingsFromPause ? Page.Pause : Page.Home);

        public void BrowseRunner(int step)
        {
            PreviewRunner = (PreviewRunner + step + Runners.Length) % Runners.Length;
            Show(Page.Characters);
        }

        public void TurnRunnerPreview()
        {
            if (CurrentPage != Page.Characters) return;
            PreviewBack = !PreviewBack;
            avatar.Root.rotation = RunnerPreviewRotation;
        }

        // Top of the entrance step at the character preview position.
        const float RunnerPreviewFloor = 0.0835f;
        Quaternion RunnerPreviewRotation => Quaternion.Euler(0f, PreviewBack ? 200f : 20f, 0f);

        void ShowRunnerPreview()
        {
            avatar.Outfit(PreviewRunner);
            avatar.Root.SetPositionAndRotation(route.Point(-7f), RunnerPreviewRotation);
            avatar.Pose(0f, 0f, false, false);
            float sole = avatar.PreviewSoleHeight();
            if (!float.IsNaN(sole) && !float.IsInfinity(sole))
                avatar.Root.position += Vector3.up * (RunnerPreviewFloor + 0.006f - sole);
            Vector3 cameraPosition = route.Point(-3.8f, 0.95f, 1.48f);
            cameraView.transform.SetPositionAndRotation(cameraPosition,
                Quaternion.LookRotation(avatar.Root.position + Vector3.up * 0.65f - cameraPosition));
            cameraView.fieldOfView = 45f;
            previewLight.transform.position = route.Point(-4.25f, -0.78f, 2.35f);
            previewLight.transform.LookAt(avatar.Root.position + Vector3.up * 1.13f);
        }

        public bool HasOutfit(int outfit) => (owned & (1 << outfit)) != 0;

        public void SelectRunner(int index) => SelectRunner(index, Page.Characters);

        public void SelectRunner(int index, Page returnTo)
        {
            if (!HasOutfit(index))
            {
                if (Wallet < OutfitPrices[index]) return;
                Wallet -= OutfitPrices[index];
                owned |= 1 << index;
            }
            Runner = index;
            avatar.Outfit(Runner);
            Save();
            Show(returnTo);
        }

        public void SetShopTab(int tab)
        {
            ShopTab = Mathf.Clamp(tab, 0, 4);
            Show(Page.Store);
        }

        public void UpgradePower(int power)
        {
            int level = PowerLevel(power);
            if (level >= PlayerProfile.MaxLevel || Wallet < LevelPrices[level]) return;
            Wallet -= LevelPrices[level];
            profile.powerLevels[power] = level + 1;
            Save();
            Sound(powerCue, 0.4f);
            Show(Page.Store);
        }

        public void BuyBoard()
        {
            if (Wallet < BoardPrice) return;
            Wallet -= BoardPrice;
            profile.boards++;
            Save();
            Sound(cashCount, 0.75f);
            Show(Page.Store);
        }

        // ---- Ads -------------------------------------------------------------------------------------------------
        // Unity Ads / LevelPlay serve only Android and iOS; this Windows build has no ad network, so every ad is a
        // clearly marked TEST placeholder. To go live, replace the body of ShowRewardedAd (and the banner in
        // HighwayMenus) with a supported SDK call and keep the callbacks as they are.
        public void ShowRewardedAd(string placement, Action rewarded)
        {
            if (AdShowing) return;
            AdShowing = true;
            AudioListener.pause = true;
            menus.ShowTestAd(placement, smoke ? 0.4f : 5f, () =>
            {
                AdShowing = false;
                AudioListener.pause = false;
                rewarded?.Invoke();
            });
        }

        public void WatchContinueAd()
        {
            if (CurrentPage != Page.Continue || revived || AdShowing) return;
            ShowRewardedAd("continue", Revive);
        }

        // Back on your feet where you fell: the obstacles just ahead are cleared and the police drop back.
        void Revive()
        {
            if (CurrentPage != Page.Continue) return;
            revived = true;
            crashTime = stumbleTime = shake = 0f;
            cooldown = 2.5f;
            gap = Mathf.Max(gap, 12f);
            for (int i = world.Items.Count - 1; i >= 0; i--)
            {
                HighwayWorld.Item item = world.Items[i];
                float ahead = item.Distance - distance;
                if (item.Collectible || ahead < -6f || ahead > 32f) continue;
                world.Release(item);
                world.Items.RemoveAt(i);
            }
            Show(Page.Run);
            Notice("KEEP RUNNING!");
        }

        // Shop: watch an ad for cash, up to three times a day.
        public void WatchCashAd()
        {
            if (DailyAdsLeft <= 0 || AdShowing) return;
            ShowRewardedAd("daily-cash", () =>
            {
                int today = PlayerProfile.Today;
                if (profile.adDay != today)
                {
                    profile.adDay = today;
                    profile.adsToday = 0;
                }
                profile.adsToday++;
                Wallet += AdCashReward;
                Save();
                Sound(cashCount, 0.75f);
                Show(Page.Store);
            });
        }

        public void OpenCheckout(int pack)
        {
            CheckoutPack = Mathf.Clamp(pack, 0, CashPacks.Length - 1);
            CheckoutState = Checkout.Review;
            Show(Page.Checkout);
        }

        // Simulated card payment: a short "processing" wait, then the cash is credited.
        public void PayTest()
        {
            if (CurrentPage != Page.Checkout || CheckoutState != Checkout.Review) return;
            CheckoutState = Checkout.Processing;
            checkoutTimer = 1.2f;
            Show(Page.Checkout);
        }

        void TickCheckout(float dt)
        {
            if (CurrentPage != Page.Checkout || CheckoutState != Checkout.Processing) return;
            checkoutTimer -= dt;
            if (checkoutTimer > 0f) return;
            Wallet += CashPacks[CheckoutPack];
            CheckoutState = Checkout.Approved;
            Save();
            Sound(cashCount, 0.75f);
            Show(Page.Checkout);
        }

        // Buys a deck design if needed and equips it.
        public void ChooseBoardDesign(int design)
        {
            if (!HasBoardDesign(design))
            {
                if (Wallet < BoardPrices[design]) return;
                Wallet -= BoardPrices[design];
                profile.boardDesigns |= 1 << design;
            }
            profile.boardDesign = design;
            ApplyBoardDesign();
            Save();
            Show(Page.Store);
        }

        // Double tap (or E / B) during a run: ride a skateboard from the stock.
        public void UseBoard()
        {
            if (!CanBoard) return;
            profile.boards--;
            BoardLeft = BoardSeconds;
            Save();
            Notice("MOTORCYCLE!");
            Sound(powerCue, 0.43f);
        }

        void RegisterTap(Vector2 position)
        {
            float now = Time.unscaledTime;
            float near = Screen.dpi > 0f ? Screen.dpi * 0.35f : 90f;
            if (lastTap >= 0f && now - lastTap < 0.33f && (position - lastTapPosition).sqrMagnitude < near * near)
            {
                lastTap = -1f;
                UseBoard();
                return;
            }
            lastTap = now;
            lastTapPosition = position;
        }

        public void ToggleMotion() { ReducedMotion = !ReducedMotion; Save(); Show(Page.Settings); }
        public void ToggleMusic() { Music = !Music; ApplyAudio(); Save(); Show(Page.Settings); }
        public void ChangeVolume(bool musicChannel, float delta)
        {
            if (musicChannel) profile.musicVolume = Mathf.Clamp01(MusicVolume + delta);
            else profile.sfxVolume = Mathf.Clamp01(SfxVolume + delta);
            ApplyAudio();
            Save();
        }

        public void CycleQuality()
        {
            profile.quality = (QualitySettings.GetQualityLevel() + 1) % QualitySettings.names.Length;
            QualitySettings.SetQualityLevel(profile.quality, true);
            Save();
            Show(Page.Settings);
        }

        public void CycleSwipeSensitivity()
        {
            profile.swipeSensitivity = SwipeSensitivity >= 1.25f ? 0.75f : SwipeSensitivity + 0.25f;
            Save();
            Show(Page.Settings);
        }

        public string MissionName(int mission) => mission switch
        {
            0 => "Cover 1,000 m",
            1 => "Collect 10 stars",
            _ => "Open 5 gifts"
        };

        public int MissionGoal(int mission) => mission == 0 ? 1000 : mission == 1 ? 10 : 5;

        public long MissionProgress(int mission) => mission == 0 ? TotalDistance : mission == 1 ? Stars : Gifts;

        public int MissionReward(int mission) => mission == 0 ? 100 : mission == 1 ? 160 : 200;

        public bool MissionClaimed(int mission) => (profile.missionFlags & (1 << mission)) != 0;

        public void ClaimMission(int mission)
        {
            if (mission < 0 || mission >= MissionCount || MissionClaimed(mission)
                || MissionProgress(mission) < MissionGoal(mission)) return;
            profile.missionFlags |= 1 << mission;
            Wallet += MissionReward(mission);
            Save();
            Sound(cashCount, 0.8f);
            Show(Page.Missions);
        }

        public void ClaimDaily()
        {
            int coins = profile.ClaimDaily(PlayerProfile.Today);
            if (coins == 0) return;
            Wallet += coins;
            Save();
            Sound(cashCount, 0.8f);
            Show(Page.Daily);
        }

        // Chase music during a run (and its pause/result screens), the heist theme in the menus.
        void SelectTheme(Page page)
        {
            AudioClip theme = page == Page.Run || page == Page.Pause || page == Page.Result || page == Page.Continue
                || page == Page.Versus || page == Page.VersusResult
                || (page == Page.Settings && SettingsFromPause) ? chaseTheme : menuTheme;
            if (theme == null || soundtrack.clip == theme) return;
            bool playing = soundtrack.isPlaying;
            soundtrack.clip = theme;
            if (playing) soundtrack.Play();
            else ApplyAudio();
        }

        void ApplyAudio()
        {
            effects.volume = SfxVolume;
            if (SfxVolume <= 0f) effects.Stop();
            soundtrack.volume = MusicVolume * 0.42f;
            bool musicAudible = Music && MusicVolume > 0f && soundtrack.clip != null;
            if (!Music) soundtrack.Stop();
            else if (musicAudible && !soundtrack.isPlaying)
            {
                soundtrack.UnPause();
                if (!soundtrack.isPlaying) soundtrack.Play();
            }
            else if (!musicAudible && soundtrack.isPlaying) soundtrack.Pause();
            UpdateStreetAudio();
            UpdatePursuitAudio();
            UpdateJetpackAudio();
        }

        void UpdateStreetAudio()
        {
            bool audible = CurrentPage == Page.Run && streetAudio.clip != null && SfxVolume > 0f;
            streetAudio.volume = SfxVolume * 0.22f;
            if (audible && !streetAudio.isPlaying) streetAudio.Play();
            else if (!audible && streetAudio.isPlaying) streetAudio.Pause();
        }

        void UpdateJetpackAudio()
        {
            bool audible = CurrentPage == Page.Run && SfxVolume > 0f && motion != null && motion.Flying && jetpackAudio.clip != null;
            jetpackAudio.volume = SfxVolume * 0.24f;
            if (audible && !jetpackAudio.isPlaying) jetpackAudio.Play();
            else if (!audible && jetpackAudio.isPlaying) jetpackAudio.Stop();
        }

        void UpdatePursuitAudio()
        {
            bool audible = CurrentPage == Page.Run && SfxVolume > 0f && introTime >= SirenAt && pursuitAudio.clip != null;
            if (!audible)
            {
                if (pursuitAudio.isPlaying) pursuitAudio.Stop();
                return;
            }

            // Loud siren as the police swing in, settling to the chase level once the runner gets away.
            float opening = Intro ? 1f : 1f - Mathf.InverseLerp(PursuitStart, ChaseRevealEnd + 8f, distance);
            pursuitAudio.volume = SfxVolume * Mathf.Lerp(0.045f, 0.32f, Mathf.Max(opening, Heat));
            if (!pursuitAudio.isPlaying) pursuitAudio.Play();
        }

        void SyncProfile()
        {
            profile.wallet = Wallet;
            profile.stars = Stars;
            profile.bestDistance = Best;
            profile.bestScore = BestScore;
            profile.outfits = owned;
            profile.runner = Runner;
            profile.reducedMotion = ReducedMotion;
            profile.music = Music;
        }

        void Save()
        {
            SyncProfile();
            if (!smoke) profile.Store(PlayerProfile.SaveKey);
        }

        public void Begin()
        {
            ResetRun();
            Show(Page.Run);
            UpdateViews(0f, true);
            Sound(start, 0.27f);
        }

        // Test runs that start mid-route skip the opening cutscene.
        void SkipIntro()
        {
            introTime = IntroSeconds + 2f;
            launch = 0f;
            ResetGetaway();
            vanGone = true;
            getaway?.View.gameObject.SetActive(false);
        }

        void ResetRun()
        {
            motion = new RunnerMotion();
            route.Reset();
            pickupBurst.Reset();
            routeChoice = 0;
            world.Reset();
            stressRows.Clear();
            benchmarkLane = 0;
            world.Stream(0f, immediate: true);
            random = new System.Random(smoke ? 32 : Environment.TickCount);
            distance = HomeSpot;
            speed = 0f;
            nextRow = 41f;
            gap = 14f;
            policeOffset = 0f;
            introTime = launch = 0f;
            introShot = -1;
            lastTap = -1f;
            cooldown = accumulator = PowerLeft = 0f;
            crashTime = stumbleTime = shake = 0f;
            BoardLeft = bikeLean = flightTilt = 0f;
            ResetGetaway();
            revived = false;
            Cash = safeLane = rowNumber = RunStars = GiftCoins = runFootfalls = 0;
            generatedRows = obstacleHits = 0;
            trafficRowsValid = true;
            tookHaul = false;
            pickupNotice = 0f;
            giftNotice = false;
            PickupMessage = "";
            ActivePower = RunPower.None;
            pursuitAudio.Stop();
            bank.gameObject.SetActive(true);
            police.gameObject.SetActive(false);
            UpdateViews(0f, true);
        }

        public void ChooseRoute(int direction)
        {
            if (CurrentPage != Page.Run || !ChoosingRoute || (direction == 0 && JunctionIsT)) return;
            routeChoice = Mathf.Clamp(direction, -1, 1);
            Sound(click, 0.45f);
        }

        // Power-up durations grow with the level bought in the shop.
        void ActivatePower(RunPower power) => ActivatePower(power, PowerSeconds((int)power - 1));

        void ActivatePower(RunPower power, float duration)
        {
            ActivePower = power;
            PowerLeft = duration;
            motion.SetFlight(power == RunPower.Jetpack);
            Notice(ActivePowerName);
            Sound(powerCue, 0.43f);
        }

        void ClearPower()
        {
            ActivePower = RunPower.None;
            PowerLeft = 0f;
            motion.SetFlight(false);
        }

        void Notice(string text, bool gift = false)
        {
            if (!gift && GiftNoticeLeft > 0f) return;
            PickupMessage = text;
            giftNotice = gift;
            pickupNotice = gift ? GiftNoticeDuration : 2f;
        }

        void Update()
        {
            if (stress) return;
            if (VersusUpdate()) return;
            if (Input.GetKeyDown(KeyCode.Escape) && !AdShowing)
            {
                if (CurrentPage == Page.Continue) FinishRun();
                else if (CurrentPage == Page.Run) Show(Page.Pause);
                else if (CurrentPage == Page.Pause) Show(Page.Run);
                else if (CurrentPage == Page.Settings) CloseSettings();
                else if (CurrentPage != Page.Home) Show(Page.Home);
            }
            if (CurrentPage == Page.Home && Input.GetKeyDown(KeyCode.Return)) Begin();
            TickCheckout(Time.unscaledDeltaTime);
            if (CurrentPage != Page.Run)
            {
                if (AtBank || CurrentPage == Page.Characters || CurrentPage == Page.Result || CurrentPage == Page.Continue)
                    avatar.Pose(0f, Time.deltaTime, false, false, falling: CurrentPage == Page.Result || CurrentPage == Page.Continue);
                if (CurrentPage == Page.Continue && !AdShowing)
                {
                    continueLeft -= Time.unscaledDeltaTime;
                    menus.UpdateContinue();
                    if (continueLeft <= 0f) FinishRun();
                }
                return;
            }

            if (!benchmark && !Crashing && !Intro)
            {
                if (Input.GetKeyDown(KeyCode.A) || Input.GetKeyDown(KeyCode.LeftArrow)) motion.SwitchLane(-1);
                if (Input.GetKeyDown(KeyCode.D) || Input.GetKeyDown(KeyCode.RightArrow)) motion.SwitchLane(1);
                if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.UpArrow)) Jump();
                if (Input.GetKeyDown(KeyCode.S) || Input.GetKeyDown(KeyCode.DownArrow)) Slide();
                if (Input.GetKeyDown(KeyCode.Q)) ChooseRoute(-1);
                if (Input.GetKeyDown(KeyCode.R)) ChooseRoute(1);
                if (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.B)) UseBoard();
                // Desktop: double-click the road for the skateboard (touch uses a double tap).
                if (Input.touchCount == 0 && Input.GetMouseButtonDown(0)
                    && (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject()))
                    RegisterTap(Input.mousePosition);
                Touch();
            }

            long updateStarted = benchmark ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
            accumulator += Mathf.Min(Time.deltaTime, 0.1f);
            const float tick = 1f / 90f;
            while (accumulator >= tick && CurrentPage == Page.Run)
            {
                accumulator -= tick;
                Simulate(tick);
            }

            pickupBurst.Tick(Time.deltaTime);
            UpdateViews(Time.deltaTime, false);
            if (CurrentPage != Page.Run) return;
            UpdatePursuitAudio();
            UpdateJetpackAudio();
            menus.UpdateHud();
            if (benchmark)
                benchmarkUpdateMs = (float)((System.Diagnostics.Stopwatch.GetTimestamp() - updateStarted)
                    * 1000d / System.Diagnostics.Stopwatch.Frequency);
        }

        void OnDestroy()
        {
            DisposeVersus();
            avatar?.Dispose();
            world?.DisposeScenery();
            HighwayStyle.Uninstall();
        }

        void OnApplicationPause(bool paused)
        {
            if (paused && CurrentPage == Page.Run) Show(Page.Pause);
        }

        void Jump()
        {
            float apex = ActivePower == RunPower.Sneakers ? 2.70f : Riding ? BikeJump : 1.58f;
            if (motion.Jump(apex)) Sound(jump, 0.52f);
        }
        void Slide() { motion.Slide(); Sound(skid, 0.45f); }

        void Touch()
        {
            int count = Input.touchCount;
            for (int i = 0; i < count; i++)
            {
                UnityEngine.Touch touch = Input.GetTouch(i);
                if (!touching && touch.phase == TouchPhase.Began)
                {
                    if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject(touch.fingerId))
                        continue;
                    touchStart = touch.position;
                    touchFinger = touch.fingerId;
                    touching = true;
                }

                if (!touching || touch.fingerId != touchFinger) continue;
                if (touch.phase != TouchPhase.Canceled)
                {
                    float physicalThreshold = Screen.dpi > 0f ? Screen.dpi * 0.13f : 33f;
                    if (TrySwipe(touch.position - touchStart, physicalThreshold / SwipeSensitivity))
                    {
                        touching = false;
                        return;
                    }
                }

                // A touch that ends without becoming a swipe is a tap; two quick taps use a skateboard.
                if (touch.phase == TouchPhase.Ended) RegisterTap(touch.position);
                touching = touch.phase != TouchPhase.Ended && touch.phase != TouchPhase.Canceled;
                return;
            }

            touching = false;
        }

        bool TrySwipe(Vector2 delta, float threshold)
        {
            if (delta.sqrMagnitude < threshold * threshold) return false;
            if (Mathf.Abs(delta.x) > Mathf.Abs(delta.y)) motion.SwitchLane(delta.x > 0f ? 1 : -1);
            else if (delta.y > 0f) Jump();
            else Slide();
            return true;
        }

        // Starts at a jog and builds up over several minutes (about 13 m/s after 1 km, 19 m/s after 3 km);
        // the build-up is 10% quicker than the first version (time constant 2000 m instead of 2200 m).
        static float SpeedAt(float distance) => 7f + 15f * (1f - Mathf.Exp(-Mathf.Max(distance, 0f) / 2000f));

        void Simulate(float dt)
        {
            if (Crashing)
            {
                // Runner is down; the police car rolls up behind and the run ends.
                crashTime -= dt;
                motion.Tick(dt);
                gap = Mathf.MoveTowards(gap, 6.5f, 16f * dt);
                if (crashTime <= 0f)
                {
                    crashTime = 0f;
                    EndRun();
                }
                return;
            }
            if (Intro)
            {
                SimulateIntro(dt);
                return;
            }
            if (introTime < IntroSeconds + 2f) introTime += dt;
            stumbleTime = Mathf.Max(0f, stumbleTime - dt);
            if (Riding) BoardLeft = Mathf.Max(0f, BoardLeft - dt);
            speed = SpeedAt(distance) * (stumbleTime > 0f ? 0.82f : 1f) * (Riding ? BikeBoost : 1f);
            distance += speed * dt;
            if (motion.Tick(dt)) Sound(landing, 0.52f);
            UpdateGetaway(dt);
            // The police car pulls away from a standstill after the opening, then keeps its chase distance.
            launch = Mathf.Max(0f, launch - dt);
            gap = Mathf.Min(20.5f, gap + dt * (launch > 0f ? 2.4f : 0.50f));
            cooldown -= dt;
            if (pickupNotice > 0f)
            {
                pickupNotice -= dt;
                if (pickupNotice <= 0f) PickupMessage = "";
            }
            if (PowerLeft > 0f)
            {
                PowerLeft -= dt;
                if (PowerLeft <= 0f) ClearPower();
            }

            if (JunctionDistance <= 11f)
            {
                route.Choose(routeChoice);
                routeChoice = 0;
            }

            if (benchmark)
            {
                long started = System.Diagnostics.Stopwatch.GetTimestamp();
                world.Stream(distance);
                benchmarkStreamMs += (float)((System.Diagnostics.Stopwatch.GetTimestamp() - started)
                    * 1000d / System.Diagnostics.Stopwatch.Frequency);
            }
            else world.Stream(distance, immediate: stress);
            world.TickIntersections(distance, dt, stress ? 0f : SfxVolume);
            while (nextRow < Mathf.Min(distance + 110f, route.NextJunction - 10f))
            {
                if (route.NearJunction(nextRow, 10f, 35f)) nextRow += 5f;
                else SpawnRow();
            }
            for (int i = world.Items.Count - 1; i >= 0; i--)
            {
                HighwayWorld.Item item = world.Items[i];
                float remaining = Mathf.Max(0f, item.StartDistance + 3.5f - item.Distance);
                if (item.CruiseSpeed > 0f && item.Distance - distance < 50f)
                {
                    float targetSpeed = Mathf.Min(item.CruiseSpeed, Mathf.Sqrt(5.6f * remaining));
                    item.Speed = Mathf.MoveTowards(item.Speed, targetSpeed, 2.8f * dt);
                    float travel = Mathf.Min(remaining, item.Speed * dt);
                    item.Distance += travel;
                    item.Vehicle?.Roll(travel);
                }

                if (item.Drop > 0f) item.Drop = Mathf.Max(0f, item.Drop - dt * 4.5f);
                float ahead = item.Distance - distance;
                if (ahead < -18f || item.Used)
                {
                    world.Release(item);
                    world.Items.RemoveAt(i);
                    continue;
                }
                float lateral = Mathf.Abs(item.Lane - motion.LaneOffset);
                if (item.Collectible)
                {
                    TryCollect(item, ahead, lateral, dt);
                    continue;
                }
                bool isVehicle = item.Kind == HighwayWorld.Hazard.Vehicle;
                float halfWidth = isVehicle ? item.CollisionSize.x * 0.5f + 0.22f : 1.24f;
                if (item.Hit || cooldown > 0f || lateral > halfWidth) continue;
                if (!IntersectsHazard(item, ahead)) continue;
                item.Hit = true;
                obstacleHits++;
                Collide(item, ahead, isVehicle);
                break;
            }
        }

        // Opening cutscene, about 4.6 s: run out of the bank holding the cash, watch the van race off spilling
        // money, then the siren sounds, a police car swings in from the side street and the run begins.
        void SimulateIntro(float dt)
        {
            if (introTime < PoliceArrive && introTime + dt >= PoliceArrive) Sound(skid, 0.6f);
            introTime += dt;
            float before = distance;
            distance = Mathf.MoveTowards(distance, IntroStop, Mathf.Lerp(4f, 8.5f, Mathf.Clamp01(introTime / 0.5f)) * dt);
            speed = (distance - before) / dt;
            if (!tookHaul && distance > -7.3f)
            {
                tookHaul = true;
                Cash += 10;
                Notice("GRABBED THE LOOT!  +$10");
                Sound(cashCount, 0.7f);
            }
            motion.Tick(dt);
            UpdateGetaway(dt);
            if (benchmark) world.Stream(distance);
            else world.Stream(distance, immediate: stress);
            while (nextRow < Mathf.Min(distance + 110f, route.NextJunction - 10f))
            {
                if (route.NearJunction(nextRow, 10f, 35f)) nextRow += 5f;
                else SpawnRow();
            }
            foreach (HighwayWorld.Item item in world.Items)
                if (item.Drop > 0f) item.Drop = Mathf.Max(0f, item.Drop - dt * 4.5f);
            if (pickupNotice > 0f)
            {
                pickupNotice -= dt;
                if (pickupNotice <= 0f) PickupMessage = "";
            }
            if (introTime >= IntroSeconds)
            {
                // Hand over to the chase: the police car starts where it stopped behind the runner.
                gap = distance - PoliceStop;
                launch = 4f;
                policeOffset = 0f;
                Notice("RUN!");
            }
        }

        bool IntersectsHazard(HighwayWorld.Item item, float ahead) => IntersectsHazard(item, ahead, motion);

        static bool IntersectsHazard(HighwayWorld.Item item, float ahead, RunnerMotion motion)
        {
            const float bodyDepth = 0.20f;
            if (item.Kind == HighwayWorld.Hazard.Vehicle)
                return Mathf.Abs(ahead) <= item.CollisionSize.z * 0.5f + bodyDepth
                    && motion.Height <= item.CollisionSize.y + 0.05f;
            if (item.Kind == HighwayWorld.Hazard.Sign)
                return Mathf.Abs(ahead) <= 0.54f && motion.Height + motion.BodyHeight >= 1.20f && motion.Height <= 1.95f;

            (float halfDepth, float maxFootHeight) = item.Kind switch
            {
                HighwayWorld.Hazard.Construction => (0.92f, 0.94f),
                HighwayWorld.Hazard.Pothole => (0.80f, 0.13f),
                HighwayWorld.Hazard.Divider => (0.65f, 0.78f),
                HighwayWorld.Hazard.Cones => (0.21f, 0.56f),
                _ => (0.28f, 0.72f)
            };
            return Mathf.Abs(ahead) <= halfDepth + bodyDepth && motion.Height <= maxFootHeight;
        }

        void TryCollect(HighwayWorld.Item item, float ahead, float lateral, float dt)
        {
            if (item.Used) return;
            float flightHeight = motion.Flying ? motion.Height : 0f;
            Vector3 player = route.Point(distance, motion.LaneOffset, motion.Height + 0.82f);
            Vector3 pickup = world.PickupPosition(item, flightHeight);
            bool attract = item.Kind == HighwayWorld.Hazard.Cash && (item.Pulling || ActivePower == RunPower.Magnet);
            if (attract && (item.Pulling || (Mathf.Abs(ahead) < 6f && lateral < 6.2f)))
            {
                item.Pulling = true;
                item.PullPosition = Vector3.MoveTowards(pickup, player, (speed + 16f) * dt);
                pickup = item.PullPosition;
            }

            if ((pickup - player).sqrMagnitude >= 0.88f * 0.88f) return;
            item.Used = true;
            item.View.gameObject.SetActive(false);
            int burst = item.Kind == HighwayWorld.Hazard.Cash ? 3 : item.Kind == HighwayWorld.Hazard.Gift ? 16 : 8;
            pickupBurst.Emit(pickup, burst, route.Rotation(distance) * Vector3.forward);
            switch (item.Kind)
            {
                case HighwayWorld.Hazard.Cash:
                    Cash++;
                    CashFlick(0.45f);
                    break;
                case HighwayWorld.Hazard.Star:
                    RunStars++;
                    Stars++;
                    Notice("+1 STAR");
                    Sound(rewardCue, 0.5f);
                    Save();
                    break;
                case HighwayWorld.Hazard.Gift:
                    int reward = 20 + 5 * Mathf.Min(8, Distance / 250);
                    profile.gifts++;
                    GiftCoins += reward;
                    Wallet += reward;
                    Stars++;
                    RunStars++;
                    Notice($"+${reward}  ·  +1 STAR", gift: true);
                    Sound(rewardCue, 0.62f);
                    Save();
                    break;
                case HighwayWorld.Hazard.Sneakers: ActivatePower(RunPower.Sneakers); break;
                case HighwayWorld.Hazard.Jetpack: ActivatePower(RunPower.Jetpack); break;
                case HighwayWorld.Hazard.Magnet: ActivatePower(RunPower.Magnet); break;
            }
        }

        void SpawnRow()
        {
            safeLane = Mathf.Clamp(safeLane + random.Next(-1, 2), -1, 1);
            int block = random.Next(-1, 2);
            if (block == safeLane) block = block == 1 ? -1 : block + 1;
            if (stress || benchmark) stressRows.Enqueue((nextRow, safeLane));
            int firstItem = world.Items.Count;
            world.Spawn(HighwayWorld.Hazard.Vehicle, nextRow, block, random.Next(0, 4));
            float density = Mathf.Lerp(0.55f, 0.92f, Mathf.InverseLerp(40f, 1000f, nextRow));
            if (random.NextDouble() < density)
            {
                int other = -block - safeLane;
                HighwayWorld.Hazard obstacle = random.Next(nextRow > 155f ? 6 : 3) switch
                {
                    0 => HighwayWorld.Hazard.Barrier,
                    1 => HighwayWorld.Hazard.Sign,
                    2 => HighwayWorld.Hazard.Cones,
                    3 => HighwayWorld.Hazard.Pothole,
                    4 => HighwayWorld.Hazard.Divider,
                    _ => HighwayWorld.Hazard.Construction
                };
                world.Spawn(obstacle, nextRow, other);
            }
            bool vanSupplies = getaway != null && nextRow < GetawayEnd;
            if (vanSupplies) vanRows.Enqueue((nextRow, safeLane));
            else
                for (int i = 0; i < 6; i++) world.Spawn(HighwayWorld.Hazard.Cash, nextRow - 8.6f + 1.5f * i, safeLane);
            int encounter = rowNumber++ % 14;
            HighwayWorld.Hazard bonus = encounter switch
            {
                0 or 7 => HighwayWorld.Hazard.Star,
                2 => HighwayWorld.Hazard.Sneakers,
                // Jetpacks are rarer: one chance in 14 rows, taken 80% of the time (about 60% fewer than before).
                4 when random.NextDouble() < 0.8 => HighwayWorld.Hazard.Jetpack,
                6 or 13 => HighwayWorld.Hazard.Gift,
                // Magnets are 10% rarer than before.
                9 when random.NextDouble() < 0.9 => HighwayWorld.Hazard.Magnet,
                _ => HighwayWorld.Hazard.Cash
            };
            if (bonus != HighwayWorld.Hazard.Cash && !route.NearJunction(nextRow + 4.5f, 12f, 26f))
                world.Spawn(bonus, nextRow + 4.5f, safeLane);
            // Plan for the speed at the encounter, even when generated far ahead of the player.
            float spacing = Mathf.Max(16f, SpeedAt(nextRow) * 1.2f) + random.Next(2, 7);
            if (stress || benchmark)
            {
                generatedRows++;
                float laneCenter = safeLane * HighwayRoute.LaneWidth;
                for (int i = firstItem; i < world.Items.Count; i++)
                {
                    var item = world.Items[i];
                    if (!item.Collectible)
                    {
                        float collisionWidth = item.Kind == HighwayWorld.Hazard.Vehicle
                            ? item.CollisionSize.x * 0.5f + 0.22f : 1.24f;
                        trafficRowsValid &= Mathf.Abs(item.Lane - laneCenter) > collisionWidth
                            && !route.NearJunction(item.Distance, 10f, 35f);
                    }
                }
                trafficRowsValid &= spacing / SpeedAt(nextRow + spacing) >= 1.2f;
            }
            nextRow += spacing;
        }

        // The crew's white panel van from the concept sheet, built from primitives so it can be white
        // (the Kenney van's palette texture is blue): rear doors on hinges, cargo lit inside, loot by the doors.
        void BuildGetaway()
        {
            var size = new Vector3(2.25f, 2.3f, 5.2f);
            Transform van = new GameObject("Getaway van").transform;
            van.SetParent(transform, false);
            Material Toon(Color32 color, float gloss = 0.4f, bool glow = false)
                => HighwayStyle.Outline(HighwayWorld.Paint(litShader, color, null, gloss, glow), 0.3f);
            Material white = Toon(new Color32(240, 238, 234, 255), 0.55f);
            Material trim = Toon(new Color32(58, 58, 70, 255), 0.25f);
            Material glass = Toon(new Color32(46, 64, 110, 255), 0.8f);
            Material cargo = HighwayWorld.Paint(litShader, new Color32(44, 40, 52, 255), null, 0.1f);
            Material head = Toon(new Color32(255, 236, 150, 255), 0.6f, true);
            Material tail = Toon(new Color32(255, 44, 44, 255), 0.6f, true);
            Material lamp = HighwayWorld.Paint(litShader, new Color32(255, 226, 150, 255), emission: true);
            Material bag = Toon(new Color32(34, 34, 42, 255), 0.2f);
            Transform Box(Transform parent, Vector3 centre, Vector3 scale, Material material)
                => HighwayWorld.Shape(parent, PrimitiveType.Cube, centre, scale, material);

            Box(van, new Vector3(0f, 1.27f, -0.3f), new Vector3(2.2f, 1.7f, 4.5f), white);            // cargo box
            Box(van, new Vector3(0f, 2.15f, -0.3f), new Vector3(2.04f, 0.12f, 4.36f), white);          // rounded roof
            Box(van, new Vector3(0f, 1.0f, 2.25f), new Vector3(2.2f, 1.16f, 0.6f), white);             // nose
            Box(van, new Vector3(0f, 1.62f, 2.02f), new Vector3(2.08f, 0.9f, 0.16f), white);
            Box(van, new Vector3(0f, 1.66f, 2.1f), new Vector3(1.86f, 0.62f, 0.06f), glass)
                .localRotation = Quaternion.Euler(-18f, 0f, 0f);                                          // windshield
            for (int side = -1; side <= 1; side += 2)
            {
                Box(van, new Vector3(side * 1.105f, 1.6f, 1.45f), new Vector3(0.04f, 0.56f, 0.86f), glass); // cab window
                Box(van, new Vector3(side * 1.12f, 1.45f, 2.0f), new Vector3(0.12f, 0.22f, 0.12f), trim);   // mirror
                Box(van, new Vector3(side * 1.105f, 1.2f, -0.6f), new Vector3(0.03f, 0.05f, 3.2f), trim);   // side trim
                Box(van, new Vector3(side * 0.78f, 1.05f, 2.56f), new Vector3(0.38f, 0.22f, 0.05f), head);
                Box(van, new Vector3(side * 0.96f, 1.05f, -2.56f), new Vector3(0.2f, 0.42f, 0.05f), tail);
            }
            Box(van, new Vector3(0f, 0.78f, 2.62f), new Vector3(0.9f, 0.26f, 0.05f), trim);             // grille
            Box(van, new Vector3(0f, 0.5f, 2.62f), new Vector3(2.24f, 0.3f, 0.26f), trim);              // bumpers
            Box(van, new Vector3(0f, 0.5f, -2.62f), new Vector3(2.24f, 0.3f, 0.26f), trim);
            Box(van, new Vector3(0f, 0.6f, -0.3f), new Vector3(2.0f, 0.32f, 4.3f), trim);               // sills
            // Open cargo bay: dark interior with a ceiling light and the loot by the doors.
            Box(van, new Vector3(0f, 1.32f, -2.52f), new Vector3(1.9f, 1.42f, 0.06f), cargo);
            Box(van, new Vector3(0f, 1.98f, -2.2f), new Vector3(0.5f, 0.04f, 0.18f), lamp);
            for (int i = 0; i < 5; i++)
                world.CashStack(van, new Vector3((i % 3 - 1) * 0.48f, 0.86f + (i / 3) * 0.16f, -2.3f), 1f)
                    .localRotation = Quaternion.Euler(0f, (i * 37) % 30 - 15f, 0f);
            HighwayWorld.Shape(van, PrimitiveType.Sphere, new Vector3(-0.5f, 1.15f, -2.0f), new Vector3(0.7f, 0.55f, 0.6f), bag);
            HighwayWorld.Shape(van, PrimitiveType.Sphere, new Vector3(0.55f, 1.12f, -1.95f), new Vector3(0.62f, 0.5f, 0.58f), bag);
            var wheels = new System.Collections.Generic.List<Transform>();
            for (int side = -1; side <= 1; side += 2)
                for (int axle = -1; axle <= 1; axle += 2)
                {
                    Transform wheel = HighwayWorld.Shape(van, PrimitiveType.Cylinder, new Vector3(side * 0.98f, 0.42f, axle * 1.65f),
                        new Vector3(0.84f, 0.15f, 0.84f), trim);
                    wheel.localRotation = Quaternion.Euler(0f, 0f, 90f);
                    HighwayWorld.Shape(wheel, PrimitiveType.Cylinder, Vector3.up * 0.3f, new Vector3(0.5f, 0.6f, 0.5f), white);
                    wheels.Add(wheel);
                }
            Transform Door(int side)
            {
                Transform hinge = new GameObject("Van door").transform;
                hinge.SetParent(van, false);
                hinge.localPosition = new Vector3(side * 1.1f, 0f, -2.57f);
                Box(hinge, new Vector3(-side * 0.53f, 1.32f, 0f), new Vector3(1.04f, 1.5f, 0.07f), white);
                Box(hinge, new Vector3(-side * 0.53f, 1.62f, -0.04f), new Vector3(0.66f, 0.5f, 0.02f), glass);
                Box(hinge, new Vector3(-side * 0.95f, 1.2f, -0.06f), new Vector3(0.05f, 0.2f, 0.05f), trim);
                return hinge;
            }
            vanDoorLeft = Door(-1);
            vanDoorRight = Door(1);
            getaway = new TrafficFleet.Vehicle { View = van, Wheels = wheels.ToArray(), Size = size, Kind = TrafficFleet.VanKind };
        }

        void ResetGetaway()
        {
            vanRows.Clear();
            vanDistance = VanParked;
            vanLane = -1f;
            vanSpeed = vanSpill = 0f;
            vanCoins = 0;
            vanGone = false;
            getaway.View.gameObject.SetActive(true);
        }

        void UpdateGetaway(float dt)
        {
            if (vanGone) return;
            // Parked with the doors open; floors it once the runner is out of the bank.
            if (introTime > 0.55f) vanSpeed = Mathf.MoveTowards(vanSpeed, 34f, 13f * dt);
            float travel = vanSpeed * dt;
            vanDistance += travel;
            getaway.Roll(travel);
            while (vanRows.Count > 0 && vanRows.Peek().distance < vanDistance - 5f) vanRows.Dequeue();
            int lane = vanDistance < 2f ? -1 : vanRows.Count > 0 ? vanRows.Peek().lane : Mathf.RoundToInt(vanLane);
            vanLane = Mathf.MoveTowards(vanLane, lane, Mathf.Max(0.5f, vanSpeed / 7f) * dt);
            vanSpill += travel;
            int spillLane = Mathf.RoundToInt(vanLane);
            float drop = vanDistance - getaway.Size.z * 0.5f - 0.6f;
            if (drop < GetawayEnd && drop > IntroStop + 4f && vanSpill >= 1.9f && Mathf.Abs(vanLane - spillLane) < 0.08f)
            {
                vanSpill = 0f;
                if (LaneClear(drop, spillLane))
                {
                    world.Spawn(HighwayWorld.Hazard.Cash, drop, spillLane);
                    world.Items[world.Items.Count - 1].Drop = 1.1f;
                    vanCoins++;
                }
            }
            // Gone into the haze down the road.
            if (vanDistance - distance > 88f)
            {
                vanGone = true;
                getaway.View.gameObject.SetActive(false);
            }
        }

        bool LaneClear(float at, int lane)
        {
            float x = lane * HighwayRoute.LaneWidth;
            foreach (HighwayWorld.Item item in world.Items)
            {
                if (Mathf.Abs(item.Lane - x) > HighwayRoute.LaneWidth * 0.5f) continue;
                float reach = item.Collectible ? 0.7f : HazardReach(item) + 1.2f;
                if (Mathf.Abs(item.Distance - at) < reach) return false;
            }
            return true;
        }

        void UpdateGetawayView()
        {
            if (vanGone) return;
            getaway.View.SetPositionAndRotation(route.Point(vanDistance, vanLane * HighwayRoute.LaneWidth), route.Rotation(vanDistance));
            // Doors swing open wide and flap a little while the van races off.
            float flap = vanSpeed > 1f ? Mathf.Sin(Time.time * 9f) * 6f : 0f;
            vanDoorLeft.localRotation = Quaternion.Euler(0f, 112f + flap, 0f);
            vanDoorRight.localRotation = Quaternion.Euler(0f, -112f - flap, 0f);
        }

        void ApplyBoardDesign()
        {
            boardDeck.SetColor("_BaseColor", BoardDecks[BoardDesign]);
            boardWheel.SetColor("_BaseColor", BoardWheels[BoardDesign]);
        }

        // A cartoon street motorcycle under the rider (origin on the road below the saddle, facing +Z).
        void BuildBoard()
        {
            boardDeck = HighwayStyle.Outline(HighwayWorld.Paint(litShader, BoardDecks[0], null, 0.6f), 0.3f);
            boardWheel = HighwayStyle.Outline(HighwayWorld.Paint(litShader, BoardWheels[0], null, 0.6f), 0.25f);
            ApplyBoardDesign();
            boardVisual = BuildBikeModel(avatar.Root, boardDeck, boardWheel, out bikeWheels);
            bikeAudio = boardVisual.gameObject.AddComponent<AudioSource>();
            bikeAudio.clip = Clip("traffic-engine");
            bikeAudio.loop = true;
            bikeAudio.playOnAwake = false;
        }

        Transform BuildBikeModel(Transform parent, Material body, Material rim, out Transform[] wheelParts)
        {
            Transform bike = new GameObject("Motorcycle").transform;
            bike.SetParent(parent, false);
            Material dark = HighwayStyle.Outline(HighwayWorld.Paint(litShader, new Color32(34, 34, 42, 255), null, 0.3f), 0.25f);
            Material chrome = HighwayStyle.Outline(HighwayWorld.Paint(litShader, new Color32(214, 222, 236, 255), null, 0.85f), 0.2f);
            Material head = HighwayWorld.Paint(litShader, new Color32(255, 240, 170, 255), null, 0.6f, true);
            Material tail = HighwayWorld.Paint(litShader, new Color32(255, 40, 40, 255), null, 0.6f, true);
            Transform Part(PrimitiveType type, Vector3 centre, Vector3 size, Material material, float pitch = 0f)
            {
                Transform part = HighwayWorld.Shape(bike, type, centre, size, material);
                part.localRotation = Quaternion.Euler(pitch, 0f, 0f);
                return part;
            }
            var wheels = new System.Collections.Generic.List<Transform>();
            foreach (float z in new[] { 0.64f, -0.66f })
            {
                Transform wheel = Part(PrimitiveType.Cylinder, new Vector3(0f, 0.32f, z), new Vector3(0.64f, 0.06f, 0.64f), dark);
                wheel.localRotation = Quaternion.Euler(0f, 0f, 90f);
                HighwayWorld.Shape(wheel, PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.6f, 1.25f, 0.6f), rim);
                HighwayWorld.Shape(wheel, PrimitiveType.Cube, Vector3.zero, new Vector3(0.95f, 1.3f, 0.12f), chrome);
                wheels.Add(wheel);
            }
            wheelParts = wheels.ToArray();
            Part(PrimitiveType.Cube, new Vector3(0f, 0.5f, -0.02f), new Vector3(0.28f, 0.28f, 0.4f), dark);          // engine
            Part(PrimitiveType.Cube, new Vector3(0f, 0.72f, 0.16f), new Vector3(0.3f, 0.24f, 0.62f), body);          // frame
            Part(PrimitiveType.Sphere, new Vector3(0f, 0.86f, 0.2f), new Vector3(0.34f, 0.22f, 0.56f), body);        // tank
            Part(PrimitiveType.Cube, new Vector3(0f, 0.775f, -0.3f), new Vector3(0.28f, 0.09f, 0.56f), dark);        // saddle
            Part(PrimitiveType.Cube, new Vector3(0f, 0.8f, -0.64f), new Vector3(0.24f, 0.13f, 0.36f), body, -8f);    // tail
            Part(PrimitiveType.Cube, new Vector3(0f, 0.83f, -0.83f), new Vector3(0.16f, 0.06f, 0.03f), tail);
            Part(PrimitiveType.Cube, new Vector3(0f, 0.68f, -0.7f), new Vector3(0.2f, 0.04f, 0.42f), body, -10f);    // rear fender
            Part(PrimitiveType.Cube, new Vector3(0f, 0.68f, 0.66f), new Vector3(0.18f, 0.04f, 0.46f), body, 8f);     // front fender
            Part(PrimitiveType.Cylinder, new Vector3(0.19f, 0.42f, -0.5f), new Vector3(0.1f, 0.3f, 0.1f), chrome, 80f); // exhaust
            for (int side = -1; side <= 1; side += 2)
                Part(PrimitiveType.Cube, new Vector3(side * 0.1f, 0.66f, 0.55f), new Vector3(0.045f, 0.7f, 0.045f), chrome, -22f); // fork
            Part(PrimitiveType.Cube, new Vector3(0f, 0.96f, 0.6f), new Vector3(0.32f, 0.24f, 0.16f), body, -22f);   // cowl
            Part(PrimitiveType.Cylinder, new Vector3(0f, 0.93f, 0.69f), new Vector3(0.17f, 0.03f, 0.17f), head, 70f); // headlight
            Part(PrimitiveType.Cube, new Vector3(0f, 1.02f, 0.42f), new Vector3(0.72f, 0.04f, 0.04f), dark);          // handlebar
            Part(PrimitiveType.Cube, new Vector3(0f, 0.34f, -0.1f), new Vector3(0.52f, 0.03f, 0.05f), dark);          // footpegs
            bike.gameObject.SetActive(false);
            return bike;
        }

        void UpdateBoard(float dt, float lean)
        {
            bool show = Riding && CurrentPage == Page.Run && !motion.Flying && !Crashing;
            boardVisual.gameObject.SetActive(show);
            bool audible = show && SfxVolume > 0f && bikeAudio.clip != null && !stress;
            if (audible && !bikeAudio.isPlaying) bikeAudio.Play();
            else if (!audible && bikeAudio.isPlaying) bikeAudio.Stop();
            if (!show) return;
            bikeAudio.volume = SfxVolume * 0.32f;
            bikeAudio.pitch = Mathf.Lerp(1.35f, 1.9f, Mathf.InverseLerp(8f, 30f, speed)) + (motion.Grounded ? 0f : 0.25f);
            // Lean into lane changes and corners together with the rider.
            bikeLean = Mathf.Lerp(bikeLean, lean, dt > 0f ? 1f - Mathf.Exp(-dt * 14f) : 1f);
            boardVisual.localRotation = Quaternion.Euler(0f, 0f, bikeLean);
            float spin = speed * dt / 0.32f * Mathf.Rad2Deg;
            foreach (Transform wheel in bikeWheels) wheel.Rotate(Vector3.up, spin, Space.Self);
        }

        // How far in front of / behind its centre an obstacle reaches along the road, including the runner's body.
        static float HazardReach(HighwayWorld.Item item) => item.Kind switch
        {
            HighwayWorld.Hazard.Vehicle => item.CollisionSize.z * 0.5f + 0.20f,
            HighwayWorld.Hazard.Sign => 0.54f,
            HighwayWorld.Hazard.Construction => 1.12f,
            HighwayWorld.Hazard.Pothole => 1.00f,
            HighwayWorld.Hazard.Divider => 0.85f,
            HighwayWorld.Hazard.Cones => 0.41f,
            _ => 0.48f
        };

        // Running into the front of anything solid knocks the runner down; clipping its side or tripping on
        // cones and potholes is a stumble that bounces the runner back and lets the police gain.
        void Collide(HighwayWorld.Item item, float ahead, bool vehicle)
        {
            if (Riding)
            {
                // The board takes the hit and shatters, like a hoverboard save.
                BoardLeft = 0f;
                cooldown = 1.4f;
                shake = ReducedMotion ? 0f : 0.45f;
                Sound(vehicle ? vehicleImpact : hurt, 0.7f);
                pickupBurst.Emit(route.Point(distance, motion.LaneOffset, 0.3f), 14, Vector3.up);
                if (item.View != null && !vehicle) item.View.gameObject.SetActive(false);
                if (vehicle) motion.Bounce();
                Notice("BIKE WRECKED!");
                return;
            }
            bool frontal = ahead > HazardReach(item) - 0.45f;
            bool solid = item.Kind != HighwayWorld.Hazard.Cones && item.Kind != HighwayWorld.Hazard.Pothole;
            if (frontal && solid)
            {
                Crash(item, vehicle);
                return;
            }
            if (!frontal) motion.Bounce();
            stumbleTime = StumbleSeconds;
            shake = ReducedMotion ? 0f : 0.35f;
            Impact(vehicle);
        }

        void Crash(HighwayWorld.Item item, bool vehicle)
        {
            distance = Mathf.Min(distance, item.Distance - HazardReach(item) + 0.08f);
            crashTime = CrashSeconds;
            cooldown = CrashSeconds + 1f;
            shake = ReducedMotion ? 0f : 0.8f;
            Sound(vehicle ? vehicleImpact : hurt, 0.9f);
            pickupBurst.Emit(route.Point(distance + 0.3f, motion.LaneOffset, 1.2f), 10, Vector3.up);
        }

        void Impact(bool vehicle = false)
        {
            cooldown = 1.4f;
            Sound(vehicle ? vehicleImpact : hurt, 0.65f);
            gap = Mathf.Max(0f, gap - 7.5f);
            if (gap > 3f) return;
            EndRun();
        }

        void EndRun()
        {
            if (AdsEnabled && !revived && !stress && !benchmark)
            {
                continueLeft = ContinueSeconds;
                Show(Page.Continue);
                return;
            }
            FinishRun();
        }

        // The player declined (or the timer ran out): bank the cash and show the result.
        public void FinishRun()
        {
            if (CurrentPage != Page.Continue && CurrentPage != Page.Run) return;
            Wallet += Cash;
            profile.RecordRun(Distance, RunScore);
            Best = profile.bestDistance;
            BestScore = profile.bestScore;
            Save();
            Show(Page.Result);
        }

        void UpdateViews(float dt, bool snap)
        {
            Quaternion rotation = route.Rotation(distance);
            Vector3 point = route.Point(distance, motion.LaneOffset, motion.Height);
            avatar.Root.SetPositionAndRotation(point, rotation);
            if (Crashing)
            {
                // Bounce off the obstacle, flip onto the back and slide to a stop.
                float t = 1f - crashTime / CrashSeconds;
                float knock = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.45f, t));
                float hop = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.32f)) * 0.55f;
                avatar.Root.position = point - rotation * Vector3.forward * (0.9f * knock) + Vector3.up * hop;
                avatar.Root.rotation = rotation * Quaternion.Euler(-82f * knock, 0f, 0f);
            }
            else if (stumbleTime > 0f)
            {
                float wobble = Mathf.Sin((1f - stumbleTime / StumbleSeconds) * Mathf.PI);
                avatar.Root.rotation = rotation * Quaternion.Euler(-14f * wobble, 0f,
                    9f * wobble * Mathf.Sign(motion.LateralVelocity + 0.01f));
            }
            // Lean into corners and lane changes; much harder on the motorcycle.
            float turnLean = Vector3.SignedAngle(rotation * Vector3.forward,
                route.Rotation(distance + 1.5f) * Vector3.forward, Vector3.up);
            bool bike = Riding && CurrentPage == Page.Run && !motion.Flying;
            float maxLean = bike ? 30f : 16f;
            float lean = CurrentPage == Page.Run ? -Mathf.Clamp(turnLean * (bike ? 3.6f : 2.0f)
                + motion.LateralVelocity * (bike ? 2.2f : 0.8f), -maxLean, maxLean) : 0f;
            if (!Crashing && bike && !motion.Grounded)
            {
                // Backflip on the motorcycle over the jump, turning about the rider's middle.
                float flip = -360f * Mathf.SmoothStep(0f, 1f, motion.AirProgress);
                Quaternion turned = rotation * Quaternion.Euler(flip, 0f, 0f);
                avatar.Root.SetPositionAndRotation(point + Vector3.up * 0.8f - turned * Vector3.up * 0.8f, turned);
            }
            // Jetpack: tip over to fly head first, body level, once clear of the ground.
            flightTilt = dt > 0f ? Mathf.MoveTowards(flightTilt, motion.Flying && motion.Height > 0.5f ? 1f : 0f, dt * 2.5f)
                : motion.Flying && motion.Height > 0.5f ? 1f : 0f;
            if (!Crashing && flightTilt > 0f)
            {
                Quaternion level = rotation * Quaternion.Euler(80f * Mathf.SmoothStep(0f, 1f, flightTilt), 0f, 0f);
                avatar.Root.SetPositionAndRotation(point + Vector3.up * 1.0f - level * Vector3.up * 1.0f, level);
            }
            if (avatar.Pose(CurrentPage == Page.Run && !Crashing ? speed : 0f, dt, !motion.Grounded, motion.Sliding, motion.Flying,
                falling: Crashing, lean: lean, riding: Riding && CurrentPage == Page.Run))
            {
                runFootfalls++;
                if (!Riding) Footstep(0.31f);
            }
            bool rigGear = avatar.RigActive;
            avatar.Holding(AtBank || Intro);
            avatar.Gear(ActivePower == RunPower.Magnet, motion.Flying, ActivePower == RunPower.Sneakers);
            powerVisual.gameObject.SetActive(motion.Flying && !rigGear);
            sneakerVisual.gameObject.SetActive(ActivePower == RunPower.Sneakers && !rigGear);
            UpdateBoard(dt, lean);
            UpdateGetawayView();
            if (motion.Flying) powerVisual.localScale = Vector3.one * (0.94f + 0.10f * Mathf.Sin(Time.time * 38f));
            float flightHeight = motion.Flying ? motion.Height : 0f;
            foreach (HighwayWorld.Item item in world.Items)
            {
                world.UpdateView(item, flightHeight);
                if (CurrentPage == Page.Run) item.Vehicle?.UpdateAudio(item.Distance - distance, item.Speed, SfxVolume, dt);
            }
            police.gameObject.SetActive(PoliceOn);
            float policeDistance = distance - gap;
            if (Intro)
            {
                // The police car skids in from the side street left of the bank and stops behind the runner.
                float u = Mathf.Clamp01((introTime - PoliceArrive) / (PoliceArrived - PoliceArrive));
                float e = 1f - (1f - u) * (1f - u) * (1f - u);
                Vector2 a = new(-26f, -1.0f), b = new(-5f, -0.4f), c = new(0f, PoliceStop);
                Vector2 p = Vector2.Lerp(Vector2.Lerp(a, b, e), Vector2.Lerp(b, c, e), e);
                policeDistance = p.y;
                policeOffset = p.x;
                float yaw = 90f * (1f - e) - 24f * Mathf.Sin(Mathf.PI * e);
                police.SetPositionAndRotation(route.Point(p.y, p.x), route.Rotation(p.y) * Quaternion.Euler(0f, yaw, 0f));
            }
            else
            {
                policeOffset = Mathf.Lerp(policeOffset, motion.LaneOffset * 0.65f, 1f - Mathf.Exp(-3f * dt));
                police.SetPositionAndRotation(route.Point(policeDistance, policeOffset), route.Rotation(policeDistance));
            }
            bool flash = ((int)(Time.time * 6f) & 1) == 0;
            redBeacon.gameObject.SetActive(flash);
            blueBeacon.gameObject.SetActive(!flash);
            bank.gameObject.SetActive(distance < 40f);
            // The robbery already happened: the bank doors stand open.
            leftDoor.localPosition = new Vector3(-0.74f - 1.48f, 1.52f, -0.38f);
            rightDoor.localPosition = new Vector3(0.74f + 1.48f, 1.52f, -0.38f);

            bool portrait = cameraView.aspect < 1f;
            float back = portrait ? 7.4f : 5.7f;
            float height = portrait ? 4.65f : 4.10f;
            // On the jetpack the camera climbs with the runner (and pulls back a little) to show the cash in the air.
            float lift = motion.Flying ? motion.Height : 0f;
            Vector3 cameraPoint = route.Point(distance - back - lift * 0.3f, motion.LaneOffset * 0.38f,
                height + motion.Height * 0.36f + lift * 0.75f);
            float previewDistance = Mathf.Clamp(speed * 0.75f, 8.5f, 15f);
            Vector3 look = route.Point(distance + previewDistance, motion.LaneOffset * 0.41f, 1.02f + lift * 0.55f);
            float fov = (portrait ? 75f : 59f) + (ReducedMotion ? 0f : Mathf.InverseLerp(8f, 24f, speed) * 8f);
            bool cut = snap;
            if (AtBank)
            {
                // Home screen: inside the bank lobby, the runner shows off a stack of cash.
                cameraPoint = route.Point(HomeSpot + (portrait ? 5.9f : 4.7f), portrait ? 0.3f : 0.7f, portrait ? 1.4f : 1.3f);
                look = route.Point(HomeSpot, portrait ? 0.05f : 0.2f, portrait ? 0.78f : 0.8f);
                fov = portrait ? 64f : 44f;
                previewLight.transform.position = route.Point(HomeSpot + 3.3f, -0.9f, 2.5f);
                previewLight.transform.LookAt(point + Vector3.up * 1.1f);
                cut = true;
            }
            else if (CurrentPage == Page.Run && introTime < IntroSeconds + 0.9f)
            {
                int shot = introTime < 1.7f ? 0 : introTime < SirenAt ? 1 : 2;
                Vector3 introPoint, introLook;
                float introFov;
                if (shot == 0)
                {
                    // Facing the bank: the runner bursts out as the van pulls away past the camera.
                    introPoint = route.Point(7.6f, portrait ? 1.2f : 1.9f, 2.2f);
                    introLook = route.Point(Mathf.Max(distance, -6f) - 0.5f, -0.6f, 1.05f);
                    introFov = portrait ? 74f : 56f;
                }
                else if (shot == 1)
                {
                    // Over the shoulder: the van speeds off down the street dropping cash.
                    introPoint = route.Point(distance - 4.6f, 1.0f, 2.7f);
                    introLook = route.Point(distance + 24f, -0.8f, 0.9f);
                    introFov = portrait ? 70f : 50f;
                }
                else
                {
                    // Siren: looking back past the runner as the police car swings in.
                    introPoint = route.Point(distance + 9.5f, portrait ? 1.2f : 3.1f, 2.2f);
                    introLook = route.Point((distance + PoliceStop) * 0.5f - 0.5f, portrait ? -1.4f : -2.0f, 1.0f);
                    introFov = portrait ? 76f : 57f;
                }
                cut |= shot != introShot;
                introShot = shot;
                // After the cutscene, glide from the last shot into the chase camera.
                float chase = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(IntroSeconds, IntroSeconds + 0.9f, introTime));
                cameraPoint = Vector3.Lerp(introPoint, cameraPoint, chase);
                look = Vector3.Lerp(introLook, look, chase);
                fov = Mathf.Lerp(introFov, fov, chase);
                if (chase < 1f) cut = true;
            }
            if (!ReducedMotion && !Intro && distance > PursuitStart && distance < ChaseRevealEnd)
            {
                // Hold both the runner and the police car in view before the first obstacle.
                float reveal = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(PursuitStart, 21f, distance))
                    * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(25f, ChaseRevealEnd, distance)));
                float midpoint = (distance + policeDistance) * 0.5f;
                float wideFrame = Mathf.InverseLerp(0.9f, 1.6f, cameraView.aspect);
                Vector3 pursuitView = route.Point(midpoint - 8f * (1f - wideFrame),
                    Mathf.Lerp(2.2f, 7.2f, wideFrame), Mathf.Lerp(10.5f, 7.4f, wideFrame));
                Vector3 pursuitTarget = (point + police.position) * 0.5f + Vector3.up * 0.8f;
                cameraPoint = Vector3.Lerp(cameraPoint, pursuitView, reveal);
                look = Vector3.Lerp(look, pursuitTarget, reveal);
                fov = Mathf.Lerp(fov, Mathf.Lerp(79f, 69f, wideFrame), reveal);
            }

            if (Crashing)
            {
                // Swing up and to the side so the knocked-down runner stays in view ahead of the police car.
                float view = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(CrashSeconds, CrashSeconds - 0.5f, crashTime));
                Vector3 crashView = route.Point(distance - 3.6f, motion.LaneOffset + (motion.LaneOffset > 0.1f ? -2.4f : 2.4f), 3.3f);
                cameraPoint = Vector3.Lerp(cameraPoint, crashView, view);
                look = Vector3.Lerp(look, avatar.Root.position + Vector3.up * 0.4f, view);
            }
            shake = Mathf.MoveTowards(shake, 0f, dt * 1.6f);
            if (shake > 0f) cameraPoint += UnityEngine.Random.insideUnitSphere * (shake * shake * 0.35f);
            float damping = cut ? 1f : 1f - Mathf.Exp(-dt * 18f);
            cameraView.transform.position = Vector3.Lerp(cameraView.transform.position, cameraPoint, damping);
            cameraView.transform.rotation = Quaternion.Slerp(cameraView.transform.rotation, Quaternion.LookRotation(look - cameraView.transform.position), damping);
            cameraView.fieldOfView = fov;
        }

        Camera sideCamera;

        // A camera just in front of the runner's face.
        Camera FaceCamera()
        {
            Camera face = SideCamera();
            Transform runner = avatar.Root;
            Vector3 head = runner.position + runner.up * 1.58f;
            face.transform.position = head + runner.forward * 1.1f + runner.right * 0.25f;
            face.transform.LookAt(head);
            face.fieldOfView = 28f;
            return face;
        }

        // A camera beside the runner for reviewing poses in profile.
        Camera SideCamera()
        {
            if (sideCamera == null)
            {
                sideCamera = new GameObject("Side camera").AddComponent<Camera>();
                sideCamera.enabled = false;
            }
            sideCamera.fieldOfView = 34f;
            Transform runner = avatar.Root;
            Vector3 middle = route.Point(distance, motion.LaneOffset, motion.Height + 0.9f);
            Vector3 side = route.Rotation(distance) * Vector3.right;
            sideCamera.transform.position = middle + side * 4.6f + Vector3.up * 0.4f;
            sideCamera.transform.LookAt(middle);
            return sideCamera;
        }

        IEnumerator Capture(string folder, string name, Camera view = null, bool withUi = false)
        {
            yield return new WaitForEndOfFrame();
            bool overlay = view == null || withUi;
            if (view == null) view = cameraView;
            int width = Mathf.Max(1, Screen.width);
            int height = Mathf.Max(1, Screen.height);
            RenderTexture destination = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = destination };
            Texture2D screenshot = null;
            RenderTexture before = RenderTexture.active;
            try
            {
                if (RenderPipeline.SupportsRenderRequest(view, request))
                {
                    if (overlay) menus.CaptureCanvas(view);
                    RenderPipeline.SubmitRenderRequest(view, request);
                    RenderTexture.active = destination;
                    screenshot = new Texture2D(width, height, TextureFormat.RGB24, false);
                    screenshot.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                    screenshot.Apply();
                }
                else screenshot = ScreenCapture.CaptureScreenshotAsTexture();
                if (screenshot != null)
                    System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, name + ".png"), screenshot.EncodeToPNG());
            }
            finally
            {
                menus.CaptureCanvas(null);
                RenderTexture.active = before;
                RenderTexture.ReleaseTemporary(destination);
                if (screenshot != null) Destroy(screenshot);
            }
        }

        bool InFrame(Vector3 worldPoint)
        {
            Vector3 viewport = cameraView.WorldToViewportPoint(worldPoint);
            return viewport.z > 0f && viewport.x > 0.05f && viewport.x < 0.95f
                && viewport.y > 0.05f && viewport.y < 0.95f;
        }

        static bool VerifyRouteGeometry()
        {
            var test = new HighwayRoute();
            float entry = test.NextJunction;
            Vector3 before = test.Point(entry);
            if (!test.NextIsT || entry < 299f) return false;
            test.Choose(1);
            if (Vector3.Distance(before, test.Point(entry)) > 0.001f) return false;
            if (Vector3.Dot(test.Rotation(entry + HighwayRoute.TurnLength) * Vector3.forward, Vector3.right) < 0.999f) return false;
            float bendStart = entry + HighwayRoute.BendStart;
            float bendEnd = bendStart + HighwayRoute.ChunkLength;
            Vector3 initialDirection = test.Rotation(bendStart) * Vector3.forward;
            Vector3 middleDirection = test.Rotation((bendStart + bendEnd) * 0.5f) * Vector3.forward;
            Vector3 finalDirection = test.Rotation(bendEnd) * Vector3.forward;
            if (Vector3.Angle(initialDirection, middleDirection) < 8f
                || Vector3.Angle(initialDirection, finalDirection) > 0.05f) return false;
            for (float s = bendStart - 1f; s <= bendEnd; s += 0.5f)
            {
                if (Mathf.Abs(Vector3.Distance(test.Point(s), test.Point(s + 0.5f)) - 0.5f) > 0.001f) return false;
                if (Mathf.Abs(Vector3.Distance(test.Point(s, -HighwayRoute.LaneWidth),
                    test.Point(s, HighwayRoute.LaneWidth)) - 2f * HighwayRoute.LaneWidth) > 0.001f) return false;
            }
            entry = test.NextJunction;
            before = test.Point(entry);
            if (test.NextIsT) return false;
            test.Choose(-1);
            return Vector3.Distance(before, test.Point(entry)) <= 0.001f
                && Vector3.Dot(test.Rotation(entry + HighwayRoute.TurnLength) * Vector3.forward, Vector3.forward) > 0.999f;
        }

        bool TestPickups()
        {
            const float tick = 1f / 90f;
            Begin();
            SkipIntro();
            int openingWallet = Wallet;
            int openingStars = Stars;
            int openingGifts = Gifts;

            void SpawnAndCollect(HighwayWorld.Hazard kind)
            {
                world.Spawn(kind, distance, 0);
                HighwayWorld.Item item = world.Items[world.Items.Count - 1];
                TryCollect(item, 0f, 0f, tick);
                if (!item.Used) throw new InvalidOperationException($"Pickup was not collected: {kind}");
            }

            SpawnAndCollect(HighwayWorld.Hazard.Star);
            SpawnAndCollect(HighwayWorld.Hazard.Gift);
            HighwayWorld.Item gift = world.Items[world.Items.Count - 1];
            TryCollect(gift, 0f, 0f, tick);
            bool rewards = RunStars == 2 && Stars == openingStars + 2 && GiftCoins == 20
                && Wallet == openingWallet + 20 && Gifts == openingGifts + 1 && GiftNoticeLeft > 0f;
            string giftSaveKey = "hh.smoke.gift." + Guid.NewGuid().ToString("N");
            try
            {
                profile.Store(giftSaveKey);
                PlayerProfile saved = PlayerProfile.Load(giftSaveKey, migrate: false);
                rewards &= saved.wallet == openingWallet + 20 && saved.stars == openingStars + 2
                    && saved.gifts == openingGifts + 1;
            }
            finally
            {
                PlayerPrefs.DeleteKey(giftSaveKey);
                PlayerPrefs.Save();
            }
            Debug.Log($"[Highway gift reward] persistedAndSingleClaim={rewards}");
            SpawnAndCollect(HighwayWorld.Hazard.Sneakers);
            Jump();
            float apex = 0f;
            for (int i = 0; i < 100; i++)
            {
                motion.Tick(tick);
                apex = Mathf.Max(apex, motion.Height);
            }
            bool sneakers = ActivePower == RunPower.Sneakers && apex > 2.65f && motion.Grounded;

            SpawnAndCollect(HighwayWorld.Hazard.Jetpack);
            for (int i = 0; i < 110; i++) motion.Tick(tick);
            bool altitude = motion.Flying && motion.Height > 4.1f;
            SpawnAndCollect(HighwayWorld.Hazard.Cash);
            bool airborneCoins = Cash == 1;
            ClearPower();
            for (int i = 0; i < 150; i++) motion.Tick(tick);
            bool touchdown = motion.Grounded && !motion.Flying;

            SpawnAndCollect(HighwayWorld.Hazard.Magnet);
            world.Spawn(HighwayWorld.Hazard.Cash, distance + 2.5f, 1);
            HighwayWorld.Item coinItem = world.Items[world.Items.Count - 1];
            for (int i = 0; i < 45 && !coinItem.Used; i++) TryCollect(coinItem, 2.5f, HighwayRoute.LaneWidth, tick);
            bool magnet = coinItem.Pulling && coinItem.Used && Cash == 2;

            // Skateboard from the stock: a double tap rides it, and it absorbs one head-on crash.
            ClearPower();
            int stock = profile.boards;
            profile.boards = 2;
            RegisterTap(new Vector2(100f, 100f));
            RegisterTap(new Vector2(104f, 98f));
            bool board = Riding && Boards == 1;
            world.Spawn(HighwayWorld.Hazard.Vehicle, distance + 1f, Mathf.RoundToInt(motion.LaneOffset / HighwayRoute.LaneWidth));
            HighwayWorld.Item car = world.Items[world.Items.Count - 1];
            Collide(car, 1f, true);
            board &= !Riding && !Crashing && CurrentPage == Page.Run;
            world.Release(car);
            world.Items.RemoveAt(world.Items.Count - 1);
            profile.boards = stock;
            // Upgrades lengthen the power-ups by 2 s per level.
            int level = profile.powerLevels[1];
            profile.powerLevels[1] = 3;
            ActivatePower(RunPower.Jetpack);
            bool upgraded = Mathf.Approximately(PowerLeft, 17f);
            profile.powerLevels[1] = level;
            ClearPower();
            Wallet = openingWallet;
            Stars = openingStars;
            profile.gifts = openingGifts;
            SyncProfile();
            Debug.Log($"[Highway pickups] rewards={rewards} sneakers={sneakers} flight={altitude && touchdown} "
                + $"airborneCoins={airborneCoins} magnet={magnet} board={board} upgradedDuration={upgraded}");
            return rewards && sneakers && altitude && touchdown && airborneCoins && magnet && board && upgraded;
        }

        bool TestMovement()
        {
            const float dt = 1f / 90f;
            motion = new RunnerMotion();
            bool belowThreshold = !TrySwipe(new Vector2(7f, -9f), 30f);
            bool leftSwipe = TrySwipe(new Vector2(-86f, 12f), 30f);
            for (int frame = 0; frame < 70; frame++) motion.Tick(dt);
            bool left = leftSwipe && motion.LaneOffset < -2.79f;
            bool rightSwipe = TrySwipe(new Vector2(70f, 15f), 30f);
            rightSwipe &= TrySwipe(new Vector2(52f, 14f), 30f);
            for (int frame = 0; frame < 70; frame++) motion.Tick(dt);
            bool right = rightSwipe && motion.LaneOffset > 2.79f;

            bool up = TrySwipe(new Vector2(15f, 75f), 30f);
            float apex = 0f;
            bool landed = false;
            for (int frame = 0; frame < 90; frame++)
            {
                landed |= motion.Tick(dt);
                apex = Mathf.Max(apex, motion.Height);
            }
            bool jump = up && landed && motion.Grounded && Mathf.Abs(apex - 1.58f) < 0.025f;
            bool down = TrySwipe(new Vector2(10f, -75f), 30f);
            bool low = motion.Sliding && motion.BodyHeight == RunnerMotion.SlidingHeight;
            for (int frame = 0; frame < 85; frame++) motion.Tick(dt);
            bool slide = down && low && !motion.Sliding && motion.BodyHeight == RunnerMotion.StandingHeight;
            Debug.Log($"[Highway movement] threshold={belowThreshold} left={left} right={right} jump={jump} slide={slide}");
            return belowThreshold && left && right && jump && slide;
        }

        bool TestObstacles()
        {
            Begin();
            bool valid = true;
            foreach (HighwayWorld.Hazard hazard in new[] { HighwayWorld.Hazard.Vehicle, HighwayWorld.Hazard.Barrier,
                HighwayWorld.Hazard.Sign, HighwayWorld.Hazard.Construction, HighwayWorld.Hazard.Cones,
                HighwayWorld.Hazard.Pothole, HighwayWorld.Hazard.Divider })
            {
                motion = new RunnerMotion();
                world.Spawn(hazard, distance, 0);
                HighwayWorld.Item item = world.Items[world.Items.Count - 1];
                valid &= IntersectsHazard(item, 0f) && !IntersectsHazard(item, 15f);
                if (hazard == HighwayWorld.Hazard.Sign)
                    motion.Slide();
                else
                {
                    motion.Jump(4f);
                    for (int frame = 0; frame < 28; frame++) motion.Tick(1f / 90f);
                }
                if (hazard != HighwayWorld.Hazard.Vehicle) valid &= !IntersectsHazard(item, 0f);
                world.Release(item);
                world.Items.RemoveAt(world.Items.Count - 1);
            }

            world.Spawn(HighwayWorld.Hazard.Cash, distance, -1);
            HighwayWorld.Item coin = world.Items[world.Items.Count - 1];
            Transform first = coin.View;
            coin.Pulling = coin.Used = true;
            world.Release(coin);
            world.Items.RemoveAt(world.Items.Count - 1);
            world.Spawn(HighwayWorld.Hazard.Cash, distance + 4f, 1);
            HighwayWorld.Item reused = world.Items[world.Items.Count - 1];
            bool pooling = reused.View == first && !reused.Used && !reused.Pulling && reused.Lane > 0f;
            Debug.Log($"[Highway obstacles] collision={valid} pooling={pooling}");
            return valid && pooling;
        }

        // A head-on hit must stop the runner at the vehicle's front and end the run; a side swipe must bounce back.
        static readonly (float at, string name, RunPower power)[] GearShots =
        {
            (140f, "Board", RunPower.None), (165f, "Magnet", RunPower.Magnet), (230f, "Jetpack", RunPower.Jetpack),
            (300f, "Sneakers", RunPower.Sneakers)
        };
        int smokeVanCoins;
        bool smokeVanGone;

        bool TestCrash()
        {
            Begin();
            SkipIntro();
            distance = 60f;
            nextRow = distance + 1000f;
            motion = new RunnerMotion();
            world.Spawn(HighwayWorld.Hazard.Vehicle, distance + 6f, 0);
            HighwayWorld.Item car = world.Items[world.Items.Count - 1];
            float front = car.Distance - HazardReach(car);
            bool crashed = false, stoppedAtFront = true;
            for (int frame = 0; frame < 400 && CurrentPage == Page.Run; frame++)
            {
                Simulate(1f / 90f);
                crashed |= Crashing;
                stoppedAtFront &= distance <= front + 0.1f;
            }
            // A crash now ends on the "watch an ad to continue?" offer.
            bool frontal = crashed && stoppedAtFront && CurrentPage == (AdsEnabled ? Page.Continue : Page.Result);

            Begin();
            SkipIntro();
            distance = 60f;
            nextRow = distance + 1000f;
            motion = new RunnerMotion();
            world.Spawn(HighwayWorld.Hazard.Vehicle, distance + 0.5f, 1);
            float gapBefore = gap;
            motion.SwitchLane(1);
            bool stumbled = false;
            for (int frame = 0; frame < 60 && CurrentPage == Page.Run; frame++)
            {
                Simulate(1f / 90f);
                stumbled |= stumbleTime > 0f;
            }
            bool side = stumbled && !Crashing && CurrentPage == Page.Run && gap < gapBefore
                && Mathf.Abs(motion.LaneOffset) < HighwayRoute.LaneWidth * 0.5f;
            Debug.Log($"[Highway crash] frontal={frontal} stoppedAtFront={stoppedAtFront} side={side}");
            Show(Page.Home);
            return frontal && side;
        }

        bool TestProfile()
        {
            string key = "hh.smoke." + Guid.NewGuid().ToString("N");
            try
            {
                var blank = new PlayerProfile();
                blank.wallet = -99;
                blank.outfits = 0;
                blank.runner = 2;
                blank.sfxVolume = 8f;
                blank.musicVolume = 0.36f;
                blank.RecordRun(340, 700);
                blank.RecordRun(190, 330);
                int today = PlayerProfile.Today;
                bool daily = blank.ClaimDaily(today - 1) == 40 && blank.ClaimDaily(today) == 50 && blank.ClaimDaily(today) == 0;
                blank.Store(key);
                PlayerProfile read = PlayerProfile.Load(key, migrate: false);
                bool roundTrip = read.wallet == 0 && read.outfits == 1 && read.runner == 0
                    && read.scores[0] == 700 && read.scores[1] == 330 && read.totalDistance == 530
                    && read.dailyStreak == 2 && !read.DailyAvailable(today)
                    && Mathf.Approximately(read.sfxVolume, 1f) && Mathf.Approximately(read.musicVolume, 0.36f);
                PlayerPrefs.SetString(key, "{this is not json");
                bool recovery = PlayerProfile.Load(key, migrate: false).outfits == 1;
                Debug.Log($"[Highway profile] daily={daily} roundTrip={roundTrip} corruptionRecovery={recovery}");
                return daily && roundTrip && recovery;
            }
            finally
            {
                PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save();
            }
        }

        void GuideTestRun(ref int lane, int junction)
        {
            while (stressRows.TryPeek(out var previous) && distance > previous.distance + 8.5f) stressRows.Dequeue();
            if (stressRows.TryPeek(out var row) && row.distance - distance < 13f && row.lane != lane)
            {
                motion.SwitchLane(Math.Sign(row.lane - lane));
                lane = row.lane;
            }

            if (ChoosingRoute && RouteChoice == 0)
            {
                int exit = JunctionIsT ? (junction % 3 == 0 ? 1 : -1) : (junction % 4 == 0 ? 0 : 1);
                if (exit != 0) ChooseRoute(exit);
            }
        }

        IEnumerator RenderedBenchmark()
        {
            float duration = sustainedBenchmark ? SustainedBenchmarkSeconds : BenchmarkSeconds;
            int targetDistance = sustainedBenchmark ? 1700 : 450;
            yield return null;
            Begin();
            var timings = new System.Collections.Generic.List<float>(Mathf.CeilToInt(duration * 60f));
            float started = Time.realtimeSinceStartup;
            float nextReport = 10f;
            int frameCount = 0;
            bool roadReady = true;
            int maxSections = 0, maxCrossings = 0, maxActors = 0;
            float peakStreamMs = 0f;
            int collectionsAtStart = GC.CollectionCount(0);
            int collections = collectionsAtStart;
            long managedStart = GC.GetTotalMemory(false);
            Debug.Log($"[Highway benchmark] started seed=32 duration={duration} size={Screen.width}x{Screen.height} quality={GraphicsQuality}");
            while (Time.realtimeSinceStartup - started < duration && CurrentPage == Page.Run)
            {
                GuideTestRun(ref benchmarkLane, Mathf.RoundToInt((route.NextJunction - 120f) / HighwayRoute.JunctionSpacing));
                benchmarkStreamMs = benchmarkUpdateMs = 0f;
                double frameStarted = Time.realtimeSinceStartupAsDouble;
                yield return null;
                float ms = (float)((Time.realtimeSinceStartupAsDouble - frameStarted) * 1000d);
                timings.Add(ms);
                frameCount++;
                // The next uncommitted turn is generated separately from the selected route.
                float committedRoad = Mathf.Min(distance + 8f, route.NextJunction - 0.05f);
                roadReady &= world.HasRoadAt(distance) && world.HasRoadAt(committedRoad);
                maxSections = Mathf.Max(maxSections, world.ActiveSections);
                maxCrossings = Mathf.Max(maxCrossings, world.ActiveCrossings);
                maxActors = Mathf.Max(maxActors, world.Items.Count);
                peakStreamMs = Mathf.Max(peakStreamMs, benchmarkStreamMs);
                int currentCollections = GC.CollectionCount(0);
                if (ms > 90f)
                    Debug.Log($"[Highway benchmark stall] frame={frameCount} distance={Distance} frameMs={ms:F1} "
                        + $"updateMs={benchmarkUpdateMs:F2} streamMs={benchmarkStreamMs:F2} gc={currentCollections - collections}");
                collections = currentCollections;
                float elapsed = Time.realtimeSinceStartup - started;
                if (elapsed >= nextReport)
                {
                    Debug.Log($"[Highway benchmark] elapsed={elapsed:F1} distance={Distance} frames={frameCount} scenery={world.SceneryReuses}");
                    nextReport += 10f;
                }
            }

            float total = Time.realtimeSinceStartup - started;
            timings.Sort();
            bool valid = total >= duration && Distance >= targetDistance && CurrentPage == Page.Run && timings.Count > 0
                && roadReady && world.DeferredSceneryFrames > 0 && trafficRowsValid && generatedRows > 15
                && world.BendMarkerSections >= 1 && maxSections <= 11 && maxCrossings <= 2 && maxActors <= 105;
            if (timings.Count > 0)
            {
                int p95 = Mathf.RoundToInt((timings.Count - 1) * 0.95f);
                Debug.Log($"[Highway benchmark scenery] roadReady={roadReady} deferredFrames={world.DeferredSceneryFrames} peakStreamMs={peakStreamMs:F2}");
                Debug.Log($"[Highway benchmark capacity] sections={maxSections} crossings={maxCrossings} actors={maxActors}");
                Debug.Log($"[Highway benchmark traffic] rows={generatedRows} safe={trafficRowsValid} collisions={obstacleHits} bendMarkers={world.BendMarkerSections}");
                Debug.Log($"[Highway benchmark memory] collections={collections - collectionsAtStart} managedDelta={GC.GetTotalMemory(false) - managedStart}");
                Debug.Log($"[Highway benchmark result] pass={valid} distance={Distance} seconds={total:F2} frames={frameCount} "
                    + $"fps={frameCount / total:F2} medianMs={timings[timings.Count / 2]:F2} p95Ms={timings[p95]:F2} maxMs={timings[timings.Count - 1]:F2}");
            }
            if (CurrentPage == Page.Run) Show(Page.Pause);
            // Desktop benchmark runs end on their own with the result as the exit code.
            if (!Application.isMobilePlatform) Application.Quit(valid ? 0 : 1);
        }

        IEnumerator StressTest()
        {
            const float step = 1f / 90f;
            bool success = true;
            AudioListener.pause = true;
            foreach (int seed in new[] { 32, 227, 9901, 12540 })
            {
                Begin();
                random = new System.Random(seed);
                int lane = 0;
                int maxSections = 0, maxItems = 0, maxCrossings = 0, frames = 0, junction = 0;
                int initialReuses = world.SceneryReuses;
                bool continuity = true;
                float lastJunction = route.NextJunction;
                Vector3 last = route.Point(distance);
                while (distance < 2400f && CurrentPage == Page.Run)
                {
                    GuideTestRun(ref lane, junction);
                    Simulate(step);
                    if (lastJunction != route.NextJunction)
                    {
                        junction++;
                        lastJunction = route.NextJunction;
                    }

                    Vector3 point = route.Point(distance);
                    continuity &= Mathf.Abs(Vector3.Distance(point, last) - speed * step) < 0.007f;
                    last = point;
                    maxSections = Mathf.Max(maxSections, world.ActiveSections);
                    maxItems = Mathf.Max(maxItems, world.Items.Count);
                    maxCrossings = Mathf.Max(maxCrossings, world.ActiveCrossings);
                    if (++frames % 200 == 0) yield return null;
                }

                bool clean = distance >= 2400f && CurrentPage == Page.Run && continuity && junction >= 4
                    && maxSections <= 11 && maxItems <= 105 && maxCrossings <= 2
                    && world.SceneryReuses - initialReuses >= 100
                    && trafficRowsValid && generatedRows > 40;
                Debug.Log($"[Highway stress] seed={seed} distance={Distance} junctions={junction} continuity={continuity} "
                    + $"rows={generatedRows} safeRows={trafficRowsValid} collisions={obstacleHits} sections={maxSections} actors={maxItems} crossings={maxCrossings} sceneryReuses={world.SceneryReuses - initialReuses} page={CurrentPage} pass={clean}");
                success &= clean;
                yield return null;
            }
            Application.Quit(success ? 0 : 1);
        }

        IEnumerator SmokeTest()
        {
            string[] args = Environment.GetCommandLineArgs();
            int folderIndex = Array.IndexOf(args, "-highway-smoke") + 1;
            string folder = folderIndex < args.Length ? args[folderIndex] : Application.persistentDataPath;
            System.IO.Directory.CreateDirectory(folder);
            bool profileVerified = TestProfile();
            bool movementVerified = TestMovement();
            bool pickupsVerified = TestPickups();
            bool obstaclesVerified = TestObstacles();
            bool crashVerified = TestCrash();
            // The cartoon look intentionally drops the photographic reflection cubemap.
            bool reflectionVerified = HighwayStyle.Ready || RenderSettings.customReflectionTexture is Cubemap;
            Debug.Log($"[Highway lighting] reflection={reflectionVerified} cartoon={HighwayStyle.Ready}");
            bool trafficVerified = world.TrafficArtReady && world.CityMaterialsReady && reflectionVerified;
            bool audioVerified = menuTheme != null && chaseTheme != null && pursuitAudio.clip != null && jetpackAudio.clip != null
                && streetAudio.clip != null && world.TrafficAudioReady && Array.TrueForAll(steps, clip => clip != null)
                && landing != null && vehicleImpact != null && rewardCue != null && powerCue != null && cashCount != null && Array.TrueForAll(cashFlicks, clip => clip != null);
            bool savedMusic = Music;
            float savedMusicVolume = MusicVolume;
            float savedEffectsVolume = SfxVolume;
            Music = true;
            profile.musicVolume = 0.8f;
            profile.sfxVolume = 0.8f;
            ApplyAudio();
            bool musicPlayed = soundtrack.isPlaying;
            profile.musicVolume = 0f;
            ApplyAudio();
            bool musicPaused = !soundtrack.isPlaying;
            profile.musicVolume = 0.8f;
            ApplyAudio();
            bool musicResumed = soundtrack.isPlaying;
            profile.sfxVolume = 0f;
            ApplyAudio();
            Sound(click);
            bool effectsMuted = !effects.isPlaying && soundtrack.isPlaying;
            Debug.Log($"[Highway audio controls] musicStarted={musicPlayed} zeroMusic={musicPaused} resumed={musicResumed} zeroEffects={effectsMuted}");
            audioVerified &= musicPlayed && musicPaused && musicResumed && effectsMuted;
            Music = savedMusic;
            profile.musicVolume = savedMusicVolume;
            profile.sfxVolume = savedEffectsVolume;
            ApplyAudio();
            Wallet = 1000;
            owned = 1;
            Runner = 0;
            profile.powerLevels = new int[PlayerProfile.PowerUps];
            profile.boardDesigns = 1;
            profile.boardDesign = 0;
            ApplyBoardDesign();
            int boardStock = Boards;
            foreach (Page page in new[] { Page.Home, Page.Characters, Page.Settings, Page.Missions, Page.Daily, Page.Scores })
            {
                Show(page);
                yield return new WaitForSeconds(0.18f);
                yield return Capture(folder, page.ToString());
                if (page == Page.Home) yield return Capture(folder, "RookFace", FaceCamera());
            }
            for (int tab = 0; tab < 4; tab++)
            {
                SetShopTab(tab);
                yield return new WaitForSeconds(0.12f);
                yield return Capture(folder, "Shop" + tab);
            }
            Show(Page.Characters);
            bool solesVerified = Mathf.Abs(avatar.PreviewSoleHeight() - RunnerPreviewFloor - 0.006f) < 0.003f;
            Quaternion front = avatar.Root.rotation;
            TurnRunnerPreview();
            bool previewVerified = PreviewBack && Mathf.Abs(Quaternion.Angle(front, avatar.Root.rotation) - 180f) < 0.01f;
            yield return Capture(folder, "RookBack");
            TurnRunnerPreview();
            previewVerified &= !PreviewBack && Quaternion.Angle(front, avatar.Root.rotation) < 0.01f;
            BrowseRunner(1);
            SelectRunner(PreviewRunner);
            SelectRunner(PreviewRunner);
            bool rigVerified = avatar.RigActive;
            solesVerified &= Mathf.Abs(avatar.PreviewSoleHeight() - RunnerPreviewFloor - 0.006f) < 0.003f;
            yield return Capture(folder, "Jade");
            TurnRunnerPreview();
            yield return Capture(folder, "JadeBack");
            // Two runners: browsing past the girl wraps back to the boy and keeps the back view.
            BrowseRunner(1);
            previewVerified &= PreviewRunner == 0 && PreviewBack && Mathf.Abs(Quaternion.Angle(front, avatar.Root.rotation) - 180f) < 0.01f;
            solesVerified &= Mathf.Abs(avatar.PreviewSoleHeight() - RunnerPreviewFloor - 0.006f) < 0.003f;
            TurnRunnerPreview();
            rigVerified &= avatar.RigActive;
            BrowseRunner(-1);
            // Shop: two power-up levels, one skateboard and the Flame deck.
            UpgradePower(1);
            UpgradePower(1);
            BuyBoard();
            ChooseBoardDesign(1);
            bool storeVerified = Runner == 1 && HasOutfit(1) && PowerLevel(1) == 2 && Mathf.Approximately(PowerSeconds(1), 15f)
                && HasBoardDesign(1) && BoardDesign == 1 && Boards == boardStock + 1 && Wallet == 210;
            Debug.Log($"[Highway shop] wallet={Wallet} jetpackLevel={PowerLevel(1)} boards={Boards} deck={BoardDesign} verified={storeVerified}");
            // Test-mode cash purchase: pick a pack, pay, cash arrives after processing.
            SetShopTab(4);
            yield return new WaitForSeconds(0.12f);
            yield return Capture(folder, "Shop4");
            int beforePurchase = Wallet;
            OpenCheckout(1);
            yield return new WaitForSeconds(0.12f);
            yield return Capture(folder, "Checkout");
            PayTest();
            bool purchaseVerified = CheckoutState == Checkout.Processing && Wallet == beforePurchase;
            yield return new WaitUntil(() => CheckoutState == Checkout.Approved);
            yield return new WaitForSeconds(0.1f);
            yield return Capture(folder, "CheckoutDone");
            purchaseVerified &= Wallet == beforePurchase + 5000;
            Debug.Log($"[Highway purchase] testCheckout={purchaseVerified} wallet={Wallet}");
            storeVerified &= purchaseVerified;
            Wallet = beforePurchase;
            // Watch-for-cash ads: three a day pay out, a fourth is refused.
            int beforeAds = Wallet;
            for (int ad = 0; ad < DailyAds + 1; ad++)
            {
                WatchCashAd();
                if (!AdShowing) break;
                yield return new WaitForSecondsRealtime(0.6f);
                if (ad == 0) yield return Capture(folder, "AdTest");
                menus.CloseTestAd();
                yield return null;
            }
            bool dailyAdsVerified = Wallet == beforeAds + DailyAds * AdCashReward && DailyAdsLeft == 0 && !AdShowing;
            yield return Capture(folder, "ShopAds");
            Debug.Log($"[Highway ads] dailyCash={dailyAdsVerified} wallet={Wallet} left={DailyAdsLeft}");
            storeVerified &= dailyAdsVerified;
            Wallet = beforeAds;
            Show(Page.Home);
            yield return new WaitForSeconds(0.15f);
            yield return Capture(folder, "HomeJade");

            ReducedMotion = false;
            Begin();
            foreach ((float at, string shot) in new[] { (0.35f, "Intro1"), (1.15f, "Intro2"), (2.3f, "Intro3"), (3.45f, "Intro4"), (4.3f, "Intro5") })
            {
                yield return new WaitUntil(() => introTime >= at || CurrentPage != Page.Run);
                yield return Capture(folder, shot);
            }
            bool introVerified = vanCoins >= 15 && police.gameObject.activeSelf && Mathf.Abs(distance - IntroStop) < 0.01f;
            yield return new WaitUntil(() => !Intro || CurrentPage != Page.Run);
            introVerified &= launch > 0f && gap > 4f && pursuitAudio.clip != null;
            Debug.Log($"[Highway intro] vanCash={vanCoins} police={police.gameObject.activeSelf} gap={gap:F1} verified={introVerified}");
            Slide();
            yield return new WaitForSeconds(0.36f);
            yield return Capture(folder, "Slide");
            yield return new WaitUntil(() => Distance >= 9 || CurrentPage != Page.Run);
            yield return Capture(folder, "Getaway");
            yield return new WaitUntil(() => Distance >= 23 || CurrentPage != Page.Run);
            bool chaseFramed = police.gameObject.activeSelf
                && InFrame(avatar.Root.position + Vector3.up)
                && InFrame(police.position + Vector3.up);
            Debug.Log($"[Highway smoke] Pursuit framing: {chaseFramed}");
            yield return Capture(folder, "Pursuit");
            Show(Page.Pause);
            int pausedDistance = Distance;
            Show(Page.Settings);
            yield return new WaitForSeconds(0.16f);
            CloseSettings();
            bool pauseVerified = CurrentPage == Page.Pause && Distance == pausedDistance;
            Show(Page.Run);
            // Skateboard from the shop stock absorbs a head-on hit instead of ending the run.
            int boardsBefore = Boards;
            UseBoard();
            bool guardVerified = Riding && Boards == boardsBefore - 1;
            world.Spawn(HighwayWorld.Hazard.Vehicle, distance + 1f, Mathf.RoundToInt(motion.LaneOffset / HighwayRoute.LaneWidth));
            HighwayWorld.Item boardTest = world.Items[world.Items.Count - 1];
            Collide(boardTest, 1f, true);
            guardVerified &= !Riding && !Crashing && CurrentPage == Page.Run;
            world.Release(boardTest);
            world.Items.RemoveAt(world.Items.Count - 1);
            world.Spawn(HighwayWorld.Hazard.Gift, distance, 0);
            TryCollect(world.Items[world.Items.Count - 1], 0f, motion.LaneOffset, 0f);
            yield return new WaitForSeconds(0.22f);
            yield return Capture(folder, "GiftReward");
            bool faceShot = false, junctionShot = false, cornerShot = false, bendShot = false, bridgeShot = false, underpassApproachShot = false, underpassShot = false, tramShot = false, strideShot = false, strideRearShot = false, getawayChecked = false;
            int gearShots = 0;
            var frameTimes = new System.Collections.Generic.List<float>(4096);
            while (CurrentPage == Page.Run && Distance < 420)
            {
                cooldown = 1f;
                frameTimes.Add(Time.unscaledDeltaTime * 1000f);
                if (!underpassApproachShot && Distance >= 49)
                {
                    underpassApproachShot = true;
                    yield return Capture(folder, "UnderpassPortal");
                }
                if (!underpassShot && Distance >= 73)
                {
                    underpassShot = true;
                    yield return Capture(folder, "Underpass");
                }
                if (!bridgeShot && Distance >= 184)
                {
                    bridgeShot = true;
                    yield return Capture(folder, "Bridge");
                    yield return new WaitUntil(() => Distance >= 196 || CurrentPage != Page.Run);
                    yield return Capture(folder, "CanalCrossing");
                }
                if (!faceShot && Distance >= 60)
                {
                    // Close-ups of the face from the front while running, to check skin shading.
                    faceShot = true;
                    yield return Capture(folder, "RunFace", FaceCamera());
                    yield return null;
                    yield return Capture(folder, "RunFace2", FaceCamera());
                }
                if (!strideShot && Distance >= 25)
                {
                    // Consecutive frames of the run cycle for reviewing the stride (side, then rear view).
                    strideShot = true;
                    var side = new GameObject("Stride camera").AddComponent<Camera>();
                    side.enabled = false;
                    side.fieldOfView = 30f;
                    for (int frame = 0; frame < 12; frame++)
                    {
                        Transform runner = avatar.Root;
                        side.transform.position = runner.position + runner.right * 4.2f + Vector3.up * 1.0f;
                        side.transform.LookAt(runner.position + Vector3.up * 0.9f);
                        yield return Capture(folder, "StrideSide" + frame.ToString("00"), side);
                    }
                    Destroy(side.gameObject);
                }
                if (gearShots < GearShots.Length && Distance >= GearShots[gearShots].at)
                {
                    // Showcase each power-up on the runner for visual QA.
                    var shot = GearShots[gearShots++];
                    if (shot.name == "Board") BoardLeft = 3f;
                    else ActivatePower(shot.power, 3f);
                    yield return new WaitForSeconds(shot.name == "Jetpack" ? 1.1f : 0.45f);
                    yield return Capture(folder, shot.name);
                    if (shot.name == "Board")
                    {
                        // Motorcycle jump: capture the backflip from the chase camera and from the side.
                        BoardLeft = 3f;
                        Jump();
                        yield return new WaitUntil(() => !motion.Grounded);
                        yield return new WaitUntil(() => motion.AirProgress > 0.4f || motion.Grounded);
                        yield return Capture(folder, "BikeFlip");
                        yield return Capture(folder, "BikeFlipSide", SideCamera());
                        yield return new WaitUntil(() => motion.Grounded);
                        yield return Capture(folder, "BikeSide", SideCamera());
                    }
                    if (shot.name == "Jetpack") yield return Capture(folder, "JetpackSide", SideCamera());
                    if (shot.name != "Board") ClearPower();
                }
                if (!getawayChecked && Distance >= 160)
                {
                    getawayChecked = true;
                    smokeVanCoins = vanCoins;
                    smokeVanGone = vanGone;
                }
                if (!strideRearShot && Distance >= 330)
                {
                    strideRearShot = true;
                    for (int frame = 0; frame < 12; frame++)
                        yield return Capture(folder, "StrideRear" + frame.ToString("00"));
                }
                if (!bendShot && Distance >= 398)
                {
                    bendShot = true;
                    yield return Capture(folder, "HighwayBend");
                }
                if (!tramShot && Distance >= 203)
                {
                    tramShot = true;
                    yield return Capture(folder, "Tram");
                }
                if (!junctionShot && Distance >= 267)
                {
                    junctionShot = true;
                    yield return Capture(folder, "Junction");
                }
                if (!cornerShot && Distance >= 288)
                {
                    cornerShot = true;
                    yield return Capture(folder, "JunctionCorner");
                }
                if (ChoosingRoute && RouteChoice == 0) ChooseRoute(JunctionIsT ? -1 : 1);
                yield return null;
            }
            yield return Capture(folder, "Highway");
            frameTimes.Sort();
            if (frameTimes.Count > 0)
                Debug.Log($"[Highway frames] count={frameTimes.Count} medianMs={frameTimes[frameTimes.Count / 2]:F2} "
                    + $"p95Ms={frameTimes[Mathf.Min(frameTimes.Count - 1, Mathf.RoundToInt(frameTimes.Count * 0.95f))]:F2}");
            // The first junction (300 m) is a T: the run must have turned 90 degrees after it.
            bool turned = Vector3.Dot(route.Rotation(250f) * Vector3.forward, Vector3.forward) > 0.999f
                && Mathf.Abs(Vector3.Dot(route.Rotation(distance) * Vector3.forward, Vector3.forward)) < 0.2f;
            bool routeVerified = VerifyRouteGeometry() && turned;
            bool cityVerified = world.CrossingsCleared >= 1 && world.TramsCleared >= 1 && world.BridgeSections >= 2 && world.Underpasses >= 2
                && world.BendMarkerSections >= 1;
            bool tramPlayback = world.TramRollPlayed && world.TramBellPlayed;
            Debug.Log($"[Highway transit audio] roll={world.TramRollPlayed} bell={world.TramBellPlayed}");
            audioVerified &= tramPlayback;
            Debug.Log($"[Highway sound] music={soundtrack.clip != null} street={streetAudio.clip != null} engines={world.TrafficAudioReady}");
            Debug.Log($"[Highway city] crossings={world.CrossingsCleared} trams={world.TramsCleared} bridges={world.BridgeSections} underpasses={world.Underpasses} bendMarkers={world.BendMarkerSections}");
            bool openingVerified = tookHaul && runFootfalls > 20 && avatar.VerifyFootPlant();
            Debug.Log($"[Highway opening] haul={tookHaul} footsteps={runFootfalls}");
            // End the run with a real head-on crash so the knock-down can be reviewed frame by frame.
            ClearPower();
            BoardLeft = 0f;
            gap = 3f;
            cooldown = 0f;
            world.Spawn(HighwayWorld.Hazard.Vehicle, distance + 5f, Mathf.RoundToInt(motion.LaneOffset / HighwayRoute.LaneWidth));
            yield return new WaitUntil(() => Crashing || CurrentPage != Page.Run);
            foreach (float wait in new[] { 0.05f, 0.2f, 0.3f, 0.4f })
            {
                yield return new WaitForSeconds(wait);
                if (CurrentPage == Page.Run) yield return Capture(folder, "Crash" + Mathf.RoundToInt(crashTime * 100f).ToString("000"));
            }
            float crashDeadline = Time.time + 4f;
            yield return new WaitUntil(() => CurrentPage != Page.Run || Time.time > crashDeadline);
            // Continue offer: watch the ad, get back up, then a second crash goes straight to the result.
            // With ads switched off the first crash already shows the result.
            bool continueVerified = CurrentPage == (AdsEnabled ? Page.Continue : Page.Result);
            if (AdsEnabled)
            {
            yield return Capture(folder, "Continue");
            WatchContinueAd();
            yield return new WaitForSecondsRealtime(0.6f);
            menus.CloseTestAd();
            yield return null;
            continueVerified &= CurrentPage == Page.Run && revived && !Crashing;
            yield return new WaitForSeconds(0.4f);
            yield return Capture(folder, "Revived");
            cooldown = 0f;
            gap = 3f;
            world.Spawn(HighwayWorld.Hazard.Vehicle, distance + 6f, Mathf.RoundToInt(motion.LaneOffset / HighwayRoute.LaneWidth));
            crashDeadline = Time.time + 6f;
            yield return new WaitUntil(() => CurrentPage != Page.Run || Time.time > crashDeadline);
            continueVerified &= CurrentPage == Page.Result;
            }
            Debug.Log($"[Highway ads] continue={continueVerified}");
            int distanceReached = Distance;
            int cashCollected = Cash;
            bool resultVerified = continueVerified && CurrentPage == Page.Result && Wallet == 210 + cashCollected + GiftCoins && Best >= distanceReached;
            yield return Capture(folder, "Result");
            Begin();
            bool restartVerified = CurrentPage == Page.Run && Distance == 0 && Cash == 0;
            Debug.Log($"[Highway character preview] rotationAndBrowsing={previewVerified}");
            Debug.Log($"[Highway preview soles] grounded={solesVerified}");
            rigVerified &= previewVerified && solesVerified;
            Debug.Log($"[Highway smoke] audio={audioVerified} rig={rigVerified} traffic={trafficVerified} purchase={storeVerified} framing={chaseFramed} "
                + $"pause={pauseVerified} guard={guardVerified} result={resultVerified} restart={restartVerified} "
                + $"route={routeVerified} distance={distanceReached} cash={cashCollected}");
            Debug.Log($"[Highway getaway] spilledCoins={smokeVanCoins} gone={smokeVanGone}");
            Debug.Log($"[Highway checks] profile={profileVerified} movement={movementVerified} pickups={pickupsVerified} obstacles={obstaclesVerified} "
                + $"crash={crashVerified} city={cityVerified} opening={openingVerified} intro={introVerified} board={guardVerified}");
            Application.Quit(smokeVanCoins >= 15 && smokeVanGone && introVerified && profileVerified && movementVerified && pickupsVerified && obstaclesVerified && crashVerified && cityVerified && openingVerified && audioVerified && rigVerified && trafficVerified && storeVerified && chaseFramed && pauseVerified
                && guardVerified && resultVerified && restartVerified && routeVerified && distanceReached >= 420 && cashCollected > 0 ? 0 : 1);
        }
    }
}







