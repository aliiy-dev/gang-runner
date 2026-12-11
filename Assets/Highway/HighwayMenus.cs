using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Page = HighwayHeat.HighwayGame.Page;

namespace HighwayHeat
{
    public sealed class HighwayMenus
    {
        // Cartoon interface palette: deep navy ink, sunny yellow primary, vivid blue cards.
        static readonly Color Ink = new Color32(18, 30, 78, 255);
        static readonly Color Paper = new Color32(255, 255, 255, 255);
        static readonly Color Muted = new Color32(196, 222, 255, 255);
        static readonly Color Accent = new Color32(255, 204, 38, 255);
        static readonly Color Card = new Color32(38, 122, 236, 255);
        static readonly Color Brand = new Color32(28, 70, 170, 255);
        static Sprite rounded, logo;
        static readonly string[] ShopTabs = { "BIKES", "UPGRADES", "CHARACTERS", "SKINS", "+ CASH" };
        static readonly string[] RunnerRoles = { "the boy", "the girl" };
        readonly HighwayGame game;
        readonly RectTransform canvas;
        readonly Canvas rootCanvas;
        readonly Font font, displayFont;
        RectTransform screen, banner, adOverlay;
        Text continueTimer;
        // Height of the permanent ad banner along the bottom; every page sits above it.
        const float BannerHeight = 74f;
        Text meters, cash, heat, prompt, powerText, runScore, pickupNotice;
        Image heatFill;
        RectTransform controlsHint, giftReward;
        Text giftRewardValue;
        CanvasGroup giftRewardAlpha;
        int shownDistance, shownCoins, shownStars, shownScore;
        int shownDuration, shownStock;
        HighwayGame.RunPower shownPower;
        int shownBoard = -1;
        Button powerButton, routeLeft, routeRight, routeStraight;

        public HighwayMenus(HighwayGame game)
        {
            this.game = game;
            font = Resources.Load<Font>("Fonts/BarlowSemiCondensed-Regular") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            displayFont = Resources.Load<Font>("Fonts/BarlowSemiCondensed-BoldItalic") ?? font;
            var ui = new GameObject("Highway interface", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            rootCanvas = ui.GetComponent<Canvas>();
            rootCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = ui.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(900, 900);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            canvas = ui.GetComponent<RectTransform>();
            if (Object.FindAnyObjectByType<EventSystem>() == null)
                new GameObject("Event system", typeof(EventSystem), typeof(StandaloneInputModule));
        }

        internal void CaptureCanvas(Camera camera)
        {
            rootCanvas.renderMode = camera == null ? RenderMode.ScreenSpaceOverlay : RenderMode.ScreenSpaceCamera;
            rootCanvas.worldCamera = camera;
            if (camera != null) rootCanvas.planeDistance = camera.nearClipPlane + 0.05f;
            Canvas.ForceUpdateCanvases();
        }

        public void Show(Page page)
        {
            if (screen != null)
            {
                screen.gameObject.SetActive(false);
                Object.Destroy(screen.gameObject);
            }
            screen = Node(canvas, page.ToString());
            Rect safeArea = Screen.safeArea;
            Vector2 dimensions = new(Mathf.Max(1, Screen.width), Mathf.Max(1, Screen.height));
            screen.anchorMin = new Vector2(safeArea.xMin / dimensions.x, safeArea.yMin / dimensions.y);
            screen.anchorMax = new Vector2(safeArea.xMax / dimensions.x, safeArea.yMax / dimensions.y);
            screen.offsetMin = screen.offsetMax = Vector2.zero;
            if (HighwayGame.AdsEnabled)
            {
                Banner();
                screen.offsetMin = new Vector2(0f, BannerHeight);
            }
            switch (page)
            {
                case Page.Home: Home(); break;
                case Page.Run: Hud(); break;
                case Page.Characters: Characters(); break;
                case Page.Store: Store(); break;
                case Page.Checkout: CheckoutPage(); break;
                case Page.Continue: ContinuePage(); break;
                case Page.Lobby: Lobby(); break;
                case Page.Versus: VersusHud(); break;
                case Page.VersusResult: VersusResult(); break;
                case Page.Settings: Settings(); break;
                case Page.Pause: Pause(); break;
                case Page.Result: Result(); break;
                case Page.Missions: Missions(); break;
                case Page.Daily: Daily(); break;
                case Page.Scores: Scores(); break;
            }
        }

        // Home: the runner shows off the loot inside the bank; logo top left, money top right, buttons along the bottom.
        void Home()
        {
            Sprite brand = Logo();
            if (brand != null)
            {
                RectTransform mark = Node(screen, "Gang Runner logo");
                Place(mark, new Vector2(0f, 1f), new Vector2(205f, -138f), new Vector2(370f, 240f));
                Image image = mark.gameObject.AddComponent<Image>();
                image.sprite = brand;
                image.preserveAspect = true;
                image.raycastTarget = false;
            }
            else Label(screen, "GANG RUNNER", Vector2.zero, new Vector2(420, 90), 58, Accent, FontStyle.BoldAndItalic)
                .rectTransform.anchoredPosition = new Vector2(0f, 0f);

            RectTransform money = Panel(screen, "Wallet", new Color(Ink.r, Ink.g, Ink.b, 0.86f));
            Place(money, new Vector2(1f, 1f), new Vector2(-165f, -56f), new Vector2(290f, 66f));
            Label(money, $"$ {game.Wallet:N0}", new Vector2(0f, 1f), new Vector2(270f, 60f), 38, new Color32(138, 236, 120, 255), FontStyle.Bold);
            RectTransform stars = Panel(screen, "Stars", new Color(Ink.r, Ink.g, Ink.b, 0.78f));
            Place(stars, new Vector2(1f, 1f), new Vector2(-165f, -124f), new Vector2(290f, 50f));
            Label(stars, $"{game.Stars:N0} stars   ·   {game.Boards} bikes", Vector2.zero, new Vector2(280f, 46f), 24, Accent, FontStyle.Bold);

            Bottom(Button(screen, "START", Vector2.zero, new Vector2(320f, 96f), game.Begin, true), -165f, 232f);
            Bottom(Button(screen, "MULTIPLAYER", Vector2.zero, new Vector2(300f, 96f), game.OpenLobby, true), 160f, 232f);
            Bottom(Button(screen, "SHOP", Vector2.zero, new Vector2(300f, 70f), () => game.SetShopTab(0)), -160f, 132f);
            Bottom(Button(screen, "CHARACTERS", Vector2.zero, new Vector2(300f, 70f), () => game.Show(Page.Characters)), 160f, 132f);
            string[] small = { "Missions", "Daily", "Settings", "Scores" };
            Page[] pages = { Page.Missions, Page.Daily, Page.Settings, Page.Scores };
            for (int i = 0; i < small.Length; i++)
            {
                Page page = pages[i];
                Bottom(Button(screen, small[i], Vector2.zero, new Vector2(204f, 58f), () => game.Show(page)), -327f + i * 218f, 46f);
            }
        }

        static void Bottom(Button button, float x, float y)
            => Place(button.GetComponent<RectTransform>(), new Vector2(0.5f, 0f), new Vector2(x, y), button.GetComponent<RectTransform>().sizeDelta);

        static Sprite Logo()
        {
            if (logo != null) return logo;
            Texture2D texture = Resources.Load<Texture2D>("Art/GangRunnerLogo");
            if (texture == null) return null;
            logo = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), Vector2.one * 0.5f, 100f);
            return logo;
        }

