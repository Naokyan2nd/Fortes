using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 回復の画面演出：主人公の周りから音符があふれ、らせんを描いて揺れながら立ちのぼる（足元には柔らかい光の輪ときらめき）。
/// 画像は Resources/HealNotes から読み込み、専用のオーバーレイ Canvas を実行時に作る（シーン側の配線は要らない）。
/// </summary>
public sealed class HealNoteOverlay : MonoBehaviour
{
    private const string ResourceFolder = "HealNotes/";
    private const int CanvasSortingOrder = 119;

    private static readonly Color[] NoteColors =
    {
        new Color(0.55f, 1f, 0.6f, 1f),
        new Color(0.37f, 0.9f, 0.9f, 1f),
        new Color(1f, 0.55f, 0.95f, 1f),
        new Color(0.85f, 1f, 0.55f, 1f),
    };

    private static HealNoteOverlay s_instance;
    private static Sprite[] s_notes;
    private static Sprite s_sparkle;
    private static Sprite s_ring;

    private RectTransform _root;

    /// <summary>
    /// 回復演出を出す。
    /// </summary>
    /// <param name="worldPosition">主人公の回復の中心（ワールド座標）。</param>
    /// <param name="target">主人公（どのカメラに映っているかの判定に使う）。</param>
    /// <param name="allPerfect">ALL PERFECT なら音符を増やして派手にする。</param>
    public static void Play(Vector3 worldPosition, GameObject target, bool allPerfect)
    {
        HealNoteOverlay overlay = Ensure();
        if (overlay == null)
        {
            return;
        }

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
        overlay.PlayAt(local, allPerfect);
    }

    private static HealNoteOverlay Ensure()
    {
        if (s_instance != null)
        {
            return s_instance;
        }

        if (!LoadSprites())
        {
            return null;
        }

        var canvasObject = new GameObject("HealNoteOverlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = CanvasSortingOrder;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(2256f, 1179f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        s_instance = canvasObject.AddComponent<HealNoteOverlay>();
        s_instance._root = (RectTransform)canvasObject.transform;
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

    private void PlayAt(Vector2 center, bool allPerfect)
    {
        // 足元から広がる光の輪
        Image ring = CreateImage("HealRing", s_ring, new Color(0.55f, 1f, 0.6f, 0.9f), center + new Vector2(0f, -120f), new Vector2(360f, 120f));
        ring.rectTransform.localScale = Vector3.one * 0.3f;
        ring.rectTransform.DOScale(1.6f, 0.7f).SetEase(Ease.OutCubic).SetUpdate(true).SetTarget(this);
        FadeAndDestroy(ring, 0.7f, 0.1f);

        // 音符：主人公の周りからあふれ、揺れながら立ちのぼる
        int count = allPerfect ? 22 : 14;
        for (int i = 0; i < count; i++)
        {
            float delay = i * 0.045f + Random.Range(0f, 0.05f);
            float angle = i * 137.5f * Mathf.Deg2Rad;
            Vector2 start = center + new Vector2(Mathf.Cos(angle) * Random.Range(60f, 170f), Random.Range(-150f, 40f));
            float rise = Random.Range(260f, 420f) * (allPerfect ? 1.2f : 1f);
            float sway = Random.Range(28f, 60f) * (Random.value < 0.5f ? 1f : -1f);
            float size = Random.Range(56f, 92f) * (allPerfect ? 1.1f : 1f);
            float duration = Random.Range(1.1f, 1.5f);
            Sprite sprite = s_notes[Random.Range(0, s_notes.Length)];
            Color color = NoteColors[i % NoteColors.Length];

            Image note = CreateImage("HealNote", sprite, new Color(color.r, color.g, color.b, 0f), start, new Vector2(size, size));
            RectTransform rect = note.rectTransform;
            rect.localScale = Vector3.zero;
            rect.localRotation = Quaternion.Euler(0f, 0f, Random.Range(-20f, 20f));
            rect.DOScale(1f, 0.25f).SetDelay(delay).SetEase(Ease.OutBack).SetUpdate(true).SetTarget(this);
            note.DOFade(1f, 0.15f).SetDelay(delay).SetUpdate(true).SetTarget(this);

            // 上へ昇りつつ、左右に S 字に揺れる
            float phase = Random.Range(0f, Mathf.PI * 2f);
            DOTween.To(() => 0f, t =>
                {
                    rect.anchoredPosition = start + new Vector2(Mathf.Sin(t * Mathf.PI * 2f + phase) * sway, t * rise);
                }, 1f, duration)
                .SetDelay(delay).SetEase(Ease.OutSine).SetUpdate(true).SetTarget(this);
            rect.DOLocalRotate(new Vector3(0f, 0f, Random.Range(-25f, 25f)), duration * 0.5f)
                .SetDelay(delay).SetLoops(2, LoopType.Yoyo).SetUpdate(true).SetTarget(this);
            FadeAndDestroy(note, duration * 0.45f, delay + duration * 0.55f);
        }

        // きらめき
        int sparkles = allPerfect ? 10 : 6;
        for (int i = 0; i < sparkles; i++)
        {
            float delay = Random.Range(0.1f, 0.6f);
            Vector2 position = center + new Vector2(Random.Range(-200f, 200f), Random.Range(-80f, 260f));
            Image sparkle = CreateImage("HealSparkle", s_sparkle, Color.white, position, Vector2.one * Random.Range(40f, 80f));
            sparkle.rectTransform.localScale = Vector3.zero;
            sparkle.rectTransform.DOScale(1f, 0.2f).SetDelay(delay).SetEase(Ease.OutBack).SetUpdate(true).SetTarget(this);
            FadeAndDestroy(sparkle, 0.35f, delay + 0.25f);
        }
    }

    private void FadeAndDestroy(Image image, float duration, float delay)
    {
        image.DOFade(0f, duration).SetDelay(delay).SetUpdate(true).SetTarget(this)
            .OnComplete(() => Destroy(image.gameObject));
    }

    private Image CreateImage(string name, Sprite sprite, Color color, Vector2 position, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        RectTransform rect = (RectTransform)go.transform;
        rect.SetParent(_root, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        Image image = go.GetComponent<Image>();
        image.sprite = sprite;
        image.color = color;
        image.preserveAspect = true;
        image.raycastTarget = false;
        return image;
    }

    private static bool LoadSprites()
    {
        if (s_notes != null)
        {
            return true;
        }

        Sprite eighth = LoadSprite("note_eighth");
        Sprite beamed = LoadSprite("note_beamed");
        s_sparkle = LoadSprite("sparkle");
        if (eighth == null)
        {
            return false;
        }

        s_notes = beamed != null ? new[] { eighth, eighth, beamed } : new[] { eighth };
        s_ring = MakeRingSprite();
        return true;
    }

    // Resources の画像は取り込み設定に関わらず使えるよう、テクスチャから Sprite を作る
    private static Sprite LoadSprite(string name)
    {
        Texture2D texture = Resources.Load<Texture2D>(ResourceFolder + name);
        if (texture == null)
        {
            Debug.LogWarning($"[HealNoteOverlay] Resources/{ResourceFolder}{name} が見つかりません。");
            return null;
        }

        return Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f);
    }

    private static Sprite MakeRingSprite()
    {
        const int size = 256;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f;
                float v = (y + 0.5f) / size * 2f - 1f;
                float r = Mathf.Sqrt(u * u + v * v);
                float a = Mathf.Clamp01(1f - Mathf.Abs(r - 0.8f) / 0.2f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * a * 255f));
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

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
}
