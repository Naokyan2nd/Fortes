using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 衣装画面の背景（OUTFIT_bg）に描かれていた 2 本の声紋（ドットの波形）を、再生中の BGM に合わせて動かす。
/// 背景は声紋を消した画像（Resources/{NoWaveResource}）に差し替え、その手前に同じ並びの点を描く。
/// 列の位置・点の間隔・点の大きさ・元の高さは元画像から測ったもの（画像のピクセル座標、y は下向き）。
/// 各列の高さは元の高さを上限に、BGM の周波数成分で伸び縮みする（大きい点の側が低音。SE は拾わない）。
/// </summary>
public sealed class OutfitWaveformGraphic : MaskableGraphic
{
    public const string NoWaveResource = "OutfitPanel/OUTFIT_bg_nowave";
    private const string BackgroundTextureName = "OUTFIT_bg";

    private const float ImageWidth = 2256f;
    private const float ImageHeight = 1179f;

    // 鳴っていないときに残す高さ（元の高さに対する割合）と、いちばん大きく鳴ったときの割合
    private const float RestHeightRatio = 0.25f;
    private const float PeakHeightRatio = 1.1f;
    // 点はすべて同じ大きさ・同じ間隔の丸にする（元画像の点の大きさ・間隔のばらつきは使わない。画像のピクセル単位）
    private const float DotDiameter = 18f;
    private const float DotStep = 26f;
    // 点の不透明度（元画像の点の中心は白の約 42%）
    private static readonly Color DotColor = new Color(1f, 1f, 1f, 0.42f);

    // BGM の解析（スペクトルの点数は 2 のべき乗）
    private const int SpectrumSize = 1024;
    private const float LowestHz = 45f;
    private const float HighestHz = 11000f;
    private const float AttackSpeed = 28f;
    private const float ReleaseSpeed = 7f;

    // 1 列分の点（U = 波に沿った位置、Half = 元の高さ、Offset = 中心線からのずれ）。
    // Step（0 なら波のつなぎの 1 点）・Major/Minor・MajorAlongWave は元画像の点の間隔と楕円の測定値。
    // 今は点をすべてそろえるので、描画では Step が 0 かどうかだけを使う
    private readonly struct Column
    {
        public readonly float U;
        public readonly float Half;
        public readonly float Step;
        public readonly float Major;
        public readonly float Minor;
        public readonly bool MajorAlongWave;
        public readonly float Offset;

        public Column(float u, float half, float step, float major, float minor, bool majorAlongWave, float offset)
        {
            U = u;
            Half = half;
            Step = step;
            Major = major;
            Minor = minor;
            MajorAlongWave = majorAlongWave;
            Offset = offset;
        }
    }

    private sealed class Wave
    {
        public Vector2 Origin;
        public Vector2 Direction;
        public float CenterSlope;
        public float CenterOffset;
        // true なら右（U が大きい側）が低音
        public bool LowOnRight;
        public Column[] Columns;
        public float[] Levels;
        public float[] Targets;
    }

    private static Texture2D s_dot;

    private readonly float[] _spectrum = new float[SpectrumSize];
    private Wave[] _waves;
    private Image _background;
    private float _peak = 1e-4f;

    public override Texture mainTexture => EnsureDot();

    /// <summary>
    /// シーン内の衣装画面の背景を探して、声紋を消した背景に差し替え、その手前に動く声紋を置く。
    /// </summary>
    /// <returns>置いた声紋。背景が見つからなければ null。</returns>
    public static OutfitWaveformGraphic AttachToOutfitBackground()
    {
        Image[] images = FindObjectsByType<Image>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < images.Length; i++)
        {
            Image image = images[i];
            if (image.sprite != null && image.sprite.texture != null && image.sprite.texture.name == BackgroundTextureName)
            {
                return Attach(image);
            }
        }

