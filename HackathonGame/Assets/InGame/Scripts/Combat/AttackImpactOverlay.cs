using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 攻撃の着弾点に重ねる画面演出（閃光・衝撃波リング・交差する斬撃・集中線・火花）。
/// 実行時に専用のオーバーレイ Canvas と画像を作るので、シーン側の配線は要らない。
/// ヒットストップ中でも動くよう unscaled 時間で再生する。
/// </summary>
public sealed class AttackImpactOverlay : MonoBehaviour
{
    private const int CanvasSortingOrder = 120;
    private static readonly Color Pink = new Color(1f, 0.49f, 0.98f, 1f);
    private static readonly Color Cyan = new Color(0.37f, 0.9f, 0.9f, 1f);

    private static AttackImpactOverlay s_instance;
    private static Sprite s_ring;
    private static Sprite s_streak;
    private static Sprite s_speedLines;
    private static Sprite s_spark;

    private RectTransform _root;
    private Image _flash;

    /// <summary>
    /// 着弾演出を出す。
    /// </summary>
    /// <param name="worldPosition">着弾点（ワールド座標）。</param>
    /// <param name="target">着弾した対象（どのカメラに映っているかの判定に使う）。</param>
    /// <param name="strength">演出の強さ（1 が通常の攻撃、残響などは大きく）。</param>
    public static void Play(Vector3 worldPosition, GameObject target, float strength = 1f)
    {
        AttackImpactOverlay overlay = Ensure();
        Camera camera = FindCameraFor(target);
        if (camera == null)
        {
            return;
        }

        Vector3 screen = camera.WorldToScreenPoint(worldPosition);
        if (screen.z < 0f)
        {
            return;
        }

        RectTransformUtility.ScreenPointToLocalPointInRectangle(overlay._root, screen, null, out Vector2 local);
        overlay.PlayAt(local, Mathf.Max(0.3f, strength));
    }

