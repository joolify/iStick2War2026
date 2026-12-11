using System;

namespace iStick2War_V2
{
    /*
     * SurvivalHighScoreHistory_V2 - JsonUtility wrapper for survival high-score list in PlayerPrefs.
     */
    [Serializable]
    public sealed class SurvivalHighScoreHistory_V2
    {
        public SurvivalHighScoreEntry_V2[] entries = Array.Empty<SurvivalHighScoreEntry_V2>();
    }
}
