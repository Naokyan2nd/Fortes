using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Replaces a Simple Image quad with a grid and moves each grid vertex through a deformer
/// (hair / skirt sway, arm bending, leg pinch for the Home live character).
/// </summary>
[RequireComponent(typeof(Graphic))]
public class UIMeshWarp : BaseMeshEffect
{
    /// <summary>Maps a rest position (graphic local space) to its deformed position.</summary>
    public delegate Vector2 Deformer(Vector2 restLocal);

    [SerializeField] [Range(1, 16)] int columns = 4;
    [SerializeField] [Range(1, 48)] int rows = 10;
    [Tooltip("Normalized (top = 0) vertical range of the image that is drawn.")]
    [SerializeField] [Range(0f, 1f)] float cropTop;
    [SerializeField] [Range(0f, 1f)] float cropBottom = 1f;
    [Tooltip("Normalized height below cropTop over which alpha fades in.")]
    [SerializeField] [Range(0f, 1f)] float fadeTop;

    Deformer _deformer;

    static readonly List<UIVertex> SourceVerts = new List<UIVertex>();

    public void Configure(int gridColumns, int gridRows, float top = 0f, float bottom = 1f, float topFade = 0f)
    {
        columns = Mathf.Max(1, gridColumns);
        rows = Mathf.Max(1, gridRows);
        cropTop = Mathf.Clamp01(top);
        cropBottom = Mathf.Clamp(bottom, cropTop, 1f);
        fadeTop = Mathf.Max(0f, topFade);
        Refresh();
    }

    public void SetDeformer(Deformer deformer)
    {
        _deformer = deformer;
        Refresh();
    }

    public void Refresh()
    {
        if (graphic != null)
        {
            graphic.SetVerticesDirty();
        }
    }

    public override void ModifyMesh(VertexHelper vh)
    {
        if (!IsActive() || vh.currentVertCount != 4)
        {
            return;
        }

        SourceVerts.Clear();
        vh.GetUIVertexStream(SourceVerts);
        if (SourceVerts.Count == 0)
        {
            return;
        }

        Vector2 posMin = new Vector2(float.MaxValue, float.MaxValue);
        Vector2 posMax = new Vector2(float.MinValue, float.MinValue);
        Vector2 uvMin = new Vector2(float.MaxValue, float.MaxValue);
        Vector2 uvMax = new Vector2(float.MinValue, float.MinValue);
        for (int i = 0; i < SourceVerts.Count; i++)
        {
            Vector3 p = SourceVerts[i].position;
            Vector4 uv = SourceVerts[i].uv0;
            posMin = Vector2.Min(posMin, p);
            posMax = Vector2.Max(posMax, p);
            uvMin = Vector2.Min(uvMin, uv);
            uvMax = Vector2.Max(uvMax, uv);
        }

        UIVertex template = SourceVerts[0];
        Color32 baseColor = template.color;
        vh.Clear();

        int cols = Mathf.Max(1, columns);
        int rowCount = Mathf.Max(1, rows);
        for (int y = 0; y <= rowCount; y++)
        {
            float t = Mathf.Lerp(cropTop, cropBottom, (float)y / rowCount);
            float v = 1f - t;
            float alpha = fadeTop > 0f ? Mathf.Clamp01((t - cropTop) / fadeTop) : 1f;
            Color32 color = baseColor;
            color.a = (byte)Mathf.RoundToInt(baseColor.a * alpha);
            for (int x = 0; x <= cols; x++)
            {
                float u = (float)x / cols;
                Vector2 rest = new Vector2(Mathf.Lerp(posMin.x, posMax.x, u), Mathf.Lerp(posMin.y, posMax.y, v));
                Vector2 pos = _deformer != null ? _deformer(rest) : rest;
                UIVertex vert = template;
                vert.position = new Vector3(pos.x, pos.y, 0f);
                vert.uv0 = new Vector4(Mathf.Lerp(uvMin.x, uvMax.x, u), Mathf.Lerp(uvMin.y, uvMax.y, v), 0f, 0f);
                vert.color = color;
                vh.AddVert(vert);
            }
        }

        int stride = cols + 1;
        for (int y = 0; y < rowCount; y++)
        {
            for (int x = 0; x < cols; x++)
            {
                int i0 = y * stride + x;
                int i1 = i0 + stride;
                vh.AddTriangle(i0, i1, i1 + 1);
                vh.AddTriangle(i1 + 1, i0 + 1, i0);
            }
        }
    }
}
