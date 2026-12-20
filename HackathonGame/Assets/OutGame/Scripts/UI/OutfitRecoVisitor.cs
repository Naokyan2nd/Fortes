using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 衣装画面の背景で、ときどきレコ（ターンテーブルの全身）が画面の上からふわふわと漂い下りて、下へ消えていく。
/// 背景（声紋）のすぐ手前に置くので、主人公や情報の表示より奥になり、何も隠さない。
/// レコが画面にいる間は、主人公（<see cref="HomeCharacterLiveRig"/>）の目線がレコを追う。
/// 絵はチュートリアルの会話のレコと同じもの（Resources/RecoFull）を、同じ配置で実行時に組み立てる。
/// </summary>
public sealed class OutfitRecoVisitor : MonoBehaviour
{
    private const string ResourceDir = "RecoFull/";

    // ターンテーブルの絵（1500x1150）の中での各部品の位置（チュートリアルの会話と同じ）
    private static readonly Vector2 TurntablePixels = new Vector2(1500f, 1150f);
    private static readonly Vector2 RecordCenterPixels = new Vector2(560f, 530f);
    private const float RecordDiameterPixels = 860f;
    private static readonly Vector2 TonearmPixels = new Vector2(288f, 908f);
    private static readonly Vector2 TonearmPivotPixels = new Vector2(209f, 179f);
    private static readonly Vector2 TonearmJointPixels = new Vector2(1240f, 230f);
    private static readonly Vector2 HologramCenterPixels = new Vector2(560f, 520f);
    private static readonly Vector2 HologramFacePixels = new Vector2(720f, 504f);
    private const float HologramFieldDiameterPixels = 760f;
    private static readonly Color EchoMagenta = new Color(1f, 0.35f, 0.95f, 0.45f);
    private static readonly Color EchoCyan = new Color(0.4f, 1f, 1f, 0.45f);
    private static readonly Color Glow = new Color(0.55f, 0.95f, 1f, 0.35f);
    private const float GlowScale = 1.14f;

    // 画面上のレコの横幅（Canvas 単位）
    private const float RecoWidth = 380f;

    // 次に来るまでの間隔（秒）・最初に来るまで・上から下まで漂う時間
    private static readonly Vector2 IdleRange = new Vector2(8f, 14f);
    private const float FirstVisitDelay = 3f;
    private static readonly Vector2 DriftSecondsRange = new Vector2(8f, 10f);
    // 漂う横の位置（Canvas の幅に対する割合、中心が 0）。主人公の右側
    private static readonly Vector2 DriftXRange = new Vector2(0.02f, 0.3f);
    private const float SwayPixels = 45f;
    private const float SwayDegrees = 7f;
    private const float RecordDegreesPerSecond = 40f;

    private RectTransform _canvasRect;
    private RectTransform _root;
    private RectTransform _record;
    private RectTransform _tonearm;
    private RectTransform _hologram;
    private Image _face;
    private Image _echoMagenta;
    private Image _echoCyan;
    private Image _glow;
    private Sprite _normal;
    private Sprite _blink;
    private Sprite[] _moods;

    private bool _drifting;
    private float _phaseStart;
    private float _phaseLength;
    private float _driftX;
    private float _seed;
    private float _nextBlink;
    private float _blinkUntil;
    private Sprite _mood;
    private float _moodUntil;
    private float _nextMood;

    /// <summary>
    /// 背景の画像のすぐ手前（同じ親の中）に、ときどき漂い下りてくるレコを置く。
    /// </summary>
    /// <param name="behind">これの直後に置く（背景・声紋）。主人公や情報はこれより後ろに描かれる。</param>
    public static OutfitRecoVisitor Create(Transform behind)
    {
        if (behind == null || !(behind.parent is RectTransform parent))
        {
            return null;
        }

        Canvas canvas = parent.GetComponentInParent<Canvas>();
        if (canvas == null)
        {
            return null;
        }

        var go = new GameObject("RecoVisitor", typeof(RectTransform));
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.SetSiblingIndex(behind.GetSiblingIndex() + 1);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = TurntablePixels * (RecoWidth / TurntablePixels.x);
        OutfitRecoVisitor visitor = go.AddComponent<OutfitRecoVisitor>();
        visitor._canvasRect = (RectTransform)canvas.rootCanvas.transform;
        visitor._root = rect;
        visitor.Build();
        return visitor;
    }

