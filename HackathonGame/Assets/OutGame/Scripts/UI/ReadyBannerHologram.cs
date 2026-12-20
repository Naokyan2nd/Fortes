using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Ready 画面左上の帯（ReadyBanner）を、全息影像ふう（透けない）の電光掲示にする。
/// 帯の絵は文字を消した全息影像ふうのものに差し替え、その上を「レコの表情 → 準備はいい？ → レコの表情 → …」が
/// 帯の傾きのまま並んで流れていく。表情はそれぞれまばたきし、ときどき笑顔・ウインクになる。
/// 絵は Resources/ReadyBanner（帯・文字は READY_top から作ったもの、表情はチュートリアルのレコと同じ）。
/// </summary>
public sealed class ReadyBannerHologram : MonoBehaviour
{
    private const string ResourceDir = "ReadyBanner/";

    // READY_top（帯の部分 2053x404）の中での位置。帯は右上がり（横 600 で 104 上がる）
    private static readonly Vector2 BannerSize = new Vector2(2053f, 404f);
    private const float StripAngle = 9.83f;
    private static readonly Vector2 StripStartPixel = new Vector2(0f, 241.5f);

    // 流れる並び（帯に沿った長さ）：表情・文字・表情・文字…
    private const float DiscSize = 190f;
    private static readonly Vector2 FaceSize = new Vector2(200f, 140f);
    private const float TextHeight = 170f;
    private const float Gap = 70f;
    // 画面の左端（帯の始まり）より手前に流れ切ったら、列の最後へ回す
    private const float WrapBehind = -400f;
    private const float RunLength = 2600f;
    private const float ScrollSpeed = 150f;
    // 帯の始まり（左端）より手前の並びは隠す（帯が飛んでいく時に帯の外に見えないように）。この幅で消える
    private const float StartFade = 160f;

    private sealed class Face
    {
        public Image Main;
        public Image EchoMagenta;
        public Image EchoCyan;
        public float NextBlink;
        public float BlinkUntil;
        public float NextMood;
        public float MoodUntil;
        public Sprite Mood;
        public float Phase;
    }

    private RectTransform _run;
    private readonly List<RectTransform> _items = new List<RectTransform>();
    private readonly List<CanvasGroup> _itemGroups = new List<CanvasGroup>();
    private readonly List<Face> _faces = new List<Face>();
    private float _period;
    private Sprite _normal;
    private Sprite _blink;
    private Sprite[] _moods;

    public static ReadyBannerHologram Attach(Image banner)
    {
        if (banner == null)
        {
            return null;
        }

        ReadyBannerHologram view = banner.GetComponent<ReadyBannerHologram>();
        if (view != null)
        {
            return view;
        }

        Texture2D strip = Resources.Load<Texture2D>(ResourceDir + "banner_holo");
        Sprite text = Load("text_tile");
        if (strip == null || text == null)
        {
            Debug.LogWarning($"[ReadyBannerHologram] Resources/{ResourceDir} の絵が見つかりません。");
            return null;
        }

        view = banner.gameObject.AddComponent<ReadyBannerHologram>();
        view.Build(banner, strip, text);
        return view;
    }

    private void Build(Image banner, Texture2D strip, Sprite text)
    {
        // 帯：元の絵と同じ範囲（READY_top は画像の上の部分）を切り出す
        Rect area = new Rect(0f, 0f, 1f, 1f);
        if (banner.sprite != null && banner.sprite.texture != null)
        {
            Rect r = banner.sprite.rect;
            Texture t = banner.sprite.texture;
            area = new Rect(r.x / t.width, r.y / t.height, r.width / t.width, r.height / t.height);
        }

        banner.sprite = Sprite.Create(strip,
            new Rect(area.x * strip.width, area.y * strip.height, area.width * strip.width, area.height * strip.height),
            new Vector2(0.5f, 0.5f), 100f);

        _normal = Load("face_normal");
        _blink = Load("face_blink");
        _moods = new[] { Load("face_happy"), Load("face_wink") };
        Sprite discBack = Load("disc_bg");
        Sprite disc = Load("holo_field");

        // 帯の中心線に沿った列（帯と同じ傾き）。子は列の x 方向に並ぶ
        _run = NewRect("ReadyRun", transform);
        _run.anchoredPosition = PixelToLocal(StripStartPixel);
        _run.localRotation = Quaternion.Euler(0f, 0f, StripAngle);

        float textWidth = text.rect.width * (TextHeight / text.rect.height);
        float x = 0f;
        while (x < RunLength - WrapBehind)
        {
            RectTransform faceRoot = NewRect("Reco", _run);
            faceRoot.sizeDelta = Vector2.one * DiscSize;
            AddImage(NewRect("DiscBack", faceRoot), discBack, Vector2.one * DiscSize * 0.97f);
            AddImage(NewRect("Disc", faceRoot), disc, Vector2.one * DiscSize);
            var face = new Face
            {
                EchoMagenta = AddImage(NewRect("EchoMagenta", faceRoot), _normal, FaceSize),
                EchoCyan = AddImage(NewRect("EchoCyan", faceRoot), _normal, FaceSize),
                Main = AddImage(NewRect("Face", faceRoot), _normal, FaceSize),
                NextBlink = Random.Range(0.5f, 3.5f),
                NextMood = Random.Range(3f, 9f),
                Phase = Random.value * Mathf.PI * 2f,
            };
            face.EchoMagenta.color = new Color(1f, 0.35f, 0.85f, 0.55f);
            face.EchoCyan.color = new Color(0.35f, 0.95f, 1f, 0.55f);
            _faces.Add(face);
            Place(faceRoot, ref x, DiscSize);

            RectTransform textRect = NewRect("ReadyText", _run);
            AddImage(textRect, text, new Vector2(textWidth, TextHeight));
            Place(textRect, ref x, textWidth);
        }

        _period = x;
        // 左端から並び始めるよう、全体を後ろへずらしておく
        foreach (RectTransform item in _items)
        {
            item.anchoredPosition += new Vector2(WrapBehind, 0f);
        }
    }

