using System;
using UnityEngine;

/// <summary>
/// Deprecated inert stub retained for OldMain.unity GUID compatibility (DECISION-07=B).
/// Time.timeScale and GameInput normalization now happen synchronously in SceneLoader.
/// </summary>
[Obsolete("Deprecated inert stub retained for OldMain.unity GUID compatibility (DECISION-07=B). SceneLoader handles Time.timeScale and GameInput normalization.")]
public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void ResetStaticState()
    {
        Instance = null;
    }
}
