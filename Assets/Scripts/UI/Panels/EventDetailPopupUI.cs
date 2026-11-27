using System;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Multi-mode Event Detail Popup (<see cref="UIPanelType.EventDetail"/>) supporting:
///   1. <see cref="EventGameplayMode.TaskChecklist"/> and <see cref="EventGameplayMode.LevelClimb"/>.
///   2. <see cref="EventProgressMode.ProgressBarWithMilestones"/> (Tomb-of-the-Mask-style slider &amp; chests)
///      and <see cref="EventProgressMode.ClearAllOnly"/> (slider/milestones hidden; auto-reward on final stage).
///   3. Optional GPGS Leaderboard entry &amp; personal best readout.
/// </summary>
public class EventDetailPopupUI : MonoBehaviour, IUIPanel
{
    [Header("Header & Rules")]
    [SerializeField] private Button closeButton;
    [SerializeField] private Image heroBannerImage;
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text rulesDescriptionText;
    [SerializeField] private TMP_Text daysLeftText;

    [Header("Summary Progress (ProgressBarWithMilestones Mode)")]
    [Tooltip("Optional container hidden automatically when ProgressMode == ClearAllOnly. Falls back to eventProgressSlider.")]
    [SerializeField] private GameObject progressSectionRoot;
    [SerializeField] private Slider eventProgressSlider;
    [SerializeField] private Image eventProgressFill;
    [SerializeField] private TMP_Text eventProgressText;
    [SerializeField] private Color progressCoveredTextColor = new Color(0.078f, 0.094f, 0.141f, 1f);
    [SerializeField] private Button topRewardChestButton;
    [SerializeField] private Image topRewardChestImage;
    [SerializeField, Range(0.1f, 1f)] private float claimedChestAlpha = 0.55f;
    [SerializeField] private List<MissionMilestoneWidget> milestoneWidgets = new List<MissionMilestoneWidget>();
    [SerializeField] private bool autoPositionMilestonesOnSlider = true;

    [Header("Level Climb Status (Optional)")]
    [SerializeField] private TMP_Text stageStatusText;

    [Header("Event Task List (TaskChecklist Mode)")]
    [SerializeField] private GameObject taskListSectionRoot;
    [SerializeField] private Transform taskRowContainer;
    [SerializeField] private GameObject taskRowPrefab;
    [SerializeField] private GameObject emptyTasksStateRoot;

    [Header("Primary Call-To-Action")]
    [SerializeField] private Button ctaActionButton;
    [SerializeField] private TMP_Text ctaActionLabel;

    [Header("Optional Leaderboard")]
    [Tooltip("Optional container hidden automatically when EnableLeaderboard == false. Falls back to leaderboardRowContainer.")]
    [SerializeField] private GameObject leaderboardSectionRoot;
    [SerializeField] private Transform leaderboardRowContainer;
    [SerializeField] private GameObject leaderboardRowPrefab;
    [SerializeField] private GameObject emptyLeaderboardStateRoot;

    [Header("Optional Animation (Leave Empty for No Animation)")]
    [SerializeField] private UIPanelAnimator panelAnimator;

    private readonly List<MissionRowWidget> spawnedRows = new List<MissionRowWidget>();
    private readonly List<EventLeaderboardRowWidget> spawnedLeaderboardRows = new List<EventLeaderboardRowWidget>();
    private GameEventDefinition boundEvent;
    private bool buttonsBound;
    private bool subscribed;
    private bool isAnimatingRowClaim;
    private int leaderboardRequestVersion;

    public GameEventDefinition BoundEvent => boundEvent;
    public IReadOnlyList<MissionRowWidget> SpawnedRows => spawnedRows;
    public GameObject LeaderboardSectionRoot => leaderboardSectionRoot;
    public IReadOnlyList<EventLeaderboardRowWidget> SpawnedLeaderboardRows => spawnedLeaderboardRows;
    public Button TopRewardChestButton => topRewardChestButton;
    public Button CtaActionButton => ctaActionButton;
    public Slider EventProgressSlider => eventProgressSlider;
    public TMP_Text EventProgressText => eventProgressText;
    public TMP_Text StageStatusText => stageStatusText;

    private void Awake()
    {
        ConfigureNonBlockingSlider();
        if (topRewardChestButton != null)
            MissionMilestoneWidget.EnsureOpaqueButtonColors(topRewardChestButton);
        BindButtons();
    }

    private void OnEnable()
    {
        ConfigureNonBlockingSlider();
        BindButtons();
        Subscribe();
        RefreshAll();
    }

