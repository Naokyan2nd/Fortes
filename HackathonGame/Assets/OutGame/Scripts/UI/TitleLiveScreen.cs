using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Animated title screen built on top of the flat TITLE image's rect: background (normal / error), cyber dust,
/// the live character rig (breathing, blinking, wind), and a glowing logo. Every few seconds an "error" glitch
/// swaps to the red background and turns the logo and character red/black for a few seconds.
/// Coordinates use TITLE.png pixels (2256 x 1179), so the layers line up with the original artwork.
/// </summary>
public class TitleLiveScreen : MonoBehaviour
{
    const float SourceWidth = 2256f;
    const float SourceHeight = 1179f;
    const string CharacterResourceRoot = "TitleCharacterLive";
    const string CharacterFolder = "Title";
    const string ScreenResourceRoot = "TitleScreen";

    [Header("Error cycle")]
    [SerializeField] Vector2 normalSecondsRange = new Vector2(5f, 8f);
    [SerializeField] float errorSeconds = 3f;
    [SerializeField] float glitchSeconds = 0.35f;

    [Header("Logo glow")]
    [SerializeField] Color glowColorA = new Color(0.35f, 0.95f, 1f, 1f);
    [SerializeField] Color glowColorB = new Color(1f, 0.35f, 0.9f, 1f);
    [SerializeField] Color errorGlowColor = new Color(1f, 0.08f, 0.05f, 1f);
    [SerializeField] float glowPulseSeconds = 2.4f;
    [SerializeField] Vector2 glowAlphaRange = new Vector2(0.45f, 0.95f);

    [Header("Character wind")]
    [SerializeField] float windStrength = 2.2f;
    [Tooltip("Negative blows hair and ribbons toward the image's left, like the artwork.")]
    [SerializeField] float windBias = -1f;
    [SerializeField] float windSpeed = 0.6f;
    [Tooltip("Whole-hair sway; kept small so the hair streams (hairFlowPixels) rather than swings.")]
    [SerializeField] float hairSwayPixels = 2.5f;
    [Tooltip("Wave amplitude at the hair tips before wind strength.")]
    [SerializeField] float hairFlowPixels = 5f;
    [SerializeField] float clothSwayPixels = 9f;
    [Tooltip("Occasionally raises the hand to touch the hair.")]
    [SerializeField] bool enableHandGesture = false;
    [Tooltip("Pause between hand-to-hair gestures (seconds).")]
    [SerializeField] Vector2 gestureIntervalRange = new Vector2(9f, 16f);

    [Serializable]
    class CharacterLayout
    {
        public float width;
        public float height;
        public float titleX;
        public float titleY;
    }

    [Serializable]
    class LogoLayout
    {
        public float x;
        public float y;
        public float width;
        public float height;
    }

    RectTransform _root;
    RectTransform _shake;
    RectTransform _background;
    Image _normalBackground;
    Image _errorBackground;
    CyberDustGraphic _dustBack;
    CyberDustGraphic _dustFront;
    HomeCharacterLiveRig _rig;
    Image _logo;
    Image _glowA;
    Image _glowB;
    GlitchBarsGraphic _glitch;
    Image _groundShadow;
    Material _duotone;
    Vector2 _sourceToLocal;

    float _error;
    float _glitchAmount;
    float _flickerUntil;
    float _nextFlicker;
    Coroutine _cycle;
    bool _transitioning;

