using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Home > Character: routes taps to the active outfit variant's <see cref="HomeCharacterLiveRig"/>
/// (head pat / shy cover pose) and speaks a line (voice + subtitle + lip sync) via <see cref="CharacterSpeechPlayer"/>.
/// </summary>
public class HomeCharacterTapReaction : MonoBehaviour, IPointerClickHandler
{
    [Header("Tap")]
    [Tooltip("Normalized height (from feet) above which a tap counts as a head pat.")]
    [SerializeField] [Range(0.5f, 0.95f)] float headZoneMinNormalizedY = 0.78f;
    [SerializeField] float minTapIntervalSeconds = 0.2f;
    [Tooltip("Taps within the window that make the reaction stronger (longer hold).")]
    [SerializeField] int rapidTapCount = 4;
    [SerializeField] float rapidTapWindowSeconds = 2f;
    [Tooltip("Ignore taps on transparent pixels when the sprite texture is Read/Write enabled.")]
    [SerializeField] [Range(0f, 1f)] float alphaHitThreshold = 0.1f;
    [Tooltip("照れ反応になる範囲（立ち絵に対する 0〜1、左下原点）。既定は胸元とスカートの前側。")]
    [SerializeField] Rect[] shyZones =
    {
        new Rect(0.27f, 0.71f, 0.25f, 0.07f),
        new Rect(0.22f, 0.50f, 0.33f, 0.12f),
    };

    [Header("Voice（台詞と同じ並び）")]
    [SerializeField] AudioClip[] headPatClips;
    [SerializeField] AudioClip[] bodyPokeClips;
    [SerializeField] AudioClip[] dizzyClips;
    [SerializeField] AudioClip[] shyClips;

    [Header("Lines（ボイスと同じ並び）")]
    [SerializeField] string[] headPatLines;
    [SerializeField] string[] bodyPokeLines;
    [SerializeField] string[] dizzyLines;
    [SerializeField] string[] shyLines;
    [Tooltip("ボイス・字幕・口パクの再生役。未設定なら同じオブジェクトに付ける（字幕なし）。")]
    [SerializeField] CharacterSpeechPlayer speech;

    float _lastTapTime = -10f;
    float _rapidWindowStart = -10f;
    int _rapidTapCounter;

    void OnEnable()
    {
        ConfigureAlphaHitTest();
    }

    /// <summary>Call after the active outfit variant changes.</summary>
    public void OnOutfitVariantChanged()
    {
        ConfigureAlphaHitTest();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        float now = Time.unscaledTime;
        if (now - _lastTapTime < minTapIntervalSeconds)
        {
            return;
        }

        _lastTapTime = now;

        RectTransform activeRect = FindActiveVariantRect();
        if (activeRect == null)
        {
            return;
        }

        HomeCharacterLiveRig rig = activeRect.GetComponent<HomeCharacterLiveRig>();
        CharacterSpeechPlayer player = ResolveSpeech();

        // 照れ反応の範囲はほかの反応より優先する
        if (TryGetNormalizedPoint(activeRect, eventData, out Vector2 normalized) && IsInShyZone(normalized))
        {
            if (rig != null && rig.IsLive)
            {
                rig.PlayShyReaction(eventData.position, eventData.pressEventCamera);
            }

            player.Speak(shyClips, shyLines, rig);
            return;
        }

        bool intense = RegisterRapidTap(now);
        bool headZone = IsHeadZone(activeRect, eventData);

        if (rig != null && rig.IsLive)
        {
            rig.PlayTapReaction(headZone, eventData.position, eventData.pressEventCamera, intense);
        }

        if (intense)
        {
            player.Speak(dizzyClips, dizzyLines, rig);
        }
        else if (headZone)
        {
            player.Speak(headPatClips, headPatLines, rig);
        }
        else
        {
            player.Speak(bodyPokeClips, bodyPokeLines, rig);
        }
    }

    bool RegisterRapidTap(float now)
    {
        if (now - _rapidWindowStart > rapidTapWindowSeconds)
        {
            _rapidWindowStart = now;
            _rapidTapCounter = 0;
        }

        _rapidTapCounter++;
        if (_rapidTapCounter < Mathf.Max(2, rapidTapCount))
        {
            return false;
        }

        _rapidTapCounter = 0;
        _rapidWindowStart = -10f;
        return true;
    }

    bool IsHeadZone(RectTransform activeRect, PointerEventData eventData)
    {
        return TryGetNormalizedPoint(activeRect, eventData, out Vector2 normalized)
            && normalized.y >= headZoneMinNormalizedY;
    }

    /// <summary>タップ位置を立ち絵に対する 0〜1（左下原点）に変換する。</summary>
    static bool TryGetNormalizedPoint(RectTransform activeRect, PointerEventData eventData, out Vector2 normalized)
    {
        normalized = default;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                activeRect, eventData.position, eventData.pressEventCamera, out Vector2 local))
        {
            return false;
        }

        Rect rect = activeRect.rect;
        if (rect.width <= 0f || rect.height <= 0f)
        {
            return false;
        }

        normalized = new Vector2((local.x - rect.xMin) / rect.width, (local.y - rect.yMin) / rect.height);
        return true;
    }

    bool IsInShyZone(Vector2 normalized)
    {
        if (shyZones == null)
        {
            return false;
        }

        for (int i = 0; i < shyZones.Length; i++)
        {
            if (shyZones[i].Contains(normalized))
            {
                return true;
            }
        }

        return false;
    }

    RectTransform FindActiveVariantRect()
    {
        for (int i = 0; i < transform.childCount; i++)
        {
            Transform child = transform.GetChild(i);
            if (child.gameObject.activeSelf && child.GetComponent<Image>() != null)
            {
                return child as RectTransform;
            }
        }

        return null;
    }

    void ConfigureAlphaHitTest()
    {
        Image[] images = GetComponentsInChildren<Image>(true);
        for (int i = 0; i < images.Length; i++)
        {
            Image image = images[i];
            if (image == null)
            {
                continue;
            }

            Texture2D texture = image.sprite != null ? image.sprite.texture : null;
            // Unity throws when this is assigned (even 0) on a non-readable, non-crunched texture.
            if (texture == null || !texture.isReadable)
            {
                continue;
            }

            try
            {
                image.alphaHitTestMinimumThreshold = alphaHitThreshold;
            }
            catch (System.InvalidOperationException)
            {
            }
        }
    }

    CharacterSpeechPlayer ResolveSpeech()
    {
        if (speech == null && !TryGetComponent(out speech))
        {
            speech = gameObject.AddComponent<CharacterSpeechPlayer>();
        }

        return speech;
    }
}