    private void OnDisable()
    {
        isAnimatingRowClaim = false;
        leaderboardRequestVersion++;
        Unsubscribe();
    }

    private void OnDestroy()
    {
        isAnimatingRowClaim = false;
        leaderboardRequestVersion++;
        ClearSpawnedLeaderboardRows();
        Unsubscribe();
        UnbindButtons();
    }

    public void BindEvent(GameEventDefinition definition)
    {
        boundEvent = definition;
        if (gameObject.activeInHierarchy)
            RefreshAll();
    }

    public void Show()
    {
        BindButtons();
        if (panelAnimator != null)
            panelAnimator.PlayIn();
        else
            gameObject.SetActive(true);

        RefreshAll();
    }

    public void Hide()
    {
        if (panelAnimator != null && gameObject.activeInHierarchy)
            panelAnimator.PlayOut(() => gameObject.SetActive(false));
        else
            gameObject.SetActive(false);
    }

    public void RefreshAll()
    {
        if (isAnimatingRowClaim || boundEvent == null)
            return;

        EventService.EnsureInitialized();
        RefreshHeaderAndSummary();
        RefreshMilestonesAndChest();
        RefreshLeaderboardSection();
        RefreshTasksList();
    }

    private void RefreshHeaderAndSummary()
    {
        if (heroBannerImage != null && boundEvent.DetailBannerSprite != null)
        {
            heroBannerImage.sprite = boundEvent.DetailBannerSprite;
            heroBannerImage.color = Color.white;
        }

        if (titleText != null)
            titleText.text = boundEvent.Title;

        if (rulesDescriptionText != null)
            rulesDescriptionText.text = boundEvent.DetailRulesText;

        if (daysLeftText != null)
            daysLeftText.text = EventService.FormatRemainingTime(boundEvent);

        bool showProgressBar = boundEvent.ProgressMode == EventProgressMode.ProgressBarWithMilestones;
        SetProgressSectionVisible(showProgressBar);

        if (showProgressBar)
        {
            EventService.GetProgressBarValues(boundEvent, out int currentProg, out int maxProg);
            int safeMax = Mathf.Max(1, maxProg);
            int clamped = Mathf.Clamp(currentProg, 0, safeMax);

            if (eventProgressSlider != null)
            {
                eventProgressSlider.minValue = 0f;
                eventProgressSlider.maxValue = safeMax;
                eventProgressSlider.wholeNumbers = false;
                eventProgressSlider.value = clamped;
            }
            else if (eventProgressFill != null)
            {
                eventProgressFill.fillAmount = Mathf.Clamp01((float)clamped / safeMax);
            }

            if (eventProgressText != null)
            {
                eventProgressText.text = $"{currentProg}/{maxProg}";
                UIProgressTextCharacterColorizer.EnsureAndRefresh(
                    eventProgressText,
                    eventProgressSlider,
                    eventProgressFill,
                    progressCoveredTextColor);
            }
        }

        bool isLevelClimb = boundEvent.GameplayMode == EventGameplayMode.LevelClimb;
        if (stageStatusText != null)
        {
            stageStatusText.gameObject.SetActive(isLevelClimb);
            if (isLevelClimb)
            {
                int totalStages = boundEvent.EventLevels != null ? boundEvent.EventLevels.Count : 0;
                int cleared = EventService.GetClearedStageCount(boundEvent);
                if (totalStages <= 0)
                    stageStatusText.text = "NO STAGES CONFIGURED";
                else if (EventService.IsEventAllStagesCleared(boundEvent))
                    stageStatusText.text = $"ALL {totalStages} STAGES CLEARED!";
                else
                    stageStatusText.text = $"STAGE {Mathf.Min(cleared + 1, totalStages)}/{totalStages}";
            }
        }

        if (ctaActionButton != null)
        {
            if (isLevelClimb)
            {
                int nextStage = EventService.GetNextPlayableStageIndex(boundEvent);
                bool hasLevels = boundEvent.EventLevels != null && boundEvent.EventLevels.Count > 0;
                ctaActionButton.gameObject.SetActive(hasLevels);
                ctaActionButton.interactable = hasLevels && EventService.IsEventActive(boundEvent) && nextStage >= 0;

                if (hasLevels && ctaActionLabel != null)
                {
                    ctaActionLabel.text = EventService.IsEventAllStagesCleared(boundEvent)
                        ? "REPLAY"
                        : $"STAGE {Mathf.Max(1, nextStage + 1)}";
                }
            }
            else
            {
                bool showCta = boundEvent.CtaActionType != EventBannerActionType.OpenEventDetailPopup;
                ctaActionButton.gameObject.SetActive(showCta);
                ctaActionButton.interactable = true;
                if (showCta && ctaActionLabel != null)
                    ctaActionLabel.text = boundEvent.CtaButtonLabel;
            }
        }
    }

