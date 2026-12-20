using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Floating neon dust / data specks drawn as one mesh. Soft motes and small square "bits" drift with the wind,
/// twinkle, and switch to a red palette in error mode.
/// </summary>
[RequireComponent(typeof(CanvasRenderer))]
public class CyberDustGraphic : MaskableGraphic
{
    [SerializeField] int count = 90;
    [SerializeField] Vector2 sizeRange = new Vector2(3f, 14f);
    [SerializeField] [Range(0f, 1f)] float squareChance = 0.25f;
    [SerializeField] Vector2 drift = new Vector2(-14f, 10f);
    [SerializeField] float sway = 18f;
    [SerializeField] float maxAlpha = 0.85f;

    static readonly Color[] NormalPalette =
    {
        new Color(0.45f, 0.95f, 1f),
        new Color(1f, 0.42f, 0.86f),
        new Color(0.75f, 0.6f, 1f),
        new Color(1f, 0.95f, 0.88f),
    };

    static readonly Color[] ErrorPalette =
    {
        new Color(1f, 0.12f, 0.08f),
        new Color(1f, 0.38f, 0.18f),
        new Color(0.6f, 0.02f, 0.04f),
        new Color(1f, 0.75f, 0.7f),
    };

    struct Mote
    {
        public Vector2 Position;
        public float Size;
        public float Depth;
        public float Phase;
        public float TwinkleSpeed;
        public int ColorIndex;
        public bool Square;
    }

    static Texture2D _atlas;
    Mote[] _motes;
    float _error;
    float _time;

    /// <summary>0 = neon palette, 1 = red error palette.</summary>
    public float Error
    {
        get => _error;
        set => _error = Mathf.Clamp01(value);
    }

    public override Texture mainTexture => Atlas;

    public void Configure(int moteCount, Vector2 moteSize, float alpha)
    {
        count = moteCount;
        sizeRange = moteSize;
        maxAlpha = alpha;
        _motes = null;
    }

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

        EnsureMotes();
        float dt = Time.unscaledDeltaTime;
        _time += dt;
        Rect r = rectTransform.rect;
        for (int i = 0; i < _motes.Length; i++)
        {
            Mote m = _motes[i];
            float speed = Mathf.Lerp(0.35f, 1.4f, m.Depth);
            m.Position += new Vector2(drift.x, drift.y) * speed * dt;
            m.Position.x += Mathf.Sin(_time * 0.6f + m.Phase) * sway * speed * dt;
            if (m.Position.y > r.yMax + 20f) m.Position.y = r.yMin - 20f;
            if (m.Position.x < r.xMin - 20f) m.Position.x = r.xMax + 20f;
            if (m.Position.x > r.xMax + 20f) m.Position.x = r.xMin - 20f;
            _motes[i] = m;
        }

        SetVerticesDirty();
    }

    void EnsureMotes()
    {
        if (_motes != null && _motes.Length == count)
        {
            return;
        }

        Rect r = rectTransform.rect;
        _motes = new Mote[Mathf.Max(0, count)];
        for (int i = 0; i < _motes.Length; i++)
        {
            float depth = Random.value;
            _motes[i] = new Mote
            {
                Position = new Vector2(Random.Range(r.xMin, r.xMax), Random.Range(r.yMin, r.yMax)),
                Depth = depth,
                Size = Mathf.Lerp(sizeRange.x, sizeRange.y, depth * depth),
                Phase = Random.Range(0f, Mathf.PI * 2f),
                TwinkleSpeed = Random.Range(1.2f, 4f),
                ColorIndex = Random.Range(0, NormalPalette.Length),
                Square = Random.value < squareChance,
            };
        }
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        if (_motes == null)
        {
            return;
        }

        for (int i = 0; i < _motes.Length; i++)
        {
            Mote m = _motes[i];
            float twinkle = 0.55f + 0.45f * Mathf.Sin(_time * m.TwinkleSpeed + m.Phase);
            if (m.Square)
            {
                // Data bits blink on and off instead of fading.
                twinkle = Mathf.Sin(_time * m.TwinkleSpeed * 1.7f + m.Phase) > -0.2f ? 1f : 0.1f;
            }

            Color c = Color.Lerp(NormalPalette[m.ColorIndex], ErrorPalette[m.ColorIndex], _error);
            c.a = maxAlpha * twinkle * Mathf.Lerp(0.35f, 1f, m.Depth) * color.a;
            float half = m.Size * (m.Square ? 0.35f : 0.5f);
            float u0 = m.Square ? 0.5f : 0f;
            AddQuad(vh, m.Position, half, c, u0, u0 + 0.5f);
        }
    }

    static void AddQuad(VertexHelper vh, Vector2 center, float half, Color32 c, float u0, float u1)
    {
        int index = vh.currentVertCount;
        vh.AddVert(new Vector3(center.x - half, center.y - half), c, new Vector4(u0, 0f));
        vh.AddVert(new Vector3(center.x - half, center.y + half), c, new Vector4(u0, 1f));
        vh.AddVert(new Vector3(center.x + half, center.y + half), c, new Vector4(u1, 1f));
        vh.AddVert(new Vector3(center.x + half, center.y - half), c, new Vector4(u1, 0f));
        vh.AddTriangle(index, index + 1, index + 2);
        vh.AddTriangle(index + 2, index + 3, index);
    }

    static Texture2D Atlas
    {
        get
        {
            if (_atlas != null)
            {
                return _atlas;
            }

            const int h = 64;
            const int w = h * 2;
            _atlas = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = "CyberDustAtlas",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            Color32[] pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float u = ((x % h) + 0.5f) / h * 2f - 1f;
                    float v = (y + 0.5f) / h * 2f - 1f;
                    float a;
                    if (x < h)
                    {
                        float r2 = u * u + v * v;
                        a = Mathf.Exp(-r2 * 4.5f) * Mathf.Clamp01((1f - Mathf.Sqrt(r2)) * 6f);
                    }
                    else
                    {
                        float d = Mathf.Max(Mathf.Abs(u), Mathf.Abs(v));
                        a = Mathf.Clamp01((1f - d) * 6f);
                    }

                    pixels[y * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }

            _atlas.SetPixels32(pixels);
            _atlas.Apply(false, true);
            return _atlas;
        }
    }
}
