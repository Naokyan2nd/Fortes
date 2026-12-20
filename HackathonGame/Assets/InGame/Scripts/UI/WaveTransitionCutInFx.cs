using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// ウェーブカットインの装飾（暗い帯・ネオンの縁・流れる光線・着地フラッシュ・RGB ずれの残像）。
/// エディター配置の Panel には手を付けず、実行時に生成した子オブジェクトだけを動かす。
/// </summary>
public sealed class WaveTransitionCutInFx
{
    private static readonly Color BandColor = new Color(0.02f, 0.01f, 0.06f, 0.62f);
    private static readonly Color CyanColor = new Color(0.25f, 0.95f, 1f, 1f);
    private static readonly Color MagentaColor = new Color(1f, 0.25f, 0.85f, 1f);
    private static readonly Color GhostCyanColor = new Color(0.25f, 0.95f, 1f, 0.7f);
    private static readonly Color GhostMagentaColor = new Color(1f, 0.25f, 0.85f, 0.7f);

    private const int SpeedLineCount = 9;
    private const float EdgeLineThickness = 5f;
    // 帯の太さ（素材に描かれた文字の高さに対する倍率）
    private const float SweepBandHeightRatio = 2.6f;
    private const float WaveMarkBandHeightRatio = 2.2f;
    private const float MinBandHeight = 60f;
    // 文字の範囲を測るときの縮小幅（px）と、文字とみなす不透明度
    private const int MeasureWidth = 512;
    private const byte OpaqueAlphaThreshold = 40;
    // 文字のずれ（RGB 分離）。静止中もわずかに残してネオンの滲みに見せる
    private const float GhostRestOffset = 5f;

    private readonly RectTransform _container;
    private readonly RectTransform _band;
    private readonly RectTransform _bandFill;
    private readonly RectTransform _edgeTop;
    private readonly RectTransform _edgeBottom;
    private readonly Image _flash;
    private readonly RectTransform[] _speedLines = new RectTransform[SpeedLineCount];
    private readonly Image[] _speedLineImages = new Image[SpeedLineCount];
    private readonly Dictionary<WaveTransitionCutInPanel, Ghosts> _ghosts = new Dictionary<WaveTransitionCutInPanel, Ghosts>();
    private readonly object _tweenId = new object();
    private Ghosts _activeGhosts;
    // 素材ごとの「文字が描かれている範囲」（素材内 0〜1、左下原点）
    private static readonly Dictionary<Sprite, Rect> TextUvCache = new Dictionary<Sprite, Rect>();

    // 残像は Panel の子にすると本体より手前に描かれてしまうので、Panel の直前の兄弟に置いて毎フレーム位置を合わせる
    private sealed class Ghosts
    {
        public WaveTransitionCutInPanel Panel;
        public RectTransform Holder;
        public CanvasGroup HolderGroup;
        public RectTransform Cyan;
        public RectTransform Magenta;
    }

    /// <param name="viewRoot">カットイン View のルート。帯などは Panel より奥に置く。</param>
    public WaveTransitionCutInFx(RectTransform viewRoot)
    {
        _container = CreateRect("CutInFx", viewRoot);
        _container.anchorMin = Vector2.zero;
        _container.anchorMax = Vector2.one;
        _container.offsetMin = Vector2.zero;
        _container.offsetMax = Vector2.zero;
        _container.SetAsFirstSibling();

        _band = CreateRect("Band", _container);
        _bandFill = CreateImage("Fill", _band, BandColor).rectTransform;
        Stretch(_bandFill);
        _edgeTop = CreateImage("EdgeTop", _band, CyanColor).rectTransform;
        _edgeBottom = CreateImage("EdgeBottom", _band, MagentaColor).rectTransform;
        SetupEdge(_edgeTop, top: true);
        SetupEdge(_edgeBottom, top: false);

        for (int i = 0; i < SpeedLineCount; i++)
        {
            Image line = CreateImage("SpeedLine", _band, Color.white);
            line.rectTransform.pivot = new Vector2(0f, 0.5f);
            _speedLines[i] = line.rectTransform;
            _speedLineImages[i] = line;
        }

        _flash = CreateImage("Flash", _band, Color.white);
        Stretch(_flash.rectTransform);

        HideImmediate();
    }