    private void SetProgressSectionVisible(bool visible)
    {
        if (progressSectionRoot != null)
        {
            progressSectionRoot.SetActive(visible);
        }
        else
        {
            if (eventProgressSlider != null)
                eventProgressSlider.gameObject.SetActive(visible);
            if (topRewardChestButton != null)
                topRewardChestButton.gameObject.SetActive(visible);
        }

        if (milestoneWidgets != null)
        {
            for (int i = 0; i < milestoneWidgets.Count; i++)
            {
                if (milestoneWidgets[i] != null && !visible)
                    milestoneWidgets[i].gameObject.SetActive(false);
            }
        }
    }

    private void RefreshMilestonesAndChest()
    {
        bool showProgress = boundEvent.ProgressMode == EventProgressMode.ProgressBarWithMilestones;
        if (!showProgress)
            return;

        IReadOnlyList<EventMilestoneEntry> milestones = boundEvent.Milestones;
        EventService.GetProgressBarValues(boundEvent, out _, out int maxProgress);
        RectTransform sliderRect = eventProgressSlider != null ? eventProgressSlider.GetComponent<RectTransform>() : null;

        if (milestoneWidgets != null)
        {
            for (int i = 0; i < milestoneWidgets.Count; i++)
            {
                MissionMilestoneWidget widget = milestoneWidgets[i];
                if (widget == null)
                    continue;

                bool hasEntry = milestones != null && i < milestones.Count && !string.IsNullOrEmpty(milestones[i].milestoneId);
                widget.gameObject.SetActive(hasEntry);
                if (!hasEntry)
                    continue;

                EventMilestoneEntry entry = milestones[i];
                bool complete = EventService.IsMilestoneComplete(boundEvent, entry);
                bool claimed = EventService.IsMilestoneClaimed(boundEvent, entry);
                widget.BindEventMilestone(entry, complete, claimed, OnMilestoneWidgetClicked);

                if (autoPositionMilestonesOnSlider && sliderRect != null && widget.transform.parent == sliderRect.parent)
                    PositionMilestoneAlongSlider(widget.GetComponent<RectTransform>(), sliderRect, entry.requiredProgress, maxProgress);
            }
        }

        if (topRewardChestButton == null)
            return;

        MissionMilestoneWidget.EnsureOpaqueButtonColors(topRewardChestButton);

        bool hasMilestones = milestones != null && milestones.Count > 0;
        topRewardChestButton.gameObject.SetActive(hasMilestones);
        if (!hasMilestones)
            return;

        EventMilestoneEntry finalMilestone = milestones[milestones.Count - 1];
        bool anyClaimable = EventService.TryGetFirstClaimableMilestone(boundEvent, out _);

        if (topRewardChestImage != null)
        {
            bool finalClaimed = EventService.IsMilestoneClaimed(boundEvent, finalMilestone);
            bool finalComplete = EventService.IsMilestoneComplete(boundEvent, finalMilestone);
            Sprite chestSprite = finalClaimed && finalMilestone.claimedSprite != null
                ? finalMilestone.claimedSprite
                : ((finalComplete || finalClaimed) && finalMilestone.completeSprite != null
                    ? finalMilestone.completeSprite
                    : finalMilestone.incompleteSprite);

            if (chestSprite != null)
                topRewardChestImage.sprite = chestSprite;

            bool hasClaimedArt = finalClaimed && finalMilestone.claimedSprite != null;
            float targetAlpha = (finalClaimed && !hasClaimedArt) ? claimedChestAlpha : 1f;
            topRewardChestImage.color = new Color(1f, 1f, 1f, targetAlpha);
        }

        topRewardChestButton.interactable = anyClaimable;
        topRewardChestButton.transform.DOKill();
        topRewardChestButton.transform
            .DOScale(anyClaimable ? 1.1f : 1f, 0.2f)
            .SetEase(anyClaimable ? Ease.OutBack : Ease.OutQuad)
            .SetUpdate(true)
            .SetLink(topRewardChestButton.gameObject);
    }

