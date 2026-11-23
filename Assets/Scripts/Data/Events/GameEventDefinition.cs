using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

public enum EventBannerActionType
{
    OpenEventDetailPopup = 0,
    JumpToPanel = 1,
    StartRunnerMode = 2,
}

public enum EventObjectiveKind
{
    MissionTypeStat = 0,
    RunnerBestRooms = 1,
    RunnerLifetimeRooms = 2,
}

public enum EventGameplayMode
{
    TaskChecklist = 0,
    LevelClimb = 1,
}

public enum EventProgressMode
{
    ProgressBarWithMilestones = 0,
    ClearAllOnly = 1,
}

public enum EventLeaderboardMetric
{
    HighestStageCleared = 0,
    TotalEventStars = 1,
    FewestTotalMoves = 2,
    TasksCompleted = 3,
}

[Serializable]
public struct EventRewardSpec
{
    public MissionRewardType rewardType;
    [Min(0)] public int rewardAmount;
    public string rewardPowerUpId;
    public string rewardCosmeticId;
    public Sprite rewardIcon;

    public bool HasReward => rewardType == MissionRewardType.Cosmetic
        ? !string.IsNullOrWhiteSpace(rewardCosmeticId)
        : rewardAmount > 0;

    public void Sanitize()
    {
        rewardAmount = rewardType == MissionRewardType.Cosmetic
            ? Mathf.Max(1, rewardAmount)
            : Mathf.Max(0, rewardAmount);
        if (string.IsNullOrWhiteSpace(rewardPowerUpId))
            rewardPowerUpId = PowerUpIds.Breaker;
        rewardCosmeticId ??= string.Empty;
    }
}

[Serializable]
public struct EventMilestoneEntry
{
    public string milestoneId;
    [Min(1)] public int requiredProgress;
    public EventRewardSpec reward;
    public Sprite incompleteSprite;
    public Sprite completeSprite;
    public Sprite claimedSprite;

    public void Sanitize()
    {
        milestoneId = milestoneId != null ? milestoneId.Trim() : string.Empty;
        requiredProgress = Mathf.Max(1, requiredProgress);
        reward.Sanitize();
    }
}

[Serializable]
public struct GameEventTaskEntry
{
    public string taskId;
    public string title;
    public EventObjectiveKind objectiveKind;
    public MissionService.MissionType missionType;
    [Min(1)] public int target;
    public MissionRewardType rewardType;
    [Min(0)] public int rewardAmount;
    public string rewardPowerUpId;
    public string rewardCosmeticId;
    public Sprite rewardIcon;

    public void Sanitize()
    {
        taskId = taskId != null ? taskId.Trim() : string.Empty;
        title = title != null ? title : string.Empty;
        target = Mathf.Max(1, target);
        rewardAmount = rewardType == MissionRewardType.Cosmetic
            ? Mathf.Max(1, rewardAmount)
            : Mathf.Max(0, rewardAmount);
        if (string.IsNullOrWhiteSpace(rewardPowerUpId))
            rewardPowerUpId = PowerUpIds.Breaker;
        rewardCosmeticId ??= string.Empty;
    }
}

/// <summary>
/// Data-driven ScriptableObject defining a Live-Ops Event banner, countdown schedule,
/// detail view copy/CTA routing, and claimable event tasks.
/// </summary>
[CreateAssetMenu(fileName = "NewGameEvent", menuName = "Gravita/Events/Game Event Definition")]
public class GameEventDefinition : ScriptableObject
{
    [Header("Identity & Banner Display")]
    [SerializeField] private string eventId = "event_01";
    [SerializeField] private string title = "NEW LIVE EVENT";
    [TextArea(2, 5)]
    [SerializeField] private string detailRulesText = "Complete objectives before the timer ends to earn rewards.";
    [SerializeField] private Sprite bannerBackgroundSprite;
    [FormerlySerializedAs("bannerSprite")]
    [SerializeField] private Sprite bannerIconSprite;
    [SerializeField] private Sprite detailBannerSprite;

    [Header("Banner Reward Display")]
    [Min(0)]
    [SerializeField] private int bannerRewardAmount;
    [SerializeField] private Sprite bannerRewardIcon;

    [Header("Schedule")]
    [Tooltip("False = rolling window starting from player's first view; True = fixed yyyy-MM-dd start date.")]
    [SerializeField] private bool useFixedDateSchedule = false;
    [SerializeField] private string startDateIso = "2026-11-01";
    [Min(1)]
    [SerializeField] private int durationDays = 7;
    [SerializeField] private bool hideWhenExpired = false;

    [Header("Event Mode & Structure")]
    [SerializeField] private EventGameplayMode gameplayMode = EventGameplayMode.TaskChecklist;
    [SerializeField] private EventProgressMode progressMode = EventProgressMode.ProgressBarWithMilestones;

