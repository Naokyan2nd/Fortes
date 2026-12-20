using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Scan 結果の帯の声紋（ドットの波形）を動かす。元の帯画像（SCAN_bg2）に描かれていた静止した声紋と同じ並び
/// （96 列・左は小さく丸い点、右へ行くほど縦長で間隔の広い点）で、列ごとの高さを再生中の BGM の周波数成分に合わせて上下させる
/// （左が高音・右が低音。SE は拾わないよう BGM の AudioSource だけを解析する）。
/// 帯は声紋を消した画像に差し替え、帯の出現演出（中央から左右へ開く）に合わせて見える範囲を広げる。
/// StageScene の Ready の帯（READY_bg）は同じ並びの左右反転なので、mirrored で左を大きい点・低音にする。
/// </summary>
public sealed class ScanWaveformGraphic : MaskableGraphic
{
    public const string ScanNoWaveResource = "ScanPanel/SCAN_bg2_nowave";
    public const string ReadyNoWaveResource = "ScanPanel/READY_bg_nowave";

    // 元画像（2256x1179）での声紋の並び
    private const int ColumnCount = 96;
    private const float ColumnSpacing = 23.5f;
    private const float CenterYFromImageCenter = -50f;
    private static readonly Vector2 DotSizeLeft = new Vector2(12f, 10f);
    private static readonly Vector2 DotSizeRight = new Vector2(16f, 26f);
    private const float StepLeft = 24f;
    private const float StepRight = 37f;
    private const float MaxHalfLeft = 70f;
    private const float MaxHalfRight = 230f;

    private static Texture2D s_dot;

    // BGM の解析（スペクトルの点数は 2 のべき乗）
    private const int SpectrumSize = 1024;
    private const float LowestHz = 45f;
    private const float HighestHz = 11000f;
    private const float AttackSpeed = 28f;
    private const float ReleaseSpeed = 7f;

    private Image _band;
    private bool _mirrored;
    private StageScanWaveAnimator _reveal;
    private readonly float[] _spectrum = new float[SpectrumSize];
    private readonly float[] _levels = new float[ColumnCount];
    private readonly float[] _targets = new float[ColumnCount];
    private float _peak = 1e-4f;

    public override Texture mainTexture => EnsureDot();

    /// <summary>
    /// 帯の画像を声紋なしに差し替え、その手前（カードより奥）に動く声紋を置く。
    /// </summary>
    public static ScanWaveformGraphic Attach(Image band, string noWaveResource = ScanNoWaveResource, bool mirrored = false, bool cropLikeBand = false)
    {
        if (band == null || !(band.transform.parent is RectTransform parent))
        {
            return null;
        }

        Texture2D noWave = Resources.Load<Texture2D>(noWaveResource);
        if (noWave != null)
        {
            // cropLikeBand: 元の帯の絵と同じ範囲（READY_bg は上下を切っている）を切り出す
            Rect area = new Rect(0f, 0f, 1f, 1f);
            if (cropLikeBand && band.sprite != null && band.sprite.texture != null)
            {
                Rect r = band.sprite.rect;
                Texture t = band.sprite.texture;
                area = new Rect(r.x / t.width, r.y / t.height, r.width / t.width, r.height / t.height);
            }

            var spriteRect = new Rect(area.x * noWave.width, area.y * noWave.height, area.width * noWave.width, area.height * noWave.height);
            band.sprite = Sprite.Create(noWave, spriteRect, new Vector2(0.5f, 0.5f), 100f);
        }
        else
        {
            Debug.LogWarning($"[ScanWaveformGraphic] Resources/{noWaveResource} が見つかりません。");
        }

        var go = new GameObject("ScanWaveform", typeof(RectTransform), typeof(CanvasRenderer));
        RectTransform rect = (RectTransform)go.transform;
        RectTransform bandRect = (RectTransform)band.transform;
        rect.SetParent(parent, false);
        rect.SetSiblingIndex(band.transform.GetSiblingIndex() + 1);
        rect.anchorMin = bandRect.anchorMin;
        rect.anchorMax = bandRect.anchorMax;
        rect.pivot = bandRect.pivot;
        rect.anchoredPosition = bandRect.anchoredPosition;
        rect.sizeDelta = bandRect.sizeDelta;
        ScanWaveformGraphic graphic = go.AddComponent<ScanWaveformGraphic>();
        graphic._band = band;
        graphic._mirrored = mirrored;
        graphic._reveal = FindFirstObjectByType<StageScanWaveAnimator>();
        graphic.raycastTarget = false;
        graphic.color = new Color(0.62f, 0.64f, 0.86f, 0.85f);
        return graphic;
    }

    private void Update()
    {
        UpdateLevels(Time.deltaTime);
        SetVerticesDirty();
    }

