using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// ボタンに全息影像ふうの層を重ねる（流れる走査線・縁の色ずれ・ときどきのちらつき）。
/// ボタン自身の絵には触らず、同じスプライトの子 Image を加算の専用マテリアルで重ねるだけ。
/// 押した瞬間は一瞬だけ乱れる。シーン上のボタンには <see cref="UIHologramButtonSceneBootstrap"/> が自動で付ける。
/// </summary>
[DisallowMultipleComponent]
public sealed class UIHologramButton : MonoBehaviour, IPointerDownHandler
{
    private const string ShaderResourcePath = "Shaders/UIHologramButton";
    private const string OverlayName = "HologramFx";

    private const float DisabledAlpha = 0.35f;
    private const float FlickerDepth = 0.12f;
    private static readonly Vector2 GlitchIntervalRange = new Vector2(3.5f, 8f);
    private const float GlitchSeconds = 0.09f;
    private const float GlitchOffsetPixels = 7f;

    private static Material s_material;
    private static bool s_materialLoadFailed;

    private Button _button;
    private Image _target;
    private Image _overlay;
    private RectTransform _overlayRect;
    private float _flickerSeed;
    private float _nextGlitchTime;
    private float _glitchUntil;
    private float _glitchOffsetX;

    /// <summary>ボタンに全息影像の層を付ける。付けられない（見えない当たり判定だけのボタン等）なら何もしない。</summary>
    /// <returns>付いた（または既に付いていた）なら true。</returns>
    public static bool TryAttach(Button button)
    {
        if (button == null)
        {
            return false;
        }

        if (button.GetComponent<UIHologramButton>() != null)
        {
            return true;
        }

        if (!(button.targetGraphic is Image image) || !CanDecorate(image) || ResolveMaterial() == null)
        {
            return false;
        }

        button.gameObject.AddComponent<UIHologramButton>();
        return true;
    }

    /// <summary>
    /// Button ではないが、ボタンのように見せている画像（ステージのノイズ一覧の項目など）に全息影像の層を付ける。
    /// </summary>
    /// <returns>付いた（または既に付いていた）なら true。</returns>
    public static bool TryAttach(Image image)
    {
        if (image == null)
        {
            return false;
        }

        if (image.GetComponent<UIHologramButton>() != null)
        {
            return true;
        }

        if (!CanDecorate(image) || ResolveMaterial() == null)
        {
            return false;
        }

        image.gameObject.AddComponent<UIHologramButton>();
        return true;
    }

    // 透明な当たり判定・全画面の背景ボタンなど、見た目のないものは対象外
    private static bool CanDecorate(Image image)
    {
        if (!image.enabled || image.color.a < 0.05f || image.sprite == null)
        {
            return false;
        }

        Canvas canvas = image.canvas;
        if (canvas != null)
        {
            Rect canvasRect = ((RectTransform)canvas.rootCanvas.transform).rect;
            Rect rect = image.rectTransform.rect;
            Vector3 scale = image.rectTransform.lossyScale;
            Vector3 canvasScale = canvas.rootCanvas.transform.lossyScale;
            float relativeArea = rect.width * rect.height * Mathf.Abs(scale.x * scale.y)
                / Mathf.Max(1f, canvasRect.width * canvasRect.height * Mathf.Abs(canvasScale.x * canvasScale.y));
            if (relativeArea > 0.4f)
            {
                return false;
            }
        }

        return true;
    }

    private static Material ResolveMaterial()
    {
        if (s_material != null || s_materialLoadFailed)
        {
            return s_material;
        }

        Shader shader = Resources.Load<Shader>(ShaderResourcePath);
        if (shader == null || !shader.isSupported)
        {
            s_materialLoadFailed = true;
            Debug.LogWarning($"[UIHologramButton] シェーダー Resources/{ShaderResourcePath} が使えません。全息影像の層は付けません。");
            return null;
        }

        s_material = new Material(shader) { name = "UIHologramButton (Shared)" };
        return s_material;
    }

