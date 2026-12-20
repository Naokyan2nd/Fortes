using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Ready 画面のステータス欄の顔写真（ReadyStatus/Photo）を、今の装い（トップス・ボトムスの組み合わせ）の立ち絵の
/// 胸から上にする。絵は Home の立ち絵パーツから作った一枚絵（Resources/ReadyPortrait/&lt;装いの組み合わせ&gt;）で、
/// 元の写真と同じ Image の絵を差し替えるだけなので、Ready 画面の出入りの演出も元の写真と同じになる。
/// </summary>
public sealed class StageReadyOutfitPortrait : MonoBehaviour
{
    private const string ResourceDir = "ReadyPortrait/";

    private Image _photo;
    private string _variant;
    private OutfitLoadoutManager _loadout;

    public static StageReadyOutfitPortrait Attach(Image photo)
    {
        if (photo == null)
        {
            return null;
        }

        StageReadyOutfitPortrait portrait = photo.GetComponent<StageReadyOutfitPortrait>();
        if (portrait == null)
        {
            portrait = photo.gameObject.AddComponent<StageReadyOutfitPortrait>();
        }

        portrait._photo = photo;
        portrait.Apply();
        return portrait;
    }

    private void OnEnable()
    {
        _loadout = OutfitLoadoutManager.Instance;
        if (_loadout != null)
        {
            _loadout.OnLoadoutChanged += OnLoadoutChanged;
        }

        Apply();
    }

    private void OnDisable()
    {
        if (_loadout != null)
        {
            _loadout.OnLoadoutChanged -= OnLoadoutChanged;
            _loadout = null;
        }
    }

    private void OnLoadoutChanged(ItemType type)
    {
        if (type == ItemType.Top || type == ItemType.Bottom)
        {
            Apply();
        }
    }

    private void Apply()
    {
        if (_photo == null)
        {
            return;
        }

        string variant = OutfitItemVisualHelper.GetHomeCharacterVariantNameFromLoadout();
        if (variant == _variant)
        {
            return;
        }

        // 絵が無い組み合わせは元の写真のまま
        Texture2D texture = Resources.Load<Texture2D>(ResourceDir + variant);
        if (texture == null)
        {
            return;
        }

        _variant = variant;
        _photo.sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f);
    }
}
