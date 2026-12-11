using System;

namespace iStick2War_V2
{
    /*
     * SurvivalHighScoreEntry_V2 - one survival high-score row (date + wave/kills snapshot).
     * Serialized in PlayerPrefs via SurvivalHighScoreService_V2 history list.
     */
    [Serializable]
    public struct SurvivalHighScoreEntry_V2
    {
        public string recordedAt;
        public int wave;
        public int kills;
    }
}
