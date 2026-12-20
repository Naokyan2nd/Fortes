#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// ノイズ図鑑のセットアップ：スプライト設定・図鑑データ・NoiseBookScene の生成・Home への「図鑑」ボタン追加。
/// 画面構成は合成所（CraftScene）のヘッダー／戻るボタン／カードに揃える。
/// </summary>
public static class NoiseBookSceneSetup
{
    private const string MenuPath = "OutGame/Setup Noise Book";
    private const string IntroMenuPath = "OutGame/Setup Noise Book Home Intro";
    // 右向き矢印のページ（合成所の紹介）を元にし、図鑑ボタンの左から指す
    private const string IntroTemplatePanelName = "Panel4";
    private const string IntroText = "これまでに出会ったノイズは\nここで確認できます。\n浄化したノイズは、詳しい情報が\n図鑑に記録されます。";
    private const string LegacyIntroText = "これまでに出会ったノイズはここで確認できます。\n浄化したノイズは、詳しい情報が図鑑に記録されます。";
    private const float IntroArrowGap = 24f;
    private const float IntroTextGap = 36f;
    private const string SpriteDir = "Assets/OutGame/Sprites/NoiseBook";
    private const string CatalogPath = "Assets/OutGame/Data/NoiseBookCatalog.asset";
    private const string ScenePath = "Assets/Scenes/NoiseBookScene.unity";
    private const string HomeScenePath = "Assets/Scenes/HomeScene.unity";
    private const string FontAssetPath = "Assets/Shared/Fonts/ZenAntique-Regular SDF.asset";
    private const string EnemyDir = "Assets/InGame/Data/Enemies";

    // 合成所（CraftScene）と同じキャンバス・配置
    private static readonly Vector2 ReferenceResolution = new Vector2(2556f, 1179f);
    private static readonly Color CameraBackground = new Color(0.19215687f, 0.3019608f, 0.4745098f, 0f);
    private static readonly Vector2 BackgroundSize = new Vector2(2256.628f, 1179f);
    private static readonly Vector2 BackgroundPosition = new Vector2(0f, -63f);
    private static readonly Vector2 BackButtonSize = new Vector2(173.04816f, 143.00002f);
    private static readonly Vector2 BackButtonPosition = new Vector2(-1085f, 415f);
    private static readonly Vector2 CardSize = new Vector2(383f, 520f);
    private const float CardSpacing = 550f;
    private const float CardCenterY = -60f;

    // 背景右端（x≈1128）の内側で、タイトル文字と同じ高さ
    private static readonly Vector2 ProgressTextPosition = new Vector2(660f, 362f);

    // Home：合成所ボタンと同じサイズで、バトルボタンの上に置く
    private static readonly Vector2 HomeButtonSize = new Vector2(471.11502f, 182f);
    private static readonly Vector2 HomeButtonPosition = new Vector2(934.73f, 140f);

    private sealed class CatalogSeed
    {
        public string EnemyAsset;
        public string DisplayName;
        public NoiseRarity Rarity;
        public string Description;
        public string Portrait;
    }

    private static readonly CatalogSeed[] Seeds =
    {
        new CatalogSeed
        {
            EnemyAsset = "WhiteEnemy", DisplayName = "ホワイトノイズ", Rarity = NoiseRarity.Normal, Portrait = "NOISEBOOK_noise_white",
            Description = "街のあちこちを漂う、もっともよく見かけるノイズ。白い棘で周りの音をかき乱す。",
        },
        new CatalogSeed
        {
            EnemyAsset = "BlackEnemy", DisplayName = "ブラックノイズ", Rarity = NoiseRarity.Normal, Portrait = "NOISEBOOK_noise_black",
            Description = "夜の雑踏にまぎれて現れる黒いノイズ。打たれ強く、じわじわと音を蝕んでいく。",
        },
        new CatalogSeed
        {
            EnemyAsset = "GreenEnemy", DisplayName = "グリーンノイズ", Rarity = NoiseRarity.Rare, Portrait = "NOISEBOOK_noise_green",
            Description = "レアステージに潜む緑のノイズ。体力が高く、鋭い一撃を放ってくる。",
        },
        new CatalogSeed
        {
            EnemyAsset = "EliteEnemy", DisplayName = "エリートノイズ", Rarity = NoiseRarity.SuperRare, Portrait = "NOISEBOOK_noise_elite",
            Description = "スーパーレアステージの奥に君臨する極彩色のノイズ。強烈な攻撃に要注意。",
        },
    };