    private void Build()
    {
        float k = RecoWidth / TurntablePixels.x;
        _normal = Load("GUIDE_face_normal");
        _blink = Load("GUIDE_face_blink");
        _moods = new[] { Load("GUIDE_face_happy"), Load("GUIDE_face_wink") };

        var group = gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;

        // 本体 → 回るレコード → 回らない光沢 → 全息の表示面 → アーム → 全息の顔（チュートリアルと同じ重なり）
        AddImage(_root, "Body", Load("GUIDE_tt_body"), Vector2.zero, TurntablePixels * k, Color.white);
        Vector2 recordPosition = PixelToLocal(RecordCenterPixels, k);
        Vector2 recordSize = Vector2.one * RecordDiameterPixels * k;
        _record = AddImage(_root, "Record", Load("GUIDE_tt_record"), recordPosition, recordSize, Color.white).rectTransform;
        AddImage(_root, "Sheen", Load("GUIDE_tt_sheen"), recordPosition, recordSize, Color.white);
        AddImage(_root, "HologramField", Load("GUIDE_holo_field"), PixelToLocal(HologramCenterPixels, k),
            Vector2.one * HologramFieldDiameterPixels * k, Color.white);

        Image arm = AddImage(_root, "Tonearm", Load("GUIDE_tt_arm"), PixelToLocal(TonearmJointPixels, k), TonearmPixels * k, Color.white);
        _tonearm = arm.rectTransform;
        _tonearm.pivot = new Vector2(TonearmPivotPixels.x / TonearmPixels.x, 1f - TonearmPivotPixels.y / TonearmPixels.y);
        _tonearm.anchoredPosition = PixelToLocal(TonearmJointPixels, k);

        var hologramObject = new GameObject("Hologram", typeof(RectTransform));
        _hologram = (RectTransform)hologramObject.transform;
        _hologram.SetParent(_root, false);
        _hologram.anchorMin = _hologram.anchorMax = new Vector2(0.5f, 0.5f);
        _hologram.anchoredPosition = PixelToLocal(HologramCenterPixels, k);
        _hologram.sizeDelta = HologramFacePixels * k;
        _glow = AddImage(_hologram, "Glow", _normal, Vector2.zero, HologramFacePixels * k, Glow);
        _glow.rectTransform.localScale = Vector3.one * GlowScale;
        _echoMagenta = AddImage(_hologram, "EchoMagenta", _normal, Vector2.zero, HologramFacePixels * k, EchoMagenta);
        _echoCyan = AddImage(_hologram, "EchoCyan", _normal, Vector2.zero, HologramFacePixels * k, EchoCyan);
        _face = AddImage(_hologram, "Face", _normal, Vector2.zero, HologramFacePixels * k, Color.white);

        _seed = Random.value * 100f;
        StartIdle(FirstVisitDelay);
    }

