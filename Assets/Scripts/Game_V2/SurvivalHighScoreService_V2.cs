using System;
using UnityEngine;

namespace iStick2War_V2
{
    /*
     * SurvivalHighScoreService_V2 (Persistent survival bests + high-score history)
     *
     * PURPOSE:
     * Stores best wave reached and best total kills for Survival mode in PlayerPrefs (separate from
     * mid-run run_save.json). Appends a dated row to HighScoreGrid history when a run beats either best.
     *
     * NAVIGATION: WaveManager_V2.cs on Game Over; HighScoreGrid_V2.cs; MainMenuSurvivalHighScoreLabel_V2.cs
     */
    public static class SurvivalHighScoreService_V2
    {
        private const string BestWaveKey = "iStick2War_V2.SurvivalBestWave";
        private const string BestKillsKey = "iStick2War_V2.SurvivalBestKills";
        private const string HistoryKey = "iStick2War_V2.SurvivalHighScoreHistory";
        private const int MaxHistoryEntries = 50;
        private const string RecordedAtFormat = "yyyy-MM-dd HH:mm";

        public static int BestWaveReached => PlayerPrefs.GetInt(BestWaveKey, 0);

        public static int BestTotalKills => PlayerPrefs.GetInt(BestKillsKey, 0);

        public static SurvivalHighScoreEntry_V2[] GetHistoryEntriesNewestFirst()
        {
            SurvivalHighScoreHistory_V2 history = LoadHistory();
            if (history.entries == null || history.entries.Length == 0)
            {
                return Array.Empty<SurvivalHighScoreEntry_V2>();
            }

            return history.entries;
        }

        public static bool TrySubmitRun(int waveReached, int totalKills, out bool newBestWave, out bool newBestKills)
        {
            waveReached = Mathf.Max(0, waveReached);
            totalKills = Mathf.Max(0, totalKills);

            int previousBestWave = BestWaveReached;
            int previousBestKills = BestTotalKills;

            newBestWave = waveReached > previousBestWave;
            newBestKills = totalKills > previousBestKills;

            if (newBestWave)
            {
                PlayerPrefs.SetInt(BestWaveKey, waveReached);
            }

            if (newBestKills)
            {
                PlayerPrefs.SetInt(BestKillsKey, totalKills);
            }

            bool isHighScore = newBestWave || newBestKills;
            if (isHighScore)
            {
                AppendHistoryEntry(waveReached, totalKills);
                PlayerPrefs.Save();
            }

            return isHighScore;
        }

        private static void AppendHistoryEntry(int waveReached, int totalKills)
        {
            SurvivalHighScoreHistory_V2 history = LoadHistory();
            SurvivalHighScoreEntry_V2[] previous = history.entries ?? Array.Empty<SurvivalHighScoreEntry_V2>();
            var next = new SurvivalHighScoreEntry_V2[Mathf.Min(MaxHistoryEntries, previous.Length + 1)];

            next[0] = new SurvivalHighScoreEntry_V2
            {
                recordedAt = DateTime.Now.ToString(RecordedAtFormat),
                wave = waveReached,
                kills = totalKills,
            };

            int copyCount = Mathf.Min(previous.Length, MaxHistoryEntries - 1);
            for (int i = 0; i < copyCount; i++)
            {
                next[i + 1] = previous[i];
            }

            history.entries = next;
            SaveHistory(history);
        }

        private static SurvivalHighScoreHistory_V2 LoadHistory()
        {
            if (!PlayerPrefs.HasKey(HistoryKey))
            {
                return new SurvivalHighScoreHistory_V2();
            }

            string json = PlayerPrefs.GetString(HistoryKey, string.Empty);
            if (string.IsNullOrWhiteSpace(json))
            {
                return new SurvivalHighScoreHistory_V2();
            }

            try
            {
                SurvivalHighScoreHistory_V2 loaded = JsonUtility.FromJson<SurvivalHighScoreHistory_V2>(json);
                return loaded ?? new SurvivalHighScoreHistory_V2();
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[SurvivalHighScoreService_V2] Failed to parse history JSON: {exception.Message}");
                return new SurvivalHighScoreHistory_V2();
            }
        }

        private static void SaveHistory(SurvivalHighScoreHistory_V2 history)
        {
            if (history == null)
            {
                PlayerPrefs.DeleteKey(HistoryKey);
                return;
            }

            string json = JsonUtility.ToJson(history);
            PlayerPrefs.SetString(HistoryKey, json);
        }
    }
}