    /// <summary>
    /// Builds the live layers as a sibling right above <paramref name="flatTitle"/>, copying its rect.
    /// Returns false (and leaves nothing behind) when the generated assets are missing.
    /// </summary>
    public bool Build(RectTransform flatTitle, Sprite normalBackground, Sprite errorBackground)
    {
        if (flatTitle == null || normalBackground == null)
        {
            return false;
        }

        _root = CreateRect("TitleLive", flatTitle.parent);
        _root.anchorMin = flatTitle.anchorMin;
        _root.anchorMax = flatTitle.anchorMax;
        _root.pivot = flatTitle.pivot;
        _root.sizeDelta = flatTitle.sizeDelta;
        _root.anchoredPosition = flatTitle.anchoredPosition;
        _root.localScale = flatTitle.localScale;
        _root.SetSiblingIndex(flatTitle.GetSiblingIndex() + 1);
        _sourceToLocal = new Vector2(flatTitle.rect.width / SourceWidth, flatTitle.rect.height / SourceHeight);

        _shake = CreateRect("Shake", _root);
        Stretch(_shake);

        _background = CreateRect("Background", _shake);
        Stretch(_background);
        _normalBackground = CreateCoverImage("Normal", _background, normalBackground);
        if (errorBackground != null)
        {
            _errorBackground = CreateCoverImage("Error", _background, errorBackground);
            _errorBackground.color = new Color(1f, 1f, 1f, 0f);
        }

        _dustBack = CreateGraphic<CyberDustGraphic>("DustBack", _shake);
        _dustBack.Configure(80, new Vector2(3f, 12f), 0.75f);

        if (!BuildCharacter())
        {
            Destroy(_root.gameObject);
            _root = null;
            return false;
        }

        BuildLogo();

        _dustFront = CreateGraphic<CyberDustGraphic>("DustFront", _shake);
        _dustFront.Configure(18, new Vector2(10f, 26f), 0.45f);

        _glitch = CreateGraphic<GlitchBarsGraphic>("Glitch", _shake);

        Shader shader = Resources.Load<Shader>("Shaders/UIDuotone");
        if (shader != null)
        {
            _duotone = new Material(shader) { name = "TitleDuotone (runtime)" };
            _rig.SetPartMaterial(_duotone);
            if (_logo != null)
            {
                _logo.material = _duotone;
            }
        }

        _nextFlicker = Time.time + UnityEngine.Random.Range(2f, 4f);
        _cycle = StartCoroutine(ErrorCycle());
        return true;
    }

    /// <summary>
    /// Material that turns red/black together with the character during the error look (null if the shader is missing).
    /// </summary>
    public Material ErrorTintMaterial => _duotone;

    /// <summary>
    /// Where to put extra layers that should appear behind the character (above the background and dust).
    /// </summary>
    public bool TryGetBehindCharacterSlot(out RectTransform parent, out int siblingIndex)
    {
        parent = _shake;
        siblingIndex = _groundShadow != null ? _groundShadow.transform.GetSiblingIndex() : 0;
        return _shake != null && _groundShadow != null;
    }

    /// <summary>Strong glitch on the title while the start transition plays.</summary>
    public void PlayStartGlitch()
    {
        _transitioning = true;
        if (_cycle != null)
        {
            StopCoroutine(_cycle);
            _cycle = null;
        }

        StartCoroutine(StartGlitchRoutine());
    }

    void OnDestroy()
    {
        if (_duotone != null)
        {
            Destroy(_duotone);
        }
    }

    bool BuildCharacter()
    {
        TextAsset layoutAsset = Resources.Load<TextAsset>(CharacterResourceRoot + "/" + CharacterFolder + "/layout");
        if (layoutAsset == null)
        {
            return false;
        }

        CharacterLayout layout = JsonUtility.FromJson<CharacterLayout>(layoutAsset.text);
        Image shadow = CreateImage("GroundShadow", _shake, MakeShadowSprite());
        _groundShadow = shadow;
        shadow.color = new Color(0f, 0f, 0f, 0.6f);
        PlaceSourceRect(shadow.rectTransform, layout.titleX + layout.width * 0.12f, layout.titleY + layout.height * 0.93f,
            layout.width * 0.72f, layout.height * 0.09f);

        RectTransform rect = CreateRect("TitleCharacter", _shake);
        rect.gameObject.SetActive(false);
        PlaceSourceRect(rect, layout.titleX, layout.titleY, layout.width, layout.height);

        _rig = rect.gameObject.AddComponent<HomeCharacterLiveRig>();
        _rig.ConfigureShowcase(CharacterResourceRoot, CharacterFolder, windStrength, windBias, windSpeed,
            hairSwayPixels, clothSwayPixels);
        if (enableHandGesture)
        {
            // Layout pixels of TitleCharacterLive/Title (forearm split by Tools/build_title_gesture_layers.py).
            int forearm = _rig.AddLimbChain(new[] { "forearm" }, Rect.MinMaxRect(-1000f, -1000f, 3000f, 3000f), 1f,
                new Vector2(146f, 180f), new Vector2(240f, 172f), 25f, 0.12f);
            _rig.AddIdleGesture(forearm, 45f, 20f, 1.6f, 4f, 1.1f);
            _rig.SetIdleGestureInterval(gestureIntervalRange.x, gestureIntervalRange.y);
        }

        _rig.SetHairFlow(hairFlowPixels);
        rect.gameObject.SetActive(true);
        return _rig.IsLive;
    }