    // BGM の今の周波数成分から各列の高さ（0〜1）を決める。鳴っていなければ中心線へ戻る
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
        for (int i = 0; i < ColumnCount && playing; i++)
        {
            // 点の大きい側ほど低音（よく動く低音を当てる）
            float u = SizeU(i);
            float fHigh = LowestHz * Mathf.Pow(HighestHz / LowestHz, 1f - u + 0.5f / ColumnCount);
            float fLow = LowestHz * Mathf.Pow(HighestHz / LowestHz, 1f - u - 0.5f / ColumnCount);
            int b0 = Mathf.Clamp(Mathf.FloorToInt(fLow / nyquist * SpectrumSize), 0, SpectrumSize - 1);
            int b1 = Mathf.Clamp(Mathf.CeilToInt(fHigh / nyquist * SpectrumSize), b0 + 1, SpectrumSize);
            float energy = 0f;
            for (int b = b0; b < b1; b++)
            {
                energy = Mathf.Max(energy, _spectrum[b]);
            }

            // 高音は小さいので持ち上げる
            float v = Mathf.Sqrt(energy) * Mathf.Lerp(3.2f, 1f, u);
            _targets[i] = v;
            framePeak = Mathf.Max(framePeak, v);
        }

        // 音量に左右されないよう、最近の最大値で正規化する（ゆっくり下がる）
        _peak = Mathf.Max(framePeak, _peak * Mathf.Exp(-0.6f * dt), 1e-4f);
        for (int i = 0; i < ColumnCount; i++)
        {
            float target = playing ? Mathf.Clamp01(_targets[i] / _peak) : 0f;
            float speed = target > _levels[i] ? AttackSpeed : ReleaseSpeed;
            _levels[i] = Mathf.Lerp(_levels[i], target, 1f - Mathf.Exp(-speed * dt));
        }
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        if (_band == null || !_band.enabled || !_band.gameObject.activeInHierarchy)
        {
            return;
        }

        // 帯の出現演出は中央から左右へ開くので、開いている範囲だけ描く
        float revealHalf = _reveal == null || _reveal.ScanRevealAtEnd ? 0.5f : _reveal.CurrentRevealHalf;
        Rect r = rectTransform.rect;
        float scale = r.width / 2256f;
        float startX = -(ColumnCount - 1) * ColumnSpacing * 0.5f;
        Color32 c = color;
        for (int i = 0; i < ColumnCount; i++)
        {
            float u = SizeU(i);
            if (Mathf.Abs(u - 0.5f) > revealHalf)
            {
                continue;
            }

            float grow = Mathf.Pow(u, 1.3f);
            Vector2 dot = Vector2.Lerp(DotSizeLeft, DotSizeRight, grow) * scale;
            float step = Mathf.Lerp(StepLeft, StepRight, grow) * scale;
            float maxHalf = Mathf.Lerp(MaxHalfLeft, MaxHalfRight, grow) * scale;

            // BGM の今の強さで上下に伸び縮みする
            float height = maxHalf * _levels[i];

            float x = (startX + i * ColumnSpacing) * scale;
            float y0 = CenterYFromImageCenter * scale;
            int count = Mathf.FloorToInt(height / step);
            float edge = height / step - count;
            AddDot(vh, new Vector2(x, y0), dot, c, 1f);
            for (int k = 1; k <= count + 1; k++)
            {
                // 一番外側の点は半透明にして、点の数が増減するときに飛ばないようにする
                float a = k <= count ? 1f - k * 0.05f : edge;
                if (a <= 0.01f)
                {
                    continue;
                }

                Vector2 size = dot * (1f - k * 0.03f);
                AddDot(vh, new Vector2(x, y0 + k * step), size, c, a);
                AddDot(vh, new Vector2(x, y0 - k * step), size, c, a);
            }
        }
    }

    // 点の大きさの並び（0 = 小さい点の端、1 = 大きい点の端）。反転時は左が大きい
    private float SizeU(int column)
    {
        float u = column / (float)(ColumnCount - 1);
        return _mirrored ? 1f - u : u;
    }

    private static void AddDot(VertexHelper vh, Vector2 center, Vector2 size, Color32 color, float alpha)
    {
        color.a = (byte)(color.a * Mathf.Clamp01(alpha));
        int start = vh.currentVertCount;
        Vector2 half = size * 0.5f;
        vh.AddVert(center + new Vector2(-half.x, -half.y), color, new Vector2(0f, 0f));
        vh.AddVert(center + new Vector2(-half.x, half.y), color, new Vector2(0f, 1f));
        vh.AddVert(center + new Vector2(half.x, half.y), color, new Vector2(1f, 1f));
        vh.AddVert(center + new Vector2(half.x, -half.y), color, new Vector2(1f, 0f));
        vh.AddTriangle(start, start + 1, start + 2);
        vh.AddTriangle(start + 2, start + 3, start);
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
                float a = Mathf.Clamp01((1f - Mathf.Sqrt(u * u + v * v)) / 0.25f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        }

        s_dot.SetPixels32(pixels);
        s_dot.Apply(false, true);
        return s_dot;
    }
}
