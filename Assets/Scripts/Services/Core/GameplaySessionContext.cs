using System;
using UnityEngine;

public enum GameplaySessionMode
{
    None = 0,
    Campaign = 1,
    EventStage = 2,
    MazeRunner = 3
}

public enum MenuReturnDestination
{
    Map = 0,
    Runner = 1,
    EventDetail = 2
}

public readonly struct GameplayLaunchRequest
{
    public GameplaySessionMode Mode { get; }
    public LevelData CampaignLevel { get; }
    public GameEventDefinition EventDefinition { get; }
    public int EventStageIndex { get; }
    public LevelData StageLevelData { get; }
    public RunnerModeKind RunnerMode { get; }
    public GameEventDefinition OriginatingEvent { get; }
    public string OriginatingEventId { get; }
    public MenuReturnDestination OriginatingDestination { get; }

    public GameplayLaunchRequest(
        GameplaySessionMode mode,
        LevelData campaignLevel,
        GameEventDefinition eventDefinition,
        int eventStageIndex,
        LevelData stageLevelData,
        RunnerModeKind runnerMode,
        GameEventDefinition originatingEvent,
        string originatingEventId,
        MenuReturnDestination originatingDestination)
    {
        Mode = mode;
        CampaignLevel = campaignLevel;
        EventDefinition = eventDefinition;
        EventStageIndex = eventStageIndex;
        StageLevelData = stageLevelData;
        RunnerMode = runnerMode;
        OriginatingEvent = originatingEvent;
        OriginatingEventId = originatingEventId ?? string.Empty;
        OriginatingDestination = originatingDestination;
    }

    public bool IsValid()
    {
        switch (Mode)
        {
            case GameplaySessionMode.Campaign:
                return CampaignLevel != null && CampaignLevel.LayoutPrefab != null;

            case GameplaySessionMode.EventStage:
                return EventDefinition != null
                       && EventDefinition.EventLevels != null
                       && EventStageIndex >= 0
                       && EventStageIndex < EventDefinition.EventLevels.Count
                       && StageLevelData != null
                       && StageLevelData.LayoutPrefab != null
                       && ReferenceEquals(EventDefinition.EventLevels[EventStageIndex], StageLevelData);

            case GameplaySessionMode.MazeRunner:
                return Enum.IsDefined(typeof(RunnerModeKind), RunnerMode);

            default:
                return false;
        }
    }
}

public readonly struct MenuReturnRequest
{
    public MenuReturnDestination Destination { get; }
    public GameEventDefinition ReturningEvent { get; }
    public string ReturningEventId { get; }
    public RewardBundle PendingEventCompletionBonus { get; }

    public MenuReturnRequest(
        MenuReturnDestination destination,
        GameEventDefinition returningEvent,
        string returningEventId,
        RewardBundle pendingEventCompletionBonus)
    {
        Destination = destination;
        ReturningEvent = returningEvent;
        ReturningEventId = returningEventId ?? string.Empty;
        PendingEventCompletionBonus = pendingEventCompletionBonus;
    }
}

/// <summary>
/// Cross-scene launch and return handoff between MainMenu and Gameplay,
/// plus the synchronous startup-suppression latch for aborted timed-out Gameplay arrivals.
/// </summary>
public static class GameplaySessionContext
{
    private static GameplayLaunchRequest pendingLaunch;
    private static MenuReturnRequest pendingMenuReturn;
    private static bool hasPendingMenuReturn;

