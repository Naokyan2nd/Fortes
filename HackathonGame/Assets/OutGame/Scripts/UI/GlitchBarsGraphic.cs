using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Digital glitch overlay: random horizontal tear bars (Intensity) and faint scanlines (Scanlines), one mesh.
/// </summary>
[RequireComponent(typeof(CanvasRenderer))]
public class GlitchBarsGraphic : MaskableGraphic
{
    [SerializeField] float refreshInterval = 0.05f;
    [SerializeField] float scanlineSpacing = 6f;

    static readonly Color[] NeonBars =
    {
        new Color(0.3f, 1f, 1f, 0.75f),
        new Color(1f, 0.25f, 0.85f, 0.75f),
        new Color(1f, 1f, 1f, 0.85f),
        new Color(0f, 0f, 0f, 0.9f),
    };

    static readonly Color[] ErrorBars =
    {
        new Color(1f, 0.1f, 0.06f, 0.85f),
        new Color(0.25f, 0f, 0f, 0.9f),
        new Color(1f, 0.85f, 0.8f, 0.8f),
        new Color(0f, 0f, 0f, 0.95f),
    };

    float _intensity;
    float _scanlines;
    float _nextRefresh;
    int _seed;

    /// <summary>0..1 amount of tear bars.</summary>
    public float Intensity
    {
        get => _intensity;
        set => _intensity = Mathf.Clamp01(value);
    }

    /// <summary>0..1 opacity of the scanline overlay.</summary>
    public float Scanlines
    {
        get => _scanlines;
        set => _scanlines = Mathf.Clamp01(value);
    }

    /// <summary>Use the red/black palette for bars.</summary>
    public bool ErrorPalette { get; set; }

    protected override void Awake()
    {
        base.Awake();
        raycastTarget = false;
    }

    void Update()
    {
        if (!Application.isPlaying)
        {
            return;
        }

        if (Time.unscaledTime >= _nextRefresh)
        {
            _nextRefresh = Time.unscaledTime + refreshInterval;
            _seed = Random.Range(0, int.MaxValue);
        }

        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Rect r = rectTransform.rect;

        if (_scanlines > 0.001f)
        {
            Color32 line = new Color(0f, 0f, 0f, 0.22f * _scanlines);
            for (float y = r.yMin; y < r.yMax; y += scanlineSpacing)
            {
                AddRect(vh, new Rect(r.xMin, y, r.width, scanlineSpacing * 0.4f), line);
            }
        }

        if (_intensity <= 0.001f)
        {
            return;
        }

        Random.State saved = Random.state;
        Random.InitState(_seed);
        Color[] palette = ErrorPalette ? ErrorBars : NeonBars;
        int bars = 2 + Mathf.RoundToInt(_intensity * 14f);
        for (int i = 0; i < bars; i++)
        {
            float h = Random.Range(2f, 12f + 40f * _intensity);
            float y = Random.Range(r.yMin, r.yMax - h);
            float w = r.width * Random.Range(0.15f, 1f);
            float x = Random.Range(r.xMin - w * 0.3f, r.xMax - w * 0.7f);
            Color c = palette[Random.Range(0, palette.Length)];
            c.a *= Mathf.Lerp(0.4f, 1f, _intensity) * color.a;
            AddRect(vh, new Rect(x, y, w, h), c);
        }

        Random.state = saved;
    }

    static void AddRect(VertexHelper vh, Rect rect, Color32 c)
    {
        int index = vh.currentVertCount;
        vh.AddVert(new Vector3(rect.xMin, rect.yMin), c, Vector4.zero);
        vh.AddVert(new Vector3(rect.xMin, rect.yMax), c, Vector4.zero);
        vh.AddVert(new Vector3(rect.xMax, rect.yMax), c, Vector4.zero);
        vh.AddVert(new Vector3(rect.xMax, rect.yMin), c, Vector4.zero);
        vh.AddTriangle(index, index + 1, index + 2);
        vh.AddTriangle(index + 2, index + 3, index);
    }
}
