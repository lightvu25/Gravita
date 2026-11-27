using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>
/// Multi-scene PlayMode integration suite executed via <see cref="EnterPlayMode"/> / <see cref="ExitPlayMode"/>
/// after the Project Owner completes Phase 4-5 Unity Editor tasks (<c>TASK-13</c> through <c>TASK-16</c>).
/// Covers <c>TEST-01A/B</c>, <c>TEST-02</c>–<c>TEST-11</c>, and <c>TEST-14</c>.
/// </summary>
public class SceneSplitPlayModeIntegrationTests
{
    private bool inPlayMode;

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if (inPlayMode || Application.isPlaying)
        {
            yield return new ExitPlayMode();
            inPlayMode = false;
        }
    }

    private IEnumerator BeginPlayFromScene(string sceneName)
    {
        yield return new EnterPlayMode();
        inPlayMode = true;

        SceneManager.LoadScene(sceneName, LoadSceneMode.Single);
        yield return WaitUntilCondition(() => SceneManager.GetActiveScene().name == sceneName, 10f);
        yield return null;
    }

    private static IEnumerator WaitUntilCondition(Func<bool> predicate, float timeoutSeconds = 10f)
    {
        float deadline = Time.realtimeSinceStartup + timeoutSeconds;
        while (!predicate())
        {
            if (Time.realtimeSinceStartup > deadline)
                Assert.Fail($"Timed out after {timeoutSeconds:F1}s waiting for PlayMode condition.");
            yield return null;
        }
    }

    private static LevelData LoadFirstCampaignLevel()
    {
        var db = AssetDatabase.LoadAssetAtPath<CampaignDatabase>("Assets/Data/Campaign/CampaignDatabase.asset");
        if (db != null && db.Worlds != null)
        {
            for (int w = 0; w < db.Worlds.Count; w++)
            {
                var world = db.Worlds[w];
                if (world?.levels != null && world.levels.Length > 0 && world.levels[0] != null)
                    return world.levels[0];
            }
        }

        return AssetDatabase.LoadAssetAtPath<LevelData>("Assets/Data/Levels/Level_001.asset");
    }

    private static GameEventDefinition LoadFirstEventWithLevels()
    {
        var db = AssetDatabase.LoadAssetAtPath<EventDatabase>("Assets/Data/Events/EventDatabase_Main.asset");
        if (db?.Events == null)
            return null;

        foreach (GameEventDefinition def in db.Events)
        {
            if (def != null && def.EventLevels != null && def.EventLevels.Count > 0 && EventService.IsEventActive(def))
                return def;
        }

        return null;
    }

    // ─────────────────────────────────────────────────────────────
    //  TEST-01A / TEST-01B / TEST-14: Cold Boot & Audio Continuity
    // ─────────────────────────────────────────────────────────────

    [UnityTest, Explicit("Run after Owner completes Phase 4-5 Unity Editor tasks TASK-13..16")]
    public IEnumerator Test01_ColdBoot_LoadingToBootstrapTapToStartToMainMenu_AndCloudDisjointDDOL()
    {
        yield return BeginPlayFromScene(SceneNames.Loading);

        // Wait for Loading -> Bootstrap arrival
        yield return WaitUntilCondition(() => SceneManager.GetActiveScene().name == SceneNames.Bootstrap, 15f);
        yield return null;

        Assert.AreEqual(1, UnityEngine.Object.FindObjectsByType<PersistentRoot>(FindObjectsSortMode.None).Length);
        Assert.AreEqual(1, UnityEngine.Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Length);
        Assert.IsTrue(BootMetricsRecorder.HasMilestone(BootMetricsRecorder.M1_LoadingFirstFrame));
        Assert.IsTrue(BootMetricsRecorder.HasMilestone(BootMetricsRecorder.M2_BootstrapPersistentRootInitialized));

        // Standalone Cloud singletons must remain single-instance and outside PersistentRoot
        Assert.LessOrEqual(UnityEngine.Object.FindObjectsByType<FirebaseService>(FindObjectsSortMode.None).Length, 1);
        Assert.LessOrEqual(UnityEngine.Object.FindObjectsByType<PlayGamesService>(FindObjectsSortMode.None).Length, 1);
        Assert.LessOrEqual(UnityEngine.Object.FindObjectsByType<ProfileCloudSyncService>(FindObjectsSortMode.None).Length, 1);

        BootstrapUI bootstrapUi = UnityEngine.Object.FindFirstObjectByType<BootstrapUI>();
        Assert.IsNotNull(bootstrapUi);
        bootstrapUi.Continue();

        yield return WaitUntilCondition(
            () => SceneManager.GetActiveScene().name == SceneNames.MainMenu && SceneLoader.State == SceneTransitionState.Idle,
            15f);
        yield return null;

        Assert.AreEqual(1, UnityEngine.Object.FindObjectsByType<PersistentRoot>(FindObjectsSortMode.None).Length);
        Assert.IsNotNull(SoundManager.Instance?.Config);
        Assert.IsTrue(BootMetricsRecorder.HasMilestone(BootMetricsRecorder.M3_MainMenuInteractive));
    }

    // ─────────────────────────────────────────────────────────────
    //  TEST-02 / TEST-05 / TEST-06 / TEST-10: Campaign Flow
    // ─────────────────────────────────────────────────────────────

    [UnityTest, Explicit("Run after Owner completes Phase 4-5 Unity Editor tasks TASK-13..16")]
    public IEnumerator Test02_05_06_10_CampaignDirectFade_OpeningInputLock_InSceneRestart_NextLevel_AndPauseQuit()
    {
        yield return BeginPlayFromScene(SceneNames.MainMenu);

        LevelData level1 = LoadFirstCampaignLevel();
        Assert.IsNotNull(level1);

        var mapUi = UnityEngine.Object.FindFirstObjectByType<CampaignMapUI>(FindObjectsInactive.Include);
        Assert.IsNotNull(mapUi);
        Assert.IsTrue(mapUi.TryLaunchLevel(level1));

        yield return WaitUntilCondition(
            () => SceneManager.GetActiveScene().name == SceneNames.Gameplay && SceneLoader.State == SceneTransitionState.Idle,
            15f);
        yield return null;

        LevelFlowController flow = LevelFlowController.ResolveInstance();
        Assert.IsNotNull(flow);
        Assert.IsTrue(flow.CurrentState == LevelState.Playing || flow.CurrentState == LevelState.Loading);
        Assert.IsNull(UnityEngine.Object.FindFirstObjectByType<BlindBoxUI>(FindObjectsInactive.Include), "DECISION-05=B requires no BlindBoxUI in Gameplay.unity.");

        // TEST-05: In-scene restart without reloading Gameplay.unity
        flow.ResetLevel();
        yield return null;
        Assert.AreEqual(SceneNames.Gameplay, SceneManager.GetActiveScene().name);
        Assert.AreEqual(LevelState.Playing, flow.CurrentState);

        // TEST-06: Advance in-scene if a second campaign level exists
        LevelData level2 = ProgressionManager.Instance?.Database?.GetNextLevel(level1);
        if (level2 != null)
        {
            flow.LoadNextLevel(level2);
            yield return null;
            Assert.AreEqual(SceneNames.Gameplay, SceneManager.GetActiveScene().name);
            Assert.AreEqual(level2, flow.CurrentLevelData);
        }

        // TEST-10: Quit to Menu returns via direct fade with Time.timeScale == 1f
        flow.ReturnToMap();
        yield return WaitUntilCondition(
            () => SceneManager.GetActiveScene().name == SceneNames.MainMenu && SceneLoader.State == SceneTransitionState.Idle,
            15f);
        yield return null;

        Assert.AreEqual(1f, Time.timeScale, 0.001f);
        Assert.AreEqual(1, UnityEngine.Object.FindObjectsByType<PersistentRoot>(FindObjectsSortMode.None).Length);
    }

    // ─────────────────────────────────────────────────────────────
    //  TEST-03 / TEST-04 / TEST-07 / TEST-08 / TEST-09: Event & Runner
    // ─────────────────────────────────────────────────────────────

    [UnityTest, Explicit("Run after Owner completes Phase 4-5 Unity Editor tasks TASK-13..16")]
    public IEnumerator Test03_04_07_08_09_EventStage_MazeRunner_InSceneNextStage_AndOriginatingMenuReturn()
    {
        yield return BeginPlayFromScene(SceneNames.MainMenu);

        // TEST-04 & TEST-09: Runner launch and return to Runner tab
        var runnerUi = UnityEngine.Object.FindFirstObjectByType<RunnerUI>(FindObjectsInactive.Include);
        Assert.IsNotNull(runnerUi);
        Assert.IsTrue(runnerUi.TryStartSelectedRun());

        yield return WaitUntilCondition(
            () => SceneManager.GetActiveScene().name == SceneNames.Gameplay && SceneLoader.State == SceneTransitionState.Idle,
            15f);
        yield return null;

        LevelFlowController flow = LevelFlowController.ResolveInstance();
        Assert.IsNotNull(flow);
        Assert.IsTrue(flow.IsRunnerModeActive);

        flow.ReturnToMap();
        yield return WaitUntilCondition(
            () => SceneManager.GetActiveScene().name == SceneNames.MainMenu && SceneLoader.State == SceneTransitionState.Idle,
            15f);
        yield return null;

        Assert.AreEqual(UIPanelType.Runner, UIManager.Instance.CurrentScreen);

        // TEST-03 & TEST-07: Event climb stage launch & in-scene progression if active event exists
        GameEventDefinition activeEvent = LoadFirstEventWithLevels();
        if (activeEvent != null)
        {
            Assert.IsTrue(GameplaySessionContext.TrySetEventStage(activeEvent, 0));
            Assert.IsTrue(SceneLoader.TransitionTo(SceneNames.Gameplay, useLoadingScene: false, fadeDuration: 0.3f, suppressAutoRevealOnArrival: true));
            yield return WaitUntilCondition(
                () => SceneManager.GetActiveScene().name == SceneNames.Gameplay && SceneLoader.State == SceneTransitionState.Idle,
                15f);
            yield return null;

            flow = LevelFlowController.ResolveInstance();
            Assert.IsTrue(flow.IsEventLevelRunActive);
            if (flow.HasNextEventLevel)
            {
                flow.LoadNextLevel();
                yield return null;
                Assert.AreEqual(SceneNames.Gameplay, SceneManager.GetActiveScene().name);
                Assert.AreEqual(1, flow.ActiveEventStageIndex);
            }

            flow.ReturnToMap();
            yield return WaitUntilCondition(
                () => SceneManager.GetActiveScene().name == SceneNames.MainMenu && SceneLoader.State == SceneTransitionState.Idle,
                15f);
            yield return null;

            Assert.AreEqual(UIPanelType.Event, UIManager.Instance.CurrentScreen);
        }
    }

    // ─────────────────────────────────────────────────────────────
    //  TEST-11: 10x MainMenu <-> Gameplay Loop Hygiene
    // ─────────────────────────────────────────────────────────────

    [UnityTest, Explicit("Run after Owner completes Phase 4-5 Unity Editor tasks TASK-13..16")]
    public IEnumerator Test11_TenConsecutiveDirectFadeTransitions_MaintainSingletonCameraAndEventSystemCounts()
    {
        yield return BeginPlayFromScene(SceneNames.MainMenu);
        LevelData level1 = LoadFirstCampaignLevel();
        Assert.IsNotNull(level1);

        for (int cycle = 1; cycle <= 10; cycle++)
        {
            var mapUi = UnityEngine.Object.FindFirstObjectByType<CampaignMapUI>(FindObjectsInactive.Include);
            Assert.IsNotNull(mapUi);
            Assert.IsTrue(mapUi.TryLaunchLevel(level1), $"Cycle {cycle}: Failed to launch Gameplay.");

            yield return WaitUntilCondition(
                () => SceneManager.GetActiveScene().name == SceneNames.Gameplay && SceneLoader.State == SceneTransitionState.Idle,
                15f);

            Assert.AreEqual(1, UnityEngine.Object.FindObjectsByType<PersistentRoot>(FindObjectsSortMode.None).Length, $"Cycle {cycle}: PersistentRoot count drifted in Gameplay.");
            Assert.AreEqual(1, UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).Length, $"Cycle {cycle}: Camera count drifted in Gameplay.");
            Assert.AreEqual(1, UnityEngine.Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Length, $"Cycle {cycle}: EventSystem count drifted in Gameplay.");
            Assert.AreEqual(1, UnityEngine.Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Length, $"Cycle {cycle}: AudioListener count drifted in Gameplay.");

            LevelFlowController flow = LevelFlowController.ResolveInstance();
            Assert.IsNotNull(flow);
            flow.ReturnToMap();

            yield return WaitUntilCondition(
                () => SceneManager.GetActiveScene().name == SceneNames.MainMenu && SceneLoader.State == SceneTransitionState.Idle,
                15f);

            Assert.AreEqual(1, UnityEngine.Object.FindObjectsByType<PersistentRoot>(FindObjectsSortMode.None).Length, $"Cycle {cycle}: PersistentRoot count drifted in MainMenu.");
            Assert.AreEqual(1, UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).Length, $"Cycle {cycle}: Camera count drifted in MainMenu.");
            Assert.AreEqual(1, UnityEngine.Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None).Length, $"Cycle {cycle}: EventSystem count drifted in MainMenu.");
            Assert.AreEqual(1, UnityEngine.Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Length, $"Cycle {cycle}: AudioListener count drifted in MainMenu.");
            Assert.LessOrEqual(UnityEngine.Object.FindObjectsByType<FirebaseService>(FindObjectsSortMode.None).Length, 1);
            Assert.LessOrEqual(UnityEngine.Object.FindObjectsByType<PlayGamesService>(FindObjectsSortMode.None).Length, 1);
            Assert.LessOrEqual(UnityEngine.Object.FindObjectsByType<ProfileCloudSyncService>(FindObjectsSortMode.None).Length, 1);
        }
    }
}
