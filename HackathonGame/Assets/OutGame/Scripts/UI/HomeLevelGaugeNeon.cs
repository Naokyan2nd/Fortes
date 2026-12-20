using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Home 左上の経験値メーター（レコ風）を、ゲームの配色（シアン → 紫 → ピンク）のネオンにする。
/// ・経験値のスロットを描き直す：埋まったスロットは光るカプセルで、弧に沿ってシアンからピンクへ色が移る。
///   空のスロットは暗いカプセルに細いシアンの縁。一番新しく埋まったスロットは脈打ち、ときどき光が端から端へ流れる。
/// ・レコード面に、ゆっくり回るレコードの反射と細い溝を重ねる。
/// 絵は実行時に作るので、元の画像・オブジェクトには手を入れない。
/// </summary>
public sealed class HomeLevelGaugeNeon : MonoBehaviour
{
    // スロットの元画像（68x85 / 65x88）の中のカプセルの位置・向き・大きさ（画像のピクセル、y は下向き）
    private static readonly Vector2 FilledSize = new Vector2(68f, 85f);
    private static readonly Vector2 FilledCenter = new Vector2(30.9f, 42f);
    private const float FilledAngle = 123f;
    private static readonly Vector2 EmptySize = new Vector2(65f, 88f);
    private static readonly Vector2 EmptyCenter = new Vector2(31.9f, 43.8f);
    private const float EmptyAngle = 114.6f;
    private const float PillLength = 66f;
    private const float PillWidth = 21f;
    private const int SpriteScale = 4;

    private static readonly Color Cyan = new Color(0.37f, 0.9f, 0.95f, 1f);
    private static readonly Color Violet = new Color(0.62f, 0.46f, 1f, 1f);
    private static readonly Color Pink = new Color(1f, 0.45f, 0.93f, 1f);

    private const float PulseSpeed = 5f;
    private static readonly Vector2 SweepIntervalRange = new Vector2(3.5f, 6f);
    private const float SweepSecondsPerSlot = 0.035f;
    private const float SheenDegreesPerSecond = 22f;
    // レコード面の半径（スロットの輪の半径に対する割合）
    private const float RecordRadiusRatio = 0.74f;

    private static Sprite s_filled;
    private static Sprite s_empty;
    private static Sprite s_sheen;

    private readonly List<Image> _filledImages = new List<Image>();
    private readonly List<Color> _filledColors = new List<Color>();
    private RectTransform _sheen;
    private float _nextSweep;
    private float _sweepStart = -100f;

    /// <summary>メーターにネオンの見た目を付ける（レコード面の反射を置く）。スロットは <see cref="StyleSlots"/> で後から描き直す。</summary>
    /// <param name="levelGauge">メーター（レコ風の土台）。</param>
    /// <param name="slotPivot">スロットの輪の中心（ExpSlotPivot）。</param>
    /// <param name="slotTemplate">スロットのテンプレート（輪の半径を測るのに使う）。</param>
    public static HomeLevelGaugeNeon Apply(RectTransform levelGauge, RectTransform slotPivot, RectTransform slotTemplate)
    {
        if (levelGauge == null)
        {
            return null;
        }

        HomeLevelGaugeNeon neon = levelGauge.GetComponent<HomeLevelGaugeNeon>();
        if (neon == null)
        {
            neon = levelGauge.gameObject.AddComponent<HomeLevelGaugeNeon>();
        }

        neon.BuildSheen(levelGauge, slotPivot, slotTemplate);
        neon._nextSweep = Time.unscaledTime + Random.Range(SweepIntervalRange.x, SweepIntervalRange.y);
        return neon;
    }

