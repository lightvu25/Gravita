using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class BootstrapUI : MonoBehaviour
{
    [Header("Scene")]
    [SerializeField] private string nextSceneName = SceneNames.MainMenu;

    [Header("Input")]
    [SerializeField] private Button tapButton;
    [SerializeField, Min(0f)] private float inputDelay = 0.5f;

    [Header("Transition")]
    [SerializeField] private UIPanelAnimator panelAnimator;
    [SerializeField] private bool useFadeTransition = true;
    [SerializeField, Min(0f)] private float fadeOutDuration = 0.3f;

    private bool continuing;
    private bool buttonBound;
    private float openedAt;

    private void Awake()
    {
        openedAt = Time.unscaledTime;
        if (tapButton != null && !buttonBound)
        {
            tapButton.onClick.AddListener(Continue);
            buttonBound = true;
        }
    }

    private void OnDestroy()
    {
        if (buttonBound && tapButton != null)
        {
            tapButton.onClick.RemoveListener(Continue);
            buttonBound = false;
        }
    }

    private void Update()
    {
        if (continuing || SceneLoader.State != SceneTransitionState.Idle) return;
        if (Time.unscaledTime - openedAt < inputDelay) return;

        bool tapped =
            (Pointer.current != null && Pointer.current.press.wasPressedThisFrame) ||
            (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame);

        if (tapped) Continue();
    }

    public void Continue()
    {
        if (continuing || SceneLoader.State != SceneTransitionState.Idle) return;
        continuing = true;

        GameHaptics.Play(HapticEvent.UISelect);
        UIAudio.Play(UISoundType.ButtonClick);

        if (panelAnimator != null)
            panelAnimator.PlayOut(LoadNextScene);
        else
            LoadNextScene();
    }

    private void LoadNextScene()
    {
        string targetScene = string.IsNullOrWhiteSpace(nextSceneName) || string.Equals(nextSceneName, "GameScene", System.StringComparison.Ordinal)
            ? SceneNames.MainMenu
            : nextSceneName;

        float duration = useFadeTransition
            ? (fadeOutDuration > 0f ? fadeOutDuration : 0.3f)
            : 0f;

        if (!SceneLoader.TransitionTo(
                targetScene,
                useLoadingScene: false,
                fadeDuration: duration,
                onFailed: _ => continuing = false))
        {
            continuing = false;
        }
    }
}
