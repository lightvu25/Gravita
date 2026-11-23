using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor bootstrapper creating the 3 approved ScriptableObject assets for Live-Ops Events:
///   1. Assets/Data/Events/Event_NeonMazeRush.asset
///   2. Assets/Data/Events/Event_SectorStarHunt.asset
///   3. Assets/Data/Events/EventDatabase_Main.asset
/// Does NOT modify any Scene or UI Prefab.
/// </summary>
public static class EventAssetBootstrap
{
    public const string NeonMazeRushAssetPath = "Assets/Data/Events/Event_NeonMazeRush.asset";
    public const string SectorStarHuntAssetPath = "Assets/Data/Events/Event_SectorStarHunt.asset";
    public const string GravityTowerClimbAssetPath = "Assets/Data/Events/Event_GravityTowerClimb.asset";
    public const string EventDatabaseAssetPath = "Assets/Data/Events/EventDatabase_Main.asset";

    [MenuItem("Tools/Gravita/Bootstrap Live Event Assets")]
    public static void BootstrapMenuCommand()
    {
        EnsureEventAssetsExist(forceRebuild: true);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[EventAssetBootstrap] Created/updated Live Event ScriptableObject assets cleanly.");
    }

    public static void EnsureEventAssetsExist(bool forceRebuild = false)
    {
        GameEventDefinition neonRush = EnsureNeonMazeRushAsset(forceRebuild);
        GameEventDefinition starHunt = EnsureSectorStarHuntAsset(forceRebuild);
        GameEventDefinition gravityTower = EnsureGravityTowerClimbAsset(forceRebuild);
        EnsureDatabaseAsset(new[] { neonRush, starHunt, gravityTower }, forceRebuild);
    }

    private static GameEventDefinition EnsureNeonMazeRushAsset(bool forceRebuild)
    {
        GameEventDefinition asset = AssetDatabase.LoadAssetAtPath<GameEventDefinition>(NeonMazeRushAssetPath);
        if (asset != null && !forceRebuild)
            return asset;

        EnsureParentDirectoryExists(NeonMazeRushAssetPath);
        bool isNew = asset == null;
        if (isNew)
            asset = ScriptableObject.CreateInstance<GameEventDefinition>();

        asset.Configure(
            id: "event_neon_maze_rush",
            displayTitle: "NEON MAZE RUSH",
            rulesText: "Dive into Maze Runner mode and clear stitched rooms continuously without hitting traps. Reach each room milestone before the timer runs out to claim event rewards!",
            fixedDateSchedule: false,
            isoStartDate: string.Empty,
            daysDuration: 7,
            hideExpired: false,
            bannerClickAction: EventBannerActionType.OpenEventDetailPopup,
            detailCtaLabel: "PLAY MAZE RUNNER",
            detailCtaAction: EventBannerActionType.StartRunnerMode,
            detailCtaPanel: UIPanelType.Runner,
            detailCtaRunnerMode: RunnerModeKind.Endless,
            eventTasks: new[]
            {
                new GameEventTaskEntry
                {
                    taskId = "rush_rooms_03",
                    title = "Clear 3 Total Runner Rooms",
                    objectiveKind = EventObjectiveKind.RunnerLifetimeRooms,
                    missionType = MissionService.MissionType.CompleteLevels,
                    target = 3,
                    rewardType = MissionRewardType.Coins,
                    rewardAmount = 100,
                },
                new GameEventTaskEntry
                {
                    taskId = "rush_best_05",
                    title = "Reach Room 5 in a Runner Run",
                    objectiveKind = EventObjectiveKind.RunnerBestRooms,
                    missionType = MissionService.MissionType.CompleteLevels,
                    target = 5,
                    rewardType = MissionRewardType.Gems,
                    rewardAmount = 10,
                },
                new GameEventTaskEntry
                {
                    taskId = "rush_rooms_12",
                    title = "Clear 12 Total Runner Rooms",
                    objectiveKind = EventObjectiveKind.RunnerLifetimeRooms,
                    missionType = MissionService.MissionType.CompleteLevels,
                    target = 12,
                    rewardType = MissionRewardType.PowerUp,
                    rewardAmount = 2,
                    rewardPowerUpId = PowerUpIds.Breaker,
                },
            },
            highlightRewardAmount: 100,
            highlightRewardIcon: asset.BannerRewardIcon == null
                ? AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/UI/Icon/Coin.aseprite")
                : null);

        if (isNew)
            AssetDatabase.CreateAsset(asset, NeonMazeRushAssetPath);
        else
            EditorUtility.SetDirty(asset);

        return asset;
    }

