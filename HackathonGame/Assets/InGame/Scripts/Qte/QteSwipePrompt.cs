using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 払いノーツ用の矢印画像（上向きのくの字）。画像アセットを持たずに実行時に作る。
/// </summary>
public static class QteArrowSprite
{
    private const int Size = 128;
    private static Sprite s_sprite;
    private static Sprite s_ring;

    /// <summary>残り時間を示す輪（Image の Radial 塗りで減らす）。</summary>
    public static Sprite GetRing()
    {
        if (s_ring != null)
        {
            return s_ring;
        }

        const int ringSize = 256;
        var texture = new Texture2D(ringSize, ringSize, TextureFormat.RGBA32, false)
        {
            name = "QteRing (runtime)",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
        };
        var pixels = new Color32[ringSize * ringSize];
        for (int y = 0; y < ringSize; y++)
        {
            for (int x = 0; x < ringSize; x++)
            {
                float u = (x + 0.5f) / ringSize * 2f - 1f;
                float v = (y + 0.5f) / ringSize * 2f - 1f;
                float r = Mathf.Sqrt(u * u + v * v);
                float a = Mathf.Clamp01(1f - Mathf.Abs(r - 0.86f) / 0.07f);
                pixels[y * ringSize + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        s_ring = Sprite.Create(texture, new Rect(0f, 0f, ringSize, ringSize), new Vector2(0.5f, 0.5f), 100f);
        return s_ring;
    }

    /// <summary>上向き矢印のスプライト（共有）。</summary>
    public static Sprite Get()
    {
        if (s_sprite != null)
        {
            return s_sprite;
        }

        var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
        {
            name = "QteArrow (runtime)",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
        };
        var pixels = new Color32[Size * Size];
        // くの字の 2 本の線（頂点 → 左下、頂点 → 右下）までの距離で塗る
        Vector2 apex = new Vector2(0.5f, 0.82f);
        Vector2 left = new Vector2(0.14f, 0.36f);
        Vector2 right = new Vector2(0.86f, 0.36f);
        const float halfThickness = 0.085f;
        const float feather = 0.02f;
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                Vector2 p = new Vector2((x + 0.5f) / Size, (y + 0.5f) / Size);
                float d = Mathf.Min(DistanceToSegment(p, apex, left), DistanceToSegment(p, apex, right));
                float a = Mathf.Clamp01((halfThickness - d) / feather + 0.5f);
                pixels[y * Size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        s_sprite = Sprite.Create(texture, new Rect(0f, 0f, Size, Size), new Vector2(0.5f, 0.5f), 100f);
        s_sprite.name = "QteArrow (runtime)";
        return s_sprite;
    }

    /// <summary>上向き矢印を <paramref name="direction"/> へ向ける Z 回転（度）。</summary>
    public static float ToDegrees(QteSwipeDirection direction)
    {
        switch (direction)
        {
            case QteSwipeDirection.Left:
                return 90f;
            case QteSwipeDirection.Down:
                return 180f;
            case QteSwipeDirection.Right:
                return -90f;
            default:
                return 0f;
        }
    }

    private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
        return Vector2.Distance(p, a + ab * t);
    }
}

/// <summary>
/// 技術ノーツの矢印列。判定ラインの上に並べ、今払うべき矢印を光らせる。
/// </summary>
public sealed class QteTechnicalPrompt
{
    private static readonly Color PendingColor = new Color(1f, 1f, 1f, 0.45f);
    private static readonly Color CurrentColor = new Color(1f, 0.49f, 0.98f, 1f);
    private static readonly Color DoneColor = new Color(0.37f, 0.9f, 0.9f, 1f);
    private static readonly Color WrongColor = new Color(1f, 0.25f, 0.3f, 1f);

    private readonly RectTransform _root;
    private readonly Image[] _arrows;
    private readonly QteSwipeDirection[] _directions;
    private readonly float _arrowSize;
    private Image _timer;
    private Image _bigArrow;
    private Vector2 _inputCenter;
    private int _current = -1;

    public QteTechnicalPrompt(RectTransform parent, QteSwipeDirection[] directions, Vector2 center, float arrowSize)
    {
        var rootObject = new GameObject("TechnicalPrompt", typeof(RectTransform));
        _root = (RectTransform)rootObject.transform;
        _root.SetParent(parent, false);
        _root.anchorMin = _root.anchorMax = new Vector2(0.5f, 0.5f);
        _root.anchoredPosition = center;
        _directions = directions;
        _arrowSize = arrowSize;
        _arrows = new Image[directions.Length];
        float spacing = arrowSize * 1.1f;
        float startX = -spacing * (directions.Length - 1) * 0.5f;
        for (int i = 0; i < directions.Length; i++)
        {
            var arrowObject = new GameObject($"Arrow{i}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            RectTransform rect = (RectTransform)arrowObject.transform;
            rect.SetParent(_root, false);
            rect.sizeDelta = new Vector2(arrowSize, arrowSize);
            rect.anchoredPosition = new Vector2(startX + spacing * i, 0f);
            rect.localRotation = Quaternion.Euler(0f, 0f, QteArrowSprite.ToDegrees(directions[i]));
            Image image = arrowObject.GetComponent<Image>();
            image.sprite = QteArrowSprite.Get();
            image.raycastTarget = false;
            image.color = PendingColor;
            _arrows[i] = image;
        }

        _root.localScale = Vector3.one * 0.6f;
        _root.DOScale(1f, 0.2f).SetEase(Ease.OutBack).SetUpdate(true).SetLink(rootObject);
    }

    /// <summary>
    /// 押した瞬間に呼ぶ。ノーツの周りに残り時間の輪、ノーツの上に「今払う向き」の大きな矢印を出す。
    /// </summary>
    /// <param name="noteCenter">ノーツ中心（矢印列と同じ親のローカル座標）。</param>
    /// <param name="noteSize">ノーツの大きさ。</param>
    public void BeginInput(Vector2 noteCenter, float noteSize)
    {
        if (_root == null || _timer != null)
        {
            return;
        }

        _inputCenter = noteCenter;
        Transform parent = _root.parent;
        _timer = CreateChild(parent, "TechnicalTimer", QteArrowSprite.GetRing(), noteCenter, noteSize * 1.55f);
        _timer.type = Image.Type.Filled;
        _timer.fillMethod = Image.FillMethod.Radial360;
        _timer.fillOrigin = (int)Image.Origin360.Top;
        _timer.fillClockwise = false;
        _timer.color = CurrentColor;
        _bigArrow = CreateChild(parent, "TechnicalBigArrow", QteArrowSprite.Get(), noteCenter, _arrowSize * 1.7f);
        _bigArrow.color = Color.white;
    }

    /// <summary>残り時間（1 → 0）を輪の長さで見せる。</summary>
    public void SetTimer(float remaining01)
    {
        if (_timer != null)
        {
            _timer.fillAmount = Mathf.Clamp01(remaining01);
            _timer.color = remaining01 < 0.3f ? WrongColor : CurrentColor;
        }
    }

    /// <summary>次に払う矢印を <paramref name="index"/> にする（それより前は済み）。</summary>
    public void SetCurrent(int index)
    {
        for (int i = 0; i < _arrows.Length; i++)
        {
            Image arrow = _arrows[i];
            arrow.DOKill();
            arrow.rectTransform.DOKill();
            arrow.rectTransform.localScale = Vector3.one;
            arrow.color = i < index ? DoneColor : i == index ? CurrentColor : PendingColor;
        }

        if (index > _current && index - 1 >= 0 && index - 1 < _arrows.Length)
        {
            _arrows[index - 1].rectTransform.DOPunchScale(Vector3.one * 0.35f, 0.2f, 6, 0.5f).SetUpdate(true);
        }

        if (index >= 0 && index < _arrows.Length)
        {
            // 今払う矢印は脈打たせる
            _arrows[index].rectTransform.DOScale(1.18f, 0.28f).SetLoops(-1, LoopType.Yoyo).SetUpdate(true);
        }

        _current = index;
        UpdateBigArrow();
    }

    // ノーツの上の大きな矢印を今の向きにし、その向きへ何度も滑らせて「この向きに払う」と見せる
    private void UpdateBigArrow()
    {
        if (_bigArrow == null)
        {
            return;
        }

        RectTransform rect = _bigArrow.rectTransform;
        rect.DOKill();
        _bigArrow.DOKill();
        bool active = _current >= 0 && _current < _directions.Length;
        _bigArrow.gameObject.SetActive(active);
        if (!active)
        {
            return;
        }

        QteSwipeDirection direction = _directions[_current];
        rect.localRotation = Quaternion.Euler(0f, 0f, QteArrowSprite.ToDegrees(direction));
        Vector2 step = DirectionVector(direction) * _arrowSize * 0.9f;
        rect.anchoredPosition = _inputCenter - step * 0.5f;
        _bigArrow.color = Color.white;
        rect.DOAnchorPos(_inputCenter + step, 0.45f).SetEase(Ease.OutQuad).SetLoops(-1, LoopType.Restart).SetUpdate(true);
        _bigArrow.DOFade(0f, 0.45f).SetEase(Ease.InQuad).SetLoops(-1, LoopType.Restart).SetUpdate(true);
    }

    private static Vector2 DirectionVector(QteSwipeDirection direction)
    {
        switch (direction)
        {
            case QteSwipeDirection.Down:
                return Vector2.down;
            case QteSwipeDirection.Left:
                return Vector2.left;
            case QteSwipeDirection.Right:
                return Vector2.right;
            default:
                return Vector2.up;
        }
    }

    private static Image CreateChild(Transform parent, string name, Sprite sprite, Vector2 position, float size)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        RectTransform rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(size, size);
        Image image = go.GetComponent<Image>();
        image.sprite = sprite;
        image.raycastTarget = false;
        return image;
    }

    /// <summary>違う向きに払ったとき、今の矢印を赤く揺らす。</summary>
    public void FlashWrong()
    {
        if (_current < 0 || _current >= _arrows.Length)
        {
            return;
        }

        Image arrow = _arrows[_current];
        arrow.DOKill();
        arrow.color = WrongColor;
        arrow.DOColor(CurrentColor, 0.25f).SetUpdate(true);
        _root.DOKill(true);
        _root.DOShakeAnchorPos(0.2f, new Vector2(14f, 0f), 30, 0f).SetUpdate(true);
    }

    /// <summary>消す（成功なら少し広がりながら、失敗ならその場で薄くなる）。</summary>
    public void Dismiss(bool success)
    {
        if (_root == null)
        {
            return;
        }

        GameObject rootObject = _root.gameObject;
        foreach (Image extra in new[] { _timer, _bigArrow })
        {
            if (extra == null)
            {
                continue;
            }

            extra.DOKill();
            extra.rectTransform.DOKill();
            if (success && extra == _timer)
            {
                // 払い切ったら輪が弾けて消える
                extra.fillAmount = 1f;
                extra.color = DoneColor;
                extra.rectTransform.DOScale(1.8f, 0.3f).SetUpdate(true);
            }

            extra.DOFade(0f, 0.3f).SetUpdate(true);
            Object.Destroy(extra.gameObject, 0.35f);
        }

        _timer = null;
        _bigArrow = null;
        for (int i = 0; i < _arrows.Length; i++)
        {
            _arrows[i].DOKill();
            _arrows[i].rectTransform.DOKill();
            _arrows[i].DOFade(0f, 0.25f).SetUpdate(true);
            if (success)
            {
                _arrows[i].color = DoneColor;
            }
        }

        _root.DOKill();
        if (success)
        {
            _root.DOScale(1.3f, 0.25f).SetUpdate(true);
        }

        Object.Destroy(rootObject, 0.3f);
    }
}
