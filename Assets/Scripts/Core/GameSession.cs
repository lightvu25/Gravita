using System;
using UnityEngine;

[Obsolete("Deprecated inert stub retained for OldMain.unity GUID compatibility (DECISION-07=B). Use SaveManager and GameplaySessionContext instead.")]
public class GameSession : MonoBehaviour
{
    public static GameSession Instance { get; private set; }

    public ProfileData currentProfile;

    [HideInInspector] public LevelData pendingLevel;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void ResetStaticState()
    {
        Instance = null;
    }
}
