using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Profiling;

/// <summary>
/// Captures non-blocking cold-start and SDK readiness milestones with allocator telemetry
/// for Android runtime verification and EditMode/PlayMode diagnostics (<c>TEST-01C</c>).
/// </summary>
public static class BootMetricsRecorder
{
    public const string M0_SubsystemRegistration = "M0_SubsystemRegistration";
    public const string M1_LoadingFirstFrame = "M1_LoadingFirstFrame";
    public const string M2_BootstrapPersistentRootInitialized = "M2_BootstrapPersistentRootInitialized";
    public const string M3_MainMenuInteractive = "M3_MainMenuInteractive";

    public const string SDK_Firebase_Ready = "SDK_Firebase_Ready";
    public const string SDK_GPGS_AuthResolved = "SDK_GPGS_AuthResolved";
    public const string SDK_CloudSync_InitialReconcile = "SDK_CloudSync_InitialReconcile";
    public const string SDK_UMP_ConsentReady = "SDK_UMP_ConsentReady";
    public const string SDK_MobileAds_Initialized = "SDK_MobileAds_Initialized";
    public const string SDK_IAP_Initialized = "SDK_IAP_Initialized";

    public readonly struct BootMilestoneSnapshot
    {
        public readonly string Name;
        public readonly float RealtimeSeconds;
        public readonly double CallbackDurationMs;
        public readonly long TotalAllocatedBytes;
        public readonly long TotalReservedBytes;
        public readonly long MonoUsedBytes;
        public readonly long TextureBytes;
        public readonly string Detail;

        public BootMilestoneSnapshot(
            string name,
            float realtimeSeconds,
            double callbackDurationMs,
            long totalAllocatedBytes,
            long totalReservedBytes,
            long monoUsedBytes,
            long textureBytes,
            string detail)
        {
            Name = name;
            RealtimeSeconds = realtimeSeconds;
            CallbackDurationMs = callbackDurationMs;
            TotalAllocatedBytes = totalAllocatedBytes;
            TotalReservedBytes = totalReservedBytes;
            MonoUsedBytes = monoUsedBytes;
            TextureBytes = textureBytes;
            Detail = detail ?? string.Empty;
        }
    }

    private static readonly Dictionary<string, BootMilestoneSnapshot> RecordedMilestones =
        new Dictionary<string, BootMilestoneSnapshot>(StringComparer.Ordinal);

    public static bool EnableConsoleLogging { get; set; } = true;

    public static IReadOnlyDictionary<string, BootMilestoneSnapshot> Snapshots => RecordedMilestones;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void ResetStaticState()
    {
        RecordedMilestones.Clear();
        EnableConsoleLogging = true;
        RecordMilestoneOnce(M0_SubsystemRegistration);
    }

    public static bool HasMilestone(string milestoneName)
    {
        return !string.IsNullOrEmpty(milestoneName) && RecordedMilestones.ContainsKey(milestoneName);
    }

    public static bool TryGetMilestone(string milestoneName, out BootMilestoneSnapshot snapshot)
    {
        if (string.IsNullOrEmpty(milestoneName))
        {
            snapshot = default;
            return false;
        }

        return RecordedMilestones.TryGetValue(milestoneName, out snapshot);
    }

    /// <summary>
    /// Records a boot or SDK milestone once per Play/AppDomain session and emits a structured
    /// <c>[BootMetric]</c> log line when running in Play Mode or player builds.
    /// </summary>
    public static bool RecordMilestoneOnce(string milestoneName, double callbackDurationMs = 0.0, string detail = null)
    {
        if (string.IsNullOrEmpty(milestoneName) || RecordedMilestones.ContainsKey(milestoneName))
            return false;

        float nowRealtime = Time.realtimeSinceStartup;
        double safeDurationMs = callbackDurationMs > 0.0 ? callbackDurationMs : 0.0;
        long totalAlloc = Profiler.GetTotalAllocatedMemoryLong();
        long totalReserved = Profiler.GetTotalReservedMemoryLong();
        long monoUsed = Profiler.GetMonoUsedSizeLong();
        long textureBytes = (long)Texture.currentTextureMemory;

        var snapshot = new BootMilestoneSnapshot(
            milestoneName,
            nowRealtime,
            safeDurationMs,
            totalAlloc,
            totalReserved,
            monoUsed,
            textureBytes,
            detail);

        RecordedMilestones[milestoneName] = snapshot;

        if (Application.isPlaying && EnableConsoleLogging)
        {
            const double bytesPerMb = 1024.0 * 1024.0;
            string detailSuffix = string.IsNullOrEmpty(detail) ? string.Empty : $" detail={detail}";
            Debug.Log(
                $"[BootMetric] {milestoneName} t={nowRealtime:F4}s dur={safeDurationMs:F2}ms " +
                $"allocMB={totalAlloc / bytesPerMb:F2} reservedMB={totalReserved / bytesPerMb:F2} " +
                $"monoMB={monoUsed / bytesPerMb:F2} texMB={textureBytes / bytesPerMb:F2}{detailSuffix}");
        }

        return true;
    }
}
