using UnityEditor;
using UnityEngine;

/// <summary>
/// Context-aware CustomInspector for <see cref="GameEventDefinition"/> so designers only see
/// the fields relevant to the selected <see cref="EventGameplayMode"/>, <see cref="EventProgressMode"/>,
/// and Leaderboard toggle.
/// </summary>
[CustomEditor(typeof(GameEventDefinition))]
[CanEditMultipleObjects]
public class GameEventDefinitionEditor : Editor
{
    private SerializedProperty eventIdProp;
    private SerializedProperty titleProp;
    private SerializedProperty detailRulesTextProp;
    private SerializedProperty bannerBackgroundSpriteProp;
    private SerializedProperty bannerIconSpriteProp;
    private SerializedProperty detailBannerSpriteProp;
    private SerializedProperty bannerRewardAmountProp;
    private SerializedProperty bannerRewardIconProp;

    private SerializedProperty useFixedDateScheduleProp;
    private SerializedProperty startDateIsoProp;
    private SerializedProperty durationDaysProp;
    private SerializedProperty hideWhenExpiredProp;

    private SerializedProperty gameplayModeProp;
    private SerializedProperty progressModeProp;

    private SerializedProperty bannerActionProp;
    private SerializedProperty ctaButtonLabelProp;
    private SerializedProperty ctaActionTypeProp;
    private SerializedProperty ctaTargetPanelProp;
    private SerializedProperty ctaRunnerModeProp;
    private SerializedProperty tasksProp;

    private SerializedProperty eventLevelsProp;
    private SerializedProperty perStageFirstClearCoinsProp;
    private SerializedProperty allowReplayAfterCompletionProp;

    private SerializedProperty milestonesProp;
    private SerializedProperty completionRewardProp;

    private SerializedProperty enableLeaderboardProp;
    private SerializedProperty leaderboardMetricProp;
    private SerializedProperty leaderboardKeyProp;

    private void OnEnable()
    {
        eventIdProp = serializedObject.FindProperty("eventId");
        titleProp = serializedObject.FindProperty("title");
        detailRulesTextProp = serializedObject.FindProperty("detailRulesText");
        bannerBackgroundSpriteProp = serializedObject.FindProperty("bannerBackgroundSprite");
        bannerIconSpriteProp = serializedObject.FindProperty("bannerIconSprite");
        detailBannerSpriteProp = serializedObject.FindProperty("detailBannerSprite");
        bannerRewardAmountProp = serializedObject.FindProperty("bannerRewardAmount");
        bannerRewardIconProp = serializedObject.FindProperty("bannerRewardIcon");

        useFixedDateScheduleProp = serializedObject.FindProperty("useFixedDateSchedule");
        startDateIsoProp = serializedObject.FindProperty("startDateIso");
        durationDaysProp = serializedObject.FindProperty("durationDays");
        hideWhenExpiredProp = serializedObject.FindProperty("hideWhenExpired");

        gameplayModeProp = serializedObject.FindProperty("gameplayMode");
        progressModeProp = serializedObject.FindProperty("progressMode");

        bannerActionProp = serializedObject.FindProperty("bannerAction");
        ctaButtonLabelProp = serializedObject.FindProperty("ctaButtonLabel");
        ctaActionTypeProp = serializedObject.FindProperty("ctaActionType");
        ctaTargetPanelProp = serializedObject.FindProperty("ctaTargetPanel");
        ctaRunnerModeProp = serializedObject.FindProperty("ctaRunnerMode");
        tasksProp = serializedObject.FindProperty("tasks");

        eventLevelsProp = serializedObject.FindProperty("eventLevels");
        perStageFirstClearCoinsProp = serializedObject.FindProperty("perStageFirstClearCoins");
        allowReplayAfterCompletionProp = serializedObject.FindProperty("allowReplayAfterCompletion");

        milestonesProp = serializedObject.FindProperty("milestones");
        completionRewardProp = serializedObject.FindProperty("completionReward");

        enableLeaderboardProp = serializedObject.FindProperty("enableLeaderboard");
        leaderboardMetricProp = serializedObject.FindProperty("leaderboardMetric");
        leaderboardKeyProp = serializedObject.FindProperty("leaderboardKey");
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        EditorGUILayout.PropertyField(eventIdProp);
        EditorGUILayout.PropertyField(titleProp);
        EditorGUILayout.PropertyField(detailRulesTextProp);
        EditorGUILayout.PropertyField(bannerBackgroundSpriteProp);
        EditorGUILayout.PropertyField(bannerIconSpriteProp);
        EditorGUILayout.PropertyField(detailBannerSpriteProp);

        EditorGUILayout.PropertyField(bannerRewardAmountProp);
        EditorGUILayout.PropertyField(bannerRewardIconProp);

        EditorGUILayout.PropertyField(useFixedDateScheduleProp);
        if (useFixedDateScheduleProp.boolValue)
            EditorGUILayout.PropertyField(startDateIsoProp);
        EditorGUILayout.PropertyField(durationDaysProp);
        EditorGUILayout.PropertyField(hideWhenExpiredProp);

        EditorGUILayout.PropertyField(gameplayModeProp);
        EditorGUILayout.PropertyField(progressModeProp);

        EventGameplayMode gameplayMode = (EventGameplayMode)gameplayModeProp.enumValueIndex;
        EventProgressMode progressMode = (EventProgressMode)progressModeProp.enumValueIndex;

        EditorGUILayout.PropertyField(bannerActionProp);
        if (gameplayMode == EventGameplayMode.TaskChecklist)
        {
            EditorGUILayout.PropertyField(ctaButtonLabelProp);
            EditorGUILayout.PropertyField(ctaActionTypeProp);
            EventBannerActionType ctaType = (EventBannerActionType)ctaActionTypeProp.enumValueIndex;
            if (ctaType == EventBannerActionType.JumpToPanel)
                EditorGUILayout.PropertyField(ctaTargetPanelProp);
            else if (ctaType == EventBannerActionType.StartRunnerMode)
                EditorGUILayout.PropertyField(ctaRunnerModeProp);

            EditorGUILayout.PropertyField(tasksProp, true);
        }
        else
        {
            EditorGUILayout.PropertyField(eventLevelsProp, true);
            EditorGUILayout.PropertyField(perStageFirstClearCoinsProp);
            EditorGUILayout.PropertyField(allowReplayAfterCompletionProp);
        }

        if (progressMode == EventProgressMode.ProgressBarWithMilestones)
        {
            EditorGUILayout.PropertyField(milestonesProp, true);
            EditorGUILayout.PropertyField(completionRewardProp, true);
        }
        else
        {
            EditorGUILayout.PropertyField(completionRewardProp, new GUIContent("Completion Reward (Granted on Final Stage)"), true);
        }

        EditorGUILayout.PropertyField(enableLeaderboardProp);
        if (enableLeaderboardProp.boolValue)
        {
            EditorGUILayout.PropertyField(leaderboardMetricProp);
            EditorGUILayout.PropertyField(leaderboardKeyProp);
        }

        serializedObject.ApplyModifiedProperties();
    }
}
