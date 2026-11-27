# Gravita — Scene Split System Audit

**Project**: `Puzzle 2D` (*Gravita*)  
**Unity Version**: `6000.4.0f1 (8cf496087c8f)` (URP 2D `17.4.0`)  
**Git Branch / Commit**: `main` @ `26dc8dfa6ba66fdd4f924a12814cfd1030dbaf3e` (`26dc8df updated UIs and add more levels`)  
**Planning Baseline Document**: `c:\Users\VuQuang\Downloads\GRAVITA_SCENE_ARCHITECTURE_MIGRATION_PLAN.md` *(noted: not yet committed inside `Documentation/Architecture/Plans/SCENE_ARCHITECTURE_MIGRATION_PLAN.md`)*  
**Prior Baseline Audit**: [SCENE_FLOW_AUDIT.md](file:///d:/UnityProject/Puzzle%202D/docs/SCENE_FLOW_AUDIT.md) *(located at `docs/SCENE_FLOW_AUDIT.md`)*  
**Status**: **READ-ONLY SYSTEM AUDIT** — Zero code, scene, prefab, asset, or project-setting modifications were performed.

---

## 1. Executive Summary

### 1.1 Architectural Context & Live-Repo Reassessment

[docs/SCENE_FLOW_AUDIT.md](file:///d:/UnityProject/Puzzle%202D/docs/SCENE_FLOW_AUDIT.md) previously evaluated an earlier snapshot where menu and gameplay lived exclusively in a single unified scene (`Main.unity`, plus an identical `Gameplay.unity` clone) and recommended keeping them unified. Per the project owner's updated architectural direction (`Loading.unity` -> `Bootstrap.unity` -> `MainMenu.unity` <-> `Gameplay.unity`, with an explicit `PersistentRoot`), this audit re-examines every codebase and scene dependency from first principles.

### 1.2 Critical Discovery: Live Partial Scene Split Already Occurred

Direct inspection on `2026-11-26` confirms that the workspace changed significantly *after* `docs/SCENE_FLOW_AUDIT.md` was written (`16:45`):

1. **`Assets/Scenes/OldMain.unity`** (`1,172,111 B`, `guid: f9310bb4acaf27e4e917a7d8ce633c75`) now preserves an exact byte-for-byte backup (`SHA256: 1F95D33B...`) of the original unified `Main.unity`.
2. **`Assets/Scenes/Gameplay.unity`** (`232,422 B`, `guid: 8c9cfa26abfee488c85f1582747f6a02` — inherited from the former `Main.unity`) was manually stripped down in Unity Editor at `17:15`, sits at **Build Index `2`** in `ProjectSettings/EditorBuildSettings.asset`, retains `Player`, `GameSystems`, `PersistentServices`, `Gameplay/LevelLayout`, `Global Grid`, `GameplayScreen` (`InGameHUD`), and `LifeSaverPopup` (`RevivePopupUI`) — **but is missing `PauseOverlay` (`PauseMenuUI`) and `ResultOverlay` (`ResultPanelUI` + `RewardOverlayUI`), and its `UIManager.panelMappings` array was cleared to `[]` with `glitchBackdrop: {fileID: 0}`** (`Confirmed`).
3. **`Assets/Scenes/MainMenu.unity`** (`1,071,832 B`, `guid: 2a4d81b3dddaf6e468d22c6e0fa3b500` — inherited from the former `Gameplay.unity` clone) was manually edited at `17:17` by deleting `Player`, `Gameplay`, `GameplayScreen`, and `LifeSaverPopup` — **but it is NOT in `EditorBuildSettings.asset`, still retains `GameSystems` (`LevelFlowController`, `MazeRunnerService`, `GameInput`, `GameManager`), `PersistentServices` (`18` components), `PauseOverlay`, `ResultOverlay`, `RuntimeTileMerger`, `Global Grid`, `CutsceneManager`, `Timeline`, and `2` broken/null `UIManager.panelMappings` (`panelType=3` `GameplayHUD`, `panelType=14` `Revive`)** (`Confirmed`).
4. **`Assets/Scenes/Loading.unity`** (`23,820 B`, `guid: 664e82cafb70d2c4cb6cd2a0873f4dd0`) was updated at `17:00`: child `Icon` was renamed to `LoadIcon` (`Loading.unity:678`) with an `Animator` component attached (`Loading.unity:741-762`) wired to [Loading.controller](file:///d:/UnityProject/Puzzle%202D/Assets/Animation/UI/Loading.controller) (`guid: 812665580a491694eb9fb17ef6aa4e3f`).

### 1.3 Verdict on Feasibility

Migrating Gravita cleanly to `Loading.unity` -> `Bootstrap.unity` -> `MainMenu.unity` <-> `Gameplay.unity` with a dedicated `PersistentRoot` is **architecturally feasible and maintainable (`Medium` risk, localized to ~`12` C# scripts + scene cleanup/wiring)**, provided:
* All cross-boundary direct calls (`CampaignMapUI`, `RunnerUI`, `EventDetailPopupUI`, `LevelFlowController.ReturnToMap`, `MazeRunnerService.AbandonRunToMenu`) are replaced by a typed `GameplaySessionContext` launch/return handoff and hardened static `SceneLoader`.
* `PersistentRoot` owns application-lifetime singletons once via a single root guard, removing `PersistentServices`, `AudioSystems`, and `GameInput` duplication between `Bootstrap`, `MainMenu`, and `Gameplay`.
* Persistent observers (`AnalyticsEventObserver`, `GoogleMobileAdsInterstitialService`) migrate off `LevelFlowController` instance events onto static `LevelEvents`.
* `PauseOverlay` and `ResultOverlay` (lost during the partial edit of `Gameplay.unity`) are restored into `Gameplay.unity` and wired in `UIManager.panelMappings` following `AGENTS.md §1.1`.

---

## 2. Current Repository Baseline and Unity Version

### 2.1 Version, Git & Document Path Verification

* **Branch**: `main`
* **HEAD Commit**: `26dc8dfa6ba66fdd4f924a12814cfd1030dbaf3e` (`26dc8df updated UIs and add more levels`)
* **Previous Recent Commits**: `8ec5a28 updated event, shop UI`, `0865dfa removed shader error`
* **Actual Unity Version** (`ProjectSettings/ProjectVersion.txt`): `6000.4.0f1` (`m_EditorVersionWithRevision: 6000.4.0f1 (8cf496087c8f)`)
* **Render Pipeline / Android Settings** (`Packages/manifest.json`, `ProjectSettings/ProjectSettings.asset`): URP `17.4.0`, Android bundle `com.game.firebasedb`, `DOTWEEN;GOOGLE_PLAY_GAMES;UNITY_MCP_READY;UNITY_MCP_DEPS_52`
* **Path Conflict Note** (`SCENE_ARCHITECTURE_MIGRATION_PLAN.md §1`):
  * Prompt references `Documentation/Architecture/Plans/SCENE_ARCHITECTURE_MIGRATION_PLAN.md` and `SCENE_FLOW_AUDIT.md` at repo root.
  * On disk at audit time, the migration plan resides at `c:\Users\VuQuang\Downloads\GRAVITA_SCENE_ARCHITECTURE_MIGRATION_PLAN.md`, and the prior audit resides at [docs/SCENE_FLOW_AUDIT.md](file:///d:/UnityProject/Puzzle%202D/docs/SCENE_FLOW_AUDIT.md). Both were read in full.

### 2.2 Uncommitted Working Tree Status (`git status --short`)

The working tree has **`23` modified/deleted tracked paths** and **`24` untracked files/directories** from ongoing pre-audit UI/sprite/animation work plus the `17:00–17:17` manual scene split:

| Git State | Count | Notable Affected Paths |
| :--- | :---: | :--- |
| **Modified (`M`)** | `17` | `.csproj` files (`2`), `NuGet` MCP DLLs (`3`), `LevelNodeWidget.prefab`, `PowerItemCard.prefab`, `LoadingScreen.cs`, `SceneLoader.cs`, `BootstrapUI.cs`, `MainMenuUI.cs`, `RewardUI.cs`, `AllUIPanelsFunctionalTests.cs`, `GravitaNewSystemsVerificationTests.cs`, `Power.aseprite*`, `Loading.aseprite*`, `Packages/manifest.json`, `packages-lock.json`, `EditorBuildSettings.asset`, `ProjectSettings.asset` |
| **Deleted (`D`)** | `6` | `Assets/Scenes/GameScene.unity` (+`.meta`), `Assets/Scenes/LoadingScene.unity` (+`.meta`), `Assets/Sprites/UI/Respond/*` (`3` files) |
| **Untracked (`??`)** | `24` baseline (+`Documentation/` added by this planning task) | `Assets/Scenes/{Gameplay,Loading,MainMenu,OldMain}.unity` (+`.meta`), `Assets/Animation/UI/` (`Loading.anim`, `Loading.controller`), `RewardItemWidget.cs`, new Aseprite/PNG/Logo sprites *(note: `docs/` including `docs/SCENE_FLOW_AUDIT.md` is excluded by `.gitignore:73`)* |

### 2.3 Asset Inventory Summary

* **Project C# Scripts**: `285` total (`242` runtime scripts in `Assets/Scripts/`, `40` in `Assets/Scripts/Editor/` including `33` EditMode test files, `3` in `Assets/Editor/`), plus `0` project `.asmdef` files (`Assembly-CSharp` + `Assembly-CSharp-Editor`).
* **Project Prefabs**: `61` `.prefab` files under `Assets/Prefabs/` (`VFX`, `Gameplay`, `Particles`, `UI`, `Manager/` including [AudioSystems.prefab](file:///d:/UnityProject/Puzzle%202D/Assets/Prefabs/Manager/AudioSystems.prefab)).
* **ScriptableObjects**: `139` `.asset` files under `Assets/Data/` (including `21` `LevelData` assets, `CampaignDatabase.asset`, `EventDatabase_Main.asset`, `MissionDatabase_Main.asset`, `AchievementDatabase_Main.asset`, `ShopDatabase_Main.asset`, `CosmeticDatabase_Main.asset`, `RunnerModeConfig_Main.asset`, `SoundConfig.asset`, `6` `PowerUpData` assets), plus `5` files in `Assets/Resources/` (`EconomyBalanceConfig.asset`, `CosmeticDatabase_Main.asset`, `PlayGamesConfig.asset`, `BillingMode.json`, `UnityPlayerAccountSettings.asset`).

---

## 3. Current Scene Inventory and Build Settings

### 3.1 `ProjectSettings/EditorBuildSettings.asset`

| Build Index | Enabled | Serialized `path:` | `guid:` | Actual Scene on Disk Resolved by GUID | Status |
| :---: | :---: | :--- | :--- | :--- | :--- |
| **`0`** | `1` | `Assets/Scenes/Loading.unity` | `664e82cafb70d2c4cb6cd2a0873f4dd0` | [Loading.unity](file:///d:/UnityProject/Puzzle%202D/Assets/Scenes/Loading.unity) | Valid |
| **`1`** | `1` | `Assets/Scenes/Bootstrap.unity` | `6bed33c814af434478ce41209499a95a` | [Bootstrap.unity](file:///d:/UnityProject/Puzzle%202D/Assets/Scenes/Bootstrap.unity) | Valid |
| **`2`** | `1` | `Assets/Scenes/Gameplay.unity` | `8c9cfa26abfee488c85f1582747f6a02` | [Gameplay.unity](file:///d:/UnityProject/Puzzle%202D/Assets/Scenes/Gameplay.unity) | **Broken Flow** (`MainMenu.unity` omitted!) |

### 3.2 Complete Scene Catalog (`42` Total `.unity` Files in `Assets/`)

| Scene Path | GUID | Size | Last Modified | Build Settings | Verified Contents & Anomalies (`Confirmed`) |
| :--- | :--- | :---: | :---: | :---: | :--- |
| `Assets/Scenes/Loading.unity` | `664e82cafb70d2c4cb6cd2a0873f4dd0` | `23,820 B` | `2026-11-26 17:00` | Index `0` | `Main Camera` (`AudioListener`), `Global Light 2D`, `Global Volume`, `BlurVolume`, `EventSystem` (`InputSystemUIInputModule`), `Canvas/LoadingPanel` (`LoadingScreen` with `loadingAnimator: {fileID: 0}` -> resolves `LoadIcon`'s `Animator` running `Loading.controller`). |
| `Assets/Scenes/Bootstrap.unity` | `6bed33c814af434478ce41209499a95a` | `46,319 B` | `2026-10-28 21:25` | Index `1` | `Main Camera` (`AudioListener`, `CinemachineBrain`), `CinemachineCamera` (`Shake`, `Zoom`), `Environment`, `CutsceneManager`, standalone unconfigured `AudioSystems` (`soundConfig: {fileID: 0}`, `sceneMusicEntries: []`), `GameSystems` (`GameManager`, `GameInput`, `CinemachineImpulseSource`), `UI/Canvas/BootstrapUI` (`nextSceneName: GameScene`). **Has `0` `EventSystem`s** (relies on `BootstrapUI.Update()` Pointer/Keyboard polling). |
| `Assets/Scenes/MainMenu.unity` | `2a4d81b3dddaf6e468d22c6e0fa3b500` | `1,071,832 B` | `2026-11-26 17:17` | **Not Included** | Former `Gameplay.unity` clone. `Player`, `Gameplay`, `GameplayScreen`, `LifeSaverPopup` removed. **Still contains** `PersistentServices` (`18` scripts), `AudioSystems.prefab`, `GameSystems` (`LevelFlowController`, `MazeRunnerService`, `GameInput`, `GameManager`, etc.), `PauseOverlay`, `ResultOverlay`, `RuntimeTileMerger`, `Global Grid`, `CutsceneManager`, `Timeline`, `ObjectPoolManager`, `Main Camera` (`AudioListener`), `CinemachineCamera`, `EventSystem`, `UIManager` (with **2 null mappings**: `panelType=3` `GameplayHUD`, `panelType=14` `Revive`), and `PowerupOverlay` saved `active=1`. |
| `Assets/Scenes/Gameplay.unity` | `8c9cfa26abfee488c85f1582747f6a02` | `232,422 B` | `2026-11-26 17:15` | Index `2` | Pruned from former `Main.unity`. Retains `Player`, `Gameplay/LevelLayout`, `Global Grid`, `RuntimeTileMerger`, `GameSystems`, `PersistentServices` (`18` scripts), `AudioSystems.prefab`, `CutsceneManager`, `Timeline`, `ObjectPoolManager`, `Main Camera` (`AudioListener`), `CinemachineCamera`, `EventSystem`, `UI/Canvas` (`Screens/GameplayScreen` [`InGameHUD`], `Popups/{BlindBoxPopup, LifeSaverPopup, RewardPopup}`). **Missing `PauseOverlay` (`PauseMenuUI`) and `ResultOverlay` (`ResultPanelUI` + `RewardOverlayUI`), `UIManager.panelMappings: []`, `UIManager.glitchBackdrop: {fileID: 0}`**, `LevelLoader.tilemapMerger: {fileID: 0}`, `PlayerSquashStretch.flowController: {fileID: 0}`. |
| `Assets/Scenes/OldMain.unity` | `f9310bb4acaf27e4e917a7d8ce633c75` | `1,172,111 B` | `2026-11-26 10:51` | Excluded | Untouched byte-for-byte backup of original unified `Main.unity` (`SHA256: 1F95D33B...`). Preserves complete `PauseOverlay`, `ResultOverlay`, `RewardOverlayUI`, and `GlitchBackdrop`. |
| Non-production scenes (`37`) | Various | Various | Various | Excluded | `URP2DSceneTemplate.unity` (`1`), `HapticFeedback.unity` (`1`), `Assets/_Recovery/*.unity` (`4`), TMP Examples (`31`). |

* **Missing Scripts Check**: `0` missing scripts (`m_Script == null`) detected in `Loading.unity`, `Bootstrap.unity`, `MainMenu.unity`, or `Gameplay.unity` (`Confirmed`).
* **Engine Infrastructure per Scene**: Each active scene has exactly `1` `Camera` and `1` `AudioListener` on `Main Camera`, and `1` `Global Light 2D` + `Global Volume` + `BlurVolume`.

---

## 4. Current Startup and Transition Flow

Tracing the live codebase and Build Settings reveals **three simultaneous cold-boot blockers** (`Confirmed`):

1. **Cold Launch** opens Build Index `0` (`Loading.unity`). `[BeforeSceneLoad]` runs `FramePacingBootstrap` and spawns `FirebaseService` (`DDOL`); `[AfterSceneLoad]` spawns `PlayGamesService` (`DDOL`), `ProfileCloudSyncService` (`DDOL`), and initializes static `MissionService`, `AchievementService`, and `EventService` (`MissionService.cs:92-97` reads `SaveManager.loadProfile()`).
2. **`LoadingScreen.Start()`** (`LoadingScreen.cs:14-27`) finds `LoadIcon`'s `Animator` (`Loading.controller`), plays `minDisplayTime` (`1.0s`), and loads `SceneLoader.TargetScene` (`"Bootstrap"`, `SceneLoader.cs:21`) via `LoadSceneAsync`.
3. **`Bootstrap.unity`** initializes standalone unconfigured `AudioSystems` (`DDOL`, wiping future `MusicManager` entries) and `GameSystems` (`GameInput` calls `DontDestroyOnLoad`, dragging `GameManager` and `CinemachineImpulseSource` into `DDOL`).
4. **Tap in `BootstrapUI`** calls `ScreenTransition.GetOrCreate().FadeOut(0.35f, () => SceneManager.LoadScene("GameScene"))` (`BootstrapUI.cs:9,76`, `Bootstrap.unity:876`). Because **`"GameScene"` was deleted**, Build Index `2` is `Gameplay.unity`, and **`MainMenu.unity` is not even in `EditorBuildSettings.asset`**, the transition fails immediately and leaves `ScreenTransition` stuck opaque black.
5. **Fallback in `CampaignMapUI.cs:357-358`** still serializes `gameplaySceneName: GameScene` and calls `SceneLoader.Load("GameScene")`, which calls `SceneManager.LoadScene("LoadingScene")` (`SceneLoader.cs:15,39`) — failing on **both** `"LoadingScene"` and `"GameScene"`.

```mermaid
flowchart TD
    Boot0["App Launch (Build Index 0)"] --> Loading["Loading.unity (Play Loading.controller >= 1.0s)"]
    Loading -->|"LoadSceneAsync(Bootstrap)"| Boot1["Bootstrap.unity (Standalone AudioSystems + GameSystems DDOL)"]
    Boot1 -->|"BootstrapUI.Continue -> FadeOut -> LoadScene(GameScene)"| Fail1["BROKEN (ISS-01): GameScene missing; MainMenu.unity not in Build Settings -> Stuck Black"]
    MainMenu["MainMenu.unity (Excluded from Build! Still has GameSystems + PersistentServices + Pause/Result)"] -.->|"Unreachable via Build Settings"| Gameplay["Gameplay.unity (Build Index 2: Missing PauseOverlay, ResultOverlay, UIManager Mappings)"]
    SceneLoader["SceneLoader.Load -> LoadScene(LoadingScene)"] -.->|"BROKEN (ISS-01): LoadingScene renamed to Loading"| Loading
```

---

## 5. Current Scene Responsibility Map

| Scene | What It Currently Owns (Verified) | Ownership Violations & Gaps (`Confirmed`) |
| :--- | :--- | :--- |
| **`Loading.unity`** | Minimal camera/lights/volume, `Canvas/LoadingPanel/LoadIcon`, `LoadingScreen`. | Clean scope. `LoadingScreen.loadingAnimator` Inspector field is `{fileID: 0}` (auto-falls back via `GetComponentInChildren<Animator>`). |
| **`Bootstrap.unity`** | Title UI (`BootstrapUI`), `GameInput`, `GameManager`, unconfigured `AudioSystems`, `CinemachineCamera` (`Shake`, `Zoom`), `CutsceneManager`. | Owns unconfigured non-prefab `AudioSystems` (`ISS-04`); `GameInput` shares `GameSystems` with `GameManager` (`ISS-02`); holds unused `CutsceneManager`/`CinemachineCamera`; lacks `EventSystem`; routes to `"GameScene"` (`ISS-01`). |
| **`MainMenu.unity`** | Main Menu (`MainMenuScreen`), `CampaignMapOverlay`, `ShopOverlay`, `PowerupOverlay`, `MissionOverlay`, `AchievementOverlay`, `EventOverlay`, `EventPopup`, `RunnerOverlay`, `SettingOverlay`, `LoginOverlay`, `BlindBoxPopup`, `RewardPopup`, `ComingSoonPopup`. | Excluded from Build Settings; duplicates `PersistentServices` (`18` components) and `AudioSystems.prefab`; retains Gameplay systems (`LevelFlowController`, `LevelLoader`, `ObjectiveSystem`, `MazeRunnerService`, `RuntimeLevelPopulator`, `RuntimeTileMerger`, `Global Grid`, `PauseOverlay`, `ResultOverlay`, `CutsceneManager`, `Timeline`, `ObjectPoolManager`, `GameInput`, `GameManager`); `UIManager` has `2` null mappings (`GameplayHUD`, `Revive`); `PowerupOverlay` active at load (`active=1`). |
| **`Gameplay.unity`** | `Player` (`16` gameplay/feedback components), `Gameplay/LevelLayout`, `Global Grid`, `RuntimeTileMerger`, `GameSystems` (`LevelFlowController`, `LevelLoader`, `ObjectiveSystem`, `MazeRunnerService`, etc.), `CutsceneManager`, `Timeline`, `ObjectPoolManager`, `GameplayScreen` (`InGameHUD`), `LifeSaverPopup` (`RevivePopupUI`), `RewardPopup`, `BlindBoxPopup`. | Duplicates `PersistentServices` (`18` components), `AudioSystems.prefab`, `GameInput`, `GameManager`; **missing `PauseOverlay` (`PauseMenuUI`) and `ResultOverlay` (`ResultPanelUI`, `RewardOverlayUI`)**; `UIManager.panelMappings: []` & `glitchBackdrop: {fileID: 0}`; `LevelLoader.tilemapMerger: {fileID: 0}`; `PlayerSquashStretch.flowController: {fileID: 0}`; no `GameplaySessionContext` launch handoff yet. |

---

## 6. Component and Service Lifetime Matrix

| Lifetime Bucket | Components / Services | Current Location / Mechanism | Architectural Classification & Notes |
| :--- | :--- | :--- | :--- |
| **Application-Lifetime (`PersistentRoot` + Auto-Spawned `DDOL`)** | `PersistentRoot` *(New Guard)*, `SoundManager`, `MusicManager`, `GameInput`, `EconomyManager`, `ProgressionManager`, `RewardService`, `ShopManager`, `IAPManager`, `CosmeticService`, `BlindBoxService`, `CoinBonusService`, `AdRewardService`, `AnalyticsService`, `AnalyticsEventObserver`, `GoogleMobileAdsController`, `GoogleMobileAdsConsentController`, `GoogleMobileAdsInterstitialService`, `GoogleMobileAdsRewardedService`, plus auto-spawned `FirebaseService`, `PlayGamesService`, `ProfileCloudSyncService`, lazy `ScreenTransition`. | Spread across `[BeforeSceneLoad]`, `[AfterSceneLoad]`, `Bootstrap.unity`, `MainMenu.unity`, and `Gameplay.unity`. | Must have **one** single `PersistentRoot` owner (prefab spawned/present once in `Bootstrap.unity`, plus optional Editor direct-play initializer), removing duplicates from `MainMenu.unity` and `Gameplay.unity`. |
| **MainMenu-Scoped** | `MainMenuUI`, `CampaignMapUI`, `RunnerUI`, `ShopUI`, `PowerupPanelUI`, `MissionPanelUI`, `AchievementPanelUI`, `EventPanelUI`, `EventDetailPopupUI`, `SettingUI`, `LoginUI`, `CurrencyUI`, `SimplePanelUI`, Menu `UIManager`, Menu `BlindBoxUI`, Menu `CoinUI` (`RewardUI`), `UIGlitchSpriteAnimator`. | `MainMenu.unity` (`UI/Canvas`). | Created with `MainMenu.unity`, destroyed on transition to `Gameplay.unity`; never calls `DontDestroyOnLoad`. |
| **Gameplay-Session-Scoped** | `LevelFlowController`, `LevelLoader`, `ObjectiveSystem`, `RuntimeTilemapMerger`, `RuntimeLevelPopulator`, `MazeRunnerService`, `ObjectPoolManager`, `ParticleSpawner`, `PrefabAnimationSpawner`, `CutsceneManager`, `PlayableDirector` (`Timeline`), `PlayerMovement`, `PowerUpController`, `PlayerVisual`, `PlayerCosmeticApplier`, `PlayerLineTrail`, `PlayerImpactFeedback`, `PlayerSquashStretch`, `KineticRunwayFeedback`, `CloseCallDetector`, `StarCollectFeedback`, `EntityAudio`, `GameplayHapticsFeedback`, `OverclockPostFxController`, `CinemachineCameraShake2D`, `CinemachineCameraZoom2D`, `InGameHUD`, `PauseMenuUI`, `ResultPanelUI`, `RewardOverlayUI`, `RevivePopupUI`, Gameplay `UIManager`, Gameplay `CoinUI` *(if reward popups remain in Result)*, `BlindBoxUI` *(only if post-level box enabled)*. | `Gameplay.unity`. | Created fresh per `Gameplay.unity` load; cleanly released & destroyed when returning to `MainMenu.unity`. |
| **Static / Domain Services** | `SceneLoader`, `GameplaySessionContext` *(New)*, `SaveManager`, `SaveIntegrityGuard`, `MissionService`, `AchievementService`, `EventService`, `CampaignEconomyService`, `AdPolicyCoordinator`, `NetworkTimeGuard`, `LevelEvents`, `GameHaptics`, `AudioPitchUtility`, `UIAudio` *(static helper calling `SoundManager.Instance`)*. | Static C# classes (`[SubsystemRegistration]` / `[AfterSceneLoad]`). | Survive all scenes cleanly once `[SubsystemRegistration]` resets cover every static collection/flag. |
| **Obsolete / Duplicate / Unclear (`Owner Decision`)** | **`GameSession`** (`39` LOC: `currentProfile` duplicates `SaveManager.cachedProfile`; `pendingLevel` replaced by `GameplaySessionContext`)<br>**`GameDataManager`** (`73` LOC: thin `ProfileData` persistence-key/attempt wrapper; retained only if compatibility needed)<br>**`GameManager`** (`61` LOC: resets `Time.timeScale = 1f` & `GameInput` on `sceneLoaded`, currently hijacked into `DDOL` by `GameSystems`)<br>**`DailyRewardService`** (gated off by `EconomyBalanceConfig.EnableLegacyExtraRewardSystems`)<br>**`FirebaseSmokeTest`** (dev-only `[AfterSceneLoad]` class with `AutoRun = false`) | `PersistentServices`, `GameSystems`, `Assets/Scripts/Tests/`. | Retire `GameSession.pendingLevel` & `GameManager` (fold post-load `Time.timeScale = 1f` + input reset into `SceneLoader`!); keep/deprecate `GameDataManager` & `DailyRewardService` cleanly without breaking EditMode tests. |

---

## 7. Cross-Scene Dependency Map with File/Line Evidence

Every code-level and serialized dependency crossing the proposed `MainMenu` <-> `Gameplay` <-> `PersistentRoot` boundary (`Confirmed`):

| ID | Source File & Line | Source Object / Component | Target Object / Component | Current Resolution | Survives Scene Split? | Proposed Replacement / Contract & Test |
| :--- | :--- | :--- | :--- | :--- | :---: | :--- |
| **`DEP-01`** | `CampaignMapUI.cs:29,116,352-358`; `MainMenu.unity:263973310` | `CampaignMapOverlay` / `CampaignMapUI` | `LevelFlowController.StartLevel(level)`, `GameSession.pendingLevel`, `SceneLoader.Load("GameScene")` | Inspector ref -> `GameSystems` (`2025158782`), fallback `ResolveInstance()` & broken `SceneLoader` | **NO** | Write `GameplaySessionContext.SetCampaignLevel(level)` + call `SceneLoader.LoadGameplay()`; verify Campaign stage launch PlayMode test. |
| **`DEP-02`** | `RunnerUI.cs:23-24,40-45,202-225`; `MainMenu.unity:708282771` | `RunnerOverlay` / `RunnerUI` | `MazeRunnerService.StartRun(mode)` & `LevelFlowController` | Inspector ref -> `GameSystems` (`2025158782`, `2025158784`), `FindAnyObjectByType` | **NO** (`Debug.LogError` in Menu) | Write `GameplaySessionContext.SetMazeRunner(selectedMode)` + call `SceneLoader.LoadGameplay()`; verify Runner launch PlayMode test. |
| **`DEP-03`** | `EventDetailPopupUI.cs:726-736` | `EventPopup` / `EventDetailPopupUI` (`OnCtaClicked`) | `LevelFlowController.ResolveInstance().StartEventLevel(boundEvent, nextStage)` | `LevelFlowController.ResolveInstance()` | **NO** (silent no-op) | Write `GameplaySessionContext.SetEventStage(boundEvent, nextStage)` + call `SceneLoader.LoadGameplay()`; verify Event Stage launch PlayMode test. |
| **`DEP-04`** | `EventDetailPopupUI.cs:797-813`; `EventPanelUI.cs:164` | `EventDetailPopupUI.ExecuteEventAction` (`StartRunnerMode`) | `MazeRunnerService.Instance` / `FindAnyObjectByType<MazeRunnerService>()` | Static `Instance` + scene scan | **NO** (falls back to Runner tab) | Write `GameplaySessionContext.SetMazeRunner(runnerMode)` + call `SceneLoader.LoadGameplay()`; verify Event CTA Runner launch. |
| **`DEP-05`** | `LevelFlowController.cs:605-674`; `PauseMenuUI.cs:236-245`; `ResultPanelUI.cs:535-568`; `MazeRunnerService.cs:175-193` | `Gameplay.unity` controllers returning to Map/Menu/Event | `UIManager.OpenPanel(MainMenu)`, `ShowScreen(Map / Event)`, `PushPopup(EventDetail)`, `CoinUI.TryShowRewardPopup(CompletionBonus)` | Same-scene `UIManager.Instance` & `LevelFlowController.ReturnToMap()` | **NO** (`Gameplay.unity` has no Menu screens) | Keep `ReturnToMap()` single-scene behavior *only* when Menu panels exist (EditMode tests); in PlayMode split, record `GameplaySessionContext.SetMenuReturn(...)` and call `SceneLoader.LoadMainMenu()`, consumed by `MainMenuUI.Start()`. |
| **`DEP-06`** | `MainMenuUI.cs:14,65,80-81,117-118,178,192,209`; `MainMenu.unity:1926690673` | `MainMenuScreen` / `MainMenuUI` | `LevelFlowController` & `InGameHUD` | Inspector ref -> `GameSystems` (`2025158782`), `UIManager.GetPanel<InGameHUD>` | **Partial** (dead branches if `flowController == null`) | Remove `flowController` dependency & `InGameHUD` checks from `MainMenuUI`; `MainMenuUI.Start()` opens requested tab via `GameplaySessionContext.TryConsumeMenuReturn(...)`. |
| **`DEP-07`** | `BlindBoxUI.cs:14,45,58-72,108-126`; `MainMenu.unity:8100004` | `BlindBoxPopup` / `BlindBoxUI` | `LevelFlowController` (`OnLevelCompleted`, `OnLevelStarted`) | Inspector ref -> `2025158782` + `ResolveInstance()` | **Partial** (null-safe in Menu; `ISS` if Menu UI deleted/re-wired) | Remove `flowController` Inspector ref from `MainMenu.unity`'s `BlindBoxUI` (Menu BlindBox is Daily-only; post-level `BlindBox` is gated off). |
| **`DEP-08`** | `AnalyticsEventObserver.cs:10,22,42-51,91-99` | `PersistentServices` / `AnalyticsEventObserver` | Scene-scoped `LevelFlowController` instance events | Resolved once in `Awake()` via `ResolveInstance()` | **NO (`Confirmed` `ISS-03`)** | Subscribe `AnalyticsEventObserver` to **static `LevelEvents`** (`OnStateChanged`, `OnLevelStarted`, `OnLevelCompleted`, `OnLevelFailed`, `OnLevelRestarted`, `OnReturnToMapRequested`) instead of a scene instance! |
| **`DEP-09`** | `GoogleMobileAdsInterstitialService.cs:49,63-109,142-148`; `MainMenu.unity:1299514901`; `Gameplay.unity:1299514901` | `PersistentServices` / `GoogleMobileAdsInterstitialService` | Scene-scoped `LevelFlowController` instance events | Resolved once in `Start()`/`OnEnable()`; also note `showOnReturnToMap: 1` serialized in scene YAML! | **NO (`Confirmed` `ISS-03`)** | Subscribe to **static `LevelEvents`** (`OnLevelCompleted`, `OnLevelFailed`, `OnReturnToMapRequested`) in `OnEnable()`/`OnDisable()`. |
| **`DEP-10`** | `AdPolicyCoordinator.cs:125,256`; `MissionService.cs:581` | Static services (`CanWatchRewardedAd`, `CanShowInterstitialAtResultExit`, Mission check) | `LevelFlowController.ResolveInstance()` | Dynamic on-demand call; `LevelFlowController.OnDestroy` sets `Instance = null` | **YES** (safe across scene unload) | Retain on-demand check; verify null handling in `MainMenu.unity` where no `LevelFlowController` exists. |
| **`DEP-11`** | `PowerupPanelUI.cs:760-761`; `RewardUI.cs:1289` | `PowerupOverlay` & `RewardPopup` | `PowerUpController.Instance.GetPowerUpData(skillId)` fallback | Fallback when serialized `powerUpAssets` misses a skill ID | **Risky** (returns `null` in `MainMenu.unity` if a `PowerUpData` missing from Inspector array) | Extract shared `PowerUpData` catalog lookup (or ensure `Resources`/SO lookup helper) so `MainMenuUI`/`Shop`/`RewardUI` never rely on `PowerUpController.Instance`. |
| **`DEP-12`** | `SaveManager.cs:25,98,138` | `SaveManager.SaveOrDeferDuringSlide` | `PlayerMovement.Instance` | Checks `PlayerMovement.Instance` on save, subscribes/unsubscribes dynamically | **YES** (if `PlayerMovement.OnDestroy` clears `Instance`) | Verify `PlayerMovement.OnDestroy` clears `Instance` and unbinds cleanly on `Gameplay.unity` unload. |
| **`DEP-13`** | `MissionService.cs:103-112`; `EventService.cs:42-43` | `[AfterSceneLoad]` static services | Static events on `LevelFlowController`, `Collectible`, `CrackedBlock`, `PowerUpController`, `MazeRunnerService` | Pure static C# events (`OnAny*`) | **YES** (add `[SubsystemRegistration]` resets) | Add `[SubsystemRegistration]` resets to `MissionService`, `AchievementService`, `EventService` for Domain-Reload-Disabled safety. |

---

## 8. Serialized Inspector Reference Inventory

### 8.1 References Inside `Assets/Scenes/MainMenu.unity` Requiring Cleanup/Extraction

1. **Menu UI Components Holding Broken Cross-Boundary Inspector Links**:
   * `MainMenuUI` (`id=1926690673`): `.flowController -> GameSystems::LevelFlowController (2025158782)`
   * `CampaignMapUI` (`id=263973310`): `.flowController -> 2025158782`, `.gameplaySceneName: GameScene`
   * `RunnerUI` (`id=708282771`): `.flowController -> 2025158782`, `.runnerService -> GameSystems::MazeRunnerService (2025158784)`
   * `BlindBoxUI` (`id=8100004`): `.flowController -> 2025158782`, `.blindBoxService -> PersistentServices::BlindBoxService (1299514900)` *(plus `.openBoxButton -> MainMenuScreen/BlindBoxBtn`)*
2. **Legacy `UIManager` (`id=1300004623`) Panel Mapping Corruption**:
   * `panelType=3` (`GameplayHUD`) -> `panelObject: {fileID: 0}` *(null because `GameplayScreen` was deleted)*
   * `panelType=14` (`Revive`) -> `panelObject: {fileID: 0}` *(null because `LifeSaverPopup` was deleted)*
   * Still maps Gameplay-only `panelType=4` (`Pause -> PauseOverlay`) and `panelType=5` (`Result -> ResultOverlay`), both of which still reside in `MainMenu.unity`!
3. **Objects That Must Be Removed from `MainMenu.unity` After Extraction**:
   * `GameSystems` (`ObjectiveSystem`, `ParticleSpawner`, `MazeRunnerService`, `LevelFlowController`, `PrefabAnimationSpawner`, `GameInput`, `RuntimeLevelPopulator`, `GameManager`, `LevelLoader`, `CinemachineImpulseSource`)
   * `PersistentServices` (`18` components) and `AudioSystems` (`AudioSystems.prefab`) — once hosted by `PersistentRoot` from `Bootstrap.unity`
   * `PauseOverlay` (`89261038`), `ResultOverlay` (`1753678147`), `RuntimeTileMerger` (`1003114418`), `Global Grid`, `CutsceneManager`, `Timeline`, `ObjectPoolManager`
   * Set `PowerupOverlay` (`1954850501`) initial `m_IsActive` to `0` (`active=1` currently).

### 8.2 Broken / Missing References Inside `Assets/Scenes/Gameplay.unity`

1. **Missing UI Subtrees Lost During `17:15` Manual Edit** (recoverable verbatim from `Assets/Scenes/OldMain.unity`):
   * `UI/Canvas/Overlays/PauseOverlay` (`PauseMenuUI` + `UIPanelAnimator`) — **Missing**
   * `UI/Canvas/Overlays/ResultOverlay` (`ResultPanelUI` + `UIPanelAnimator` + child `LevelCompletedPanel` / `RewardOverlayUI`) — **Missing**
2. **Cleared `UIManager` (`id=1300004623`) Mappings**:
   * `panelMappings: []` (empty — must register `GameplayHUD` -> `GameplayScreen`, `Pause` -> `PauseOverlay`, `Result` -> `ResultOverlay`, `Revive` -> `LifeSaverPopup`, `CoinBonus` -> `RewardPopup`, plus `BlindBox` if kept)
   * `glitchBackdrop: {fileID: 0}` (must wire `UI/Canvas/System/GlitchBackdrop` `compId=745191859`)
3. **Null Gameplay Component Fields**:
   * `LevelLoader` (`2025158781`): `tilemapMerger: {fileID: 0}` (falls back to `RuntimeTilemapMerger.Instance` at runtime, best wired explicitly to `RuntimeTileMerger`)
   * `PlayerSquashStretch` (`1862284274`): `flowController: {fileID: 0}` (falls back to `FindFirstObjectByType`, best wired explicitly)
4. **Duplicate Persistent Containers Still Present in `Gameplay.unity`**:
   * `PersistentServices` (`18` components) and `AudioSystems` (`AudioSystems.prefab`)
   * `GameSystems/GameInput` and `GameSystems/GameManager`

### 8.3 Serialized Assets on `PersistentServices` Preserved for `PersistentRoot.prefab`

All `8` serialized asset/component links on `PersistentServices` (`MainMenu.unity` & `Gameplay.unity`) were inspected and MUST be copied identically into `PersistentRoot.prefab`:

* `ShopManager.database` -> `Assets/Data/Shop/ShopDatabase_Main.asset` (`guid: 9134fef2225bda841bca12a530ab5c67`)
* `EconomyManager.balanceConfig` -> `Assets/Resources/EconomyBalanceConfig.asset` (`guid: e01308de74da89e4c80b6ace3c740b56`)
* `ProgressionManager.campaignDatabase` -> `Assets/Data/Campaign/CampaignDatabase.asset` (`guid: 33b880b4318de214190218d7a2bce041`)
* `BlindBoxService.lootPack` -> `Assets/Data/LootPacks/LootPack_BlindBox.asset` (`guid: 569bf5cdf9341ad4e872166f28df7575`) + `5` inline `rewardTable` entries
* `CosmeticService.database` -> `Assets/Data/Cosmetics/CosmeticDatabase_Main.asset` (`guid: 941e06edbdebd684d80ba66df522271f`)
* `GoogleMobileAdsController._consentController` -> `GoogleMobileAdsConsentController` (`fileID: 1299514904`)
* `GoogleMobileAdsInterstitialService` unit IDs & cadence config (`showOnReturnToMap: 1`, `showAfterRandomLevelCount: 1`, `bypassCooldownForLevelCounter: 1`, `minIntervalSeconds: 120`, `loadRetryDelay: 10`)
* `GoogleMobileAdsRewardedService` unit IDs & `loadRetryDelay: 10`
* `SoundManager` (`SoundConfig.asset` `guid: e9431dfa5a72f884e843fa68b1294b83` + AudioMixer) and `MusicManager` (AudioMixer + `sceneMusicEntries` updated for `"Bootstrap"`, `"MainMenu"`, `"Gameplay"`)
* `GameInput.inputConfig` -> `Assets/Data/Input/Input.asset`

---

## 9. PersistentRoot Candidate Inventory with Justification

| Candidate Component | Decision | Justification |
| :--- | :---: | :--- |
| **`PersistentRoot` (New Script, `[DefaultExecutionOrder(-500)]`)** | **CREATE & INCLUDE** | Single authoritative root executing `DontDestroyOnLoad(gameObject)` once and immediately `SetActive(false)` + `Destroy(gameObject)` on duplicates *before* sibling `Awake`/`OnEnable` run. Eliminates `ISS-02`. |
| **`SoundManager` & `MusicManager` (`AudioSystems`)** | **INCLUDE** | Audio playback, mixer state, SFX pool, and cross-scene BGM continuity (`sceneLoaded`) span `Bootstrap`, `MainMenu`, and `Gameplay`. |
| **`GameInput`** | **INCLUDE (Separate Child GO)** | `[DefaultExecutionOrder(-100)]`, manages `InputActions` & `InputConfig` across Bootstrap, Menu, and Gameplay. Moving it under `PersistentRoot` prevents it from dragging `GameManager` into `DDOL`. |
| **`EconomyManager`, `ProgressionManager`, `RewardService`, `ShopManager`, `IAPManager`, `CosmeticService`, `BlindBoxService`, `CoinBonusService`, `AdRewardService`** | **INCLUDE** | Stateful domain/economy/monetization managers with serialized `ScriptableObject` DBs, in-memory caches, and C# UI events (`OnCoinsChanged`, `OnProgressionChanged`, `OnLoadoutChanged`) consumed in both `MainMenu` and `Gameplay`. |
| **`AnalyticsService`, `AnalyticsEventObserver`** | **INCLUDE (With Observer Fix)** | Session telemetry must persist continuously across Menu, Gameplay, and IAP flows; add duplicate guard + switch `AnalyticsEventObserver` to static `LevelEvents`. |
| **`GoogleMobileAdsController`, `ConsentController`, `InterstitialService`, `RewardedService`** | **INCLUDE (With Observer Fix)** | Mobile Ads SDK initialization, UMP consent, and preloaded ad caches cannot be torn down on scene change; switch `InterstitialService` to static `LevelEvents` + add duplicate guard. |
| **`FirebaseService`, `PlayGamesService`, `ProfileCloudSyncService`** | **KEEP AUTO-SPAWNED `DDOL`** | Already cleanly self-spawned via `[BeforeSceneLoad]` / `[AfterSceneLoad]` with zero scene Inspector dependencies. |
| **`ScreenTransition`** | **KEEP LAZY `DDOL` (Reset on Failure)** | Already creates/persists a single overlay canvas cleanly across scenes. |
| **`GameDataManager`, `DailyRewardService`** | **KEEP IN `PersistentRoot` TEMPORARILY (`Clarify`)** | Keep during split so existing EditMode tests/saves stay green; schedule deprecation review separately. |
| **`GameSession`** | **RETIRE AFTER HANDOFF MIGRATION** | `currentProfile` duplicates `SaveManager.cachedProfile`, and `pendingLevel` is cleanly replaced by `GameplaySessionContext`. |
| **`GameManager`** | **RETIRE INTO `SceneLoader`** | Only runs `Time.timeScale = 1f` and `GameInput.SetInputsEnabled(true)` on `sceneLoaded`. Move those 2 lines into `SceneLoader`'s `sceneLoaded` handler. |
| **`LevelFlowController`, `LevelLoader`, `ObjectiveSystem`, `MazeRunnerService`, `UIManager`, `ObjectPoolManager`, `CutsceneManager`, `PlayerMovement`, `PowerUpController`** | **EXCLUDE (Scene-Scoped in `Gameplay.unity`)** | Strictly bound to active gameplay runs and scene hierarchies (`LevelLayout`, `Global Grid`, `GameplayHUD`, `Timeline`). Destroying them on Gameplay unload guarantees zero leaked run state. |

---

## 10. Observer and Event Lifecycle Analysis

1. **Application-Lifetime Observers of Gameplay (`ISS-03` Root Cause)**:
   * `AnalyticsEventObserver` (`AnalyticsEventObserver.cs:20-51`) currently caches a `LevelFlowController` reference once in `Awake()` and never re-subscribes when a new `Gameplay.unity` loads. **Contract**: Migrate all 6 `flowController.On*` hooks (`LevelStarted`, `LevelCompleted`, `LevelFailed`, `LevelRestarted`, `StateChanged`, `ReturnToMapRequested`) onto `LevelEvents.On*` static events (`Assets/Scripts/Level/LevelEvents.cs` already implements all 6 events!), and bind in `OnEnable`/`OnDisable` with a singleton check.
   * `GoogleMobileAdsInterstitialService` (`GoogleMobileAdsInterstitialService.cs:86-109`) similarly caches `flowController` once. **Contract**: Subscribe to `LevelEvents.OnLevelCompleted`, `LevelEvents.OnLevelFailed`, and `LevelEvents.OnReturnToMapRequested` in `OnEnable()` / `OnDisable()`.
2. **Domain Static Observers (`MissionService`, `AchievementService`, `EventService`)**:
   * Already observe static events (`LevelFlowController.OnAny*`, `Collectible.OnAny*`, `CrackedBlock.OnAnyBroken`, `PowerUpController.OnAnyPowerUpUsed`, `MazeRunnerService.OnAnyRunEnded`).
   * **Confirmed Gap**: None of `MissionService`, `AchievementService`, or `EventService` currently reset `eventsSubscribed` / `eventsForwarded` in `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]`. Add `SubsystemRegistration` resets to all 3 + `ObjectPoolManager` + `GoogleMobileAdsController` + `RewardService` + `MusicManager`.
3. **Scene-Scoped UI Panels Observing `PersistentRoot` Services**:
   * `MainMenuUI`, `PowerupPanelUI`, `ShopUI`, `SettingUI` (in `MainMenu.unity`) and `InGameHUD`, `PauseMenuUI`, `RevivePopupUI`, `RewardOverlayUI` (in `Gameplay.unity`) subscribe to `EconomyManager.Instance`, `ProgressionManager.Instance`, `RewardService.Instance`, `SoundManager.Instance`, `MusicManager.Instance`, and `PlayGamesService.Instance`.
   * Verification confirmed all of these panels have matching `-=` unsubscriptions in `OnDisable()` or `OnDestroy()`, **provided** `Gameplay.unity` and `MainMenu.unity` unsubscribe cleanly on scene unload before `PersistentRoot` emits subsequent events.

---

## 11. Campaign, Event, and Maze Runner Compatibility Analysis

Static inspection of `LevelFlowController.cs`, `LevelLoader.cs`, `MazeRunnerService.cs`, `InGameHUD.cs`, `PauseMenuUI.cs`, `RevivePopupUI.cs`, and `ResultPanelUI.cs` confirms **all three playable modes share 100% of the same `Gameplay.unity` runtime infrastructure**:

| Runtime Component | Campaign Mode | Event `LevelClimb` Mode | Maze Runner Mode | Shared `Gameplay.unity` Verdict |
| :--- | :--- | :--- | :--- | :---: |
| **Controller** | `LevelFlowController.StartLevel(LevelData)` | `LevelFlowController.StartEventLevel(GameEventDefinition, int)` | `MazeRunnerService.StartRun(RunnerModeKind)` -> `LevelFlowController.StartRunnerMode` | **Compatible** (1 scene controller) |
| **World Spawner & Grid** | `LevelLoader` instantiates `LevelData.LayoutPrefab` -> `RuntimeTilemapMerger` (`Global Grid`) | `LevelLoader` instantiates stage `LevelData.LayoutPrefab` -> `RuntimeTilemapMerger` | `MazeRunnerService` instantiates `RunnerRoomController` prefabs -> `RuntimeTilemapMerger` | **Compatible** (same `Global Grid` + `RuntimeTileMerger`) |
| **Player & Camera** | `Player` (`PlayerMovement`, `PowerUpController`), `CinemachineCamera`, `CutsceneManager` | Identical | Identical (calls `UpdateActiveRunnerRoom` per room throat) | **Compatible** |
| **UI (`InGameHUD`, `Pause`, `Revive`, `Result`)** | Displays moves, stars (`SetStars`), stage rewards, `Next`/`Restart`/`Map` | Checks `flowController.IsEventLevelRunActive`; displays `EVENT STAGE x/y`, `Next`/`Restart`/`Map` (`EventDetail` + `CoinUI` bonus popup on Menu return) | `InGameHUD`/`ResultPanelUI` branch cleanly on `MazeRunnerService.IsRunActive` / `TryGetActiveRunnerSummary`: hides stars, shows `ROOM #`, calls `runner.RestartRun()` / `runner.AbandonRunToMenu()` | **Compatible** |
| **Launch & Return Handoff** | `GameplayLaunchRequest` with `LevelData` -> `MenuReturnDestination.Map` | `GameplayLaunchRequest` with `GameEventDefinition` + `stageIndex` -> `MenuReturnDestination.EventDetail` + bonus bundle | `GameplayLaunchRequest` with `RunnerModeKind` -> `MenuReturnDestination.Runner` (or `EventDetail` if launched from Event CTA!) | **Compatible** (1 unified `GameplaySessionContext`) |

**Conclusion**: No mode requires a separate Unity scene. Using one reusable `Gameplay.unity` satisfies all three modes cleanly.

---

## 12. Loading Scene versus Transition Overlay Evaluation

| Criterion | Dedicated `Loading.unity` (`SceneLoader.LoadViaLoading`) | Lightweight `ScreenTransition` + Async Load *(Recommended for Menu <-> Gameplay)* |
| :--- | :--- | :--- |
| **Mechanism** | Sync loads `Loading.unity` (`23.8 KB`), plays `Loading.controller` for `>= 1.0s` (`LoadingScreen.minDisplayTime`), then async loads target scene. | `ScreenTransition.FadeOut(0.3s)` covers screen -> `SceneManager.LoadSceneAsync(target)` -> `autoRevealOnSceneLoad` fades in. |
| **Latency Impact** | Adds a minimum **`1.0s+` hard floor** + extra scene unload/load on every transition. | Matches actual load time (`Gameplay.unity` is only `232 KB`, prefabs load per-level in `<1` frame). |
| **Cold-Start UX** | **Beneficial**: plays branded `Scan Loading` icon immediately after Unity Splash Screen while `Bootstrap` / `PersistentRoot` / `MainMenu` initialize. | Plain black fade only; misses branded scan animation at boot. |
| **Recommendation** | **Keep `Loading.unity` for Cold Start** (`Loading -> Bootstrap`, or `Loading -> MainMenu` if tap-to-start moves/is removed). | **Use `ScreenTransition` + Async Load for `Bootstrap -> MainMenu` and `MainMenu <-> Gameplay`**, while keeping optional `useLoadingScene` flag on `SceneLoader.TransitionTo` if owner prefers scan screen everywhere (`DECISION-02`). |

---

## 13. Previous Audit Issue Status Revalidation (`docs/SCENE_FLOW_AUDIT.md`)

| Audit ID | Prior Status | Revalidated Status (`2026-11-26 17:20`) | Evidence & Split Impact |
| :--- | :--- | :--- | :--- |
| **`ISS-01`** | `CRITICAL` Confirmed | **Confirmed (Worsened by Live Edits)** | `SceneLoader.cs:15` still `"LoadingScene"`; `BootstrapUI.cs:9` & `Bootstrap.unity:876` still `"GameScene"`; `CampaignMapUI` in `MainMenu.unity` still `"GameScene"`. Meanwhile `EditorBuildSettings.asset` updated Index 2 to `Gameplay.unity`, omitting `MainMenu.unity` completely! |
| **`ISS-02`** | `HIGH` Confirmed | **Confirmed (Triggered by Split)** | `PersistentServices` (`18` scripts) and `GameSystems` (`GameInput` + `GameManager`) exist in **both** `MainMenu.unity` and `Gameplay.unity` alongside `AudioSystems.prefab`. |
| **`ISS-03`** | `HIGH` Confirmed | **Confirmed (Guaranteed Runtime Breakage on Split)** | Unloading `Gameplay.unity` when returning to `MainMenu.unity` destroys `LevelFlowController`, permanently breaking `AnalyticsEventObserver` and `GoogleMobileAdsInterstitialService` on the 2nd gameplay entry. |
| **`ISS-04`** | `MEDIUM` Confirmed | **Confirmed (Unchanged)** | `Bootstrap.unity` still owns standalone unconfigured `AudioSystems` (`soundConfig: {fileID: 0}`, `sceneMusicEntries: []`), wiping `AudioSystems.prefab` music entries for the entire session. |
| **`ISS-05a`** (`Loading` Animator) | `MEDIUM` Confirmed | **Historical / Mostly Resolved** | `Loading.unity:678,741-762` now attaches `Animator` (`Loading.controller`) to `LoadIcon`; `LoadingScreen.loadingAnimator` is still `{fileID: 0}` at `L211` (auto-found in `Start()`, still cleaner to wire explicitly). |
| **`ISS-05b`** (Duplicate `Gameplay.unity`) | `MEDIUM` Confirmed | **Transformed -> New Confirmed Split Defects (`ISS-NEW-01/02`)** | Original `Main.unity` is now `OldMain.unity`. `Gameplay.unity` (`232 KB`) lost `PauseOverlay`/`ResultOverlay`/`UIManager.panelMappings`, while `MainMenu.unity` (`1.07 MB`) still keeps gameplay controllers, `PauseOverlay`, `ResultOverlay`, `PersistentServices`, and `2` null `UIManager` mappings. |
| **`ISS-05c`** (`_Recovery` scenes) | `MEDIUM` Confirmed | **Confirmed (Deferred)** | `4` recovery scenes remain in `Assets/_Recovery/` (out of scope until explicitly approved). |
| **`RSK-01`** (`Awake` order) | `MEDIUM` Potential | **Potential** (Reduced if `PersistentRoot` boots in `Bootstrap`) | `[DefaultExecutionOrder(-500..-50)]` + booting `PersistentRoot` in `Bootstrap` solves `MainMenuUI` `Awake` races structurally. |
| **`RSK-02`** (Dual Profile Hosts) | `MEDIUM` Potential | **Confirmed / Potential** | `GameSession.currentProfile` & `pendingLevel` become obsolete once `GameplaySessionContext` & `SaveManager` are authoritative. |
| **`RSK-03`** (`SubsystemRegistration`) | `MEDIUM` Potential | **Confirmed Gap** | `ObjectPoolManager`, `GoogleMobileAdsController`, `RewardService`, `MusicManager`, `MissionService`, `AchievementService`, and `EventService` lack static resets for Domain-Reload-Disabled Play Mode. |
| **`RSK-04`** (`SceneLoader` validation) | `LOW` Potential | **Confirmed Gap** | Zero `CanStreamedLevelBeLoaded`, re-entrancy mutex, or `ScreenTransition` error recovery exists today. |

---

## 14. Proposed Target Architecture (Options & Recommendation)

| Architecture Option | Pros | Cons | Verdict |
| :--- | :--- | :--- | :--- |
| **Option A: Keep Unified `Main.unity`** *(Baseline Historical)* | Zero cross-scene Menu/Gameplay contract work; instant prefab swaps; zero `PauseOverlay`/`ResultOverlay` reconstruction. | Does not match owner's architectural goal; leaves monolithic `1.17 MB` `74`-script scene mixing Menu & Gameplay hierarchies. | Superseded by owner direction (keep `OldMain.unity` intact until split verification passes). |
| **Option B: 4-Scene Split + `PersistentRoot` + Hardened `SceneLoader` *(Recommended)*** | Matches owner direction cleanly: `Loading.unity` -> `Bootstrap.unity` (`PersistentRoot`) -> `MainMenu.unity` <-> `Gameplay.unity`. Separates Menu & Gameplay lifetimes, isolates `PersistentRoot`, fixes `ISS-01`–`ISS-04`, preserves `LevelRoot` prefab loading for Campaign/Event/Runner. | Requires restoring `PauseOverlay`/`ResultOverlay` in `Gameplay.unity`, creating `GameplaySessionContext`, migrating observers to `LevelEvents`, and following `AGENTS.md §1.1` UI rules. | **Recommended** — cleanly fulfills owner's architecture with minimal structural complexity and high testability. |
| **Option C: 3-Scene Minimal Hybrid** *(Merge `Bootstrap` into `Loading`/`MainMenu`)* | Removes one lightweight scene hop (`Bootstrap.unity`). | Removes or alters the user-facing tap-to-start title screen flow unless embedded inside `MainMenu.unity`. | Viable alternative **only if** owner chooses `DECISION-01` option to remove or move the title screen. |

```mermaid
flowchart TD
    Launch["App Launch (Build Index 0)"] --> Loading["Loading.unity (Branded Scan Intro + Async Load)"]
    Loading -->|"SceneLoader -> LoadSceneAsync(Bootstrap)"| Bootstrap["Bootstrap.unity (Spawns/Ensures PersistentRoot Once)"]
    Bootstrap -->|"Title Tap or Auto-Continue -> ScreenTransition + LoadSceneAsync(MainMenu)"| MainMenu["MainMenu.unity (Build Index 2: Menu UI, Campaign/Event/Runner Selection, Persistent-Free!)"]

    MainMenu -->|"Campaign / Event / Runner CTA -> GameplaySessionContext + ScreenTransition Async Load"| Gameplay["Gameplay.unity (Build Index 3: Player, LevelFlowController, MazeRunner, InGameHUD, Pause, Result, Revive)"]
    Gameplay -->|"Next Level / Restart (Same Scene)"| Gameplay
    Gameplay -->|"Quit / Map Button -> MenuReturnRequest + ScreenTransition Async Load"| MainMenu

    subgraph AppLifetime["DontDestroyOnLoad (Created Once in Bootstrap or Editor Direct-Play)"]
        PersistentRoot["PersistentRoot.prefab (Guard [-500], AudioSystems, GameInput, Economy, Progression, Reward, Shop, IAP, Ads, Analytics via LevelEvents)"]
        CloudDDOL["Auto-Spawned DDOL (FirebaseService, PlayGamesService, ProfileCloudSyncService, ScreenTransition)"]
    end
```

---

## 15. Migration Risks and Unresolved Owner Decisions

### Key Migration Risks
1. **Incomplete Manual Scene Split (`Gameplay.unity` Missing Pause/Result UIs)**: `Gameplay.unity` cannot complete or pause a level until `PauseOverlay` and `ResultOverlay` (from `OldMain.unity`) are restored and wired into `UIManager`.
2. **`AGENTS.md §1.1` Constraint on Automated UI Edits**: `AGENTS.md` strictly prohibits automated Unity Editor CLI/script edits to UI objects/Canvas/RectTransforms in scenes. Unless the owner performs UI object moves/wiring in Unity Editor (using our exact checklist) or grants a scoped exception, Phases 4–5 scene UI steps require owner execution in Inspector.
3. **Editor Direct-Play Workflow**: Opening `MainMenu.unity` or `Gameplay.unity` directly and clicking Play in Unity Editor skips `Bootstrap.unity`. Without a `[RuntimeInitializeOnLoadMethod(BeforeSceneLoad)]` fallback loading `Resources/PersistentRoot.prefab`, single-scene Editor Play tests would miss `AudioSystems`, `GameInput`, and `EconomyManager`.
4. **Event Completion Bonus Popup Across Scene Load**: In `LevelFlowController.ReturnToMap()` (`L629,666-667`), completing the final Event stage displays a completion bonus `CoinUI` popup immediately upon returning to `EventDetailPopupUI`. Moving across scenes requires passing `PendingEventCompletionPopup` via `GameplaySessionContext.MenuReturnRequest` so `MainMenuUI.Start()` opens `EventDetailPopupUI` and shows the bonus popup cleanly.

*(See [SCENE_SPLIT_IMPLEMENTATION_PLAN.md](file:///d:/UnityProject/Puzzle%202D/Documentation/Architecture/Plans/SCENE_SPLIT_IMPLEMENTATION_PLAN.md) Section 12 `DECISIONS_REQUIRED` for all `6` open owner decisions.)*

---

## 16. Static versus Runtime Verification Limitations

* **Evidence Basis**: Every finding in this document is **`Confirmed`** from direct reading of C# source code, `.unity` YAML files, `.prefab` YAML files, `.asset` metadata, and `ProjectSettings/*.asset`, or **`Potential`** where failure depends on runtime sequencing.
* **No Runtime Claims**: Unity PlayMode and Android device builds were **NOT executed** during this read-only audit (`Runtime-confirmed` is intentionally unused).
* **Required Gate D Verification**: Transition timings, asynchronous activation feel, `MusicManager` crossfade continuity, zero duplicate singletons across `10x` `MainMenu <-> Gameplay` loops, and zero console errors must be verified via automated EditMode + PlayMode integration tests (`TEST-01`–`TEST-14`) during Phase 6 of implementation.
