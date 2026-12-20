#if UNITY_EDITOR
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// HomeScene の右上にメニューボタンと、音量設定・タイトルへ戻るのメニューを追加する。
/// 見た目は Home のポップアップ（白枠カード・紺の平行四辺形ボタン）と出撃準備画面のステータスバーに揃える。
/// </summary>
public static class OutGameMenuSceneSetup
{
    private const string MenuPath = "OutGame/Setup Out-Game Menu";
    private const string HomeScenePath = "Assets/Scenes/HomeScene.unity";
    private const string SpriteDir = "Assets/OutGame/Sprites/OutGameMenu";
    private const string JapaneseFontPath = "Assets/Shared/Fonts/ZenAntique-Regular SDF.asset";
    private const string NumberFontPath = "Assets/Shared/Fonts/PlayfairDisplaySDF.asset";
    private const string CanvasName = "OutGameMenuCanvas";
    private const string CreditsTextPath = "Assets/OutGame/Data/Credits.txt";
    private const int CanvasSortingOrder = 400;

    private static readonly Vector2 ReferenceResolution = new Vector2(2556f, 1179f);
    private static readonly Color DimColor = new Color(0f, 0f, 0f, 0.55f);
    // 出撃準備画面の「現在の装備」見出し（暗い面の上：明るいタブ＋紺文字＋白線）
    private static readonly Color HeaderColor = new Color(0.92f, 0.93f, 0.97f, 1f);
    private static readonly Color HeaderTextColor = new Color(0.07f, 0.1f, 0.22f, 1f);
    private static readonly Color HeaderLineColor = new Color(0.92f, 0.93f, 0.97f, 1f);

    // 無地ボタンを横に伸ばすための 9 スライス（左の縦辺・右の斜辺は伸ばさない）
    private static readonly Vector4 BlankButtonBorder = new Vector4(30f, 0f, 44f, 0f);
    // カードは白い角丸枠を伸ばさないよう 9 スライス（枠＋角丸が収まる幅）
    private static readonly Vector4 CardBorder = new Vector4(60f, 60f, 60f, 60f);
    private static readonly Vector2 MenuButtonSize = new Vector2(126f, 109f);
    private static readonly Vector2 MenuButtonMargin = new Vector2(40f, 30f);
    private static readonly Vector2 CardSize = new Vector2(824f, 800f);
    private static readonly Vector2 CreditsCardSize = new Vector2(1236f, 900f);
    private static readonly Color ButtonLabelColor = new Color(0.78f, 0.84f, 1f, 1f);

    private sealed class Fonts
    {
        public TMP_FontAsset Japanese;
        public TMP_FontAsset Number;
    }

