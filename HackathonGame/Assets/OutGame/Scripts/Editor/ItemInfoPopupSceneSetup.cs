#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 衣装画面（OutfitScene）・リザルト（ResultScene）・出撃準備（StageScene）に、長押しのアイテム情報ポップアップを追加する。
/// 見た目は衣装画面の左側アイテム詳細パネル（OUTFIT-ITEM_leftitem_*）の素材で組む。
/// </summary>
public static class ItemInfoPopupSceneSetup
{
    private const string MenuPath = "OutGame/Setup Item Info Popup";
    private const string OutfitScenePath = "Assets/Scenes/OutfitScene.unity";
    private const string ResultScenePath = "Assets/Scenes/ResultScene.unity";
    private const string StageScenePath = "Assets/Scenes/StageScene.unity";
    private const string SpriteDir = "Assets/OutGame/Sprites/ItemInfo";
    private const string ItemDir = "Assets/Shared/Items";
    private const string JapaneseFontPath = "Assets/Shared/Fonts/ZenAntique-Regular SDF.asset";
    private const string NumberFontPath = "Assets/Shared/Fonts/PlayfairDisplaySDF.asset";
    private const string CanvasName = "ItemInfoPopupCanvas";
    private const int CanvasSortingOrder = 500;

    // アウトゲーム各画面と同じキャンバス設定
    private static readonly Vector2 ReferenceResolution = new Vector2(2556f, 1179f);
    private static readonly Color SubTextColor = new Color(0.85f, 0.9f, 1f, 1f);
    private static readonly Color PanelBackingColor = new Color(0.16f, 0.19f, 0.28f, 0.75f);

    private static readonly Regex OutfitIconPattern = new Regex(@"^((Starter|Better)(Top|Bottom|CD)|(Top|Bottom|CD)(Starter|Better))$");
    private static readonly Regex RewardItemPattern = new Regex(@"^Item(_\d+)?$");

    private sealed class Assets
    {
        public TMP_FontAsset JapaneseFont;
        public TMP_FontAsset NumberFont;
    }