    [Header("Click & Detail CTA Actions")]
    [SerializeField] private EventBannerActionType bannerAction = EventBannerActionType.OpenEventDetailPopup;
    [SerializeField] private string ctaButtonLabel = "PLAY NOW";
    [SerializeField] private EventBannerActionType ctaActionType = EventBannerActionType.JumpToPanel;
    [SerializeField] private UIPanelType ctaTargetPanel = UIPanelType.Map;
    [SerializeField] private RunnerModeKind ctaRunnerMode = RunnerModeKind.Endless;

    [Header("Event Tasks (TaskChecklist Mode)")]
    [SerializeField] private List<GameEventTaskEntry> tasks = new List<GameEventTaskEntry>();

    [Header("Level Climb Stages (LevelClimb Mode)")]
    [Tooltip("Dedicated LevelData sequence exclusive to this event (independent from Campaign stages).")]
    [SerializeField] private List<LevelData> eventLevels = new List<LevelData>();
    [Min(0)]
    [SerializeField] private int perStageFirstClearCoins = 25;
    [SerializeField] private bool allowReplayAfterCompletion = true;

    [Header("Progress Milestones & Completion Reward")]
    [SerializeField] private List<EventMilestoneEntry> milestones = new List<EventMilestoneEntry>();
    [Tooltip("Auto-granted when completing the final level in ClearAllOnly mode (or optional extra bonus on clear).")]
    [SerializeField] private EventRewardSpec completionReward;

    [Header("Optional Leaderboard")]
    [SerializeField] private bool enableLeaderboard = false;
    [SerializeField] private EventLeaderboardMetric leaderboardMetric = EventLeaderboardMetric.HighestStageCleared;
    [Tooltip("Leaderboard key mapped in PlayGamesConfig (e.g. 'event_gravity_tower').")]
    [SerializeField] private string leaderboardKey = string.Empty;

    public string EventId => !string.IsNullOrWhiteSpace(eventId) ? eventId : name;
    public string Title => !string.IsNullOrWhiteSpace(title) ? title : name;
    public string DetailRulesText => detailRulesText ?? string.Empty;
    public Sprite BannerBackgroundSprite => bannerBackgroundSprite;
    public Sprite BannerIconSprite => bannerIconSprite;
    public Sprite BannerSprite => bannerIconSprite;
    public Sprite DetailBannerSprite => detailBannerSprite != null
        ? detailBannerSprite
        : (bannerBackgroundSprite != null ? bannerBackgroundSprite : bannerIconSprite);
    public int BannerRewardAmount => Mathf.Max(0, bannerRewardAmount);
    public Sprite BannerRewardIcon => bannerRewardIcon;

    public bool UseFixedDateSchedule => useFixedDateSchedule;
    public string StartDateIso => startDateIso ?? string.Empty;
    public int DurationDays => Mathf.Max(1, durationDays);
    public bool HideWhenExpired => hideWhenExpired;

    public EventGameplayMode GameplayMode => gameplayMode;
    public EventProgressMode ProgressMode => progressMode;
    public EventBannerActionType BannerAction => bannerAction;
    public string CtaButtonLabel => !string.IsNullOrWhiteSpace(ctaButtonLabel) ? ctaButtonLabel : "PLAY NOW";
    public EventBannerActionType CtaActionType => ctaActionType;
    public UIPanelType CtaTargetPanel => ctaTargetPanel;
    public RunnerModeKind CtaRunnerMode => ctaRunnerMode;
    public IReadOnlyList<GameEventTaskEntry> Tasks => tasks;
    public IReadOnlyList<LevelData> EventLevels => eventLevels;
    public int PerStageFirstClearCoins => Mathf.Max(0, perStageFirstClearCoins);
    public bool AllowReplayAfterCompletion => allowReplayAfterCompletion;
    public IReadOnlyList<EventMilestoneEntry> Milestones => milestones;
    public EventRewardSpec CompletionReward => completionReward;
    public bool EnableLeaderboard => enableLeaderboard;
    public EventLeaderboardMetric LeaderboardMetric => leaderboardMetric;
    public string LeaderboardKey => leaderboardKey ?? string.Empty;

    public void Configure(
        string id,
        string displayTitle,
        string rulesText,
        bool fixedDateSchedule,
        string isoStartDate,
        int daysDuration,
        bool hideExpired,
        EventBannerActionType bannerClickAction,
        string detailCtaLabel,
        EventBannerActionType detailCtaAction,
        UIPanelType detailCtaPanel,
        RunnerModeKind detailCtaRunnerMode,
        IEnumerable<GameEventTaskEntry> eventTasks,
        int highlightRewardAmount = 0,
        Sprite highlightRewardIcon = null,
        Sprite cardBackground = null,
        Sprite cardIcon = null,
        Sprite popupBanner = null)
    {
        eventId = id;
        title = displayTitle;
        detailRulesText = rulesText;
        bannerRewardAmount = Mathf.Max(0, highlightRewardAmount);
        if (highlightRewardIcon != null) bannerRewardIcon = highlightRewardIcon;
        useFixedDateSchedule = fixedDateSchedule;
        startDateIso = isoStartDate ?? string.Empty;
        durationDays = Mathf.Max(1, daysDuration);
        hideWhenExpired = hideExpired;
        gameplayMode = EventGameplayMode.TaskChecklist;
        progressMode = EventProgressMode.ProgressBarWithMilestones;
        bannerAction = bannerClickAction;
        ctaButtonLabel = detailCtaLabel;
        ctaActionType = detailCtaAction;
        ctaTargetPanel = detailCtaPanel;
        ctaRunnerMode = detailCtaRunnerMode;
        if (cardBackground != null) bannerBackgroundSprite = cardBackground;
        if (cardIcon != null) bannerIconSprite = cardIcon;
        if (popupBanner != null) detailBannerSprite = popupBanner;

        tasks ??= new List<GameEventTaskEntry>();
        tasks.Clear();
        if (eventTasks != null)
        {
            foreach (GameEventTaskEntry entry in eventTasks)
                tasks.Add(entry);
        }

        Sanitize();
    }