    /// <summary>複製し終えたスロットを描き直す（輪を作り直すたびに呼ぶ）。並び順は弧の始まりから終わりへ。</summary>
    public void StyleSlots(IReadOnlyList<GameObject> empties, IReadOnlyList<GameObject> filleds)
    {
        EnsureSprites();
        _filledImages.Clear();
        _filledColors.Clear();
        int count = filleds.Count;
        for (int i = 0; i < count; i++)
        {
            if (i < empties.Count && empties[i] != null && empties[i].TryGetComponent(out Image empty))
            {
                empty.sprite = s_empty;
                empty.color = Color.white;
                empty.preserveAspect = true;
            }

            if (filleds[i] == null || !filleds[i].TryGetComponent(out Image filled))
            {
                continue;
            }

            float t = count > 1 ? i / (float)(count - 1) : 0f;
            Color color = t < 0.5f
                ? Color.Lerp(Cyan, Violet, t * 2f)
                : Color.Lerp(Violet, Pink, (t - 0.5f) * 2f);
            filled.sprite = s_filled;
            filled.preserveAspect = true;
            filled.color = color;
            _filledImages.Add(filled);
            _filledColors.Add(color);
        }
    }

    private void Update()
    {
        float now = Time.unscaledTime;
        if (_sheen != null)
        {
            _sheen.localRotation = Quaternion.Euler(0f, 0f, -now * SheenDegreesPerSecond);
        }

        if (_filledImages.Count == 0)
        {
            return;
        }

        // 一番新しく埋まったスロット（埋まっている中で最後のもの）
        int leading = -1;
        for (int i = _filledImages.Count - 1; i >= 0; i--)
        {
            if (_filledImages[i] != null && _filledImages[i].gameObject.activeInHierarchy)
            {
                leading = i;
                break;
            }
        }

        if (leading >= 0 && now >= _nextSweep)
        {
            _sweepStart = now;
            _nextSweep = now + Random.Range(SweepIntervalRange.x, SweepIntervalRange.y) + leading * SweepSecondsPerSlot;
        }

        float sweepHead = (now - _sweepStart) / SweepSecondsPerSlot;
        float pulse = 0.5f + 0.5f * Mathf.Sin(now * PulseSpeed);
        for (int i = 0; i <= leading; i++)
        {
            Image image = _filledImages[i];
            if (image == null)
            {
                continue;
            }

            // 流れる光：先頭付近だけ白っぽく明るく
            float sweep = Mathf.Clamp01(1f - Mathf.Abs(sweepHead - i) / 2.5f);
            float lift = sweep * 0.6f;
            if (i == leading)
            {
                lift = Mathf.Max(lift, 0.25f + 0.35f * pulse);
            }

            Color baseColor = _filledColors[i];
            image.color = Color.Lerp(baseColor, Color.white, lift);
        }
    }

    // レコード面の上に、ゆっくり回る反射（向かい合う 2 つの光の扇）と細い溝を重ねる
    private void BuildSheen(RectTransform levelGauge, RectTransform slotPivot, RectTransform slotTemplate)
    {
        if (_sheen != null || slotPivot == null)
        {
            return;
        }

        EnsureSprites();
        float ringRadius = slotTemplate != null ? slotTemplate.anchoredPosition.magnitude : 450f;
        float radius = ringRadius * RecordRadiusRatio * slotPivot.localScale.x;

        var go = new GameObject("RecordSheen", typeof(RectTransform));
        _sheen = (RectTransform)go.transform;
        _sheen.SetParent(levelGauge, false);
        // メーターの土台のすぐ上（スロット・文字より奥）
        _sheen.SetAsFirstSibling();
        _sheen.anchorMin = _sheen.anchorMax = slotPivot.anchorMin;
        _sheen.anchoredPosition = slotPivot.anchoredPosition;
        _sheen.sizeDelta = Vector2.one * radius * 2f;
        Image image = go.AddComponent<Image>();
        image.sprite = s_sheen;
        image.raycastTarget = false;
        image.color = new Color(0.75f, 0.9f, 1f, 1f);
    }

    // ---------------------------------------------------------------- 実行時に作る画像