    [MenuItem(MenuPath)]
    public static void Setup()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return;
        }

        ConfigureSpriteImports();
        SetupScene(OutfitScenePath, ItemInfoLongPressTrigger.SourceKind.OutfitIcon);
        SetupScene(ResultScenePath, ItemInfoLongPressTrigger.SourceKind.RewardMaterial);
        SetupScene(StageScenePath, ItemInfoLongPressTrigger.SourceKind.OutfitIcon);
    }

    private static void ConfigureSpriteImports()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { SpriteDir }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!(AssetImporter.GetAtPath(path) is TextureImporter importer)
                || (importer.textureType == TextureImporterType.Sprite && importer.spriteImportMode == SpriteImportMode.Single && !importer.mipmapEnabled))
            {
                continue;
            }

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();
        }
    }

    private static void SetupScene(string scenePath, ItemInfoLongPressTrigger.SourceKind kind)
    {
        // シーンを開いた後にアセットを読む（シーン切り替えで先に読んだ参照が無効になるため）
        Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        Assets assets = new Assets
        {
            JapaneseFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(JapaneseFontPath),
            NumberFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(NumberFontPath),
        };
        if (assets.JapaneseFont == null || assets.NumberFont == null)
        {
            Debug.LogError($"[ItemInfoPopupSceneSetup] フォントが見つかりません: {JapaneseFontPath} / {NumberFontPath}");
            return;
        }

        // 既存のポップアップはこのツールの生成物なので作り直す
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name == CanvasName)
            {
                Object.DestroyImmediate(root);
            }
        }

        ItemInfoPopupPresenter presenter = BuildPopup(assets);
        int triggerCount = AttachTriggers(scene, presenter, kind);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"[ItemInfoPopupSceneSetup] {scene.name}: ポップアップを追加し、{triggerCount} 個のアイコンに長押しを設定しました。");
    }

    private static int AttachTriggers(Scene scene, ItemInfoPopupPresenter presenter, ItemInfoLongPressTrigger.SourceKind kind)
    {
        List<Image> targets = new List<Image>();
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (Image image in root.GetComponentsInChildren<Image>(true))
            {
                if (IsTarget(image, kind))
                {
                    targets.Add(image);
                }
            }
        }

        foreach (Image image in targets)
        {
            image.raycastTarget = true;
            EnsurePressFeedbackButton(image);
            if (!image.TryGetComponent(out ItemInfoLongPressTrigger trigger))
            {
                trigger = image.gameObject.AddComponent<ItemInfoLongPressTrigger>();
            }

            // リザルトの報酬枠でも、素材ではなく衣装（初回勝利の報酬）なら衣装として出す
            ItemInfoLongPressTrigger.SourceKind iconKind = kind == ItemInfoLongPressTrigger.SourceKind.RewardMaterial
                && !IsDropItemSprite(image)
                ? ItemInfoLongPressTrigger.SourceKind.OutfitIcon
                : kind;
            SerializedObject serialized = new SerializedObject(trigger);
            serialized.FindProperty("_presenter").objectReferenceValue = presenter;
            serialized.FindProperty("_sourceKind").enumValueIndex = (int)iconKind;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        return targets.Count;
    }

    /// <summary>
    /// 出撃準備画面の装備アイコンは Image だけで押下反応が無いため、衣装画面のアイコンと同じく
    /// クリック処理なしの Button（ColorTint）を付ける。押下時の縮小演出とクリック音は
    /// UIButtonPressFeedbackSceneBootstrap / OutGameUIButtonClickSoundBootstrap が Button に自動で付与する。
    /// </summary>
    private static void EnsurePressFeedbackButton(Image image)
    {
        Transform parent = image.transform.parent;
        if (parent == null || parent.name != "Equipment" || image.TryGetComponent(out Button _))
        {
            return;
        }

        Button button = image.gameObject.AddComponent<Button>();
        button.transition = Selectable.Transition.ColorTint;
        button.targetGraphic = image;
    }

    private static bool IsTarget(Image image, ItemInfoLongPressTrigger.SourceKind kind)
    {
        string objectName = image.gameObject.name;
        if (kind == ItemInfoLongPressTrigger.SourceKind.OutfitIcon)
        {
            // 衣装画面の現在の装備欄・着替えの選択リストと、出撃準備画面の装備欄（ClotheStatus の詳細表示は除外）
            Transform parent = image.transform.parent;
            return OutfitIconPattern.IsMatch(objectName)
                && parent != null
                && (parent.name == "CurrentEquipment" || parent.name.EndsWith("Select") || parent.name == "Equipment");
        }

        return RewardItemPattern.IsMatch(objectName)
            && image.transform.parent != null
            && image.transform.parent.name == "Frame"
            && image.sprite != null
            && (IsDropItemSprite(image) || image.sprite.name.StartsWith("item_icon"));
    }

    private static bool IsDropItemSprite(Image image)
    {
        return image.sprite != null && image.sprite.name.Contains("dropitem");
    }

    // ---------------------------------------------------------------- popup

    private static ItemInfoPopupPresenter BuildPopup(Assets assets)
    {
        GameObject canvasObject = new GameObject(CanvasName, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = CanvasSortingOrder;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = ReferenceResolution;
        scaler.matchWidthOrHeight = 0f;

        GameObject root = CreateStretched(canvasObject.transform, "ItemInfoPopup");
        CanvasGroup group = root.AddComponent<CanvasGroup>();

        // 暗幕は出さず、透明な受け皿だけ敷いて「どこかをタップで閉じる」を受ける
        Image dismissImage = CreateImage(root.transform, "DismissArea", null, Vector2.zero, Vector2.zero);
        SetStretch(dismissImage.transform);
        dismissImage.color = Color.clear;
        PopupDismissArea dismissArea = dismissImage.gameObject.AddComponent<PopupDismissArea>();

        Image panel = CreateImage(root.transform, "Panel", LoadSprite("ITEMINFO_panel"), Vector2.zero, new Vector2(654f, 778f));
        Transform p = panel.transform;

        // 元素材の面板は半透明（明るい背景の上で使う前提）なので、暗幕の上でも読めるよう枠の内側に深い色を敷く
        Image backing = CreateImage(p, "Backing", null, Vector2.zero, new Vector2(640f, 764f));
        backing.color = PanelBackingColor;
        backing.raycastTarget = false;

        TextMeshProUGUI nameText = CreateText(p, "Name", "Item", assets.JapaneseFont, 50f, FontStyles.Bold, Color.white, new Vector2(0f, 320f), new Vector2(580f, 70f));
        TextMeshProUGUI categoryText = CreateText(p, "Category", "トップス　N", assets.JapaneseFont, 30f, FontStyles.Normal, SubTextColor, new Vector2(0f, 262f), new Vector2(580f, 44f));

        Image iconBackground = CreateImage(p, "IconBackground", LoadSprite("ITEMINFO_iconbg_n"), new Vector2(0f, 75f), new Vector2(482f, 298f));
        Image icon = CreateImage(iconBackground.transform, "Icon", null, Vector2.zero, new Vector2(230f, 230f));
        icon.preserveAspect = true;

        GameObject statsRow = new GameObject("Stats", typeof(RectTransform));
        statsRow.transform.SetParent(p, false);
        SetRect(statsRow.transform, new Vector2(0f, -130f), new Vector2(560f, 60f));
        TextMeshProUGUI hpText = CreateStatTag(statsRow.transform, "Hp", "ITEMINFO_stat_hp", new Vector2(-125f, 0f), assets);
        TextMeshProUGUI attackText = CreateStatTag(statsRow.transform, "Attack", "ITEMINFO_stat_attack", new Vector2(125f, 0f), assets);

        TextMeshProUGUI ownedText = CreateText(p, "Owned", "所持数　0", assets.JapaneseFont, 40f, FontStyles.Bold, Color.white, new Vector2(0f, -130f), new Vector2(560f, 60f));

        TextMeshProUGUI description = CreateText(p, "Description", string.Empty, assets.JapaneseFont, 30f, FontStyles.Normal, Color.white, new Vector2(0f, -265f), new Vector2(560f, 170f));
        description.textWrappingMode = TextWrappingModes.Normal;
        description.alignment = TextAlignmentOptions.Top;

        ItemInfoPopupView view = canvasObject.AddComponent<ItemInfoPopupView>();
        SerializedObject serializedView = new SerializedObject(view);
        serializedView.FindProperty("_root").objectReferenceValue = root;
        serializedView.FindProperty("_canvasGroup").objectReferenceValue = group;
        serializedView.FindProperty("_panel").objectReferenceValue = panel.rectTransform;
        serializedView.FindProperty("_dismissArea").objectReferenceValue = dismissArea;
        serializedView.FindProperty("_iconBackground").objectReferenceValue = iconBackground;
        serializedView.FindProperty("_icon").objectReferenceValue = icon;
        serializedView.FindProperty("_nameText").objectReferenceValue = nameText;
        serializedView.FindProperty("_categoryText").objectReferenceValue = categoryText;
        serializedView.FindProperty("_statsRow").objectReferenceValue = statsRow;
        serializedView.FindProperty("_hpText").objectReferenceValue = hpText;
        serializedView.FindProperty("_attackText").objectReferenceValue = attackText;
        serializedView.FindProperty("_ownedText").objectReferenceValue = ownedText;
        serializedView.FindProperty("_descriptionText").objectReferenceValue = description;
        serializedView.FindProperty("_normalBackground").objectReferenceValue = LoadSprite("ITEMINFO_iconbg_n");
        serializedView.FindProperty("_superRareBackground").objectReferenceValue = LoadSprite("ITEMINFO_iconbg_sr");
        serializedView.FindProperty("_superSuperRareBackground").objectReferenceValue = LoadSprite("ITEMINFO_iconbg_ssr");
        serializedView.ApplyModifiedPropertiesWithoutUndo();

        ItemInfoPopupPresenter presenter = canvasObject.AddComponent<ItemInfoPopupPresenter>();
        SerializedObject serializedPresenter = new SerializedObject(presenter);
        serializedPresenter.FindProperty("_view").objectReferenceValue = view;
        SerializedProperty items = serializedPresenter.FindProperty("_items");
        List<ItemData> itemAssets = LoadItems();
        items.arraySize = itemAssets.Count;
        for (int i = 0; i < itemAssets.Count; i++)
        {
            items.GetArrayElementAtIndex(i).objectReferenceValue = itemAssets[i];
        }

        serializedPresenter.ApplyModifiedPropertiesWithoutUndo();
        root.SetActive(false);
        return presenter;
    }

    /// <summary>衣装画面のステータス枠（♥ / マイク）に数値を載せたタグ。</summary>
    private static TextMeshProUGUI CreateStatTag(Transform parent, string objectName, string frameSprite, Vector2 position, Assets assets)
    {
        Image frame = CreateImage(parent, objectName, LoadSprite(frameSprite), position, new Vector2(207f, 58f));
        frame.raycastTarget = false;
        TextMeshProUGUI value = CreateText(frame.transform, "Value", "+0", assets.NumberFont, 40f, FontStyles.Normal, Color.white, new Vector2(35f, 0f), new Vector2(120f, 58f));
        return value;
    }

    private static List<ItemData> LoadItems()
    {
        List<ItemData> items = new List<ItemData>();
        foreach (string guid in AssetDatabase.FindAssets("t:ItemData", new[] { ItemDir }))
        {
            ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(AssetDatabase.GUIDToAssetPath(guid));
            if (item != null)
            {
                items.Add(item);
            }
        }

        return items;
    }

    private static Sprite LoadSprite(string name)
    {
        Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{SpriteDir}/{name}.png");
        if (sprite == null)
        {
            Debug.LogError($"[ItemInfoPopupSceneSetup] スプライトが見つかりません: {SpriteDir}/{name}.png");
        }

        return sprite;
    }

    private static GameObject CreateStretched(Transform parent, string objectName)
    {
        GameObject go = new GameObject(objectName, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        SetStretch(go.transform);
        return go;
    }

    private static void SetStretch(Transform transform)
    {
        RectTransform rect = (RectTransform)transform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private static void SetRect(Transform transform, Vector2 position, Vector2 size)
    {
        RectTransform rect = (RectTransform)transform;
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    private static Image CreateImage(Transform parent, string objectName, Sprite sprite, Vector2 position, Vector2 size)
    {
        GameObject go = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        SetRect(go.transform, position, size);
        Image image = go.GetComponent<Image>();
        image.sprite = sprite;
        return image;
    }

    private static TextMeshProUGUI CreateText(
        Transform parent,
        string objectName,
        string text,
        TMP_FontAsset font,
        float fontSize,
        FontStyles style,
        Color color,
        Vector2 position,
        Vector2 size)
    {
        GameObject go = new GameObject(objectName, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        SetRect(go.transform, position, size);
        TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
        tmp.font = font;
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.fontStyle = style;
        tmp.color = color;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.raycastTarget = false;
        return tmp;
    }
}
#endif