    private static void PositionMilestoneAlongSlider(
        RectTransform widgetRect,
        RectTransform sliderRect,
        int requiredProgress,
        int maxProgress)
    {
        if (widgetRect == null || sliderRect == null || maxProgress <= 0)
            return;

        float width = sliderRect.rect.width > 1f ? sliderRect.rect.width : Mathf.Abs(sliderRect.sizeDelta.x);
        if (width <= 1f)
            return;

        float ratio = Mathf.Clamp01((float)requiredProgress / maxProgress);
        float leftEdgeX = sliderRect.anchoredPosition.x - (width * sliderRect.pivot.x);
        Vector2 pos = widgetRect.anchoredPosition;
        pos.x = leftEdgeX + (width * ratio);
        widgetRect.anchoredPosition = pos;
    }

    private void RefreshLeaderboardSection()
    {
        bool showLeaderboard = boundEvent != null && boundEvent.EnableLeaderboard;
        SetLeaderboardSectionVisible(showLeaderboard);

        if (!showLeaderboard)
        {
            leaderboardRequestVersion++;
            ClearSpawnedLeaderboardRows();
            if (emptyLeaderboardStateRoot != null && emptyLeaderboardStateRoot != leaderboardRowPrefab)
                emptyLeaderboardStateRoot.SetActive(false);
            return;
        }

        // Render cached/local leaderboard score immediately (also works offline or in Editor)
        List<PlayGamesLeaderboardEntry> initialEntries = BuildMergedLeaderboardEntries(boundEvent, null);
        PopulateLeaderboardRows(initialEntries);

        PlayGamesService pg = PlayGamesService.Instance;
        if (pg != null && pg.IsAuthenticated && !string.IsNullOrWhiteSpace(boundEvent.LeaderboardKey))
        {
            int reqVersion = ++leaderboardRequestVersion;
            RefreshLeaderboardOnlineAsync(boundEvent, reqVersion);
        }
    }

    private void SetLeaderboardSectionVisible(bool visible)
    {
        if (leaderboardSectionRoot != null)
        {
            leaderboardSectionRoot.SetActive(visible);
        }
        else if (leaderboardRowContainer != null)
        {
            ScrollRect parentScroll = leaderboardRowContainer.GetComponentInParent<ScrollRect>(true);
            if (parentScroll != null && parentScroll.gameObject != gameObject)
                parentScroll.gameObject.SetActive(visible);
            else if (leaderboardRowContainer.gameObject != gameObject)
                leaderboardRowContainer.gameObject.SetActive(visible);
        }
    }

    private async void RefreshLeaderboardOnlineAsync(GameEventDefinition targetEvent, int reqVersion)
    {
        PlayGamesService pg = PlayGamesService.Instance;
        if (pg == null || targetEvent == null || !pg.IsAuthenticated)
            return;

        IReadOnlyList<PlayGamesLeaderboardEntry> remote =
            await pg.LoadLeaderboardEntriesAsync(targetEvent.LeaderboardKey, 20);

        if (this == null || !isActiveAndEnabled || boundEvent != targetEvent || reqVersion != leaderboardRequestVersion)
            return;

        List<PlayGamesLeaderboardEntry> merged = BuildMergedLeaderboardEntries(targetEvent, remote);
        PopulateLeaderboardRows(merged);
    }

    private static List<PlayGamesLeaderboardEntry> BuildMergedLeaderboardEntries(
        GameEventDefinition targetEvent,
        IReadOnlyList<PlayGamesLeaderboardEntry> remoteEntries)
    {
        var result = new List<PlayGamesLeaderboardEntry>();
        if (targetEvent == null)
            return result;

        bool hasLocal = EventService.TryGetLeaderboardDisplayScore(targetEvent, out long localScore, out bool lowerIsBetter);
        PlayGamesService pg = PlayGamesService.Instance;
        string localUserId = pg != null ? pg.PlayerId : null;
        string localDisplayName = (pg != null && !string.IsNullOrWhiteSpace(pg.DisplayName)) ? pg.DisplayName : "YOU";

        bool localMerged = false;
        if (remoteEntries != null)
        {
            for (int i = 0; i < remoteEntries.Count; i++)
            {
                PlayGamesLeaderboardEntry entry = remoteEntries[i];
                if (entry.score <= 0L && !entry.isLocalPlayer)
                    continue;

                bool isLocal = entry.isLocalPlayer
                    || (!string.IsNullOrEmpty(localUserId) && entry.userId == localUserId);
                if (isLocal)
                {
                    entry.isLocalPlayer = true;
                    if (string.IsNullOrWhiteSpace(entry.displayName))
                        entry.displayName = localDisplayName;
                    if (hasLocal && localScore > 0L)
                    {
                        entry.score = lowerIsBetter
                            ? (entry.score > 0L ? System.Math.Min(entry.score, localScore) : localScore)
                            : System.Math.Max(entry.score, localScore);
                    }
                    localMerged = true;
                }

                result.Add(entry);
            }
        }

        if (hasLocal && localScore > 0L && !localMerged)
        {
            result.Add(new PlayGamesLeaderboardEntry
            {
                userId = !string.IsNullOrEmpty(localUserId) ? localUserId : "local_player",
                displayName = localDisplayName,
                score = localScore,
                isLocalPlayer = true
            });
        }

        result.Sort((a, b) =>
        {
            int cmp = lowerIsBetter ? a.score.CompareTo(b.score) : b.score.CompareTo(a.score);
            return cmp != 0 ? cmp : b.isLocalPlayer.CompareTo(a.isLocalPlayer);
        });

        for (int i = 0; i < result.Count; i++)
        {
            PlayGamesLeaderboardEntry item = result[i];
            item.rank = i + 1;
            result[i] = item;
        }

        return result;
    }