    public void ConfigureLevelClimb(
        string id,
        string displayTitle,
        string rulesText,
        bool fixedDateSchedule,
        string isoStartDate,
        int daysDuration,
        bool hideExpired,
        EventProgressMode eventProgressMode,
        IEnumerable<LevelData> stageLevels,
        int firstClearCoinsPerStage = 25,
        bool allowReplay = true,
        IEnumerable<EventMilestoneEntry> milestoneEntries = null,
        EventRewardSpec finalCompletionReward = default,
        bool withLeaderboard = false,
        EventLeaderboardMetric metric = EventLeaderboardMetric.HighestStageCleared,
        string pgLeaderboardKey = "",
        string detailCtaLabel = "PLAY EVENT",
        int highlightRewardAmount = 0,
        Sprite highlightRewardIcon = null,
        Sprite cardBackground = null,
        Sprite cardIcon = null,
        Sprite popupBanner = null)
    {
        eventId = id;
        title = displayTitle;
        detailRulesText = rulesText;
        bannerRewardAmount = Mathf.Max(0, highlightRewardAmount);
        if (highlightRewardIcon != null) bannerRewardIcon = highlightRewardIcon;
        useFixedDateSchedule = fixedDateSchedule;
        startDateIso = isoStartDate ?? string.Empty;
        durationDays = Mathf.Max(1, daysDuration);
        hideWhenExpired = hideExpired;
        gameplayMode = EventGameplayMode.LevelClimb;
        progressMode = eventProgressMode;
        bannerAction = EventBannerActionType.OpenEventDetailPopup;
        ctaButtonLabel = detailCtaLabel;
        perStageFirstClearCoins = Mathf.Max(0, firstClearCoinsPerStage);
        allowReplayAfterCompletion = allowReplay;
        completionReward = finalCompletionReward;
        enableLeaderboard = withLeaderboard;
        leaderboardMetric = metric;
        leaderboardKey = pgLeaderboardKey ?? string.Empty;
        if (cardBackground != null) bannerBackgroundSprite = cardBackground;
        if (cardIcon != null) bannerIconSprite = cardIcon;
        if (popupBanner != null) detailBannerSprite = popupBanner;

        eventLevels ??= new List<LevelData>();
        if (stageLevels != null)
        {
            eventLevels.Clear();
            foreach (LevelData lvl in stageLevels)
            {
                if (lvl != null)
                    eventLevels.Add(lvl);
            }
        }

        SetMilestones(milestoneEntries);
        Sanitize();
    }

    public void SetMilestones(IEnumerable<EventMilestoneEntry> milestoneEntries)
    {
        milestones ??= new List<EventMilestoneEntry>();
        milestones.Clear();
        if (milestoneEntries != null)
        {
            foreach (EventMilestoneEntry entry in milestoneEntries)
                milestones.Add(entry);
        }
        Sanitize();
    }

    public void SetCompletionReward(EventRewardSpec rewardSpec)
    {
        completionReward = rewardSpec;
        Sanitize();
    }

    public void ConfigureLeaderboard(bool enabled, EventLeaderboardMetric metric, string key)
    {
        enableLeaderboard = enabled;
        leaderboardMetric = metric;
        leaderboardKey = key ?? string.Empty;
        Sanitize();
    }

    public void Sanitize()
    {
        eventId = eventId != null ? eventId.Trim() : string.Empty;
        durationDays = Mathf.Max(1, durationDays);
        bannerRewardAmount = Mathf.Max(0, bannerRewardAmount);
        perStageFirstClearCoins = Mathf.Max(0, perStageFirstClearCoins);
        leaderboardKey = leaderboardKey != null ? leaderboardKey.Trim() : string.Empty;

        tasks ??= new List<GameEventTaskEntry>();
        for (int i = 0; i < tasks.Count; i++)
        {
            GameEventTaskEntry t = tasks[i];
            t.Sanitize();
            tasks[i] = t;
        }

        eventLevels ??= new List<LevelData>();
        milestones ??= new List<EventMilestoneEntry>();
        for (int i = 0; i < milestones.Count; i++)
        {
            EventMilestoneEntry m = milestones[i];
            m.Sanitize();
            milestones[i] = m;
        }

        completionReward.Sanitize();
    }

    private void OnValidate()
    {
        Sanitize();
    }
}