        RectTransform Modal(string title, string subtitle, float height)
        {
            Image dim = screen.gameObject.AddComponent<Image>();
            dim.color = new Color32(7, 13, 26, 157);
            RectTransform panel = Panel(screen, title, Ink);
            Place(panel, Vector2.one * 0.5f, Vector2.zero, new Vector2(740, height));
            Label(panel, title, new Vector2(0, height * 0.5f - 75), new Vector2(630, 75), 52, Paper, FontStyle.BoldAndItalic);
            if (!string.IsNullOrEmpty(subtitle))
                Label(panel, subtitle, new Vector2(0, height * 0.5f - 134), new Vector2(640, 46), 24, Muted);
            return panel;
        }

        void Characters()
        {
            RectTransform panel = Panel(screen, "Character selection", new Color32(13, 21, 37, 245));
            Place(panel, new Vector2(0.5f, 0f), new Vector2(0, 191), new Vector2(740, 344));
            int choice = game.PreviewRunner;
            Label(panel, game.Runners[choice].ToUpperInvariant(), new Vector2(0, 116), new Vector2(480, 74),
                57, Paper, FontStyle.BoldAndItalic);
            Label(panel, $"{RunnerRoles[choice]}    ·    Wallet $ {game.Wallet:N0}", new Vector2(0, 64),
                new Vector2(580, 34), 26, Muted);
            Button(panel, "<", new Vector2(-295, 105), new Vector2(81, 75), () => game.BrowseRunner(-1));
            Button(panel, ">", new Vector2(295, 105), new Vector2(81, 75), () => game.BrowseRunner(1));
            Text turnLabel = null;
            Button turn = Button(panel, game.PreviewBack ? "View front" : "View back",
                new Vector2(0f, 28f), new Vector2(204f, 36f), () =>
                {
                    game.TurnRunnerPreview();
                    turnLabel.text = game.PreviewBack ? "View front" : "View back";
                });
            turnLabel = turn.GetComponentInChildren<Text>();
            string action = choice == game.Runner ? "EQUIPPED" : game.HasOutfit(choice) ? "EQUIP"
                : $"UNLOCK   $ {game.OutfitPrices[choice]}";
            Button equip = Button(panel, action, new Vector2(0, -28), new Vector2(540, 64),
                () => game.SelectRunner(choice), true);
            equip.interactable = choice != game.Runner && (game.HasOutfit(choice) || game.Wallet >= game.OutfitPrices[choice]);
            Back(panel, -117);
        }

        // Shop with tabs: skateboards (stock and decks), power-up upgrades, characters, skins (coming soon).
        void Store()
        {
            RectTransform panel = Modal("SHOP", $"Wallet   $ {game.Wallet:N0}", 780);
            for (int tab = 0; tab < ShopTabs.Length; tab++)
            {
                int choice = tab;
                Button(panel, ShopTabs[tab], new Vector2(-276f + tab * 138f, 190f), new Vector2(132f, 54f),
                    () => game.SetShopTab(choice), game.ShopTab == tab);
            }
            switch (game.ShopTab)
            {
                case 0: BoardsTab(panel); break;
                case 1: UpgradesTab(panel); break;
                case 2: CharactersTab(panel); break;
                case 4: CashTab(panel); break;
                default:
                    Label(panel, "SKINS", new Vector2(0f, 60f), new Vector2(600f, 70f), 46, Paper, FontStyle.BoldAndItalic);
                    Label(panel, "Coming soon", new Vector2(0f, -4f), new Vector2(600f, 50f), 32, Accent, FontStyle.Bold);
                    break;
            }
            Back(panel, -330f);
        }

        // One shop line: a name and detail on the left, an action button on the right.
        Button ShopRow(RectTransform panel, float y, string title, string detail, string action, bool enabled,
            UnityEngine.Events.UnityAction buy, Color? swatch = null)
        {
            RectTransform row = Panel(panel, title, new Color(Card.r, Card.g, Card.b, 0.35f));
            Place(row, Vector2.one * 0.5f, new Vector2(0f, y), new Vector2(690f, 70f));
            float x = -118f;
            if (swatch.HasValue)
            {
                RectTransform chip = Panel(row, "Deck colour", swatch.Value);
                Place(chip, Vector2.one * 0.5f, new Vector2(-312f, 0f), new Vector2(44f, 44f));
                x = -90f;
            }
            Text name = Label(row, title, new Vector2(x, 12f), new Vector2(400f, 36f), 27, Paper, FontStyle.Bold);
            name.alignment = TextAnchor.MiddleLeft;
            Text info = Label(row, detail, new Vector2(x, -17f), new Vector2(400f, 28f), 20, Muted);
            info.alignment = TextAnchor.MiddleLeft;
            Button button = Button(row, action, new Vector2(232f, 0f), new Vector2(210f, 54f), buy, enabled);
            button.interactable = enabled;
            return button;
        }

        void BoardsTab(RectTransform panel)
        {
            ShopRow(panel, 108f, $"MOTORCYCLE   x{game.Boards}", "Double-tap in a run: ride faster, survive one crash",
                $"BUY  $ {HighwayGame.BoardPrice}", game.Wallet >= HighwayGame.BoardPrice, game.BuyBoard);
            for (int i = 0; i < HighwayGame.BoardNames.Length; i++)
            {
                int design = i;
                bool owned = game.HasBoardDesign(i);
                string action = game.BoardDesign == i ? "EQUIPPED" : owned ? "EQUIP" : $"$ {HighwayGame.BoardPrices[i]}";
                bool enabled = game.BoardDesign != i && (owned || game.Wallet >= HighwayGame.BoardPrices[i]);
                ShopRow(panel, 26f - i * 78f, HighwayGame.BoardNames[i].ToUpperInvariant() + " BIKE",
                    owned ? "Owned" : "Motorcycle paint", action, enabled, () => game.ChooseBoardDesign(design), HighwayGame.BoardColor(i));
            }
        }