    private void PopulateLeaderboardRows(List<PlayGamesLeaderboardEntry> entries)
    {
        ClearSpawnedLeaderboardRows();

        if (leaderboardRowContainer != null && leaderboardRowPrefab != null && entries != null)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                GameObject rowObj = Instantiate(leaderboardRowPrefab, leaderboardRowContainer, false);
                if (!rowObj.TryGetComponent(out EventLeaderboardRowWidget row))
                {
                    Debug.LogError("[EventDetailPopupUI] Assigned leaderboardRowPrefab is missing EventLeaderboardRowWidget component.", this);
                    if (Application.isPlaying)
                        Destroy(rowObj);
                    else
                        DestroyImmediate(rowObj);
                    break;
                }

                rowObj.transform.localScale = Vector3.one;
                rowObj.SetActive(true);
                row.Bind(entries[i]);
                spawnedLeaderboardRows.Add(row);
            }

            if (leaderboardRowContainer is RectTransform containerRect)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(containerRect);
                ScrollRect scroll = containerRect.GetComponentInParent<ScrollRect>();
                if (scroll != null)
                    scroll.verticalNormalizedPosition = 1f;
            }
        }

        if (emptyLeaderboardStateRoot != null && emptyLeaderboardStateRoot != leaderboardRowPrefab)
            emptyLeaderboardStateRoot.SetActive(spawnedLeaderboardRows.Count == 0);
    }

    private void ClearSpawnedLeaderboardRows()
    {
        for (int i = 0; i < spawnedLeaderboardRows.Count; i++)
        {
            if (spawnedLeaderboardRows[i] != null)
            {
                if (Application.isPlaying)
                    Destroy(spawnedLeaderboardRows[i].gameObject);
                else
                    DestroyImmediate(spawnedLeaderboardRows[i].gameObject);
            }
        }
        spawnedLeaderboardRows.Clear();
    }

    private void RefreshTasksList()
    {
        bool isTaskMode = boundEvent.GameplayMode == EventGameplayMode.TaskChecklist;

        if (taskListSectionRoot != null)
            taskListSectionRoot.SetActive(isTaskMode);
        else if (taskRowContainer != null)
        {
            ScrollRect parentScroll = taskRowContainer.GetComponentInParent<ScrollRect>(true);
            if (parentScroll != null && parentScroll.gameObject != gameObject)
                parentScroll.gameObject.SetActive(isTaskMode);
            else if (taskRowContainer.gameObject != gameObject)
                taskRowContainer.gameObject.SetActive(isTaskMode);
        }

        if (!isTaskMode)
        {
            ClearSpawnedRows();
            if (emptyTasksStateRoot != null && emptyTasksStateRoot != taskRowPrefab)
                emptyTasksStateRoot.SetActive(false);
            return;
        }

        if (taskRowContainer == null || taskRowPrefab == null)
            return;

        ClearSpawnedRows();

        IReadOnlyList<GameEventTaskEntry> allTasks = boundEvent.Tasks;
        if (allTasks != null)
        {
            var unclaimed = new List<GameEventTaskEntry>();
            var claimed = new List<GameEventTaskEntry>();

            for (int i = 0; i < allTasks.Count; i++)
            {
                GameEventTaskEntry t = allTasks[i];
                if (string.IsNullOrEmpty(t.taskId)) continue;

                if (EventService.IsTaskClaimed(boundEvent, t))
                    claimed.Add(t);
                else
                    unclaimed.Add(t);
            }

            SpawnTaskRows(unclaimed);
            SpawnTaskRows(claimed);
        }

        if (taskRowContainer is RectTransform containerRect)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(containerRect);
            ScrollRect scroll = containerRect.GetComponentInParent<ScrollRect>();
            if (scroll != null)
                scroll.verticalNormalizedPosition = 1f;
        }

        if (emptyTasksStateRoot != null && emptyTasksStateRoot != taskRowPrefab)
            emptyTasksStateRoot.SetActive(spawnedRows.Count == 0);
    }

    private void ClearSpawnedRows()
    {
        for (int i = 0; i < spawnedRows.Count; i++)
        {
            if (spawnedRows[i] != null)
            {
                if (Application.isPlaying)
                    Destroy(spawnedRows[i].gameObject);
                else
                    DestroyImmediate(spawnedRows[i].gameObject);
            }
        }
        spawnedRows.Clear();
    }

    private void SpawnTaskRows(List<GameEventTaskEntry> list)
    {
        for (int i = 0; i < list.Count; i++)
        {
            GameObject rowObj = Instantiate(taskRowPrefab, taskRowContainer, false);
            if (!rowObj.TryGetComponent(out MissionRowWidget row))
            {
                Debug.LogError("[EventDetailPopupUI] Assigned taskRowPrefab is missing MissionRowWidget component.", this);
                if (Application.isPlaying)
                    Destroy(rowObj);
                else
                    DestroyImmediate(rowObj);
                return;
            }

            rowObj.transform.localScale = Vector3.one;
            rowObj.SetActive(true);
            row.SetupEventTask(boundEvent, list[i], OnClaimTaskPressed);
            spawnedRows.Add(row);
        }
    }

    private MissionRowWidget FindSpawnedTaskRow(string taskId)
    {
        if (string.IsNullOrEmpty(taskId))
            return null;

        for (int i = 0; i < spawnedRows.Count; i++)
        {
            if (spawnedRows[i] != null && spawnedRows[i].EventTaskId == taskId)
                return spawnedRows[i];
        }
        return null;
    }

    private void OnClaimTaskPressed(GameEventDefinition def, GameEventTaskEntry task)
    {
        MissionRowWidget claimedRow = FindSpawnedTaskRow(task.taskId);
        isAnimatingRowClaim = true;
        bool claimed;
        try
        {
            claimed = EventService.TryClaimTask(def, task);
        }
        finally
        {
            isAnimatingRowClaim = false;
        }

        if (claimed)
        {
            UIAudio.Play(UISoundType.RewardClaim);
            RefreshHeaderAndSummary();
            RefreshMilestonesAndChest();
            RefreshLeaderboardSection();

            if (claimedRow != null)
            {
                spawnedRows.Remove(claimedRow);
                spawnedRows.Add(claimedRow);
                claimedRow.PlayClaimAndMoveToBottomAnimation();
            }
            else
            {
                RefreshTasksList();
            }
        }
        else
        {
            UIAudio.Play(UISoundType.ErrorOrLocked);
        }
    }

    private void OnTopChestClicked()
    {
        if (boundEvent == null)
            return;

        if (!EventService.TryGetFirstClaimableMilestone(boundEvent, out EventMilestoneEntry claimable))
        {
            UIAudio.Play(UISoundType.ErrorOrLocked);
            return;
        }

        OnMilestoneWidgetClicked(claimable);
    }

    private void OnMilestoneWidgetClicked(EventMilestoneEntry milestone)
    {
        if (boundEvent == null)
            return;

        if (EventService.TryClaimMilestone(boundEvent, milestone, out RewardBundle granted))
        {
            UIAudio.Play(UISoundType.RewardClaim);
            RefreshAll();
            if (granted != null && !granted.IsEmpty)
                CoinUI.TryShowRewardPopup(granted, alreadyGrantedBase: true);
        }
        else
        {
            UIAudio.Play(UISoundType.ErrorOrLocked);
        }
    }

    private void OnCtaClicked()
    {
        if (boundEvent == null || SceneLoader.State != SceneTransitionState.Idle)
            return;

        GameHaptics.Play(HapticEvent.UISelect);
        UIAudio.Play(UISoundType.ButtonClick);

        if (boundEvent.GameplayMode == EventGameplayMode.LevelClimb)
        {
            if (!EventService.IsEventActive(boundEvent))
            {
                UIAudio.Play(UISoundType.ErrorOrLocked);
                Debug.LogError($"[EventDetailPopupUI] Cannot launch expired event '{boundEvent.EventId}'.", this);
                RefreshAll();
                return;
            }

            int nextStage = EventService.GetNextPlayableStageIndex(boundEvent);
            if (nextStage < 0)
            {
                UIAudio.Play(UISoundType.ErrorOrLocked);
                Debug.LogError($"[EventDetailPopupUI] Cannot launch event '{boundEvent.EventId}' — invalid stage index ({nextStage}).", this);
                return;
            }

            LevelFlowController flow = SceneLoader.HasCustomBackendForTesting ? null : LevelFlowController.ResolveInstance();
            bool useInSceneLaunch = flow != null
                && (!SceneLoader.CanPerformRuntimeSceneTransition
                    || (!SceneLoader.HasCustomBackendForTesting && !SceneLoader.CanStreamScene(SceneNames.Gameplay))
                    || string.Equals(SceneManager.GetActiveScene().name, SceneNames.Gameplay, StringComparison.Ordinal));

            if (useInSceneLaunch)
            {
                if (flow.StartEventLevel(boundEvent, nextStage))
                    CloseSelf();
                return;
            }

            if (!GameplaySessionContext.TrySetEventStage(boundEvent, nextStage, requireActiveEvent: true))
            {
                UIAudio.Play(UISoundType.ErrorOrLocked);
                return;
            }

            if (!SceneLoader.TransitionTo(
                    SceneNames.Gameplay,
                    useLoadingScene: false,
                    fadeDuration: 0.3f,
                    suppressAutoRevealOnArrival: true))
            {
                GameplaySessionContext.ClearLaunchRequest();
                UIAudio.Play(UISoundType.ErrorOrLocked);
                return;
            }

            CloseSelf();
            return;
        }

        EventBannerActionType action = boundEvent.CtaActionType;
        UIPanelType targetPanel = boundEvent.CtaTargetPanel;
        RunnerModeKind runnerMode = boundEvent.CtaRunnerMode;

        if (action == EventBannerActionType.StartRunnerMode)
        {
            if (!EventService.IsEventActive(boundEvent))
            {
                UIAudio.Play(UISoundType.ErrorOrLocked);
                Debug.LogError($"[EventDetailPopupUI] Cannot launch Runner for expired event '{boundEvent.EventId}'.", this);
                RefreshAll();
                return;
            }

            if (ExecuteEventAction(action, targetPanel, runnerMode, originatingEvent: boundEvent))
                CloseSelf();
            return;
        }

        CloseSelf();
        ExecuteEventAction(action, targetPanel, runnerMode, originatingEvent: boundEvent);
    }

    private void OnCloseClicked()
    {
        GameHaptics.Play(HapticEvent.UISelect);
        UIAudio.Play(UISoundType.ButtonClick);
        CloseSelf();
        ReturnToEventMainScreen();
    }

    private void CloseSelf()
    {
        if (UIManager.Instance != null && UIManager.Instance.IsPanelOpen(UIPanelType.EventDetail))
            UIManager.Instance.ClosePanelIfOpen(UIPanelType.EventDetail);
        else
            Hide();
    }

    private void ReturnToEventMainScreen()
    {
        if (UIManager.Instance != null && UIManager.Instance.IsPanelRegistered(UIPanelType.Event))
        {
            if (UIManager.Instance.CurrentScreen != UIPanelType.Event)
            {
                UIManager.Instance.ShowScreen(UIPanelType.Event);
                return;
            }

            EventPanelUI registeredEventPanel = UIManager.Instance.GetPanel<EventPanelUI>(UIPanelType.Event);
            if (registeredEventPanel != null)
            {
                if (!registeredEventPanel.gameObject.activeSelf)
                    registeredEventPanel.gameObject.SetActive(true);
                registeredEventPanel.RefreshBanners();
                return;
            }
        }

        EventPanelUI parentEventPanel = transform.parent != null
            ? transform.parent.GetComponentInParent<EventPanelUI>(true)
            : null;
        if (parentEventPanel != null)
        {
            if (!parentEventPanel.gameObject.activeSelf)
                parentEventPanel.gameObject.SetActive(true);
            parentEventPanel.RefreshBanners();
        }
    }

    public static void ExecuteEventAction(EventBannerActionType actionType, UIPanelType targetPanel, RunnerModeKind runnerMode)
    {
        ExecuteEventAction(actionType, targetPanel, runnerMode, originatingEvent: null);
    }

    public static bool ExecuteEventAction(
        EventBannerActionType actionType,
        UIPanelType targetPanel,
        RunnerModeKind runnerMode,
        GameEventDefinition originatingEvent)
    {
        switch (actionType)
        {
            case EventBannerActionType.StartRunnerMode:
            {
                if (SceneLoader.State != SceneTransitionState.Idle)
                    return false;

                if (originatingEvent != null && !EventService.IsEventActive(originatingEvent))
                {
                    Debug.LogError($"[EventDetailPopupUI] Rejected Runner launch for inactive event '{originatingEvent.EventId}'.");
                    return false;
                }

                MazeRunnerService runner = SceneLoader.HasCustomBackendForTesting
                    ? null
                    : (MazeRunnerService.Instance != null ? MazeRunnerService.Instance : FindAnyObjectByType<MazeRunnerService>());

                bool useInSceneLaunch = runner != null
                    && (!SceneLoader.CanPerformRuntimeSceneTransition
                        || (!SceneLoader.HasCustomBackendForTesting && !SceneLoader.CanStreamScene(SceneNames.Gameplay))
                        || string.Equals(SceneManager.GetActiveScene().name, SceneNames.Gameplay, StringComparison.Ordinal));

                if (useInSceneLaunch)
                {
                    UIManager.Instance?.CloseAllPopups();
                    LevelFlowController.ResolveInstance()?.SetPendingRunnerOriginatingEvent(originatingEvent);
                    if (runner.StartRun(runnerMode))
                        return true;
                }
                else if (SceneLoader.CanPerformRuntimeSceneTransition)
                {
                    if (!GameplaySessionContext.TrySetMazeRunner(runnerMode, originatingEvent, requireActiveOriginatingEvent: true))
                        return false;

                    if (!SceneLoader.TransitionTo(
                            SceneNames.Gameplay,
                            useLoadingScene: false,
                            fadeDuration: 0.3f,
                            suppressAutoRevealOnArrival: true))
                    {
                        GameplaySessionContext.ClearLaunchRequest();
                        return false;
                    }

                    UIManager.Instance?.CloseAllPopups();
                    return true;
                }

                if (UIManager.Instance != null && UIManager.Instance.IsPanelRegistered(UIPanelType.Runner))
                {
                    UIManager.Instance.OpenPanel(UIPanelType.Runner);
                    return true;
                }

                return false;
            }

            case EventBannerActionType.JumpToPanel:
                if (targetPanel != UIPanelType.None && UIManager.Instance != null && UIManager.Instance.IsPanelRegistered(targetPanel))
                {
                    UIManager.Instance.OpenPanel(targetPanel);
                    return true;
                }
                return false;

            default:
                return false;
        }
    }

    private void ConfigureNonBlockingSlider()
    {
        if (eventProgressSlider == null)
            return;

        eventProgressSlider.interactable = false;
        eventProgressSlider.transition = Selectable.Transition.None;

        Graphic[] graphics = eventProgressSlider.GetComponentsInChildren<Graphic>(true);
        for (int i = 0; i < graphics.Length; i++)
        {
            if (graphics[i] != null)
                graphics[i].raycastTarget = false;
        }
    }

    private void BindButtons()
    {
        if (buttonsBound)
            return;
        buttonsBound = true;

        if (closeButton != null)
            closeButton.onClick.AddListener(OnCloseClicked);
        if (ctaActionButton != null)
            ctaActionButton.onClick.AddListener(OnCtaClicked);
        if (topRewardChestButton != null)
            topRewardChestButton.onClick.AddListener(OnTopChestClicked);
    }

    private void UnbindButtons()
    {
        if (!buttonsBound)
            return;
        buttonsBound = false;

        if (closeButton != null)
            closeButton.onClick.RemoveListener(OnCloseClicked);
        if (ctaActionButton != null)
            ctaActionButton.onClick.RemoveListener(OnCtaClicked);
        if (topRewardChestButton != null)
            topRewardChestButton.onClick.RemoveListener(OnTopChestClicked);
    }

    private void Subscribe()
    {
        if (subscribed)
            return;
        subscribed = true;

        EventService.EnsureInitialized();
        EventService.OnEventStateChanged += RefreshAll;
    }

    private void Unsubscribe()
    {
        if (!subscribed)
            return;
        subscribed = false;

        EventService.OnEventStateChanged -= RefreshAll;
    }
}
