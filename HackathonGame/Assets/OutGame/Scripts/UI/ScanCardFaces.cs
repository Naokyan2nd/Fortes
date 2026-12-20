using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// スキャン済みノイズのカード（「？」の代わりにノイズが六角形の手前に出ている絵）。
/// レア度ごとに、そのステージを代表するノイズ（SSR＝エリート、SR＝グリーン、N＝ブラック）。
/// 画像は Resources/ScanPanel/SCAN_item_{ssr|sr|n}_face（元のカードと同じ 238×238）。
/// </summary>
public static class ScanCardFaces
{
    private static Sprite s_superRare;
    private static Sprite s_rare;
    private static Sprite s_normal;

    /// <summary>
    /// ノイズの枠の名前（SuperRare / Rare / Normal_xxx）からカードの絵を返す。該当しなければ null。
    /// </summary>
    public static Sprite ForNoiseName(string noiseName)
    {
        switch (StageStatusFocusSync.ResolveStatusKeyFromNoiseName(noiseName))
        {
            case "SuperRare":
                return s_superRare != null ? s_superRare : s_superRare = Load("SCAN_item_ssr_face");
            case "Rare":
                return s_rare != null ? s_rare : s_rare = Load("SCAN_item_sr_face");
            case "Normal":
                return s_normal != null ? s_normal : s_normal = Load("SCAN_item_n_face");
            default:
                return null;
        }
    }

    /// <summary>画像を差し替える（絵が無ければそのまま）。</summary>
    public static void Apply(Image image, string noiseName)
    {
        Sprite face = image != null ? ForNoiseName(noiseName) : null;
        if (face != null)
        {
            image.sprite = face;
        }
    }

    private static Sprite Load(string name)
    {
        Texture2D texture = Resources.Load<Texture2D>("ScanPanel/" + name);
        return texture != null
            ? Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f)
            : null;
    }
}