    private void Awake()
    {
        _button = GetComponent<Button>();
        _target = _button != null ? _button.targetGraphic as Image : GetComponent<Image>();
        if (_target == null || ResolveMaterial() == null)
        {
            enabled = false;
            return;
        }

        var overlayObject = new GameObject(OverlayName, typeof(RectTransform), typeof(LayoutElement));
        overlayObject.GetComponent<LayoutElement>().ignoreLayout = true;
        _overlayRect = (RectTransform)overlayObject.transform;
        _overlayRect.SetParent(_target.transform, false);
        _overlayRect.anchorMin = Vector2.zero;
        _overlayRect.anchorMax = Vector2.one;
        _overlayRect.offsetMin = Vector2.zero;
        _overlayRect.offsetMax = Vector2.zero;
        // 文字やアイコン（ボタンの子）より奥、ボタンの絵のすぐ上に置く
        _overlayRect.SetAsFirstSibling();

        _overlay = overlayObject.AddComponent<Image>();
        _overlay.material = s_material;
        _overlay.raycastTarget = false;
        // 色はマテリアル側（_Color）で付ける。ボタンの子の Image を一括で白に戻すコードがあっても色が変わらないように
        _overlay.color = Color.white;

        _flickerSeed = Random.Range(0f, 100f);
        _nextGlitchTime = Time.unscaledTime + Random.Range(GlitchIntervalRange.x, GlitchIntervalRange.y);
        SyncShape();
    }

    private void OnDestroy()
    {
        if (_overlay != null)
        {
            Destroy(_overlay.gameObject);
        }
    }

    /// <inheritdoc />
    public void OnPointerDown(PointerEventData eventData)
    {
        if (_button != null && _button.IsInteractable())
        {
            StartGlitch();
        }
    }

    private void LateUpdate()
    {
        if (_overlay == null || _target == null)
        {
            return;
        }

        SyncShape();

        float now = Time.unscaledTime;
        if (now >= _nextGlitchTime)
        {
            StartGlitch();
        }

        bool glitching = now < _glitchUntil;
        float flicker = 1f - FlickerDepth * Mathf.PerlinNoise(_flickerSeed, now * 3f);
        if (glitching)
        {
            flicker *= 0.35f + 0.65f * Mathf.PerlinNoise(_flickerSeed, now * 60f);
        }

        bool interactable = _button == null || _button.IsInteractable();
        // 色ではなく CanvasRenderer のアルファで揺らす（毎フレームのメッシュ作り直しを避ける）
        // 暗くした項目（選ばれていない一覧の項目など）は、全息影像の光もそのぶん弱める
        Color targetColor = _target.color;
        float brightness = Mathf.Max(targetColor.r, Mathf.Max(targetColor.g, targetColor.b));
        _overlay.canvasRenderer.SetAlpha(targetColor.a * brightness * flicker * (interactable ? 1f : DisabledAlpha));
        Vector2 offset = new Vector2(glitching ? _glitchOffsetX : 0f, 0f);
        if (_overlayRect.anchoredPosition != offset)
        {
            _overlayRect.anchoredPosition = offset;
        }
    }

    private void StartGlitch()
    {
        float now = Time.unscaledTime;
        _glitchUntil = now + GlitchSeconds;
        _glitchOffsetX = Random.value < 0.5f ? -GlitchOffsetPixels : GlitchOffsetPixels;
        _nextGlitchTime = now + Random.Range(GlitchIntervalRange.x, GlitchIntervalRange.y);
    }

    // ボタンの絵の差し替え（選択中の絵など）にも追従する
    private void SyncShape()
    {
        bool visible = _target.enabled && _target.gameObject.activeInHierarchy;
        if (_overlay.enabled != visible)
        {
            _overlay.enabled = visible;
        }

        if (_overlay.sprite != _target.sprite)
        {
            _overlay.sprite = _target.sprite;
        }

        if (_overlay.type != _target.type)
        {
            _overlay.type = _target.type;
        }

        _overlay.preserveAspect = _target.preserveAspect;
        _overlay.fillCenter = _target.fillCenter;
        _overlay.pixelsPerUnitMultiplier = _target.pixelsPerUnitMultiplier;
        if (_target.type == Image.Type.Filled)
        {
            _overlay.fillMethod = _target.fillMethod;
            _overlay.fillOrigin = _target.fillOrigin;
            _overlay.fillClockwise = _target.fillClockwise;
            _overlay.fillAmount = _target.fillAmount;
        }
    }
}