    private void Place(RectTransform item, ref float x, float width)
    {
        item.anchoredPosition = new Vector2(x + width * 0.5f, 0f);
        x += width + Gap;
        _items.Add(item);
        CanvasGroup group = item.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        _itemGroups.Add(group);
    }

    private void Update()
    {
        if (_run == null)
        {
            return;
        }

        float now = Time.unscaledTime;
        float shift = ScrollSpeed * Time.unscaledDeltaTime;

        // 列ごと左へ流し、左端の向こうへ出たものは最後尾へ
        for (int i = 0; i < _items.Count; i++)
        {
            RectTransform item = _items[i];
            Vector2 p = item.anchoredPosition;
            p.x -= shift;
            if (p.x + item.sizeDelta.x * 0.5f < WrapBehind)
            {
                p.x += _period;
            }

            item.anchoredPosition = p;
            _itemGroups[i].alpha = Mathf.Clamp01(p.x / StartFade);
        }

        foreach (Face face in _faces)
        {
            UpdateFace(face, now);
        }
    }

    // 表情：ふだんはまばたき、ときどき笑顔・ウインク。ふわっと浮き、ときどき色ずれが大きくなる
    private void UpdateFace(Face face, float now)
    {
        if (now >= face.NextMood && _moods.Length > 0)
        {
            face.Mood = _moods[Random.Range(0, _moods.Length)];
            face.MoodUntil = now + 1.4f;
            face.NextMood = now + Random.Range(5f, 10f);
        }

        if (now >= face.NextBlink)
        {
            face.BlinkUntil = now + 0.12f;
            face.NextBlink = now + Random.Range(2.5f, 4.5f);
        }

        Sprite sprite = now < face.MoodUntil && face.Mood != null ? face.Mood
            : now < face.BlinkUntil && _blink != null ? _blink
            : _normal;
        face.Main.sprite = face.EchoMagenta.sprite = face.EchoCyan.sprite = sprite;

        Vector2 bob = new Vector2(0f, Mathf.Sin(now * 2f + face.Phase) * 3f);
        float split = Mathf.PerlinNoise(now * 2.5f, face.Phase) > 0.8f ? 7f : 2.5f;
        face.Main.rectTransform.anchoredPosition = bob;
        face.EchoMagenta.rectTransform.anchoredPosition = bob + new Vector2(-split, 0f);
        face.EchoCyan.rectTransform.anchoredPosition = bob + new Vector2(split, 0f);
    }

    // READY_top の帯の画素位置（左上原点）→ 帯の RectTransform のローカル座標
    private Vector2 PixelToLocal(Vector2 pixel)
    {
        Vector2 size = ((RectTransform)transform).rect.size;
        Vector2 scale = new Vector2(size.x / BannerSize.x, size.y / BannerSize.y);
        return new Vector2((pixel.x - BannerSize.x * 0.5f) * scale.x, (BannerSize.y * 0.5f - pixel.y) * scale.y);
    }

    private static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        return rect;
    }

    private static Image AddImage(RectTransform rect, Sprite sprite, Vector2 size)
    {
        rect.sizeDelta = size;
        Image image = rect.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.raycastTarget = false;
        return image;
    }

    private static Sprite Load(string name)
    {
        Texture2D texture = Resources.Load<Texture2D>(ResourceDir + name);
        return texture != null
            ? Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f)
            : null;
    }
}
