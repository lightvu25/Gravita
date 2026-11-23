using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Single player row inside the embedded Leaderboard section of <see cref="EventDetailPopupUI"/>.
/// Renders the player's rank, avatar icon, display name, and score.
/// </summary>
public class EventLeaderboardRowWidget : MonoBehaviour
{
    [Header("Row Visuals")]
    [SerializeField] private TMP_Text rankText;
    [SerializeField] private Image iconImage;
    [SerializeField] private TMP_Text nameText;
    [SerializeField] private TMP_Text scoreText;

    private Sprite runtimeAvatarSprite;

    public TMP_Text RankText => rankText;
    public Image IconImage => iconImage;
    public TMP_Text NameText => nameText;
    public TMP_Text ScoreText => scoreText;
    public PlayGamesLeaderboardEntry BoundEntry { get; private set; }

    private void OnDestroy()
    {
        ReleaseRuntimeAvatarSprite();
    }

    public void Bind(PlayGamesLeaderboardEntry entry, string formattedScore = null)
    {
        BoundEntry = entry;
        ReleaseRuntimeAvatarSprite();

        if (rankText != null)
            rankText.text = entry.rank > 0 ? entry.rank.ToString() : "-";

        if (iconImage != null)
        {
            if (entry.avatarSprite != null)
            {
                iconImage.sprite = entry.avatarSprite;
                iconImage.color = Color.white;
            }
            else if (entry.avatarTexture != null && entry.avatarTexture.width > 0 && entry.avatarTexture.height > 0)
            {
                runtimeAvatarSprite = Sprite.Create(
                    entry.avatarTexture,
                    new Rect(0f, 0f, entry.avatarTexture.width, entry.avatarTexture.height),
                    new Vector2(0.5f, 0.5f));
                iconImage.sprite = runtimeAvatarSprite;
                iconImage.color = Color.white;
            }
        }

        if (nameText != null)
            nameText.text = !string.IsNullOrWhiteSpace(entry.displayName) ? entry.displayName : "PLAYER";

        if (scoreText != null)
            scoreText.text = !string.IsNullOrEmpty(formattedScore) ? formattedScore : entry.score.ToString();
    }

    private void ReleaseRuntimeAvatarSprite()
    {
        if (runtimeAvatarSprite == null)
            return;

        if (Application.isPlaying)
            Destroy(runtimeAvatarSprite);
        else
            DestroyImmediate(runtimeAvatarSprite);
        runtimeAvatarSprite = null;
    }
}