        // Buy game cash with a bank card. Test mode: the checkout is simulated and nothing is charged.
        void CashTab(RectTransform panel)
        {
            Label(panel, "TEST MODE  ·  no real money is charged", new Vector2(0f, 136f), new Vector2(640f, 30f), 22, Accent, FontStyle.Bold);
            int left = game.DailyAdsLeft;
            if (HighwayGame.AdsEnabled)
                ShopRow(panel, 82f, $"FREE $ {HighwayGame.AdCashReward}", $"Watch an ad  ·  {left} of {HighwayGame.DailyAds} left today",
                left > 0 ? "WATCH AD" : "TOMORROW", left > 0, game.WatchCashAd, Accent);
            for (int i = 0; i < HighwayGame.CashPacks.Length; i++)
            {
                int pack = i;
                ShopRow(panel, 4f - i * 76f, $"$ {HighwayGame.CashPacks[i]:N0}", HighwayGame.CashPackNames[i],
                    HighwayGame.CashPackPrices[i], true, () => game.OpenCheckout(pack), new Color32(104, 186, 96, 255));
            }
        }

        // ---- Multiplayer --------------------------------------------------------------------------------------------
        static string Hex(Color32 c) => $"{c.r:X2}{c.g:X2}{c.b:X2}";

        // Lobby: QR code and address for the phones, the four player slots and START.
        void Lobby()
        {
            RectTransform panel = Panel(screen, "Multiplayer lobby", Ink);
            Place(panel, Vector2.one * 0.5f, Vector2.zero, new Vector2(1060f, 760f));
            Label(panel, "MULTIPLAYER RACE", new Vector2(0f, 322f), new Vector2(900f, 70f), 52, Paper, FontStyle.BoldAndItalic);
            if (game.JoinQr != null)
            {
                RectTransform frame = Panel(panel, "QR frame", Paper);
                Place(frame, Vector2.one * 0.5f, new Vector2(-268f, 40f), new Vector2(400f, 400f));
                RectTransform qr = Node(frame, "Join QR");
                Place(qr, Vector2.one * 0.5f, Vector2.zero, new Vector2(384f, 384f));
                RawImage image = qr.gameObject.AddComponent<RawImage>();
                image.texture = game.JoinQr;
                image.raycastTarget = false;
            }
            Label(panel, game.JoinUrl, new Vector2(-268f, -190f), new Vector2(480f, 44f), 30, Accent, FontStyle.Bold);
            Text steps = Label(panel, "1.  Phone on the same Wi-Fi as this computer\n2.  Scan the QR code with the camera\n"
                + "3.  Up to 4 players  ·  race to the finish, phone buttons", new Vector2(240f, 214f), new Vector2(520f, 110f), 23, Muted);
            steps.alignment = TextAnchor.UpperLeft;
            for (int slot = 0; slot < PhoneServer.MaxPlayers; slot++)
            {
                bool on = game.PlayerConnected(slot);
                RectTransform row = Panel(panel, $"Slot {slot + 1}", new Color(Card.r, Card.g, Card.b, on ? 0.55f : 0.22f));
                Place(row, Vector2.one * 0.5f, new Vector2(240f, 104f - slot * 76f), new Vector2(500f, 64f));
                RectTransform chip = Panel(row, "Colour", PhoneServer.Colors[slot]);
                Place(chip, Vector2.one * 0.5f, new Vector2(-206f, 0f), new Vector2(64f, 48f));
                Label(chip, $"P{slot + 1}", Vector2.zero, new Vector2(64f, 48f), 26, Ink, FontStyle.Normal);
                Text name = Label(row, on ? (slot % 2 == 0 ? "ROOK  ·  connected" : "JADE  ·  connected") : "waiting for a phone...",
                    new Vector2(40f, 0f), new Vector2(400f, 44f), 25, on ? Paper : Muted, on ? FontStyle.Bold : FontStyle.Normal);
                name.alignment = TextAnchor.MiddleLeft;
            }
            int players = game.ConnectedPlayers;
            Button start = Button(panel, players > 0 ? $"START  ·  {players} PLAYER{(players > 1 ? "S" : "")}" : "WAITING FOR PLAYERS",
                new Vector2(240f, -232f), new Vector2(500f, 76f), game.StartVersus, true);
            start.interactable = players > 0;
            if (game.MultipleAddresses)
                Button(panel, "Other address", new Vector2(-268f, -246f), new Vector2(260f, 50f), game.NextJoinAddress);
            Button(panel, "Back to menu", new Vector2(0f, -322f), new Vector2(300f, 56f), game.CloseLobby);
            if (!string.IsNullOrEmpty(game.ServerError))
                Label(panel, game.ServerError, new Vector2(0f, -280f), new Vector2(900f, 34f), 22, new Color32(255, 120, 120, 255));
        }

        readonly System.Collections.Generic.List<(Text place, Text cash, Text left, Text state, Image boost)> versusLabels = new();
        readonly System.Collections.Generic.List<RectTransform> trackDots = new();
        RectTransform track;
        Text versusCountdown, versusTimer;

        static string Ordinal(int place) => place switch { 1 => "1st", 2 => "2nd", 3 => "3rd", _ => place + "th" };