    /// <summary>
    /// 横スイープ（バトルスタート / ネクストウェーブ）の装飾を開始する。Panel の Tween と並行に走る。
    /// </summary>
    public void PlaySweep(WaveTransitionCutInPanel panel, SweepMotionSettings motion)
    {
        float enter = Mathf.Max(0.01f, motion.EnterDuration);
        float hold = Mathf.Max(0f, motion.HoldDuration);
        float exit = Mathf.Max(0.01f, motion.ExitDuration);
        float total = motion.FadeInDuration + enter + hold + exit;

        float bandHeight = Begin(panel, SweepBandHeightRatio);
        Sequence seq = NewSequence();

        // 帯：上下に開く → 縁の光線が中央から伸びる
        seq.Insert(0f, _band.DOScaleY(1f, enter * 0.7f).SetEase(Ease.OutExpo));
        seq.Insert(0f, _edgeTop.DOScaleX(1f, enter + 0.1f).SetEase(Ease.OutCubic));
        seq.Insert(0.04f, _edgeBottom.DOScaleX(1f, enter + 0.1f).SetEase(Ease.OutCubic));

        // 流れる光線（帯の中を左から右へ何本も）
        float screenWidth = _container.rect.width;
        for (int i = 0; i < SpeedLineCount; i++)
        {
            RectTransform line = _speedLines[i];
            float width = Random.Range(screenWidth * 0.12f, screenWidth * 0.35f);
            line.sizeDelta = new Vector2(width, Random.Range(2f, 6f));
            float y = Random.Range(-bandHeight * 0.42f, bandHeight * 0.42f);
            float fromX = -screenWidth * 0.5f - width;
            float toX = screenWidth * 0.5f + width;
            line.anchoredPosition = new Vector2(fromX, y);
            _speedLineImages[i].color = new Color(1f, 1f, 1f, Random.Range(0.25f, 0.7f));
            float start = Random.Range(0f, total * 0.55f);
            float duration = Random.Range(0.18f, 0.4f);
            seq.Insert(start, line.DOAnchorPosX(toX, duration).SetEase(Ease.InSine));
        }

        // 残像：入場中は後ろに大きくずれ、着地で揃う
        float landAt = motion.FadeInDuration + enter;
        SetGhostOffsets(-120f, -60f);
        seq.Insert(0f, _activeGhosts.Cyan.DOAnchorPosX(-GhostRestOffset, landAt).SetEase(Ease.OutQuad));
        seq.Insert(0f, _activeGhosts.Magenta.DOAnchorPosX(GhostRestOffset, landAt).SetEase(Ease.OutQuad));

        // 着地フラッシュ＋文字のパンチ
        seq.InsertCallback(landAt, () => PlayFlash(0.22f));
        Vector3 restScale = panel.RestLocalScale;
        seq.Insert(landAt, panel.Root.DOScale(restScale * 1.08f, 0.06f).SetEase(Ease.OutQuad));
        seq.Insert(landAt + 0.06f, panel.Root.DOScale(restScale, 0.16f).SetEase(Ease.OutBack));

        // 静止中のグリッチ（2 回だけ一瞬ずれる）
        InsertGlitch(seq, landAt + hold * 0.35f);
        InsertGlitch(seq, landAt + hold * 0.75f);

        // 退場：残像が後ろに伸び、帯が閉じる
        float exitAt = landAt + hold;
        seq.Insert(exitAt, _activeGhosts.Cyan.DOAnchorPosX(-160f, exit).SetEase(Ease.InQuad));
        seq.Insert(exitAt, _activeGhosts.Magenta.DOAnchorPosX(-80f, exit).SetEase(Ease.InQuad));
        seq.Insert(exitAt + exit * 0.35f, _band.DOScaleY(0f, exit * 0.65f).SetEase(Ease.InExpo));
        seq.Insert(exitAt + exit * 0.2f, _edgeTop.DOScaleX(0f, exit * 0.8f).SetEase(Ease.InCubic));
        seq.Insert(exitAt + exit * 0.2f, _edgeBottom.DOScaleX(0f, exit * 0.8f).SetEase(Ease.InCubic));
    }