    private static GameEventDefinition EnsureSectorStarHuntAsset(bool forceRebuild)
    {
        GameEventDefinition asset = AssetDatabase.LoadAssetAtPath<GameEventDefinition>(SectorStarHuntAssetPath);
        if (asset != null && !forceRebuild)
            return asset;

        EnsureParentDirectoryExists(SectorStarHuntAssetPath);
        bool isNew = asset == null;
        if (isNew)
            asset = ScriptableObject.CreateInstance<GameEventDefinition>();

        asset.Configure(
            id: "event_sector_star_hunt",
            displayTitle: "SECTOR STAR HUNT",
            rulesText: "Replay or advance through Campaign sectors to gather Stars, shatter Cracked Blocks, and beat levels cleanly without dying.",
            fixedDateSchedule: false,
            isoStartDate: string.Empty,
            daysDuration: 10,
            hideExpired: false,
            bannerClickAction: EventBannerActionType.OpenEventDetailPopup,
            detailCtaLabel: "GO TO CAMPAIGN MAP",
            detailCtaAction: EventBannerActionType.JumpToPanel,
            detailCtaPanel: UIPanelType.Map,
            detailCtaRunnerMode: RunnerModeKind.Endless,
            eventTasks: new[]
            {
                new GameEventTaskEntry
                {
                    taskId = "hunt_stars_10",
                    title = "Earn 10 Stars Across Stages",
                    objectiveKind = EventObjectiveKind.MissionTypeStat,
                    missionType = MissionService.MissionType.EarnStars,
                    target = 10,
                    rewardType = MissionRewardType.Coins,
                    rewardAmount = 120,
                },
                new GameEventTaskEntry
                {
                    taskId = "hunt_walls_15",
                    title = "Break 15 Cracked Bulkheads",
                    objectiveKind = EventObjectiveKind.MissionTypeStat,
                    missionType = MissionService.MissionType.BreakWalls,
                    target = 15,
                    rewardType = MissionRewardType.Coins,
                    rewardAmount = 180,
                },
                new GameEventTaskEntry
                {
                    taskId = "hunt_nodeath_05",
                    title = "Clear 5 Stages Without Dying",
                    objectiveKind = EventObjectiveKind.MissionTypeStat,
                    missionType = MissionService.MissionType.CompleteLevelsWithoutDying,
                    target = 5,
                    rewardType = MissionRewardType.Gems,
                    rewardAmount = 15,
                },
            },
            highlightRewardAmount: 15,
            highlightRewardIcon: asset.BannerRewardIcon == null
                ? AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/UI/Icon/Gem_Pack_Small.aseprite")
                : null);

        if (isNew)
            AssetDatabase.CreateAsset(asset, SectorStarHuntAssetPath);
        else
            EditorUtility.SetDirty(asset);

        return asset;
    }