        // Race HUD: per player, in that player's part of the screen, position, cash, metres to go, boost meter and a
        // big state line (DOWN 3 / FINISHED 1st). A shared track bar shows everyone's progress to the finish.
        void VersusHud()
        {
            versusLabels.Clear();
            trackDots.Clear();
            var racers = game.Racers;
            for (int i = 0; i < racers.Count; i++)
            {
                Rect rect = game.ViewRect(i);
                RectTransform area = Node(screen, $"P{racers[i].Slot + 1} view");
                area.anchorMin = rect.min;
                area.anchorMax = rect.max;
                area.offsetMin = area.offsetMax = Vector2.zero;
                RectTransform box = Panel(area, "Player stats", new Color(Ink.r, Ink.g, Ink.b, 0.85f));
                Place(box, new Vector2(0f, 1f), new Vector2(170f, -50f), new Vector2(316f, 78f));
                RectTransform chip = Panel(box, "Colour", racers[i].Color);
                Place(chip, Vector2.one * 0.5f, new Vector2(-116f, 0f), new Vector2(68f, 60f));
                Text place = Label(chip, "", Vector2.zero, new Vector2(68f, 56f), 28, Ink, FontStyle.Normal);
                Text cash = Label(box, "", new Vector2(-14f, 18f), new Vector2(120f, 30f), 24, new Color32(138, 236, 120, 255), FontStyle.Bold);
                Text left = Label(box, "", new Vector2(92f, 18f), new Vector2(120f, 30f), 20, Paper, FontStyle.Bold);
                RectTransform meter = Panel(box, "Boost meter", new Color(1f, 1f, 1f, 0.18f));
                Place(meter, Vector2.one * 0.5f, new Vector2(38f, -16f), new Vector2(220f, 16f));
                RectTransform fill = Panel(meter, "Boost", new Color32(255, 120, 40, 255));
                fill.anchorMin = Vector2.zero;
                fill.anchorMax = Vector2.one;
                fill.offsetMin = fill.offsetMax = Vector2.zero;
                Image boost = fill.GetComponent<Image>();
                boost.sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), Vector2.one * 0.5f);
                boost.type = Image.Type.Filled;
                boost.fillMethod = Image.FillMethod.Horizontal;
                Text state = Label(area, "", Vector2.zero, new Vector2(640f, 100f), 60, Paper, FontStyle.BoldAndItalic);
                state.rectTransform.anchorMin = state.rectTransform.anchorMax = new Vector2(0.5f, 0.58f);
                versusLabels.Add((place, cash, left, state, boost));
            }
            // Track bar: start flag on the left, chequered finish on the right, a dot per player.
            track = Panel(screen, "Race track", new Color(Ink.r, Ink.g, Ink.b, 0.88f));
            bool middle = racers.Count >= 3;
            Place(track, new Vector2(0.5f, middle ? 0.5f : 0f), new Vector2(0f, middle ? 0f : 36f), new Vector2(560f, 40f));
            RectTransform line = Panel(track, "Line", new Color(1f, 1f, 1f, 0.35f));
            Place(line, Vector2.one * 0.5f, Vector2.zero, new Vector2(470f, 6f));
            Label(track, "FINISH", new Vector2(258f, 0f), new Vector2(60f, 30f), 14, Accent, FontStyle.Normal);
            foreach (HighwayGame.Racer racer in racers)
            {
                RectTransform dot = Panel(track, $"P{racer.Slot + 1} dot", racer.Color);
                Place(dot, Vector2.one * 0.5f, new Vector2(-235f, 0f), new Vector2(30f, 30f));
                Label(dot, (racer.Slot + 1).ToString(), Vector2.zero, new Vector2(30f, 30f), 18, Ink, FontStyle.Normal);
                trackDots.Add(dot);
            }
            versusTimer = Label(screen, "", Vector2.zero, new Vector2(300f, 40f), 24, Paper, FontStyle.Bold);
            Place(versusTimer.rectTransform, new Vector2(0.5f, middle ? 0.5f : 0f), new Vector2(0f, middle ? -36f : 76f), new Vector2(300f, 36f));
            versusCountdown = Label(screen, "", Vector2.zero, new Vector2(400f, 200f), 150, Accent, FontStyle.BoldAndItalic);
            Place(versusCountdown.rectTransform, Vector2.one * 0.5f, Vector2.zero, new Vector2(400f, 200f));
            UpdateVersusHud();
        }

        public void UpdateVersusHud()
        {
            var racers = game.Racers;
            if (versusCountdown == null || versusLabels.Count != racers.Count) return;
            float countdown = game.VersusCountdownLeft;
            versusCountdown.text = countdown > 0f ? Mathf.CeilToInt(countdown).ToString() : "";
            float grace = game.FinishCountdown;
            versusTimer.text = grace > 0f ? $"Race ends in {Mathf.CeilToInt(grace)}" : "";
            var order = game.Standings();
            for (int i = 0; i < racers.Count; i++)
            {
                HighwayGame.Racer racer = racers[i];
                var (place, cash, left, state, boost) = versusLabels[i];
                int position = racer.Finished ? racer.Place : order.IndexOf(racer) + 1;
                place.text = Ordinal(position);
                cash.text = $"$ {racer.Cash:N0}";
                left.text = racer.Finished ? "DONE" : $"{Mathf.CeilToInt(Mathf.Max(0f, game.RaceLength - racer.Distance)):N0} m";
                boost.fillAmount = Mathf.Clamp01((racer.Boost - 1f) / HighwayGame.BoostMax);
                state.text = racer.Finished ? $"FINISHED  {Ordinal(racer.Place)}"
                    : racer.Down > 0f ? $"DOWN  {Mathf.CeilToInt(racer.Down)}"
                    : countdown <= 0f && racer.Boost > 1.3f ? "BOOST!" : "";
                state.color = racer.Down > 0f ? new Color32(255, 120, 120, 255) : racer.Finished ? (Color)Accent : new Color32(255, 160, 60, 255);
                float progress = Mathf.Clamp01(racer.Distance / game.RaceLength);
                trackDots[i].anchoredPosition = new Vector2(Mathf.Lerp(-235f, 235f, progress), (i - (racers.Count - 1) * 0.5f) * 3f);
            }
        }

        // Results: finishers by time, then the rest by distance.
        void VersusResult()
        {
            var order = game.Standings();
            RectTransform panel = Modal("RACE RESULTS", "", 640);
            for (int i = 0; i < order.Count; i++)
            {
                HighwayGame.Racer racer = order[i];
                float y = 150f - i * 74f;
                RectTransform row = Panel(panel, $"Rank {i + 1}", new Color(Card.r, Card.g, Card.b, i == 0 ? 0.6f : 0.3f));
                Place(row, Vector2.one * 0.5f, new Vector2(0f, y), new Vector2(660f, 62f));
                Label(row, Ordinal(racer.Place), new Vector2(-284f, 0f), new Vector2(70f, 50f), 28, i == 0 ? Accent : Paper, FontStyle.Bold);
                RectTransform chip = Panel(row, "Colour", racer.Color);
                Place(chip, Vector2.one * 0.5f, new Vector2(-206f, 0f), new Vector2(62f, 46f));
                Label(chip, $"P{racer.Slot + 1}", Vector2.zero, new Vector2(62f, 46f), 25, Ink, FontStyle.Normal);
                int seconds = Mathf.FloorToInt(racer.FinishTime);
                string result = racer.Finished ? $"{seconds / 60}:{seconds % 60:00}.{Mathf.FloorToInt((racer.FinishTime - seconds) * 10f)}"
                    : $"{Mathf.CeilToInt(game.RaceLength - racer.Distance):N0} m to go";
                Text detail = Label(row, result, new Vector2(-6f, 0f), new Vector2(240f, 44f), 26, Paper, FontStyle.Bold);
                detail.alignment = TextAnchor.MiddleLeft;
                Label(row, $"$ {racer.Cash:N0}   ·   {racer.Crashes} crash{(racer.Crashes == 1 ? "" : "es")}", new Vector2(206f, 0f), new Vector2(230f, 44f), 21, Accent, FontStyle.Bold);
            }
            Button(panel, "RACE AGAIN", new Vector2(0f, -172f), new Vector2(420f, 64f), game.PlayAgain, true);
            Button(panel, "Lobby", new Vector2(-120f, -252f), new Vector2(220f, 54f), game.BackToLobby);
            Button(panel, "Menu", new Vector2(120f, -252f), new Vector2(220f, 54f), game.CloseLobby);
        }

        // After a crash: watch an ad to keep running (once per run), or take the result. Counts down by itself.
        void ContinuePage()
        {
            RectTransform panel = Modal("CAUGHT!", "Watch an ad to keep running?", 560);
            Button(panel, "WATCH AD  &  CONTINUE", new Vector2(0f, 40f), new Vector2(560f, 82f), game.WatchContinueAd, true);
            continueTimer = Label(panel, "", new Vector2(0f, -40f), new Vector2(400f, 50f), 40, Accent, FontStyle.Bold);
            Button(panel, "No thanks", new Vector2(0f, -122f), new Vector2(300f, 58f), game.FinishRun);
            UpdateContinue();
        }

        public void UpdateContinue()
        {
            if (continueTimer != null) continueTimer.text = Mathf.CeilToInt(Mathf.Max(0f, game.ContinueLeft)).ToString();
        }

        // Permanent banner along the bottom of every screen. TEST placeholder: no ad network serves Windows builds.
        void Banner()
        {
            if (banner != null) return;
            banner = Panel(canvas, "Ad banner", new Color32(250, 250, 252, 255));
            banner.anchorMin = new Vector2(0f, 0f);
            banner.anchorMax = new Vector2(1f, 0f);
            banner.pivot = new Vector2(0.5f, 0f);
            banner.sizeDelta = new Vector2(0f, BannerHeight);
            banner.anchoredPosition = Vector2.zero;
            banner.GetComponent<Image>().sprite = null;
            RectTransform tag = Panel(banner, "Ad tag", Accent);
            Place(tag, new Vector2(0f, 0.5f), new Vector2(42f, 0f), new Vector2(56f, 34f));
            Label(tag, "AD", Vector2.zero, new Vector2(56f, 34f), 20, Ink, FontStyle.Normal);
            Label(banner, "Advertisement  ·  TEST BANNER", Vector2.zero, new Vector2(640f, 40f), 24, Ink, FontStyle.Normal);
        }

        // Full-screen rewarded ad. TEST placeholder: counts down, then the close button grants the reward.
        public void ShowTestAd(string placement, float seconds, System.Action closed)
        {
            if (adOverlay != null) Object.Destroy(adOverlay.gameObject);
            adOverlay = Node(canvas, "Rewarded ad");
            adOverlay.anchorMin = Vector2.zero;
            adOverlay.anchorMax = Vector2.one;
            adOverlay.offsetMin = adOverlay.offsetMax = Vector2.zero;
            Image back = adOverlay.gameObject.AddComponent<Image>();
            back.color = new Color32(8, 10, 20, 250);
            back.raycastTarget = true;
            Label(adOverlay, "ADVERTISEMENT", new Vector2(0f, 150f), new Vector2(800f, 80f), 56, Paper, FontStyle.BoldAndItalic);
            Label(adOverlay, "TEST AD  ·  Unity Ads does not run on Windows", new Vector2(0f, 80f), new Vector2(800f, 40f), 26, Accent, FontStyle.Bold);
            Label(adOverlay, $"placement: {placement}", new Vector2(0f, 36f), new Vector2(600f, 34f), 22, Muted);
            Text count = Label(adOverlay, "", new Vector2(0f, -40f), new Vector2(600f, 60f), 34, Paper, FontStyle.Bold);
            Button close = Button(adOverlay, "CLOSE  ·  GET REWARD", new Vector2(0f, -130f), new Vector2(460f, 72f), () =>
            {
                Object.Destroy(adOverlay.gameObject);
                adOverlay = null;
                if (banner != null) banner.gameObject.SetActive(true);
                closed();
            }, true);
            close.gameObject.SetActive(false);
            if (banner != null) banner.gameObject.SetActive(false);
            adOverlay.SetAsLastSibling();
            game.StartCoroutine(CountDown());

            System.Collections.IEnumerator CountDown()
            {
                for (float left = seconds; left > 0f && count != null; left -= Time.unscaledDeltaTime)
                {
                    count.text = $"Reward in {Mathf.CeilToInt(left)}";
                    yield return null;
                }
                if (count == null) yield break;
                count.text = "Thanks for watching!";
                close.gameObject.SetActive(true);
            }
        }

        // Test hook: press the ad's close button once it is available.
        internal bool CloseTestAd()
        {
            if (adOverlay == null) return false;
            Button close = adOverlay.GetComponentInChildren<Button>(false);
            if (close == null) return false;
            close.onClick.Invoke();
            return true;
        }

        void CheckoutPage()
        {
            int pack = game.CheckoutPack;
            RectTransform panel = Modal("CHECKOUT", "TEST MODE  ·  no real money is charged", 640);
            Label(panel, $"$ {HighwayGame.CashPacks[pack]:N0}  ·  {HighwayGame.CashPackNames[pack]}", new Vector2(0f, 128f),
                new Vector2(640f, 50f), 34, new Color32(138, 236, 120, 255), FontStyle.Bold);
            switch (game.CheckoutState)
            {
                case HighwayGame.Checkout.Review:
                    // A sample test card is shown; the player types nothing here.
                    RectTransform card = Panel(panel, "Test card", new Color32(46, 58, 120, 255));
                    Place(card, Vector2.one * 0.5f, new Vector2(0f, 30f), new Vector2(430f, 120f));
                    Text bank = Label(card, "TEST CARD", new Vector2(-95f, 34f), new Vector2(220f, 30f), 22, Accent, FontStyle.Bold);
                    bank.alignment = TextAnchor.MiddleLeft;
                    Label(card, "8600  ****  ****  0000", new Vector2(0f, -4f), new Vector2(400f, 36f), 28, Paper, FontStyle.Bold);
                    Text expiry = Label(card, "12/30", new Vector2(150f, -40f), new Vector2(100f, 28f), 20, Muted);
                    expiry.alignment = TextAnchor.MiddleRight;
                    Button(panel, $"PAY  {HighwayGame.CashPackPrices[pack]}", new Vector2(0f, -86f), new Vector2(430f, 66f), game.PayTest, true);
                    Button(panel, "Cancel", new Vector2(0f, -170f), new Vector2(300f, 56f), () => game.SetShopTab(4));
                    break;
                case HighwayGame.Checkout.Processing:
                    Label(panel, "Processing payment...", new Vector2(0f, 20f), new Vector2(600f, 60f), 34, Paper, FontStyle.Bold);
                    break;
                default:
                    Label(panel, "PAYMENT APPROVED (TEST)", new Vector2(0f, 40f), new Vector2(620f, 60f), 36, Accent, FontStyle.BoldAndItalic);
                    Label(panel, $"Wallet  $ {game.Wallet:N0}", new Vector2(0f, -14f), new Vector2(600f, 40f), 28, Paper, FontStyle.Bold);
                    Button(panel, "Back to shop", new Vector2(0f, -110f), new Vector2(330f, 62f), () => game.SetShopTab(4), true);
                    break;
            }
        }

        void UpgradesTab(RectTransform panel)
        {
            for (int i = 0; i < HighwayGame.PowerNames.Length; i++)
            {
                int power = i;
                int level = game.PowerLevel(i);
                bool max = level >= PlayerProfile.MaxLevel;
                ShopRow(panel, 108f - i * 82f, HighwayGame.PowerNames[i].ToUpperInvariant(),
                    $"Level {level} / {PlayerProfile.MaxLevel}    ·    lasts {game.PowerSeconds(i):0} s",
                    max ? "MAX" : $"$ {HighwayGame.LevelPrices[level]}", !max && game.Wallet >= HighwayGame.LevelPrices[level],
                    () => game.UpgradePower(power));
            }
            Label(panel, "Each level adds 2 seconds to the power-up.", new Vector2(0f, -236f), new Vector2(640f, 36f), 22, Muted);
        }

        void CharactersTab(RectTransform panel)
        {
            for (int i = 0; i < game.Runners.Length; i++)
            {
                int runner = i;
                string action = game.Runner == i ? "EQUIPPED" : game.HasOutfit(i) ? "EQUIP" : $"$ {game.OutfitPrices[i]}";
                bool enabled = game.Runner != i && (game.HasOutfit(i) || game.Wallet >= game.OutfitPrices[i]);
                ShopRow(panel, 108f - i * 82f, game.Runners[i].ToUpperInvariant(), RunnerRoles[i], action, enabled,
                    () => game.SelectRunner(runner, Page.Store));
            }
            Button(panel, "VIEW IN 3D", new Vector2(0f, -78f), new Vector2(330f, 62f), () => game.Show(Page.Characters));
        }

        void Settings()
        {
            RectTransform panel = Modal("SETTINGS", "", 710);
            Button(panel, "Music playback  ·  " + (game.Music ? "On" : "Off"), new Vector2(0, 169), new Vector2(590, 56), game.ToggleMusic);
            VolumeRow(panel, "Music volume", 98f, true);
            VolumeRow(panel, "Sound effects", 30f, false);
            Button(panel, "Camera motion  ·  " + (game.ReducedMotion ? "Reduced" : "Full"),
                new Vector2(0, -41), new Vector2(590, 54), game.ToggleMotion);
            Button(panel, $"Graphics  ·  {game.GraphicsQuality}", new Vector2(0, -109), new Vector2(590, 54), game.CycleQuality);
            Button(panel, $"Swipe sensitivity  ·  {game.SwipeSensitivity:P0}", new Vector2(0, -177), new Vector2(590, 54),
                game.CycleSwipeSensitivity);
            Button(panel, game.SettingsFromPause ? "Back to pause" : "Back to menu", new Vector2(0, -273),
                new Vector2(300, 59), game.CloseSettings);
            Label(panel, "Music: \"Sneaky Snitch\", \"Run Amok\" by Kevin MacLeod (incompetech.com), CC BY 4.0",
                new Vector2(0, -330), new Vector2(680, 28), 18, Muted);
        }

        void VolumeRow(RectTransform panel, string title, float y, bool music)
        {
            string Display() => $"{title}  {(music ? game.MusicVolume : game.SfxVolume):P0}";
            Text value = Label(panel, Display(), new Vector2(0, y), new Vector2(375, 43), 25, Paper);
            void Change(float delta)
            {
                game.ChangeVolume(music, delta);
                value.text = Display();
            }
            Button(panel, "–", new Vector2(-248, y), new Vector2(79, 54), () => Change(-0.10f));
            Button(panel, "+", new Vector2(248, y), new Vector2(79, 54), () => Change(0.10f));
        }

        void Missions()
        {
            RectTransform panel = Modal("MISSIONS", "Run milestones", 690);
            for (int mission = 0; mission < HighwayGame.MissionCount; mission++)
            {
                int id = mission;
                float y = 105f - mission * 119f;
                long progress = game.MissionProgress(id);
                int goal = game.MissionGoal(id);
                bool claimed = game.MissionClaimed(id);
                Label(panel, game.MissionName(id), new Vector2(-135, y), new Vector2(306, 38), 29, Paper, FontStyle.Bold);
                Label(panel, $"{System.Math.Min(progress, goal):N0} / {goal:N0}", new Vector2(-135, y - 35f),
                    new Vector2(306, 36), 23, Muted);
                Button claim = Button(panel, claimed ? "CLAIMED" : $"+$ {game.MissionReward(id)}",
                    new Vector2(151, y - 12f), new Vector2(235, 56), () => game.ClaimMission(id), true);
                claim.interactable = !claimed && progress >= goal;
            }
            Back(panel, -284);
        }

        void Daily()
        {
            bool available = game.DailyAvailable;
            RectTransform panel = Modal("DAILY REWARD", available ? "Ready to claim" : "Next reward at 00:00 UTC", 545);
            Label(panel, $"Streak   {game.DailyStreak} / 5", new Vector2(0, 24), new Vector2(550, 52), 31, Paper);
            Button claim = Button(panel, available ? $"CLAIM   +$ {game.DailyReward}" : "CLAIMED",
                new Vector2(0, -76), new Vector2(540, 74), game.ClaimDaily, true);
            claim.interactable = available;
            Back(panel, -189);
        }

        void Scores()
        {
            RectTransform panel = Modal("HIGH SCORES", $"Total distance   {game.TotalDistance:N0} m", 640);
            for (int i = 0; i < HighwayGame.ScoreCount; i++)
            {
                int score = game.PersonalScore(i);
                Label(panel, $"{i + 1}.    {(score > 0 ? score.ToString("N0") + " pts" : "—")}",
                    new Vector2(0, 100f - i * 58f), new Vector2(560, 50), 29, i == 0 ? Accent : Paper,
                    i == 0 ? FontStyle.Bold : FontStyle.Normal);
            }
            Back(panel, -255);
        }

        void Pause()
        {
            RectTransform panel = Modal("PAUSED", $"{game.Distance:N0} m     ·     $ {game.Cash:N0}", 520);
            Button(panel, "RESUME", new Vector2(0, 42), new Vector2(575, 67), () => game.Show(Page.Run), true);
            Button(panel, "Settings", new Vector2(0, -36), new Vector2(575, 59), () => game.Show(Page.Settings));
            Button(panel, "Restart", new Vector2(0, -107), new Vector2(575, 59), game.Begin);
            Back(panel, -198);
        }

        void Result()
        {
            RectTransform panel = Modal("CAUGHT", $"{game.RunScore:N0} POINTS   ·   BEST {game.BestScore:N0}", 510);
            Label(panel, $"{game.Distance:N0} m   ·   $ {game.Cash + game.GiftCoins:N0}   ·   {game.RunStars:N0} stars",
                new Vector2(0, 63), new Vector2(640, 43), 26, Accent);
            Button(panel, "RUN AGAIN", new Vector2(0, -18), new Vector2(575, 67), game.Begin, true);
            Back(panel, -110);
        }

        void Back(RectTransform panel, float y)
            => Button(panel, "Back to menu", new Vector2(0, y), new Vector2(300, 59), () => game.Show(Page.Home));

        void Hud()
        {
            RectTransform row = Panel(screen, "Run stats", new Color32(13, 21, 37, 227));
            Place(row, new Vector2(0.5f, 1), new Vector2(0, -60), new Vector2(650, 76));
            meters = Label(row, "", new Vector2(-210, 0), new Vector2(192, 58), 28, Paper, FontStyle.Bold);
            cash = Label(row, "", new Vector2(-31, 13), new Vector2(177, 34), 24, Accent, FontStyle.Bold);
            runScore = Label(row, "", new Vector2(-31, -15), new Vector2(177, 32), 19, Muted);
            heat = Label(row, "POLICE", new Vector2(115, 12), new Vector2(141, 38), 19, Paper, FontStyle.Bold);
            RectTransform heatBack = Panel(row, "Heat track", Card);
            Place(heatBack, Vector2.one * 0.5f, new Vector2(113, -17), new Vector2(122, 7));
            RectTransform fill = Panel(heatBack, "Heat fill", new Color32(255, 79, 101, 255));
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = Vector2.one;
            fill.offsetMin = fill.offsetMax = Vector2.zero;
            heatFill = fill.GetComponent<Image>();
            heatFill.sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, Texture2D.whiteTexture.width, Texture2D.whiteTexture.height), Vector2.one * 0.5f);
            heatFill.type = Image.Type.Filled;
            heatFill.fillMethod = Image.FillMethod.Horizontal;
            Button(row, "II", new Vector2(260, 0), new Vector2(74, 54), () => game.Show(Page.Pause));

            prompt = Label(screen, "", Vector2.zero, new Vector2(700, 72), 42, Paper, FontStyle.BoldAndItalic);
            Place(prompt.rectTransform, new Vector2(0.5f, 0.72f), Vector2.zero, new Vector2(750, 78));
            var shadow = prompt.gameObject.AddComponent<Shadow>();
            shadow.effectColor = Ink;
            shadow.effectDistance = new Vector2(1, -3);

            powerButton = Button(screen, "", Vector2.zero, new Vector2(470, 58), game.UseBoard, true);
            Place(powerButton.GetComponent<RectTransform>(), new Vector2(0.5f, 0), new Vector2(0, 67), new Vector2(470, 58));
            powerText = powerButton.GetComponentInChildren<Text>();
            pickupNotice = Label(screen, "", Vector2.zero, new Vector2(700, 58), 31, Accent, FontStyle.Bold);
            Place(pickupNotice.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 136f), new Vector2(700, 58));
            giftReward = Panel(screen, "Gift reward", Ink);
            Place(giftReward, new Vector2(0.5f, 0f), new Vector2(0f, 151f), new Vector2(400f, 90f));
            giftRewardAlpha = giftReward.gameObject.AddComponent<CanvasGroup>();
            giftRewardAlpha.blocksRaycasts = false;
            Label(giftReward, "GIFT OPENED", new Vector2(0f, 22f), new Vector2(360f, 30f), 23, Paper, FontStyle.Bold);
            giftRewardValue = Label(giftReward, "", new Vector2(0f, -17f), new Vector2(370f, 45f), 30, Accent, FontStyle.Bold);
            controlsHint = Panel(screen, "Controls hint", new Color32(13, 21, 37, 225));
            Place(controlsHint, new Vector2(0.5f, 0f), new Vector2(0f, 199f), new Vector2(570f, 53f));
            string controls = Application.isMobilePlatform
                ? "Swipe to move, jump and slide  ·  double-tap: motorcycle"
                : "A / D  Move    Space  Jump    S  Slide    E  Motorcycle";
            Label(controlsHint, controls, Vector2.zero, new Vector2(550f, 47f), 24, Paper, FontStyle.Bold);
            var noticeShadow = pickupNotice.gameObject.AddComponent<Shadow>();
            noticeShadow.effectColor = Ink;
            noticeShadow.effectDistance = new Vector2(1f, -2f);
            routeLeft = RouteButton("LEFT  /  Q", -240f, -1);
            routeStraight = RouteButton("STRAIGHT", 0f, 0);
            routeRight = RouteButton("RIGHT  /  R", 240f, 1);
            shownDistance = shownCoins = shownStars = shownScore = -1;
            shownStock = shownDuration = -1;
            UpdateHud();
        }

        Button RouteButton(string label, float x, int choice)
        {
            if (Application.isMobilePlatform) label = label.Split('/')[0].TrimEnd();
            Button button = Button(screen, label, Vector2.zero, new Vector2(211f, 68f), () => game.ChooseRoute(choice));
            Place(button.GetComponent<RectTransform>(), new Vector2(0.5f, 1f), new Vector2(x, -163f), new Vector2(211f, 68f));
            return button;
        }

        public void UpdateHud()
        {
            int distance = game.Distance;
            if (distance != shownDistance)
            {
                shownDistance = distance;
                meters.text = $"{distance:N0} m";
            }

            int coins = game.Cash + game.GiftCoins;
            int stars = game.RunStars;
            if (coins != shownCoins || stars != shownStars)
            {
                shownCoins = coins;
                shownStars = stars;
                cash.text = $"$ {coins:N0}    {stars:N0} stars";
            }

            int score = game.RunScore;
            if (score != shownScore)
            {
                shownScore = score;
                runScore.text = $"{score:N0} pts";
            }
            float giftLeft = game.GiftNoticeLeft;
            bool giftVisible = giftLeft > 0f;
            giftReward.gameObject.SetActive(giftVisible);
            pickupNotice.text = giftVisible ? "" : game.PickupMessage;
            if (giftVisible)
            {
                float enter = Mathf.Clamp01((HighwayGame.GiftNoticeDuration - giftLeft) / 0.20f);
                giftRewardAlpha.alpha = Mathf.Min(enter, Mathf.Clamp01(giftLeft / 0.30f));
                if (!game.ReducedMotion)
                    giftReward.localScale = Vector3.one * Mathf.SmoothStep(0.86f, 1f, enter);
                else giftReward.localScale = Vector3.one;
                giftRewardValue.text = game.PickupMessage;
            }
            heatFill.fillAmount = Mathf.Lerp(0.15f, 1f, game.Heat);
            heat.text = game.Heat > 0.66f ? "CLOSING IN" : "POLICE";
            prompt.text = game.Intro ? game.IntroPrompt : game.PursuitAlert ? "POLICE PURSUIT" : "";
            controlsHint.gameObject.SetActive(!giftVisible && distance >= 40 && distance < 66);

            bool choosing = game.ChoosingRoute;
            routeLeft.gameObject.SetActive(choosing);
            routeRight.gameObject.SetActive(choosing);
            routeStraight.gameObject.SetActive(choosing && !game.JunctionIsT);
            if (choosing)
            {
                prompt.text = game.JunctionIsT ? "T JUNCTION" : "CHOOSE YOUR ROUTE";
                routeLeft.image.color = game.RouteChoice < 0 ? new Color32(43, 115, 127, 255) : Card;
                routeRight.image.color = game.RouteChoice > 0 ? new Color32(43, 115, 127, 255) : Card;
                routeStraight.image.color = game.RouteChoice == 0 ? new Color32(43, 115, 127, 255) : Card;
            }
            // Skateboard button (also double tap / E): stock count, or the ride timer, plus any active power-up.
            powerButton.gameObject.SetActive(!game.Intro);
            powerButton.interactable = game.CanBoard;
            int duration = Mathf.CeilToInt(game.PowerLeft);
            int board = Mathf.CeilToInt(game.BoardLeft);
            if (duration != shownDuration || game.Boards != shownStock || game.ActivePower != shownPower || board != shownBoard)
            {
                shownBoard = board;
                shownDuration = duration;
                shownStock = game.Boards;
                shownPower = game.ActivePower;
                string activation = Application.isMobilePlatform ? "2x TAP" : "E";
                string skate = board > 0 ? $"BIKE  {board}s" : $"BIKE x{game.Boards}   {activation}";
                powerText.text = duration > 0 ? $"{game.ActivePowerName}  {duration}s   ·   {skate}" : skate;
            }
        }

        static RectTransform Node(Transform parent, string name)
        {
            RectTransform rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        static void Place(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = Vector2.one * 0.5f;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        static RectTransform Panel(Transform parent, string name, Color color)
        {
            RectTransform rect = Node(parent, name);
            Image image = rect.gameObject.AddComponent<Image>();
            // Former dark slate panels become the bright brand blue, keeping their transparency.
            if (color.r + color.g + color.b < 0.45f && color != Ink) color = new Color(Brand.r, Brand.g, Brand.b, color.a);
            image.color = color;
            image.sprite = Rounded();
            image.type = Image.Type.Sliced;
            image.raycastTarget = false;
            return rect;
        }

        // A soft-edged rounded rectangle generated once and nine-sliced for every panel and button.
        static Sprite Rounded()
        {
            if (rounded != null) return rounded;
            const int size = 64;
            const float radius = 22f;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Rounded panel", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Abs(x + 0.5f - size * 0.5f) - (size * 0.5f - radius));
                    float dy = Mathf.Max(0f, Mathf.Abs(y + 0.5f - size * 0.5f) - (size * 0.5f - radius));
                    float alpha = Mathf.Clamp01(radius - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            rounded = Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * 0.5f, 100f, 0,
                SpriteMeshType.FullRect, new Vector4(radius + 2f, radius + 2f, radius + 2f, radius + 2f));
            return rounded;
        }

        Text Label(Transform parent, string value, Vector2 position, Vector2 size, int pointSize, Color color,
            FontStyle style = FontStyle.Normal)
        {
            RectTransform rect = Node(parent, "Label");
            Place(rect, Vector2.one * 0.5f, position, size);
            var text = rect.gameObject.AddComponent<Text>();
            bool heading = style == FontStyle.BoldAndItalic;
            text.font = heading ? displayFont : font;
            text.fontSize = pointSize;
            text.fontStyle = heading && displayFont != font ? FontStyle.Normal : style;
            text.color = color;
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            text.text = value;
            if (style != FontStyle.Normal && pointSize >= 22)
            {
                // Chunky cartoon lettering: ink outline plus a drop shadow.
                var outline = rect.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(Ink.r, Ink.g, Ink.b, 0.9f);
                outline.effectDistance = new Vector2(2f, -2f);
            }
            return text;
        }

        Button Button(Transform parent, string value, Vector2 position, Vector2 size, UnityEngine.Events.UnityAction action, bool primary = false)
        {
            RectTransform rect = Panel(parent, value, primary ? Accent : Card);
            Place(rect, Vector2.one * 0.5f, position, size);
            Image image = rect.GetComponent<Image>();
            image.raycastTarget = true;
            // A darker lip under the button gives it a chunky, pressable cartoon look.
            var lip = rect.gameObject.AddComponent<Shadow>();
            lip.effectColor = primary ? new Color32(214, 120, 0, 255) : new Color32(16, 64, 156, 255);
            lip.effectDistance = new Vector2(0f, -6f);
            Button button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.highlightedColor = new Color(0.85f, 0.9f, 1f);
            colors.pressedColor = new Color(0.65f, 0.73f, 0.82f);
            colors.disabledColor = new Color(0.49f, 0.53f, 0.59f);
            button.colors = colors;
            button.onClick.AddListener(action);
            Text caption = Label(rect, value, Vector2.zero, size - new Vector2(12f, 4f), primary ? 32 : 26, primary ? Ink : Paper, FontStyle.Bold);
            caption.resizeTextForBestFit = true;
            caption.resizeTextMinSize = 14;
            caption.resizeTextMaxSize = caption.fontSize;
            if (primary)
            {
                // Dark text on yellow reads better without the ink outline.
                Object.Destroy(caption.GetComponent<Outline>());
            }
            return button;
        }
    }
}