    /// <summary>
    /// WAVE 表示の装飾を開始する。RGB のずれが収束して文字が組み上がり、最後はブラウン管が消えるように潰れる。
    /// </summary>
    public void PlayWaveMark(WaveTransitionCutInPanel panel, WaveMarkRevealSettings reveal)
    {
        float fadeIn = Mathf.Max(0.01f, reveal.FadeInDuration);
        float hold = Mathf.Max(0f, reveal.HoldDuration);
        float fadeOut = Mathf.Max(0.01f, reveal.FadeOutDuration);

        Begin(panel, WaveMarkBandHeightRatio);
        Sequence seq = NewSequence();

        seq.Insert(0f, _band.DOScaleY(1f, fadeIn * 1.5f).SetEase(Ease.OutExpo));
        seq.Insert(0f, _edgeTop.DOScaleX(1f, fadeIn * 2.5f).SetEase(Ease.OutCubic));
        seq.Insert(0f, _edgeBottom.DOScaleX(1f, fadeIn * 2.5f).SetEase(Ease.OutCubic));

        // 左右から寄ってきて重なる
        SetGhostOffsets(-90f, 90f);
        float converge = fadeIn * 2.2f;
        seq.Insert(0f, _activeGhosts.Cyan.DOAnchorPosX(-GhostRestOffset, converge).SetEase(Ease.OutCubic));
        seq.Insert(0f, _activeGhosts.Magenta.DOAnchorPosX(GhostRestOffset, converge).SetEase(Ease.OutCubic));
        seq.InsertCallback(fadeIn, () => PlayFlash(0.18f));

        InsertGlitch(seq, fadeIn + hold * 0.5f);

        // 退場：横に伸びて縦に潰れる（文字本体の Tween は View 側で合わせて行う）
        float exitAt = fadeIn + hold;
        seq.Insert(exitAt, _band.DOScaleY(0f, fadeOut).SetEase(Ease.InQuad));
        seq.Insert(exitAt, _edgeTop.DOScaleX(0f, fadeOut).SetEase(Ease.InQuad));
        seq.Insert(exitAt, _edgeBottom.DOScaleX(0f, fadeOut).SetEase(Ease.InQuad));
    }

    /// <summary>装飾を止めて隠す。</summary>
    public void HideImmediate()
    {
        DOTween.Kill(_tweenId);
        if (_container == null)
        {
            return;
        }

        _band.localScale = new Vector3(1f, 0f, 1f);
        _edgeTop.localScale = new Vector3(0f, 1f, 1f);
        _edgeBottom.localScale = new Vector3(0f, 1f, 1f);
        SetFlashAlpha(0f);
        for (int i = 0; i < SpeedLineCount; i++)
        {
            _speedLines[i].anchoredPosition = new Vector2(-100000f, 0f);
        }

        foreach (Ghosts ghosts in _ghosts.Values)
        {
            if (ghosts.Holder != null)
            {
                ghosts.Holder.gameObject.SetActive(false);
            }
        }

        _activeGhosts = null;
        _container.gameObject.SetActive(false);
    }

    private float Begin(WaveTransitionCutInPanel panel, float bandHeightRatio)
    {
        HideImmediate();
        _container.gameObject.SetActive(true);

        // 帯は Panel に描かれた文字の高さ・位置に合わせる
        Rect textRect = GetTextRectInContainer(panel);
        float bandHeight = Mathf.Max(MinBandHeight, textRect.height * bandHeightRatio);

        _band.anchorMin = _band.anchorMax = new Vector2(0.5f, 0.5f);
        _band.pivot = new Vector2(0.5f, 0.5f);
        _band.anchoredPosition = new Vector2(0f, textRect.center.y - _container.rect.center.y);
        _band.sizeDelta = new Vector2(_container.rect.width * 1.2f, bandHeight);

        _activeGhosts = ResolveGhosts(panel);
        _activeGhosts.Holder.gameObject.SetActive(true);
        _activeGhosts.Holder.SetSiblingIndex(panel.Root.GetSiblingIndex());
        SyncGhostHolder(_activeGhosts);
        return bandHeight;
    }

    /// <summary>
    /// Panel の文字が画面中央に来るよう、Panel の localPosition に足すべき量（親のローカル座標）。
    /// 素材の文字は画像の中心からずれて描かれているため。
    /// </summary>
    public Vector3 GetTextCenteringOffset(WaveTransitionCutInPanel panel)
    {
        RectTransform root = panel.Root;
        Transform parent = root.parent;
        if (parent == null)
        {
            return Vector3.zero;
        }

        Rect textLocal = GetTextRectInPanel(panel);
        Vector3 textCenter = parent.InverseTransformPoint(root.TransformPoint(textLocal.center));
        Vector3 screenCenter = parent.InverseTransformPoint(_container.TransformPoint(_container.rect.center));
        Vector3 offset = screenCenter - textCenter;
        offset.z = 0f;
        return offset;
    }

