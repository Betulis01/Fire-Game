using UnityEngine;

// The player's frost strength choice: Full (default) or Reduced, saved in PlayerPrefs.
public static class FrostSettings
{
    const string Key = "video.reducedFrost";

    public static bool Reduced
    {
        get => PlayerPrefs.GetInt(Key, 0) == 1;
        set => PlayerPrefs.SetInt(Key, value ? 1 : 0);
    }
}
