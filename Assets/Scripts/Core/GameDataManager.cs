using System;
using UnityEngine;

[Obsolete("Deprecated inert stub retained for OldMain.unity GUID compatibility (DECISION-07=B). Use SaveManager directly.")]
public class GameDataManager : MonoBehaviour
{
    public static GameDataManager Instance { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void ResetStaticState()
    {
        Instance = null;
    }

    public void AddPersistenceKey(string key)
    {
        if (string.IsNullOrEmpty(key)) return;

        ProfileData profile = SaveManager.loadProfile();
        if (profile == null) return;

        profile.Sanitize();
        if (!profile.persistenceKeys.Contains(key))
        {
            profile.persistenceKeys.Add(key);
            SaveManager.saveProfile(profile);
        }
    }

    public bool HasPersistenceKey(string key)
    {
        if (string.IsNullOrEmpty(key)) return false;

        ProfileData profile = SaveManager.loadProfile();
        return profile != null && profile.persistenceKeys != null && profile.persistenceKeys.Contains(key);
    }

    public void IncrementLevelAttempt(int levelIndex)
    {
        ProfileData profile = SaveManager.loadProfile();
        if (profile == null) return;

        profile.IncrementLevelAttempt(levelIndex);
        SaveManager.saveProfile(profile);
    }

    public int GetLevelAttemptCount(int levelIndex)
    {
        ProfileData profile = SaveManager.loadProfile();
        return profile != null ? profile.GetLevelAttempts(levelIndex) : 0;
    }
}