    private Rect GetTextRectInContainer(WaveTransitionCutInPanel panel)
    {
        RectTransform root = panel.Root;
        Rect local = GetTextRectInPanel(panel);
        Vector3 min = _container.InverseTransformPoint(root.TransformPoint(local.min));
        Vector3 max = _container.InverseTransformPoint(root.TransformPoint(local.max));
        return Rect.MinMaxRect(
            Mathf.Min(min.x, max.x),
            Mathf.Min(min.y, max.y),
            Mathf.Max(min.x, max.x),
            Mathf.Max(min.y, max.y));
    }

    /// <summary>Panel のローカル座標での文字の範囲。測れないときは表示中の画像全体の中央 10% とみなす。</summary>
    private static Rect GetTextRectInPanel(WaveTransitionCutInPanel panel)
    {
        RectTransform root = panel.Root;
        Rect display = root.rect;
        Image image = root.GetComponent<Image>();
        Sprite sprite = image != null ? image.sprite : null;
        if (sprite != null && image.preserveAspect)
        {
            Vector2 spriteSize = sprite.rect.size;
            float fit = Mathf.Min(display.width / spriteSize.x, display.height / spriteSize.y);
            Vector2 size = spriteSize * fit;
            display = new Rect(display.center - size * 0.5f, size);
        }

        Rect uv = sprite != null ? GetTextUv(sprite) : new Rect(0.3f, 0.45f, 0.4f, 0.1f);
        return new Rect(
            display.x + uv.x * display.width,
            display.y + uv.y * display.height,
            uv.width * display.width,
            uv.height * display.height);
    }

    // テクスチャは読み取り不可のことがあるので、RenderTexture に縮小コピーしてから不透明部分の範囲を測る
    private static Rect GetTextUv(Sprite sprite)
    {
        if (TextUvCache.TryGetValue(sprite, out Rect cached))
        {
            return cached;
        }

        Rect fallback = new Rect(0.3f, 0.45f, 0.4f, 0.1f);
        Texture texture = sprite.texture;
        Rect spriteRect = sprite.rect;
        if (texture == null || spriteRect.width <= 0f || spriteRect.height <= 0f)
        {
            return fallback;
        }

        int width = MeasureWidth;
        int height = Mathf.Max(1, Mathf.RoundToInt(width * spriteRect.height / spriteRect.width));
        RenderTexture rt = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
        RenderTexture previous = RenderTexture.active;
        Texture2D readback = new Texture2D(width, height, TextureFormat.RGBA32, false);
        Color32[] pixels;
        try
        {
            Vector2 scale = new Vector2(spriteRect.width / texture.width, spriteRect.height / texture.height);
            Vector2 offset = new Vector2(spriteRect.x / texture.width, spriteRect.y / texture.height);
            Graphics.Blit(texture, rt, scale, offset);
            RenderTexture.active = rt;
            readback.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
            readback.Apply(false);
            pixels = readback.GetPixels32();
        }
        finally
        {
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);
            Object.Destroy(readback);
        }

        int minX = width;
        int minY = height;
        int maxX = -1;
        int maxY = -1;
        for (int y = 0; y < height; y++)
        {
            int row = y * width;
            for (int x = 0; x < width; x++)
            {
                if (pixels[row + x].a < OpaqueAlphaThreshold)
                {
                    continue;
                }

                minX = Mathf.Min(minX, x);
                maxX = Mathf.Max(maxX, x);
                minY = Mathf.Min(minY, y);
                maxY = Mathf.Max(maxY, y);
            }
        }