    [MenuItem(MenuPath)]
    public static void Setup()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return;
        }

        ConfigureSpriteImports();
        if (EnsureCatalog() == null)
        {
            return;
        }

        if (!BuildNoiseBookScene())
        {
            return;
        }

        AddSceneToBuildSettings();
        AddHomeButton();
    }

    // ---------------------------------------------------------------- assets

    private static void ConfigureSpriteImports()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { SpriteDir }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!(AssetImporter.GetAtPath(path) is TextureImporter importer))
            {
                continue;
            }

            bool changed = importer.textureType != TextureImporterType.Sprite
                || importer.spriteImportMode != SpriteImportMode.Single
                || importer.mipmapEnabled
                || !importer.alphaIsTransparency;
            if (!changed)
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

    private static Sprite LoadSprite(string name)
    {
        Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{SpriteDir}/{name}.png");
        if (sprite == null)
        {
            Debug.LogError($"[NoiseBookSceneSetup] スプライトが見つかりません: {SpriteDir}/{name}.png");
        }

        return sprite;
    }

    /// <summary>図鑑データを作る（既にあれば中身は触らない：手で編集した名前・説明を保持するため）。</summary>
    private static NoiseBookCatalogSO EnsureCatalog()
    {
        NoiseBookCatalogSO existing = AssetDatabase.LoadAssetAtPath<NoiseBookCatalogSO>(CatalogPath);
        if (existing != null)
        {
            return existing;
        }

        string directory = System.IO.Path.GetDirectoryName(CatalogPath);
        if (!AssetDatabase.IsValidFolder(directory))
        {
            AssetDatabase.CreateFolder("Assets/OutGame", "Data");
        }

        NoiseBookCatalogSO catalog = ScriptableObject.CreateInstance<NoiseBookCatalogSO>();
        AssetDatabase.CreateAsset(catalog, CatalogPath);

        SerializedObject serialized = new SerializedObject(catalog);
        SerializedProperty entries = serialized.FindProperty("_entries");
        entries.arraySize = Seeds.Length;
        for (int i = 0; i < Seeds.Length; i++)
        {
            CatalogSeed seed = Seeds[i];
            SerializedProperty entry = entries.GetArrayElementAtIndex(i);
            EnemyDataSO enemy = AssetDatabase.LoadAssetAtPath<EnemyDataSO>($"{EnemyDir}/{seed.EnemyAsset}.asset");
            if (enemy == null)
            {
                Debug.LogError($"[NoiseBookSceneSetup] 敵データが見つかりません: {EnemyDir}/{seed.EnemyAsset}.asset");
            }

            entry.FindPropertyRelative("_enemy").objectReferenceValue = enemy;
            entry.FindPropertyRelative("_displayName").stringValue = seed.DisplayName;
            entry.FindPropertyRelative("_rarity").enumValueIndex = (int)seed.Rarity;
            entry.FindPropertyRelative("_description").stringValue = seed.Description;
            entry.FindPropertyRelative("_portrait").objectReferenceValue = LoadSprite(seed.Portrait);
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssets();
        return catalog;
    }

    private static void AddSceneToBuildSettings()
    {
        List<EditorBuildSettingsScene> scenes = EditorBuildSettings.scenes.ToList();
        if (scenes.Any(scene => scene.path == ScenePath))
        {
            return;
        }

        scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    // ---------------------------------------------------------------- NoiseBookScene

    private static bool BuildNoiseBookScene()
    {
        if (System.IO.File.Exists(ScenePath)
            && !EditorUtility.DisplayDialog(
                "Noise Book",
                $"{ScenePath} は既にあります。このツールで作り直しますか？（手で加えた変更は失われます）",
                "作り直す",
                "スキップ"))
        {
            return true;
        }

        // NewScene は未使用アセットをアンロードするため、参照するアセットは必ずシーン作成後に読み込む
        // （先に読んだ参照は無効になり、シーンに None として保存されてしまう）。
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
        NoiseBookCatalogSO catalog = AssetDatabase.LoadAssetAtPath<NoiseBookCatalogSO>(CatalogPath);
        if (font == null || catalog == null)
        {
            Debug.LogError($"[NoiseBookSceneSetup] フォントまたは図鑑データが見つかりません: {FontAssetPath} / {CatalogPath}");
            return false;
        }

        CreateCamera();
        CreateEventSystem();
        Transform canvas = CreateCanvas();

        Image background = CreateImage(canvas, "Background", LoadSprite("NOISEBOOK_bg"));
        SetRect(background.transform, BackgroundPosition, BackgroundSize);
        background.raycastTarget = false;

        GameObject viewObject = CreateStretched(canvas, "NoiseBookView");
        NoiseBookView view = viewObject.AddComponent<NoiseBookView>();

        Image backImage = CreateImage(viewObject.transform, "BackToHome", LoadSprite("NOISEBOOK_button_back"));
        SetRect(backImage.transform, BackButtonPosition, BackButtonSize);
        Button backButton = backImage.gameObject.AddComponent<Button>();
        backButton.targetGraphic = backImage;

        TextMeshProUGUI progress = CreateText(viewObject.transform, "ProgressText", "発見 0/0　撃破 0/0", font, 44f, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
        SetRect(progress.transform, ProgressTextPosition, new Vector2(800f, 100f));

        NoiseBookCardView[] cards = new NoiseBookCardView[Seeds.Length];
        float firstX = -CardSpacing * (cards.Length - 1) * 0.5f;
        for (int i = 0; i < cards.Length; i++)
        {
            cards[i] = CreateCard(viewObject.transform, i, new Vector2(firstX + CardSpacing * i, CardCenterY), font);
        }

        // 下部の詳細欄（合成所下部の黒帯と同じ半透明の黒）
        Image detailBar = CreateImage(viewObject.transform, "DetailBar", null);
        detailBar.color = new Color(0f, 0f, 0f, 0.6f);
        detailBar.raycastTarget = false;
        SetRect(detailBar.transform, new Vector2(0f, -480f), new Vector2(2100f, 170f));
        TextMeshProUGUI detailName = CreateText(detailBar.transform, "Name", string.Empty, font, 46f, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
        SetRect(detailName.transform, new Vector2(-760f, 0f), new Vector2(480f, 150f));
        TextMeshProUGUI detailDescription = CreateText(detailBar.transform, "Description", string.Empty, font, 34f, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
        SetRect(detailDescription.transform, new Vector2(80f, 0f), new Vector2(1180f, 150f));
        TextMeshProUGUI detailStats = CreateText(detailBar.transform, "Stats", string.Empty, font, 36f, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
        SetRect(detailStats.transform, new Vector2(860f, 0f), new Vector2(300f, 150f));

        SerializedObject serializedView = new SerializedObject(view);
        serializedView.FindProperty("_backButton").objectReferenceValue = backButton;
        serializedView.FindProperty("_progressText").objectReferenceValue = progress;
        serializedView.FindProperty("_detailNameText").objectReferenceValue = detailName;
        serializedView.FindProperty("_detailDescriptionText").objectReferenceValue = detailDescription;
        serializedView.FindProperty("_detailStatsText").objectReferenceValue = detailStats;
        serializedView.FindProperty("_normalFrame").objectReferenceValue = LoadSprite("NOISEBOOK_frame_n");
        serializedView.FindProperty("_rareFrame").objectReferenceValue = LoadSprite("NOISEBOOK_frame_r");
        serializedView.FindProperty("_superRareFrame").objectReferenceValue = LoadSprite("NOISEBOOK_frame_sr");
        serializedView.FindProperty("_normalUnknownFrame").objectReferenceValue = LoadSprite("NOISEBOOK_frame_n_unknown");
        serializedView.FindProperty("_rareUnknownFrame").objectReferenceValue = LoadSprite("NOISEBOOK_frame_r_unknown");
        serializedView.FindProperty("_superRareUnknownFrame").objectReferenceValue = LoadSprite("NOISEBOOK_frame_sr_unknown");
        SerializedProperty cardsProperty = serializedView.FindProperty("_cards");
        cardsProperty.arraySize = cards.Length;
        for (int i = 0; i < cards.Length; i++)
        {
            cardsProperty.GetArrayElementAtIndex(i).objectReferenceValue = cards[i];
        }

        serializedView.ApplyModifiedPropertiesWithoutUndo();

        GameObject manager = new GameObject("Manager");
        NoiseBookPresenter presenter = manager.AddComponent<NoiseBookPresenter>();
        SerializedObject serializedPresenter = new SerializedObject(presenter);
        serializedPresenter.FindProperty("_catalog").objectReferenceValue = catalog;
        serializedPresenter.FindProperty("_view").objectReferenceValue = view;
        serializedPresenter.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.SaveScene(scene, ScenePath);
        Debug.Log($"[NoiseBookSceneSetup] {ScenePath} を作成しました。");
        return true;
    }

    private static NoiseBookCardView CreateCard(Transform parent, int index, Vector2 position, TMP_FontAsset font)
    {
        GameObject root = new GameObject($"Card{index + 1:00}", typeof(RectTransform), typeof(CanvasGroup));
        root.transform.SetParent(parent, false);
        SetRect(root.transform, position, CardSize);

        // タップ判定用の透明 Image（押下フィードバックが減光した色を上書きしないよう、見た目の画像とは分ける）
        Image hitArea = root.AddComponent<Image>();
        hitArea.color = new Color(1f, 1f, 1f, 0f);
        Button button = root.AddComponent<Button>();
        button.targetGraphic = hitArea;
        button.transition = Selectable.Transition.None;

        GameObject scaleRoot = CreateStretched(root.transform, "ScaleRoot");

        Image selected = CreateImage(scaleRoot.transform, "Selected", LoadSprite("NOISEBOOK_card_selected"));
        Vector2 selectedRatio = new Vector2(611f / 475f, 775f / 640f);
        SetRect(selected.transform, Vector2.zero, Vector2.Scale(CardSize, selectedRatio));
        selected.raycastTarget = false;

        Image background = CreateImage(scaleRoot.transform, "Background", LoadSprite("NOISEBOOK_card"));
        SetRect(background.transform, Vector2.zero, CardSize);
        background.raycastTarget = false;
        selected.transform.SetAsLastSibling();

        Image frame = CreateImage(scaleRoot.transform, "Frame", LoadSprite("NOISEBOOK_frame_n_unknown"));
        SetRect(frame.transform, new Vector2(0f, 105f), new Vector2(234f, 234f));
        frame.raycastTarget = false;

        Image portrait = CreateImage(frame.transform, "Portrait", null);
        SetRect(portrait.transform, Vector2.zero, new Vector2(196f, 196f));
        portrait.preserveAspect = true;
        portrait.raycastTarget = false;
        portrait.enabled = false;

        TextMeshProUGUI nameText = CreateText(scaleRoot.transform, "Name", "？？？", font, 40f, FontStyles.Bold, TextAlignmentOptions.Center);
        SetRect(nameText.transform, new Vector2(0f, -60f), new Vector2(340f, 60f));
        TextMeshProUGUI rarityText = CreateText(scaleRoot.transform, "Rarity", string.Empty, font, 28f, FontStyles.Normal, TextAlignmentOptions.Center);
        SetRect(rarityText.transform, new Vector2(0f, -110f), new Vector2(340f, 44f));
        TextMeshProUGUI statusText = CreateText(scaleRoot.transform, "Status", string.Empty, font, 34f, FontStyles.Bold, TextAlignmentOptions.Center);
        SetRect(statusText.transform, new Vector2(0f, -180f), new Vector2(340f, 56f));

        NoiseBookCardView card = root.AddComponent<NoiseBookCardView>();
        SerializedObject serialized = new SerializedObject(card);
        serialized.FindProperty("_button").objectReferenceValue = button;
        serialized.FindProperty("_scaleRoot").objectReferenceValue = scaleRoot.transform;
        serialized.FindProperty("_frameImage").objectReferenceValue = frame;
        serialized.FindProperty("_portraitImage").objectReferenceValue = portrait;
        serialized.FindProperty("_nameText").objectReferenceValue = nameText;
        serialized.FindProperty("_rarityText").objectReferenceValue = rarityText;
        serialized.FindProperty("_statusText").objectReferenceValue = statusText;
        serialized.FindProperty("_selectedFrame").objectReferenceValue = selected.gameObject;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        selected.gameObject.SetActive(false);
        return card;
    }

    private static void CreateCamera()
    {
        GameObject go = new GameObject("MainCamera", typeof(Camera), typeof(AudioListener));
        go.tag = "MainCamera";
        Camera camera = go.GetComponent<Camera>();
        camera.orthographic = true;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = CameraBackground;
        go.transform.position = new Vector3(0f, 0f, -10f);
    }

    private static void CreateEventSystem()
    {
        new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
    }

    private static Transform CreateCanvas()
    {
        GameObject go = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        CanvasScaler scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = ReferenceResolution;
        scaler.matchWidthOrHeight = 0f;
        return go.transform;
    }

    // ---------------------------------------------------------------- Home

    [MenuItem(IntroMenuPath)]
    public static void SetupHomeIntro()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return;
        }

        Scene home = EditorSceneManager.OpenScene(HomeScenePath, OpenSceneMode.Single);
        HomeSceneManager manager = Object.FindFirstObjectByType<HomeSceneManager>(FindObjectsInactive.Include);
        if (manager != null && EnsureNoiseBookIntroPanel(manager))
        {
            EditorSceneManager.MarkSceneDirty(home);
            EditorSceneManager.SaveScene(home);
        }
    }

    /// <summary>
    /// Home の初回紹介（FirstDayAfterPopup）の最後に図鑑ボタンの紹介ページを追加する。
    /// 矢印が図鑑ボタンの左に来るよう、同じく右向き矢印の Panel3 を複製して位置と文言を差し替える。
    /// </summary>
    /// <returns>シーンを変更したら true。</returns>
    /// <summary>
    /// 紹介ページの矢印（右向き）を図鑑ボタンの左に置き、文言をその左に並べる。
    /// 位置はページ（Panel）の子のローカル座標で決める。
    /// </summary>
    private static void LayoutIntroPanel(Transform panel, RectTransform button)
    {
        RectTransform panelRect = (RectTransform)panel;
        RectTransform arrow = (RectTransform)panel.Find("Arrow");
        TMP_Text text = panel.GetComponentInChildren<TMP_Text>(true);
        if (arrow == null || text == null)
        {
            Debug.LogError("[NoiseBookSceneSetup] 紹介ページに Arrow / Text が見つかりません。", panel);
            return;
        }

        Vector3 buttonLeftWorld = button.TransformPoint(new Vector3(button.rect.xMin, button.rect.center.y, 0f));
        Vector2 buttonLeft = panelRect.InverseTransformPoint(buttonLeftWorld);

        arrow.localRotation = Quaternion.identity;
        arrow.anchoredPosition = new Vector2(buttonLeft.x - IntroArrowGap - arrow.rect.width * 0.5f, buttonLeft.y);

        RectTransform textRect = text.rectTransform;
        Vector2 size = text.GetPreferredValues(text.text);
        textRect.sizeDelta = size;
        float textRight = arrow.anchoredPosition.x - arrow.rect.width * 0.5f - IntroTextGap;
        textRect.anchoredPosition = new Vector2(
            textRight - size.x * (1f - textRect.pivot.x),
            buttonLeft.y + size.y * (textRect.pivot.y - 0.5f));
    }

    private static bool EnsureNoiseBookIntroPanel(HomeSceneManager manager)
    {
        SerializedObject serializedManager = new SerializedObject(manager);
        Button noiseBookButton = serializedManager.FindProperty("toNoiseBookButton").objectReferenceValue as Button;
        GameObject popup = serializedManager.FindProperty("firstDayAfterPopupRoot").objectReferenceValue as GameObject;
        if (noiseBookButton == null || popup == null)
        {
            Debug.LogError("[NoiseBookSceneSetup] 図鑑ボタンまたは FirstDayAfterPopup が見つからないため、紹介ページを追加できません。");
            return false;
        }

        int lastIndex = 0;
        while (popup.transform.Find($"Panel{lastIndex + 1}") != null)
        {
            lastIndex++;
        }

        for (int i = 1; i <= lastIndex; i++)
        {
            Transform existingPanel = popup.transform.Find($"Panel{i}");
            TMP_Text existingText = existingPanel.GetComponentInChildren<TMP_Text>(true);
            if (existingText != null && (existingText.text == IntroText || existingText.text == LegacyIntroText))
            {
                // 追加済みのページは、文言と配置だけ直す（旧版は下向き矢印が図鑑ボタンに重なっていた）
                existingText.text = IntroText;
                LayoutIntroPanel(existingPanel, (RectTransform)noiseBookButton.transform);
                Debug.Log($"[NoiseBookSceneSetup] 図鑑の紹介ページ（Panel{i}）の配置を直しました。", existingPanel);
                return true;
            }
        }

        Transform template = popup.transform.Find(IntroTemplatePanelName);
        Transform templateArrow = template != null ? template.Find("Arrow") : null;
        if (templateArrow == null)
        {
            Debug.LogError($"[NoiseBookSceneSetup] 紹介ページのテンプレート {IntroTemplatePanelName}/Arrow が見つかりません。");
            return false;
        }

        GameObject panel = Object.Instantiate(template.gameObject, popup.transform);
        Undo.RegisterCreatedObjectUndo(panel, "Create Noise Book Intro Panel");
        panel.name = $"Panel{lastIndex + 1}";
        panel.transform.SetSiblingIndex(popup.transform.Find($"Panel{lastIndex}").GetSiblingIndex() + 1);

        TMP_Text text = panel.GetComponentInChildren<TMP_Text>(true);
        if (text != null)
        {
            text.text = IntroText;
        }

        LayoutIntroPanel(panel.transform, (RectTransform)noiseBookButton.transform);

        panel.SetActive(false);
        Debug.Log($"[NoiseBookSceneSetup] 初回紹介に図鑑のページ（{panel.name}）を追加しました。", panel);
        return true;
    }

    private static void AddHomeButton()
    {
        Scene home = EditorSceneManager.OpenScene(HomeScenePath, OpenSceneMode.Single);
        HomeSceneManager manager = Object.FindFirstObjectByType<HomeSceneManager>(FindObjectsInactive.Include);
        if (manager == null)
        {
            Debug.LogError("[NoiseBookSceneSetup] HomeSceneManager が見つかりません。");
            return;
        }

        SerializedObject serializedManager = new SerializedObject(manager);
        SerializedProperty buttonProperty = serializedManager.FindProperty("toNoiseBookButton");
        if (buttonProperty.objectReferenceValue != null)
        {
            Debug.Log("[NoiseBookSceneSetup] Home の図鑑ボタンは設定済みです。", buttonProperty.objectReferenceValue);
            if (EnsureNoiseBookIntroPanel(manager))
            {
                EditorSceneManager.MarkSceneDirty(home);
            }

            return;
        }

        Button craftButton = serializedManager.FindProperty("toCraftButton").objectReferenceValue as Button;
        if (craftButton == null)
        {
            Debug.LogError("[NoiseBookSceneSetup] Home の合成所ボタンが見つからないため、図鑑ボタンの配置先が決められません。");
            return;
        }

        // 合成所ボタンと同じ親・同じ設定で作る
        Image image = CreateImage(craftButton.transform.parent, "ToNoiseBookButton", LoadSprite("HOME_button_noisebook"));
        image.preserveAspect = true;
        SetRect(image.transform, HomeButtonPosition, HomeButtonSize);
        image.transform.SetSiblingIndex(craftButton.transform.GetSiblingIndex() + 1);
        Button button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.transition = craftButton.transition;
        button.colors = craftButton.colors;
        Undo.RegisterCreatedObjectUndo(image.gameObject, "Create ToNoiseBookButton");

        buttonProperty.objectReferenceValue = button;
        serializedManager.ApplyModifiedProperties();
        EnsureNoiseBookIntroPanel(manager);
        EditorSceneManager.MarkSceneDirty(home);
        Selection.activeGameObject = image.gameObject;
        Debug.Log("[NoiseBookSceneSetup] Home に図鑑ボタンを追加しました。位置を確認してシーンを保存してください。", image);
    }

    // ---------------------------------------------------------------- UI helpers

    private static GameObject CreateStretched(Transform parent, string objectName)
    {
        GameObject go = new GameObject(objectName, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        RectTransform rect = (RectTransform)go.transform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        return go;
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
        TextAlignmentOptions alignment)
    {
        GameObject go = new GameObject(objectName, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
        tmp.font = font;
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.fontStyle = style;
        tmp.alignment = alignment;
        tmp.color = Color.white;
        tmp.raycastTarget = false;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        return tmp;
    }
}
#endif
