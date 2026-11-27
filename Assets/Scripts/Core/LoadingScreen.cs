using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// LoadingScene controller — plays a UI <see cref="Animator"/> while asynchronously
/// loading <see cref="SceneLoader.TargetScene"/> and pauses it once the scene is ready.
/// </summary>
public class LoadingScreen : MonoBehaviour
{
    [SerializeField] private Animator loadingAnimator;
    [SerializeField, Min(0f)] private float minDisplayTime = 1f;

    private void Start()
    {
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

        AsyncOperation operation = SceneManager.LoadSceneAsync(SceneLoader.TargetScene);
        if (operation == null)
        {
            StopAnimation();
            yield break;
        }

        operation.allowSceneActivation = false;
        float elapsed = 0f;

        while (operation.progress < 0.9f || elapsed < minDisplayTime)
        {
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        StopAnimation();
        operation.allowSceneActivation = true;
    }

    private void StopAnimation()
    {
        if (loadingAnimator != null)
            loadingAnimator.speed = 0f;
    }
}