    void BuildLogo()
    {
        TextAsset layoutAsset = Resources.Load<TextAsset>(ScreenResourceRoot + "/title_logo");
        Sprite logoSprite = Resources.Load<Sprite>(ScreenResourceRoot + "/TitleLogo");
        Sprite glowSprite = Resources.Load<Sprite>(ScreenResourceRoot + "/TitleGlow");
        if (layoutAsset == null || logoSprite == null)
        {
            return;
        }

        LogoLayout layout = JsonUtility.FromJson<LogoLayout>(layoutAsset.text);
        if (glowSprite != null)
        {
            _glowA = CreateImage("GlowA", _shake, glowSprite);
            _glowB = CreateImage("GlowB", _shake, glowSprite);
            PlaceSourceRect(_glowA.rectTransform, layout.x, layout.y, layout.width, layout.height);
            PlaceSourceRect(_glowB.rectTransform, layout.x, layout.y, layout.width, layout.height);
        }

        _logo = CreateImage("Logo", _shake, logoSprite);
        PlaceSourceRect(_logo.rectTransform, layout.x, layout.y, layout.width, layout.height);
    }

    void Update()
    {
        if (_root == null)
        {
            return;
        }

        float t = Time.time;
        float glitch = _glitchAmount;

        // Slow camera drift on the background.
        float drift = Mathf.Sin(t * 0.05f) * 0.5f + 0.5f;
        _background.localScale = Vector3.one * Mathf.Lerp(1.01f, 1.045f, drift);
        _background.anchoredPosition = new Vector2(Mathf.Sin(t * 0.07f) * 12f, Mathf.Cos(t * 0.05f) * 6f);

        _shake.anchoredPosition = glitch > 0.01f
            ? new Vector2(UnityEngine.Random.Range(-1f, 1f) * 14f, UnityEngine.Random.Range(-1f, 1f) * 5f) * glitch
            : Vector2.zero;

        if (_errorBackground != null)
        {
            _errorBackground.color = new Color(1f, 1f, 1f, _error);
        }

        _dustBack.Error = _error;
        _dustFront.Error = _error;
        _glitch.Intensity = glitch;
        _glitch.ErrorPalette = _error > 0.5f;
        _glitch.Scanlines = _error * 0.6f + glitch * 0.4f;

        if (_duotone != null)
        {
            _duotone.SetFloat("_Duotone", _error);
        }

        UpdateGlow(t, glitch);
    }

    void UpdateGlow(float t, float glitch)
    {
        if (_glowA == null)
        {
            return;
        }

        float pulse = Mathf.Sin(t * Mathf.PI * 2f / Mathf.Max(0.1f, glowPulseSeconds)) * 0.5f + 0.5f;
        float alpha = Mathf.Lerp(glowAlphaRange.x, glowAlphaRange.y, pulse);

        // Neon flicker: every few seconds the glow stutters for a moment.
        if (t >= _nextFlicker)
        {
            _flickerUntil = t + UnityEngine.Random.Range(0.12f, 0.3f);
            _nextFlicker = t + UnityEngine.Random.Range(2.5f, 5.5f);
        }

        if (t < _flickerUntil)
        {
            alpha *= Mathf.PerlinNoise(t * 40f, 0.3f) > 0.45f ? 1f : 0.2f;
        }

        float hue = Mathf.Sin(t * 0.4f) * 0.5f + 0.5f;
        Color a = Color.Lerp(Color.Lerp(glowColorA, glowColorB, hue), errorGlowColor, _error);
        Color b = Color.Lerp(Color.Lerp(glowColorB, glowColorA, hue), errorGlowColor, _error);
        a.a = alpha;
        b.a = alpha * 0.6f;
        _glowA.color = a;
        _glowB.color = b;

        float breathe = 1f + 0.015f * pulse;
        _glowA.rectTransform.localScale = new Vector3(breathe, breathe, 1f);
        _glowB.rectTransform.localScale = new Vector3(breathe * 1.02f, breathe * 1.02f, 1f);

        // Chromatic split: the second glow drifts sideways, more during glitches.
        Vector2 split = new Vector2(3f + glitch * 18f, glitch * 4f) * (Mathf.PerlinNoise(t * 3f, 1.7f) - 0.3f);
        _glowB.rectTransform.anchoredPosition = _glowA.rectTransform.anchoredPosition + split;
        if (_logo != null)
        {
            _logo.rectTransform.anchoredPosition = _glowA.rectTransform.anchoredPosition
                + (glitch > 0.01f ? new Vector2(UnityEngine.Random.Range(-1f, 1f) * 10f * glitch, 0f) : Vector2.zero);
        }
    }