    [MenuItem(MenuPath)]
    public static void Setup()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return;
        }

        ConfigureSpriteImports();
        Scene scene = EditorSceneManager.OpenScene(HomeScenePath, OpenSceneMode.Single);
        Fonts fonts = new Fonts
        {
            Japanese = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(JapaneseFontPath),
            Number = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(NumberFontPath),
        };
        if (fonts.Japanese == null || fonts.Number == null)
        {
            Debug.LogError($"[OutGameMenuSceneSetup] フォントが見つかりません: {JapaneseFontPath} / {NumberFontPath}");
            return;
        }

        // 既存のメニューはこのツールの生成物なので作り直す
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name == CanvasName)
            {
                Object.DestroyImmediate(root);
            }
        }

        BuildMenu(fonts);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[OutGameMenuSceneSetup] HomeScene にメニューを追加しました。");
    }

    private static void ConfigureSpriteImports()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { SpriteDir }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!(AssetImporter.GetAtPath(path) is TextureImporter importer))
            {
                continue;
            }

            Vector4 border = path.EndsWith("MENU_button_blank.png") ? BlankButtonBorder
                : path.EndsWith("MENU_card.png") ? CardBorder
                : Vector4.zero;
            if (importer.textureType == TextureImporterType.Sprite
                && importer.spriteImportMode == SpriteImportMode.Single
                && !importer.mipmapEnabled
                && importer.spriteBorder == border)
            {
                continue;
            }

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.spriteBorder = border;
            importer.SaveAndReimport();
        }
    }

    private static void BuildMenu(Fonts fonts)
    {
        GameObject canvasObject = new GameObject(CanvasName, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = CanvasSortingOrder;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = ReferenceResolution;
        scaler.matchWidthOrHeight = 0f;

        // 右上のメニューボタン（ノッチ・角丸を避けて Safe Area 内）
        GameObject safeArea = CreateStretched(canvasObject.transform, "SafeArea");
        safeArea.AddComponent<SafeAreaFitter>();
        Image menuButtonImage = CreateImage(safeArea.transform, "MenuButton", LoadSprite("MENU_button_menu"));
        RectTransform menuButtonRect = menuButtonImage.rectTransform;
        menuButtonRect.anchorMin = Vector2.one;
        menuButtonRect.anchorMax = Vector2.one;
        menuButtonRect.anchoredPosition = new Vector2(-MenuButtonMargin.x - MenuButtonSize.x * 0.5f, -MenuButtonMargin.y - MenuButtonSize.y * 0.5f);
        menuButtonRect.sizeDelta = MenuButtonSize;
        Button menuButton = menuButtonImage.gameObject.AddComponent<Button>();
        menuButton.targetGraphic = menuButtonImage;
        CanvasGroup menuButtonGroup = menuButtonImage.gameObject.AddComponent<CanvasGroup>();

        // メニュー本体
        GameObject menuRoot = CreateStretched(canvasObject.transform, "Menu");
        CanvasGroup menuGroup = menuRoot.AddComponent<CanvasGroup>();
        Image dim = CreateImage(menuRoot.transform, "Dim", null);
        SetStretch(dim.transform);
        dim.color = DimColor;
        PopupDismissArea dismissArea = dim.gameObject.AddComponent<PopupDismissArea>();

        Image card = CreateImage(menuRoot.transform, "Card", LoadSprite("MENU_card"));
        card.type = Image.Type.Sliced;
        SetRect(card.transform, Vector2.zero, CardSize);
        Transform c = card.transform;

        // Home ポップアップと同じく、閉じるボタンはカード右上の角に重ねる
        Image closeImage = CreateImage(c, "CloseButton", LoadSprite("MENU_button_close"));
        SetRect(closeImage.transform, new Vector2(CardSize.x * 0.5f + 20f, CardSize.y * 0.5f - 20f), MenuButtonSize);
        Button closeButton = closeImage.gameObject.AddComponent<Button>();
        closeButton.targetGraphic = closeImage;

        CreateText(c, "Title", "メニュー", fonts.Japanese, 64f, FontStyles.Bold, new Vector2(0f, 310f), new Vector2(600f, 90f), TextAlignmentOptions.Center);

        CreateSectionHeader(c, "SoundHeader", "サウンド", 215f, fonts);
        (Slider masterSlider, TextMeshProUGUI masterValue) = CreateVolumeRow(c, "MasterRow", "マスター", 125f, fonts);
        (Slider bgmSlider, TextMeshProUGUI bgmValue) = CreateVolumeRow(c, "BgmRow", "BGM", 35f, fonts);
        (Slider seSlider, TextMeshProUGUI seValue) = CreateVolumeRow(c, "SeRow", "SE", -55f, fonts);

        CreateSectionHeader(c, "OtherHeader", "その他", -160f, fonts);
        Button creditsButton = CreateWideButton(c, "CreditsButton", "クレジット", new Vector2(-170f, -270f), fonts);
        Button toTitleButton = CreateWideButton(c, "ToTitleButton", "タイトルへ戻る", new Vector2(170f, -270f), fonts);

        (GameObject creditsRoot, CanvasGroup creditsGroup, RectTransform creditsCard, Button creditsClose,
            PopupDismissArea creditsDismiss, ScrollRect creditsScroll, TextMeshProUGUI creditsText) = BuildCredits(menuRoot.transform, fonts);

        OutGameMenuView view = canvasObject.AddComponent<OutGameMenuView>();
        SerializedObject serializedView = new SerializedObject(view);
        serializedView.FindProperty("_menuButton").objectReferenceValue = menuButton;
        serializedView.FindProperty("_menuButtonCanvasGroup").objectReferenceValue = menuButtonGroup;
        serializedView.FindProperty("_menuRoot").objectReferenceValue = menuRoot;
        serializedView.FindProperty("_menuCanvasGroup").objectReferenceValue = menuGroup;
        serializedView.FindProperty("_card").objectReferenceValue = card.rectTransform;
        serializedView.FindProperty("_closeButton").objectReferenceValue = closeButton;
        serializedView.FindProperty("_dismissArea").objectReferenceValue = dismissArea;
        serializedView.FindProperty("_toTitleButton").objectReferenceValue = toTitleButton;
        serializedView.FindProperty("_creditsButton").objectReferenceValue = creditsButton;
        serializedView.FindProperty("_creditsRoot").objectReferenceValue = creditsRoot;
        serializedView.FindProperty("_creditsCanvasGroup").objectReferenceValue = creditsGroup;
        serializedView.FindProperty("_creditsCard").objectReferenceValue = creditsCard;
        serializedView.FindProperty("_creditsCloseButton").objectReferenceValue = creditsClose;
        serializedView.FindProperty("_creditsDismissArea").objectReferenceValue = creditsDismiss;
        serializedView.FindProperty("_creditsScroll").objectReferenceValue = creditsScroll;
        serializedView.FindProperty("_creditsText").objectReferenceValue = creditsText;
        serializedView.FindProperty("_creditsSource").objectReferenceValue = AssetDatabase.LoadAssetAtPath<TextAsset>(CreditsTextPath);
        serializedView.FindProperty("_masterSlider").objectReferenceValue = masterSlider;
        serializedView.FindProperty("_bgmSlider").objectReferenceValue = bgmSlider;
        serializedView.FindProperty("_seSlider").objectReferenceValue = seSlider;
        serializedView.FindProperty("_masterValueText").objectReferenceValue = masterValue;
        serializedView.FindProperty("_bgmValueText").objectReferenceValue = bgmValue;
        serializedView.FindProperty("_seValueText").objectReferenceValue = seValue;
        serializedView.ApplyModifiedPropertiesWithoutUndo();

        OutGameMenuPresenter presenter = canvasObject.AddComponent<OutGameMenuPresenter>();
        SerializedObject serializedPresenter = new SerializedObject(presenter);
        serializedPresenter.FindProperty("_view").objectReferenceValue = view;
        serializedPresenter.FindProperty("_homeSceneManager").objectReferenceValue =
            Object.FindFirstObjectByType<HomeSceneManager>(FindObjectsInactive.Include);
        serializedPresenter.ApplyModifiedPropertiesWithoutUndo();

        menuRoot.SetActive(false);
    }

    /// <summary>Home ポップアップの × ボタンを横に伸ばした、紺の平行四辺形ボタン。</summary>
    private static Button CreateWideButton(Transform parent, string objectName, string label, Vector2 position, Fonts fonts)
    {
        Image image = CreateImage(parent, objectName, LoadSprite("MENU_button_blank"));
        image.type = Image.Type.Sliced;
        SetRect(image.transform, position, new Vector2(320f, 96f));
        Button button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        TextMeshProUGUI text = CreateText(image.transform, "Label", label, fonts.Japanese, 34f, FontStyles.Bold, new Vector2(-8f, 0f), new Vector2(260f, 96f), TextAlignmentOptions.Center);
        text.color = ButtonLabelColor;
        return button;
    }

    /// <summary>
    /// クレジット画面：メニューと同じ白枠カードに、スクロールできる本文。メニューの上に重ねて出す。
    /// </summary>
    private static (GameObject root, CanvasGroup group, RectTransform card, Button close, PopupDismissArea dismiss, ScrollRect scroll, TextMeshProUGUI text)
        BuildCredits(Transform menuRoot, Fonts fonts)
    {
        GameObject root = CreateStretched(menuRoot, "Credits");
        CanvasGroup group = root.AddComponent<CanvasGroup>();
        Image dim = CreateImage(root.transform, "Dim", null);
        SetStretch(dim.transform);
        dim.color = DimColor;
        PopupDismissArea dismiss = dim.gameObject.AddComponent<PopupDismissArea>();

        Image card = CreateImage(root.transform, "Card", LoadSprite("MENU_card"));
        card.type = Image.Type.Sliced;
        SetRect(card.transform, Vector2.zero, CreditsCardSize);

        Image closeImage = CreateImage(card.transform, "CloseButton", LoadSprite("MENU_button_close"));
        SetRect(closeImage.transform, new Vector2(CreditsCardSize.x * 0.5f + 20f, CreditsCardSize.y * 0.5f - 20f), MenuButtonSize);
        Button close = closeImage.gameObject.AddComponent<Button>();
        close.targetGraphic = closeImage;

        CreateText(card.transform, "Title", "クレジット", fonts.Japanese, 64f, FontStyles.Bold, new Vector2(0f, 360f), new Vector2(800f, 90f), TextAlignmentOptions.Center);

        // スクロール領域（RectMask2D で切り抜き、本文の高さに合わせて伸びる）
        GameObject viewport = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D));
        viewport.transform.SetParent(card.transform, false);
        SetRect(viewport.transform, new Vector2(0f, -40f), new Vector2(CreditsCardSize.x - 160f, 680f));
        Image viewportHit = viewport.AddComponent<Image>();
        viewportHit.color = Color.clear;

        GameObject content = new GameObject("Content", typeof(RectTransform), typeof(ContentSizeFitter));
        content.transform.SetParent(viewport.transform, false);
        RectTransform contentRect = (RectTransform)content.transform;
        contentRect.anchorMin = new Vector2(0f, 1f);
        contentRect.anchorMax = new Vector2(1f, 1f);
        contentRect.pivot = new Vector2(0.5f, 1f);
        contentRect.anchoredPosition = Vector2.zero;
        contentRect.sizeDelta = Vector2.zero;
        content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        TextMeshProUGUI text = content.AddComponent<TextMeshProUGUI>();
        text.font = fonts.Japanese;
        text.fontSize = 38f;
        text.color = Color.white;
        text.alignment = TextAlignmentOptions.Top;
        text.textWrappingMode = TextWrappingModes.Normal;
        text.raycastTarget = false;
        text.margin = new Vector4(0f, 10f, 0f, 40f);

        ScrollRect scroll = viewport.AddComponent<ScrollRect>();
        scroll.content = contentRect;
        scroll.viewport = (RectTransform)viewport.transform;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Elastic;
        scroll.scrollSensitivity = 40f;

        root.SetActive(false);
        return (root, group, card.rectTransform, close, dismiss, scroll, text);
    }

    /// <summary>出撃準備画面の「現在の装備」と同じ、タブ＋下線の見出し。</summary>
    private static void CreateSectionHeader(Transform parent, string objectName, string label, float y, Fonts fonts)
    {
        GameObject root = new GameObject(objectName, typeof(RectTransform));
        root.transform.SetParent(parent, false);
        SetRect(root.transform, new Vector2(0f, y), new Vector2(620f, 56f));

        Image line = CreateImage(root.transform, "Line", null);
        SetRect(line.transform, new Vector2(0f, -26f), new Vector2(620f, 3f));
        line.color = HeaderLineColor;
        line.raycastTarget = false;

        Image tab = CreateImage(root.transform, "Tab", null);
        SetRect(tab.transform, new Vector2(-200f, 0f), new Vector2(220f, 54f));
        tab.color = HeaderColor;
        tab.raycastTarget = false;
        TextMeshProUGUI text = CreateText(tab.transform, "Label", label, fonts.Japanese, 32f, FontStyles.Bold, Vector2.zero, new Vector2(220f, 54f), TextAlignmentOptions.Center);
        text.color = HeaderTextColor;
    }

    private static (Slider slider, TextMeshProUGUI valueText) CreateVolumeRow(Transform parent, string objectName, string label, float y, Fonts fonts)
    {
        GameObject row = new GameObject(objectName, typeof(RectTransform));
        row.transform.SetParent(parent, false);
        SetRect(row.transform, new Vector2(0f, y), new Vector2(620f, 80f));

        CreateText(row.transform, "Label", label, fonts.Japanese, 38f, FontStyles.Bold, new Vector2(-220f, 0f), new Vector2(180f, 80f), TextAlignmentOptions.MidlineLeft);

        Slider slider = CreateBarSlider(row.transform);
        SetRect(slider.transform, new Vector2(55f, 0f), new Vector2(340f, 44f));

        TextMeshProUGUI value = CreateText(row.transform, "Value", "100", fonts.Number, 40f, FontStyles.Normal, new Vector2(265f, 0f), new Vector2(100f, 80f), TextAlignmentOptions.MidlineRight);
        return (slider, value);
    }

    /// <summary>出撃準備画面のステータスバー（白地＋青）を使ったスライダー。</summary>
    private static Slider CreateBarSlider(Transform parent)
    {
        GameObject go = new GameObject("Slider", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        Slider slider = go.AddComponent<Slider>();

        // 触りやすいよう判定は行全体の高さで取り、見た目のバーは細く
        Image hitArea = CreateImage(go.transform, "HitArea", null);
        SetStretch(hitArea.transform);
        hitArea.color = Color.clear;

        Image background = CreateImage(go.transform, "Background", LoadSprite("MENU_slider_base"));
        SetRect(background.transform, Vector2.zero, new Vector2(340f, 15f));
        background.raycastTarget = false;

        GameObject fillArea = new GameObject("Fill Area", typeof(RectTransform));
        fillArea.transform.SetParent(go.transform, false);
        SetRect(fillArea.transform, Vector2.zero, new Vector2(340f, 15f));
        Image fill = CreateImage(fillArea.transform, "Fill", LoadSprite("MENU_slider_blue"));
        SetStretch(fill.transform);
        fill.raycastTarget = false;

        GameObject handleArea = new GameObject("Handle Slide Area", typeof(RectTransform));
        handleArea.transform.SetParent(go.transform, false);
        SetStretch(handleArea.transform);
        Image handle = CreateImage(handleArea.transform, "Handle", null);
        RectTransform handleRect = handle.rectTransform;
        handleRect.anchorMin = new Vector2(1f, 0f);
        handleRect.anchorMax = new Vector2(1f, 1f);
        handleRect.sizeDelta = new Vector2(14f, -6f);
        handle.color = Color.white;

        slider.fillRect = (RectTransform)fill.transform;
        slider.handleRect = handleRect;
        slider.targetGraphic = handle;
        slider.transition = Selectable.Transition.None;
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.value = 1f;
        return slider;
    }

    private static Sprite LoadSprite(string name)
    {
        Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{SpriteDir}/{name}.png");
        if (sprite == null)
        {
            Debug.LogError($"[OutGameMenuSceneSetup] スプライトが見つかりません: {SpriteDir}/{name}.png");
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

    private static Image CreateImage(Transform parent, string objectName, Sprite sprite)
    {
        GameObject go = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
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
        Vector2 position,
        Vector2 size,
        TextAlignmentOptions alignment)
    {
        GameObject go = new GameObject(objectName, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        SetRect(go.transform, position, size);
        TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
        tmp.font = font;
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.fontStyle = style;
        tmp.color = Color.white;
        tmp.alignment = alignment;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.raycastTarget = false;
        return tmp;
    }
}
#endif
