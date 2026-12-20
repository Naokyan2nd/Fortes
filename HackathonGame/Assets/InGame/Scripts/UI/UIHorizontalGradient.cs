using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Graphic の頂点色に、左から右への色の移り変わりを掛ける（Graphic の color とも掛け合わせる）。
/// 位置は Graphic の矩形に対する割合で決めるので、UISkew で斜めにした画像にもそのまま使える。
/// </summary>
[RequireComponent(typeof(Graphic))]
public sealed class UIHorizontalGradient : BaseMeshEffect
{
    [SerializeField]
    private Color _left = Color.white;

    [SerializeField]
    private Color _right = Color.white;

    /// <summary>左端と右端の色を設定する（変わったときだけ描き直す）。</summary>
    public void SetColors(Color left, Color right)
    {
        if (_left == left && _right == right)
        {
            return;
        }

        _left = left;
        _right = right;
        if (graphic != null)
        {
            graphic.SetVerticesDirty();
        }
    }

    public override void ModifyMesh(VertexHelper vh)
    {
        if (!IsActive())
        {
            return;
        }

        Rect rect = graphic.rectTransform.rect;
        if (rect.width <= 0f)
        {
            return;
        }

        UIVertex vertex = new UIVertex();
        for (int i = 0; i < vh.currentVertCount; i++)
        {
            vh.PopulateUIVertex(ref vertex, i);
            float t = Mathf.Clamp01((vertex.position.x - rect.xMin) / rect.width);
            vertex.color = (Color32)((Color)vertex.color * Color.Lerp(_left, _right, t));
            vh.SetUIVertex(vertex, i);
        }
    }
}
