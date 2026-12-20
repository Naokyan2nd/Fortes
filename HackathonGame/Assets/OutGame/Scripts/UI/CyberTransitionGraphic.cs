using UnityEngine;
using UnityEngine.UI;

/// <summary>Data-block wipe, scan beam and CRT-off line for <see cref="CyberStartTransition"/>.</summary>
[RequireComponent(typeof(CanvasRenderer))]
public class CyberTransitionGraphic : MaskableGraphic
{
    const int Rows = 9;
    static readonly Color Neon = new Color(0.35f, 1f, 1f, 1f);
    static readonly Color Magenta = new Color(1f, 0.3f, 0.85f, 1f);

    float _time;
    float[] _cellJitter;

    public float Time
    {
        get => _time;
        set
        {
            _time = value;
            SetVerticesDirty();
        }
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Rect r = rectTransform.rect;
        float cell = r.height / Rows;
        int cols = Mathf.CeilToInt(r.width / cell);
        if (_cellJitter == null || _cellJitter.Length != cols * Rows)
        {
            _cellJitter = new float[cols * Rows];
            for (int i = 0; i < _cellJitter.Length; i++)
            {
                _cellJitter[i] = UnityEngine.Random.value;
            }
        }

        float t = _time;

        // Data blocks: each cell flashes a neon frame, then fills black from its centre.
        for (int row = 0; row < Rows; row++)
        {
            for (int col = 0; col < cols; col++)
            {
                float diag = (col / (float)Mathf.Max(1, cols - 1) + (Rows - 1 - row) / (float)(Rows - 1)) * 0.5f;
                float start = 0.18f + 0.34f * (diag * 0.7f + _cellJitter[row * cols + col] * 0.3f);
                float p = Mathf.Clamp01((t - start) / 0.16f);
                if (p <= 0f)
                {
                    continue;
                }

                Rect cellRect = new Rect(r.xMin + col * cell, r.yMin + row * cell, cell + 1f, cell + 1f);
                float ease = 1f - (1f - p) * (1f - p);
                Vector2 c = cellRect.center;
                float half = cell * 0.5f * ease + 0.5f;
                AddRect(vh, new Rect(c.x - half, c.y - half, half * 2f, half * 2f), Color.black);

                float frameAlpha = Mathf.Sin(p * Mathf.PI);
                if (frameAlpha > 0.01f)
                {
                    Color frame = (row + col) % 3 == 0 ? Magenta : Neon;
                    frame.a = frameAlpha;
                    AddFrame(vh, cellRect, 3f, frame);
                }
            }
        }

        // Scan beam sweeping top to bottom.
        float beam = Mathf.InverseLerp(0.1f, 0.55f, t);
        if (beam > 0f && beam < 1f)
        {
            float y = Mathf.Lerp(r.yMax, r.yMin, beam);
            Color glow = Neon;
            glow.a = 0f;
            Color core = Neon;
            core.a = 0.9f;
            AddGradient(vh, new Rect(r.xMin, y, r.width, 70f), core, glow);
            AddGradient(vh, new Rect(r.xMin, y - 70f, r.width, 70f), glow, core);
            AddRect(vh, new Rect(r.xMin, y - 2f, r.width, 4f), Color.white);
        }

        // CRT switch-off: full black, a white line collapses to a dot.
        if (t >= 0.72f)
        {
            AddRect(vh, r, Color.black);
            float k = Mathf.InverseLerp(0.74f, 1.02f, t);
            if (k < 1f)
            {
                float width = Mathf.Lerp(r.width, 6f, k * k);
                float height = Mathf.Lerp(10f, 4f, k);
                Color line = Color.Lerp(Color.white, Neon, k);
                line.a = 1f - Mathf.InverseLerp(0.9f, 1f, k);
                Vector2 c = r.center;
                AddRect(vh, new Rect(c.x - width * 0.5f, c.y - height * 0.5f, width, height), line);
            }
        }
    }

    static void AddRect(VertexHelper vh, Rect rect, Color32 c)
    {
        AddGradient(vh, rect, c, c);
    }

    static void AddGradient(VertexHelper vh, Rect rect, Color32 bottom, Color32 top)
    {
        int index = vh.currentVertCount;
        vh.AddVert(new Vector3(rect.xMin, rect.yMin), bottom, Vector4.zero);
        vh.AddVert(new Vector3(rect.xMin, rect.yMax), top, Vector4.zero);
        vh.AddVert(new Vector3(rect.xMax, rect.yMax), top, Vector4.zero);
        vh.AddVert(new Vector3(rect.xMax, rect.yMin), bottom, Vector4.zero);
        vh.AddTriangle(index, index + 1, index + 2);
        vh.AddTriangle(index + 2, index + 3, index);
    }

    static void AddFrame(VertexHelper vh, Rect rect, float thickness, Color32 c)
    {
        AddRect(vh, new Rect(rect.xMin, rect.yMin, rect.width, thickness), c);
        AddRect(vh, new Rect(rect.xMin, rect.yMax - thickness, rect.width, thickness), c);
        AddRect(vh, new Rect(rect.xMin, rect.yMin, thickness, rect.height), c);
        AddRect(vh, new Rect(rect.xMax - thickness, rect.yMin, thickness, rect.height), c);
    }
}
