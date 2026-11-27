using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

public struct EventStageSettlementResult
{
    public string EventId;
    public int StageIndex;
    public bool IsFirstStageClear;
    public bool CompletedFinalStage;
    public int StageCoinsGranted;
    public RewardBundle CompletionBonusGranted;
    public RewardBundle TotalGrantedBundle;
    public bool UpdatedLeaderboardBest;
    public long LeaderboardBestScore;
}

/// <summary>
/// Live-Ops Event domain service managing rolling/fixed event windows via <see cref="LocalClock"/>,
/// task checklists, isolated Level Climb progression, progress milestones, optional GPGS leaderboards,
/// and idempotent reward claims through <see cref="RewardService"/>.
/// </summary>
public static class EventService
{
    public static event Action OnEventStateChanged;
    public static event Action<string, string, RewardBundle> OnEventTaskRewardClaimed;
    public static event Action<string, string, RewardBundle> OnEventMilestoneRewardClaimed;
    public static event Action<string, RewardBundle> OnEventCompletionRewardGranted;

    private static bool claimInProgress;
    private static bool eventsSubscribed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void ResetStaticState()
    {
        MissionService.OnMissionProgressChanged -= HandleExternalProgressChanged;
        MazeRunnerService.OnAnyRunEnded -= HandleRunnerRunEnded;
        eventsSubscribed = false;
        claimInProgress = false;
        OnEventStateChanged = null;
        OnEventTaskRewardClaimed = null;
        OnEventMilestoneRewardClaimed = null;
        OnEventCompletionRewardGranted = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    public static void EnsureInitialized()
    {
        if (eventsSubscribed)
            return;

        MissionService.OnMissionProgressChanged -= HandleExternalProgressChanged;
        MissionService.OnMissionProgressChanged += HandleExternalProgressChanged;
        MazeRunnerService.OnAnyRunEnded -= HandleRunnerRunEnded;
        MazeRunnerService.OnAnyRunEnded += HandleRunnerRunEnded;
        eventsSubscribed = true;
    }

    private static void HandleExternalProgressChanged() => OnEventStateChanged?.Invoke();
    private static void HandleRunnerRunEnded(RunnerRunSummary _) => OnEventStateChanged?.Invoke();

    public static bool TryGetEventWindowLocal(GameEventDefinition def, out DateTime startLocal, out DateTime endLocal)
    {
        DateTime now = LocalClock.Now;
        startLocal = now.Date;
        endLocal = now.Date.AddDays(1);

        if (def == null)
            return false;

        int duration = Mathf.Max(1, def.DurationDays);

        if (def.UseFixedDateSchedule)
        {
            if (!TryParseDateKey(def.StartDateIso, out DateTime parsedStart))
                return false;

            startLocal = parsedStart.Date;
            endLocal = startLocal.AddDays(duration);
            return true;
        }

        ProfileData profile = MissionService.EnsureProfileMigratedAndUpdated();
        if (profile == null)
        {
            endLocal = startLocal.AddDays(duration);
            return true;
        }

        string storedKey = profile.GetEventStartDateKey(def.EventId);
        if (!TryParseDateKey(storedKey, out DateTime rollingStart))
        {
            rollingStart = now.Date;
            profile.SetEventStartDateKey(def.EventId, LocalClock.FormatDateKey(rollingStart));
            SaveManager.TrySaveProfile(profile);
        }

        startLocal = rollingStart.Date;
        endLocal = startLocal.AddDays(duration);
        return true;
    }

    private static readonly string[] AcceptedDateFormats = { "yyyy_MM_dd", "yyyy-MM-dd" };

    private static bool TryParseDateKey(string rawKey, out DateTime parsedDate)
    {
        if (string.IsNullOrWhiteSpace(rawKey))
        {
            parsedDate = default;
            return false;
        }

        return DateTime.TryParseExact(
            rawKey.Trim(),
            AcceptedDateFormats,
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out parsedDate);
    }

    public static bool IsEventActive(GameEventDefinition def)
    {
        if (def == null || !TryGetEventWindowLocal(def, out DateTime startLocal, out DateTime endLocal))
            return false;

        DateTime now = LocalClock.Now;
        return now >= startLocal && now < endLocal;
    }

    public static TimeSpan GetRemainingTime(GameEventDefinition def)
    {
        if (def == null || !TryGetEventWindowLocal(def, out DateTime startLocal, out DateTime endLocal))
            return TimeSpan.Zero;

        DateTime now = LocalClock.Now;
        if (now < startLocal)
            return startLocal - now;

        TimeSpan remaining = endLocal - now;
        return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
    }

    public static string FormatRemainingTime(GameEventDefinition def)
    {
        if (def == null || !TryGetEventWindowLocal(def, out DateTime startLocal, out DateTime endLocal))
            return "ENDED";

        DateTime now = LocalClock.Now;
        if (now < startLocal)
        {
            TimeSpan untilStart = startLocal - now;
            return untilStart.TotalDays >= 1d
                ? $"STARTS IN {(int)untilStart.TotalDays}D {untilStart.Hours}H"
                : $"STARTS IN {Mathf.Max(0, (int)untilStart.TotalHours)}H {untilStart.Minutes}M";
        }

        TimeSpan rem = endLocal - now;
        if (rem <= TimeSpan.Zero)
            return "ENDED";

        return rem.TotalDays >= 1d
            ? $"{(int)rem.TotalDays}D {rem.Hours}H LEFT"
            : $"{Mathf.Max(0, (int)rem.TotalHours)}H {rem.Minutes}M LEFT";
    }

    public static string FormatBannerCountdown(GameEventDefinition def)
    {
        if (def == null || !TryGetEventWindowLocal(def, out DateTime startLocal, out DateTime endLocal))
            return "0d 0h 0m";

        DateTime now = LocalClock.Now;
        TimeSpan rem = now < startLocal ? (startLocal - now) : (endLocal - now);
        if (rem <= TimeSpan.Zero)
            return "0d 0h 0m";

        int days = Mathf.Max(0, (int)rem.TotalDays);
        int hours = Mathf.Clamp(rem.Hours, 0, 23);
        int minutes = Mathf.Clamp(rem.Minutes, 0, 59);
        return $"{days}d {hours}h {minutes}m";
    }

    public static int GetTaskProgress(GameEventDefinition def, GameEventTaskEntry task)
    {
        if (def == null || string.IsNullOrEmpty(task.taskId))
            return 0;

        int raw = 0;
        switch (task.objectiveKind)
        {
            case EventObjectiveKind.RunnerBestRooms:
            {
                ProfileData profile = SaveManager.loadProfile();
                raw = profile != null ? Mathf.Max(0, profile.bestRunnerEndlessRooms) : 0;
                break;
            }
            case EventObjectiveKind.RunnerLifetimeRooms:
            {
                ProfileData profile = SaveManager.loadProfile();
                raw = profile != null ? Mathf.Max(0, profile.lifetimeRunnerRoomsCleared) : 0;
                break;
            }
            default:
                raw = MissionService.GetProgress(task.missionType, 1, MissionCategory.Achievement);
                break;
        }

        return IsTaskClaimed(def, task) ? Mathf.Max(raw, Mathf.Max(1, task.target)) : raw;
    }

    public static bool IsTaskClaimed(GameEventDefinition def, GameEventTaskEntry task)
    {
        if (def == null || string.IsNullOrEmpty(task.taskId))
            return false;

        ProfileData profile = MissionService.EnsureProfileMigratedAndUpdated();
        if (profile == null)
            return false;

        string rewardId = EconomyRewardIds.EventTask(def.EventId, task.taskId);
        if (!string.IsNullOrEmpty(rewardId) && profile.HasClaimedReward(rewardId))
            return true;

        string key = BuildCompositeKey(def.EventId, task.taskId);
        return profile.claimedEventTaskIds != null && profile.claimedEventTaskIds.Contains(key);
    }

    public static bool IsTaskComplete(GameEventDefinition def, GameEventTaskEntry task)
    {
        if (def == null || string.IsNullOrEmpty(task.taskId))
            return false;

        return IsTaskClaimed(def, task) || GetTaskProgress(def, task) >= Mathf.Max(1, task.target);
    }

    public static bool HasAnyClaimableTask(GameEventDefinition def)
    {
        if (def == null || !IsEventActive(def) || def.Tasks == null)
            return false;

        IReadOnlyList<GameEventTaskEntry> list = def.Tasks;
        for (int i = 0; i < list.Count; i++)
        {
            if (IsTaskComplete(def, list[i]) && !IsTaskClaimed(def, list[i]))
                return true;
        }

        return false;
    }

    public static int GetClearedStageCount(GameEventDefinition def)
    {
        if (def == null || def.EventLevels == null)
            return 0;

        ProfileData profile = MissionService.EnsureProfileMigratedAndUpdated();
        if (profile == null)
            return 0;

        return Mathf.Clamp(profile.GetEventClearedStageCount(def.EventId), 0, def.EventLevels.Count);
    }

    public static bool IsEventAllStagesCleared(GameEventDefinition def)
    {
        if (def == null || def.EventLevels == null || def.EventLevels.Count == 0)
            return false;

        return GetClearedStageCount(def) >= def.EventLevels.Count;
    }

    public static int GetNextPlayableStageIndex(GameEventDefinition def)
    {
        if (def == null || def.EventLevels == null || def.EventLevels.Count == 0)
            return -1;

        int cleared = GetClearedStageCount(def);
        if (cleared < def.EventLevels.Count)
            return cleared;

        return def.AllowReplayAfterCompletion ? 0 : -1;
    }

    public static void GetProgressBarValues(GameEventDefinition def, out int current, out int max)
    {
        if (def == null)
        {
            current = 0;
            max = 1;
            return;
        }

        if (def.GameplayMode == EventGameplayMode.LevelClimb)
        {
            max = Mathf.Max(1, def.EventLevels != null ? def.EventLevels.Count : 1);
            current = Mathf.Clamp(GetClearedStageCount(def), 0, max);
            return;
        }

        max = Mathf.Max(1, def.Tasks != null ? def.Tasks.Count : 1);
        current = Mathf.Clamp(GetClaimedTaskCount(def), 0, max);
    }

    public static int GetRawProgressCount(GameEventDefinition def)
    {
        if (def == null)
            return 0;

        return def.GameplayMode == EventGameplayMode.LevelClimb
            ? GetClearedStageCount(def)
            : GetClaimedTaskCount(def);
    }

    public static bool IsMilestoneClaimed(GameEventDefinition def, EventMilestoneEntry milestone)
    {
        if (def == null || string.IsNullOrEmpty(milestone.milestoneId))
            return false;

        ProfileData profile = MissionService.EnsureProfileMigratedAndUpdated();
        if (profile == null)
            return false;

        string rewardId = EconomyRewardIds.EventMilestone(def.EventId, milestone.milestoneId);
        if (!string.IsNullOrEmpty(rewardId) && profile.HasClaimedReward(rewardId))
            return true;

        string key = BuildCompositeKey(def.EventId, milestone.milestoneId);
        return profile.claimedEventMilestoneIds != null && profile.claimedEventMilestoneIds.Contains(key);
    }

    public static bool IsMilestoneComplete(GameEventDefinition def, EventMilestoneEntry milestone)
    {
        if (def == null || string.IsNullOrEmpty(milestone.milestoneId))
            return false;

        return IsMilestoneClaimed(def, milestone) || GetRawProgressCount(def) >= Mathf.Max(1, milestone.requiredProgress);
    }

    public static bool CanClaimMilestone(GameEventDefinition def, EventMilestoneEntry milestone)
    {
        return def != null
            && IsEventActive(def)
            && !IsMilestoneClaimed(def, milestone)
            && IsMilestoneComplete(def, milestone);
    }

    public static bool HasAnyClaimableMilestone(GameEventDefinition def)
    {
        if (def == null || def.ProgressMode != EventProgressMode.ProgressBarWithMilestones || !IsEventActive(def) || def.Milestones == null)
            return false;

        IReadOnlyList<EventMilestoneEntry> list = def.Milestones;
        for (int i = 0; i < list.Count; i++)
        {
            if (CanClaimMilestone(def, list[i]))
                return true;
        }

        return false;
    }

    public static bool TryGetFirstClaimableMilestone(GameEventDefinition def, out EventMilestoneEntry milestone)
    {
        milestone = default;
        if (def == null || def.Milestones == null || !IsEventActive(def))
            return false;

        IReadOnlyList<EventMilestoneEntry> list = def.Milestones;
        for (int i = 0; i < list.Count; i++)
        {
            if (CanClaimMilestone(def, list[i]))
            {
                milestone = list[i];
                return true;
            }
        }

        return false;
    }

    public static bool IsEventCompletionRewardClaimed(GameEventDefinition def)
    {
        if (def == null)
            return false;

        ProfileData profile = MissionService.EnsureProfileMigratedAndUpdated();
        if (profile == null)
            return false;

        string rewardId = EconomyRewardIds.EventCompletion(def.EventId);
        if (!string.IsNullOrEmpty(rewardId) && profile.HasClaimedReward(rewardId))
            return true;

        return profile.completedEventIds != null && profile.completedEventIds.Contains(def.EventId);
    }

    public static bool TryClaimMilestone(GameEventDefinition def, EventMilestoneEntry milestone)
    {
        return TryClaimMilestone(def, milestone, out _);
    }

    public static bool TryClaimMilestone(GameEventDefinition def, EventMilestoneEntry milestone, out RewardBundle grantedBundle)
    {
        grantedBundle = null;
        if (claimInProgress || MissionService.SimulateRewardFailureForTesting)
            return false;

        if (def == null || string.IsNullOrEmpty(milestone.milestoneId) || !CanClaimMilestone(def, milestone))
            return false;

        EnsureInitialized();
        claimInProgress = true;
        try
        {
            string rewardId = EconomyRewardIds.EventMilestone(def.EventId, milestone.milestoneId);
            string compositeKey = BuildCompositeKey(def.EventId, milestone.milestoneId);
            RewardBundle payout = BuildRewardBundle(milestone.reward);

            var tx = new RewardTransaction
            {
                RewardId = rewardId,
                RequireUniqueRewardId = true,
                Payout = payout,
                RejectIfSkillCapExceeded = milestone.reward.rewardType == MissionRewardType.PowerUp,
                RejectIfCosmeticAlreadyOwned = false,
                Reason = $"EventMilestoneClaim_{def.EventId}_{milestone.milestoneId}",
                OnBeforeSaveMutateProfile = p =>
                {
                    p.Sanitize();
                    if (!p.claimedEventMilestoneIds.Contains(compositeKey))
                        p.claimedEventMilestoneIds.Add(compositeKey);
                }
            };

            RewardTransactionResult result = RewardService.ExecuteTransaction(tx);
            if (!result.Succeeded)
                return false;

            grantedBundle = payout;
            OnEventMilestoneRewardClaimed?.Invoke(def.EventId, milestone.milestoneId, payout);
            OnEventStateChanged?.Invoke();
            return true;
        }
        finally
        {
            claimInProgress = false;
        }
    }

    public static EventStageSettlementResult SettleEventStageCompletion(
        GameEventDefinition def,
        int stageIndex,
        int starsEarned,
        int movesUsed)
    {
        var summary = new EventStageSettlementResult
        {
            EventId = def != null ? def.EventId : string.Empty,
            StageIndex = stageIndex,
            TotalGrantedBundle = new RewardBundle()
        };

        if (def == null || def.EventLevels == null || stageIndex < 0 || stageIndex >= def.EventLevels.Count)
            return summary;

        EnsureInitialized();
        ProfileData snapshot = MissionService.EnsureProfileMigratedAndUpdated();
        if (snapshot == null)
            return summary;

        bool eventActive = IsEventActive(def);
        int clampedStars = Mathf.Clamp(starsEarned, 0, 3);
        int totalStages = def.EventLevels.Count;

        string stageRewardId = EconomyRewardIds.EventStageFirstClear(def.EventId, stageIndex);
        bool firstStageClear = !snapshot.HasClaimedReward(stageRewardId);
        int stageCoins = (eventActive && firstStageClear) ? Mathf.Max(0, def.PerStageFirstClearCoins) : 0;

        bool completedFinalStage = stageIndex + 1 >= totalStages;
        string completionRewardId = EconomyRewardIds.EventCompletion(def.EventId);
        bool shouldGrantCompletion = eventActive
            && completedFinalStage
            && def.CompletionReward.HasReward
            && !snapshot.HasClaimedReward(completionRewardId)
            && (snapshot.completedEventIds == null || !snapshot.completedEventIds.Contains(def.EventId));

        RewardBundle completionBundle = shouldGrantCompletion ? BuildRewardBundle(def.CompletionReward) : null;
        var combinedBundle = new RewardBundle();
        if (stageCoins > 0)
            combinedBundle.Add(RewardType.Coins, stageCoins);
        if (completionBundle != null && !completionBundle.IsEmpty)
        {
            for (int i = 0; i < completionBundle.Items.Count; i++)
                combinedBundle.Add(completionBundle.Items[i]);
        }

        bool lbUpdated = false;
        long lbScore = 0L;

        Action<ProfileData> mutateProfile = p =>
        {
            p.Sanitize();
            if (eventActive)
            {
                int prevCleared = p.GetEventClearedStageCount(def.EventId);
                if (stageIndex <= prevCleared && stageIndex + 1 > prevCleared)
                    p.SetEventClearedStageCountMax(def.EventId, stageIndex + 1);
            }

            p.SetEventStageStarsBest(def.EventId, stageIndex, clampedStars);
            if (movesUsed > 0)
                p.SetEventStageBestMoves(def.EventId, stageIndex, movesUsed);

            if (completedFinalStage && eventActive && !p.completedEventIds.Contains(def.EventId))
                p.completedEventIds.Add(def.EventId);

            if (def.EnableLeaderboard)
                lbUpdated = TryUpdateLeaderboardRecord(def, p, out lbScore);
        };

        bool persisted = false;
        if (!combinedBundle.IsEmpty)
        {
            string primaryRewardId;
            string[] additionalIds = null;
            if (stageCoins > 0 && shouldGrantCompletion)
            {
                primaryRewardId = completionRewardId;
                additionalIds = new[] { stageRewardId };
            }
            else if (shouldGrantCompletion)
            {
                primaryRewardId = completionRewardId;
            }
            else
            {
                primaryRewardId = stageRewardId;
            }

            var tx = new RewardTransaction
            {
                RewardId = primaryRewardId,
                RequireUniqueRewardId = true,
                AdditionalRewardIdsToMark = additionalIds,
                Payout = combinedBundle,
                RejectIfSkillCapExceeded = false,
                RejectIfCosmeticAlreadyOwned = false,
                Reason = $"EventStageClear_{def.EventId}_{stageIndex:D3}",
                OnBeforeSaveMutateProfile = mutateProfile
            };

            RewardTransactionResult txResult = RewardService.ExecuteTransaction(tx);
            persisted = txResult.Succeeded;
        }
        else
        {
            if (firstStageClear && eventActive)
                snapshot.MarkRewardClaimed(stageRewardId);
            if (completedFinalStage && eventActive && def.CompletionReward.HasReward)
                snapshot.MarkRewardClaimed(completionRewardId);
            mutateProfile(snapshot);
            persisted = SaveManager.TrySaveProfile(snapshot);
        }

        if (!persisted)
            return summary;

        summary.IsFirstStageClear = firstStageClear;
        summary.CompletedFinalStage = completedFinalStage;
        summary.StageCoinsGranted = stageCoins;
        summary.CompletionBonusGranted = completionBundle;
        summary.TotalGrantedBundle = combinedBundle;
        summary.UpdatedLeaderboardBest = lbUpdated;
        summary.LeaderboardBestScore = lbScore;

        if (lbUpdated && def.EnableLeaderboard && lbScore > 0L && !string.IsNullOrWhiteSpace(def.LeaderboardKey))
            _ = PlayGamesService.Instance?.TryReportLeaderboardScoreAsync(def.LeaderboardKey, lbScore);

        if (completionBundle != null && !completionBundle.IsEmpty)
            OnEventCompletionRewardGranted?.Invoke(def.EventId, completionBundle);

        OnEventStateChanged?.Invoke();
        return summary;
    }

    public static bool TryGetLeaderboardDisplayScore(GameEventDefinition def, out long score, out bool lowerIsBetter)
    {
        score = 0L;
        lowerIsBetter = def != null && def.LeaderboardMetric == EventLeaderboardMetric.FewestTotalMoves;
        if (def == null || !def.EnableLeaderboard)
            return false;

        ProfileData profile = SaveManager.loadProfile();
        if (profile == null)
            return false;

        if (profile.TryGetEventLeaderboardBest(def.EventId, out score, out bool savedLowerIsBetter))
        {
            lowerIsBetter = savedLowerIsBetter;
            return score > 0L;
        }

        score = ComputeCurrentLeaderboardMetric(def, profile, out lowerIsBetter);
        return score > 0L;
    }

    private static bool TryUpdateLeaderboardRecord(GameEventDefinition def, ProfileData profile, out long newScore)
    {
        newScore = ComputeCurrentLeaderboardMetric(def, profile, out bool lowerIsBetter);
        if (newScore <= 0L)
            return false;

        return profile.UpdateEventLeaderboardBest(def.EventId, newScore, lowerIsBetter);
    }

    private static long ComputeCurrentLeaderboardMetric(GameEventDefinition def, ProfileData profile, out bool lowerIsBetter)
    {
        lowerIsBetter = false;
        if (def == null || profile == null)
            return 0L;

        switch (def.LeaderboardMetric)
        {
            case EventLeaderboardMetric.TotalEventStars:
            {
                if (def.EventLevels == null) return 0L;
                long starsSum = 0L;
                for (int i = 0; i < def.EventLevels.Count; i++)
                    starsSum += profile.GetEventStageStars(def.EventId, i);
                return starsSum;
            }

            case EventLeaderboardMetric.FewestTotalMoves:
            {
                lowerIsBetter = true;
                if (def.EventLevels == null || def.EventLevels.Count == 0)
                    return 0L;

                long movesSum = 0L;
                for (int i = 0; i < def.EventLevels.Count; i++)
                {
                    int stageBest = profile.GetEventStageBestMoves(def.EventId, i);
                    if (stageBest <= 0)
                        return 0L; // Metric unlocks once every event stage is cleared cleanly.
                    movesSum += stageBest;
                }
                return movesSum;
            }

            case EventLeaderboardMetric.TasksCompleted:
                return GetClaimedTaskCount(def);

            default:
                return profile.GetEventClearedStageCount(def.EventId);
        }
    }

    public static RewardBundle BuildRewardBundle(EventRewardSpec spec)
    {
        return AchievementService.BuildRewardBundle(
            spec.rewardType,
            spec.rewardAmount,
            spec.rewardPowerUpId,
            spec.rewardCosmeticId);
    }

    public static int GetClaimedTaskCount(GameEventDefinition def)
    {
        if (def == null || def.Tasks == null)
            return 0;

        int count = 0;
        IReadOnlyList<GameEventTaskEntry> list = def.Tasks;
        for (int i = 0; i < list.Count; i++)
        {
            if (IsTaskClaimed(def, list[i]))
                count++;
        }

        return count;
    }

    public static bool TryClaimTask(GameEventDefinition def, GameEventTaskEntry task)
    {
        if (claimInProgress || MissionService.SimulateRewardFailureForTesting)
            return false;

        if (def == null || string.IsNullOrEmpty(task.taskId))
            return false;

        if (!IsEventActive(def))
            return false;

        if (IsTaskClaimed(def, task) || !IsTaskComplete(def, task))
            return false;

        EnsureInitialized();
        claimInProgress = true;
        try
        {
            string rewardId = EconomyRewardIds.EventTask(def.EventId, task.taskId);
            string compositeKey = BuildCompositeKey(def.EventId, task.taskId);
            RewardBundle payout = AchievementService.BuildRewardBundle(
                task.rewardType,
                task.rewardAmount,
                task.rewardPowerUpId,
                task.rewardCosmeticId);

            bool lbUpdated = false;
            long lbScore = 0L;
            var tx = new RewardTransaction
            {
                RewardId = rewardId,
                RequireUniqueRewardId = true,
                Payout = payout,
                RejectIfSkillCapExceeded = task.rewardType == MissionRewardType.PowerUp,
                RejectIfCosmeticAlreadyOwned = false,
                Reason = $"EventTaskClaim_{def.EventId}_{task.taskId}",
                OnBeforeSaveMutateProfile = p =>
                {
                    p.Sanitize();
                    if (!p.claimedEventTaskIds.Contains(compositeKey))
                        p.claimedEventTaskIds.Add(compositeKey);
                    if (def.EnableLeaderboard && def.LeaderboardMetric == EventLeaderboardMetric.TasksCompleted)
                        lbUpdated = TryUpdateLeaderboardRecord(def, p, out lbScore);
                }
            };

            RewardTransactionResult result = RewardService.ExecuteTransaction(tx);
            if (!result.Succeeded)
                return false;

            if (lbUpdated && def.EnableLeaderboard && lbScore > 0L && !string.IsNullOrWhiteSpace(def.LeaderboardKey))
                _ = PlayGamesService.Instance?.TryReportLeaderboardScoreAsync(def.LeaderboardKey, lbScore);

            OnEventTaskRewardClaimed?.Invoke(def.EventId, task.taskId, payout);
            OnEventStateChanged?.Invoke();
            return true;
        }
        finally
        {
            claimInProgress = false;
        }
    }

    private static string BuildCompositeKey(string eventId, string entryId) => $"{eventId}::{entryId}";
}
