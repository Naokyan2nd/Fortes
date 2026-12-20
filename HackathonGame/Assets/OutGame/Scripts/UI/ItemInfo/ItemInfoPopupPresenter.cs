using System.Text.RegularExpressions;
using R3;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 長押しされたアイコンから表示内容を決め、ItemInfoPopupView に出す。
/// 衣装アイコンはオブジェクト名（StarterTop / TopStarter / BetterCD …）から ItemData を、
/// リザルトの報酬アイコンはスプライト名（dropitem_n / _sr / _ssr）から素材の種類を判定する。
/// </summary>
public sealed class ItemInfoPopupPresenter : MonoBehaviour
{
    // 衣装画面は「StarterTop」、出撃準備画面は「TopStarter」の順で命名されている
    private static readonly Regex OutfitIconNamePattern = new Regex(@"^(?:(?:Starter|Better)(?<type>Top|Bottom|CD)|(?<type>Top|Bottom|CD)(?:Starter|Better))$");

    // リザルトの報酬（初回勝利の衣装など）はオブジェクト名が「Item」なので、アイコン画像名から引く。
    // 白（white）は Better、黒（black）は Starter。CD は ssr が Better
    private static readonly Regex OutfitIconSpritePattern = new Regex(@"^item_icon_(?<tier>n|sr|ssr)_(?:(?<color>white|black)_)?(?<type>top|bottom|CD)$", RegexOptions.IgnoreCase);

    [SerializeField]
    private ItemInfoPopupView _view;

    [SerializeField]
    [Tooltip("アイコン名から引き当てる装備アイテム一覧（Shared/Items）。")]
    private ItemData[] _items;

    [Header("Reward Materials（リザルトの報酬アイコン）")]
    [SerializeField]
    private string _normalMaterialName = "ノーマル素材";

    [SerializeField]
    private string _rareMaterialName = "レア素材";

    [SerializeField]
    private string _superRareMaterialName = "スーパーレア素材";

    [SerializeField]
    [TextArea(2, 4)]
    private string _materialDescription = "ノイズを浄化すると手に入る素材。アイテム合成所で衣装やCDの合成に使う。";

    private void Awake()
    {
        if (_view == null)
        {
            Debug.LogError("[ItemInfoPopupPresenter] _view が未設定です。", this);
            return;
        }

        if (_items == null || _items.Length == 0)
        {
            Debug.LogWarning("[ItemInfoPopupPresenter] _items が空のため、衣装アイコンの情報は表示できません。", this);
        }

        _view.OnCloseClicked.Subscribe(_ => _view.Hide()).AddTo(this);
    }

    /// <summary>
    /// 衣装・CD アイコンの情報を表示する。
    /// </summary>
    /// <param name="icon">長押しされたアイコン（オブジェクト名で装備を特定）。</param>
    public void ShowOutfitIcon(Image icon)
    {
        if (icon == null)
        {
            return;
        }

        if (!TryResolveOutfitItem(icon.gameObject.name, out ItemData item, out ItemType type)
            && !TryResolveOutfitItemBySprite(icon.sprite, out item, out type))
        {
            return;
        }

        ItemInfoTier tier = ResolveTier(icon.sprite);
        string itemName = string.IsNullOrEmpty(item.itemName) ? item.name : item.itemName;
        _view.ShowEquipment(
            icon.sprite,
            tier,
            itemName,
            $"{ResolveTypeLabel(type)}　{ResolveTierLabel(tier)}",
            PlayerCombatStatsResolver.GetItemMaxHpBonus(item),
            PlayerCombatStatsResolver.GetItemAttackBonus(item),
            item.description);
    }

