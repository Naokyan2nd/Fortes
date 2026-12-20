/// <summary>
/// インゲームから装備中 CD を参照する（未初期化時は空文字）。
/// </summary>
public static class EquippedCdResolver
{
    /// <summary>装備中 CD の安定 ID。取得できなければ空文字。</summary>
    public static string GetEquippedCdId()
    {
        return OutfitLoadoutManager.GetStableItemId(GetEquippedCd());
    }

    /// <summary>装備中 CD。取得できなければ null。</summary>
    public static ItemData GetEquippedCd()
    {
        OutfitLoadoutManager loadout = OutfitLoadoutManager.Instance;
        if (loadout == null || InventoryManager.Instance == null)
        {
            return null;
        }

        return loadout.GetSelected(ItemType.CD);
    }
}
