using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

[Serializable]
public struct PlayGamesLeaderboardEntry
{
    public string userId;
    public string displayName;
    public long score;
    public int rank;
    public Sprite avatarSprite;
    public Texture2D avatarTexture;
    public bool isLocalPlayer;
}

/// <summary>
/// Game-facing Google Play Games service abstraction.
/// Handles player account sign-in, Saved Games cloud storage, achievements, and leaderboards.
/// </summary>
public interface IPlayGamesService
{
    bool IsSupported { get; }
    bool IsAuthenticated { get; }
    string PlayerId { get; }
    string DisplayName { get; }
    ICloudSaveProvider CloudSave { get; }

    event Action<bool> OnAuthenticationChanged;

    Task<AuthResult> SignInAsync(bool interactive = true);
    Task<bool> TryUnlockAchievementAsync(string internalAchievementId);
    Task<bool> TryReportRunnerRecordAsync(RunnerModeKind mode, int scoreValue);
    Task<bool> TryReportLeaderboardScoreAsync(string leaderboardKey, long scoreValue);
    Task<IReadOnlyList<PlayGamesLeaderboardEntry>> LoadLeaderboardEntriesAsync(string leaderboardKey, int maxCount = 20);
    void ShowAchievementsUI();
    void ShowLeaderboardsUI(string leaderboardKey = null);
}