    private static void EnsureSprites()
    {
        if (s_filled != null)
        {
            return;
        }

        // 埋まったスロット：白い芯＋柔らかい光（色は Image の色で付ける）
        s_filled = MakeSprite(FilledSize, (p) =>
        {
            float d = PillDistance(p, FilledCenter, FilledAngle);
            float core = Mathf.Clamp01(1f - d / 1.2f);
            float glow = Mathf.Pow(Mathf.Clamp01(1f - d / 9f), 2f) * 0.55f;
            return new Color(1f, 1f, 1f, Mathf.Max(core, glow));
        });

        // 空のスロット：暗い芯＋細いシアンの縁
        s_empty = MakeSprite(EmptySize, (p) =>
        {
            float d = PillDistance(p, EmptyCenter, EmptyAngle);
            float inside = Mathf.Clamp01(-d / 1.2f + 0.5f);
            float rim = Mathf.Clamp01(1f - Mathf.Abs(d + 1f) / 1.6f);
            Color dark = new Color(0.04f, 0.05f, 0.12f, 0.88f * inside);
            Color edge = new Color(Cyan.r, Cyan.g, Cyan.b, 0.6f * rim);
            float a = edge.a + dark.a * (1f - edge.a);
            if (a <= 0f)
            {
                return new Color(0f, 0f, 0f, 0f);
            }

            Color rgb = (edge * edge.a + dark * dark.a * (1f - edge.a)) / a;
            return new Color(rgb.r, rgb.g, rgb.b, a);
        });

        // レコードの反射：向かい合う 2 つの扇と、ごく薄い同心円の溝
        const int sheenSize = 512;
        var texture = new Texture2D(sheenSize, sheenSize, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color32[sheenSize * sheenSize];
        for (int y = 0; y < sheenSize; y++)
        {
            for (int x = 0; x < sheenSize; x++)
            {
                float u = (x + 0.5f) / sheenSize * 2f - 1f;
                float v = (y + 0.5f) / sheenSize * 2f - 1f;
                float r = Mathf.Sqrt(u * u + v * v);
                if (r >= 1f)
                {
                    continue;
                }

                float angle = Mathf.Atan2(v, u);
                float fan = Mathf.Pow(Mathf.Abs(Mathf.Cos(angle)), 10f) * 0.16f;
                float grooves = (0.5f + 0.5f * Mathf.Sin(r * 140f)) * 0.035f;
                // 中心（レーベル）と縁では消す
                float radial = Mathf.Clamp01((r - 0.3f) / 0.15f) * Mathf.Clamp01((1f - r) / 0.06f);
                float alpha = (fan + grooves) * radial;
                pixels[y * sheenSize + x] = new Color(1f, 1f, 1f, alpha);
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        s_sheen = Sprite.Create(texture, new Rect(0f, 0f, sheenSize, sheenSize), new Vector2(0.5f, 0.5f), 100f);
    }

    // カプセル（中心・向き・長さ・太さ）の縁までの距離（元画像のピクセル単位。内側は負）
    private static float PillDistance(Vector2 p, Vector2 center, float angleDegrees)
    {
        float a = angleDegrees * Mathf.Deg2Rad;
        Vector2 axis = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
        Vector2 local = p - center;
        float along = Vector2.Dot(local, axis);
        float across = local.x * -axis.y + local.y * axis.x;
        float halfSegment = Mathf.Max(0f, PillLength * 0.5f - PillWidth * 0.5f);
        float clamped = Mathf.Clamp(along, -halfSegment, halfSegment);
        float dx = along - clamped;
        return Mathf.Sqrt(dx * dx + across * across) - PillWidth * 0.5f;
    }

    // 元画像と同じ大きさ（の SpriteScale 倍の解像度）の画像を作る。p は元画像のピクセル座標（y は下向き）
    private static Sprite MakeSprite(Vector2 size, System.Func<Vector2, Color> color)
    {
        int width = Mathf.RoundToInt(size.x) * SpriteScale;
        int height = Mathf.RoundToInt(size.y) * SpriteScale;
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color32[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                var p = new Vector2((x + 0.5f) / SpriteScale, size.y - (y + 0.5f) / SpriteScale);
                pixels[y * width + x] = color(p);
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0f, 0f, width, height), new Vector2(0.5f, 0.5f), 100f * SpriteScale);
    }
}
