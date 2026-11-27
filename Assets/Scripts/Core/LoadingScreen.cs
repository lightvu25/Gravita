using System.Collections;
using UnityEngine;

/// <summary>
/// LoadingScene controller — plays a UI <see cref="Animator"/> while asynchronously
/// loading the target scene coordinated by <see cref="SceneLoader"/> and pauses it once ready.
/// </summary>
public class LoadingScreen : MonoBehaviour
{
    [SerializeField] private Animator loadingAnimator;
    [SerializeField, Min(0f)] private float minDisplayTime = 1f;

    private void Start()
    {
        BootMetricsRecorder.RecordMilestoneOnce(BootMetricsRecorder.M1_LoadingFirstFrame);

        if (loadingAnimator == null)
            loadingAnimator = GetComponentInChildren<Animator>(true);

        if (loadingAnimator != null)
        {
            loadingAnimator.updateMode = AnimatorUpdateMode.UnscaledTime;
            loadingAnimator.enabled = true;
            loadingAnimator.speed = 1f;
        }

        StartCoroutine(LoadRoutine());
    }

    private IEnumerator LoadRoutine()
    {
        // One frame so the Animator's initial pose renders before async loading starts.
        yield return null;

        if (!SceneLoader.BeginIntermediateDestinationLoad(out ISceneLoadOperation operation) || operation == null)
        {
            StopAnimation();
            yield break;
        }

        if (!SceneLoader.IsDestinationActivationForced)
            operation.AllowSceneActivation = false;

        float elapsed = 0f;
        while (!SceneLoader.IsDestinationActivationForced &&
               (operation.Progress < 0.9f || elapsed < minDisplayTime))
        {
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        StopAnimation();
        operation.AllowSceneActivation = true;
    }

    private void StopAnimation()
    {
        if (loadingAnimator != null)
            loadingAnimator.speed = 0f;
    }
}
