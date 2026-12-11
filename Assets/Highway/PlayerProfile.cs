using System;
using UnityEngine;

namespace HighwayHeat
{
    [Serializable]
    sealed class PlayerProfile
    {
        internal const string SaveKey = "hh.profile.2";
        internal const int ScoreSlots = 5;
        internal const int PowerUps = 3, MaxLevel = 5, BoardDesigns = 4;
        public int wallet, stars, bestDistance, bestScore, runner, outfits = 1;
        public int gifts, missionFlags, dailyDay = -1, dailyStreak;
        // Rewarded "watch an ad for cash" views: the day they were counted and how many that day.
        public int adDay = -1, adsToday;
        public int[] scores = new int[ScoreSlots];
        // Shop: upgrade level per power-up (magnet, jetpack, sneakers), skateboards in stock, owned and equipped deck.
        public int[] powerLevels = new int[PowerUps];
        public int boards = 3, boardDesigns = 1, boardDesign;
        public long totalDistance;
        public bool reducedMotion, music = true;
        public float sfxVolume = 0.8f, musicVolume = 0.8f, swipeSensitivity = 1f;
        public int quality = -1;

        public static PlayerProfile Load(string key, bool migrate)
        {
            if (PlayerPrefs.HasKey(key))
            {
                try
                {
                    var saved = JsonUtility.FromJson<PlayerProfile>(PlayerPrefs.GetString(key));
                    if (saved != null) return saved.Sanitize();
                }
                catch (ArgumentException)
                {
                    Debug.LogWarning("Highway Heat could not read the saved profile. Loading a fallback.");
                }
            }

            if (!migrate) return new PlayerProfile();
            return new PlayerProfile
            {
                wallet = PlayerPrefs.GetInt("hh.wallet"),
                stars = PlayerPrefs.GetInt("hh.stars"),
                bestDistance = PlayerPrefs.GetInt("hh.best"),
                bestScore = PlayerPrefs.GetInt("hh.bestScore"),
                runner = PlayerPrefs.GetInt("hh.runner"),
                outfits = PlayerPrefs.GetInt("hh.outfits", 1),
                reducedMotion = PlayerPrefs.GetInt("hh.motion") == 1,
                music = PlayerPrefs.GetInt("hh.music", 1) == 1,
                sfxVolume = PlayerPrefs.GetFloat("hh.volume", 0.8f),
                musicVolume = PlayerPrefs.GetFloat("hh.volume", 0.8f)
            }.Sanitize();
        }

        public void Store(string key)
        {
            PlayerPrefs.SetString(key, JsonUtility.ToJson(Sanitize()));
            PlayerPrefs.Save();
        }

        PlayerProfile Sanitize()
        {
            wallet = Mathf.Clamp(wallet, 0, 10000000);
            stars = Mathf.Clamp(stars, 0, 10000000);
            bestDistance = Mathf.Max(0, bestDistance);
            bestScore = Mathf.Max(bestDistance, bestScore);
            totalDistance = Math.Max(bestDistance, totalDistance);
            // Two runners: the boy (Rook) and the girl (Jade).
            outfits = (outfits & 3) | 1;
            runner = Mathf.Clamp(runner, 0, 1);
            if ((outfits & (1 << runner)) == 0) runner = 0;
            int[] levels = powerLevels ?? Array.Empty<int>();
            powerLevels = new int[PowerUps];
            for (int i = 0; i < Math.Min(levels.Length, PowerUps); i++) powerLevels[i] = Mathf.Clamp(levels[i], 0, MaxLevel);
            boards = Mathf.Clamp(boards, 0, 999);
            boardDesigns = (boardDesigns & ((1 << BoardDesigns) - 1)) | 1;
            boardDesign = Mathf.Clamp(boardDesign, 0, BoardDesigns - 1);
            if ((boardDesigns & (1 << boardDesign)) == 0) boardDesign = 0;
            missionFlags &= 7;
            gifts = Mathf.Clamp(gifts, 0, 10000000);
            dailyDay = Mathf.Clamp(dailyDay, -1, Today + 1);
            dailyStreak = Mathf.Clamp(dailyStreak, 0, 5);
            adDay = Mathf.Clamp(adDay, -1, Today + 1);
            adsToday = Mathf.Clamp(adsToday, 0, HighwayGame.DailyAds);
            quality = Mathf.Clamp(quality, -1, QualitySettings.names.Length - 1);
            sfxVolume = Finite(sfxVolume, 0.8f, 0f, 1f);
            musicVolume = Finite(musicVolume, 0.8f, 0f, 1f);
            swipeSensitivity = Finite(swipeSensitivity, 1f, 0.75f, 1.5f);

            int[] original = scores ?? Array.Empty<int>();
            scores = new int[ScoreSlots];
            for (int i = 0; i < Math.Min(original.Length, ScoreSlots); i++)
                scores[i] = Mathf.Max(0, original[i]);
            Array.Sort(scores);
            Array.Reverse(scores);
            scores[0] = Mathf.Max(scores[0], bestScore);
            return this;
        }

        public void RecordRun(int distance, int score)
        {
            totalDistance = Math.Min(long.MaxValue - distance, totalDistance) + distance;
            bestDistance = Mathf.Max(bestDistance, distance);
            bestScore = Mathf.Max(bestScore, score);
            for (int i = 0; i < scores.Length; i++)
            {
                if (score <= scores[i]) continue;
                for (int j = scores.Length - 1; j > i; j--) scores[j] = scores[j - 1];
                scores[i] = score;
                break;
            }
        }

        public static int Today => (int)(DateTime.UtcNow.Date - new DateTime(1970, 1, 1)).TotalDays;

        public bool DailyAvailable(int today) => today > dailyDay;

        public int DailyReward(int today)
        {
            int nextStreak = dailyDay == today - 1 ? Mathf.Min(5, dailyStreak + 1) : 1;
            return 30 + 10 * nextStreak;
        }

        public int ClaimDaily(int today)
        {
            if (!DailyAvailable(today)) return 0;
            int coins = DailyReward(today);
            dailyStreak = dailyDay == today - 1 ? Mathf.Min(5, dailyStreak + 1) : 1;
            dailyDay = today;
            return coins;
        }

        static float Finite(float value, float fallback, float min, float max) =>
            float.IsNaN(value) || float.IsInfinity(value) ? fallback : Mathf.Clamp(value, min, max);
    }
}