    private static GameEventDefinition EnsureGravityTowerClimbAsset(bool forceRebuild)
    {
        GameEventDefinition asset = AssetDatabase.LoadAssetAtPath<GameEventDefinition>(GravityTowerClimbAssetPath);
        if (asset != null && !forceRebuild)
            return asset;

        EnsureParentDirectoryExists(GravityTowerClimbAssetPath);
        bool isNew = asset == null;
        if (isNew)
            asset = ScriptableObject.CreateInstance<GameEventDefinition>();

        IReadOnlyList<LevelData> existingLevels = asset.EventLevels;
        List<LevelData> initialStages = null;
        if (isNew || existingLevels == null || existingLevels.Count == 0)
        {
            initialStages = new List<LevelData>();
            string[] seedLevelPaths =
            {
                "Assets/Data/Levels/Level_001.asset",
                "Assets/Data/Levels/Level_002.asset",
                "Assets/Data/Levels/Level_003.asset"
            };
            for (int i = 0; i < seedLevelPaths.Length; i++)
            {
                LevelData lvl = AssetDatabase.LoadAssetAtPath<LevelData>(seedLevelPaths[i]);
                if (lvl != null)
                    initialStages.Add(lvl);
            }
        }

        Sprite coinSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/UI/Icon/Coin.aseprite");
        Sprite gemSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/UI/Icon/Gem_Pack_Small.aseprite");

        var milestones = new[]
        {
            new EventMilestoneEntry
            {
                milestoneId = "tower_stage_1",
                requiredProgress = 1,
                reward = new EventRewardSpec
                {
                    rewardType = MissionRewardType.Coins,
                    rewardAmount = 100,
                    rewardIcon = coinSprite
                }
            },
            new EventMilestoneEntry
            {
                milestoneId = "tower_stage_3",
                requiredProgress = 3,
                reward = new EventRewardSpec
                {
                    rewardType = MissionRewardType.Gems,
                    rewardAmount = 20,
                    rewardIcon = gemSprite
                }
            }
        };

        asset.ConfigureLevelClimb(
            id: "event_gravity_tower_climb",
            displayTitle: "GRAVITY TOWER",
            rulesText: "Ascend exclusive event floors one by one, unlock milestone chests along the climb bar, and compete on the event leaderboard!",
            fixedDateSchedule: false,
            isoStartDate: string.Empty,
            daysDuration: 7,
            hideExpired: false,
            eventProgressMode: EventProgressMode.ProgressBarWithMilestones,
            stageLevels: initialStages,
            firstClearCoinsPerStage: 25,
            allowReplay: true,
            milestoneEntries: milestones,
            finalCompletionReward: default,
            withLeaderboard: true,
            metric: EventLeaderboardMetric.HighestStageCleared,
            pgLeaderboardKey: PlayGamesConfig.LeaderboardEventGravityTower,
            detailCtaLabel: "CLIMB TOWER",
            highlightRewardAmount: 20,
            highlightRewardIcon: asset.BannerRewardIcon == null ? gemSprite : null);

        if (isNew)
            AssetDatabase.CreateAsset(asset, GravityTowerClimbAssetPath);
        else
            EditorUtility.SetDirty(asset);

        return asset;
    }

    private static void EnsureDatabaseAsset(
        GameEventDefinition[] defaultEvents,
        bool forceRebuild)
    {
        EventDatabase db = AssetDatabase.LoadAssetAtPath<EventDatabase>(EventDatabaseAssetPath);
        if (db != null && !forceRebuild)
            return;

        EnsureParentDirectoryExists(EventDatabaseAssetPath);
        bool isNew = db == null;
        if (isNew)
            db = ScriptableObject.CreateInstance<EventDatabase>();

        var combined = new List<GameEventDefinition>();
        if (db.Events != null)
        {
            for (int i = 0; i < db.Events.Count; i++)
            {
                if (db.Events[i] != null && !combined.Contains(db.Events[i]))
                    combined.Add(db.Events[i]);
            }
        }

        if (defaultEvents != null)
        {
            for (int i = 0; i < defaultEvents.Length; i++)
            {
                if (defaultEvents[i] != null && !combined.Contains(defaultEvents[i]))
                    combined.Add(defaultEvents[i]);
            }
        }

        db.SetEvents(combined);

        if (isNew)
            AssetDatabase.CreateAsset(db, EventDatabaseAssetPath);
        else
            EditorUtility.SetDirty(db);
    }

    private static void EnsureParentDirectoryExists(string assetPath)
    {
        string dir = Path.GetDirectoryName(assetPath)?.Replace('\\', '/');
        if (string.IsNullOrEmpty(dir) || AssetDatabase.IsValidFolder(dir))
            return;

        string[] parts = dir.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next))
                AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }
}