    private static AttackImpactOverlay Ensure()
    {
        if (s_instance != null)
        {
            return s_instance;
        }

        var canvasObject = new GameObject("AttackImpactOverlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = CanvasSortingOrder;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(2256f, 1179f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        s_instance = canvasObject.AddComponent<AttackImpactOverlay>();
        s_instance._root = (RectTransform)canvasObject.transform;
        s_instance._flash = CreateImage(s_instance._root, "Flash", null, new Color(1f, 1f, 1f, 0f));
        RectTransform flashRect = s_instance._flash.rectTransform;
        flashRect.anchorMin = Vector2.zero;
        flashRect.anchorMax = Vector2.one;
        flashRect.offsetMin = Vector2.zero;
        flashRect.offsetMax = Vector2.zero;
        return s_instance;
    }

    private void OnDestroy()
    {
        DOTween.Kill(this);
        if (s_instance == this)
        {
            s_instance = null;
        }
    }

    private void PlayAt(Vector2 point, float strength)
    {
        EnsureSprites();

        // 画面全体の閃光（白からピンクへ抜ける）
        _flash.DOKill();
        _flash.color = new Color(1f, 1f, 1f, Mathf.Clamp01(0.22f * strength));
        _flash.DOColor(new Color(Pink.r, Pink.g, Pink.b, 0f), 0.18f).SetUpdate(true).SetTarget(this);

        // 集中線
        Image lines = CreateImage(_root, "SpeedLines", s_speedLines, new Color(1f, 1f, 1f, 0.75f));
        Place(lines, point, new Vector2(1500f, 1500f) * strength, Random.Range(0f, 360f));
        lines.rectTransform.localScale = Vector3.one * 0.7f;
        lines.rectTransform.DOScale(1.25f, 0.28f).SetEase(Ease.OutQuad).SetUpdate(true).SetTarget(this);
        FadeAndDestroy(lines, 0.28f, 0.05f);

        // 交差する斬撃（ピンクの光の上に白い芯）
        float baseAngle = Random.Range(20f, 40f) * (Random.value < 0.5f ? 1f : -1f);
        for (int i = 0; i < 2; i++)
        {
            float angle = baseAngle + (i == 0 ? 0f : -2f * baseAngle + Random.Range(-10f, 10f));
            Vector2 size = new Vector2(1000f * strength, 70f * Mathf.Sqrt(strength));
            Image glow = CreateImage(_root, "SlashGlow", s_streak, new Color(Pink.r, Pink.g, Pink.b, 0.85f));
            Place(glow, point, size * new Vector2(1f, 2.2f), angle);
            Image core = CreateImage(_root, "Slash", s_streak, Color.white);
            Place(core, point, size, angle);
            float delay = i * 0.05f;
            foreach (Image slash in new[] { glow, core })
            {
                slash.rectTransform.localScale = new Vector3(0f, 1f, 1f);
                slash.rectTransform.DOScaleX(1.15f, 0.09f).SetDelay(delay).SetEase(Ease.OutCubic).SetUpdate(true).SetTarget(this);
                slash.rectTransform.DOScaleY(0.2f, 0.22f).SetDelay(delay + 0.08f).SetUpdate(true).SetTarget(this);
                FadeAndDestroy(slash, 0.22f, delay + 0.08f);
            }
        }

        // 衝撃波リング（シアン → 少し遅れてピンク）
        for (int i = 0; i < 2; i++)
        {
            Image ring = CreateImage(_root, "Shockwave", s_ring, i == 0 ? Cyan : Pink);
            Place(ring, point, new Vector2(220f, 220f) * strength, 0f);
            ring.rectTransform.localScale = Vector3.one * 0.2f;
            float delay = i * 0.06f;
            ring.rectTransform.DOScale(2.6f, 0.4f).SetDelay(delay).SetEase(Ease.OutCubic).SetUpdate(true).SetTarget(this);
            FadeAndDestroy(ring, 0.4f, delay);
        }

        // 火花
        int sparks = Mathf.RoundToInt(10 * strength);
        for (int i = 0; i < sparks; i++)
        {
            float angle = Random.Range(0f, 360f);
            Vector2 dir = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
            Image spark = CreateImage(_root, "Spark", s_spark, i % 2 == 0 ? Color.white : Cyan);
            Place(spark, point, new Vector2(70f, 18f) * Random.Range(0.7f, 1.3f), angle);
            spark.rectTransform.DOAnchorPos(point + dir * Random.Range(220f, 420f) * strength, 0.35f)
                .SetEase(Ease.OutQuad).SetUpdate(true).SetTarget(this);
            FadeAndDestroy(spark, 0.35f, 0f);
        }
    }

    private void FadeAndDestroy(Image image, float duration, float delay)
    {
        image.DOFade(0f, duration).SetDelay(delay).SetEase(Ease.InQuad).SetUpdate(true).SetTarget(this)
            .OnComplete(() => Destroy(image.gameObject));
    }

    private static void Place(Image image, Vector2 point, Vector2 size, float angle)
    {
        RectTransform rect = image.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = point;
        rect.sizeDelta = size;
        rect.localRotation = Quaternion.Euler(0f, 0f, angle);
    }

    private static Image CreateImage(RectTransform parent, string name, Sprite sprite, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        Image image = go.GetComponent<Image>();
        image.sprite = sprite;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    // 着弾した対象を映しているカメラ（RenderTexture に描くカメラは除く）
    private static Camera FindCameraFor(GameObject target)
    {
        int layerBit = target != null ? 1 << target.layer : ~0;
        Camera best = null;
        foreach (Camera camera in Camera.allCameras)
        {
            if (camera.targetTexture == null && (camera.cullingMask & layerBit) != 0
                && (best == null || camera.depth > best.depth))
            {
                best = camera;
            }
        }

        return best != null ? best : Camera.main;
    }

    // ---------------------------------------------------------------- 実行時に作る画像

    private static void EnsureSprites()
    {
        if (s_ring != null)
        {
            return;
        }

        s_ring = MakeSprite(256, (u, v) =>
        {
            float r = Mathf.Sqrt(u * u + v * v);
            return Mathf.Clamp01(1f - Mathf.Abs(r - 0.82f) / 0.08f);
        });
        s_streak = MakeSprite(256, (u, v) =>
        {
            // 中央が太く両端が細いレンズ形
            float halfWidth = 1f - u * u;
            return Mathf.Clamp01((halfWidth - Mathf.Abs(v)) / 0.25f) * halfWidth;
        });
        s_spark = MakeSprite(64, (u, v) => Mathf.Clamp01(1f - Mathf.Abs(u) - Mathf.Abs(v) * 2.5f));
        s_speedLines = MakeSprite(512, (u, v) =>
        {
            // 中心は抜いて、外へ向かう細い線の束
            float r = Mathf.Sqrt(u * u + v * v);
            if (r < 0.35f || r > 1f)
            {
                return 0f;
            }

            float angle = Mathf.Atan2(v, u);
            float line = Mathf.Pow(Mathf.Abs(Mathf.Sin(angle * 23f + Mathf.Sin(angle * 7f) * 2f)), 40f);
            return line * Mathf.Clamp01((r - 0.35f) / 0.2f) * Mathf.Clamp01((1f - r) / 0.15f);
        });
    }

    private static Sprite MakeSprite(int size, System.Func<float, float, float> alpha)
    {
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
        };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f;
                float v = (y + 0.5f) / size * 2f - 1f;
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha(u, v) * 255f));
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
    }
}
