using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// HP ゲージ（Slider）の見た目を強化する。シーン・プレハブのゲージには手を入れず、実行時に付け足す。
/// ・ゲージをピンク → シアンのグラデーションにし、上側に光沢の帯を重ねる。
/// ・減ったぶんを白い「残り火」としてしばらく残し、少し遅れて追いかけて縮める（格闘ゲーム風）。
/// ・減った瞬間は白く、回復した瞬間はシアンに光る。残りわずかになると赤く脈打つ。
/// <see cref="HpReactiveSliderBinder"/> が自動で付ける。
/// </summary>
[DisallowMultipleComponent]
public sealed class HpBarFx : MonoBehaviour
{
    private static readonly Color GradientLeft = new Color(1f, 0.35f, 0.85f, 1f);
    private static readonly Color GradientRight = new Color(0.35f, 0.95f, 1f, 1f);
    private static readonly Color LowLeft = new Color(1f, 0.15f, 0.35f, 1f);
    private static readonly Color LowRight = new Color(1f, 0.45f, 0.6f, 1f);
    private static readonly Color TrailColor = new Color(1f, 0.95f, 0.98f, 0.9f);
    private static readonly Color HealFlash = new Color(0.55f, 1f, 1f, 1f);

    private const float LowHpRatio = 0.3f;
    private const float TrailHoldSeconds = 0.45f;
    private const float TrailDrainPerSecond = 0.6f;
    private const float FlashSeconds = 0.18f;
    // 敵ゲージは「Frame」、プレイヤーゲージは「HitpointFrame」
    private static readonly string[] FrameNames = { "Frame", "HitpointFrame" };
    private const float FrameOutlinePixels = 1.2f;

    private Slider _slider;
    private Image _fill;
    private UIHorizontalGradient _gradient;
    private RectTransform _trail;
    private Image _trailImage;
    private float _trailValue;
    private float _trailHoldUntil;
    private float _lastValue = -1f;
    private float _flashUntil;
    private Color _flashColor;
    private bool _built;

    /// <summary>Slider に強化を付ける（既に付いていればそれを返す）。</summary>
    public static HpBarFx Attach(Slider slider)
    {
        if (slider == null)
        {
            return null;
        }

        if (!slider.TryGetComponent(out HpBarFx fx))
        {
            fx = slider.gameObject.AddComponent<HpBarFx>();
        }

        fx._slider = slider;
        fx.Build();
        return fx;
    }

    private void Build()
    {
        if (_built || _slider == null || _slider.fillRect == null)
        {
            return;
        }

        _fill = _slider.fillRect.GetComponent<Image>();
        if (_fill == null)
        {
            return;
        }

        _built = true;
        RectTransform fillRect = _slider.fillRect;
        float skew = fillRect.TryGetComponent(out UISkew fillSkew) ? fillSkew.skewX : 0f;

        // ゲージ本体のグラデーション
        if (!fillRect.TryGetComponent(out _gradient))
        {
            _gradient = fillRect.gameObject.AddComponent<UIHorizontalGradient>();
        }

        _fill.color = Color.white;
        _gradient.SetColors(GradientLeft, GradientRight);

        // 減ったぶんの残り火（ゲージ本体の奥、同じ形）
        _trailImage = CreateLike(_fill, fillRect.parent, "DamageTrail", TrailColor, skew);
        _trail = _trailImage.rectTransform;
        _trail.SetSiblingIndex(fillRect.GetSiblingIndex());
        CopyLayout(fillRect, _trail);

        // 上側の光沢の帯（ゲージ本体の子なので一緒に伸び縮みする）
        Image gloss = CreateLike(_fill, fillRect, "Gloss", new Color(1f, 1f, 1f, 0.28f), skew);
        RectTransform glossRect = gloss.rectTransform;
        const float glossBottom = 0.58f;
        const float glossTop = 0.88f;
        glossRect.anchorMin = new Vector2(0f, glossBottom);
        glossRect.anchorMax = new Vector2(1f, glossTop);
        // 傾きの基準（pivot）をゲージ本体の中心にそろえ、本体と同じ斜めの線に乗せる
        glossRect.pivot = new Vector2(fillRect.pivot.x, (fillRect.pivot.y - glossBottom) / (glossTop - glossBottom));
        glossRect.offsetMin = Vector2.zero;
        glossRect.offsetMax = Vector2.zero;

        ApplyBlackFrame();

        _trailValue = _slider.normalizedValue;
        _lastValue = _slider.normalizedValue;
    }