    IEnumerator ErrorCycle()
    {
        while (!_transitioning)
        {
            yield return new WaitForSeconds(UnityEngine.Random.Range(normalSecondsRange.x, normalSecondsRange.y));
            yield return Glitch(true);

            float until = Time.time + errorSeconds;
            float nextBlip = Time.time + UnityEngine.Random.Range(0.6f, 1.1f);
            while (Time.time < until)
            {
                if (Time.time >= nextBlip)
                {
                    nextBlip = Time.time + UnityEngine.Random.Range(0.6f, 1.1f);
                    StartCoroutine(Blip());
                }

                yield return null;
            }

            yield return Glitch(false);
        }
    }

    IEnumerator Glitch(bool toError)
    {
        float duration = Mathf.Max(0.05f, glitchSeconds);
        float start = Time.time;
        bool switched = false;
        while (Time.time - start < duration)
        {
            float k = (Time.time - start) / duration;
            _glitchAmount = Mathf.Sin(k * Mathf.PI);
            if (!switched && k >= 0.5f)
            {
                switched = true;
                _error = toError ? 1f : 0f;
            }
            else if (!switched)
            {
                // Stutter between both states before the hard switch.
                _error = UnityEngine.Random.value < 0.3f ? (toError ? 1f : 0f) : (toError ? 0f : 1f);
            }

            yield return null;
        }

        _error = toError ? 1f : 0f;
        _glitchAmount = 0f;
    }

    IEnumerator Blip()
    {
        float start = Time.time;
        while (Time.time - start < 0.12f)
        {
            _glitchAmount = Mathf.Max(_glitchAmount, 0.35f);
            yield return null;
        }

        _glitchAmount = 0f;
    }

    IEnumerator StartGlitchRoutine()
    {
        float start = Time.time;
        while (true)
        {
            float k = Time.time - start;
            _glitchAmount = Mathf.Clamp01(k / 0.3f);
            yield return null;
        }
    }

    void PlaceSourceRect(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(width * _sourceToLocal.x, height * _sourceToLocal.y);
        rect.anchoredPosition = new Vector2(
            (x + width * 0.5f - SourceWidth * 0.5f) * _sourceToLocal.x,
            (SourceHeight * 0.5f - (y + height * 0.5f)) * _sourceToLocal.y);
    }

    static Sprite MakeShadowSprite()
    {
        const int w = 128;
        const int h = 32;
        Texture2D texture = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            name = "TitleGroundShadow",
            wrapMode = TextureWrapMode.Clamp,
        };
        Color32[] pixels = new Color32[w * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / w * 2f - 1f;
                float v = (y + 0.5f) / h * 2f - 1f;
                float a = Mathf.Clamp01(1f - (u * u + v * v));
                pixels[y * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * a * 255f));
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0f, 0f, w, h), new Vector2(0.5f, 0.5f), 100f);
    }

    Image CreateCoverImage(string objectName, RectTransform parent, Sprite sprite)
    {
        Image image = CreateImage(objectName, parent, sprite);
        Rect area = _root.rect;
        float spriteAspect = sprite.rect.width / Mathf.Max(1f, sprite.rect.height);
        float areaAspect = area.width / Mathf.Max(1f, area.height);
        Vector2 size = spriteAspect > areaAspect
            ? new Vector2(area.height * spriteAspect, area.height)
            : new Vector2(area.width, area.width / spriteAspect);
        RectTransform rect = image.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = Vector2.zero;
        return image;
    }

    static Image CreateImage(string objectName, RectTransform parent, Sprite sprite)
    {
        GameObject imageObject = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        imageObject.layer = parent.gameObject.layer;
        imageObject.transform.SetParent(parent, false);
        Image image = imageObject.GetComponent<Image>();
        image.sprite = sprite;
        image.raycastTarget = false;
        return image;
    }

    static T CreateGraphic<T>(string objectName, RectTransform parent) where T : Graphic
    {
        GameObject graphicObject = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(T));
        graphicObject.layer = parent.gameObject.layer;
        RectTransform rect = (RectTransform)graphicObject.transform;
        rect.SetParent(parent, false);
        Stretch(rect);
        T graphic = graphicObject.GetComponent<T>();
        graphic.raycastTarget = false;
        return graphic;
    }

    static RectTransform CreateRect(string objectName, Transform parent)
    {
        GameObject rectObject = new GameObject(objectName, typeof(RectTransform));
        rectObject.layer = parent.gameObject.layer;
        RectTransform rect = (RectTransform)rectObject.transform;
        rect.SetParent(parent, false);
        return rect;
    }

    static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }
}