    private void Update()
    {
        float now = Time.unscaledTime;
        float t = _phaseLength > 0f ? Mathf.Clamp01((now - _phaseStart) / _phaseLength) : 1f;
        if (!_drifting)
        {
            if (t >= 1f)
            {
                StartDrift(now);
            }

            return;
        }

        // 上の画面外から下の画面外へ、左右に揺れながらゆっくり漂い下りる
        Vector2 canvasSize = _canvasRect.rect.size;
        float margin = _root.rect.height * 0.6f;
        float top = canvasSize.y * 0.5f + margin;
        float bottom = -canvasSize.y * 0.5f - margin;
        float elapsed = now - _phaseStart;
        float y = Mathf.Lerp(top, bottom, Mathf.SmoothStep(0f, 1f, t) * 0.25f + t * 0.75f);
        float sway = Mathf.Sin(elapsed * 1.1f + _seed) * SwayPixels;
        _root.anchoredPosition = new Vector2(_driftX + sway, y);
        _root.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(elapsed * 0.9f + _seed) * SwayDegrees);
        _record.localRotation = Quaternion.Euler(0f, 0f, -elapsed * RecordDegreesPerSecond);
        _tonearm.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(elapsed * 1.7f) * 2.5f);

        UpdateFace(now, elapsed);
        if (IsOnScreen(canvasSize))
        {
            LookFromHeroine();
        }

        if (t >= 1f)
        {
            StartIdle(Random.Range(IdleRange.x, IdleRange.y));
        }
    }

    private bool IsOnScreen(Vector2 canvasSize)
    {
        float halfHeight = _root.rect.height * 0.5f;
        return Mathf.Abs(_root.anchoredPosition.y) < canvasSize.y * 0.5f + halfHeight * 0.5f;
    }

    // 主人公の目線をレコへ向ける（目線は少しの間だけ保たれるので、毎フレーム向け直す）
    private void LookFromHeroine()
    {
        Canvas canvas = _canvasRect.GetComponent<Canvas>();
        Camera camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        Vector2 screen = RectTransformUtility.WorldToScreenPoint(camera, _hologram.position);
        HomeCharacterLiveRig.LookAtScreenPointAll(screen);
    }

    private void UpdateFace(float now, float elapsed)
    {
        if (now >= _nextBlink)
        {
            _blinkUntil = now + 0.12f;
            _nextBlink = now + Random.Range(1.8f, 3.4f);
        }

        if (now >= _nextMood)
        {
            _mood = _moods[Random.Range(0, _moods.Length)];
            _moodUntil = now + 1.3f;
            _nextMood = now + Random.Range(3f, 5f);
        }

        Sprite sprite = now < _moodUntil && _mood != null ? _mood
            : now < _blinkUntil && _blink != null ? _blink
            : _normal;
        _face.sprite = _echoMagenta.sprite = _echoCyan.sprite = _glow.sprite = sprite;

        // 全息影像らしく、ふわっと浮いて、ときどき色がずれる
        Vector2 bob = new Vector2(0f, Mathf.Sin(elapsed * 2.2f + _seed) * 3f);
        float split = Mathf.PerlinNoise(now * 2.5f, _seed) > 0.78f ? 6f : 2f;
        _face.rectTransform.anchoredPosition = bob;
        _glow.rectTransform.anchoredPosition = bob;
        _echoMagenta.rectTransform.anchoredPosition = bob + new Vector2(-split, 0f);
        _echoCyan.rectTransform.anchoredPosition = bob + new Vector2(split, 0f);
    }

    private void StartIdle(float seconds)
    {
        _drifting = false;
        _phaseStart = Time.unscaledTime;
        _phaseLength = seconds;
        _root.gameObject.SetActive(true);
        // 待っている間は画面の外（上）に置いておく
        _root.anchoredPosition = new Vector2(0f, _canvasRect.rect.height + _root.rect.height);
    }

    private void StartDrift(float now)
    {
        _drifting = true;
        _phaseStart = now;
        _phaseLength = Random.Range(DriftSecondsRange.x, DriftSecondsRange.y);
        _driftX = Random.Range(DriftXRange.x, DriftXRange.y) * _canvasRect.rect.width;
        _nextBlink = now + Random.Range(0.8f, 2f);
        _nextMood = now + Random.Range(1.5f, 3f);
        _moodUntil = 0f;
    }

    private static Vector2 PixelToLocal(Vector2 pixel, float k)
    {
        return new Vector2(pixel.x - TurntablePixels.x * 0.5f, TurntablePixels.y * 0.5f - pixel.y) * k;
    }

    private static Image AddImage(RectTransform parent, string name, Sprite sprite, Vector2 position, Vector2 size, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        Image image = go.AddComponent<Image>();
        image.sprite = sprite;
        image.color = color;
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