    // 白い枠は明るい背景で見えなくなるので、黒くして少し太らせる
    private void ApplyBlackFrame()
    {
        Transform frame = null;
        foreach (string frameName in FrameNames)
        {
            frame = _slider.transform.Find(frameName);
            if (frame != null)
            {
                break;
            }
        }

        if (frame == null || !frame.TryGetComponent(out Image frameImage))
        {
            return;
        }

        frameImage.color = Color.black;
        if (!frame.TryGetComponent(out Outline outline))
        {
            outline = frame.gameObject.AddComponent<Outline>();
        }

        outline.effectColor = Color.black;
        RectTransform frameRect = frameImage.rectTransform;
        float pixelSize = frameImage.sprite != null && frameImage.sprite.rect.width > 0f
            ? frameRect.rect.width / frameImage.sprite.rect.width
            : 0.01f;
        outline.effectDistance = new Vector2(pixelSize, pixelSize) * FrameOutlinePixels;
        outline.useGraphicAlpha = true;
    }

    private void LateUpdate()
    {
        if (!_built || _slider == null)
        {
            return;
        }

        float now = Time.unscaledTime;
        float value = _slider.normalizedValue;
        if (_lastValue >= 0f && !Mathf.Approximately(value, _lastValue))
        {
            if (value < _lastValue - 0.001f)
            {
                // 減った：残り火を前の値に残し、白く光らせる
                if (now >= _trailHoldUntil || _trailValue < _lastValue)
                {
                    _trailValue = Mathf.Max(_trailValue, _lastValue);
                }

                _trailHoldUntil = now + TrailHoldSeconds;
                StartFlash(Color.white, now);
            }
            else if (value > _lastValue + 0.001f)
            {
                // 回復：残り火は追いつかせ、シアンに光らせる
                _trailValue = value;
                StartFlash(HealFlash, now);
            }
        }

        _lastValue = value;
        if (now >= _trailHoldUntil && _trailValue > value)
        {
            _trailValue = Mathf.Max(value, _trailValue - TrailDrainPerSecond * Time.unscaledDeltaTime);
        }

        _trailValue = Mathf.Max(_trailValue, value);
        CopyLayout(_slider.fillRect, _trail);
        Vector2 max = _trail.anchorMax;
        max.x = Mathf.Lerp(_slider.fillRect.anchorMin.x, 1f, _trailValue);
        _trail.anchorMax = max;
        _trailImage.enabled = _trailValue > value + 0.0005f;

        UpdateFillColor(now, value);
    }

    private void UpdateFillColor(float now, float value)
    {
        Color left = GradientLeft;
        Color right = GradientRight;
        if (value > 0f && value <= LowHpRatio)
        {
            float pulse = 0.5f + 0.5f * Mathf.Sin(now * 9f);
            left = Color.Lerp(LowLeft, Color.white, pulse * 0.35f);
            right = Color.Lerp(LowRight, Color.white, pulse * 0.35f);
        }

        if (now < _flashUntil)
        {
            float k = (_flashUntil - now) / FlashSeconds;
            left = Color.Lerp(left, _flashColor, k);
            right = Color.Lerp(right, _flashColor, k);
        }

        _gradient.SetColors(left, right);
    }

    private void StartFlash(Color color, float now)
    {
        _flashColor = color;
        _flashUntil = now + FlashSeconds;
    }

    private static void CopyLayout(RectTransform from, RectTransform to)
    {
        to.anchorMin = from.anchorMin;
        to.anchorMax = from.anchorMax;
        to.pivot = from.pivot;
        to.offsetMin = from.offsetMin;
        to.offsetMax = from.offsetMax;
        to.localScale = from.localScale;
        to.localRotation = from.localRotation;
    }

    // 元の画像と同じ絵・切り方の Image（source が null なら白い四角）を作り、同じ傾きを付ける
    private static Image CreateLike(Image source, Transform parent, string name, Color color, float skew)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        Image image = go.AddComponent<Image>();
        if (source != null)
        {
            image.sprite = source.sprite;
            image.type = source.type;
            image.pixelsPerUnitMultiplier = source.pixelsPerUnitMultiplier;
            image.material = source.material;
        }

        image.color = color;
        image.raycastTarget = false;
        if (!Mathf.Approximately(skew, 0f))
        {
            go.AddComponent<UISkew>().skewX = skew;
        }

        return image;
    }
}