    public static bool HasPendingLaunch => pendingLaunch.Mode != GameplaySessionMode.None;
    public static bool HasPendingMenuReturn => hasPendingMenuReturn;
    public static bool IsStartupSuppressedByAbortedTransition { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void ResetStaticState()
    {
        ClearAll();
    }

    public static GameplayLaunchRequest PeekLaunchRequest() => pendingLaunch;
    public static MenuReturnRequest PeekMenuReturnRequest() => pendingMenuReturn;

    public static void SuppressGameplayStartupForAbortedTransition()
    {
        IsStartupSuppressedByAbortedTransition = true;
        ClearLaunchRequest();
    }

    public static void ClearStartupSuppression()
    {
        IsStartupSuppressedByAbortedTransition = false;
    }

    public static bool TrySetCampaignLevel(
        LevelData campaignLevel,
        MenuReturnDestination originatingDestination = MenuReturnDestination.Map)
    {
        if (SceneLoader.State != SceneTransitionState.Idle)
        {
            Debug.LogWarning($"[GameplaySessionContext] Rejected TrySetCampaignLevel while SceneLoader state is {SceneLoader.State}.");
            return false;
        }

        var request = new GameplayLaunchRequest(
            GameplaySessionMode.Campaign,
            campaignLevel,
            eventDefinition: null,
            eventStageIndex: -1,
            stageLevelData: null,
            runnerMode: RunnerModeKind.Endless,
            originatingEvent: null,
            originatingEventId: string.Empty,
            originatingDestination: originatingDestination);

        if (!request.IsValid())
        {
            Debug.LogError("[GameplaySessionContext] Invalid Campaign launch request (missing LevelData or LayoutPrefab).");
            ClearLaunchRequest();
            return false;
        }

        CommitLaunchRequest(request);
        return true;
    }

    public static bool TrySetEventStage(
        GameEventDefinition eventDefinition,
        int stageIndex,
        bool requireActiveEvent = true)
    {
        if (SceneLoader.State != SceneTransitionState.Idle)
        {
            Debug.LogWarning($"[GameplaySessionContext] Rejected TrySetEventStage while SceneLoader state is {SceneLoader.State}.");
            return false;
        }

        if (eventDefinition == null)
        {
            Debug.LogError("[GameplaySessionContext] Invalid EventStage launch request (eventDefinition is null).");
            ClearLaunchRequest();
            return false;
        }

        if (requireActiveEvent && !EventService.IsEventActive(eventDefinition))
        {
            Debug.LogError($"[GameplaySessionContext] Event '{eventDefinition.EventId}' is no longer active.");
            ClearLaunchRequest();
            return false;
        }

        var levels = eventDefinition.EventLevels;
        LevelData stageLevel = (levels != null && stageIndex >= 0 && stageIndex < levels.Count)
            ? levels[stageIndex]
            : null;

        var request = new GameplayLaunchRequest(
            GameplaySessionMode.EventStage,
            campaignLevel: null,
            eventDefinition: eventDefinition,
            eventStageIndex: stageIndex,
            stageLevelData: stageLevel,
            runnerMode: RunnerModeKind.Endless,
            originatingEvent: eventDefinition,
            originatingEventId: eventDefinition.EventId,
            originatingDestination: MenuReturnDestination.EventDetail);

        if (!request.IsValid())
        {
            Debug.LogError($"[GameplaySessionContext] Invalid EventStage launch request for event '{eventDefinition.EventId}', stageIndex={stageIndex}.");
            ClearLaunchRequest();
            return false;
        }

        CommitLaunchRequest(request);
        return true;
    }

    public static bool TrySetMazeRunner(
        RunnerModeKind runnerMode,
        GameEventDefinition originatingEvent = null,
        bool requireActiveOriginatingEvent = true)
    {
        if (SceneLoader.State != SceneTransitionState.Idle)
        {
            Debug.LogWarning($"[GameplaySessionContext] Rejected TrySetMazeRunner while SceneLoader state is {SceneLoader.State}.");
            return false;
        }

        if (originatingEvent != null && requireActiveOriginatingEvent && !EventService.IsEventActive(originatingEvent))
        {
            Debug.LogError($"[GameplaySessionContext] Originating event '{originatingEvent.EventId}' is no longer active for MazeRunner launch.");
            ClearLaunchRequest();
            return false;
        }

        var request = new GameplayLaunchRequest(
            GameplaySessionMode.MazeRunner,
            campaignLevel: null,
            eventDefinition: null,
            eventStageIndex: -1,
            stageLevelData: null,
            runnerMode: runnerMode,
            originatingEvent: originatingEvent,
            originatingEventId: originatingEvent != null ? originatingEvent.EventId : string.Empty,
            originatingDestination: originatingEvent != null ? MenuReturnDestination.EventDetail : MenuReturnDestination.Runner);

        if (!request.IsValid())
        {
            Debug.LogError($"[GameplaySessionContext] Invalid MazeRunner launch request (mode={runnerMode}).");
            ClearLaunchRequest();
            return false;
        }

        CommitLaunchRequest(request);
        return true;
    }

    public static bool TryConsumeLaunchRequest(out GameplayLaunchRequest request)
    {
        if (IsStartupSuppressedByAbortedTransition)
        {
            request = default;
            return false;
        }

        if (pendingLaunch.Mode == GameplaySessionMode.None || !pendingLaunch.IsValid())
        {
            pendingLaunch = default;
            request = default;
            return false;
        }

        request = pendingLaunch;
        pendingLaunch = default;
        return true;
    }

    public static void SetMenuReturn(
        MenuReturnDestination destination,
        GameEventDefinition returningEvent = null,
        RewardBundle pendingEventCompletionBonus = null)
    {
        RewardBundle clonedBonus = (pendingEventCompletionBonus != null && !pendingEventCompletionBonus.IsEmpty)
            ? new RewardBundle(pendingEventCompletionBonus.Items)
            : null;

        string returningId = returningEvent != null ? returningEvent.EventId : string.Empty;
        SetMenuReturn(new MenuReturnRequest(destination, returningEvent, returningId, clonedBonus));
    }

    public static void SetMenuReturn(MenuReturnRequest request)
    {
        RewardBundle clonedBonus = (request.PendingEventCompletionBonus != null && !request.PendingEventCompletionBonus.IsEmpty)
            ? new RewardBundle(request.PendingEventCompletionBonus.Items)
            : null;

        string returningId = !string.IsNullOrEmpty(request.ReturningEventId)
            ? request.ReturningEventId
            : (request.ReturningEvent != null ? request.ReturningEvent.EventId : string.Empty);

        pendingMenuReturn = new MenuReturnRequest(
            request.Destination,
            request.ReturningEvent,
            returningId,
            clonedBonus);
        hasPendingMenuReturn = true;
        pendingLaunch = default;
    }

    public static bool TryConsumeMenuReturn(out MenuReturnRequest request)
    {
        if (!hasPendingMenuReturn)
        {
            request = default;
            return false;
        }

        request = pendingMenuReturn;
        pendingMenuReturn = default;
        hasPendingMenuReturn = false;
        return true;
    }

    public static void ClearLaunchRequest()
    {
        pendingLaunch = default;
    }

    public static void ClearMenuReturn()
    {
        pendingMenuReturn = default;
        hasPendingMenuReturn = false;
    }

    public static void ClearAll()
    {
        ClearLaunchRequest();
        ClearMenuReturn();
        ClearStartupSuppression();
    }

    private static void CommitLaunchRequest(GameplayLaunchRequest request)
    {
        ClearStartupSuppression();
        ClearMenuReturn();
        pendingLaunch = request;
    }
}