    /// <summary>
    /// リザルトの報酬素材アイコンの情報を表示する。
    /// </summary>
    /// <param name="icon">長押しされた報酬アイコン（スプライト名でレア度を判定）。</param>
    public void ShowRewardMaterial(Image icon)
    {
        if (icon == null)
        {
            return;
        }

        ItemInfoTier tier = ResolveTier(icon.sprite);
        PlayerBattleRewardManager rewards = PlayerBattleRewardManager.Instance;
        int owned;
        string materialName;
        switch (tier)
        {
            case ItemInfoTier.SuperSuperRare:
                materialName = _superRareMaterialName;
                owned = rewards != null ? rewards.SuperRareCount : 0;
                break;
            case ItemInfoTier.SuperRare:
                materialName = _rareMaterialName;
                owned = rewards != null ? rewards.RareCount : 0;
                break;
            default:
                materialName = _normalMaterialName;
                owned = rewards != null ? rewards.NormalCount : 0;
                break;
        }

        _view.ShowMaterial(icon.sprite, tier, materialName, $"合成素材　{ResolveTierLabel(tier)}", owned, _materialDescription);
    }

    private bool TryResolveOutfitItem(string objectName, out ItemData item, out ItemType type)
    {
        item = null;
        type = ItemType.Top;
        Match match = OutfitIconNamePattern.Match(objectName);
        if (!match.Success || _items == null)
        {
            return false;
        }

        type = match.Groups["type"].Value switch
        {
            "Bottom" => ItemType.Bottom,
            "CD" => ItemType.CD,
            _ => ItemType.Top,
        };

        foreach (ItemData candidate in _items)
        {
            if (candidate != null
                && candidate.itemType == type
                && (OutfitItemVisualHelper.GetOutfitCurrentEquipmentChildName(type, candidate) == objectName
                    || OutfitItemVisualHelper.GetStageEquipmentChildName(type, candidate) == objectName))
            {
                item = candidate;
                return true;
            }
        }

        Debug.LogWarning($"[ItemInfoPopupPresenter] アイコン '{objectName}' に対応する ItemData がありません。", this);
        return false;
    }

    private bool TryResolveOutfitItemBySprite(Sprite sprite, out ItemData item, out ItemType type)
    {
        item = null;
        type = ItemType.Top;
        Match match = sprite != null ? OutfitIconSpritePattern.Match(sprite.name) : Match.Empty;
        if (!match.Success || _items == null)
        {
            return false;
        }

        string typeName = match.Groups["type"].Value.ToLowerInvariant();
        type = typeName == "bottom" ? ItemType.Bottom : typeName == "cd" ? ItemType.CD : ItemType.Top;
        bool better = type == ItemType.CD
            ? match.Groups["tier"].Value.ToLowerInvariant() == "ssr"
            : match.Groups["color"].Value.ToLowerInvariant() == "white";
        foreach (ItemData candidate in _items)
        {
            if (candidate != null && candidate.itemType == type && OutfitItemVisualHelper.IsBetterVariant(candidate) == better)
            {
                item = candidate;
                return true;
            }
        }

        Debug.LogWarning($"[ItemInfoPopupPresenter] アイコン画像 '{sprite.name}' に対応する ItemData がありません。", this);
        return false;
    }

    // アイテムの rarity は衣装では未設定のものがあるため、プレイヤーが見ている枠画像（_n / _sr / _ssr）に合わせる
    private static ItemInfoTier ResolveTier(Sprite sprite)
    {
        string spriteName = sprite != null ? sprite.name.ToLowerInvariant() : string.Empty;
        if (spriteName.Contains("ssr"))
        {
            return ItemInfoTier.SuperSuperRare;
        }

        return spriteName.Contains("_sr") ? ItemInfoTier.SuperRare : ItemInfoTier.Normal;
    }

    private static string ResolveTierLabel(ItemInfoTier tier)
    {
        switch (tier)
        {
            case ItemInfoTier.SuperSuperRare:
                return "SSR";
            case ItemInfoTier.SuperRare:
                return "SR";
            default:
                return "N";
        }
    }

    private static string ResolveTypeLabel(ItemType type)
    {
        switch (type)
        {
            case ItemType.Bottom:
                return "ボトムス";
            case ItemType.CD:
                return "CD";
            default:
                return "トップス";
        }
    }
}