        Rect uv = maxX < 0
            ? fallback
            : Rect.MinMaxRect(
                (float)minX / width,
                (float)minY / height,
                (float)(maxX + 1) / width,
                (float)(maxY + 1) / height);
        TextUvCache[sprite] = uv;
        return uv;
    }

    private Ghosts ResolveGhosts(WaveTransitionCutInPanel panel)
    {
        if (_ghosts.TryGetValue(panel, out Ghosts existing))
        {
            return existing;
        }

        RectTransform root = panel.Root;
        RectTransform holder = CreateRect(root.name + "_FxGhosts", root.parent);
        holder.anchorMin = root.anchorMin;
        holder.anchorMax = root.anchorMax;
        holder.pivot = root.pivot;
        holder.sizeDelta = root.sizeDelta;
        CanvasGroup holderGroup = holder.gameObject.AddComponent<CanvasGroup>();
        holderGroup.interactable = false;
        holderGroup.blocksRaycasts = false;

        Image source = root.GetComponent<Image>();
        var ghosts = new Ghosts
        {
            Panel = panel,
            Holder = holder,
            HolderGroup = holderGroup,
            Magenta = CreateGhost(holder, source, "Magenta", GhostMagentaColor),
            Cyan = CreateGhost(holder, source, "Cyan", GhostCyanColor),
        };
        _ghosts.Add(panel, ghosts);
        return ghosts;
    }

    private static void SyncGhostHolder(Ghosts ghosts)
    {
        RectTransform root = ghosts.Panel.Root;
        if (root == null || ghosts.Holder == null)
        {
            return;
        }

        ghosts.Holder.sizeDelta = root.sizeDelta;
        ghosts.Holder.localPosition = root.localPosition;
        ghosts.Holder.localRotation = root.localRotation;
        ghosts.Holder.localScale = root.localScale;
        CanvasGroup panelGroup = ghosts.Panel.CanvasGroup;
        ghosts.HolderGroup.alpha = panelGroup != null ? panelGroup.alpha : 1f;
    }

    private static RectTransform CreateGhost(RectTransform parent, Image source, string name, Color color)
    {
        Image ghost = CreateImage(name, parent, color);
        if (source != null)
        {
            ghost.sprite = source.sprite;
            ghost.type = source.type;
            ghost.preserveAspect = source.preserveAspect;
            ghost.material = source.material;
        }

        RectTransform rect = ghost.rectTransform;
        Stretch(rect);
        return rect;
    }

    private void SetGhostOffsets(float cyanX, float magentaX)
    {
        _activeGhosts.Cyan.anchoredPosition = new Vector2(cyanX, 0f);
        _activeGhosts.Magenta.anchoredPosition = new Vector2(magentaX, 0f);
    }

    private void InsertGlitch(Sequence seq, float at)
    {
        Ghosts ghosts = _activeGhosts;
        seq.InsertCallback(at, () =>
        {
            float jump = Random.Range(18f, 30f);
            float y = Random.Range(-6f, 6f);
            ghosts.Cyan.anchoredPosition = new Vector2(-jump, y);
            ghosts.Magenta.anchoredPosition = new Vector2(jump, -y);
        });
        seq.InsertCallback(at + 0.05f, () =>
        {
            ghosts.Cyan.anchoredPosition = new Vector2(GhostRestOffset * 2f, 0f);
            ghosts.Magenta.anchoredPosition = new Vector2(-GhostRestOffset * 2f, 0f);
        });
        seq.InsertCallback(at + 0.09f, () =>
        {
            ghosts.Cyan.anchoredPosition = new Vector2(-GhostRestOffset, 0f);
            ghosts.Magenta.anchoredPosition = new Vector2(GhostRestOffset, 0f);
        });
    }

    private void PlayFlash(float duration)
    {
        RectTransform rect = _flash.rectTransform;
        rect.localScale = new Vector3(0.5f, 1f, 1f);
        SetFlashAlpha(0.85f);
        rect.DOScaleX(1.1f, duration).SetEase(Ease.OutCubic).SetUpdate(true).SetId(_tweenId);
        _flash.DOFade(0f, duration).SetEase(Ease.OutQuad).SetUpdate(true).SetId(_tweenId);
    }

    private void SetFlashAlpha(float alpha)
    {
        Color color = _flash.color;
        color.a = alpha;
        _flash.color = color;
    }

    private Sequence NewSequence()
    {
        Ghosts ghosts = _activeGhosts;
        Sequence seq = DOTween.Sequence();
        seq.OnUpdate(() => SyncGhostHolder(ghosts));
        seq.SetId(_tweenId);
        seq.SetUpdate(true);
        seq.SetLink(_container.gameObject, LinkBehaviour.KillOnDestroy);
        return seq;
    }

    private static void SetupEdge(RectTransform edge, bool top)
    {
        edge.anchorMin = new Vector2(0f, top ? 1f : 0f);
        edge.anchorMax = new Vector2(1f, top ? 1f : 0f);
        edge.pivot = new Vector2(0.5f, 0.5f);
        edge.anchoredPosition = Vector2.zero;
        edge.sizeDelta = new Vector2(0f, EdgeLineThickness);
    }

    private static RectTransform CreateRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        return rect;
    }

    private static Image CreateImage(string name, Transform parent, Color color)
    {
        RectTransform rect = CreateRect(name, parent);
        Image image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }
}