        Debug.LogWarning("[OutfitWaveformGraphic] 衣装画面の背景（OUTFIT_bg）が見つかりません。");
        return null;
    }

    private static OutfitWaveformGraphic Attach(Image background)
    {
        if (!(background.transform.parent is RectTransform parent))
        {
            return null;
        }

        Texture2D noWave = Resources.Load<Texture2D>(NoWaveResource);
        if (noWave == null)
        {
            Debug.LogWarning($"[OutfitWaveformGraphic] Resources/{NoWaveResource} が見つかりません。");
            return null;
        }

        background.sprite = Sprite.Create(noWave, new Rect(0f, 0f, noWave.width, noWave.height), new Vector2(0.5f, 0.5f), 100f);

        var go = new GameObject("OutfitWaveform", typeof(RectTransform), typeof(CanvasRenderer));
        RectTransform rect = (RectTransform)go.transform;
        RectTransform backgroundRect = background.rectTransform;
        rect.SetParent(parent, false);
        rect.SetSiblingIndex(backgroundRect.GetSiblingIndex() + 1);
        rect.anchorMin = backgroundRect.anchorMin;
        rect.anchorMax = backgroundRect.anchorMax;
        rect.pivot = backgroundRect.pivot;
        rect.anchoredPosition = backgroundRect.anchoredPosition;
        rect.sizeDelta = backgroundRect.sizeDelta;
        rect.localScale = backgroundRect.localScale;
        rect.localRotation = backgroundRect.localRotation;

        OutfitWaveformGraphic graphic = go.AddComponent<OutfitWaveformGraphic>();
        graphic._background = background;
        graphic.raycastTarget = false;
        graphic.color = DotColor;
        return graphic;
    }

    protected override void Awake()
    {
        base.Awake();
        _waves = CreateWaves();
    }

    private void Update()
    {
        if (_waves == null)
        {
            return;
        }

        UpdateLevels(Time.deltaTime);
        SetVerticesDirty();
    }

    // BGM の今の周波数成分から各列の高さ（0〜1）を決める。鳴っていなければ控えめな高さへ戻る
    private void UpdateLevels(float dt)
    {
        AudioSource source = EquippedCdBgmManager.Instance != null ? EquippedCdBgmManager.Instance.BgmSource : null;
        bool playing = source != null && source.isPlaying && source.clip != null;
        if (playing)
        {
            source.GetSpectrumData(_spectrum, 0, FFTWindow.BlackmanHarris);
        }

        float nyquist = AudioSettings.outputSampleRate * 0.5f;
        float framePeak = 0f;
        for (int w = 0; w < _waves.Length && playing; w++)
        {
            Wave wave = _waves[w];
            int count = wave.Columns.Length;
            for (int i = 0; i < count; i++)
            {
                // 0 = 低音の端、1 = 高音の端
                float t = count > 1 ? i / (float)(count - 1) : 0f;
                float f = wave.LowOnRight ? 1f - t : t;
                float fLow = LowestHz * Mathf.Pow(HighestHz / LowestHz, Mathf.Max(0f, f - 0.5f / count));
                float fHigh = LowestHz * Mathf.Pow(HighestHz / LowestHz, Mathf.Min(1f, f + 0.5f / count));
                int b0 = Mathf.Clamp(Mathf.FloorToInt(fLow / nyquist * SpectrumSize), 0, SpectrumSize - 1);
                int b1 = Mathf.Clamp(Mathf.CeilToInt(fHigh / nyquist * SpectrumSize), b0 + 1, SpectrumSize);
                float energy = 0f;
                for (int b = b0; b < b1; b++)
                {
                    energy = Mathf.Max(energy, _spectrum[b]);
                }

                // 高音は小さいので持ち上げる
                float v = Mathf.Sqrt(energy) * Mathf.Lerp(1f, 3.2f, f);
                wave.Targets[i] = v;
                framePeak = Mathf.Max(framePeak, v);
            }
        }

        // 音量に左右されないよう、最近の最大値で正規化する（ゆっくり下がる）
        _peak = Mathf.Max(framePeak, _peak * Mathf.Exp(-0.6f * dt), 1e-4f);
        for (int w = 0; w < _waves.Length; w++)
        {
            Wave wave = _waves[w];
            for (int i = 0; i < wave.Columns.Length; i++)
            {
                float target = playing ? Mathf.Clamp01(wave.Targets[i] / _peak) : 0f;
                float speed = target > wave.Levels[i] ? AttackSpeed : ReleaseSpeed;
                wave.Levels[i] = Mathf.Lerp(wave.Levels[i], target, 1f - Mathf.Exp(-speed * dt));
            }
        }
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        if (_waves == null || _background == null || !_background.enabled || !_background.gameObject.activeInHierarchy)
        {
            return;
        }

        Rect r = rectTransform.rect;
        Vector2 scale = new Vector2(r.width / ImageWidth, r.height / ImageHeight);
        Color32 c = color;
        for (int w = 0; w < _waves.Length; w++)
        {
            Wave wave = _waves[w];
            Vector2 d = wave.Direction;
            Vector2 n = new Vector2(-d.y, d.x);
            for (int i = 0; i < wave.Columns.Length; i++)
            {
                Column column = wave.Columns[i];
                Vector2 center = wave.Origin + d * column.U + n * (wave.CenterSlope * column.U + wave.CenterOffset + column.Offset);
                if (column.Half <= 0f || column.Step <= 0f)
                {
                    // 波のつなぎの 1 点
                    AddDot(vh, center, n, d, DotDiameter, DotDiameter, scale, c, 1f);
                    continue;
                }

                // BGM の今の強さで、元の高さを上限に伸び縮みする
                float height = column.Half * Mathf.Lerp(RestHeightRatio, PeakHeightRatio, wave.Levels[i]);
                int count = Mathf.FloorToInt(height / DotStep);
                float edge = height / DotStep - count;
                AddDot(vh, center, n, d, DotDiameter, DotDiameter, scale, c, 1f);
                for (int k = 1; k <= count + 1; k++)
                {
                    // 一番外側の点は半透明にして、点の数が増減するときに飛ばないようにする
                    float a = k <= count ? 1f : edge;
                    if (a <= 0.01f)
                    {
                        continue;
                    }

                    AddDot(vh, center + n * (k * DotStep), n, d, DotDiameter, DotDiameter, scale, c, a);
                    AddDot(vh, center - n * (k * DotStep), n, d, DotDiameter, DotDiameter, scale, c, a);
                }
            }
        }
    }

    // 画像のピクセル座標（y は下向き）の楕円を、この Graphic のローカル座標に置く。major は majorAxis の向き
    private static void AddDot(VertexHelper vh, Vector2 imageCenter, Vector2 majorAxis, Vector2 minorAxis,
        float major, float minor, Vector2 scale, Color32 color, float alpha)
    {
        color.a = (byte)(color.a * Mathf.Clamp01(alpha));
        Vector2 center = ToLocal(imageCenter, scale);
        Vector2 a = ToLocalVector(majorAxis * (major * 0.5f), scale);
        Vector2 b = ToLocalVector(minorAxis * (minor * 0.5f), scale);
        int start = vh.currentVertCount;
        vh.AddVert(center - a - b, color, new Vector2(0f, 0f));
        vh.AddVert(center + a - b, color, new Vector2(0f, 1f));
        vh.AddVert(center + a + b, color, new Vector2(1f, 1f));
        vh.AddVert(center - a + b, color, new Vector2(1f, 0f));
        vh.AddTriangle(start, start + 1, start + 2);
        vh.AddTriangle(start + 2, start + 3, start);
    }

    private static Vector2 ToLocal(Vector2 imagePoint, Vector2 scale)
    {
        return new Vector2((imagePoint.x - ImageWidth * 0.5f) * scale.x, (ImageHeight * 0.5f - imagePoint.y) * scale.y);
    }

    private static Vector2 ToLocalVector(Vector2 imageVector, Vector2 scale)
    {
        return new Vector2(imageVector.x * scale.x, -imageVector.y * scale.y);
    }

    // 柔らかい楕円の点（縦横比はクアッドの大きさで決まる）
    private static Texture2D EnsureDot()
    {
        if (s_dot != null)
        {
            return s_dot;
        }

        const int size = 32;
        s_dot = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f;
                float v = (y + 0.5f) / size * 2f - 1f;
                float a = Mathf.Clamp01((1f - Mathf.Sqrt(u * u + v * v)) / 0.3f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        }

        s_dot.SetPixels32(pixels);
        s_dot.Apply(false, true);
        return s_dot;
    }

    private static Wave[] CreateWaves()
    {
        Wave[] waves =
        {
            // 上の声紋（左端が大きい点 → 左が低音）
            NewWave(new Vector2(747.3f, 199.1f), new Vector2(0.98595f, -0.16706f), -0.00123f, -1.86f, false, new[]
            {
                new Column(-691.0f, 81.6f, 27.2f, 19.0f, 19.0f, false, 0.2f),
                new Column(-661.5f, 108.2f, 27.4f, 20.0f, 19.0f, false, 0.2f),
                new Column(-631.6f, 28.1f, 27.8f, 24.0f, 23.0f, false, 0.2f),
                new Column(-602.8f, 0.0f, 0.0f, 25.0f, 25.0f, true, 0.2f),
                new Column(-574.3f, 28.0f, 27.7f, 24.0f, 23.0f, false, 0.1f),
                new Column(-544.2f, 108.2f, 27.6f, 21.0f, 21.0f, false, 0.1f),
                new Column(-514.3f, 54.9f, 26.9f, 21.0f, 21.0f, false, 0.2f),
                new Column(-485.2f, 161.3f, 27.2f, 19.0f, 19.0f, false, -0.2f),
                new Column(-455.1f, 107.9f, 27.7f, 21.0f, 21.0f, false, -0.1f),
                new Column(-426.3f, 0.0f, 0.0f, 25.0f, 25.0f, true, 0.0f),
                new Column(-397.8f, 42.2f, 40.9f, 37.5f, 26.0f, false, 0.3f),
                new Column(-367.5f, 134.7f, 27.2f, 20.0f, 19.0f, false, -0.1f),
                new Column(-338.2f, 161.9f, 27.4f, 19.0f, 19.0f, false, -0.3f),
                new Column(-309.0f, 135.0f, 27.2f, 20.0f, 19.0f, false, -0.2f),
                new Column(-279.4f, 107.8f, 27.4f, 21.0f, 20.0f, false, -0.3f),
                new Column(-249.9f, 54.8f, 27.5f, 22.0f, 22.0f, false, -0.2f),
                new Column(-220.7f, 27.8f, 27.8f, 23.0f, 21.0f, false, -0.2f),
                new Column(-191.3f, 54.7f, 27.5f, 23.0f, 22.0f, false, -0.4f),
                new Column(-161.8f, 108.5f, 27.3f, 21.0f, 20.0f, false, -0.0f),
                new Column(-132.4f, 54.7f, 27.4f, 22.0f, 21.0f, false, -0.6f),
                new Column(-102.4f, 27.5f, 27.5f, 25.0f, 23.0f, false, -0.7f),
                new Column(-68.7f, 0.0f, 0.0f, 36.0f, 25.0f, true, -1.7f),
                new Column(-29.9f, 0.0f, 0.0f, 24.0f, 19.0f, true, 0.8f),
                new Column(-3.0f, 0.0f, 0.0f, 39.0f, 26.0f, true, -0.2f),
                new Column(27.4f, 31.1f, 23.3f, 21.0f, 21.0f, false, -3.9f),
                new Column(57.1f, 60.9f, 15.2f, 18.5f, 12.0f, true, -4.1f),
                new Column(86.5f, 75.9f, 15.2f, 16.0f, 12.0f, true, -0.2f),
                new Column(115.8f, 75.9f, 15.2f, 16.0f, 12.0f, true, -0.1f),
                new Column(145.1f, 90.9f, 15.2f, 16.0f, 11.0f, true, -0.3f),
                new Column(174.7f, 76.0f, 15.3f, 16.0f, 12.0f, true, -0.2f),
                new Column(204.0f, 76.0f, 15.3f, 16.0f, 12.0f, true, -0.5f),
                new Column(233.4f, 46.0f, 15.2f, 17.0f, 12.0f, true, -0.4f),
                new Column(263.0f, 60.9f, 22.9f, 20.0f, 13.0f, true, -8.2f),
                new Column(293.2f, 0.0f, 0.0f, 39.0f, 26.0f, true, -0.4f),
                new Column(321.5f, 0.0f, 0.0f, 26.0f, 18.0f, true, -0.3f),
                new Column(349.9f, 0.0f, 0.0f, 39.0f, 26.0f, true, -0.5f),
                new Column(380.1f, 15.5f, 15.4f, 20.0f, 13.0f, true, 3.0f),
                new Column(409.8f, 30.8f, 15.3f, 19.0f, 12.0f, true, -0.6f),
                new Column(439.2f, 61.0f, 15.2f, 18.0f, 12.0f, true, -0.6f),
                new Column(498.1f, 0.0f, 0.0f, 23.0f, 16.0f, true, -0.6f),
                new Column(526.3f, 37.6f, 37.6f, 36.0f, 23.5f, false, -4.0f),
                new Column(556.8f, 46.2f, 15.2f, 17.0f, 12.0f, true, -0.6f),
                new Column(586.2f, 91.1f, 15.3f, 16.0f, 11.0f, true, -0.7f),
                new Column(615.4f, 75.8f, 15.3f, 16.5f, 11.5f, true, -0.7f),
                new Column(645.0f, 31.0f, 15.3f, 18.0f, 12.0f, true, -0.7f),
                new Column(674.7f, 30.9f, 15.4f, 19.0f, 13.0f, true, -0.8f),
                new Column(703.8f, 15.6f, 15.5f, 20.0f, 13.0f, true, -0.9f),
                new Column(733.0f, 30.6f, 15.5f, 19.5f, 13.0f, true, 6.6f),
                new Column(762.5f, 15.8f, 15.4f, 18.0f, 12.0f, true, -0.9f),
                new Column(792.1f, 30.8f, 15.4f, 19.0f, 13.0f, true, -1.0f),
                new Column(822.1f, 23.3f, 23.3f, 22.5f, 21.0f, true, 3.2f),
                new Column(851.6f, 0.0f, 0.0f, 25.0f, 17.0f, true, -1.1f),
            }),

            // 下の声紋（右側の大きい点 → 右が低音）
            NewWave(new Vector2(1177.3f, 692.1f), new Vector2(0.91671f, -0.39956f), -0.00033f, 3.39f, true, new[]
            {
                new Column(-1111.4f, 53.8f, 23.9f, 14.5f, 12.5f, true, -9.2f),
                new Column(-1081.9f, 53.8f, 23.7f, 15.0f, 12.0f, true, 5.8f),
                new Column(-1052.3f, 75.6f, 15.4f, 15.0f, 12.0f, true, -2.7f),
                new Column(-1022.8f, 60.9f, 15.3f, 16.0f, 12.0f, true, -3.0f),
                new Column(-993.4f, 45.7f, 15.3f, 18.5f, 13.0f, true, -3.3f),
                new Column(-964.0f, 60.9f, 15.4f, 18.0f, 13.0f, true, 7.7f),
                new Column(-934.3f, 31.2f, 23.3f, 20.0f, 15.0f, true, 11.2f),
                new Column(-904.4f, 0.0f, 0.0f, 34.3f, 22.9f, true, 10.4f),
                new Column(-875.4f, 0.0f, 0.0f, 24.0f, 19.0f, true, 10.4f),
                new Column(-838.8f, 0.0f, 0.0f, 37.0f, 25.1f, true, 10.4f),
                new Column(-804.4f, 28.2f, 27.8f, 24.0f, 22.0f, false, 10.2f),
                new Column(-774.5f, 54.7f, 27.4f, 21.0f, 21.0f, false, 9.8f),
                new Column(-745.2f, 108.1f, 27.3f, 19.0f, 19.0f, false, 9.6f),
                new Column(-715.7f, 54.5f, 27.5f, 22.0f, 21.0f, true, 9.4f),
                new Column(-686.2f, 27.8f, 27.7f, 21.0f, 21.0f, false, 9.1f),
                new Column(-657.0f, 54.7f, 27.3f, 21.0f, 21.0f, false, 8.9f),
                new Column(-627.6f, 107.8f, 27.3f, 19.0f, 19.0f, false, 8.6f),
                new Column(-598.0f, 135.0f, 27.2f, 19.0f, 19.0f, false, 8.3f),
                new Column(-568.7f, 161.7f, 27.3f, 18.0f, 17.0f, false, 8.2f),
                new Column(-539.4f, 134.7f, 27.2f, 19.0f, 18.0f, false, 7.3f),
                new Column(-509.5f, 54.5f, 27.6f, 22.0f, 22.0f, false, 7.3f),
                new Column(-480.8f, 0.0f, 0.0f, 24.0f, 24.0f, true, 7.1f),
                new Column(-451.6f, 107.9f, 27.4f, 21.0f, 20.0f, true, 6.5f),
                new Column(-422.0f, 161.4f, 27.2f, 19.0f, 19.0f, false, 6.9f),
                new Column(-392.5f, 54.6f, 27.2f, 20.0f, 20.0f, false, 6.2f),
                new Column(-362.7f, 108.0f, 27.5f, 20.0f, 19.0f, false, 5.8f),
                new Column(-332.9f, 28.0f, 27.6f, 23.0f, 22.0f, false, 5.7f),
                new Column(-304.0f, 0.0f, 0.0f, 25.0f, 24.0f, true, 5.3f),
                new Column(-275.3f, 28.1f, 27.8f, 23.0f, 23.0f, false, 4.9f),
                new Column(-245.3f, 108.0f, 27.2f, 20.0f, 18.0f, false, 4.8f),
                new Column(-215.9f, 81.4f, 27.0f, 19.0f, 18.0f, false, 4.3f),
                new Column(-186.7f, 135.3f, 27.0f, 18.0f, 18.0f, false, 4.2f),
                new Column(-157.4f, 135.4f, 27.0f, 17.0f, 17.0f, false, 4.0f),
                new Column(-127.8f, 161.8f, 27.6f, 17.0f, 16.0f, true, 3.8f),
                new Column(-98.4f, 135.2f, 27.4f, 18.0f, 18.0f, false, 3.3f),
                new Column(-69.0f, 135.2f, 27.1f, 18.0f, 18.0f, false, 3.2f),
                new Column(-39.6f, 108.3f, 27.3f, 19.0f, 18.0f, false, 2.9f),
                new Column(-10.1f, 81.4f, 27.4f, 20.0f, 19.0f, false, 2.3f),
                new Column(19.7f, 27.8f, 27.8f, 22.0f, 21.0f, false, 1.7f),
                new Column(48.8f, 0.0f, 0.0f, 25.0f, 24.0f, true, 1.7f),
                new Column(77.9f, 0.0f, 0.0f, 25.0f, 24.0f, true, 1.3f),
                new Column(114.5f, 0.0f, 0.0f, 42.0f, 28.0f, true, -0.0f),
                new Column(144.4f, 53.2f, 52.5f, 39.0f, 25.0f, false, -0.7f),
                new Column(173.9f, 103.6f, 52.4f, 36.0f, 25.0f, false, -0.7f),
                new Column(203.2f, 205.6f, 52.2f, 31.0f, 23.0f, false, -0.6f),
                new Column(232.5f, 103.4f, 51.6f, 35.0f, 24.0f, false, -0.9f),
                new Column(262.0f, 52.7f, 51.9f, 37.0f, 25.0f, false, -0.5f),
                new Column(291.4f, 104.5f, 51.7f, 36.0f, 24.0f, false, -2.1f),
                new Column(320.8f, 205.5f, 52.2f, 31.0f, 23.0f, false, -2.0f),
                new Column(350.4f, 257.2f, 52.0f, 31.0f, 22.0f, false, -2.4f),
                new Column(379.6f, 307.8f, 52.2f, 29.0f, 20.0f, false, -1.9f),
                new Column(408.9f, 256.5f, 52.0f, 29.0f, 21.0f, false, -2.9f),
                new Column(438.5f, 103.0f, 52.0f, 39.0f, 25.0f, false, -2.6f),
                new Column(467.6f, 0.0f, 0.0f, 37.5f, 25.0f, true, -3.2f),
                new Column(497.2f, 205.7f, 51.7f, 33.0f, 24.0f, false, -3.7f),
                new Column(526.5f, 307.2f, 52.0f, 29.0f, 22.0f, false, -3.2f),
                new Column(555.9f, 103.8f, 52.0f, 37.0f, 25.0f, false, -4.4f),
                new Column(585.5f, 205.8f, 52.2f, 34.0f, 24.0f, false, -4.4f),
                new Column(615.0f, 52.5f, 52.2f, 39.0f, 26.0f, false, -4.9f),
                new Column(644.1f, 0.0f, 0.0f, 39.0f, 26.0f, true, -4.8f),
                new Column(673.6f, 52.8f, 52.3f, 39.0f, 27.0f, false, -5.7f),
                new Column(703.0f, 205.6f, 52.4f, 33.0f, 24.0f, false, -5.6f),
                new Column(732.4f, 154.5f, 52.0f, 33.0f, 24.0f, false, -5.9f),
                new Column(761.6f, 256.8f, 52.4f, 31.0f, 23.0f, false, -6.2f),
                new Column(791.0f, 257.0f, 52.0f, 31.0f, 23.0f, false, -6.7f),
                new Column(820.6f, 307.9f, 52.3f, 29.0f, 21.0f, false, -5.9f),
                new Column(850.0f, 258.0f, 52.0f, 31.0f, 23.0f, false, -8.0f),
                new Column(879.3f, 255.9f, 52.1f, 31.0f, 23.0f, false, -7.2f),
                new Column(908.7f, 206.0f, 52.0f, 33.0f, 24.0f, false, -7.9f),
                new Column(938.2f, 154.4f, 52.3f, 35.0f, 25.0f, false, -7.9f),
                new Column(967.6f, 52.4f, 52.2f, 39.0f, 26.0f, false, -8.3f),
                new Column(997.0f, 0.0f, 0.0f, 40.5f, 27.0f, true, -8.4f),
                new Column(1027.1f, 0.0f, 0.0f, 45.0f, 30.0f, true, -8.7f),
            }),
        };
        return waves;
    }

    private static Wave NewWave(Vector2 origin, Vector2 direction, float centerSlope, float centerOffset, bool lowOnRight, Column[] columns)
    {
        return new Wave
        {
            Origin = origin,
            Direction = direction.normalized,
            CenterSlope = centerSlope,
            CenterOffset = centerOffset,
            LowOnRight = lowOnRight,
            Columns = columns,
            Levels = new float[columns.Length],
            Targets = new float[columns.Length],
        };
    }
}
