# Gravita — Scene Split Migration Implementation Plan (v2.2)

## 1. Version and Status

* **Document Version**: **v2.2 (Owner-Approved Pre-Implementation Baseline — Incorporates Authoritative `DECISION-01`–`DECISION-07`)**
* **Canonical Workspace Path**: [SCENE_SPLIT_IMPLEMENTATION_PLAN.md](file:///d:/UnityProject/Puzzle%202D/Documentation/Architecture/Plans/SCENE_SPLIT_IMPLEMENTATION_PLAN.md) *(corresponds to exported review copy `SCENE_SPLIT_IMPLEMENTATION_PLAN(3).md`)*
* **Project**: `Puzzle 2D` (*Gravita*) — Unity `6000.4.0f1 (8cf496087c8f)` (URP 2D `17.4.0`)
* **Target PersistentRoot Prefab**: [Assets/Prefabs/Manager/PersistentRoot.prefab](file:///d:/UnityProject/Puzzle%202D/Assets/Prefabs/Manager/) *(authored inside `Bootstrap.unity`; never stored inside `Assets/Resources/`)*
* **Document Status**: **DECISIONS `01`–`07` APPROVED — CONDITIONALLY READY PENDING `TASK-00` GIT CHECKPOINT (`NOT STARTED`)**
* **Runtime Verification Status**: **NOT RUN** *(all technical claims are verified from static inspection of C# source code, `.unity` YAML, `.prefab` YAML, and `ProjectSettings/`; zero runtime/EditMode/PlayMode migration tests have been executed)*
* **Authoritative Reference Documents**:
  * [SCENE_SPLIT_SYSTEM_AUDIT.md](file:///d:/UnityProject/Puzzle%202D/Documentation/Architecture/Audit/SCENE_SPLIT_SYSTEM_AUDIT.md) *(preserved baseline system audit)*
  * [SCENE_SPLIT_ARCHITECTURE_REVIEW.md](file:///d:/UnityProject/Puzzle%202D/Documentation/Architecture/Audit/SCENE_SPLIT_ARCHITECTURE_REVIEW.md) *(critical review identifying `CRIT-01`–`CRIT-10`)*
  * [SCENE_FLOW_AUDIT.md](file:///d:/UnityProject/Puzzle%202D/docs/SCENE_FLOW_AUDIT.md) *(historical monolithic baseline)*
* **Policy Constraints**: `AGENTS.md §1.1` & **`DECISION-03 = A`** (Project Owner personally executes all Unity Editor scene/UI modifications in `TASK-13`–`TASK-16`; Agent is strictly forbidden from modifying scene UI, `Canvas`, `RectTransform`, or scene UI Inspector references) & Read-Only Pre-Implementation Lock (do not execute `TASK-00` or `TASK-01` until explicit Owner go-ahead after baseline commit).

---

## 2. Executive Summary

This **v2.2** implementation plan defines the Owner-approved engineering blueprint to migrate **Gravita** into a **4-scene lifecycle** (`Loading.unity` -> `Bootstrap.unity` -> `MainMenu.unity` <-> `Gameplay.unity`), reconciling all adversarial lifecycle hardening with the Project Owner's **seven authoritative pre-implementation decisions (`DECISION-01 = A`, `02 = A`, `03 = A`, `04 = A`, `05 = B`, `06 = B`, `07 = B`)**:

1. **9-State Non-Cancellable `AsyncOperation` FSM & Direct `MainMenu <-> Gameplay` Fades (`DECISION-02 = A`, `V2.2-CRITICAL-01`)**: `MainMenu <-> Gameplay` transitions use direct asynchronous `ScreenTransition` fades (`useLoadingScene: false`, `~0.3s`), while `SceneLoader`'s 9-state FSM (`§8.2`) also supports two-hop `Loading.unity` transitions—separating `TimedOutIntermediatePendingCompletion` (`Loading.unity` late completion -> continues into `LoadingDestination` with independent `15.0s` Watchdog #2) from `TimedOutDestinationPendingCompletion` (`-> Arriving`).
2. **Synchronous Gameplay Startup Suppression on Latched Late Aborts (`V2.2-CRITICAL-02`)**: Latching an abort sets `GameplaySessionContext.IsStartupSuppressedByAbortedTransition = true` *before* same-frame `Gameplay` `Start()` runs, short-circuiting [LevelFlowController.cs:216-219](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Level/LevelFlowController.cs#L216-L219) (`autoStartLevel`), [InGameHUD.cs:59-90](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/UI/Panels/InGameHUD.cs#L59-L90), `CutsceneManager`, and `MazeRunnerService` with **zero** gameplay/HUD/cutscene/settlement/input side effects before deterministically redirecting to `MainMenu.unity` (`TEST-15D`).
3. **Partitioned Persistence: `PersistentRoot` (`18` Core Services) + Standalone Cloud/Identity `DDOL` Auto-Spawners (`3` Services) (`DECISION-06 = B`, `V2.2-HIGH-01`)**:
   * `Assets/Prefabs/Manager/PersistentRoot.prefab` (instantiated in `Bootstrap.unity`, plus `#if UNITY_EDITOR` Direct-Play per **`DECISION-04 = A`**) owns **`18` Application-Lifetime Core Services across `4` inactive child containers (`m_IsActive: 0`)**, governed by the formal 6-callback `IPersistentManagedService` contract (`§7.2.1`) and acyclic `IAPManager(ShopDatabase)` (`Tier 3A`) -> `ShopManager` (`Tier 3B`) initialization.
   * Per **`DECISION-06 = B`**, `FirebaseService`, `PlayGamesService`, and `ProfileCloudSyncService` remain **standalone `[RuntimeInitializeOnLoadMethod]` `DDOL` auto-spawners outside `PersistentRoot`** (`0` overlap with `PersistentRoot.prefab`, `0` double-initialization), hardened in `TASK-07` with `[SubsystemRegistration]` resets, duplicate `GameObject` cleanup, full profile-service reload on late Cloud `SmartMerge`, and a **bidirectional `FirebaseService` <-> `AnalyticsService` readiness handshake** (`§7.4`) so `Firebase` resolving during `Loading.unity` still upgrades `AnalyticsService` when `Bootstrap.unity` loads.
4. **Approved Scene UI & Backup Retention Rules (`DECISION-01 = A`, `DECISION-03 = A`, `DECISION-05 = B`, `DECISION-07 = B`)**:
   * `Bootstrap.unity` retains interactive Tap-to-Start with a mandatory `EventSystem` (**`DECISION-01 = A`**).
   * `BlindBoxPopup` is deleted from `Gameplay.unity` and omitted from Gameplay `UIManager` (**`DECISION-05 = B`**), remaining Menu-only in `MainMenu.unity`.
   * `Assets/Scenes/Old/OldMain.unity` and `Assets/_Recovery/*.unity` are **permanently retained** outside Build Settings (**`DECISION-07 = B`**). Because `OldMain.unity` and `_Recovery` serialize `m_Script` GUIDs for `GameSession`, `GameDataManager`, and `GameManager`, `TASK-18` (gated behind separate **`Gate D`**) **retains** any wrapper script still referenced by `OldMain.unity`/`_Recovery` as an inert `[Obsolete]` stub and deletes **only** scripts proven to have `0` GUID/code references across all of `Assets/`.

The plan preserves **exact counts and IDs**: **`19` tasks (`TASK-00`–`TASK-18`)**, **`16` tests (`TEST-01`–`TEST-16`, all `NOT RUN`)**, **`38` service matrix entries (`#1`–`#38`)**, **`7` approved decisions (`DECISION-01`–`DECISION-07`)**, and **`4` gates (`Gate A`–`Gate D`)**.

---

## 3. Verified Current Architecture

Direct inspection on `2026-11-26` (commit `26dc8dfa6ba66fdd4f924a12814cfd1030dbaf3e`, branch `main`, Unity `6000.4.0f1`) established the live state of `Assets/Scenes/`, `ProjectSettings/EditorBuildSettings.asset`, and the working tree (`71` uncommitted modified/deleted/untracked entries across gameplay prefabs, VFX/tile scripts, and UI/core scripts that **must** be locked in a `pre-scene-split-baseline` commit in `TASK-00` before `TASK-01` begins):

### 3.1 Live `Assets/Scenes/` & `EditorBuildSettings.asset` Inventory (Verified `2026-11-26`)

| Asset / Path | Size | GUID | Build Settings Status | Verified Actual State on Disk |
| :--- | :---: | :--- | :--- | :--- |
| [Assets/Scenes/Loading.unity](file:///d:/UnityProject/Puzzle%202D/Assets/Scenes/Loading.unity) | `23,820` B | `664e82cafb70d2c4cb6cd2a0873f4dd0` | **Index `0` (Enabled)** | Minimal cold-start scene (`LoadIcon` + `Animator` running `Loading.controller`, `minDisplayTime = 1f`). `LoadingScreen.loadingAnimator` is `{fileID: 0}` (`L211`). Standalone `FirebaseBootstrap` (`BeforeSceneLoad`), `PlayGamesService` (`AfterSceneLoad`), and `ProfileCloudSyncService` (`AfterSceneLoad`) spawn here in Play Mode (`DECISION-06 = B`). |
| [Assets/Scenes/Bootstrap.unity](file:///d:/UnityProject/Puzzle%202D/Assets/Scenes/Bootstrap.unity) | `46,319` B | `6bed33c814af434478ce41209499a95a` | **Index `1` (Enabled)** | Interactive Tap-to-Start UI (`BootstrapUI.nextSceneName: "GameScene"` at `L876`), **`0` `EventSystem`s** (must add `1` `EventSystem` per `DECISION-01 = A`), unused `CutsceneManager` & `CinemachineCamera`, standalone unconfigured `AudioSystems`, and `GameSystems` (`GameInput` + `GameManager` + `CinemachineImpulseSource`). |
| [Assets/Scenes/Old/Gameplay.unity](file:///d:/UnityProject/Puzzle%202D/Assets/Scenes/Old/Gameplay.unity) | `232,422` B | `8c9cfa26abfee488c85f1582747f6a02` | **Index `2` (Enabled)** in `EditorBuildSettings.asset:14-16` | Partially stripped Gameplay scene under `Assets/Scenes/Old/`. Contains `BlindBoxPopup` (`GO 8100000` at `L136`, **must be deleted per `DECISION-05 = B`**), duplicate `PersistentServices` & `AudioSystems.prefab`. **Missing**: `PauseOverlay`, `ResultOverlay`, `UIManager.panelMappings` (`[]`), `UIManager.glitchBackdrop: {fileID: 0}`, `LevelLoader.tilemapMerger: {fileID: 0}`, `PlayerSquashStretch.flowController: {fileID: 0}`. |
| [Assets/Scenes/MainMenu.unity](file:///d:/UnityProject/Puzzle%202D/Assets/Scenes/MainMenu.unity) | `1,047,109` B | `2a4d81b3dddaf6e468d22c6e0fa3b500` | **Not in Build Settings** | Edited by owner (`336` GOs). Retains `PersistentServices` (`GO 1299514831`), `GameSystems` (`GO 2025158772`), `AudioSystems`, `ObjectPoolManager` (`GO 1859459916`), `CinemachineCamera`, inactive `PauseOverlay` & `ResultOverlay`, broken cross-refs, and stale `UIManager` gameplay mappings. |
| [Assets/Scenes/GameScene.unity](file:///d:/UnityProject/Puzzle%202D/Assets/Scenes/GameScene.unity) | `1,172,111` B | `f9310bb4acaf27e4e917a7d8ce633c75` | **Excluded** | Untouched intact unified scene (`SHA256: 1F95D33B...`). Renamed to `Assets/Scenes/Old/OldMain.unity` in `TASK-13` and **permanently retained** (`DECISION-07 = B`). Serializes `GameSession` (`91097bb3...`), `GameDataManager` (`ff1ea66c...`), and `GameManager` (`4be207a0...`), as do `Assets/_Recovery/0*.unity`. |

### 3.2 Confirmed Runtime Failure Points in Current Codebase

1. **Broken Scene Names (`ISS-01`)**: [SceneLoader.cs:15](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Services/Core/SceneLoader.cs#L15) hardcodes `"LoadingScene"`, [BootstrapUI.cs:9](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/UI/Panels/BootstrapUI.cs#L9) defaults `"GameScene"`, [CampaignMapUI.cs:358](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/UI/Panels/CampaignMapUI.cs#L358) falls back to `SceneLoader.Load("GameScene")`, and `MainMenu.unity` is absent from Build Settings.
2. **Broken Audio Persistence (`ISS-04`)**: `Bootstrap.unity` initializes an empty standalone `AudioSystems` (`SoundManager` + `MusicManager`) that becomes `DDOL` before `MainMenu`/`Gameplay` loads; `MusicManager.Awake()` (`MusicManager.cs:55-58`) destroys the later configured `AudioSystems.prefab` without adopting `sceneMusicEntries`, silencing scene BGM for the entire session.
3. **Contaminated `DDOL` Containers (`ISS-02`)**: `GameInput.Awake()` (`GameInput.cs:64`) promotes `GameSystems` (carrying `GameManager` + `CinemachineImpulseSource`) into `DDOL`, and `PersistentServices` bundles 18 components with mixed `Destroy(gameObject)` / `Destroy(this)` / no-guard behavior.
4. **Dead Scene Observers & Premature `OnEnable` Ad Loads (`ISS-03`, `V2.2-HIGH-01`)**: [AnalyticsEventObserver.cs:22,42-51](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Services/Analytics/AnalyticsEventObserver.cs#L22) and [GoogleMobileAdsInterstitialService.cs:88-97](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Services/Ads/AdMob/GoogleMobileAdsInterstitialService.cs#L88-L97) bind to one `LevelFlowController` once at startup, while [GoogleMobileAdsRewardedService.cs:44-49](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Services/Ads/AdMob/GoogleMobileAdsRewardedService.cs#L44-L49) and `InterstitialService.OnEnable()` (`L68-75`) invoke `LoadAd()` directly in `OnEnable()`.
5. **Store Initialization Reverse Dependency (`V2.1-CRITICAL-02`)**: [IAPManager.cs:53,213,440](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Services/Economy/IAPManager.cs#L53) attaches `IIAPService` inside `Awake()` and reaches back into `ShopManager.Instance` (`ResolveShopManager()`), while [ShopManager.cs:110,287](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Services/Economy/ShopManager.cs#L110) depends on `IAPManager.Instance`.
6. **Unconditional `autoStartLevel` Fallback in `LevelFlowController.Start()` (`V2.2-CRITICAL-02`)**: [LevelFlowController.cs:216-219](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Level/LevelFlowController.cs#L216-L219) starts serialized `levelData` whenever `autoStartLevel == true`, so clearing `PendingLaunch` alone cannot prevent gameplay startup on an aborted late arrival.
7. **Standalone Cloud `DDOL` Race Conditions Under `DECISION-06 = B` (`REV-CLOUD-01`–`03`)**:
   * **Cold-Boot `FirebaseService` -> `AnalyticsService` Missed Handshake (`REV-CLOUD-01`)**: [FirebaseBootstrap.cs:5](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Firebase/FirebaseBootstrap.cs#L5) spawns [FirebaseService.cs:61-92](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Firebase/FirebaseService.cs#L61-L92) on `Loading.unity` (`minDisplayTime = 1.0s`). When `CheckAndFixDependenciesAsync()` finishes during `Loading.unity` *before* `Bootstrap.unity` instantiates `PersistentRoot` (`AnalyticsService`), [AnalyticsService.cs:78-79](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Services/Analytics/AnalyticsService.cs#L78-L79) (`if (!(Instance is AnalyticsService svc)) return;`) silently drops `ConnectFirebaseAnalytics(UserId)` and never retries—leaving `AnalyticsService` stuck on `MockAnalyticsProvider` for the entire session.
   * **Missing `FirebaseService` `[SubsystemRegistration]` Reset & Duplicate Guards (`REV-CLOUD-02`)**: `FirebaseService.cs` has no `[SubsystemRegistration]` reset, `FirebaseBootstrap.cs:8` lacks `if (!Application.isPlaying) return;`, `FirebaseService.Awake()` (`L45`) lacks `!ReferenceEquals(Instance, this)`, and `PlayGamesService.Awake()` (`L440`) / `ProfileCloudSyncService.Awake()` (`L45`) call `Destroy(this)` instead of destroying a standalone duplicate `GameObject`.
   * **Incomplete Post-Merge Service Reload (`REV-CLOUD-03`)**: [ProfileCloudSyncService.cs:130-135](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Firebase/ProfileCloudSyncService.cs#L130-L135) reloads `EconomyManager`, `ProgressionManager`, and `MissionService` after GPGS `SmartMerge`, but omits `CosmeticService`, `ShopManager`, and `IAPManager` (`NoAdsPurchased` / one-time items).

---

## 4. Target Architecture

The target architecture establishes four strictly bounded runtime scenes, one `Bootstrap`-authored `PersistentRoot.prefab` (`18` core services), three standalone auto-spawned Cloud/Identity `DDOL` singletons (`DECISION-06 = B`), and one permanently retained archive scene (`DECISION-07 = B`):
* **Build Index `0`**: `Assets/Scenes/Loading.unity` (Cold-start scan intro — zero scene-authored persistent containers and zero heavy `ScriptableObject` DBs; standalone code-only `FirebaseService`, `PlayGamesService`, and `ProfileCloudSyncService` auto-spawn once here in Play Mode per `DECISION-06 = B`).
* **Build Index `1`**: `Assets/Scenes/Bootstrap.unity` (Hosts `Assets/Prefabs/Manager/PersistentRoot.prefab` once + mandatory `EventSystem` + interactive Tap-to-Start `BootstrapUI` per `DECISION-01 = A`; transitions to `MainMenu`).
* **Build Index `2`**: `Assets/Scenes/MainMenu.unity` (Hub UI tabs, Campaign Map, Event Browser, Runner Menu, Shop, Powerups, Missions, Achievements, Daily `BlindBoxPopup`, Settings — zero Gameplay controllers or duplicate services).
* **Build Index `3`**: `Assets/Scenes/Gameplay.unity` (Shared Gameplay shell for Campaign, Event Stage, and Maze Runner with `InGameHUD`, restored `PauseOverlay` & `ResultOverlay`, `LifeSaverPopup`, `RewardPopup` — **`BlindBoxPopup` removed per `DECISION-05 = B`**).
* **Permanent Archive (Excluded From Build Settings per `DECISION-07 = B`)**: `Assets/Scenes/Old/OldMain.unity` (renamed from `GameScene.unity` in `TASK-13`) and `Assets/_Recovery/*.unity`.

```mermaid
flowchart TD
    Launch["App Launch (Build Index 0)"] --> Loading["Loading.unity\n(Cold-Start Scan Animator — Zero Scene Managers / Zero Asset DBs)"]
    Loading -->|"SceneLoader.LoadAsync(SceneNames.Bootstrap)"| Bootstrap["Bootstrap.unity (Build Index 1)\nPersistentRoot.prefab (18 Services) + EventSystem + Tap-to-Start (DECISION-01=A)"]
    Bootstrap -->|"SceneLoader.TransitionTo(SceneNames.MainMenu)\nvia ScreenTransition"| MainMenu["MainMenu.unity (Build Index 2)\nMenu Canvas + 14 Menu Panels incl. BlindBox (Zero Gameplay Clutter)"]

    MainMenu -->|"Direct ScreenTransition Fade (DECISION-02=A)\nGameplaySessionContext + TransitionTo(Gameplay, useLoadingScene=false)"| Gameplay["Gameplay.unity (Build Index 3)\nShared Campaign + Event + Runner World\n(BlindBoxPopup Removed per DECISION-05=B)"]
    Gameplay -->|"Restart / Next Level / Next Event Stage\n(In-Scene Prefab Swap — Zero Scene Reload)"| Gameplay
    Gameplay -->|"Direct ScreenTransition Fade (DECISION-02=A)\nMenuReturnRequest + TransitionTo(MainMenu, useLoadingScene=false)"| MainMenu

    subgraph DDOL["DontDestroyOnLoad (Disjoint Single-Owner Roots — Zero Overlap)"]
        PRoot["Assets/Prefabs/Manager/PersistentRoot.prefab (Bootstrap + Editor Direct-Play DECISION-04=A)\n4 Inactive Child Containers -> Pass 1 Register -> Pass 2 InitializeService (18 Services, Tiers 0..5)"]
        Cloud["Standalone Cloud/Identity Auto-Spawners (DECISION-06=B)\nFirebaseService [BeforeSceneLoad] | PlayGamesService [AfterSceneLoad] | ProfileCloudSyncService [AfterSceneLoad]"]
        Curtain["ScreenTransition (Lazy Canvas sortingOrder=30000)"]
    end
```

```mermaid
sequenceDiagram
    participant Cloud as Standalone Cloud DDOL (DECISION-06=B)
    participant Boot as BootstrapUI (Tap-to-Start DECISION-01=A)
    participant PR as PersistentRoot (18 Services)
    participant SL as SceneLoader (9-State FSM)
    participant CTX as GameplaySessionContext
    participant Menu as MainMenuUI / Selectors
    participant GP as LevelFlowController / Runner
    participant CS as CutsceneManager

    Note over Cloud: Spawns once on Play start; async Firebase/GPGS runs non-blocking
    PR->>Cloud: Tier 4A AnalyticsService.InitializeService() <-> Bidirectional Firebase Ready Handshake
    Boot->>SL: Tap-to-Start -> TransitionTo(SceneNames.MainMenu, useLoadingScene=false)
    SL->>Menu: Validating -> FadingOut -> LoadingDestination -> Arriving -> Revealing -> Idle

    Menu->>CTX: TrySetCampaignLevel / TrySetEventStage / TrySetMazeRunner
    Menu->>SL: TransitionTo(SceneNames.Gameplay, useLoadingScene=false, suppressAutoRevealOnArrival=true)
    GP-->>SL: sceneLoaded(Gameplay) -> Arriving (If Normal: Sync TimeScale=1 & Unlock Input) -> Idle
    GP->>CTX: Start(): Check !IsStartupSuppressedByAbortedTransition -> TryConsumeLaunchRequest
    GP->>CS: PlayOpening() [Locks Input -> FadeIn Reveal -> Unlocks Input]

    GP->>CTX: SetMenuReturn(Map / Runner / EventDetail, ReturningEvent, Bonus)
    GP->>SL: TransitionTo(SceneNames.MainMenu, useLoadingScene=false)
    Menu-->>CTX: MainMenuUI.Start(): TryConsumeMenuReturn -> Open Tab/Popup + RewardPopup
```

---

## 5. Architecture Decisions and Rationale

### 5.1 Core Architectural Decisions & Legacy Component Dispositions

1. **Single Authoritative `PersistentRoot.prefab` (`18` Services) Outside `Resources/` + Editor Direct-Play (`DECISION-04 = A`)**:
   * Stored at `Assets/Prefabs/Manager/PersistentRoot.prefab`, instantiated in `Bootstrap.unity`, and auto-spawned in Unity Editor via `#if UNITY_EDITOR` `AssetDatabase.LoadAssetAtPath` **only** when starting Play directly inside `MainMenu.unity` or `Gameplay.unity` (`DECISION-04 = A`). Zero `Assets/Resources/PersistentRoot.prefab` copy exists.
2. **Disjoint Standalone Cloud/Identity `DDOL` Ownership (`DECISION-06 = B`)**:
   * Per Owner `DECISION-06 = B`, `FirebaseService`, `PlayGamesService`, and `ProfileCloudSyncService` remain standalone `[RuntimeInitializeOnLoadMethod]` `DDOL` singletons **strictly outside `PersistentRoot.prefab`**. Neither system ever spawns or initializes the other's services, eliminating double-initialization while bidirectional readiness hooks (`§7.4`) bridge `FirebaseService` <-> `AnalyticsService` and `ProfileCloudSyncService` <-> profile-backed managers cleanly regardless of async completion timing.
3. **One Shared `Gameplay.unity` Without `BlindBoxPopup` (`DECISION-05 = B`) & Direct `ScreenTransition` Fades (`DECISION-02 = A`)**:
   * Campaign, Event Stage, and Maze Runner share `Gameplay.unity` via `GameplaySessionContext` and `0.3s` direct `ScreenTransition` fades (`useLoadingScene: false`). `BlindBoxPopup` is removed from `Gameplay.unity` (`TASK-15`), keeping BlindBox strictly Menu-only.
4. **Permanent `OldMain.unity` Retention & Reference-Safe Wrapper Disposition (`DECISION-07 = B`)**:

| Class & Asset GUID | Verified Scene / Code References on Disk | Approved Disposition (`DECISION-07 = B`) | Phase & Rationale |
| :--- | :--- | :--- | :--- |
| **`GameSession`** ([GameSession.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Core/GameSession.cs), `91097bb3...`) | Referenced in C# (`SaveManager.cs`, `EconomyManager.cs`, `LevelFlowController.cs`) **AND** serialized via `m_Script` in `GameScene.unity` (`OldMain.unity`) + `Assets/_Recovery/0*.unity`. | **Neutralize & Mark `[Obsolete]` (`TASK-05`); Remove From 4 Active Scenes (`TASK-14`/`15`); Retain Inert Stub While `OldMain`/`_Recovery` Reference GUID (`TASK-18`)** | Removing `SaveManager`/`EconomyManager`/`LevelFlowController` callers in `TASK-05`/`12` eliminates split-brain state at runtime. Retaining the inert `[Obsolete]` stub prevents Missing Script corruption on permanently retained `OldMain.unity` (`DECISION-07 = B`). |
| **`GameDataManager`** ([GameDataManager.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Core/GameDataManager.cs), `ff1ea66c...`) | `0` C# callers across `285` scripts, **BUT** serialized via `m_Script` in `GameScene.unity` (`OldMain.unity`) + `Assets/_Recovery/0*.unity`. | **Neutralize & Mark `[Obsolete]` (`TASK-05`); Remove From 4 Active Scenes (`TASK-14`/`15`); Retain Inert Stub While `OldMain`/`_Recovery` Reference GUID (`TASK-18`)** | Deleting `ff1ea66c...` while `OldMain.unity` remains in `Assets/Scenes/Old/` would violate *"Only genuinely unreferenced legacy wrapper scripts may be deleted"* and break `OldMain.unity` with a Missing Script. |
| **`GameManager`** ([GameManager.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Core/GameManager.cs), `4be207a0...`) | `0` C# callers, **BUT** serialized via `m_Script` in `Bootstrap.unity`, `GameScene.unity` (`OldMain.unity`), `MainMenu.unity`, `Old/Gameplay.unity`, + `Assets/_Recovery/0*.unity`. | **Neutralize & Mark `[Obsolete]` (`TASK-05`); Remove From `Bootstrap`/`MainMenu`/`Gameplay` (`TASK-13`–`15`); Retain Inert Stub While `OldMain`/`_Recovery` Reference GUID (`TASK-18`)** | Neutralizing `Awake`/`OnSceneLoaded` in `TASK-05` fixes `CRIT-03` immediately; keeping the inert `[Obsolete]` stub preserves `OldMain.unity` YAML integrity (`TASK-18` deletes **only** if a full `Assets/` GUID scan confirms `0` references and `Gate D` approves). |
| **`DailyRewardService`** ([DailyRewardService.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Services/RewardS/DailyRewardService.cs)) | Optional ref on `UIAudio.cs:29` + `GameScene.unity`. Permanently disabled by `EnableLegacyExtraRewardSystems == false`. | **Exclude From `PersistentRoot.prefab` & Active Scenes (Retain Script Dormant)** | Zero startup allocation in active scenes while keeping `UIAudio.cs` and `OldMain.unity` intact. |

### 5.2 Resolution of All Architecture Review, Adversarial, & Pre-Implementation Findings

*Implementation Status of ALL findings below: **PLANNED ONLY — NOT YET MODIFIED IN SOURCE CODE OR SCENES**.*

| ID & Title | Verified Root Cause | Planned Resolution (Approved v2.2) | Relevant Files | Mapped Task(s) | Validation Test(s) | Remaining Uncertainty |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **`CRIT-01`**: `PersistentRoot` `Resources` placement & duplicate startup | V1 placed `PersistentRoot.prefab` in `Assets/Resources/` and spawned it in `[BeforeSceneLoad]`. | Store at `Assets/Prefabs/Manager/PersistentRoot.prefab`; author in `Bootstrap.unity`; enable `#if UNITY_EDITOR` `AssetDatabase` Direct-Play only on `MainMenu`/`Gameplay` (`DECISION-04 = A`). | `PersistentRoot.cs`, `PersistentRoot.prefab`, `Bootstrap.unity` | `TASK-06`, `TASK-09`, `TASK-13` | `TEST-01`, `TEST-12`, `TEST-16` | Android cold-start timings & PSS memory measured via `TEST-01C`. |
| **`CRIT-02`**: Service ownership & standalone Cloud reconciliation (`DECISION-06 = B`) | Legacy wrappers caused `SaveManager` split-brain; Cloud services needed unambiguous non-overlapping ownership. | Neutralize `GameSession`, `GameDataManager`, `GameManager`; exclude `DailyRewardService`; keep `18` core services in `PersistentRoot` and keep `FirebaseService`, `PlayGamesService`, `ProfileCloudSyncService` exclusively as hardened standalone `DDOL` auto-spawners (`DECISION-06 = B`, `§7.4`). | `SaveManager.cs`, `EconomyManager.cs`, `AnalyticsService.cs`, `GameSession.cs`, `GameDataManager.cs`, `GameManager.cs`, `FirebaseBootstrap.cs`, `FirebaseService.cs`, `PlayGamesService.cs`, `ProfileCloudSyncService.cs` | `TASK-05`, `TASK-06`, `TASK-07`, `TASK-09`, `TASK-18` | `TEST-01`, `TEST-11`, `TEST-12`, `TEST-16` | Real-device Firebase/GPGS cold-boot race verified under `TEST-01B`/`TEST-01C` & `TEST-12C`. |
| **`CRIT-03`**: Scene transition & cutscene race conditions | `GameManager` unlocked `GameInput` 1 frame *after* `CutsceneManager.PlayOpening()`; `ScreenTransition` dropped killed callbacks & unblocked raycasts early. | Synchronous `Time.timeScale`/`GameInput` reset in normal `sceneLoaded` (before `Start()`); `ScreenTransition` monotonic `fadeToken` callbacks (`OnComplete` & `OnKill`); raycast blocking while `alpha > 0.001f`; 9-state FSM; `SuppressNextAutoReveal`. | `SceneLoader.cs`, `ScreenTransition.cs`, `LoadingScreen.cs`, `CutsceneManager.cs`, `GameManager.cs` | `TASK-01`, `TASK-05`, `TASK-10`, `TASK-11`, `TASK-12` | `TEST-02`, `TEST-11`, `TEST-15` | Rapid double-taps overlapping `PlayOpening()` verified in PlayMode. |
| **`CRIT-04`**: Runner/Event return routing & abandon cleanup | `FinalizeLevelFailure` and `AbandonRunToMenu` nulled `activeRunnerService` before `ReturnToMap()`; `Pause -> Quit` left `ActiveSession` open. | Persist `activeSessionMode` + `activeOriginatingEvent` on `LevelFlowController`; add `MazeRunnerService.AbortActiveRunWithoutSettlement()` invoked on Pause Quit. | `LevelFlowController.cs`, `MazeRunnerService.cs`, `PauseMenuUI.cs`, `ResultPanelUI.cs`, `EventDetailPopupUI.cs`, `GameplaySessionContext.cs` | `TASK-02`, `TASK-11`, `TASK-12` | `TEST-04`, `TEST-09`, `TEST-10` | Same-scene EditMode fallback preserved cleanly. |
| **`CRIT-05`**: Execution order, deferred `Destroy`, & Domain Reload | `[DefaultExecutionOrder(-500)]` + `Destroy(gameObject)` alone left child `Awake()` order undefined and missed `[SubsystemRegistration]` resets. | Inactive prefab child containers (`4` containers, `18` services) + two-phase `RegisterSingletonInstance()` / `InitializeService()`, `ReferenceEquals(Instance, this)` guards, and `[SubsystemRegistration]` resets across all statics (incl. `FirebaseService`). | `PersistentRoot.cs`, `FirebaseService.cs`, `ObjectPoolManager.cs`, `RewardService.cs`, `MissionService.cs`, `AchievementService.cs`, `EventService.cs`, `GoogleMobileAdsController.cs`, `MusicManager.cs` | `TASK-04`, `TASK-06`, `TASK-07`, `TASK-08`, `TASK-09` | `TEST-12`, `TEST-13`, `TEST-16` | Verified across 3 consecutive Domain-Reload-Disabled Direct-Play sessions (`TEST-16B`). |
| **`CRIT-06`**: Stale settlement state after `ResetLevel()` | `LevelFlowController.ResetLevel()` did not clear `LastEventStageSettlement`, leaking prior Event completion bonus popup on Restart -> Quit. | Clear `LastEventStageSettlement = default`, `LastEconomySettlement = default`, and `LastClearReward = null` at entry of `ResetLevel()`. | `LevelFlowController.cs` | `TASK-12` | `TEST-05`, `TEST-08` | Confirm `ResultPanelUI` replay never reads cleared settlement fields mid-close. |
| **`CRIT-07`**: `GameplaySessionContext` validation & cross-clearing | Missing `IsValid()` invariants, expired-event checks, null `LayoutPrefab` guards, and cross-mode clearing. | Validate `IsValid()` & `EventService.IsEventActive` on launch & return; cross-clear pending requests; degrade expired Event returns cleanly to `Event` tab. | `GameplaySessionContext.cs`, `CampaignMapUI.cs`, `RunnerUI.cs`, `EventDetailPopupUI.cs`, `MainMenuUI.cs`, `LevelFlowController.cs` | `TASK-02`, `TASK-10`, `TASK-11`, `TASK-12` | `TEST-03`, `TEST-09`, `TEST-15` | Expired-event mid-run rollover verified in `TEST-09`. |
| **`CRIT-08` & `CRIT-09`**: Atomic tasks, scene UI boundary (`DECISION-03 = A`), & file traceability | V1 had mismatched task IDs, mixed C#/Editor work, and omitted files. | Contiguous `TASK-00`–`TASK-18`, complete `§11` traceability matrix, strict Agent C# vs. Project Owner Unity Editor split (`DECISION-03 = A`). | Implementation Plan `§11–§13` | `TASK-00`–`TASK-18` | Documentation Check | Owner executes `TASK-13`–`TASK-16` in Unity Editor (`Gate C`). |
| **`CRIT-10`**: Runner pause title & `GameplayHUD` activation gap | `PauseMenuUI.Show()` skipped Runner title; `StartLevelInternal` omitted `OpenPanel(GameplayHUD)`. | Format `"MAZE RUNNER — ROOM X"` when `IsRunnerModeActive`; call `OpenPanel(GameplayHUD)` across all 3 modes. | `PauseMenuUI.cs`, `LevelFlowController.cs`, `InGameHUD.cs` | `TASK-12` | `TEST-02`, `TEST-04`, `TEST-10` | Confirm restored `PauseOverlay` bindings in `TASK-15`. |
| **`V2.1-CRITICAL-01` & `V2.2-CRITICAL-01`**: Non-cancellable `AsyncOperation` & intermediate timeout reconciliation | Unity `LoadSceneAsync` cannot be cancelled; late `sceneLoaded("Loading")` must not enter `Arriving`. | 9-state `SceneTransitionState` FSM (`§8.2`) separating `TimedOutIntermediatePendingCompletion -> LoadingDestination` (independent Watchdog #2) from `TimedOutDestinationPendingCompletion -> Arriving`, blocking concurrent transitions until `isDone`. | `SceneLoader.cs`, `LoadingScreen.cs` | `TASK-01`, `TASK-17` | `TEST-15` (`15C`, `15E`) | Synthetic two-hop `ISceneLoadBackend` verifies independent watchdogs. |
| **`V2.1-CRITICAL-02`**: `ShopManager`/`IAPManager` init cycle | `IAPManager.Awake` called `ResolveShopManager()` while `ShopManager` depended on `IAPManager`. | Inject `ShopDatabase` directly into `IAPManager` (`Tier 3A`) before `ShopManager` (`Tier 3B`) initializes and subscribes one-way (`§7.2.2`). | `PersistentRoot.cs`, `IAPManager.cs`, `ShopManager.cs` | `TASK-06`, `TASK-09` | `TEST-12` (`12B`) | Pending store order replay tested via `MockIAPService` (`TEST-12B`). |
| **`V2.1-CRITICAL-03` & `V2.2-HIGH-01`**: Duplicate root proof & formal 6-callback contract | Child `Awake`/`OnEnable` side effects & reactivation listener gaps needed formal rules. | Serialize `4` child containers `m_IsActive: 0` in `PersistentRoot.prefab` + enforce 6-callback contract (`§7.2.1` `AttachRuntimeListeners`/`DetachRuntimeListeners` with `bool isSubscribed`). | `PersistentRoot.prefab`, `PersistentRoot.cs`, `18` child services | `TASK-06`, `TASK-08`, `TASK-09` | `TEST-12` (`12A`), `TEST-16` (`16B`, `16C`) | Verify `OnDisable -> OnEnable` cycle produces `1x` listener count. |
| **`V2.2-CRITICAL-02`**: Gameplay startup on same-frame `Start()` after latched abort | Unity runs `sceneLoaded` before destination `Start()`; `LevelFlowController.Start()` (`autoStartLevel` at `L216`) would execute before next-frame redirect. | Set `IsStartupSuppressedByAbortedTransition = true` before `Start()`; short-circuit `LevelFlowController`, `InGameHUD`, `CutsceneManager`, & `MazeRunnerService`; keep `GameInput` disabled under `alpha = 1f` curtain; redirect `Arriving -> LoadingDestination(MainMenu)` and reset guard on `MainMenu` arrival. | `SceneLoader.cs`, `GameplaySessionContext.cs`, `LevelFlowController.cs`, `InGameHUD.cs`, `CutsceneManager.cs`, `MazeRunnerService.cs` | `TASK-01`, `TASK-02`, `TASK-12`, `TASK-17` | `TEST-15` (`15D`) | Tested with `autoStartLevel = true` and `levelData != null` (`TEST-15D`). |
| **`REV-CLOUD-01`–`03`**: `DECISION-06 = B` standalone Cloud race, Domain Reload, & post-merge sync | Standalone `FirebaseService` on `Loading.unity` finishes before `Bootstrap.unity` spawns `AnalyticsService` (`ConnectFirebaseAnalytics` silently no-ops); `FirebaseService` lacked `[SubsystemRegistration]`; `ProfileCloudSyncService` skipped `Cosmetic`/`Shop`/`IAP` reload after `SmartMerge`. | Add bidirectional `FirebaseService` <-> `AnalyticsService` handshake (`§7.4`), add `[SubsystemRegistration]` & duplicate `GameObject` guards to `FirebaseService`/`PlayGamesService`/`ProfileCloudSyncService`, and call `ReloadFromProfile()` on `CosmeticService`, `ShopManager`, and `IAPManager` after `SmartMerge`. | `AnalyticsService.cs`, `CosmeticService.cs`, `ShopManager.cs`, `IAPManager.cs`, `FirebaseBootstrap.cs`, `FirebaseService.cs`, `PlayGamesService.cs`, `ProfileCloudSyncService.cs` | `TASK-06`, `TASK-07`, `TASK-17` | `TEST-01` (`01B`), `TEST-12` (`12C`), `TEST-16` (`16B`) | Verify both `Firebase-before-Bootstrap` and `Firebase-after-Bootstrap` orders in `TEST-12C`. |
| **`REV-CLEANUP-01`**: `DECISION-07 = B` `OldMain.unity` GUID reference preservation | `GameSession`, `GameDataManager`, and `GameManager` GUIDs are serialized in `GameScene.unity` (`OldMain.unity`) and `Assets/_Recovery/0*.unity`; deleting them while retaining `OldMain.unity` would create Missing Scripts. | Retain `OldMain.unity` & `Assets/_Recovery/*.unity` permanently; require a full `Assets/` GUID + code scan in `TASK-18` (`Gate D`) so wrapper scripts referenced by `OldMain.unity`/`_Recovery` stay inert `[Obsolete]` stubs and **only** `0`-reference scripts may ever be deleted. | `GameSession.cs`, `GameDataManager.cs`, `GameManager.cs`, `OldMain.unity` | `TASK-05`, `TASK-13`, `TASK-18` | `TEST-16`, `TASK-18` GUID Audit | None (verified by static GUID scan on `2026-11-26`). |

---

## 6. Service Lifecycle and Ownership Matrix

Every evaluated service, helper, static domain module, scene pool component, and legacy wrapper is accounted for **1 class per numbered row (`#1` through `#38`)** across **five explicit architectural categories**, aligned `100%` with **`DECISION-06 = B`**:
* **Category A (`#1`–`#21` — `21` Application-Lifetime `DDOL` Services, Strictly Partitioned Into Two Non-Overlapping Subgroups)**:
  * **Subgroup A1 (`#1`–`#18`)**: **`18` `PersistentRoot`-Owned Core Services** (`4` inactive child containers inside `Assets/Prefabs/Manager/PersistentRoot.prefab`, initialized via Tiers `1–5`).
  * **Subgroup A2 (`#19`–`#21`)**: **`3` Standalone Auto-Spawned Cloud/Identity `DDOL` Services** (`PlayGamesService`, `ProfileCloudSyncService`, `FirebaseService` — **outside `PersistentRoot.prefab` per `DECISION-06 = B`**; never registered or initialized by `PersistentRoot`).
* **Category B (`#22`–`#24`)**: **`3` Bootstrap Coordinators & Lazy-Loaded Helpers** (`PersistentRoot` `#22`, `FirebaseBootstrap` `#23`, `ScreenTransition` `#24`).
* **Category C (`#25`–`#33`)**: **`9` Static Domain Services**.
* **Category D (`#34`)**: **`1` Scene-Lifetime Infrastructure Service** (`ObjectPoolManager` in `Gameplay.unity` only; see `§10.2` for the `10` scene UI/gameplay controllers).
* **Category E (`#35`–`#38`)**: **`4` Deprecated / Inert / Excluded Legacy Wrappers** (`GameSession`, `GameDataManager`, `GameManager`, `DailyRewardService`).
* **Total Evaluated Entries**: **`(18 + 3) + 3 + 9 + 1 + 4 = 38` entries** (`0` multi-class rows, `0` cyclic dependencies, `0` dual-owned services).

### 6.1 Category A — Application-Lifetime `DDOL` Services (`18` `PersistentRoot` Services `#1`–`#18` + `3` Standalone Cloud Auto-Spawners `#19`–`#21`)

| # | Service Class & Path | Current Owner | Approved Target Owner (`DECISION-06 = B`) | Init Mechanism & Tier | Justification (Beyond Multi-Scene Use) | Acyclic Dependencies / Handshakes | Shutdown & Domain-Reload Cleanup | Scene Refs? |
| :-: | :--- | :--- | :--- | :---: | :--- | :--- | :--- | :---: |
| 1 | **`SoundManager`** ([SoundManager.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Audio/SoundManager.cs)) | Unconfigured in `Bootstrap` + scene clones | **`PersistentRoot.prefab`** (`AudioSystems`, `m_IsActive: 0`) | `PersistentRoot` **Tier 1** | Owns `AudioMixer`, `SoundConfig`, `PlayerPrefs` volume, and pooled SFX `AudioSource`s across transitions. | `SoundConfig.asset`, `GameMixer`, `PlayerPrefs` | Guarded `OnDestroy` (`ReferenceEquals`); `[SubsystemRegistration]` reset (`L16`). | **No** |
| 2 | **`MusicManager`** ([MusicManager.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Audio/MusicManager.cs)) | Unconfigured in `Bootstrap` (`ISS-04`) + clones | **`PersistentRoot.prefab`** (`AudioSystems`, `m_IsActive: 0`) | `PersistentRoot` **Tier 1** | Sustains uninterrupted crossfaded BGM/ambient playback across `SceneManager.sceneLoaded`. | `sceneMusicEntries`, `GameMixer`, `PlayerPrefs` | `DetachRuntimeListeners()` (`sceneLoaded`) in `OnDisable`/`OnDestroy` & guarded `Instance` clear; `[SubsystemRegistration]` (`TASK-04`, `TASK-06`). | **No** |
| 3 | **`GameInput`** ([GameInput.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Input/GameInput.cs)) | `GameSystems` in `Bootstrap`, `MainMenu`, `Gameplay` | **`PersistentRoot.prefab`** (`Input`, `m_IsActive: 0`) | `PersistentRoot` **Tier 1** | Owns live `InputActions` device bindings and `InputConfig` across UI and Gameplay without `GameManager`. | `Assets/Data/Input/Input.asset` | Disables/disposes `InputActions` if `IsInitialized` & guarded `Instance` clear; `[SubsystemRegistration]` reset (`L42`). | **No** |
| 4 | **`RewardService`** ([RewardService.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Services/RewardS/RewardService.cs)) | `PersistentServices` + static `ExecuteTransaction` | **`PersistentRoot.prefab`** (`CoreServices`, `m_IsActive: 0`) | `PersistentRoot` **Tier 2** | Dispatches `RewardService.Instance.OnRewardGranted` for `RewardOverlayUI` alongside atomic `SaveManager` transactions. | `SaveManager` (Tier 0) | Guarded `Instance` clear; `[SubsystemRegistration]` resets `isExecutingTransaction` & `OnTransactionExecuted` (`TASK-04`). | **No** |
| 5 | **`EconomyManager`** ([EconomyManager.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Services/Economy/EconomyManager.cs)) | `PersistentServices` (`MainMenu` & `Gameplay`) | **`PersistentRoot.prefab`** (`CoreServices`, `m_IsActive: 0`) | `PersistentRoot` **Tier 2** | Holds authoritative session coin/gem cache & `OnCoinsChanged`/`OnGemsChanged` across Menu, HUD, and Revive. | `EconomyBalanceConfig.asset`, `SaveManager` (Tier 0) | `DetachRuntimeListeners()` & guarded `Instance` clear; remove `GameSession` fallback (`TASK-05`); `[SubsystemRegistration]` reset. | **No** |
| 6 | **`ProgressionManager`** ([ProgressionManager.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Services/Progression/ProgressionManager.cs)) | `PersistentServices` (`MainMenu` & `Gameplay`) | **`PersistentRoot.prefab`** (`CoreServices`, `m_IsActive: 0`) | `PersistentRoot` **Tier 2** | Holds `CampaignDatabase.asset`, manages unlocks/stars/EXP, and enforces `isLoadoutLockedForRun` (`L53`). | `CampaignDatabase.asset`, `SaveManager` (Tier 0) | Unlocks loadout via `LevelFlowController.OnDestroy`; guarded `Instance` clear; `[SubsystemRegistration]` reset. | **No** |
| 7 | **`CosmeticService`** ([CosmeticService.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Services/Economy/CosmeticService.cs)) | `PersistentServices` (`MainMenu` & `Gameplay`) | **`PersistentRoot.prefab`** (`CoreServices`, `m_IsActive: 0`) | `PersistentRoot` **Tier 2** | Owns serialized `CosmeticDatabase_Main` & `OnCosmeticsChanged` read by `PlayerCosmeticApplier`; exposes `ReloadFromProfile()` for Cloud merge. | `CosmeticDatabase_Main.asset`, `SaveManager` (Tier 0) | Guarded `Instance` clear; `[SubsystemRegistration]` reset. | **No** |
| 8 | **`IAPManager`** ([IAPManager.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Services/Economy/IAPManager.cs)) | `PersistentServices` (`MainMenu` & `Gameplay`) | **`PersistentRoot.prefab`** (`CoreServices`, `m_IsActive: 0`) | `PersistentRoot` **Tier 3A** | Owns store SDK `IIAPService` connection, pending/deferred store callbacks, `NoAdsPurchased`, and `ReloadFromProfile()`. | `ShopDatabase_Main.asset` *(injected directly — zero `ShopManager` dep!)*, `SaveManager` (Tier 0), `RewardService` (Tier 2), `IIAPService` | `DetachRuntimeListeners()` (`IIAPService` callbacks) & guarded `Instance` clear; `[SubsystemRegistration]` reset. | **No** |
| 9 | **`ShopManager`** ([ShopManager.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Services/Economy/ShopManager.cs)) | `PersistentServices` (`MainMenu` & `Gameplay`) | **`PersistentRoot.prefab`** (`CoreServices`, `m_IsActive: 0`) | `PersistentRoot` **Tier 3B** | Holds `ShopDatabase_Main.asset`, evaluates purchases, exposes `ReloadFromProfile()`, and observes `IAPManager.OnPurchaseSucceeded` one-way. | `ShopDatabase_Main.asset`, `SaveManager` (Tier 0), Tier 2 (`RewardService`, `EconomyManager`, `ProgressionManager`, `CosmeticService`), `IAPManager` (Tier 3A) | `DetachRuntimeListeners()` (`IAPManager.OnPurchaseSucceeded`) & guarded `Instance` clear; `[SubsystemRegistration]` reset. | **No** |
| 10 | **`AnalyticsService`** ([AnalyticsService.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Services/Analytics/AnalyticsService.cs)) | `PersistentServices` (`MainMenu` & `Gameplay`) | **`PersistentRoot.prefab`** (`AdsAndAnalytics`, `m_IsActive: 0`) | `PersistentRoot` **Tier 4A** | Buffers session telemetry (`MockAnalyticsProvider`) and performs bidirectional handshake with standalone `FirebaseService` (`§7.4`) to replay queued events once. | Internal queue + optional ready check against standalone `FirebaseService.Instance` (`REV-CLOUD-01`) | Guarded `Instance` clear; `[SubsystemRegistration]` resets `sessionStarted` & `Instance`. | **No** |
| 11 | **`GoogleMobileAdsConsentController`** ([GoogleMobileAdsConsentController.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Services/Ads/AdMob/GoogleMobileAdsConsentController.cs)) | `PersistentServices` (`MainMenu` & `Gameplay`) | **`PersistentRoot.prefab`** (`AdsAndAnalytics`, `m_IsActive: 0`) | `PersistentRoot` **Tier 4B** | Manages session-wide UMP GDPR/privacy consent state required before `MobileAds.Initialize`. | UMP SDK | Guarded `Instance` clear; keep optional UI slots null in prefab. | **No** |
| 12 | **`GoogleMobileAdsController`** ([GoogleMobileAdsController.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Services/Ads/AdMob/GoogleMobileAdsController.cs)) | `PersistentServices` (`MainMenu` & `Gameplay`) | **`PersistentRoot.prefab`** (`AdsAndAnalytics`, `m_IsActive: 0`) | `PersistentRoot` **Tier 4B** | Executes single-time native `MobileAds.Initialize` handshake inside `InitializeService()` after UMP consent check. | `GoogleMobileAdsConsentController` (Tier 4B), `AdPolicyCoordinator` (Tier 0) | Guarded `Instance` clear; `[SubsystemRegistration]` resets `_isInitialized`, `OnInitialized`, `AnyFullScreenAdShowing` (`TASK-04`). | **No** |
| 13 | **`GoogleMobileAdsRewardedService`** ([GoogleMobileAdsRewardedService.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Services/Ads/AdMob/GoogleMobileAdsRewardedService.cs)) | `PersistentServices` (`MainMenu` & `Gameplay`) | **`PersistentRoot.prefab`** (`AdsAndAnalytics`, `m_IsActive: 0`) | `PersistentRoot` **Tier 4C** | Retains preloaded `RewardedAd` across scenes; `EnsureAdPreloadedIfEligible()` deferred strictly until `InitializeService()` (`§7.2.1`). | `GoogleMobileAdsController` (Tier 4B), `AdPolicyCoordinator` (Tier 0) | `OnDisable` detaches `OnInitialized` & resolves pending callback; `OnDestroy` destroys `RewardedAd` if `IsInitialized` & guarded `Instance` clear (`TASK-08`). | **No** |
| 14 | **`GoogleMobileAdsInterstitialService`** ([GoogleMobileAdsInterstitialService.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Services/Ads/AdMob/GoogleMobileAdsInterstitialService.cs)) | `PersistentServices` (`MainMenu` & `Gameplay`) | **`PersistentRoot.prefab`** (`AdsAndAnalytics`, `m_IsActive: 0`) | `PersistentRoot` **Tier 4C** | Retains preloaded `InterstitialAd` & cross-run pacing counters across `Gameplay` reloads via static `LevelEvents` (`ISS-03` fix). | `GoogleMobileAdsController` (Tier 4B), `IAPManager` (Tier 3A), `AdPolicyCoordinator` & `LevelEvents` (Tier 0) | `DetachRuntimeListeners()` (`LevelEvents`, `OnInitialized`), destroys `InterstitialAd` if `IsInitialized`, & guarded `Instance` clear (`TASK-08`). | **Target: No** |
| 15 | **`AdRewardService`** ([AdRewardService.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Services/Ads/AdRewardService.cs)) | `PersistentServices` (`MainMenu` & `Gameplay`) | **`PersistentRoot.prefab`** (`AdsAndAnalytics`, `m_IsActive: 0`) | `PersistentRoot` **Tier 4D** | Enforces cross-scene `lastRewardedClaimRealtime` cooldown (`L26,71`) and `inFlightRequests` across Shop, CoinBonus, Revive, and Result. | `GoogleMobileAdsRewardedService` (Tier 4C), `AdPolicyCoordinator` (Tier 0) | Guarded `Instance` clear; `[SubsystemRegistration]` reset. | **No** |
| 16 | **`CoinBonusService`** ([CoinBonusService.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Services/RewardS/CoinBonusService.cs)) | `PersistentServices` (`MainMenu` & `Gameplay`) | **`PersistentRoot.prefab`** (`CoreServices`, `m_IsActive: 0`) | `PersistentRoot` **Tier 5A** | Tracks 4h periodic bonus cooldown & coordinates async rewarded-ad grants across `CoinUI` popups in Menu and Gameplay. | `SaveManager` (Tier 0), `ProgressionManager` & `RewardService` (Tier 2), `AdRewardService` (Tier 4D) | Guarded `Instance` clear; `[SubsystemRegistration]` reset. | **No** |
| 17 | **`BlindBoxService`** ([BlindBoxService.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Services/RewardS/BlindBoxService.cs)) | `PersistentServices` (`MainMenu` & `Gameplay`) | **`PersistentRoot.prefab`** (`CoreServices`, `m_IsActive: 0`) | `PersistentRoot` **Tier 5A** | Holds serialized `LootPack_BlindBox` + `5` `rewardTable` entries for Menu Daily Blind Box & pity persistence (`BlindBoxPopup` removed from `Gameplay.unity` per `DECISION-05 = B`). | `LootPack_BlindBox.asset`, `SaveManager` & `LocalClock` (Tier 0), `RewardService` (Tier 2) | Destroys `runtimeFallbackPack` if `IsInitialized` & guarded `Instance` clear (`L73-86`). | **No** |
| 18 | **`AnalyticsEventObserver`** ([AnalyticsEventObserver.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Services/Analytics/AnalyticsEventObserver.cs)) | `PersistentServices` (`MainMenu` & `Gameplay`) | **`PersistentRoot.prefab`** (`AdsAndAnalytics`, `m_IsActive: 0`) | `PersistentRoot` **Tier 5B** | Subscribes via `AttachRuntimeListeners()` (`isSubscribed` guard) to upstream Tier 0–5A services + static `LevelEvents` (`ISS-03` fix). | `LevelEvents` (Tier 0), `ProgressionManager` (Tier 2), `ShopManager` (Tier 3B), `AnalyticsService` (Tier 4A), `AdRewardService` (Tier 4D), `CoinBonusService` (Tier 5A) | `DetachRuntimeListeners()` in `OnDisable`/`OnDestroy`; guarded `Instance` clear (`TASK-08`). | **Target: No** |
| 19 | **`PlayGamesService`** ([PlayGamesService.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Services/PlayGames/PlayGamesService.cs)) | Standalone `[AfterSceneLoad]` `DDOL` (`L408`) | **Standalone `DDOL` Auto-Spawner** *(Outside `PersistentRoot` per `DECISION-06 = B`)* | `[AfterSceneLoad]` -> `Start()` async sign-in | Holds GPGS native authentication session & Saved Games cloud provider across the entire app session without coupling to `PersistentRoot`. | `PlayGamesConfig` (`Resources`), `AchievementService` (static), pushes `AnalyticsService.UpdateUserId` when ready | Unsubscribes achievement hooks, destroys duplicate standalone `gameObject` (`TASK-07`), guarded `Instance` clear, `[SubsystemRegistration]` reset (`L402`). | **No** |
| 20 | **`ProfileCloudSyncService`** ([ProfileCloudSyncService.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Firebase/ProfileCloudSyncService.cs)) | Standalone `[AfterSceneLoad]` `DDOL` (`L30`) | **Standalone `DDOL` Auto-Spawner** *(Outside `PersistentRoot` per `DECISION-06 = B`)* | `[AfterSceneLoad]` -> `Start()`/`Update()` listener | Runs 3s debounced GPGS `SmartMerge` sync; refreshes `SaveManager` + live `Economy`/`Progression`/`Cosmetic`/`Shop`/`IAP` if already initialized (`REV-CLOUD-03`). | `SaveManager`, `PlayGamesService.Instance.OnAuthenticationChanged`, optional live `PersistentRoot` services | Unsubscribes `SaveManager`/`Application`/`PlayGames` hooks, destroys duplicate standalone `gameObject` (`TASK-07`), `[SubsystemRegistration]` reset (`L24`). | **No** |
| 21 | **`FirebaseService`** ([FirebaseService.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Firebase/FirebaseService.cs)) | Standalone `[BeforeSceneLoad]` via `FirebaseBootstrap` | **Standalone `DDOL` Auto-Spawner** *(Outside `PersistentRoot` per `DECISION-06 = B`)* | `[BeforeSceneLoad]` -> `Start()` async `CheckAndFixDependenciesAsync` | Resolves native Firebase App dependencies & upgrades `AnalyticsService` via bidirectional readiness handshake (`§7.4`, `REV-CLOUD-01`). | `FirebaseApp`, optional `PlayGamesService.Instance.PlayerId`, bidirectional handshake with `AnalyticsService` | Guarded `OnDestroy` (`L57`) + **add `[SubsystemRegistration]` reset & `!ReferenceEquals` guard in `TASK-07` (`REV-CLOUD-02`)**. | **No** |

### 6.2 Categories B, C, D, & E — Helpers, Static Domain Services, Scene Pool, & Legacy Wrappers (`17` Entries: `#22`–`#38`)

| # | Class & Path | Category & Target Lifecycle | Approved Target Owner | Justification & Disposition | Dependencies | Cleanup / Domain Reload |
| :-: | :--- | :--- | :--- | :--- | :--- | :--- |
| 22 | **`PersistentRoot`** (`Assets/Scripts/Core/PersistentRoot.cs` `[NEW]`) | **B. Bootstrap Coordinator** (`DDOL` Root) | `PersistentRoot.prefab` (`Bootstrap.unity` + `#if UNITY_EDITOR` Direct-Play) | Sole coordinator of the `18` core services (`#1`–`#18`) across `4` inactive child containers; **never touches `#19`–`#21`** (`DECISION-06 = B`). | Tiers 0–5 (`#1`–`#18`) | Guarded `OnDestroy`; `[SubsystemRegistration]` resets `Instance`. |
| 23 | **`FirebaseBootstrap`** ([FirebaseBootstrap.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Firebase/FirebaseBootstrap.cs)) | **B. Standalone Bootstrap Helper** (`[BeforeSceneLoad]`) | Retained Active (`DECISION-06 = B`) | Spawns standalone `FirebaseService` (`#21`) once at Play-Mode startup; hardened in `TASK-07` with `if (!Application.isPlaying \|\| FirebaseService.Instance != null) return;`. | `FirebaseService` (`#21`) | Stateless static spawner. |
| 24 | **`ScreenTransition`** ([ScreenTransition.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/UI/Core/ScreenTransition.cs)) | **B. Lazy-Loaded Helper** (`DDOL` Overlay) | Lazy `GetOrCreate()` (Outside `PersistentRoot`) | Pure-code `ScreenSpaceOverlay` Canvas (`sortingOrder = 30000`) with zero asset dependencies; kept separate from `PersistentRoot` for clean UI Canvas isolation. | `DOTween`, `SceneManager.sceneLoaded` | Kills tween, unsubscribes `sceneLoaded`, resets `Instance` & `[SubsystemRegistration]`. |
| 25 | **`SaveManager`** ([SaveManager.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Save/SaveManager.cs)) | **C. Static Domain Service** (Tier 0) | Static AppDomain | Canonical `profile.json` + `.bak` + `.sig` HMAC store (`cachedProfile`); sole profile authority once `GameSession` sync is removed (`TASK-05`). | `SaveIntegrityGuard`, `PlayerPrefs`/`persistentDataPath` | `[SubsystemRegistration]` resets `cachedProfile` & delegates (`L55`). |
| 26 | **`SceneLoader`** ([SceneLoader.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Services/Core/SceneLoader.cs)) | **C. Static Domain Service** | Static AppDomain (+ transient `[HideAndDontSave]` coroutine runner) | Owns `SceneNames`, **9-state `SceneTransitionState` FSM** (separating intermediate vs destination timeouts), `TrackedAsyncOperation` lifecycle, and synchronous `sceneLoaded` normalization/redirect. | `SceneManager`, `ScreenTransition`, `GameInput`, `GameplaySessionContext` | `[SubsystemRegistration]` resets FSM state, `TrackedAsyncOperation`, & runner. |
| 27 | **`GameplaySessionContext`** (`Assets/Scripts/Services/Core/GameplaySessionContext.cs` `[NEW]`) | **C. Static Domain Service** | Static AppDomain | Validated consume-once `GameplayLaunchRequest` and `MenuReturnRequest` DTO store plus `IsStartupSuppressedByAbortedTransition` latch (`SO` data refs only, zero scene GOs). | `LevelData`, `GameEventDefinition`, `RunnerModeKind`, `RewardBundle` | `[SubsystemRegistration]` calls `ClearAll()`. |
| 28 | **`LevelEvents`** ([LevelEvents.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Level/LevelEvents.cs)) | **C. Static Domain Service** (Tier 0) | Static AppDomain | Static C# event bus decoupling `PersistentRoot` observers (`#14`, `#18`) from scene-scoped `LevelFlowController` (`ISS-03`). | None | `[SubsystemRegistration]` nulls all 8 static event delegates (`L19-30`). |
| 29 | **`MissionService`** ([MissionService.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Services/RewardS/MissionService.cs)) | **C. Static Domain Service** (Tier 0) | Static AppDomain | Tracks run/daily/weekly mission progress via static events without needing a `MonoBehaviour`. | `SaveManager`, `RewardService`, static gameplay events | `[SubsystemRegistration]` resets `eventsSubscribed`, `claimInProgress`, & run buffers (`TASK-04`). |
| 30 | **`AchievementService`** ([AchievementService.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Services/RewardS/AchievementService.cs)) | **C. Static Domain Service** (Tier 0) | Static AppDomain | Forwards mission progress into lifetime achievement state (`RewardService`). | `MissionService`, `RewardService` | `[SubsystemRegistration]` resets `eventsForwarded` & `claimInProgress` (`TASK-04`). |
| 31 | **`EventService`** ([EventService.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Services/RewardS/EventService.cs)) | **C. Static Domain Service** (Tier 0) | Static AppDomain | Evaluates Live-Ops Event schedules, climb stages, tasks, and completion bonuses. | `MissionService`, `MazeRunnerService.OnAnyRunEnded` | `[SubsystemRegistration]` resets `eventsSubscribed` & `claimInProgress` (`TASK-04`). |
| 32 | **`CampaignEconomyService`** ([CampaignEconomyService.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Services/Economy/CampaignEconomyService.cs)) | **C. Static Domain Service** | Static AppDomain | Stateless campaign reward calculator committing atomic `RewardTransaction` on level clear (`L84`). | `SaveManager`, `RewardService`, `ProgressionManager` | `[SubsystemRegistration]` resets static event delegates (`TASK-04`). |
| 33 | **`AdPolicyCoordinator`** ([AdPolicyCoordinator.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Services/Ads/AdPolicyCoordinator.cs)) | **C. Static Domain Service** (Tier 0) | Static AppDomain | Enforces daily ad caps, anti-clock-rollback, `NoAds` checks, and mid-gameplay ad suppression (`L116-140`). | `SaveManager`, `EconomyBalanceConfig`, transient `LevelFlowController.ResolveInstance()` | `[SubsystemRegistration]` calls `ResetRuntimeFlags()` (`TASK-04`). |
| 34 | **`ObjectPoolManager`** ([ObjectPoolManager.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Core/ObjectPoolManager.cs)) | **D. Scene-Lifetime Infrastructure** | `Gameplay.unity` Only | Used exclusively by Gameplay VFX/Particle/Enemy/Loot spawners (`0` Menu callers); excluded from `PersistentRoot` and deleted from `MainMenu.unity` (`TASK-14`). *(See `§10.2` for the other `10` scene controllers.)* | Gameplay spawners & `SceneManager.sceneUnloaded` | Purges pooled scene instances on `sceneUnloaded`; add `[SubsystemRegistration]` reset (`TASK-04`). |
| 35 | **`GameSession`** ([GameSession.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Core/GameSession.cs)) | **E. Deprecated Inert Stub** | Neutralized (`TASK-05`); Removed From Active Scenes (`TASK-14`/`15`); Retained Inert While `OldMain`/`_Recovery` Reference GUID (`DECISION-07 = B`) | Split-brain profile sync & `pendingLevel` removed (`TASK-05`/`12`); kept as inert `[Obsolete]` stub so permanently retained `OldMain.unity` (`91097bb3...`) never suffers Missing Scripts (`TASK-18`). | None after `TASK-05`/`12` | Inert `[Obsolete]` stub (`0` runtime behavior; deleted at `Gate D` **only** if `0` GUID refs remain across `Assets/`). |
| 36 | **`GameDataManager`** ([GameDataManager.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Core/GameDataManager.cs)) | **E. Deprecated Inert Stub** | Neutralized (`TASK-05`); Removed From Active Scenes (`TASK-14`/`15`); Retained Inert While `OldMain`/`_Recovery` Reference GUID (`DECISION-07 = B`) | `0` C# callers, but GUID `ff1ea66c...` is serialized in `OldMain.unity` & `_Recovery`; kept as inert `[Obsolete]` stub unless `0`-ref scan + `Gate D` authorize deletion (`TASK-18`). | None | Inert `[Obsolete]` stub. |
| 37 | **`GameManager`** ([GameManager.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Core/GameManager.cs)) | **E. Deprecated Inert Stub** | Neutralized (`TASK-05`); Removed From `Bootstrap`/`MainMenu`/`Gameplay` (`TASK-13`–`15`); Retained Inert While `OldMain`/`_Recovery` Reference GUID (`DECISION-07 = B`) | `0` C# callers; 1-frame input unlock removed in `TASK-05`; GUID `4be207a0...` serialized in `OldMain.unity` & `_Recovery`, so kept inert unless `0`-ref scan + `Gate D` authorize deletion (`TASK-18`). | None | Inert `[Obsolete]` stub. |
| 38 | **`DailyRewardService`** ([DailyRewardService.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Services/RewardS/DailyRewardService.cs)) | **E. Excluded Legacy Wrapper** | Excluded from `PersistentRoot.prefab` & Active Scenes (Script Dormant) | Permanently disabled by `EnableLegacyExtraRewardSystems == false`; superseded by `MissionService`. | None at runtime | Excluded from prefab (`TASK-09`) & `AnalyticsEventObserver` (`TASK-08`); `.cs` kept dormant for `UIAudio.cs` & `OldMain.unity`. |

### 6.3 Resolution of Persistence Mechanisms Under Approved `DECISION-06 = B`

1. **Standalone Cloud/Identity Auto-Spawners (`#19` `PlayGamesService`, `#20` `ProfileCloudSyncService`, `#21` `FirebaseService` + `#23` `FirebaseBootstrap`)**: Retained as standalone `[RuntimeInitializeOnLoadMethod]` `DDOL` singletons outside `PersistentRoot.prefab` (`DECISION-06 = B`), hardened in `TASK-07` for play-mode gating, `[SubsystemRegistration]` resets, duplicate `GameObject` destruction, bidirectional `AnalyticsService` replay, and full post-merge profile reloads (`§7.4`).
2. **`PersistentRoot.prefab` (`#22` + `#1`–`#18`)**: Owns the `18` core audio, input, economy, progression, shop/IAP, cosmetic, reward, ad, and analytics services in `Bootstrap.unity` (and `#if UNITY_EDITOR` Direct-Play per `DECISION-04 = A`), with **zero** Cloud components attached.
3. **`ScreenTransition` Lazy `DDOL` (`#24`)**: Remains outside `PersistentRoot.prefab` for isolated `ScreenSpaceOverlay` (`sortingOrder = 30000`) management.
4. **Legacy Scene Containers (`PersistentServices`, `GameSystems` persistent scripts, standalone `AudioSystems`)**: Deleted from `Bootstrap.unity`, `MainMenu.unity`, and `Gameplay.unity` in `TASK-13`–`TASK-15`.

---

## 7. `PersistentRoot` (`18` Services) & Standalone Cloud `DDOL` (`3` Services) Design (`DECISION-06 = B`, `V2.2-HIGH-01`)

### 7.1 Prefab Structure & Inactive-Child-Container Guarantee (`Assets/Prefabs/Manager/PersistentRoot.prefab`)

`PersistentRoot.prefab` is authored with the root GameObject **active (`m_IsActive: 1`)** and all **four** child service container GameObjects serialized **inactive (`m_IsActive: 0`)** *(no `CloudServices` container exists in `PersistentRoot.prefab` per `DECISION-06 = B`)*:

* **Root `PersistentRoot`** (`m_IsActive: 1`, `PersistentRoot.cs`, `[DefaultExecutionOrder(-500)]`)
  * **Child `AudioSystems` (`m_IsActive: 0` in prefab — `2` services)**: `SoundManager` (`#1`, `SoundConfig.asset` `guid: e9431dfa5a72f884e843fa68b1294b83`, `GameMixer`, SFX pool) + `MusicManager` (`#2`, `GameMixer`, `sceneMusicEntries`: `Bootstrap`, `MainMenu`, `Gameplay`).
  * **Child `Input` (`m_IsActive: 0` in prefab — `1` service)**: `GameInput` (`#3`, wired to `Assets/Data/Input/Input.asset`).
  * **Child `CoreServices` (`m_IsActive: 0` in prefab — `8` services)**: `RewardService` (`#4`), `EconomyManager` (`#5`, `EconomyBalanceConfig.asset` `guid: e01308de74da89e4c80b6ace3c740b56`), `ProgressionManager` (`#6`, `CampaignDatabase.asset` `guid: 33b880b4318de214190218d7a2bce041`), `CosmeticService` (`#7`, `CosmeticDatabase_Main.asset` `guid: 941e06edbdebd684d80ba66df522271f`), `IAPManager` (`#8`, `catalog` wired directly to `ShopDatabase_Main.asset` `guid: 9134fef2225bda841bca12a530ab5c67`), `ShopManager` (`#9`, `ShopDatabase_Main.asset`), `CoinBonusService` (`#16`), `BlindBoxService` (`#17`, `LootPack_BlindBox.asset` `guid: 569bf5cdf9341ad4e872166f28df7575` + `5` preserved `rewardTable` entries).
  * **Child `AdsAndAnalytics` (`m_IsActive: 0` in prefab — `7` services)**: `AnalyticsService` (`#10`), `GoogleMobileAdsConsentController` (`#11`), `GoogleMobileAdsController` (`#12`, `_consentController` wired), `GoogleMobileAdsRewardedService` (`#13`), `GoogleMobileAdsInterstitialService` (`#14`, *explicitly set `showOnReturnToMap: 0` per `GDD §8.2–§8.3`*), `AdRewardService` (`#15`), `AnalyticsEventObserver` (`#18`).

**Engine-Level Duplicate Proof**: Unity **never** invokes `Awake()`, `OnEnable()`, or `Start()` on components attached to inactive child GameObjects during `Instantiate` or scene load. When a duplicate `PersistentRoot` spawns, `PersistentRoot.Awake()` detects `Instance != null && !ReferenceEquals(Instance, this)`, calls `gameObject.SetActive(false)` + `Destroy(gameObject)`, and returns **without ever calling `SetActive(true)` on any of the 4 child containers**—guaranteeing **zero** child callbacks on duplicates.

### 7.2 Two-Phase Initialization Contract, 6-Callback Specification, & Acyclic `IAPManager` -> `ShopManager` Resolution

Every `PersistentRoot`-managed service (`#1`–`#18`) implements `IPersistentManagedService`, backed by private `AttachRuntimeListeners()` / `DetachRuntimeListeners()` (`bool isSubscribed` guard):

```csharp
public interface IPersistentManagedService
{
    bool IsInitialized { get; }
    void RegisterSingletonInstance(); // Pass 1: assigns static Instance ONLY after PersistentRoot ownership check (or standalone test)
    void InitializeService();         // Pass 2: idempotent; hydrates state, calls AttachRuntimeListeners(), & starts owned SDK/preload work
}
```

#### 7.2.1 Formal 6-Callback Responsibilities & Allowed Side Effects (`V2.2-HIGH-01`)

| Lifecycle Method | Invocation Context | Allowed Responsibilities | Strictly Forbidden Side Effects | Event Subscription, SDK Init, Ad Preload, & Reactivation Rules |
| :--- | :--- | :--- | :--- | :--- |
| **`Awake()`** | Unity object activation (Pass 1 under `PersistentRoot`, or standalone `AddComponent<T>()` in EditMode tests). | Check `HasPersistentRootAncestor` (`GetComponentInParent<PersistentRoot>(true) != null`):<br>* **If `true` (Runtime / `PersistentRoot`)**: Passive construction only (optional local same-GO field cache; zero external side effects).<br>* **If `false` (Unparented Standalone EditMode Test, e.g., `EconomyTestHarnessBase.SpawnSingleton<T>()`)**: Guard duplicate `Instance` (`Destroy(this)` if another live `Instance` exists), call `RegisterSingletonInstance()`, call `DontDestroyOnLoad` only if `Application.isPlaying && transform.parent == null`, and invoke `InitializeService()`. | Under `PersistentRoot`: **Never** assign `Instance`, call `DontDestroyOnLoad`, read `SaveManager`, attach `IIAPService`, initialize SDKs (`MobileAds`), call `LoadAd()`, or subscribe to any event. | Zero runtime subscriptions or SDK/ad work occur in `Awake()` when parented under `PersistentRoot`, preserving strict root-first ownership without breaking unparented EditMode unit tests. |
| **`OnEnable()`** | Unity component enablement: (a) initial Pass 1 container activation (`IsInitialized == false`), or (b) post-init runtime reactivation (`IsInitialized == true` after a prior `OnDisable()`). | * **When `!IsInitialized`**: **Immediate `return;` (strict no-op)**.<br>* **When `IsInitialized == true` (Reactivation)**: Call idempotent `AttachRuntimeListeners()`, and on AdMob placement services (`#13`, `#14`), call `EnsureAdPreloadedIfEligible()`. | **Never** run `InitializeService()`, **never** initialize or re-initialize SDKs (`MobileAds.Initialize`, `IIAPService`), **never** read/mutate `SaveManager`, and **never** call `LoadAd()` while `!IsInitialized`. | Pass 1 `OnEnable()` performs zero premature SDK/ad/subscription work; post-init reactivation (`OnDisable -> OnEnable`) cleanly restores detached listeners (`1x` via `isSubscribed`) and resumes ad preloading only if `currentAd == null && !loading && GoogleMobileAdsController.IsInitialized && !AdPolicyCoordinator.IsRemoveAdsActive()`. |
| **`RegisterSingletonInstance()`** | Pass 1 of authoritative `PersistentRoot.Awake()` (or standalone unparented `Awake()`). | Verify `Instance == null \|\| ReferenceEquals(Instance, this)`, assign `Instance = this`, and mark `isRegisteredOwner = true`. | **Never** query sibling `Instance` state, read `SaveManager`, subscribe to events, initialize SDKs, or call `LoadAd()`. | Guarantees all `18` `PersistentRoot` singleton pointers are non-null *before* Pass 2 runs any `InitializeService()`. |
| **`InitializeService()`** | Pass 2 of `PersistentRoot.Awake()` in strict topological tier order `Tier 0 -> Tier 5` (or standalone unparented `Awake()`). | 1. **Idempotency Guard**: `if (IsInitialized \|\| isInitializing) return; isInitializing = true;`<br>2. Validate/bind injected dependencies & `ScriptableObject` assets.<br>3. Load initial state from `SaveManager`.<br>4. Set `IsInitialized = true; isInitializing = false;`<br>5. **If `isActiveAndEnabled`, immediately call idempotent `AttachRuntimeListeners()`**.<br>6. Trigger single-time owned SDK startup (`IIAPService`, UMP/`MobileAds.Initialize`), bidirectional `FirebaseService` check (`AnalyticsService`), or initial `EnsureAdPreloadedIfEligible()`. | **Never** execute twice; **never** leave an active initialized service with `isSubscribed == false`; **never** reference a higher-numbered tier (`Tier(consumer) > Tier(dependency)`). | Because Pass 1 `OnEnable()` exited when `IsInitialized == false`, `InitializeService()` explicitly calls `AttachRuntimeListeners()` once `IsInitialized = true` (so no service is ever initialized without its listeners), while `bool isSubscribed` prevents double-subscription if `OnEnable()` runs later. |
| **`OnDisable()`** | Component or container disabled at runtime, or immediately prior to `OnDestroy()` on active objects. | 1. Call idempotent **`DetachRuntimeListeners()`** (`if (!isSubscribed) return; isSubscribed = false;` and `-=` every subscribed instance/static delegate).<br>2. Resolve transient in-flight UI/ad callbacks safely (e.g., `GoogleMobileAdsRewardedService` resolves pending callback as `Skipped`). | **Never** null static `Instance`, **never** reset `IsInitialized = false`, and **never** tear down session-wide SDK connections while merely disabled. | Ensures disabled services hold zero active event delegates while remaining ready for clean `OnEnable()` reactivation. |
| **`OnDestroy()`** | End-of-frame destruction (either duplicate root teardown with `IsInitialized == false`, or application/test teardown with `IsInitialized == true`). | 1. Call idempotent **`DetachRuntimeListeners()`** (safe no-op if `OnDisable()` already ran).<br>2. **Only if `IsInitialized == true`**, dispose owned native/runtime resources (`InputActions`, `RewardedAd`, `InterstitialAd`, `runtimeFallbackPack`, `IIAPService` hooks).<br>3. Clear static singleton **strictly via `if (ReferenceEquals(Instance, this)) Instance = null;`**. | **Never** clear `Instance` unconditionally, and **never** touch shared/live static state from an uninitialized duplicate (`IsInitialized == false`). | Destroying a suppressed duplicate (`IsInitialized == false`, `Instance != this`) performs zero resource disposal and cannot clear any of the `18` live `Instance` references. |

#### 7.2.2 Acyclic `IAPManager` -> `ShopManager` Resolution & Two-Pass Topological DAG (`Tiers 0 -> 5`)

1. **Breaking the `ShopManager` <-> `IAPManager` Cycle (`V2.1-CRITICAL-02`)**:
   * Inject `ShopDatabase_Main.asset` directly into `IAPManager` (`[SerializeField] private ShopDatabase catalog` + `IAPManager.BindCatalog(ShopDatabase)`) and read `SaveManager.loadProfile().purchasedShopItemIDs` directly inside `IAPManager`. Initialize **`IAPManager` (`Tier 3A`) BEFORE `ShopManager` (`Tier 3B`)**: pending Google Play Billing orders replay atomically via `catalog` + `RewardService` with **zero** `ShopManager` reference, and `ShopManager.InitializeService()` then binds `IAPManager` and subscribes one-way to `IAPManager.OnPurchaseSucceeded` via `AttachRuntimeListeners()`.
2. **Authoritative Two-Pass `PersistentRoot.Awake()` Execution (`18` Child Services Across `4` Containers)**:
   * **Duplicate Check**: `if (Instance != null && !ReferenceEquals(Instance, this)) { gameObject.SetActive(false); Destroy(gameObject); return; }` *(all `4` child containers remain `m_IsActive: 0` -> zero child `Awake`/`OnEnable`)*.
   * **Pass 1 (`Activate & Register`)**: Claim `Instance = this; DontDestroyOnLoad(gameObject);` -> activate the `4` child containers (`Awake`/`OnEnable` exit immediately as passive no-ops per `§7.2.1`) -> call `RegisterSingletonInstance()` across all `18` services.
   * **Pass 2 (`Topological InitializeService() — Tiers 0 -> 5`)**:
     * **Tier 0 (Static Domain)**: `SaveManager.loadProfile()`, `AdPolicyCoordinator.ResetRuntimeFlags()`, `MissionService.EnsureSessionInitialized()`, `AchievementService.EnsureInitialized()`, `EventService.EnsureInitialized()`.
     * **Tier 1 (Audio & Input)**: `SoundManager`, `MusicManager`, `GameInput`.
     * **Tier 2 (Core Profile & Ledger)**: `RewardService`, `EconomyManager`, `ProgressionManager`, `CosmeticService`.
     * **Tier 3 (Store & Monetization — Acyclic)**: **3A**: `IAPManager` (`BindCatalog` + `InitializeService`) -> **3B**: `ShopManager` (`BindIAPManager` + `InitializeService`).
     * **Tier 4 (Analytics Queue, Consent, Ad SDK, & Placement Router)**: **4A**: `AnalyticsService` *(records `session_start` on `MockAnalyticsProvider`, then checks standalone `FirebaseService.Instance.IsReady` per `§7.4`!)* -> **4B**: `GoogleMobileAdsConsentController`, `GoogleMobileAdsController` -> **4C**: `GoogleMobileAdsRewardedService`, `GoogleMobileAdsInterstitialService` -> **4D**: `AdRewardService`.
     * **Tier 5 (Meta Rewards & Telemetry Observer)**: **5A**: `CoinBonusService`, `BlindBoxService` -> **5B**: `AnalyticsEventObserver` (`AttachRuntimeListeners` binds all upstream Tier 0–5A events).

### 7.3 `#if UNITY_EDITOR` Direct-Play Policy (`DECISION-04 = A` — Approved)

```csharp
#if UNITY_EDITOR
[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
private static void EditorEnsurePersistentRootForDirectPlay()
{
    if (Instance != null) return;
    string activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
    if (activeScene == SceneNames.Loading || activeScene == SceneNames.Bootstrap)
        return; // Normal cold boot: Bootstrap.unity owns the sole PersistentRoot instance.

    GameObject prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
        "Assets/Prefabs/Manager/PersistentRoot.prefab");
    if (prefab != null)
        Instantiate(prefab);
}
#endif
```

### 7.4 Standalone Cloud/Identity `DDOL` Lifecycle & Cross-Root Coordination Contract (`DECISION-06 = B` — Approved)

Because Owner `DECISION-06 = B` keeps `FirebaseService`, `PlayGamesService`, and `ProfileCloudSyncService` as standalone `DDOL` auto-spawners outside `PersistentRoot`, the following five rules prevent double-initialization, missed analytics handshakes, stale cloud merges, and Domain-Reload-Disabled leaks:

1. **Strict Ownership Partition (Zero Double-Init)**:
   * `FirebaseBootstrap.SpawnService()` (`[BeforeSceneLoad]`), `PlayGamesService.SpawnServiceInPlayMode()` (`[AfterSceneLoad]`), and `ProfileCloudSyncService.SpawnServiceInPlayMode()` (`[AfterSceneLoad]`) are the **sole runtime creators** of those 3 services.
   * Neither `PersistentRoot.prefab` nor any `.unity` scene (`Loading`, `Bootstrap`, `MainMenu`, `Gameplay`) may contain a `FirebaseService`, `PlayGamesService`, or `ProfileCloudSyncService` component.
   * Every `[RuntimeInitializeOnLoadMethod]` spawner checks `if (!Application.isPlaying || Instance != null) return;` (fixing missing `!Application.isPlaying` in `FirebaseBootstrap.cs:8`).
2. **Deterministic Singleton Guards & Domain-Reload-Disabled Reset (`REV-CLOUD-02`)**:
   * Add `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] private static void ResetStaticState() { Instance = null; }` to `FirebaseService.cs` (matching `PlayGamesService.cs:402` and `ProfileCloudSyncService.cs:24`).
   * Standardize `Awake()` across all 3 scripts: `if (Instance != null && !ReferenceEquals(Instance, this)) { if (transform.parent == null && GetComponents<Component>().Length <= 2) Destroy(gameObject); else Destroy(this); return; }` (fixing self-destruction risk on `FirebaseService.cs:45` and orphan empty `GameObject` leak on `PlayGamesService.cs:440` / `ProfileCloudSyncService.cs:45`), paired with `if (ReferenceEquals(Instance, this)) Instance = null;` in `OnDestroy()`.
3. **Bidirectional `FirebaseService` <-> `AnalyticsService` Readiness Handshake (`REV-CLOUD-01`)**:
   * **Timing A (`FirebaseService` resolves during `Loading.unity` BEFORE `Bootstrap.unity` loads `PersistentRoot`)**: `FirebaseService` transitions `CurrentStatus = Status.Ready` while `AnalyticsService.Instance` is still `null`. Moments later in `Bootstrap.unity`, `AnalyticsService.InitializeService()` (`Tier 4A`) creates `MockAnalyticsProvider`, tracks `session_start`, and immediately checks `if (FirebaseService.Instance != null && FirebaseService.Instance.IsReady) ConnectFirebaseAnalytics(FirebaseService.CurrentUserId);`—upgrading to `FirebaseAnalyticsProvider` and replaying `session_start` deterministically.
   * **Timing B (`FirebaseService` resolves AFTER `Bootstrap.unity` loads `PersistentRoot`)**: `AnalyticsService.Instance` is already live on `MockAnalyticsProvider`; `FirebaseService.InitializeAsync()` invokes `AnalyticsService.ConnectFirebaseAnalytics(UserId)` (`FirebaseService.cs:89`), flushing all buffered events and setting `UserId`.
   * **Auth UserId Sync**: If `PlayGamesService` signs in during `Loading.unity`, `FirebaseService.CurrentUserId` (`L34-37`) supplies `PlayGamesService.Instance.PlayerId` during Timing A; if `PlayGamesService` signs in later, `PlayGamesService.SignInInternalAsync` (`L513`) calls `AnalyticsService.UpdateUserId(Backend.UserId)` (and `AnalyticsService.ConnectFirebaseAnalytics` preserves/applies the latest `PlayerId` if `PlayGamesService.Instance?.IsAuthenticated == true`).
4. **Order-Independent `ProfileCloudSyncService` Reconciliation (`REV-CLOUD-03`)**:
   * `ProfileCloudSyncService` binds to `PlayGamesService.Instance.OnAuthenticationChanged` in `Start()`/`Update()` (`ProfileCloudSyncService.cs:61,72,181-193`) regardless of `[AfterSceneLoad]` invocation order between the two classes.
   * If `ReconcileAndSyncAsync` completes *during `Loading.unity`*, `SaveManager.TrySaveMergedCloudProfile(merged)` updates `SaveManager.cachedProfile` before `PersistentRoot` Tiers 2–3 read it in `Bootstrap.unity`.
   * If `ReconcileAndSyncAsync` completes *after `PersistentRoot` initialized*, it refreshes `EconomyManager.Instance?.SyncFromCloudMergedProfile()`, `ProgressionManager.Instance?.ReloadProgression()`, `CosmeticService.Instance?.ReloadFromProfile()`, `IAPManager.Instance?.ReloadFromProfile()`, `ShopManager.Instance?.ReloadFromProfile()`, and `MissionService.EnsureProfileMigratedAndUpdated()`.
5. **`Loading.unity` Runtime Footprint Truth**:
   * Under `DECISION-06 = B`, `Loading.unity` (`Index 0`) stays `100%` free of `PersistentRoot.prefab` and heavy `ScriptableObject` graphs (`CampaignDatabase`, `ShopDatabase`, `CosmeticDatabase`, `SoundConfig`), while hosting the 3 lightweight code-spawned `DDOL` roots (`FirebaseService`, `PlayGamesService` [reads tiny `PlayGamesConfig`], `ProfileCloudSyncService`) whose native/cloud operations run strictly asynchronously off the main UI render loop.

---

## 8. `SceneLoader` and `ScreenTransition` Contracts (`V2.1-CRITICAL-01`, `V2.2-CRITICAL-01`, `V2.2-CRITICAL-02`)

### 8.1 Strict Separation of Responsibilities

| Class | Exact Responsibilities | Explicitly Forbidden |
| :--- | :--- | :--- |
| **`SceneLoader`** (`Assets/Scripts/Services/Core/SceneLoader.cs`) | Canonical `SceneNames` (`Loading`, `Bootstrap`, `MainMenu`, `Gameplay`), **9-state `SceneTransitionState` FSM**, `Application.CanStreamedLevelBeLoaded` pre-flight validation, `TransitionGenerationId` + `OperationStepIndex` + `TrackedAsyncOperation` tracking across both intermediate (`Loading.unity`) and destination hops, independent `15.0s` per-operation watchdog timers, blocking concurrent transitions while any engine `AsyncOperation` is unresolved, synchronous `sceneLoaded` normalization (`Time.timeScale = 1f` & `GameInput` on normal arrival), and synchronous `GameplaySessionContext.SuppressGameplayStartupForAbortedTransition()` + deterministic `MainMenu` redirect on aborted late arrival. | Claiming a live `LoadSceneAsync` was cancelled, treating late `sceneLoaded("Loading")` as final destination arrival, starting a second `LoadSceneAsync` while a prior one is unresolved, or unlocking `GameInput` on an aborted `Gameplay` arrival. |
| **`ScreenTransition`** (`Assets/Scripts/UI/Core/ScreenTransition.cs`) | Lazy `DDOL` full-screen fade curtain (`sortingOrder = 30000`), monotonic `int fadeToken` completion notifications (`Completed` / `Superseded`) delivered across **both** `OnComplete` & `OnKill`, raycast blocking whenever `alpha > 0.001f` or fading, and honoring `SuppressNextAutoReveal` / `InstantCover()`. | Calling `SceneManager.LoadScene`, storing target scene names, mutating `Time.timeScale`, or enabling/disabling `GameInput`. |
| **`LoadingScreen`** (`Assets/Scripts/Core/LoadingScreen.cs`) | Driving `loadingAnimator` (`UnscaledTime`), requesting its destination load via `SceneLoader.BeginIntermediateDestinationLoad(out AsyncOperation op)` (which redirects target to `MainMenu` if an abort was latched during intermediate timeout!), holding `allowSceneActivation = false` only until `(op.progress >= 0.9f && elapsed >= minDisplayTime) \|\| SceneLoader.IsDestinationActivationForced`, and freezing animator on activation. | Starting an untracked `SceneManager.LoadSceneAsync` directly behind `SceneLoader`'s back, spawning global services, or re-locking `allowSceneActivation = false` after watchdog force-release. |
| **`CutsceneManager`** (`Assets/Scripts/Core/CutsceneManager.cs`) | Short-circuiting immediately when `GameplaySessionContext.IsStartupSuppressedByAbortedTransition == true`; otherwise playing `Opening`, `Death`, and `Goal` timelines (`CutsceneManager.cs:219-346`), locking `GameInput` during cutscenes, and owning opening reveal fade when triggered by `LevelFlowController.Start()`. | Starting an opening `PlayableDirector` or revealing the screen during an aborted late arrival. |

### 8.2 Non-Cancellable `AsyncOperation`, 9-State FSM, Intermediate Timeout Continuation, & Aborted-Arrival Startup Suppression

**Engine Constraints**:
1. **Non-Cancellable `AsyncOperation`**: Unity's `SceneManager.LoadSceneAsync` cannot be cancelled once started, and an unactivated `0.9f` operation (`allowSceneActivation == false`) stalls Unity's scene queue against all subsequent loads.
2. **Two-Hop Distinction (`V2.2-CRITICAL-01`)**: While `DECISION-02 = A` uses direct single-hop fades (`useLoadingScene = false`) for `MainMenu <-> Gameplay`, `SceneLoader` supports two-hop `useLoadingScene = true` loads cleanly: Operation #1 loads `Loading.unity` (`LoadingIntermediate`) and Operation #2 loads `ActiveDestinationScene` (`LoadingDestination`). A late completion of Operation #1 fires `sceneLoaded("Loading")`—which **must continue into `LoadingDestination`** with a newly tracked Operation #2 and a **fresh independent `15.0s` watchdog**, never `Arriving`.
3. **Same-Frame `sceneLoaded` -> `Start()` Ordering (`V2.2-CRITICAL-02`)**: Unity fires `SceneManager.sceneLoaded` synchronously *before* invoking `Start()` on destination `MonoBehaviour`s in the **exact same frame**. Merely clearing `PendingLaunch` or scheduling a next-frame redirect would allow `LevelFlowController.Start()` (`autoStartLevel` fallback at `L216-219`) and `InGameHUD.Start()` (`L59`) to execute before redirect.

```csharp
public enum SceneTransitionState
{
    Idle = 0,                                  // No active transition and no unresolved AsyncOperation
    Validating = 1,                            // Pre-flight CanStreamedLevelBeLoaded check (target + Loading if two-hop)
    FadingOut = 2,                             // Input locked; awaiting ScreenTransition fadeToken
    LoadingIntermediate = 3,                   // Step 1: LoadSceneAsync("Loading") in flight (Watchdog #1: 15.0s)
    TimedOutIntermediatePendingCompletion = 4, // Step 1 ("Loading") >=15s; UI unblocked, Step 1 Op STILL in flight (NOT cancelled)
    LoadingDestination = 5,                    // Step 2 (or direct Step 1): LoadSceneAsync(ActiveDestination) in flight (independent Watchdog #2: 15.0s)
    TimedOutDestinationPendingCompletion = 6,  // Destination Op >=15s; UI unblocked, Destination Op STILL in flight (NOT cancelled)
    Arriving = 7,                              // Synchronous sceneLoaded(ActiveDestination) reconciliation (normal or late)
    Revealing = 8                              // ScreenTransition FadeIn to alpha=0 (raycasts blocked until Idle)
}
```

```mermaid
stateDiagram-v2
    [*] --> Idle
    Idle --> Validating : TransitionTo / LoadAsync
    Validating --> Idle : Invalid scene (0 AsyncOp created)
    Validating --> FadingOut : Valid (fadeDuration > 0)
    Validating --> LoadingIntermediate : Valid (fade=0, useLoading=true)
    Validating --> LoadingDestination : Valid (fade=0, useLoading=false)
    FadingOut --> LoadingIntermediate : FadeToken Done/Superseded (useLoading=true)
    FadingOut --> LoadingDestination : FadeToken Done/Superseded (useLoading=false)

    LoadingIntermediate --> Idle : LoadSceneAsync("Loading") returned null
    LoadingIntermediate --> LoadingDestination : sceneLoaded("Loading") [Step 2 Op tracked, fresh 15s watchdog]
    LoadingIntermediate --> TimedOutIntermediatePendingCompletion : 15s Watchdog #1 (Intermediate Op still pending)
    TimedOutIntermediatePendingCompletion --> LoadingDestination : Late sceneLoaded("Loading") [Continue to Step 2 Op, fresh 15s watchdog]

    LoadingDestination --> Idle : LoadSceneAsync(Dest) returned null
    LoadingDestination --> Arriving : sceneLoaded(ActiveDestination)
    LoadingDestination --> TimedOutDestinationPendingCompletion : 15s Watchdog #2 (Destination Op still pending)
    TimedOutDestinationPendingCompletion --> Arriving : Late sceneLoaded(ActiveDestination)

    Arriving --> LoadingDestination : Aborted Late Arrival (Startup Suppressed -> Deterministic Redirect to MainMenu)
    Arriving --> Revealing : Normal/Unaborted Arrival & Curtain Covering & !suppressAutoReveal
    Arriving --> Idle : Normal/Unaborted Arrival & (suppressAutoReveal or already revealed)
    Revealing --> Idle : FadeIn Complete (alpha=0, blocksRaycasts=false)
```

| State | Allowed Outgoing Transitions | Exact Operation Ownership, Independent Watchdog, & Reconciliation Invariants |
| :--- | :--- | :--- |
| **`Idle`** | `-> Validating` | `TrackedAsyncOperation == null`, `IsTransitioning == false`, `HasUnresolvedOperation == false`. Sole state accepting new `TransitionTo` calls. |
| **`Validating`** | `-> FadingOut`, `-> LoadingIntermediate`, `-> LoadingDestination`, `-> Idle` | Validates `CanStreamedLevelBeLoaded(sceneName)` (and `CanStreamedLevelBeLoaded(SceneNames.Loading)` when `useLoadingScene == true`). On failure (`-> Idle`), `0` engine operations exist; clears any pending launch and invokes `onFailed(InvalidScene)`. |
| **`FadingOut`** | `-> LoadingIntermediate`, `-> LoadingDestination` | Assigns new `TransitionGenerationId++`, `OperationStepIndex = 0`, `isLateAbortLatched = false`; locks `GameInput`; awaits `fadeToken` (`Completed` or `Superseded -> InstantCover()`). Rejects concurrent `TransitionTo`. |
| **`LoadingIntermediate`** | `-> LoadingDestination`, `-> TimedOutIntermediatePendingCompletion`, `-> Idle` *(null op only)* | Starts Operation #1 `LoadSceneAsync(SceneNames.Loading)` (`OperationStepIndex = 1`, `CurrentOperationTarget = "Loading"`, `operationStartedRealtime = realtimeSinceStartup`). Normal `sceneLoaded("Loading")` transitions `-> LoadingDestination` when `LoadingScreen` registers Operation #2. |
| **`TimedOutIntermediatePendingCompletion`** | `-> LoadingDestination` *(sole exit when `op == null` did not occur)* | Entered when Watchdog #1 (`15.0s`) elapses while `State == LoadingIntermediate` and `TrackedAsyncOperation != null && !TrackedAsyncOperation.isDone`:<br>1. **Diagnostics & Non-Cancellation**: Logs `Debug.LogError` (`genId`, `step=1 ("Loading")`, `intendedDest=ActiveDestinationScene`, `progress`) stating explicitly that Operation #1 **timed out, is NOT cancelled, and remains tracked**.<br>2. **Unfreeze Current UI & Block Collisions**: Forces `TrackedAsyncOperation.allowSceneActivation = true`; restores `Time.timeScale = 1f`, `InstantReveal()`, and `GameInput`; invokes `onFailed(WatchdogTimeoutIntermediateStillPending)`. Rejects any second `TransitionTo` with `BlockedByUnresolvedOperation` (recording `isLateAbortLatched = true`, `latchedRedirectScene = SceneNames.MainMenu` if caller requested abort).<br>3. **Late `sceneLoaded("Loading")` Continuation (`NEVER -> Arriving`)**: When `sceneLoaded("Loading")` eventually fires, `SceneLoader` verifies `scene.name == SceneNames.Loading`, logs intermediate late reconciliation, locks `GameInput` for the loading screen, **if `isLateAbortLatched == true` rewrites `ActiveDestinationScene = latchedRedirectScene` (`MainMenu`) and clears `PendingLaunch` + `isLateAbortLatched = false`**, transitions **`-> LoadingDestination`**, increments `OperationStepIndex = 2` (preserving `TransitionGenerationId`), resets `operationStartedRealtime = realtimeSinceStartup` for an **independent `15.0s` Watchdog #2**, and tracks Operation #2 started by `LoadingScreen.BeginIntermediateDestinationLoad`. |
| **`LoadingDestination`** | `-> Arriving`, `-> TimedOutDestinationPendingCompletion`, `-> Idle` *(null op only)* | Tracks `TrackedAsyncOperation` targeting `ActiveDestinationScene` (`OperationStepIndex = 1` for direct loads or `2` after `Loading.unity`), monitored by its own independent `15.0s` watchdog (`realtimeSinceStartup - operationStartedRealtime`). Returns `-> Idle` directly **only** if `LoadSceneAsync(ActiveDestinationScene)` synchronously returned `null` (if currently on `Loading.unity`, falls back cleanly to `MainMenu`). |
| **`TimedOutDestinationPendingCompletion`** | `-> Arriving` *(sole exit)* | Entered when Watchdog #2 (`15.0s` measured solely against the destination operation) elapses while `TrackedAsyncOperation != null && !TrackedAsyncOperation.isDone`:<br>1. Logs `Debug.LogError` (`genId`, `step`, `dest=ActiveDestinationScene`, `progress`) stating destination `AsyncOperation` **is NOT cancelled and remains tracked**.<br>2. Sets `IsDestinationActivationForced = true` and `TrackedAsyncOperation.allowSceneActivation = true` so neither Unity nor `LoadingScreen` can hold activation at `0.9f`.<br>3. Restores `Time.timeScale = 1f`, calls `InstantReveal()` + unlocks `GameInput` (when on an interactive scene), and rejects any second `TransitionTo` with `BlockedByUnresolvedOperation`.<br>4. **Abort Latch (`RequestAbortTimedOutTransition`)**: If caller/user aborts while `ActiveDestinationScene == SceneNames.Gameplay`, immediately calls `GameplaySessionContext.SuppressGameplayStartupForAbortedTransition()` (`IsStartupSuppressedByAbortedTransition = true` + `ClearLaunchRequest()`) and sets `isLateAbortLatched = true`, `latchedRedirectScene = SceneNames.MainMenu`. Otherwise keeps `PendingLaunch` intact for unaborted late arrival. |
| **`Arriving`** | `-> LoadingDestination` *(aborted redirect)*, `-> Revealing`, `-> Idle` | Runs synchronously inside `SceneManager.sceneLoaded(ActiveDestinationScene)` (**strictly before destination `Start()`**), once `TrackedAsyncOperation` completes (`TrackedAsyncOperation = null`, `IsDestinationActivationForced = false`):<br>* **Path A — Aborted Late Arrival (`isLateAbortLatched == true`)**: Keeps `GameplaySessionContext.IsStartupSuppressedByAbortedTransition == true` (observable before `LevelFlowController.Start()` & `InGameHUD.Start()`!), sets `Time.timeScale = 1f`, **keeps `GameInput` DISABLED (`SetInputsEnabled(false)`)**, snaps `ScreenTransition.InstantCover()` (`alpha = 1f`, `blocksRaycasts = true`), clears `isLateAbortLatched = false`, sets `ActiveDestinationScene = latchedRedirectScene` (`MainMenu`), and transitions **`Arriving -> LoadingDestination(MainMenu)`** (starting `LoadSceneAsync(MainMenu)` on the runner immediately after `sceneLoaded` finishes, now that the prior engine operation is `100%` complete).<br>* **Path B — Normal or Unaborted Late Arrival (`isLateAbortLatched == false`)**: If `ActiveDestinationScene == SceneNames.MainMenu`, calls `GameplaySessionContext.ClearStartupSuppression()` (`IsStartupSuppressedByAbortedTransition = false`). Sets `Time.timeScale = 1f` and `GameInput.Instance?.SetInputsEnabled(true)` synchronously (before `Start()`). Transitions `-> Idle` if `suppressAutoRevealOnArrival == true` (or already revealed), else `-> Revealing`. |
| **`Revealing`** | `-> Idle` | `ScreenTransition.FadeIn` toward `alpha = 0f` (`blocksRaycasts = true` throughout fade). Transitions `-> Idle` and sets `blocksRaycasts = false` strictly at `alpha <= 0.001f`. |

---

## 9. `GameplaySessionContext` Contract (`V2.2-CRITICAL-02`)

Create [Assets/Scripts/Services/Core/GameplaySessionContext.cs](file:///d:/UnityProject/Puzzle%202D/Assets/Scripts/Services/Core/) *(new static class; `[SubsystemRegistration]` resets state)* cleanly decoupled from `SceneLoader`.

### 9.1 Data Schemas, Validation Rules, Startup Suppression, & Lifecycle Semantics

```csharp
public enum GameplaySessionMode { None = 0, Campaign = 1, EventStage = 2, MazeRunner = 3 }
public enum MenuReturnDestination { Map = 0, Runner = 1, EventDetail = 2 }
```

| Requirement Item | Exact Specification |
| :--- | :--- |
| **Session Mode** | `GameplaySessionMode` (`Campaign`, `EventStage`, `MazeRunner`). Default `None`. |
| **Required vs Optional Data (Launch)** | **`Campaign`**: **Req**: `CampaignLevel != null` & `CampaignLevel.LayoutPrefab != null`; **Opt**: `OriginatingDestination = Map`.<br>**`EventStage`**: **Req**: `EventDefinition != null`, `EventDefinition.EventLevels != null`, `0 <= EventStageIndex < Count`, `StageLevelData != null`, `StageLevelData.LayoutPrefab != null`; **Opt**: `OriginatingEventId = EventDefinition.EventId`.<br>**`MazeRunner`**: **Req**: valid `RunnerModeKind`; **Opt**: `OriginatingEvent` (`GameEventDefinition`) & `OriginatingEventId` (non-null *only* when started via `EventDetailPopupUI` CTA `ExecuteEventAction`). |
| **Validation Before Transition** | `CampaignMapUI`, `RunnerUI`, `EventDetailPopupUI`, and `EventPanelUI` check `SceneLoader.State == SceneTransitionState.Idle`, validate `IsValid()`, and check `EventService.IsEventActive(EventDefinition)` *before* calling `SceneLoader.TransitionTo(SceneNames.Gameplay, useLoadingScene: false, fadeDuration: 0.3f, suppressAutoRevealOnArrival: true)` (`DECISION-02 = A`). Invalid requests log `Debug.LogError`, abort transition, keep player safely in `MainMenu.unity`, and clear any partial launch state. |
| **Expired Event & Invalid Stage Index Handling** | On launch: `TrySetEventStage` rejects expired events (`!EventService.IsEventActive`) or out-of-range `EventStageIndex` and stays on Menu with feedback. On return (`MainMenuUI.Start()`): if `Destination == EventDetail` and `ReturningEvent == null` or `!EventService.IsEventActive(ReturningEvent)`, degrade gracefully to opening `UIPanelType.Event` screen without opening a broken `EventDetailPopupUI`, while still showing `PendingEventCompletionBonus` via `CoinUI.TryShowRewardPopup(bonus, alreadyGrantedBase: true)` if non-empty. |
| **Consume-Once & Cross-Mode Clearing** | Every `TrySet*Launch(...)` (permitted only when `SceneLoader.State == SceneTransitionState.Idle`) calls `ClearStartupSuppression()`, clears any prior `PendingLaunch` and `PendingMenuReturn`, and stores the validated request. `LevelFlowController.Start()` calls `TryConsumeLaunchRequest(out var req)` **only after verifying `!IsStartupSuppressedByAbortedTransition`**, atomically copying and zeroing `PendingLaunch`. Same consume-once guarantee applies to `SetMenuReturn(...)` / `TryConsumeMenuReturn(out var ret)` in `MainMenuUI.Start()`. |
| **Aborted Late-Arrival Startup Suppression (`V2.2-CRITICAL-02`)** | **Why Clearing `PendingLaunch` Alone Fails**: In `Gameplay.unity`, `LevelFlowController.Start()` (`L216-219`) falls back to `if (autoStartLevel && levelData != null) StartLevel(levelData)`, and `InGameHUD.Start()` (`L59-90`) binds gameplay events and updates UI on the arrival frame before any next-frame coroutine redirect executes.<br>**Explicit Suppression Contract**:<br>1. `SuppressGameplayStartupForAbortedTransition()` sets `IsStartupSuppressedByAbortedTransition = true` and calls `ClearLaunchRequest()` **before** `Gameplay` `Start()` executes (both when abort is latched in `TimedOutDestinationPendingCompletion` and re-asserted synchronously inside `SceneLoader.HandleSceneLoaded(Gameplay)`).<br>2. **`LevelFlowController.Start()`** checks `if (GameplaySessionContext.IsStartupSuppressedByAbortedTransition) { currentState = LevelState.Idle; return; }` on its very first line—skipping **both** `TryConsumeLaunchRequest` and `autoStartLevel`, spawning `0` `LevelRoot`s, locking `0` loadouts, opening `0` panels, firing `0` `LevelEvents`, and committing `0` settlements.<br>3. **`InGameHUD.Start()`** checks `IsStartupSuppressedByAbortedTransition` first and immediately deactivates (`gameObject.SetActive(false); return;`) without spawning power-up widgets or subscribing to gameplay events.<br>4. **`CutsceneManager.PlayOpening()`** and **`MazeRunnerService.StartRun(...)`** check `IsStartupSuppressedByAbortedTransition` as defense-in-depth guards and return immediately, while `SceneLoader` keeps `GameInput` disabled and `ScreenTransition` opaque (`alpha = 1f`) throughout the redirect to `MainMenu.unity`. |
| **Reset Semantics (Zero Bleed Into Normal Gameplay)** | `IsStartupSuppressedByAbortedTransition` resets to `false` deterministically in **three** places: (1) synchronously inside `SceneLoader.HandleSceneLoaded(SceneNames.MainMenu)` once the redirect leaves `Gameplay.unity`, (2) inside `GameplaySessionContext.TrySet*Launch(...)` when starting a new launch from `SceneTransitionState.Idle`, and (3) inside `[SubsystemRegistration]` (`GameplaySessionContext.ClearAll()`). Normal `Gameplay` launches and Editor Direct-Play (`IsStartupSuppressedByAbortedTransition == false`) are `100%` unaffected. |
| **Campaign vs Event vs Runner Return Routing** | `LevelFlowController` tracks explicit `activeSessionMode` + `activeOriginatingEvent` from run start until `ReturnToMap()` captures `MenuReturnRequest`: Campaign -> `Map`; Standalone Runner -> `Runner`; Event Stage or Event-launched Runner -> `EventDetail` (+ `ReturningEvent` & `PendingEventCompletionBonus`). |
| **Restart Behavior (`CRIT-06`)** | `Pause -> Restart` / `Result -> Replay` calls `LevelFlowController.ResetLevel()` (or `runner.RestartRun()`), **stays inside `Gameplay.unity`**, preserves `activeSessionMode` & `activeOriginatingEvent`, and **clears `LastEventStageSettlement = default`, `LastEconomySettlement = default`, `LastClearReward = null`** at start of `ResetLevel()` so subsequent Restart -> Quit can never leak a prior clear's completion bonus popup. |
| **Abandon / Quit Without Settlement (`CRIT-04`)** | Add **`MazeRunnerService.AbortActiveRunWithoutSettlement()`**: clears `isInThroatTransit`, ends & nulls `ActiveSession` (`ActiveSession.EndRun(); ActiveSession = null;`), sets `IsShowingRunnerResult = false`, invokes `CleanupRunWorld()`, and does **NOT** call `SettleRunnerRun(...)`. `PauseMenuUI.OnQuitClicked()` routes through `LevelFlowController.ReturnToMap()` which detects `activeRunnerService != null`, calls `runner.AbortActiveRunWithoutSettlement()`, fires `OnAnyRunFailedOrAbandoned`, unlocks skill loadout, builds `MenuReturnRequest` using `activeOriginatingEvent ?? Runner`, and loads `MainMenu`. |
| **Settlement & Duplicate Prevention** | Durable coin/gem/star/unlock/mission/event mutations occur **strictly once** inside `Gameplay.unity` via `RewardService.ExecuteTransaction` (`CampaignEconomyService`, `EventService`, `MazeRunnerService.SettleRunnerRun`). `MenuReturnRequest.PendingEventCompletionBonus` only triggers UI celebration (`alreadyGrantedBase: true`) once in `MainMenuUI.Start()`. |

---

## 10. Scene and UI Ownership Matrix

### 10.1 Scene-Level & Container Ownership Summary (Aligned With Approved `DECISION-01`–`07`)

| Artifact | Owned Scripts / UI Roots | Explicitly Excluded (Must Be Deleted or Never Added) |
| :--- | :--- | :--- |
| **`Assets/Scenes/Loading.unity`** (`Index 0`) | `Main Camera` (`AudioListener`), Lighting/Volumes, `EventSystem`, `Canvas/LoadingPanel/LoadIcon` (`Animator` wired to `LoadingScreen.loadingAnimator`). *(Standalone Cloud `DDOL` singletons `#19`–`#21` auto-spawn in Play Mode per `DECISION-06 = B`.)* | `PersistentRoot`, `PersistentServices`, `AudioSystems`, `GameInput`, `GameManager`, scene-authored Cloud GOs, Menu/Gameplay panels. |
| **`Assets/Scenes/Bootstrap.unity`** (`Index 1`) | **`PersistentRoot.prefab`** (`18` services across `4` inactive containers), `Main Camera`, `Environment`, **mandatory `EventSystem` (`EventSystem` + `InputSystemUIInputModule` per `DECISION-01 = A`)**, `Canvas/BootstrapUI` (Tap-to-Start, `nextSceneName = "MainMenu"`). | Standalone unconfigured `AudioSystems`, `GameSystems` (`GameManager`/`GameInput`), `CutsceneManager`, `CinemachineCamera`, scene-authored Cloud GOs. |
| **`Assets/Scenes/MainMenu.unity`** (`Index 2`) | `Main Camera` (`AudioListener`), Lighting/Volumes, `EventSystem`, Menu `UIManager` (`14` Menu panels + `GlitchBackdrop`: `MainMenu`, `Map`, `Shop`, `Powerups`, `Mission`, `Setting`, `Login`, `CoinBonus`, `Runner`, `Achievement`, `ComingSoonPopup`, `BlindBox`, `Event`, `EventDetail`). | `PersistentServices`, `GameSystems`, `AudioSystems.prefab`, `ObjectPoolManager`, `CinemachineCamera`, `PauseOverlay`, `ResultOverlay`, stale `UIManager` mappings (`GameplayHUD`, `Pause`, `Result`, `Revive`), cross-scene Inspector `.flowController`/`.runnerService` links. |
| **`Assets/Scenes/Gameplay.unity`** (`Index 3`) | `Main Camera` (`AudioListener`), `CinemachineCamera` (`Shake`/`Zoom`), `EventSystem`, `Player` (16 gameplay/feedback components), `Global Grid`, `Gameplay/LevelLayout`, `RuntimeTileMerger`, `GameSystems` (`LevelFlowController`, `LevelLoader`, `ObjectiveSystem`, `MazeRunnerService`, `RuntimeLevelPopulator`, `ParticleSpawner`, `PrefabAnimationSpawner`), `ObjectPoolManager` (`#34`), `CutsceneManager`, `Timeline`, Gameplay `UIManager` (`5` mappings + `GlitchBackdrop`), `GameplayScreen` (`InGameHUD`), restored `PauseOverlay` (`PauseMenuUI`), restored `ResultOverlay` (`ResultPanelUI` + `RewardOverlayUI`), `LifeSaverPopup` (`RevivePopupUI`), `RewardPopup`. | **`BlindBoxPopup` (`BlindBoxUI` — MUST BE DELETED per `DECISION-05 = B`)**, `PersistentServices`, `AudioSystems.prefab`, `GameInput`, `GameManager`, scene-authored Cloud GOs, all Menu UI screens/overlays. |
| **`Assets/Scenes/Old/OldMain.unity` & `Assets/_Recovery/*.unity`** *(Archive)* | **Permanently retained untouched** in repository outside Build Settings (`DECISION-07 = B`) as authoritative donor/historical reference. | Must **never** be enabled in `ProjectSettings/EditorBuildSettings.asset`. |

### 10.2 Component-by-Component Boundary & Serialized Reference Audit (`11` Scene-Scoped Controllers & Infrastructure)

1. **`CampaignMapUI` (`MainMenu.unity`)**: Menu-owned screen. Clears `.flowController` Inspector ref; writes `GameplaySessionContext.TrySetCampaignLevel(level)` + calls `SceneLoader.TransitionTo(SceneNames.Gameplay, useLoadingScene: false, fadeDuration: 0.3f, suppressAutoRevealOnArrival: true)` (`DECISION-02 = A`).
2. **`RunnerUI` (`MainMenu.unity`)**: Menu-owned screen. Clears `.flowController` & `.runnerService` Inspector refs; writes `GameplaySessionContext.TrySetMazeRunner(selectedMode)` + calls `SceneLoader.TransitionTo(SceneNames.Gameplay, useLoadingScene: false, fadeDuration: 0.3f, suppressAutoRevealOnArrival: true)`.
3. **`EventDetailPopupUI` (`MainMenu.unity`)**: Menu-owned popup. Validates active event; launches Event stages via `TrySetEventStage(boundEvent, nextStage)` and Event-Banner Runner runs via `TrySetMazeRunner(runnerMode, originatingEvent: boundEvent)` using direct `ScreenTransition` fade (`DECISION-02 = A`). On return via `MenuReturnRequest`, `MainMenuUI.Start()` binds & pushes `EventDetailPopupUI` if active, or falls back cleanly to `UIPanelType.Event`.
4. **`LevelFlowController` (`Gameplay.unity`)**: Scene-scoped run state machine; checks `IsStartupSuppressedByAbortedTransition` first in `Start()` (`V2.2-CRITICAL-02`), otherwise consumes `GameplaySessionContext`, manages Campaign/Event/Runner runs + `activeSessionMode` + `activeOriginatingEvent`, clears settlements in `ResetLevel()`, calls `OpenPanel(GameplayHUD)` across all 3 modes (`CRIT-10`), emits `LevelEvents`, and exits to `MainMenu` via `MenuReturnRequest` + direct `SceneLoader.TransitionTo(SceneNames.MainMenu, useLoadingScene: false, fadeDuration: 0.3f)`.
5. **`MazeRunnerService` (`Gameplay.unity`)**: Scene-scoped Runner room stitcher; guards `StartRun` against `IsStartupSuppressedByAbortedTransition`, settles at death/target-clear (`SettleRunnerRun`), and aborts cleanly without rewards on mid-run `Pause -> Quit` via `AbortActiveRunWithoutSettlement()`.
6. **`CutsceneManager` (`Gameplay.unity`)**: Scene-scoped `Opening`/`Death`/`Goal` coordinator; guards `PlayOpening()` against `IsStartupSuppressedByAbortedTransition`, and on normal runs locks `GameInput` inside `Start()` without clashing with synchronous `SceneLoader.HandleSceneLoaded` reset or `ScreenTransition.autoRevealOnSceneLoad`.
7. **`InGameHUD` (`GameplayScreen` in `Gameplay.unity`)**: Gameplay HUD screen; guards `Start()`/`Update()` against `IsStartupSuppressedByAbortedTransition` (`gameObject.SetActive(false)` on suppressed aborted arrival), otherwise opens cleanly on run start for Campaign, Event, and Runner and unsubscribes in `OnDestroy()`.
8. **`PauseOverlay` (`PauseMenuUI` in `Gameplay.unity`)**: Missing in current `Old/Gameplay.unity` -> restored verbatim from `OldMain.unity` in `TASK-15`, re-wired `.flowController`, deleted from `MainMenu.unity` in `TASK-14`, updated in `TASK-12` for Runner title display (`CRIT-10`) and safe `Quit -> ReturnToMap()`.
9. **`ResultOverlay` (`ResultPanelUI` + `RewardOverlayUI` in `Gameplay.unity`)**: Missing in current `Old/Gameplay.unity` -> restored verbatim from `OldMain.unity` in `TASK-15`, re-wired `.flowController` on both scripts, deleted from `MainMenu.unity` in `TASK-14`.
10. **`UIManager` (Two Independent Scene-Scoped Instances)**:
    * *Menu `UIManager` (`MainMenu.unity`)*: Delete stale mappings (`GameplayHUD`, `Pause`, `Result`, `Revive`); keep **`14` Menu mappings** (`MainMenu` through `EventDetail`, including Menu-only `BlindBox`) + `GlitchBackdrop`.
    * *Gameplay `UIManager` (`Gameplay.unity`)*: Currently empty (`panelMappings: []`, `glitchBackdrop: {fileID: 0}`); rebuild in `TASK-15` with strictly **`5` mappings** (`GameplayHUD`, `Pause`, `Result`, `Revive`, `CoinBonus`) + `GlitchBackdrop` (**excluding `BlindBox` per `DECISION-05 = B`**).
11. **`ObjectPoolManager` (`Gameplay.unity` Only — `§6 #34`)**: Zero UI callers; stays solely in `Gameplay.unity` (never `PersistentRoot`); delete from `MainMenu.unity` (`TASK-14`); add `[SubsystemRegistration]` static reset (`TASK-04`).

> **Serialized Reference Integrity Warning**: Deleting `GameSystems`, `PauseOverlay`, or `ResultOverlay` in `MainMenu.unity` (`TASK-14`) or deleting `BlindBoxPopup`, `PersistentServices`, and `AudioSystems` in `Gameplay.unity` (`TASK-15`) does **NOT** automatically clean up serialized `fileID` slots on surviving components. Every deleted cross-reference must be explicitly cleared or re-bound by the Project Owner in Unity Editor (`DECISION-03 = A`).

---

## 11. File-to-Task Traceability Matrix

| File / Asset Path | Action Type | Mapped Task(s) |
| :--- | :--- | :--- |
| `Assets/Scripts/Services/Core/SceneLoader.cs` | `[MODIFY]` (`SceneNames` + 9-State `SceneTransitionState` FSM + Intermediate vs Destination Timeout + Aborted-Arrival Redirect) | `TASK-01` |
| `Assets/Scripts/UI/Core/ScreenTransition.cs` | `[MODIFY]` (Fade Tokens + Raycast Block + `SuppressNextAutoReveal` + `[SubsystemRegistration]`) | `TASK-01` |
| `Assets/Scripts/Core/LoadingScreen.cs` | `[MODIFY]` (`BeginIntermediateDestinationLoad`, `IsDestinationActivationForced`, & Animator Bind) | `TASK-01` |
| `Assets/Scripts/Services/Core/GameplaySessionContext.cs` | `[NEW]` (`GameplayLaunchRequest`, `MenuReturnRequest`, `IsStartupSuppressedByAbortedTransition`, `SubsystemRegistration`) | `TASK-02` |
| `Assets/Scripts/Gameplay/PowerUpController.cs`, `PowerupPanelUI.cs`, `RewardUI.cs` | `[MODIFY]` (Shared Catalog Lookup Without `PowerUpController.Instance`) | `TASK-03` |
| `ObjectPoolManager.cs`, `RewardService.cs`, `MissionService.cs`, `AchievementService.cs`, `EventService.cs`, `CampaignEconomyService.cs`, `AdPolicyCoordinator.cs`, `GoogleMobileAdsController.cs`, `MusicManager.cs` | `[MODIFY]` (`[SubsystemRegistration]` Resets + `MusicManager.AdoptMissingReferencesFrom`) | `TASK-04` |
| `Assets/Scripts/Save/SaveManager.cs`, `Assets/Scripts/Services/Economy/EconomyManager.cs`, `Assets/Scripts/Core/{GameSession,GameDataManager,GameManager}.cs` | `[MODIFY / NEUTRALIZE STUBS]` *(Retained inert while `OldMain`/`_Recovery` reference GUIDs per `DECISION-07 = B`)* | `TASK-05`, `TASK-18` |
| `Assets/Scripts/Core/PersistentRoot.cs` (`[NEW]`) + `13` child services (`SoundManager`, `MusicManager`, `GameInput`, `RewardService`, `EconomyManager`, `ProgressionManager`, `CosmeticService`, `IAPManager`, `ShopManager`, `AnalyticsService`, `AdRewardService`, `CoinBonusService`, `BlindBoxService`) | `[NEW]` + `[MODIFY]` (`IPersistentManagedService` 6-Callback Contract `§7.2.1`, Acyclic `IAPManager(ShopDatabase)` -> `ShopManager`, `ReloadFromProfile()`, `AnalyticsService` <-> `FirebaseService` Ready Check, `#if UNITY_EDITOR` Direct-Play `DECISION-04 = A`) | `TASK-06` |
| `Assets/Scripts/Firebase/{FirebaseBootstrap,FirebaseService,ProfileCloudSyncService}.cs`, `Assets/Scripts/Services/PlayGames/PlayGamesService.cs` | `[MODIFY]` (**Retain Standalone `DDOL` Auto-Spawners per `DECISION-06 = B`**; Add `FirebaseService` `[SubsystemRegistration]` Reset, Duplicate `GameObject` Guards, Bidirectional `AnalyticsService` Handshake, & Full Post-Merge Reloads) | `TASK-07` |
| `Assets/Scripts/Services/Analytics/AnalyticsEventObserver.cs`, `Assets/Scripts/Services/Ads/AdMob/{GoogleMobileAdsConsentController,GoogleMobileAdsController,GoogleMobileAdsRewardedService,GoogleMobileAdsInterstitialService}.cs` | `[MODIFY]` (6-Callback `IPersistentManagedService`, `AttachRuntimeListeners`/`DetachRuntimeListeners`, `EnsureAdPreloadedIfEligible`, Static `LevelEvents`) | `TASK-08` |
| `Assets/Prefabs/Manager/PersistentRoot.prefab` (+`.meta`) | `[NEW]` (`4` Inactive Child Containers Hosting `18` Services Outside `Resources/`; **Excludes Cloud Services per `DECISION-06 = B`**) | `TASK-09` |
| `Assets/Scripts/UI/Panels/{BootstrapUI,MainMenuUI,BlindBoxUI}.cs` | `[MODIFY]` (Tap-to-Start `SceneLoader` Transition `DECISION-01 = A`, `MenuReturnRequest`, Menu-Only `BlindBoxUI` Null-Safe Flow `DECISION-05 = B`) | `TASK-10` |
| `Assets/Scripts/UI/Panels/{CampaignMapUI,RunnerUI,EventDetailPopupUI,EventPanelUI}.cs` | `[MODIFY]` (`GameplaySessionContext` Launch CTAs + Direct Fade `useLoadingScene: false` `DECISION-02 = A` + Expired Event Guard) | `TASK-11` |
| `Assets/Scripts/Level/LevelFlowController.cs`, `Assets/Scripts/Level/Runner/MazeRunnerService.cs`, `Assets/Scripts/Core/CutsceneManager.cs`, `Assets/Scripts/UI/Panels/{InGameHUD,PauseMenuUI,ResultPanelUI,RewardOverlayUI}.cs` | `[MODIFY]` (`IsStartupSuppressedByAbortedTransition` Guards, `Start` Context Consume, `AbortActiveRunWithoutSettlement`, Settlement Reset, HUD/Title Fixes, Direct-Fade Return Routing `DECISION-02 = A`) | `TASK-12` |
| `Assets/Scenes/GameScene.unity` -> `Assets/Scenes/Old/OldMain.unity`, `Assets/Scenes/Old/Gameplay.unity` -> `Assets/Scenes/Gameplay.unity`, `Assets/Scenes/{Loading,Bootstrap}.unity` | `[ARCHIVE / MOVE / MODIFY]` (Project Owner in Unity Editor `DECISION-03 = A`; Add `EventSystem` to `Bootstrap.unity` `DECISION-01 = A`; Retain `OldMain.unity` `DECISION-07 = B`) | `TASK-13` |
| `Assets/Scenes/MainMenu.unity` | `[MODIFY]` (Project Owner in Unity Editor `DECISION-03 = A`: Prune Non-Menu Objects & Fix `14` Menu `UIManager` Mappings) | `TASK-14` |
| `Assets/Scenes/Gameplay.unity` (`PauseOverlay`, `ResultOverlay`, `BlindBoxPopup` Deletion, `UIManager`, Duplicates, `LevelLoader`, `PlayerSquashStretch`) | `[MODIFY]` (Project Owner in Unity Editor `DECISION-03 = A`: Restore Overlays, **Delete `BlindBoxPopup` `DECISION-05 = B`**, Wire `5` `UIManager` Mappings, Prune Duplicates) | `TASK-15` |
| `ProjectSettings/EditorBuildSettings.asset` | `[MODIFY]` (Project Owner in Unity Editor `DECISION-03 = A`: Enable `0:Loading, 1:Bootstrap, 2:MainMenu, 3:Gameplay`; Keep `OldMain.unity` & `_Recovery` Excluded `DECISION-07 = B`) | `TASK-16` |
| `Assets/Scripts/Editor/Tests/SceneSplitArchitectureTests.cs`, PlayMode integration test script, `graphify-out/*` | `[NEW]` + `[SYNC]` (EditMode + PlayMode `TEST-01`–`TEST-16` + `graphify update`) | `TASK-17` |
| `Assets/Scripts/Core/{GameSession,GameDataManager,GameManager}.cs` *(Never `OldMain.unity` or `Assets/_Recovery/` per `DECISION-07 = B`!)* | `[AUDIT & CONDITIONAL DELETE IF 0 GUID REFS + GATE D]` | `TASK-18` |

---

## 12. Implementation Tasks (`TASK-00` through `TASK-18`)

*Note: Per **`DECISION-03 = A`** and `AGENTS.md §1.1`, the Agent MUST NOT modify scene UIs, Canvas hierarchies, `RectTransform`s, or scene UI Inspector references. Every rollback step below is strictly file-scoped against `<checkpoint_sha>` (`V2.1-HIGH-03`).*

### Phase 0: Baseline Checkpoint Lock & Owner Approval Verification

#### `TASK-00` — Pre-Migration Git Checkpoint & Baseline Scene Hash Lock (`DECISION-01`–`DECISION-07` Recorded)
* **Objective**: Lock the Project Owner's `71` uncommitted working-tree entries into an explicit pre-migration Git commit/branch checkpoint (`pre-scene-split-baseline`) before any C# edit occurs, and verify `Assets/Scenes/GameScene.unity` (`SHA256: 1F95D33B...`) and `Assets/Scenes/Old/Gameplay.unity`.
* **Files Affected**: None modified by migration *(Project Owner commits/branches current dirty working tree and tags `pre-scene-split-baseline` before authorizing `TASK-01`)*.
* **Exact Intended Changes**: Create `pre-scene-split-baseline` commit/tag on current workspace state (or dedicated branch `feat/scene-split-v2` starting at `pre-scene-split-baseline`); verify `git status --porcelain` is clean (`0` dirty entries) and confirm recorded choices **`DECISION-01 = A, 02 = A, 03 = A, 04 = A, 05 = B, 06 = B, 07 = B`**.
* **Dependencies**: None *(currently awaiting Owner execution of Git checkpoint)*.
* **Responsible Party**: **Project Owner** *(Git Baseline Commit/Tag)* & Agent *(Read-Only Verification)*.
* **Risks**: **Critical if skipped** — without `pre-scene-split-baseline`, rolling back overlapping dirty files (`SceneLoader.cs`, `LoadingScreen.cs`, `ObjectPoolManager.cs`, `BootstrapUI.cs`, `MainMenuUI.cs`, `RewardUI.cs`) would overwrite the Owner's pre-existing edits.
* **Validation Procedure**: Confirm `git rev-parse pre-scene-split-baseline` resolves and `git status --porcelain` outputs `0` lines.
* **Completion Criteria**: Clean `pre-scene-split-baseline` checkpoint exists; `GameScene.unity` intact; all `7` decisions locked.
* **Rollback Procedure**: N/A (zero migration edits).

---

### Phase 1: Core Architecture Contracts & Static Domain Resets

#### `TASK-01` — Create `SceneNames` & Harden `SceneLoader` 9-State FSM, `ScreenTransition`, & `LoadingScreen`
* **Objective**: Implement `SceneNames`, the **9-state `SceneTransitionState` machine** (`V2.2-CRITICAL-01` intermediate vs destination timeout reconciliation + `V2.2-CRITICAL-02` aborted-arrival startup suppression & `MainMenu` redirect), fade-token `ScreenTransition` raycast blocking, and synchronous normal-arrival `Time.timeScale`/`GameInput` restoration (`CRIT-03`).
* **Files Affected**: `[MODIFY]` `Assets/Scripts/Services/Core/SceneLoader.cs`, `Assets/Scripts/UI/Core/ScreenTransition.cs`, `Assets/Scripts/Core/LoadingScreen.cs`.
* **Exact Intended Changes**: Add `SceneNames` (`Loading`, `Bootstrap`, `MainMenu`, `Gameplay`) and the 9-state `SceneTransitionState` enum (`§8.2`); track `TransitionGenerationId`, `OperationStepIndex`, `CurrentOperationTarget`, and `TrackedAsyncOperation` with independent `15.0s` watchdog windows for `LoadingIntermediate -> TimedOutIntermediatePendingCompletion` (continuing on late `sceneLoaded("Loading")` into `LoadingDestination` with a fresh `15.0s` Watchdog #2—never `Arriving`) and `LoadingDestination -> TimedOutDestinationPendingCompletion` (`-> Arriving`); implement `RequestAbortTimedOutTransition(SceneNames.MainMenu)` calling `GameplaySessionContext.SuppressGameplayStartupForAbortedTransition()`, keeping `GameInput` locked & `ScreenTransition.InstantCover()` opaque on aborted `Gameplay` arrival while redirecting `Arriving -> LoadingDestination(MainMenu)` and clearing suppression upon `MainMenu` arrival; add `FadeToken` (`OnComplete` & `OnKill`), continuous `blocksRaycasts` while `alpha > 0.001f`, and `SuppressNextAutoReveal` on `ScreenTransition`; route `LoadingScreen.LoadRoutine()` through `SceneLoader.BeginIntermediateDestinationLoad` + `IsDestinationActivationForced`.
* **Dependencies**: `TASK-00`, `TASK-02`.
* **Responsible Party**: Agent *(C# Source)*.
* **Risks**: **Low–Medium** — ensure `SuppressNextAutoReveal`, `IsDestinationActivationForced`, and `IsStartupSuppressedByAbortedTransition` reset deterministically upon `MainMenu` arrival and `[SubsystemRegistration]`.
* **Validation Procedure**: `unity command recompile` + EditMode unit tests covering `Validating -> Idle`, fade-token kill, intermediate timeout late continuation (`TEST-15E`), destination timeout blocking concurrent transitions (`TEST-15C`), and aborted-arrival redirect (`TEST-15D`).
* **Completion Criteria**: Compiles cleanly; all 9 `SceneTransitionState` states, two-hop timeout continuations, and aborted-arrival transitions pass EditMode assertions.
* **Rollback Procedure**: `git checkout pre-scene-split-baseline -- Assets/Scripts/Services/Core/SceneLoader.cs Assets/Scripts/UI/Core/ScreenTransition.cs Assets/Scripts/Core/LoadingScreen.cs`.

#### `TASK-02` — Create `GameplaySessionContext` Session Handoff & Startup-Suppression Contract
* **Objective**: Establish validated, consume-once launch and return DTOs between `MainMenu` and `Gameplay` across Campaign, Event Stage, and Maze Runner (`CRIT-07`) plus the synchronous `IsStartupSuppressedByAbortedTransition` latch (`V2.2-CRITICAL-02`).
* **Files Affected**: `[NEW]` `Assets/Scripts/Services/Core/GameplaySessionContext.cs` (+`.meta`).
* **Exact Intended Changes**: Implement `GameplaySessionMode`, `MenuReturnDestination`, `GameplayLaunchRequest` (`IsValid()`), `MenuReturnRequest`, `IsStartupSuppressedByAbortedTransition`, `SuppressGameplayStartupForAbortedTransition()`, `ClearStartupSuppression()`, `TrySetCampaignLevel`, `TrySetEventStage`, `TrySetMazeRunner` (each clearing prior suppression when `SceneLoader.State == Idle`), `TryConsumeLaunchRequest` (rejecting consumption if `IsStartupSuppressedByAbortedTransition == true`), `SetMenuReturn`, `TryConsumeMenuReturn`, `ClearLaunchRequest`, `ClearAll`, and `[SubsystemRegistration]` reset.
* **Dependencies**: `TASK-00`.
* **Responsible Party**: Agent *(C# Source)*.
* **Risks**: **Low**.
* **Validation Procedure**: `unity command recompile` + EditMode tests covering valid/invalid payloads, cross-clearing, consume-once, `SuppressGameplayStartupForAbortedTransition()`, and `ClearStartupSuppression()`.
* **Completion Criteria**: `100%` of context & suppression latch contract tests pass; suppressed context refuses consumption cleanly and resets without affecting subsequent launches.
* **Rollback Procedure**: Remove `Assets/Scripts/Services/Core/GameplaySessionContext.cs` and `Assets/Scripts/Services/Core/GameplaySessionContext.cs.meta`.

#### `TASK-03` — Extract & Standardize Shared `PowerUpData` Catalog Lookup
* **Objective**: Eliminate `PowerupPanelUI` and `RewardUI` fallback reliance on scene-only `PowerUpController.Instance` (`DEP-11`) when in `MainMenu.unity`.
* **Files Affected**: `[MODIFY]` `Assets/Scripts/Gameplay/PowerUpController.cs`, `Assets/Scripts/UI/Panels/PowerupPanelUI.cs`, `Assets/Scripts/UI/Panels/RewardUI.cs`.
* **Exact Intended Changes**: Provide shared `PowerUpData` resolution decoupled from scene `PowerUpController.Instance` while keeping serialized Inspector overrides working.
* **Dependencies**: `TASK-00`.
* **Responsible Party**: Agent *(C# Source)*.
* **Risks**: **Low**.
* **Validation Procedure**: `unity command recompile` + EditMode `AllUIPanelsFunctionalTests` with `PowerUpController.Instance == null`.
* **Completion Criteria**: All `6` Power Skills resolve names/icons/costs in `MainMenu` cleanly with zero scene `PowerUpController`.
* **Rollback Procedure**: `git checkout pre-scene-split-baseline -- Assets/Scripts/Gameplay/PowerUpController.cs Assets/Scripts/UI/Panels/PowerupPanelUI.cs Assets/Scripts/UI/Panels/RewardUI.cs`.

#### `TASK-04` — Complete `[SubsystemRegistration]` Resets & `MusicManager` Reference Adoption
* **Objective**: Close static Domain-Reload-Disabled leaks (`CRIT-05`) and allow `MusicManager` to adopt missing music entries if needed (`ISS-04`).
* **Files Affected**: `[MODIFY]` `Assets/Scripts/Core/ObjectPoolManager.cs`, `Assets/Scripts/Services/RewardS/RewardService.cs`, `Assets/Scripts/Services/RewardS/MissionService.cs`, `Assets/Scripts/Services/RewardS/AchievementService.cs`, `Assets/Scripts/Services/RewardS/EventService.cs`, `Assets/Scripts/Services/Economy/CampaignEconomyService.cs`, `Assets/Scripts/Services/Ads/AdPolicyCoordinator.cs`, `Assets/Scripts/Services/Ads/AdMob/GoogleMobileAdsController.cs`, `Assets/Scripts/Audio/MusicManager.cs`.
* **Exact Intended Changes**: Add `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]` resets for static dictionaries, `isExecutingTransaction`, event subscription flags, `musicTime`, `ResetRuntimeFlags()`, and GMA `_isInitialized`/`OnInitialized`/`AnyFullScreenAdShowing`; implement `MusicManager.AdoptMissingReferencesFrom`. *(Create atomic `phase-1-checkpoint` commit after verification.)*
* **Dependencies**: `TASK-00`.
* **Responsible Party**: Agent *(C# Source)*.
* **Risks**: **Low** — preserves all pre-baseline `ObjectPoolManager.cs` logic committed in `TASK-00`.
* **Validation Procedure**: Run `unity command run_tests --mode editor` twice consecutively.
* **Completion Criteria**: Zero leaked static delegates or stuck flags across consecutive EditMode test runs.
* **Rollback Procedure**: `git checkout pre-scene-split-baseline -- Assets/Scripts/Core/ObjectPoolManager.cs Assets/Scripts/Services/RewardS/RewardService.cs Assets/Scripts/Services/RewardS/MissionService.cs Assets/Scripts/Services/RewardS/AchievementService.cs Assets/Scripts/Services/RewardS/EventService.cs Assets/Scripts/Services/Economy/CampaignEconomyService.cs Assets/Scripts/Services/Ads/AdPolicyCoordinator.cs Assets/Scripts/Services/Ads/AdMob/GoogleMobileAdsController.cs Assets/Scripts/Audio/MusicManager.cs`.

---

### Phase 2: Wrapper Neutralization, `PersistentRoot` (`18` Services), Standalone Cloud Hardening (`DECISION-06 = B`), & Observers

#### `TASK-05` — Neutralize `GameSession`, `GameDataManager`, & `GameManager` into Inert `[Obsolete]` Stubs and Clean `SaveManager`/`EconomyManager`
* **Objective**: Eliminate `SaveManager` vs `GameSession.currentProfile` split-brain (`CRIT-02`) and stop `GameManager.OnSceneLoaded` from colliding with `CutsceneManager.PlayOpening()` (`CRIT-03`), while keeping compilable zero-side-effect stubs so permanently retained `OldMain.unity` & `_Recovery` (`DECISION-07 = B`) never incur Missing Scripts.
* **Files Affected**: `[MODIFY]` `Assets/Scripts/Save/SaveManager.cs`, `Assets/Scripts/Services/Economy/EconomyManager.cs`, `[NEUTRALIZE STUBS]` `Assets/Scripts/Core/GameSession.cs`, `Assets/Scripts/Core/GameDataManager.cs`, `Assets/Scripts/Core/GameManager.cs`.
* **Exact Intended Changes**: Remove all `GameSession.Instance.currentProfile` reads/writes from `SaveManager.cs:76,112,258,306,316,372` and `EconomyManager.cs:280`; strip runtime `Awake`/`Start`/`OnSceneLoaded`/`DontDestroyOnLoad` behavior from `GameSession`, `GameDataManager`, and `GameManager` and mark them `[Obsolete]` (`[SubsystemRegistration]` resets `Instance = null`).
* **Dependencies**: `TASK-02`, `TASK-04`.
* **Responsible Party**: Agent *(C# Source)*.
* **Risks**: **Low–Medium** — update any EditMode test (`SaveAndTransactionLedgerTests`) if it referenced `GameSession.currentProfile`.
* **Validation Procedure**: `unity command recompile` + `SaveAndTransactionLedgerTests` + `Economy` EditMode tests.
* **Completion Criteria**: `SaveManager.cachedProfile` is sole profile authority; legacy stubs execute zero runtime logic while preserving GUID serialization for `OldMain.unity`.
* **Rollback Procedure**: `git checkout phase-1-checkpoint -- Assets/Scripts/Save/SaveManager.cs Assets/Scripts/Services/Economy/EconomyManager.cs Assets/Scripts/Core/GameSession.cs Assets/Scripts/Core/GameDataManager.cs Assets/Scripts/Core/GameManager.cs`.

#### `TASK-06` — Implement `PersistentRoot` Coordinator (`Tiers 0–5`), Formal 6-Callback Contract (`§7.2.1`), Acyclic `IAPManager` -> `ShopManager`, & `#if UNITY_EDITOR` Direct-Play (`DECISION-04 = A`)
* **Objective**: Implement `PersistentRoot` coordinating the `18` core services (`§6.1 #1`–`#18` — **excluding Cloud services per `DECISION-06 = B`**), enforce `§7.2.1` across `13` non-AdMob services, break the `ShopManager <-> IAPManager` cycle (`Tier 3A` -> `Tier 3B`), add `ReloadFromProfile()` & `AnalyticsService` <-> `FirebaseService` ready check (`§7.4`), and enable `#if UNITY_EDITOR` Direct-Play (`DECISION-04 = A`).
* **Files Affected**: `[NEW]` `Assets/Scripts/Core/PersistentRoot.cs` (+`.meta`), `[MODIFY]` `SoundManager.cs`, `MusicManager.cs`, `GameInput.cs`, `RewardService.cs`, `EconomyManager.cs`, `ProgressionManager.cs`, `CosmeticService.cs`, `IAPManager.cs`, `ShopManager.cs`, `AnalyticsService.cs`, `AdRewardService.cs`, `CoinBonusService.cs`, `BlindBoxService.cs`.
* **Exact Intended Changes**: Create `PersistentRoot` (destroys duplicate roots before activating its `4` child containers; runs Pass 1 `RegisterSingletonInstance()` then Pass 2 `InitializeService()` across `Tiers 0–5` — zero references to `FirebaseService`/`PlayGamesService`/`ProfileCloudSyncService`; enables `EditorEnsurePersistentRootForDirectPlay()` per `DECISION-04 = A`); enforce `§7.2.1` 6-callback contract + standalone EditMode support (`EconomyTestHarnessBase`) on all `13` services; inject `ShopDatabase` directly into `IAPManager` (`Tier 3A`) before `ShopManager` (`Tier 3B`); expose `ReloadFromProfile()` on `CosmeticService`, `IAPManager`, and `ShopManager` for late Cloud merges (`REV-CLOUD-03`); inside `AnalyticsService.InitializeService()` (`Tier 4A`), check `if (FirebaseService.Instance != null && FirebaseService.Instance.IsReady) ConnectFirebaseAnalytics(FirebaseService.CurrentUserId);` (`REV-CLOUD-01`).
* **Dependencies**: `TASK-01`, `TASK-04`, `TASK-05`.
* **Responsible Party**: Agent *(C# Source)*.
* **Risks**: **Medium** — verify standalone EditMode `EconomyTestHarnessBase.SpawnSingleton<T>()` and `OnDisable -> OnEnable` reactivation preserve exact listener counts.
* **Validation Procedure**: `unity command recompile` + EditMode tests for 6-callback listener/reactivation invariants (`TEST-12A`), acyclic `IAPManager` pending-order replay (`TEST-12B`), and full `Economy` EditMode suite.
* **Completion Criteria**: Zero `Resources` dependencies; zero `IAPManager -> ShopManager` cycle; zero Cloud coupling inside `PersistentRoot`; `100%` existing EditMode pass.
* **Rollback Procedure**: `git checkout phase-1-checkpoint -- Assets/Scripts/Audio/SoundManager.cs Assets/Scripts/Audio/MusicManager.cs Assets/Scripts/Input/GameInput.cs Assets/Scripts/Services/RewardS/RewardService.cs Assets/Scripts/Services/Economy/EconomyManager.cs Assets/Scripts/Services/Progression/ProgressionManager.cs Assets/Scripts/Services/Economy/CosmeticService.cs Assets/Scripts/Services/Economy/IAPManager.cs Assets/Scripts/Services/Economy/ShopManager.cs Assets/Scripts/Services/Analytics/AnalyticsService.cs Assets/Scripts/Services/Ads/AdRewardService.cs Assets/Scripts/Services/RewardS/CoinBonusService.cs Assets/Scripts/Services/RewardS/BlindBoxService.cs` and delete `Assets/Scripts/Core/PersistentRoot.cs` (+`.meta`).

#### `TASK-07` — Harden Standalone Cloud/Identity `DDOL` Auto-Spawners (`FirebaseService`, `PlayGamesService`, `ProfileCloudSyncService`) (`DECISION-06 = B`)
* **Objective**: Enforce `§7.4` on the three standalone Cloud/Identity `DDOL` services **outside `PersistentRoot`** (`DECISION-06 = B`), resolving `REV-CLOUD-01` (`Firebase` -> `AnalyticsService` cold-boot race), `REV-CLOUD-02` (missing `FirebaseService` `[SubsystemRegistration]` & duplicate `GameObject` cleanup), and `REV-CLOUD-03` (post-merge reload of `CosmeticService`, `ShopManager`, and `IAPManager`).
* **Files Affected**: `[MODIFY]` `Assets/Scripts/Firebase/FirebaseBootstrap.cs`, `Assets/Scripts/Firebase/FirebaseService.cs`, `Assets/Scripts/Services/PlayGames/PlayGamesService.cs`, `Assets/Scripts/Firebase/ProfileCloudSyncService.cs`.
* **Exact Intended Changes**: **Retain** `[BeforeSceneLoad]` on `FirebaseBootstrap.SpawnService` (adding `if (!Application.isPlaying || FirebaseService.Instance != null) return;`) and **retain** `[AfterSceneLoad]` on `PlayGamesService.SpawnServiceInPlayMode` and `ProfileCloudSyncService.SpawnServiceInPlayMode` (`DECISION-06 = B`); add `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] private static void ResetStaticState()` to `FirebaseService.cs`; standardize duplicate `Awake()` guards (`!ReferenceEquals(Instance, this)` destroying standalone duplicate `gameObject` cleanly while supporting co-hosted EditMode test objects) and guarded `OnDestroy()` across all 3 scripts; ensure `FirebaseService` + `PlayGamesService` complete the bidirectional `AnalyticsService.ConnectFirebaseAnalytics` / `UpdateUserId` handshake regardless of whether `Firebase` finishes before or after `Bootstrap.unity`; add `CosmeticService.Instance?.ReloadFromProfile()`, `IAPManager.Instance?.ReloadFromProfile()`, and `ShopManager.Instance?.ReloadFromProfile()` inside `ProfileCloudSyncService.ReconcileAndSyncAsync`.
* **Dependencies**: `TASK-06` *(uses `ReloadFromProfile()` & `AnalyticsService` handshake)*.
* **Responsible Party**: Agent *(C# Source)*.
* **Risks**: **Low–Medium** — preserve `100%` of existing `CloudSyncTests` EditMode assertions.
* **Validation Procedure**: `unity command recompile` + EditMode `CloudSyncTests` + `TEST-12C` (testing both `Firebase`-ready-before-`AnalyticsService` and `Firebase`-ready-after-`AnalyticsService`, duplicate standalone spawn suppression, and post-merge `Cosmetic`/`Shop`/`IAP` reload).
* **Completion Criteria**: Zero overlap with `PersistentRoot`; `AnalyticsService` receives `FirebaseAnalyticsProvider` + buffered `session_start` in both timing orders; `0` duplicate Cloud `DDOL` instances across transitions and Domain-Reload-Disabled runs.
* **Rollback Procedure**: `git checkout phase-1-checkpoint -- Assets/Scripts/Firebase/FirebaseBootstrap.cs Assets/Scripts/Firebase/FirebaseService.cs Assets/Scripts/Services/PlayGames/PlayGamesService.cs Assets/Scripts/Firebase/ProfileCloudSyncService.cs`.

#### `TASK-08` — Migrate Persistent Observers (`AnalyticsEventObserver` & `GoogleMobileAds*`) onto 6-Callback `IPersistentManagedService` & Static `LevelEvents`
* **Objective**: Fix `ISS-03` (`DEP-08`, `DEP-09`) permanently and enforce `§7.2.1` across all `5` Analytics/AdMob components so `OnEnable()` never triggers premature SDK/ad operations, `InitializeService()` always attaches required listeners, and reactivation never double-subscribes (`V2.2-HIGH-01`).
* **Files Affected**: `[MODIFY]` `Assets/Scripts/Services/Analytics/AnalyticsEventObserver.cs`, `Assets/Scripts/Services/Ads/AdMob/GoogleMobileAdsConsentController.cs`, `Assets/Scripts/Services/Ads/AdMob/GoogleMobileAdsController.cs`, `Assets/Scripts/Services/Ads/AdMob/GoogleMobileAdsRewardedService.cs`, `Assets/Scripts/Services/Ads/AdMob/GoogleMobileAdsInterstitialService.cs`.
* **Exact Intended Changes**: Remove scene-cached `flowController` fields and `dailyRewardService` lookup; implement `§7.2.1` (`OnEnable()` returns immediately when `!IsInitialized`, and on post-init reactivation calls idempotent `AttachRuntimeListeners()` + `EnsureAdPreloadedIfEligible()`; `InitializeService()` sets `IsInitialized = true`, calls `AttachRuntimeListeners()` binding static `LevelEvents` / `GoogleMobileAdsController.OnInitialized` with `bool isSubscribed` guard, and runs single-time SDK init in `Tier 4B` or initial `EnsureAdPreloadedIfEligible()` in `Tier 4C`; `OnDisable()` calls `DetachRuntimeListeners()` and resolves in-flight ad callbacks cleanly; `OnDestroy()` destroys native ad handles only when `IsInitialized` and guards `Instance` clear with `ReferenceEquals(Instance, this)`).
* **Dependencies**: `TASK-06`.
* **Responsible Party**: Agent *(C# Source)*.
* **Risks**: **Low**.
* **Validation Procedure**: `unity command recompile` + EditMode sequential `LevelFlowController` destroy/recreate test (`TEST-13`) + `OnDisable -> OnEnable` listener/preload test (`TEST-12A`) + `AdsPolicyTests`.
* **Completion Criteria**: `0` `LoadAd()` or event subscriptions before `InitializeService()`; `1x` listener count after `InitializeService()` and after `OnDisable -> OnEnable`; two sequential `Gameplay` sessions fire identical Analytics & AdMob cadence.
* **Rollback Procedure**: `git checkout phase-1-checkpoint -- Assets/Scripts/Services/Analytics/AnalyticsEventObserver.cs Assets/Scripts/Services/Ads/AdMob/GoogleMobileAdsConsentController.cs Assets/Scripts/Services/Ads/AdMob/GoogleMobileAdsController.cs Assets/Scripts/Services/Ads/AdMob/GoogleMobileAdsRewardedService.cs Assets/Scripts/Services/Ads/AdMob/GoogleMobileAdsInterstitialService.cs`.

#### `TASK-09` — Author `Assets/Prefabs/Manager/PersistentRoot.prefab` (`4` Inactive Child Containers, `18` Core Services)
* **Objective**: Package `PersistentRoot` + all **`18` `PersistentRoot`-owned core services (`§6.1 #1`–`#18`)** and exact verified `ScriptableObject`/AudioMixer/Input GUIDs from `GameScene.unity` into `Assets/Prefabs/Manager/PersistentRoot.prefab` *(never in `Assets/Resources/`)* with all **`4` child containers serialized inactive (`m_IsActive: 0`)** and **zero Cloud services (`DECISION-06 = B`)**.
* **Files Affected**: `[NEW]` `Assets/Prefabs/Manager/PersistentRoot.prefab` (+`.meta`).
* **Exact Intended Changes**: Construct root `PersistentRoot` (`m_IsActive: 1`) and **`4` inactive (`m_IsActive: 0`) child containers** (`AudioSystems` [2], `Input` [1], `CoreServices` [8], `AdsAndAnalytics` [7] = `18` services); wire `ShopDatabase_Main` directly onto **both** `IAPManager.catalog` and `ShopManager.database`; wire `CampaignDatabase`, `CosmeticDatabase_Main`, `EconomyBalanceConfig`, `LootPack_BlindBox` (`+ 5 rewardTable entries`), `SoundConfig`, `Input`, `GameMixer`, and `GoogleMobileAdsController._consentController`; set `GoogleMobileAdsInterstitialService.showOnReturnToMap = 0`; populate `MusicManager.sceneMusicEntries` for `Bootstrap`, `MainMenu`, `Gameplay`; **strictly exclude** `FirebaseService`, `PlayGamesService`, `ProfileCloudSyncService` (`DECISION-06 = B`), `GameSession`, `GameDataManager`, `GameManager`, `DailyRewardService`, `ScreenTransition`, and `ObjectPoolManager`. *(Create atomic `phase-2-checkpoint` commit after verification.)*
* **Dependencies**: `TASK-07`, `TASK-08`, **Owner `Gate B` Approval** (`AGENTS.md §1.1`).
* **Responsible Party**: **Project Owner** or Owner-Authorized Prefab Utility *(requires explicit `Gate B` sign-off; contains `0` UI/`Canvas`/`RectTransform` elements)*.
* **Risks**: **Medium** — verify all `4` child containers are saved `m_IsActive: 0` and zero Cloud scripts are attached.
* **Validation Procedure**: Static YAML GUID check + EditMode prefab inspection test asserting `PersistentRoot` active, all `4` child containers inactive (`activeSelf == false`), exact `18` child services present, `0` Cloud components, `0` scene refs, and `0` null DB fields (`IAPManager.catalog != null`, `ShopManager.Database != null`).
* **Completion Criteria**: `PersistentRoot.prefab` validates with `18` child services across `4` inactive containers, `0` null DB fields, and `0` Cloud/legacy components.
* **Rollback Procedure**: Delete `Assets/Prefabs/Manager/PersistentRoot.prefab` and `Assets/Prefabs/Manager/PersistentRoot.prefab.meta`.

---

### Phase 3: Menu & Gameplay Boundary Decoupling (C# Source)

#### `TASK-10` — Wire `BootstrapUI` (`DECISION-01 = A`), `MainMenuUI`, & Menu-Only `BlindBoxUI` (`DECISION-05 = B`) to `SceneLoader` + `MenuReturnRequest`
* **Objective**: Route interactive Tap-to-Start `BootstrapUI` (`DECISION-01 = A`) into `MainMenu`, decouple `MainMenuUI` & Menu-only `BlindBoxUI` (`DECISION-05 = B`) from `LevelFlowController`/`InGameHUD` (`DEP-06`, `DEP-07`), and consume `MenuReturnRequest` in `MainMenuUI.Start()`.
* **Files Affected**: `[MODIFY]` `Assets/Scripts/UI/Panels/BootstrapUI.cs`, `Assets/Scripts/UI/Panels/MainMenuUI.cs`, `Assets/Scripts/UI/Panels/BlindBoxUI.cs`.
* **Exact Intended Changes**: Keep interactive Tap-to-Start prompt in `BootstrapUI` (`DECISION-01 = A`) and route `Continue()` via `SceneLoader.TransitionTo(SceneNames.MainMenu, useLoadingScene: false, fadeDuration: 0.3f)`; guard `MainMenuUI` & `BlindBoxUI` cleanly when `LevelFlowController` and `InGameHUD` are `null`; implement `GameplaySessionContext.TryConsumeMenuReturn` handling (`Map`, `Runner`, `EventDetail` + expired-event degrade + `CoinUI.TryShowRewardPopup(bonus, alreadyGrantedBase: true)`).
* **Dependencies**: `TASK-01`, `TASK-02`, `TASK-03`, `TASK-09`.
* **Responsible Party**: Agent *(C# Source — Note: `TASK-10`–`TASK-12` compile solely against Phase 1–2 C# APIs and can even be prepared prior to `TASK-09` prefab authoring if desired, though runtime Play testing awaits `TASK-09`)*.
* **Risks**: **Medium** — preserve EditMode `AllUIPanelsFunctionalTests`.
* **Validation Procedure**: `unity command recompile` + EditMode `AllUIPanelsFunctionalTests` + new `MenuReturn` EditMode tests.
* **Completion Criteria**: `MainMenuUI` and `BlindBoxUI` operate cleanly with `LevelFlowController.Instance == null`; `MenuReturnRequest` routes all 3 destinations accurately.
* **Rollback Procedure**: `git checkout phase-2-checkpoint -- Assets/Scripts/UI/Panels/BootstrapUI.cs Assets/Scripts/UI/Panels/MainMenuUI.cs Assets/Scripts/UI/Panels/BlindBoxUI.cs`.

#### `TASK-11` — Wire Menu Mode Launchers (`CampaignMapUI`, `RunnerUI`, `EventDetailPopupUI`, `EventPanelUI`) With Direct Fade (`DECISION-02 = A`)
* **Objective**: Route Campaign, Event Stage, and Maze Runner launch CTAs through validated `GameplaySessionContext` + direct asynchronous `ScreenTransition` fade (`useLoadingScene: false` per **`DECISION-02 = A`**).
* **Files Affected**: `[MODIFY]` `Assets/Scripts/UI/Panels/CampaignMapUI.cs`, `Assets/Scripts/UI/Panels/RunnerUI.cs`, `Assets/Scripts/UI/Panels/EventDetailPopupUI.cs`, `Assets/Scripts/UI/Panels/EventPanelUI.cs`.
* **Exact Intended Changes**: Check `SceneLoader.State == SceneTransitionState.Idle` and validate level/event active status & `LayoutPrefab` *before* initiating transition; pass `originatingEvent` on Event-launched Runner CTAs; invoke `SceneLoader.TransitionTo(SceneNames.Gameplay, useLoadingScene: false, fadeDuration: 0.3f, suppressAutoRevealOnArrival: true)` (`DECISION-02 = A`); retain injected `flowController`/`runnerService` fallback strictly when `Gameplay` is not in-build during isolated EditMode tests.
* **Dependencies**: `TASK-01`, `TASK-02`, `TASK-10`.
* **Responsible Party**: Agent *(C# Source)*.
* **Risks**: **Medium**.
* **Validation Procedure**: `unity command recompile` + EditMode `AllUIPanelsFunctionalTests` + `GravitaNewSystemsVerificationTests`.
* **Completion Criteria**: Menu CTAs transition directly to `Gameplay` via `ScreenTransition` fade without requiring gameplay objects in `MainMenu.unity`; invalid requests stay cleanly on Menu.
* **Rollback Procedure**: `git checkout phase-2-checkpoint -- Assets/Scripts/UI/Panels/CampaignMapUI.cs Assets/Scripts/UI/Panels/RunnerUI.cs Assets/Scripts/UI/Panels/EventDetailPopupUI.cs Assets/Scripts/UI/Panels/EventPanelUI.cs`.

#### `TASK-12` — Harden Shared `Gameplay` Startup Suppression (`V2.2-CRITICAL-02`), Mode Lifecycle, Runner Abort, Settlement Reset, & Direct-Fade Return (`DECISION-02 = A`)
* **Objective**: Enforce synchronous startup suppression on aborted late arrivals (`V2.2-CRITICAL-02`), consume `GameplayLaunchRequest` on normal arrivals, fix `CRIT-04` (`activeSessionMode` + `activeOriginatingEvent` & `MazeRunnerService.AbortActiveRunWithoutSettlement`), `CRIT-06` (clear settlements in `ResetLevel`), `CRIT-10` (Runner pause title & `GameplayHUD` activation), and route `ReturnToMap()` via direct `ScreenTransition` fade (`useLoadingScene: false` per **`DECISION-02 = A`**).
* **Files Affected**: `[MODIFY]` `Assets/Scripts/Level/LevelFlowController.cs`, `Assets/Scripts/Level/Runner/MazeRunnerService.cs`, `Assets/Scripts/Core/CutsceneManager.cs`, `Assets/Scripts/UI/Panels/InGameHUD.cs`, `Assets/Scripts/UI/Panels/PauseMenuUI.cs`, `Assets/Scripts/UI/Panels/ResultPanelUI.cs`, `Assets/Scripts/UI/Panels/RewardOverlayUI.cs`.
* **Exact Intended Changes**: Add `if (GameplaySessionContext.IsStartupSuppressedByAbortedTransition)` immediate short-circuit guards at the top of `LevelFlowController.Start()` (before both `TryConsumeLaunchRequest` and `autoStartLevel` fallback!), `InGameHUD.Start()` (`gameObject.SetActive(false); return;`), `CutsceneManager.PlayOpening()`, and `MazeRunnerService.StartRun(...)`; on normal runs, consume `TryConsumeLaunchRequest` in `LevelFlowController.Start()` (removing legacy `GameSession.Instance.pendingLevel` read at `L208-213` and preserving `autoStartLevel` fallback only when `!IsStartupSuppressedByAbortedTransition`); implement `AbortActiveRunWithoutSettlement()` in `MazeRunnerService`; store `activeSessionMode` + `activeOriginatingEvent`; reset `LastEventStageSettlement`, `LastEconomySettlement`, and `LastClearReward` in `ResetLevel()`; ensure `OpenPanel(GameplayHUD)` across all modes; format Runner title in `PauseMenuUI.Show()`; emit `MenuReturnRequest` + `SceneLoader.TransitionTo(SceneNames.MainMenu, useLoadingScene: false, fadeDuration: 0.3f)` (`DECISION-02 = A`) when Menu panels aren't registered in `Gameplay.unity`. *(Create atomic `phase-3-checkpoint` commit after verification.)*
* **Dependencies**: `TASK-01`, `TASK-02`, `TASK-05`.
* **Responsible Party**: Agent *(C# Source)*.
* **Risks**: **High** — core gameplay flow across 3 modes; preserve all EditMode Runner/Economy test contracts.
* **Validation Procedure**: `unity command recompile` + EditMode `MazeRunnerTests` + `CampaignEconomyTests` + Event Climb tests + startup-suppression unit test (`TEST-15D`).
* **Completion Criteria**: Aborted late arrival triggers `0` gameplay/HUD/cutscene/settlement side effects even when `autoStartLevel == true`; all EditMode gameplay/runner/economy tests pass `100%`.
* **Rollback Procedure**: `git checkout phase-2-checkpoint -- Assets/Scripts/Level/LevelFlowController.cs Assets/Scripts/Level/Runner/MazeRunnerService.cs Assets/Scripts/Core/CutsceneManager.cs Assets/Scripts/UI/Panels/InGameHUD.cs Assets/Scripts/UI/Panels/PauseMenuUI.cs Assets/Scripts/UI/Panels/ResultPanelUI.cs Assets/Scripts/UI/Panels/RewardOverlayUI.cs`.

---

### Phase 4 & 5: Target Scene Preparation & Build Settings *(Project Owner Exclusively in Unity Editor per `DECISION-03 = A`)*

#### `TASK-13` — Archive Permanent `OldMain.unity` (`DECISION-07 = B`), Move `Gameplay.unity`, & Finalize `Loading.unity` + `Bootstrap.unity` (`DECISION-01 = A`)
* **Objective**: Establish `Assets/Scenes/{Loading,Bootstrap,MainMenu,Gameplay}.unity` plus permanently retained `Assets/Scenes/Old/OldMain.unity` (`DECISION-07 = B`), wire `LoadingScreen.loadingAnimator`, and configure `Bootstrap.unity` with `PersistentRoot.prefab` + mandatory `EventSystem` (`DECISION-01 = A`).
* **Files Affected**: `[MOVE/ARCHIVE]` `Assets/Scenes/GameScene.unity` -> `Assets/Scenes/Old/OldMain.unity`, `Assets/Scenes/Old/Gameplay.unity` -> `Assets/Scenes/Gameplay.unity`; `[MODIFY]` `Assets/Scenes/Loading.unity`, `Assets/Scenes/Bootstrap.unity`.
* **Exact Intended Changes**:
  1. In Unity Editor Project window, rename `Assets/Scenes/GameScene.unity` -> `Assets/Scenes/Old/OldMain.unity` (preserving `guid: f9310bb4acaf27e4e917a7d8ce633c75` as a permanent archive per `DECISION-07 = B`).
  2. Move `Assets/Scenes/Old/Gameplay.unity` -> `Assets/Scenes/Gameplay.unity` (preserving `guid: 8c9cfa26abfee488c85f1582747f6a02`).
  3. In `Loading.unity`, explicitly bind `LoadIcon`'s `Animator` to `LoadingScreen.loadingAnimator` (`0` Cloud/persistent objects added to scene).
  4. In `Bootstrap.unity`, delete standalone `AudioSystems`, `GameSystems` (`GameInput` + `GameManager` + `CinemachineImpulseSource`), `CutsceneManager`, and `CinemachineCamera`; instantiate `Assets/Prefabs/Manager/PersistentRoot.prefab` (keeping all `4` child containers inactive as saved in prefab); set `BootstrapUI.nextSceneName = "MainMenu"`; **add an `EventSystem` GameObject (`EventSystem` + `InputSystemUIInputModule`) for interactive Tap-to-Start (`DECISION-01 = A`)**. *(Create atomic `task-13-checkpoint` commit.)*
* **Dependencies**: `TASK-09`, `TASK-10`, **Owner `Gate C`**.
* **Responsible Party**: **Project Owner Exclusively in Unity Editor** (`DECISION-03 = A`, `AGENTS.md §1.1`).
* **Risks**: **Low–Medium** — ensure `PersistentRoot.prefab` child container active states are not overridden in `Bootstrap.unity`.
* **Validation Procedure**: Read-only YAML inspection confirming `0` missing scripts, `PersistentRoot.prefab` present once in `Bootstrap.unity` with `4` inactive child containers, `1` `EventSystem` present in `Bootstrap.unity`, zero `AudioSystems`/`GameSystems` duplicates.
* **Completion Criteria**: `Loading.unity` and `Bootstrap.unity` match `§10.1` ownership matrix with zero missing refs.
* **Rollback Procedure**: Close modified scenes in Unity Editor without saving -> `git checkout phase-3-checkpoint -- Assets/Scenes/GameScene.unity Assets/Scenes/GameScene.unity.meta Assets/Scenes/Old/Gameplay.unity Assets/Scenes/Old/Gameplay.unity.meta Assets/Scenes/Loading.unity Assets/Scenes/Bootstrap.unity` and delete moved copies `Assets/Scenes/Old/OldMain.unity*` & `Assets/Scenes/Gameplay.unity*` *(see `§15.3`)*.

#### `TASK-14` — Prune Remaining Non-Menu Objects & Repair Menu `UIManager` in `Assets/Scenes/MainMenu.unity`
* **Objective**: Clean lingering persistent/gameplay objects and broken `UIManager` mappings in `Assets/Scenes/MainMenu.unity` (`1,047,109` B live state).
* **Files Affected**: `[MODIFY]` `Assets/Scenes/MainMenu.unity`.
* **Exact Intended Changes**: Delete `PersistentServices`, `GameSystems`, `AudioSystems`, `ObjectPoolManager`, `CinemachineCamera`, inactive `PauseOverlay`, and inactive `ResultOverlay`; clean Menu `UIManager.panelMappings` (delete `GameplayHUD`, `Pause`, `Result`, `Revive` entries; keep **`14` valid Menu mappings** including Menu-only `BlindBox` + `GlitchBackdrop`); ensure only `MainMenuScreen` starts active (`PowerupOverlay` inactive); clear obsolete `.flowController`/`.runnerService`/`.blindBoxService` scene Inspector slots on `MainMenuUI`, `CampaignMapUI`, `RunnerUI`, and `BlindBoxUI`. *(Create atomic `task-14-checkpoint` commit.)*
* **Dependencies**: `TASK-11`, `TASK-13`.
* **Responsible Party**: **Project Owner Exclusively in Unity Editor** (`DECISION-03 = A`, `AGENTS.md §1.1`).
* **Risks**: **Medium** — explicitly clearing deleted cross-refs prevents lingering `{fileID}` warnings.
* **Validation Procedure**: Read-only YAML audit (`0` gameplay/persistent scripts, `0` null `UIManager` mappings, `0` missing scripts).
* **Completion Criteria**: `MainMenu.unity` is strictly Menu-only (`14` valid `UIManager` mappings, `0` persistent/gameplay components).
* **Rollback Procedure**: Open another scene in Unity Editor (discarding unsaved changes if partial) -> `git checkout task-13-checkpoint -- Assets/Scenes/MainMenu.unity`.

#### `TASK-15` — Restore `PauseOverlay`/`ResultOverlay`, Delete `BlindBoxPopup` (`DECISION-05 = B`), & Prune Duplicates in `Assets/Scenes/Gameplay.unity`
* **Objective**: Recover `PauseOverlay` (`PauseMenuUI`) and `ResultOverlay` (`ResultPanelUI` + `RewardOverlayUI`) from `Assets/Scenes/Old/OldMain.unity`, **delete `BlindBoxPopup` (`GO 8100000`) per `DECISION-05 = B`**, wire `5` Gameplay `UIManager` mappings, delete duplicate persistent containers, and wire missing gameplay refs.
* **Files Affected**: `[MODIFY]` `Assets/Scenes/Gameplay.unity` *(copying UI subtrees read-only from `Assets/Scenes/Old/OldMain.unity`)*.
* **Exact Intended Changes**: Copy complete `UI/Canvas/Overlays/PauseOverlay` and `UI/Canvas/Overlays/ResultOverlay` from `OldMain.unity` under `Gameplay.unity/UI/Canvas/Overlays/`; wire `.flowController -> GameSystems::LevelFlowController` on `PauseMenuUI`, `ResultPanelUI`, and `RewardOverlayUI`; **delete `UI/Canvas/Overlays/BlindBoxPopup` (`GO 8100000`) completely from `Gameplay.unity` (`DECISION-05 = B`)**; assign Gameplay `UIManager.glitchBackdrop` and strictly **`5` `panelMappings`** (`GameplayHUD`, `Pause`, `Result`, `Revive`, `CoinBonus` — **no `BlindBox` entry**); delete `PersistentServices` & `AudioSystems`; remove `GameInput` & `GameManager` components from `GameSystems`; wire `LevelLoader.tilemapMerger -> RuntimeTileMerger` and `PlayerSquashStretch.flowController -> GameSystems::LevelFlowController`. *(Create atomic `task-15-checkpoint` commit.)*
* **Dependencies**: `TASK-12`, `TASK-13`, `TASK-14`.
* **Responsible Party**: **Project Owner Exclusively in Unity Editor** (`DECISION-03 = A`, `AGENTS.md §1.1`).
* **Risks**: **High (`MR-01`)** — copy root `PauseOverlay`/`ResultOverlay` GameObjects intact inside Unity Editor so nested TMP/Button/Animator bindings stay preserved.
* **Validation Procedure**: Read-only YAML inspection asserting `0` missing scripts, `0` `BlindBoxUI` instances, `5` valid `UIManager` mappings, `0` null Button/TMP bindings, and `0` `PersistentServices`/`AudioSystems`/`GameInput`/`GameManager` instances in `Gameplay.unity`.
* **Completion Criteria**: `Gameplay.unity` passes full YAML structural integrity check with `BlindBoxPopup` removed and overlays wired.
* **Rollback Procedure**: Open another scene in Unity Editor (discarding unsaved changes if partial) -> `git checkout task-14-checkpoint -- Assets/Scenes/Gameplay.unity`.

#### `TASK-16` — Update `ProjectSettings/EditorBuildSettings.asset` (`4` Ready Scenes; `OldMain.unity` Excluded per `DECISION-07 = B`)
* **Objective**: Register the final 4 verified scenes (`0: Loading.unity`, `1: Bootstrap.unity`, `2: MainMenu.unity`, `3: Gameplay.unity`) in Build Settings **only after** `TASK-13`–`TASK-15` confirm all 4 scenes are structurally valid, keeping `OldMain.unity` and `Assets/_Recovery/*` excluded (`DECISION-07 = B`).
* **Files Affected**: `[MODIFY]` `ProjectSettings/EditorBuildSettings.asset`.
* **Exact Intended Changes**: Set enabled `m_Scenes`: Index `0` `Assets/Scenes/Loading.unity` (`guid: 664e82cafb70d2c4cb6cd2a0873f4dd0`), Index `1` `Assets/Scenes/Bootstrap.unity` (`guid: 6bed33c814af434478ce41209499a95a`), Index `2` `Assets/Scenes/MainMenu.unity` (`guid: 2a4d81b3dddaf6e468d22c6e0fa3b500`), Index `3` `Assets/Scenes/Gameplay.unity` (`guid: 8c9cfa26abfee488c85f1582747f6a02`). Ensure `Assets/Scenes/Old/OldMain.unity` and `Assets/_Recovery/*.unity` are absent/disabled. *(Create atomic `phase-5-checkpoint` commit.)*
* **Dependencies**: `TASK-13`, `TASK-14`, `TASK-15`.
* **Responsible Party**: **Project Owner Exclusively in Unity Editor** (`DECISION-03 = A`, Build Settings UI).
* **Risks**: **Low** — single file config edit.
* **Validation Procedure**: Read `ProjectSettings/EditorBuildSettings.asset` and verify exact 4 enabled GUIDs and `0` `OldMain`/`_Recovery` entries.
* **Completion Criteria**: `Application.CanStreamedLevelBeLoaded` returns `true` for all 4 `SceneNames` constants and `false` for `OldMain`.
* **Rollback Procedure**: `git checkout task-15-checkpoint -- ProjectSettings/EditorBuildSettings.asset`.

---

### Phase 6: Verification, `graphify` Sync, & Reference-Safe Wrapper Audit (`DECISION-07 = B` + `Gate D`)

#### `TASK-17` — Implement & Execute EditMode + PlayMode Suite (`TEST-01`–`TEST-16`) & Update `graphify`
* **Objective**: Prove every cross-scene flow, standalone Cloud `DDOL` handshake (`TEST-01B`, `TEST-12C`), 6-callback contract (`TEST-12A`), intermediate/destination timeout & startup suppression (`TEST-15C/D/E`), Domain-Reload-Disabled Direct-Play (`TEST-16A/B`), and existing `33`-file regression suite (`TEST-16C`) passes in Unity Test Runner, then synchronize `graphify-out/` (`AGENTS.md §1.6`).
* **Files Affected**: `[NEW]` `Assets/Scripts/Editor/Tests/SceneSplitArchitectureTests.cs` (+`.meta`) & PlayMode test assembly/script (`Assets/Scripts/Tests/PlayMode/SceneSplitIntegrationTests.cs` +`.meta`); `[SYNC]` `graphify-out/graph.json`, `graphify-out/GRAPH_REPORT.md`, `graphify-out/graph.html`.
* **Exact Intended Changes**: Author automated tests covering `TEST-01`–`TEST-16`; execute `unity command recompile` -> `unity command run_tests --mode editor` -> `unity command run_tests --mode play` -> capture Android metrics (`TEST-01C`) -> run `graphify update . --force`. *(Create atomic `phase-6-verified` commit.)*
* **Dependencies**: `TASK-16`.
* **Responsible Party**: Agent *(C# Tests + Automated Runner + Graphify)* & Project Owner *(Android device run `TEST-01C`)*.
* **Risks**: **Medium** — PlayMode multi-scene timing issues may uncover overlooked Inspector nulls in `MainMenu`/`Gameplay`.
* **Validation Procedure**: `unity command run_tests --mode editor` + `unity command run_tests --mode play` + Unity Console `0` errors.
* **Completion Criteria**: All `TEST-01`–`TEST-16` cases and all `33` existing EditMode test files report `PASS`; `graphify-out/` updated cleanly.
* **Rollback Procedure**: Delete `Assets/Scripts/Editor/Tests/SceneSplitArchitectureTests.cs*` and `Assets/Scripts/Tests/PlayMode/SceneSplitIntegrationTests.cs*`, then run `graphify update . --force`.

#### `TASK-18` — Post-Regression Reference Audit & Conditional Deletion of Unreferenced Legacy Wrapper Scripts (`DECISION-07 = B` + Separate `Gate D`)
* **Objective**: Enforce **`DECISION-07 = B`** after `TASK-17` passes `100%`: **permanently retain `Assets/Scenes/Old/OldMain.unity` and `Assets/_Recovery/*.unity`**, verify `0` references across **all** assets in `Assets/` (including `OldMain.unity` and `Assets/_Recovery/*.unity`), and delete a legacy wrapper script **only** if it has `0` GUID/code references across the entire repository AND receives **separate explicit Project Owner destructive sign-off at `Gate D`**.
* **Files Affected**: `Assets/Scenes/Old/OldMain.unity` & `Assets/_Recovery/*` (**`[NEVER DELETE — PERMANENTLY RETAINED per DECISION-07 = B]`**); `Assets/Scripts/Core/{GameSession,GameDataManager,GameManager}.cs` (**`[RETAIN AS INERT [Obsolete] STUBS WHILE REFERENCED BY OldMain.unity / _Recovery; DELETE ONLY IF 0 REFS ACROSS ALL Assets/ + GATE D APPROVED]`**).
* **Exact Intended Changes**:
  1. Confirm `Assets/Scenes/Old/OldMain.unity` exists on disk and is excluded from `ProjectSettings/EditorBuildSettings.asset`.
  2. Run a full GUID + symbol scan for `GameSession.cs` (`91097bb379cd77f4cb94518e78e0de10`), `GameDataManager.cs` (`ff1ea66c386ce7c46a254fd8190c5470`), and `GameManager.cs` (`4be207a034887734bb70226de37d0ea4`) across **every** `.unity`, `.prefab`, `.asset`, and `.cs` file in `Assets/`.
  3. Confirm `0` references exist in the `4` active Build Settings scenes (`Loading`, `Bootstrap`, `MainMenu`, `Gameplay`) and active runtime C# code.
  4. **Reference-Safety Gate (`REV-CLEANUP-01`)**: Because untouched `OldMain.unity` and `Assets/_Recovery/0*.unity` serialize `m_Script` GUIDs for all three wrappers (`GameSession`, `GameDataManager`, `GameManager`), **do NOT delete** any wrapper whose GUID still appears in `OldMain.unity` or `Assets/_Recovery/*.unity`—retain it as a neutralized `[Obsolete]` inert stub so `OldMain.unity` never incurs Missing Scripts. Delete a wrapper `.cs`/`.meta` **only** if its total `Assets/` GUID + C# reference count equals `0` AND the Project Owner explicitly signs off **`Gate D`** (followed by `graphify update . --force` if any `.cs` file is deleted).
* **Dependencies**: `TASK-17` (`100% PASS`) + **Separate Explicit Project Owner Destructive Approval (`Gate D`)**.
* **Responsible Party**: **Project Owner** *(Explicit `Gate D` Confirmation)* / Agent *(GUID Reference Audit & Conditional Cleanup)*.
* **Risks**: **None** — prevents breaking `OldMain.unity` with Missing Scripts while guaranteeing `0` active runtime usage.
* **Validation Procedure**: Repository-wide GUID scan output (`0` refs in Build Settings scenes; `0` Missing Scripts across all scenes including `OldMain.unity`) + `unity command recompile` + `TEST-01` & `TEST-16`.
* **Completion Criteria**: `OldMain.unity` retained intact outside Build Settings; `0` Missing Scripts in repository; any deleted script proven `0`-referenced and `Gate D`-approved; all tests `PASS`.
* **Rollback Procedure**: If any `0`-referenced `.cs`/`.meta` was deleted after `Gate D`, restore strictly via `git checkout phase-6-verified -- <deleted_script_path> <deleted_script_path>.meta` and run `graphify update . --force`.

---

## 13. Dependencies and Execution Order

```mermaid
flowchart TD
    T00["TASK-00 (Owner Action)\nGit Checkpoint pre-scene-split-baseline"] --> T01["TASK-01 (Agent)\nSceneLoader 9-State FSM / ScreenTransition"]
    T00 --> T02["TASK-02 (Agent)\nGameplaySessionContext + Startup Suppression"]
    T00 --> T03["TASK-03 (Agent)\nPowerUpData Catalog"]
    T00 --> T04["TASK-04 (Agent)\nSubsystemRegistration + MusicAdopt"]
    T02 --> T01
    T02 --> T05["TASK-05 (Agent)\nNeutralize GameSession/GameData/GameManager Stubs"]
    T04 --> T05
    T01 --> T06["TASK-06 (Agent)\nPersistentRoot (18 Svcs) + Acyclic IAP/Shop + Direct-Play"]
    T05 --> T06
    T06 --> T07["TASK-07 (Agent)\nHarden Standalone Cloud DDOL (DECISION-06=B)"]
    T06 --> T08["TASK-08 (Agent)\nLevelEvents Observers + Deferred LoadAd"]
    T07 --> T09["TASK-09 (Gate B)\nAuthor PersistentRoot.prefab (4 Inactive Containers, 18 Svcs)"]
    T08 --> T09
    T01 --> T10["TASK-10 (Agent)\nBootstrapUI (Tap-to-Start) / MainMenuUI / BlindBoxUI"]
    T02 --> T10
    T03 --> T10
    T09 --> T10
    T01 --> T11["TASK-11 (Agent)\nLaunchers w/ Direct Fade (DECISION-02=A)"]
    T02 --> T11
    T10 --> T11
    T01 --> T12["TASK-12 (Agent)\nStartup Suppression / Abort / Direct-Fade Return"]
    T02 --> T12
    T05 --> T12
    T09 --> T13["TASK-13 (Owner Editor - Gate C)\nArchive OldMain, Move Gameplay, Add Bootstrap EventSystem"]
    T10 --> T13
    T11 --> T14["TASK-14 (Owner Editor)\nClean MainMenu.unity & 14 UIManager Mappings"]
    T13 --> T14
    T12 --> T15["TASK-15 (Owner Editor)\nRestore Overlays, Delete BlindBoxPopup (DECISION-05=B), 5 Mappings"]
    T13 --> T15
    T14 --> T15
    T13 --> T16["TASK-16 (Owner Editor)\nEditorBuildSettings (4 Scenes; OldMain Excluded)"]
    T14 --> T16
    T15 --> T16
    T16 --> T17["TASK-17 (Agent + Owner Android)\nExecute TEST-01..16 & graphify"]
    T17 --> T18["TASK-18 (Gate D + DECISION-07=B)\nRetain OldMain; 0-Ref Audit on Wrapper Stubs"]
```

**Ordering Invariant Verification**:
* Pre-migration Git checkpoint (`TASK-00`) precedes every code or asset change (`V2.1-HIGH-03`).
* `PersistentRoot` (`TASK-06`, `18` services) and standalone Cloud `DDOL` hardening (`TASK-07`, `3` services) maintain `100%` disjoint ownership (`DECISION-06 = B`) before `PersistentRoot.prefab` is authored (`TASK-09`).
* Agent C# tasks (`TASK-01`–`08`, `10`–`12`) never touch `.unity` scene UI YAML; Project Owner Unity Editor tasks (`TASK-13`–`16`) execute sequentially after C# contracts compile cleanly (`DECISION-03 = A`).
* `EditorBuildSettings.asset` (`TASK-16`) updates **strictly after** all 4 target scenes are finalized (`TASK-13`–`TASK-15`), keeping `OldMain.unity` excluded (`DECISION-07 = B`).
* `OldMain.unity` and `Assets/_Recovery/*` remain permanently preserved, and `TASK-18` requires both `TASK-17` `PASS` and separate `Gate D` approval before deleting any proven `0`-reference script.

---

## 14. Risk Register

| Risk ID | Severity | Tasks | Failure Mode | Mitigation | Detection Test |
| :--- | :---: | :--- | :--- | :--- | :--- |
| **`MR-01`** | **HIGH** | `TASK-15` | Copying `PauseOverlay`/`ResultOverlay` drops nested TMP/Button bindings, or deleting `BlindBoxPopup` (`DECISION-05 = B`) leaves a stale `UIManager` slot. | Copy complete root overlay GameObjects in Unity Editor; omit `BlindBox` from Gameplay `UIManager`; verify `0` null slots via YAML check. | `TEST-05`, `TEST-06`, `TEST-10` |
| **`MR-02`** | **HIGH** | `TASK-05`–`TASK-12` | Modifying `Awake()` / Menu panels breaks `33` existing isolated EditMode test suites (`EconomyTestHarnessBase`, `AllUIPanelsFunctionalTests`). | Unparented standalone fallback (`HasPersistentRootAncestor == false`) runs idempotent `InitializeService()` in `Awake()` (`§7.2.1`). | `TEST-12B`, `TEST-16C` |
| **`MR-03`** | **HIGH** | `TASK-01`, `TASK-02`, `TASK-12` | Intermediate `Loading.unity` late completion mistaken for destination arrival (`V2.2-CRITICAL-01`), or aborted late `Gameplay` arrival runs `LevelFlowController.Start()` / `InGameHUD.Start()` before redirect (`V2.2-CRITICAL-02`). | Separate `TimedOutIntermediatePendingCompletion -> LoadingDestination` (with independent Watchdog #2) from `TimedOutDestinationPendingCompletion -> Arriving`, and enforce synchronous `IsStartupSuppressedByAbortedTransition` before `Start()`. | `TEST-02`, `TEST-15C`, `TEST-15D`, `TEST-15E` |
| **`MR-04`** | **HIGH** | `TASK-06`–`TASK-09` | Duplicate `PersistentRoot` fires child `OnEnable` (`LoadAd()`), service initializes without listeners, or reactivation double-subscribes (`V2.1-CRITICAL-02/03`, `V2.2-HIGH-01`). | Prefab child containers (`4`) serialized `m_IsActive: 0` + formal 6-callback contract (`AttachRuntimeListeners`/`DetachRuntimeListeners` with `bool isSubscribed`) + direct `ShopDatabase` injection into `IAPManager` (`Tier 3A` -> `Tier 3B`). | `TEST-12A`, `TEST-12B` |
| **`MR-05`** | **MEDIUM** | `TASK-11`, `TASK-12` | Event-CTA Runner returning to `Map` instead of `EventDetail`, or restarted Event stage leaking bonus popup. | Preserve `activeSessionMode` + `activeOriginatingEvent`; reset settlements in `ResetLevel()`. | `TEST-05`, `TEST-08`, `TEST-09` |
| **`MR-06`** | **HIGH** | `TASK-06`, `TASK-07` | Under `DECISION-06 = B`, standalone `FirebaseService` resolves during `Loading.unity` before `AnalyticsService` spawns in `Bootstrap.unity`, dropping `ConnectFirebaseAnalytics`; or late Cloud `SmartMerge` leaves `Cosmetic`/`Shop`/`IAP` caches stale (`REV-CLOUD-01`–`03`). | Bidirectional readiness handshake in `AnalyticsService.InitializeService()` + `FirebaseService`, `FirebaseService` `[SubsystemRegistration]` reset, duplicate `GameObject` cleanup, and `ReloadFromProfile()` on `Cosmetic`/`Shop`/`IAP`. | `TEST-01B`, `TEST-11`, `TEST-12C`, `TEST-16B` |
| **`MR-07`** | **HIGH** | `TASK-00`–`TASK-18` | Starting `TASK-01` on the current `71`-entry dirty working tree without `pre-scene-split-baseline` risks losing pre-existing owner edits on rollback (`V2.1-HIGH-03`). | Block `TASK-01` until Owner commits/tags `pre-scene-split-baseline` in `TASK-00`; enforce per-phase commits and file-scoped `git checkout <sha> -- <files>` (`§15`). | `TASK-00` Git Check |
| **`MR-08`** | **MEDIUM** | `TASK-18` | Deleting `GameSession.cs`, `GameDataManager.cs`, or `GameManager.cs` while permanently retained `OldMain.unity` (`DECISION-07 = B`) still serializes their GUIDs breaks `OldMain.unity` with Missing Scripts (`REV-CLEANUP-01`). | Retain inert `[Obsolete]` stubs whenever a full `Assets/` GUID scan finds references in `OldMain.unity` or `_Recovery`; require separate `Gate D` sign-off before any `0`-ref deletion. | `TASK-18` GUID Audit |

---

## 15. Rollback Strategy (`V2.1-HIGH-03` — Dirty-Tree-Safe & File-Scoped)

### 15.1 Mandatory Pre-Implementation Baseline & Atomic Commit Discipline
1. **No Broad Directory Rollbacks**: Commands such as `git checkout -- Assets/Scripts/` or `git checkout -- Assets/Scenes/` are **strictly prohibited** throughout this migration so unrelated owner edits (e.g., hazard/tile prefabs, VFX controllers, mechanics tests, or pre-existing script tweaks) can never be destroyed.
2. **Baseline Checkpoint (`TASK-00` — Required Owner Action)**: Before `TASK-01` touches a single file, the Project Owner commits the current `71` dirty working-tree entries (or creates a dedicated branch `feat/scene-split-v2` tagged `pre-scene-split-baseline`) so `git status --porcelain` is clean.
3. **One Atomic Commit Per Verified Phase/Task**: Record checkpoints `phase-1-checkpoint` (after `TASK-04`), `phase-2-checkpoint` (after `TASK-09`), `phase-3-checkpoint` (after `TASK-12`), `task-13-checkpoint`, `task-14-checkpoint`, `task-15-checkpoint`, `phase-5-checkpoint` (after `TASK-16`), and `phase-6-verified` (after `TASK-17`).

### 15.2 Phase-by-Phase File-Scoped Rollback
* **Phase 0 (`TASK-00`)**: Baseline commit/tag only; zero migration edits to revert.
* **Phases 1–3 (`TASK-01`–`TASK-12`)**: Revert **only** the explicit file paths listed in that task's `Rollback Procedure` against the preceding phase checkpoint (`git checkout <checkpoint_sha> -- <exact_file_1> <exact_file_2> ...`) and delete only `[NEW]` files (`GameplaySessionContext.cs*`, `PersistentRoot.cs*`, `PersistentRoot.prefab*`).
* **Phases 4–5 (`TASK-13`–`TASK-16`)**: Revert **only** the specific scene/setting file(s) modified in that task (`Loading.unity`, `Bootstrap.unity`, `MainMenu.unity`, `Gameplay.unity`, `EditorBuildSettings.asset`), keeping `OldMain.unity` intact.
* **Phase 6 (`TASK-17`–`TASK-18`)**: Remove newly added test files or restore any `Gate D`-deleted `0`-ref file explicitly from `phase-6-verified`, then re-run `graphify update . --force`.

### 15.3 Safe Recovery From a Partially Completed Unity Editor Operation (`TASK-13`–`TASK-16`)
1. **Do NOT Save the Broken Scene**: In Unity Editor, open a different unmodified scene (e.g., `Loading.unity`) and choose **"Don't Save"** when prompted so Unity releases its in-memory dirty scene buffer without overwriting disk YAML.
2. **If Already Saved Mid-Task (`TASK-14` or `TASK-15`)**: Close the affected scene in Unity Editor first, run the single-file checkout (`git checkout task-13-checkpoint -- Assets/Scenes/MainMenu.unity` or `git checkout task-14-checkpoint -- Assets/Scenes/Gameplay.unity`), and let Unity reload the restored scene cleanly.
3. **If Interrupted Mid-Move/Rename (`TASK-13`)**: Close `Bootstrap.unity`/`Loading.unity` without saving; restore **both** `.unity` and `.unity.meta` pairs together from `phase-3-checkpoint` (`git checkout phase-3-checkpoint -- Assets/Scenes/GameScene.unity Assets/Scenes/GameScene.unity.meta Assets/Scenes/Old/Gameplay.unity Assets/Scenes/Old/Gameplay.unity.meta`), delete any half-moved duplicate `Assets/Scenes/Old/OldMain.unity*` or `Assets/Scenes/Gameplay.unity*` so duplicate GUIDs (`f9310bb4...` / `8c9cfa26...`) never coexist, and run `Assets -> Refresh` in Unity Editor.

---

## 16. Test Matrix (`TEST-01` through `TEST-16`)

> **Mandatory Honesty Rule**: Zero runtime, EditMode, or PlayMode migration tests have been executed during this documentation-only task. Every test below (`TEST-01`–`TEST-16`, including all embedded subcases) is explicitly marked **`NOT RUN`**.

#### `TEST-01` — Cold Start (`Loading -> Bootstrap [Tap-to-Start] -> MainMenu`), Standalone Cloud Handshake (`DECISION-06 = B`), & Android Measurement Protocol
* **Current Status**: **NOT RUN**
* **Verification Type**: `PlayMode` + `Android Runtime`
* **Relevant Scenes and Modes**: `Loading.unity` (`Index 0`) -> `Bootstrap.unity` (`Index 1`, Tap-to-Start `DECISION-01 = A`) -> `MainMenu.unity` (`Index 2`)
* **Preconditions**: `EditorBuildSettings` has `[0: Loading, 1: Bootstrap, 2: MainMenu, 3: Gameplay]` (`OldMain.unity` excluded per `DECISION-07 = B`); clean cold launch.
* **Steps & Subcases**:
  * **Subcase `01A` (Cold-Boot `DDOL` Partition & Interactive `Bootstrap` Tap-to-Start — `DECISION-01 = A`, `DECISION-06 = B`)**: Launch from Build Index `0` -> inspect `DDOL` during `Loading.unity` -> arrive in `Bootstrap.unity`, verify `1` `EventSystem` + `1` `PersistentRoot` (`18` child services), and click/tap interactive Tap-to-Start -> arrive in `MainMenu.unity`.
  * **Subcase `01B` (Standalone `Firebase` / `GPGS` / `ProfileCloudSync` Readiness Across `Loading -> Bootstrap -> MainMenu` — `DECISION-06 = B`)**: Verify both (i) `FirebaseService` completing `CheckAndFixDependenciesAsync()` during `Loading.unity` *before* `Bootstrap.unity` loads `AnalyticsService` (`REV-CLOUD-01`), and (ii) `FirebaseService` + `PlayGamesService` + `ProfileCloudSyncService` resolving asynchronously *after* arriving on `MainMenu.unity`.
  * **Subcase `01C` (Android Device Cold-Start, SDK Milestone, & Memory Measurement Procedure — Zero Fabricated Targets)**:
    1. *Cold-Start Timing Procedure*: Run `adb shell am force-stop com.game.firebasedb && adb logcat -c`, then cold-start via `adb shell am start -W -n com.game.firebasedb/com.unity3d.player.UnityPlayerActivity`, recording OS `ThisTime`/`TotalTime`/`WaitTime` and `Time.realtimeSinceStartup` `[BootMetric]` logs at `M0_SubsystemRegistration`, `M1_LoadingFirstFrame`, `M2_BootstrapPersistentRootInitialized` (end of synchronous Pass 2 `InitializeService` for `18` services), and `M3_MainMenuInteractive`.
    2. *SDK Initialization Milestones*: Record non-blocking `realtimeSinceStartup` completion timestamps and callback frame durations for standalone `SDK_Firebase_Ready` (started on `Loading`), `SDK_GPGS_AuthResolved` (started on `Loading`), `SDK_CloudSync_InitialReconcile`, and `PersistentRoot`-owned `SDK_UMP_ConsentReady`, `SDK_MobileAds_Initialized`, and `SDK_IAP_Initialized` (started on `Bootstrap`).
    3. *Memory Measurement Procedure*: Record Unity allocator readings (`Profiler.GetTotalAllocatedMemoryLong()`, `Profiler.GetTotalReservedMemoryLong()`, `Profiler.GetMonoUsedSizeLong()`, `Texture.currentTextureMemory`) and OS PSS breakdown (`adb shell dumpsys meminfo com.game.firebasedb` -> `TOTAL PSS`, `Native Heap`, `Graphics`, `Dalvik/ART`) at `M1`–`M3` and post-`Gameplay` return.
    4. *Reported Device & Build Metadata*: Document exact device model, SoC, RAM, Android OS/API version, ABI (`arm64-v8a`), Scripting Backend (`IL2CPP`), Build Type (`Development` vs `Release`), Stripping Level, and Graphics API (`Vulkan` / `OpenGLES3`).
* **Expected Result**: `Loading.unity` loads `0` `PersistentRoot`/heavy-DB assets while spawning at most `1` each of `FirebaseService`, `PlayGamesService`, and `ProfileCloudSyncService`; `Bootstrap.unity` has `1` `EventSystem`, spawns `1` `PersistentRoot` (`18` core services), responds to Tap-to-Start, and deterministically upgrades `AnalyticsService` + replays `session_start` even if `FirebaseService` finished during `Loading.unity`.
* **Failure Conditions**: Missing `EventSystem` in `Bootstrap` (unresponsive Tap-to-Start); `AnalyticsService` stuck on `MockAnalyticsProvider` when `Firebase` finishes early (`REV-CLOUD-01`); duplicate `PersistentRoot` or duplicate Cloud singletons; console errors.
* **Pass Criteria**: Zero errors/exceptions; `1` `PersistentRoot` (`18` services) + `3` single-instance standalone Cloud `DDOL` roots; `01A`–`01C` verified.

#### `TEST-02` — Campaign Start (Direct Fade `DECISION-02 = A`) & Opening Cutscene Input Lock
* **Current Status**: **NOT RUN**
* **Verification Type**: `PlayMode`
* **Relevant Scenes and Modes**: `MainMenu.unity` -> `Gameplay.unity` (Campaign, direct `ScreenTransition` fade)
* **Preconditions**: `Level_001` unlocked on Campaign Map.
* **Steps**: Select Campaign Map tab -> tap `Level_001` node -> verify transition skips `Loading.unity` (`DECISION-02 = A`) -> hold swipe/key input immediately during `Opening` cutscene transition.
* **Expected Result**: Direct `0.3s` `ScreenTransition` fade loads `Gameplay.unity`; `GameplaySessionContext` consumes `CampaignLevel` once; `LevelLoader` spawns `Level_001`; `InGameHUD` opens; `BlindBoxPopup` is absent from `Gameplay.unity` (`DECISION-05 = B`); `CutsceneManager.PlayOpening()` keeps `GameInput` locked without 1-frame leak.
* **Failure Conditions**: Routes through `Loading.unity` unexpectedly; player moves during `PlayOpening()`; `InGameHUD` hidden; NREs.
* **Pass Criteria**: Direct fade + uninterrupted opening cutscene; player moves normally afterward.

#### `TEST-03` — Event Stage Start (Isolated Climb Stage)
* **Current Status**: **NOT RUN**
* **Verification Type**: `PlayMode`
* **Relevant Scenes and Modes**: `MainMenu.unity` (`EventDetailPopupUI`) -> `Gameplay.unity` (EventStage)
* **Preconditions**: Active event in `EventDatabase_Main`.
* **Steps**: Open `Event` tab -> open Event Detail popup -> click Climb Stage CTA -> complete or fail stage.
* **Expected Result**: Direct fade loads exact stage `LevelData` (`LevelFlowController.IsEventLevelRunActive == true`); Campaign stage unlock flags remain untouched.
* **Failure Conditions**: Opens Campaign level instead of Event stage; Campaign progression mutates wrongly; expired Event allowed to launch.
* **Pass Criteria**: Isolated Event stage runs & settles via `EventService`; Campaign save state unchanged.

#### `TEST-04` — Maze Runner Start (Runner Tab & Event Banner CTA)
* **Current Status**: **NOT RUN**
* **Verification Type**: `PlayMode`
* **Relevant Scenes and Modes**: `MainMenu.unity` (`RunnerUI` & `EventDetailPopupUI`) -> `Gameplay.unity` (Maze Runner)
* **Preconditions**: `RunnerModeConfig` configured on `MazeRunnerService`.
* **Steps**: Launch Runner from Menu Runner tab; separately return and launch Runner from Event CTA (`EventBannerActionType.StartRunnerMode`).
* **Expected Result**: Both paths enter `Gameplay.unity` via direct fade, stitch lookahead rooms via `RuntimeTilemapMerger`, open `InGameHUD`, and display `ROOM #`.
* **Failure Conditions**: `LevelLoader` loads `initialLevelData` behind Runner; missing tilemaps; console errors.
* **Pass Criteria**: Procedural rooms stitch seamlessly; player plays normally from Room 1 onward.

#### `TEST-05` — In-Scene Restart Across All 3 Modes & Settlement Clearing
* **Current Status**: **NOT RUN**
* **Verification Type**: `PlayMode`
* **Relevant Scenes and Modes**: `Gameplay.unity` (Campaign, EventStage, MazeRunner)
* **Preconditions**: Active run in each mode (including cleared Event Final Stage before Replay).
* **Steps**: Clear Event final stage (generating `CompletionBonusGranted`) -> click **Restart** -> immediately open Pause -> click **Quit**. Also test Campaign & Runner **Restart**.
* **Expected Result**: Restart resets layout/rooms **without reloading `Gameplay.unity`**; `LastEventStageSettlement` is cleared so Pause -> Quit after Restart does **not** re-show the completion bonus popup (`CRIT-06`).
* **Failure Conditions**: Reloads `Gameplay.unity` unnecessarily; shows stale bonus popup on subsequent Quit; singleton counts change.
* **Pass Criteria**: Scene stays `Gameplay.unity`; `PersistentRoot` count = `1`; stale settlement zeroed.

#### `TEST-06` — Campaign Next-Level In-Scene Transition & Final-Level Return
* **Current Status**: **NOT RUN**
* **Verification Type**: `PlayMode`
* **Relevant Scenes and Modes**: `Gameplay.unity` -> `Gameplay.unity` (Next Level) & -> `MainMenu.unity` (After Last Level)
* **Preconditions**: Playing `Level_001` (mid-campaign) and `Level_020` (final campaign level).
* **Steps**: Win `Level_001` -> click `Next` on `ResultPanelUI`; separately win `Level_020` -> click `Next`/`Map`.
* **Expected Result**: `Level_001 -> Level_002` swaps `LevelRoot` prefab in-scene cleanly; `Level_020` completion returns via direct `SceneLoader` fade (`DECISION-02 = A`) to `MainMenu.unity` (`Map` tab).
* **Failure Conditions**: Unnecessary scene reload between campaign levels; crash on `GetNextLevel == null`.
* **Pass Criteria**: Mid-campaign stays in-scene; final level returns cleanly to `MainMenu (Map)`.

#### `TEST-07` — Event Next-Stage In-Scene Transition
* **Current Status**: **NOT RUN**
* **Verification Type**: `PlayMode`
* **Relevant Scenes and Modes**: `Gameplay.unity` (EventStage `i` -> `i + 1`)
* **Preconditions**: Multi-stage Event at `stageIndex = 0` (`HasNextEventLevel == true`).
* **Steps**: Reach Goal on stage `0` -> click `Next` on `ResultPanelUI`.
* **Expected Result**: `StartEventLevel(activeEventDefinition, 1)` executes **in-scene**, preserving `activeEventDefinition` & returning `HasNextEventLevel` state accurately.
* **Failure Conditions**: Drops `activeEventDefinition` or exits to `MainMenu` prematurely.
* **Pass Criteria**: Stage `1` plays cleanly in same `Gameplay.unity` instance.

#### `TEST-08` — Event Final-Stage Completion & Reward Popup
* **Current Status**: **NOT RUN**
* **Verification Type**: `PlayMode`
* **Relevant Scenes and Modes**: `Gameplay.unity` -> `MainMenu.unity` (`EventDetailPopupUI` + `CoinUI`)
* **Preconditions**: Playing final stage (`!HasNextEventLevel`) of an uncompleted Event.
* **Steps**: Complete final stage -> click `Continue`/`Map` on `ResultPanelUI`.
* **Expected Result**: Atomic bonus committed once in `Gameplay.unity`; direct fade transitions to `MainMenu.unity`, opens `Event` tab + pushes `EventDetailPopupUI`, and shows `CoinUI.TryShowRewardPopup(bonus, alreadyGrantedBase: true)` **exactly once**.
* **Failure Conditions**: Bonus missing, double-granted to wallet, or lost across scene unload.
* **Pass Criteria**: Profile wallet delta = 1x bonus; popup displays once cleanly.

#### `TEST-09` — Return From Maze Runner to Originating Destination
* **Current Status**: **NOT RUN**
* **Verification Type**: `PlayMode`
* **Relevant Scenes and Modes**: `Gameplay.unity` (Runner Death Result & Quit) -> `MainMenu.unity` (`Runner` vs `EventDetail`)
* **Preconditions**: Two runs: (a) started from Runner tab; (b) started from Event Detail Runner CTA (also test simulated Event expiry mid-run).
* **Steps**: Die and reach `ResultPanelUI` -> click `Map` button (`OnReturnToMap`). Repeat with active Event expired before returning.
* **Expected Result**: Run (a) opens `MainMenu.unity` on `Runner` tab; Run (b) opens `EventDetailPopupUI`; expired Run (b) degrades cleanly to `UIPanelType.Event` screen (`CRIT-04`, `CRIT-07`).
* **Failure Conditions**: Both wrongly open `Map` tab; expired Event throws NRE in `EventDetailPopupUI`.
* **Pass Criteria**: Exact originating destination restored cleanly in all 3 cases.

#### `TEST-10` — Quit / Abandon Active Run (`Pause -> Quit`) Without Settlement
* **Current Status**: **NOT RUN**
* **Verification Type**: `PlayMode`
* **Relevant Scenes and Modes**: `Gameplay.unity` (Campaign, Event, & active MazeRunner `ClearedRooms > 0`) -> `MainMenu.unity`
* **Preconditions**: Mid-run before death/completion; record profile Coins/EXP/RunnerBest beforehand.
* **Steps**: Open Pause (`PauseMenuUI`) -> inspect Runner pause title (`CRIT-10`) -> click `Quit` -> check `MainMenu` & `ProfileData`.
* **Expected Result**: Runner calls `AbortActiveRunWithoutSettlement()`; `ActiveSession == null`; `IsRunActive == false`; Coins/EXP/BestRunnerRooms gain **0** settlement rewards; loadout unlocks; `Time.timeScale == 1f` on Menu.
* **Failure Conditions**: `Time.timeScale` remains `0`; Runner stays active or awards completion rewards; stale title on `PauseMenuUI`.
* **Pass Criteria**: Zero unearned rewards; loadout unlocked; interactive Menu at `Time.timeScale == 1f`.

#### `TEST-11` — Repeated Scene Transitions (`10x` Direct-Fade Loop, Standalone Cloud Stability, & Raycast Blocking)
* **Current Status**: **NOT RUN**
* **Verification Type**: `PlayMode`
* **Relevant Scenes and Modes**: `MainMenu.unity` <-> `Gameplay.unity` (10 consecutive cycles, `DECISION-02 = A`, `DECISION-06 = B`)
* **Preconditions**: `MainMenu` -> Campaign/Runner launch -> Quit back to Menu repeated 10 times; attempt double-click during `FadeIn`.
* **Steps**: Execute 10 full round-trips; measure `PersistentRoot`, standalone Cloud `DDOL`, Camera, `EventSystem`, and `AudioListener` counts after cycle 1, 5, 10.
* **Expected Result**: Constant counts across all 10 cycles: `1` `PersistentRoot` (`18` child services), `1` `FirebaseService`, `1` `PlayGamesService`, `1` `ProfileCloudSyncService`, `1` `Camera`, `1` `EventSystem`, `1` `AudioListener`; `0` DOTween/Console errors; raycasts remain blocked until `FadeIn` finishes (`alpha <= 0.001f`).
* **Failure Conditions**: Duplicate cameras/listeners/roots/Cloud SDK objects; leaked pooled GOs; blind clicks pass through fading overlay.
* **Pass Criteria**: All 10 loops clean with constant `DDOL` & scene hygiene invariants.

#### `TEST-12` — `PersistentRoot` 6-Callback Lifecycle (`18` Services), Acyclic `IAP`/`Shop` Init, & Standalone Cloud Disjoint Ownership (`DECISION-06 = B`)
* **Current Status**: **NOT RUN**
* **Verification Type**: `EditMode` + `PlayMode`
* **Relevant Scenes and Modes**: `Bootstrap.unity` / `PersistentRoot.prefab` & Standalone Cloud Test Harness (`§7.1–§7.4`)
* **Preconditions**: Authoritative `PersistentRoot` active (`18` child services across `4` containers) + standalone `FirebaseService`/`PlayGamesService`/`ProfileCloudSyncService` + instrumented callback/listener/SDK counters.
* **Steps & Subcases**:
  * **Subcase `12A` (Duplicate `PersistentRoot` Suppression & Formal 6-Callback Listener / Reactivation Verification — `V2.1-CRITICAL-03`, `V2.2-HIGH-01`)**:
    1. Assert `PersistentRoot.prefab` has `4` inactive child containers (`18` services) and **`0`** Cloud components (`DECISION-06 = B`).
    2. Assert immediately after authoritative Pass 2 `InitializeService()` that every listener-bearing `PersistentRoot` service (`MusicManager`, `ShopManager`, `GoogleMobileAdsRewardedService`, `GoogleMobileAdsInterstitialService`, `AnalyticsEventObserver`) has `IsInitialized == true` and `isSubscribed == true` (`1x` listener count).
    3. Toggle `SetActive(false) -> SetActive(true)` on child containers (`OnDisable -> OnEnable` reactivation) and assert `0` duplicate event subscriptions (`1x` listener count preserved), `0` SDK re-initializations, and `EnsureAdPreloadedIfEligible()` fires only when `currentAd == null && !loading`.
    4. Instantiate a second `PersistentRoot.prefab`, advance 2 frames through `Destroy(duplicate)`, and inspect duplicate child `Awake`/`OnEnable`/SDK/`LoadAd()`/subscription counters and all `18` live `PersistentRoot` child `Instance` references.
  * **Subcase `12B` (`ShopManager` / `IAPManager` Acyclic Initialization & Pending Purchase Replay — `V2.1-CRITICAL-02`)**: Configure `MockIAPService` to replay an unconfirmed real-money purchase (`remove_ads` + bundle) synchronously **inside `IAPManager.InitializeService()`** *before* `ShopManager.InitializeService()` executes; then invoke `ShopManager.InitializeService()` followed by a second idempotent `InitializeService()` call on both.
  * **Subcase `12C` (Standalone Cloud Disjoint Ownership, Bidirectional `AnalyticsService` Handshake, & Post-Merge Reloads — `DECISION-06 = B`, `REV-CLOUD-01`–`03`)**:
    1. Verify `PersistentRoot` never initializes or duplicates `FirebaseService`, `PlayGamesService`, or `ProfileCloudSyncService`, and manually spawning a duplicate standalone `FirebaseService`/`PlayGamesService`/`ProfileCloudSyncService` destroys the duplicate `GameObject` without clearing the live `Instance`.
    2. Test **both** cold-boot orders: (i) `FirebaseService` reaches `Status.Ready` *before* `AnalyticsService.InitializeService()` runs (`Loading.unity` simulation) -> verify `AnalyticsService` upgrades to `FirebaseAnalyticsProvider` and replays `session_start`; (ii) `FirebaseService` reaches `Status.Ready` *after* `AnalyticsService.InitializeService()` -> verify identical single replay.
    3. Simulate late `ProfileCloudSyncService.ReconcileAndSyncAsync` merging remote cosmetics, Remove-Ads IAP, and shop purchases *after* `PersistentRoot` initialized -> verify `EconomyManager`, `ProgressionManager`, `CosmeticService`, `IAPManager`, and `ShopManager` all reload merged state immediately.
* **Expected Result**:
  * `12A`: `18` `PersistentRoot` services hold `1x` listeners after init and reactivation; duplicate `PersistentRoot` triggers **0** child callbacks/loads/subscriptions and leaves all `18` live `Instance` refs intact.
  * `12B`: `IAPManager` fulfills replayed store orders via injected `ShopDatabase` with **0** `ShopManager.Instance` calls; repeat `InitializeService()` is a strict no-op.
  * `12C`: Zero double-init between `PersistentRoot` and standalone Cloud spawners; bidirectional `Firebase` <-> `AnalyticsService` handshake and post-merge reloads succeed in all arrival orders.
* **Failure Conditions**: Cloud scripts found inside `PersistentRoot.prefab`; `AnalyticsService` misses early `Firebase` readiness; post-merge leaves `Cosmetic`/`Shop`/`IAP` stale; duplicate root triggers child side effects.
* **Pass Criteria**: Subcases `12A`, `12B`, and `12C` pass `100%` with all `18` `PersistentRoot` + `3` standalone Cloud singletons intact.

#### `TEST-13` — Persistent Observer Lifecycle & Zero Stale Scene References
* **Current Status**: **NOT RUN**
* **Verification Type**: `EditMode` + `PlayMode`
* **Relevant Scenes and Modes**: `Gameplay.unity` (Session 1 -> Unload -> Session 2)
* **Preconditions**: Mock `IAnalyticsProvider` on `AnalyticsService` & `GoogleMobileAdsInterstitialService` observing `LevelEvents`.
* **Steps**: Complete level in Session 1 -> return to `MainMenu` -> re-enter `Gameplay` -> complete/fail level in Session 2.
* **Expected Result**: `AnalyticsEventObserver` & `GoogleMobileAdsInterstitialService` receive `LevelEvents` and increment analytics/interstitial counters cleanly on **both** Session 1 and Session 2 (`ISS-03` resolved).
* **Failure Conditions**: Events stop firing on Session 2 due to destroyed `LevelFlowController`.
* **Pass Criteria**: Identical telemetry & cadence tracking across Session 1 and Session 2.

#### `TEST-14` — Audio Continuity (`SoundManager` SFX + `MusicManager` Crossfade)
* **Current Status**: **NOT RUN**
* **Verification Type**: `PlayMode`
* **Relevant Scenes and Modes**: `Loading.unity` -> `Bootstrap.unity` -> `MainMenu.unity` -> `Gameplay.unity` -> `MainMenu.unity`
* **Preconditions**: `PersistentRoot.prefab` configured with `SoundConfig.asset` and `sceneMusicEntries` for `Bootstrap`, `MainMenu`, `Gameplay`.
* **Steps**: Traverse all 4 scenes triggering button SFX and checking active `musicSource.clip`.
* **Expected Result**: Button SFX plays cleanly in `Bootstrap`, `MainMenu`, and `Gameplay` (`SoundManager.Instance.Config != null`); `MusicManager` crossfades scene-appropriate clips smoothly across all transitions (`ISS-04` resolved).
* **Failure Conditions**: Empty `sceneMusicEntries`; silent button clicks in `Bootstrap`; missing `SoundConfig`.
* **Pass Criteria**: Continuous configured SFX & BGM across full 4-scene tour.

#### `TEST-15` — Validation Rejection, Superseded Fade, Destination & Intermediate Watchdog Timeouts, & Aborted-Startup Suppression (`V2.2-CRITICAL-01`, `V2.2-CRITICAL-02`)
* **Current Status**: **NOT RUN**
* **Verification Type**: `EditMode` + `PlayMode`
* **Relevant Scenes and Modes**: `SceneLoader` (9-State `SceneTransitionState` FSM) / `LoadingScreen` / `GameplaySessionContext` / `Gameplay.unity` (`LevelFlowController` configured with `autoStartLevel = true` and `levelData != null`)
* **Preconditions**: Testable `ISceneLoadBackend` adapter on `SceneLoader` capable of holding synthetic intermediate (`Loading.unity`) and destination (`Gameplay.unity`) `AsyncOperation` completions past `15.0s` unscaled time independently.
* **Steps & Subcases**:
  * **Subcase `15A` (Pre-Flight Validation Failure)**: Invoke `SceneLoader.TransitionTo("NonExistentScene")` and `TrySetCampaignLevel` with null `LayoutPrefab`.
  * **Subcase `15B` (Superseded Fade Token)**: Interrupt `ScreenTransition.FadeOut` mid-tween with a competing fade call during transition startup.
  * **Subcase `15C` (Destination Watchdog Timeout & Concurrent Transition Blocking)**: Initiate direct `TransitionTo(SceneNames.Gameplay)`, stall `LoadingDestination` past `15.0s` (`LoadingDestination -> TimedOutDestinationPendingCompletion`), and invoke a competing `TransitionTo(SceneNames.MainMenu)` while the stalled operation is still incomplete (`!isDone`).
  * **Subcase `15D` (Destination Late Completion & Latched-Abort Zero-Gameplay-Startup Proof — `V2.2-CRITICAL-02`)**: Following `15C` targeting `Gameplay.unity` (with `LevelFlowController.autoStartLevel == true` and `levelData != null`), test both branches when `sceneLoaded(Gameplay)` fires late at `t = 20.0s` (immediately followed in the same frame by Unity invoking `Start()`):
    1. *Unaborted Branch*: No abort was latched during `15C` -> verify normal late gameplay startup.
    2. *Aborted Branch*: Latch `SceneLoader.RequestAbortTimedOutTransition(SceneNames.MainMenu)` during `15C` -> complete the stalled `Gameplay` load at `t = 20.0s` -> inspect same-frame `Start()` execution across `LevelFlowController`, `LevelLoader`, `InGameHUD`, `CutsceneManager`, `MazeRunnerService`, `ProgressionManager`, `RewardService`, `LevelEvents`, and `GameInput` -> advance through the automatic redirect into `MainMenu.unity` -> finally launch a fresh normal Campaign run from `MainMenu.unity`.
  * **Subcase `15E` (Intermediate `Loading.unity` Timeout, Late Continuation into `LoadingDestination`, & Independent Watchdog #2 — `V2.2-CRITICAL-01`)**: Initiate two-hop `TransitionTo(SceneNames.Gameplay, useLoadingScene: true)`, stall Operation #1 (`LoadSceneAsync("Loading")`) past `15.0s` (`LoadingIntermediate -> TimedOutIntermediatePendingCompletion`), confirm concurrent `TransitionTo` is rejected (`BlockedByUnresolvedOperation`), then complete Operation #1 late at `t = 18.0s` (`sceneLoaded("Loading")`):
    1. Verify `SceneLoader` does **not** enter `Arriving`, transitions `TimedOutIntermediatePendingCompletion -> LoadingDestination(Gameplay)` with preserved `TransitionGenerationId` and `OperationStepIndex = 2`, tracks Operation #2 from `LoadingScreen`, and starts a fresh `15.0s` Watchdog #2 from `t = 18.0s` (verifying both Operation #2 completing at `t = 26.0s` without false timeout AND Operation #2 stalling past `t = 33.0s` into `TimedOutDestinationPendingCompletion`).
    2. Repeat with `RequestAbortTimedOutTransition(SceneNames.MainMenu)` latched during `TimedOutIntermediatePendingCompletion`, verifying late `sceneLoaded("Loading")` redirects Operation #2 straight to `MainMenu` without ever loading `Gameplay`.
* **Expected Result**:
  * `15A` & `15B`: `15A` returns `Validating -> Idle` with `0` engine ops; `15B` snaps `InstantCover()` on `Superseded` token and proceeds without hanging.
  * `15C`: Enters `TimedOutDestinationPendingCompletion`, logs timeout **without** claiming cancellation, forces `allowSceneActivation = true`, unfreezes current UI, retains `TrackedAsyncOperation`, and rejects concurrent `TransitionTo` with `BlockedByUnresolvedOperation`.
  * `15D` *(Aborted Branch — Explicit Zero-Startup Assertions)*: `IsStartupSuppressedByAbortedTransition == true` is observed **before** `LevelFlowController.Start()` and `InGameHUD.Start()` execute; `PendingLaunch` is **not** consumed into a run; `LevelFlowController.CurrentState == LevelState.Idle` (even with `autoStartLevel == true`); `LevelLoader` instantiates **`0`** `LevelRoot`s; `InGameHUD` remains inactive (`0` power slots spawned, `0` gameplay subscriptions); `CutsceneManager.IsSequenceRunning == false` (`0` directors played); `MazeRunnerService.IsRunActive == false`; `0` `LevelEvents.OnLevelStarted` or reward settlements fire; `ProgressionManager` loadout stays unlocked; `GameInput` stays disabled under opaque `ScreenTransition` (`alpha == 1f`) throughout the aborted frame; deterministic redirect loads `MainMenu.unity` and resets `IsStartupSuppressedByAbortedTransition == false`, after which the subsequent normal Campaign launch starts `100%` normally.
  * `15E`: Late `sceneLoaded("Loading")` transitions `TimedOutIntermediatePendingCompletion -> LoadingDestination` (never `Arriving`), tracks Operation #2 under the same `TransitionGenerationId` (`Step = 2`), enforces an independent `15.0s` Watchdog #2 on Operation #2, and honors intermediate aborts by routing Operation #2 directly to `MainMenu`.
* **Failure Conditions**: Late `sceneLoaded("Loading")` enters `Arriving` or leaves Operation #2 untracked; `LevelFlowController.Start()`, `InGameHUD`, `CutsceneManager`, or `GameInput` activates on an aborted late `Gameplay` arrival; `IsStartupSuppressedByAbortedTransition` remains stuck `true` after returning to `MainMenu`.
* **Pass Criteria**: Subcases `15A`–`15E` pass `100%` and return deterministically to `SceneTransitionState.Idle`.

#### `TEST-16` — Editor Direct-Play (`DECISION-04 = A`), Consecutive Domain-Reload-Disabled Sessions (`DECISION-06 = B`), & `33`-File EditMode Suite
* **Current Status**: **NOT RUN**
* **Verification Type**: `EditMode` + `Editor PlayMode`
* **Relevant Scenes and Modes**: Direct Play from `MainMenu.unity` & `Gameplay.unity` + `Enter Play Mode Options (Reload Domain = Disabled)` + all `33` files in `Assets/Scripts/Editor/Tests/`
* **Preconditions**: `Assets/Prefabs/Manager/PersistentRoot.prefab` authored outside `Assets/Resources/`.
* **Steps & Subcases**:
  * **Subcase `16A` (Direct-Play Bootstrap — `DECISION-04 = A`)**: Press Play directly inside `MainMenu.unity` and directly inside `Gameplay.unity` with Domain Reload enabled.
  * **Subcase `16B` (Consecutive Direct-Play Sessions With Domain Reload Disabled — `DECISION-06 = B`)**: Enable `Project Settings -> Editor -> Enter Play Mode Options` with **`Reload Domain = OFF`** and `Reload Scene = ON`; run **3 consecutive Play -> Stop sessions** without recompiling: (1) Play `MainMenu.unity` -> start Campaign -> Stop; (2) Play `Gameplay.unity` directly -> Pause/Restart -> Stop; (3) Play `Loading.unity` -> `Bootstrap` -> `MainMenu` -> Stop.
  * **Subcase `16C` (Existing `33`-File EditMode Regression Suite)**: Execute `unity command run_tests --mode editor` twice consecutively (`EconomyTestHarnessBase`, `AllUIPanelsFunctionalTests`, `AdsPolicyTests`, `CloudSyncTests`, `MazeRunnerTests`, etc.).
* **Expected Result**:
  * `16A`: `#if UNITY_EDITOR` hook instantiates `PersistentRoot.prefab` (`18` services) cleanly in `MainMenu`/`Gameplay` alongside the `3` standalone Cloud `DDOL` singletons (`0` `Resources` prefab copies) and stays no-op on `Loading`/`Bootstrap`.
  * `16B`: `[SubsystemRegistration]` resets `PersistentRoot.Instance`, all `18` `PersistentRoot` child `Instance` refs, **all `3` standalone Cloud `DDOL` `Instance` refs (`FirebaseService`, `PlayGamesService`, `ProfileCloudSyncService` per `REV-CLOUD-02`)**, `SceneLoader.State` (`Idle`), `GameplaySessionContext`, `LevelEvents`, `ObjectPoolManager`, `RewardService`, `MissionService`, `AchievementService`, `EventService`, `GoogleMobileAdsController`, and `MusicManager` before each session (`1` `PersistentRoot` + `1` each of `3` Cloud `DDOL` roots per session, `0` stale delegates, `0` errors).
  * `16C`: `100%` of all `33` existing EditMode test files pass on both consecutive runs.
* **Failure Conditions**: Missing services in Direct-Play; second/third Play session with Domain Reload disabled leaks `FirebaseService.Instance`, duplicate Cloud roots, suppression latch, or duplicate `LevelEvents` subscribers; any existing EditMode test regression.
* **Pass Criteria**: Subcases `16A`, `16B`, and `16C` pass `100%` with zero console errors.

---

## 17. Acceptance Criteria

Migration is accepted **only when all criteria below are satisfied**:
1. Build Settings (`ProjectSettings/EditorBuildSettings.asset`) contains strictly `[0: Loading.unity, 1: Bootstrap.unity, 2: MainMenu.unity, 3: Gameplay.unity]`, while `Assets/Scenes/Old/OldMain.unity` and `Assets/_Recovery/*.unity` remain **permanently retained** on disk and **excluded** from Build Settings (`DECISION-07 = B`).
2. `PersistentRoot.prefab` resides at `Assets/Prefabs/Manager/PersistentRoot.prefab` (`0` runtime `Resources` copies, `#if UNITY_EDITOR` Direct-Play active on `MainMenu`/`Gameplay` per `DECISION-04 = A`), serializes all **`4` child containers inactive (`m_IsActive: 0`)** hosting **`18` acyclic core services** obeying the formal 6-callback contract (`§7.2.1`), and contains **`0`** Cloud/Identity components (`DECISION-06 = B`).
3. `FirebaseService`, `PlayGamesService`, and `ProfileCloudSyncService` operate exclusively as hardened standalone `[RuntimeInitializeOnLoadMethod]` `DDOL` singletons (`DECISION-06 = B`, `§7.4`) with `[SubsystemRegistration]` resets, `0` double-initialization, deterministic bidirectional `AnalyticsService` replay regardless of `Loading`/`Bootstrap` completion order, and complete post-merge profile reloads.
4. `SceneLoader`'s 9-state FSM (`§8.2`) routes `MainMenu <-> Gameplay` via direct `ScreenTransition` fades (`useLoadingScene: false` per `DECISION-02 = A`), separates intermediate (`TimedOutIntermediatePendingCompletion -> LoadingDestination` with independent Watchdog #2) from destination (`TimedOutDestinationPendingCompletion -> Arriving`) timeouts, blocks concurrent transitions while any engine `AsyncOperation` is unresolved, and suppresses `100%` of `Gameplay` startup side effects (`IsStartupSuppressedByAbortedTransition`) on latched late aborts.
5. Every scene satisfies `§10` ownership (`Bootstrap.unity` has `1` `EventSystem` + Tap-to-Start per `DECISION-01 = A`; `Gameplay.unity` has `BlindBoxPopup` deleted and `5` `UIManager` mappings per `DECISION-05 = B`; Project Owner performed all `TASK-13`–`TASK-16` scene/UI edits per `DECISION-03 = A`; `0` Missing Scripts exist across all scenes **including `OldMain.unity`**; `0` unrelated owner edits lost relative to `pre-scene-split-baseline`).
6. `TEST-01` through `TEST-16` and all `33` pre-existing EditMode test files execute with **100% `PASS`** and **0 errors/exceptions** in Unity Console, `graphify-out/` is synchronized via `graphify update . --force` (`AGENTS.md §1.6`), and any script deletion in `TASK-18` is proven `0`-referenced across all of `Assets/` and approved via separate **`Gate D`**.

---

## 18. Owner Approval Gates & Authoritative Decisions (`DECISION-01`–`DECISION-07` Locked)

### 18.1 Mandatory Phase Gates

| Gate | Current Status | Trigger Point | Required Owner Authorization / Action |
| :--- | :---: | :--- | :--- |
| **`Gate A`** | **DECISIONS APPROVED — PENDING `TASK-00` CHECKPOINT** | Prior to `TASK-01` | `DECISION-01`–`DECISION-07` are locked below; **Project Owner must commit/tag `pre-scene-split-baseline` (`TASK-00`) and give explicit start command** before `TASK-01` begins. |
| **`Gate B`** | **PENDING** | Prior to `TASK-09` (`PersistentRoot.prefab`) | Approve authoring `Assets/Prefabs/Manager/PersistentRoot.prefab` (`4` inactive child containers, `18` core services, `0` Cloud services). |
| **`Gate C`** | **PENDING** | Prior to Phase 4–5 (`TASK-13`–`TASK-16`) | **Project Owner personally executes** Unity Editor scene/UI & Build Settings checklists (`DECISION-03 = A`, `AGENTS.md §1.1`). |
| **`Gate D`** | **PENDING** | Post-`TASK-17` (`TEST-01`–`TEST-16` `100% PASS`) | **Separate explicit destructive confirmation** required before `TASK-18` may delete any legacy wrapper script proven to have `0` GUID/code references across `Assets/` (`OldMain.unity` & `_Recovery` are **never** deleted per `DECISION-07 = B`). |

### 18.2 Authoritative Project Owner Decisions (`APPROVED`)

| Decision ID | Status | Topic | Approved Choice & Binding Architectural Rule | Affected Tasks, Tests, & Criteria |
| :--- | :---: | :--- | :--- | :--- |
| **`DECISION-01`** | **APPROVED (`A`)** | **`Bootstrap.unity` Interactive Title Screen** | **A — Interactive Tap-to-Start Screen**: Retain Tap-to-Start in `Bootstrap.unity`; add mandatory `EventSystem` (`EventSystem` + `InputSystemUIInputModule`) in `TASK-13`. | `TASK-10`, `TASK-13` \| `TEST-01` (`01A`) \| `§17 #5` |
| **`DECISION-02`** | **APPROVED (`A`)** | **`MainMenu <-> Gameplay` Transition Visual Style** | **A — Direct Async `ScreenTransition` Fade**: `MainMenu <-> Gameplay` calls `TransitionTo(..., useLoadingScene: false, fadeDuration: 0.3f)`. (`Loading.unity` used on cold boot; two-hop FSM retained & tested in `TEST-15E`.) | `TASK-01`, `TASK-11`, `TASK-12` \| `TEST-02`–`04`, `06`, `08`–`11`, `15` \| `§17 #4` |
| **`DECISION-03`** | **APPROVED (`A`)** | **Phase 4–5 Scene & UI Editing Workflow** | **A — Project Owner Performs Unity Editor Scene/UI Edits**: Strict `AGENTS.md §1.1` split; Agent modifies C# only (`TASK-01`–`08`, `10`–`12`, `17`); Owner performs `TASK-13`–`16` in Unity Editor. | `TASK-09` (`Gate B`), `TASK-13`–`16` (`Gate C`) \| `TEST-01`–`16` \| `§17 #5` |
| **`DECISION-04`** | **APPROVED (`A`)** | **Editor Direct-Play Auto-Bootstrap** | **A — Enable `#if UNITY_EDITOR` `AssetDatabase` Direct-Play**: Spawns `Assets/Prefabs/Manager/PersistentRoot.prefab` when starting Play directly in `MainMenu` or `Gameplay` (`0` `Resources` copies). | `TASK-06`, `TASK-09` \| `TEST-16` (`16A`, `16B`) \| `§17 #2` |
| **`DECISION-05`** | **APPROVED (`B`)** | **`BlindBoxPopup` Inside `Gameplay.unity`** | **B — Remove `BlindBoxPopup` From `Gameplay.unity`**: Owner deletes `BlindBoxPopup` (`GO 8100000`) from `Gameplay.unity` and omits `BlindBox` from Gameplay `UIManager` (`5` mappings) in `TASK-15`. `BlindBoxPopup` stays Menu-only in `MainMenu.unity`. | `TASK-10`, `TASK-14`, `TASK-15` \| `TEST-02`, `TEST-16C` \| `§17 #5` |
| **`DECISION-06`** | **APPROVED (`B`)** | **Cloud & Identity SDK Lifecycle Ownership** | **B — Keep Standalone Cloud/Identity `DDOL` Auto-Spawners Outside `PersistentRoot`**: Exclude `FirebaseService`, `PlayGamesService`, and `ProfileCloudSyncService` from `PersistentRoot.prefab` (`18` services in `4` containers); harden standalone `DDOL` spawners, `[SubsystemRegistration]` resets, bidirectional `AnalyticsService` handshake, and post-merge reloads in `TASK-07` (`§7.4`). | `TASK-06`, `TASK-07`, `TASK-09`, `TASK-13`–`15` \| `TEST-01` (`01A–C`), `TEST-11`, `TEST-12` (`12A`, `12C`), `TEST-16B` \| `§17 #2, #3` |
| **`DECISION-07`** | **APPROVED (`B`)** | **Backup Scene Retention & Wrapper Script Cleanup** | **B — Retain `OldMain.unity` Permanently; Delete Only Unreferenced Wrapper Scripts Post-`Gate D`**: Permanently keep `Assets/Scenes/Old/OldMain.unity` & `Assets/_Recovery/*` excluded from Build Settings; keep `GameSession`, `GameDataManager`, `GameManager` as inert `[Obsolete]` stubs while `OldMain.unity`/`_Recovery` reference their GUIDs; delete only `0`-reference scripts after `TASK-17` `PASS` + **separate `Gate D` approval**. | `TASK-05`, `TASK-13`, `TASK-16`, `TASK-18` (`Gate D`) \| `TEST-01`, `TEST-16`, `TASK-18` GUID Audit \| `§17 #1, #5, #6` |

### 18.3 Remaining Pre-Flight Owner Checklist (`Gate A` -> `TASK-00`)
- [x] Authoritative choices recorded for **`DECISION-01` through `DECISION-07`** (`A, A, A, A, B, B, B`).
- [ ] **Owner Action (`TASK-00`)**: Commit or branch the `71` uncommitted working-tree entries and tag `pre-scene-split-baseline` so `git status --porcelain` is clean.
- [ ] **Owner Action (`Gate A` Go-Ahead)**: Explicitly instruct Agent to start Phase 1 (`TASK-01`–`TASK-04`). *(Separate approvals remain mandatory at `Gate B`, `Gate C`, and `Gate D`.)*

---

## 19. Explicitly Deferred Work

Consistent with architectural boundaries and owner scope limits, the following items are **explicitly deferred** beyond this migration:
1. Migrating to `com.unity.addressables` or splitting `Assets/Scripts/` into multiple `.asmdef` assemblies.
2. Introducing IoC / dependency-injection containers (Zenject / VContainer / Reflex) or an additive `Service.unity` runtime scene.
3. Splitting individual Campaign levels into separate Unity scenes.
4. Refactoring the internal puzzle/economy/save logic inside `LevelFlowController` (`1,091` LOC) or `SaveManager` HMAC schema.
5. Replacing AdMob public test Ad Unit IDs with production store IDs or implementing OS push notifications (`SettingUI`).
