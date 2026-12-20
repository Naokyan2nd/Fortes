#if UNITY_EDITOR
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 現在開いているバトルシーン（MainScene / InGameTutorial）にポーズボタンとポーズメニューを構築する。
/// 見た目はチュートリアルポップアップ（TUTORIAL_ フレーム・ZenAntique・半透明黒の暗幕）と
/// プレイヤー HP バー（UISkew の平行四辺形・ピンクの塗り）に揃える。
/// 既存の PauseCanvas はこのツールの生成物なので、作り直し時は置き換える（Undo 可）。
/// </summary>
public static class PauseMenuSceneSetup
{
    private const string MenuPath = "InGame/Setup Pause Menu";
    private const string CanvasName = "PauseCanvas";
    private const string FontAssetPath = "Assets/Shared/Fonts/ZenAntique-Regular SDF.asset";
    private const string FrameSpritePath = "Assets/InGame/Sprites/UI/TUTORIAL_.png";
    private const int CanvasSortingOrder = 300;
    private static readonly Vector2 ReferenceResolution = new Vector2(2256f, 1179f);

    // チュートリアルポップアップ（InGameTutorial の BattleTutorialPopup）と同じ値
    private static readonly Color DimColor = new Color(0f, 0f, 0f, 0.65f);
    private static readonly Color PanelTint = new Color(0.3467147f, 0.2763439f, 0.4339623f, 1f);
    private const float TitleFontSize = 75f;
    private const float BodyFontSize = 42f;
    private const float ButtonFontSize = 60f;
    private static readonly Vector2 ButtonSize = new Vector2(420f, 98f);
    private const float ButtonRowSpacing = 80f;

    // WAVE 表示（MainScene の WavePanel: 上端から約 37px）と同程度の上余白
    private const float PauseButtonSize = 110f;
    private static readonly Vector2 PauseButtonMargin = new Vector2(40f, 30f);

    // プレイヤー HP バー（MainScene の HPSlider）と同じ値
    private static readonly Color GaugeFillColor = new Color(1f, 0.48584908f, 0.9819158f, 1f);
    private static readonly Color GaugeBackColor = new Color(0.4716981f, 0.4716981f, 0.4716981f, 1f);
    private const float GaugeSkew = 0.65f;

    private sealed class Style
    {
        public TMP_FontAsset Font;
        public Sprite Frame;
        public Sprite Plain;
    }

    [MenuItem(MenuPath)]
    public static void SetupPauseMenu()
    {
        Scene scene = SceneManager.GetActiveScene();
        InGameManager manager = Object.FindFirstObjectByType<InGameManager>(FindObjectsInactive.Include);
        if (manager == null)
        {
            Debug.LogError("[PauseMenuSceneSetup] InGameManager が見つかりません。MainScene か InGameTutorial を開いてから実行してください。");
            return;
        }

        Style style = new Style
        {
            Font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath),
            Frame = AssetDatabase.LoadAssetAtPath<Sprite>(FrameSpritePath),
            Plain = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd"),
        };
        if (style.Font == null || style.Frame == null)
        {
            Debug.LogError($"[PauseMenuSceneSetup] フォントまたはフレーム画像が見つかりません: {FontAssetPath} / {FrameSpritePath}");
            return;
        }

        // 旧版の PauseCanvas（このツールの生成物）を置き換える
        GameObject existing = GameObject.Find(CanvasName);
        if (existing != null)
        {
            Undo.DestroyObjectImmediate(existing);
        }

        Transform canvas = CreateCanvas();
        GameObject root = CreateStretched(canvas, "PauseMenu");
        PauseMenuView view = root.AddComponent<PauseMenuView>();
        PauseMenuPresenter presenter = root.AddComponent<PauseMenuPresenter>();

        // HUD 右上のポーズボタン（チュートリアルの「次へ」と同じフレーム）。
        // ノッチ・角丸に隠れないよう Safe Area 内に置き、WAVE 表示と同じくらいの高さに揃える。
        GameObject safeArea = CreateStretched(root.transform, "SafeArea");
        safeArea.AddComponent<SafeAreaFitter>();
        Button pauseButton = CreateFrameButton(safeArea.transform, "PauseButton", "II", style, 52f);
        SetRect(
            pauseButton.transform,
            new Vector2(1f, 1f),
            new Vector2(1f, 1f),
            new Vector2(-PauseButtonMargin.x - PauseButtonSize * 0.5f, -PauseButtonMargin.y - PauseButtonSize * 0.5f),
            new Vector2(PauseButtonSize, PauseButtonSize));
        CanvasGroup pauseButtonGroup = pauseButton.gameObject.AddComponent<CanvasGroup>();

        // メニュー本体
        GameObject menuRoot = CreateStretched(root.transform, "MenuRoot");
        CanvasGroup menuGroup = menuRoot.AddComponent<CanvasGroup>();
        AddImage(menuRoot, null, DimColor);

        GameObject panel = CreateFramePanel(menuRoot.transform, "Panel", new Vector2(1500f, 860f), style);
        CreateTitle(panel.transform, "【ポーズ】", style);

        (Slider masterSlider, TextMeshProUGUI masterValue) = CreateVolumeRow(panel.transform, "MasterRow", "マスター", 170f, style);
        (Slider bgmSlider, TextMeshProUGUI bgmValue) = CreateVolumeRow(panel.transform, "BgmRow", "BGM", 40f, style);
        (Slider seSlider, TextMeshProUGUI seValue) = CreateVolumeRow(panel.transform, "SeRow", "SE", -90f, style);

        // 「バトルをやめる」はチュートリアル初回で非表示になるため、横並びレイアウトで残りを自動的に中央へ寄せる。
        Vector2 menuButtonSize = new Vector2(520f, ButtonSize.y);
        Transform menuButtons = CreateButtonRow(panel.transform, 120f);
        Button quitButton = CreateFrameButton(menuButtons, "QuitButton", "バトルをやめる", style, 54f);
        SetSize(quitButton.transform, menuButtonSize);
        Button resumeButton = CreateFrameButton(menuButtons, "ResumeButton", "つづける", style, ButtonFontSize);
        SetSize(resumeButton.transform, menuButtonSize);

        // 離脱確認
        GameObject confirmRoot = CreateStretched(menuRoot.transform, "QuitConfirm");
        AddImage(confirmRoot, null, DimColor);
        GameObject confirmPanel = CreateFramePanel(confirmRoot.transform, "ConfirmPanel", new Vector2(1200f, 600f), style);
        CreateTitle(confirmPanel.transform, "【バトル中断】", style);
        TextMeshProUGUI message = CreateText(
            confirmPanel.transform,
            "Message",
            "バトルを中断して戻りますか？\n報酬・経験値は獲得できません。",
            style,
            BodyFontSize,
            FontStyles.Normal,
            TextAlignmentOptions.Center);
        SetRect(message.transform, new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, 20f), new Vector2(-160f, 160f));
        Transform confirmButtons = CreateButtonRow(confirmPanel.transform, 110f);
        Button confirmNoButton = CreateFrameButton(confirmButtons, "NoButton", "もどる", style, ButtonFontSize);
        SetSize(confirmNoButton.transform, ButtonSize);
        Button confirmYesButton = CreateFrameButton(confirmButtons, "YesButton", "やめる", style, ButtonFontSize);
        SetSize(confirmYesButton.transform, ButtonSize);

        // View 配線
        SerializedObject serializedView = new SerializedObject(view);
        serializedView.FindProperty("_pauseButton").objectReferenceValue = pauseButton;
        serializedView.FindProperty("_pauseButtonCanvasGroup").objectReferenceValue = pauseButtonGroup;
        serializedView.FindProperty("_menuRoot").objectReferenceValue = menuRoot;
        serializedView.FindProperty("_menuCanvasGroup").objectReferenceValue = menuGroup;
        serializedView.FindProperty("_resumeButton").objectReferenceValue = resumeButton;
        serializedView.FindProperty("_quitButton").objectReferenceValue = quitButton;
        serializedView.FindProperty("_masterSlider").objectReferenceValue = masterSlider;
        serializedView.FindProperty("_bgmSlider").objectReferenceValue = bgmSlider;
        serializedView.FindProperty("_seSlider").objectReferenceValue = seSlider;
        serializedView.FindProperty("_masterValueText").objectReferenceValue = masterValue;
        serializedView.FindProperty("_bgmValueText").objectReferenceValue = bgmValue;
        serializedView.FindProperty("_seValueText").objectReferenceValue = seValue;
        serializedView.FindProperty("_quitConfirmRoot").objectReferenceValue = confirmRoot;
        serializedView.FindProperty("_quitConfirmYesButton").objectReferenceValue = confirmYesButton;
        serializedView.FindProperty("_quitConfirmNoButton").objectReferenceValue = confirmNoButton;
        serializedView.ApplyModifiedPropertiesWithoutUndo();

        // Presenter 配線（チュートリアルはステージ選択を経由しないので Home へ戻す）
        SerializedObject serializedPresenter = new SerializedObject(presenter);
        serializedPresenter.FindProperty("_inGameManager").objectReferenceValue = manager;
        serializedPresenter.FindProperty("_view").objectReferenceValue = view;
        serializedPresenter.FindProperty("_quitSceneName").stringValue =
            scene.name == SceneNames.InGameTutorial ? SceneNames.Home : SceneNames.Stage;
        serializedPresenter.ApplyModifiedPropertiesWithoutUndo();

        confirmRoot.SetActive(false);
        menuRoot.SetActive(false);

        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = root;
        Debug.Log($"[PauseMenuSceneSetup] {scene.name} にポーズメニューを構築しました。シーンを保存してください。", root);
    }

    private static Transform CreateCanvas()
    {
        GameObject go = new GameObject(
            CanvasName,
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(GraphicRaycaster));
        Undo.RegisterCreatedObjectUndo(go, "Create " + CanvasName);

        Canvas canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = CanvasSortingOrder;

        CanvasScaler scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = ReferenceResolution;
        // 基準解像度が必ず画面内に収まるようにする（16:9 の SE でも 19.5:9 でも欠けない）
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        return go.transform;
    }

    private static GameObject CreateChild(Transform parent, string objectName)
    {
        GameObject go = new GameObject(objectName, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go;
    }

    private static GameObject CreateStretched(Transform parent, string objectName)
    {
        GameObject go = CreateChild(parent, objectName);
        SetStretch(go.transform, Vector2.zero, Vector2.zero);
        return go;
    }

    private static void SetStretch(Transform transform, Vector2 offsetMin, Vector2 offsetMax)
    {
        RectTransform rect = (RectTransform)transform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
    }

    private static void SetRect(Transform transform, Vector2 anchorMin, Vector2 anchorMax, Vector2 position, Vector2 size)
    {
        RectTransform rect = (RectTransform)transform;
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    private static void SetSize(Transform transform, Vector2 size)
    {
        ((RectTransform)transform).sizeDelta = size;
    }

    /// <summary>パネル下部に、子ボタンを中央揃えで横に並べる行を作る。</summary>
    /// <param name="panel">親パネル。</param>
    /// <param name="centerFromBottom">パネル下端から行中心までの距離。</param>
    /// <returns>ボタンを入れる親。</returns>
    private static Transform CreateButtonRow(Transform panel, float centerFromBottom)
    {
        GameObject row = CreateChild(panel, "Buttons");
        SetRect(row.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, centerFromBottom), new Vector2(0f, ButtonSize.y));
        HorizontalLayoutGroup layout = row.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = ButtonRowSpacing;
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = false;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;
        return row.transform;
    }

    private static Image AddImage(GameObject go, Sprite sprite, Color color)
    {
        Image image = go.AddComponent<Image>();
        image.sprite = sprite;
        image.type = sprite != null && sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
        image.color = color;
        return image;
    }

    private static GameObject CreateFramePanel(Transform parent, string objectName, Vector2 size, Style style)
    {
        GameObject go = CreateChild(parent, objectName);
        SetRect(go.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, size);
        AddImage(go, style.Frame, PanelTint);
        return go;
    }

    private static void CreateTitle(Transform panel, string title, Style style)
    {
        TextMeshProUGUI text = CreateText(panel, "TitleText", title, style, TitleFontSize, FontStyles.Bold, TextAlignmentOptions.Center);
        SetRect(text.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -110f), new Vector2(-160f, 120f));
    }

    private static TextMeshProUGUI CreateText(
        Transform parent,
        string objectName,
        string text,
        Style style,
        float fontSize,
        FontStyles fontStyle,
        TextAlignmentOptions alignment)
    {
        GameObject go = CreateChild(parent, objectName);
        TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
        tmp.font = style.Font;
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.fontStyle = fontStyle;
        tmp.color = Color.white;
        tmp.alignment = alignment;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static Button CreateFrameButton(Transform parent, string objectName, string label, Style style, float fontSize)
    {
        GameObject go = CreateChild(parent, objectName);
        Image image = AddImage(go, style.Frame, Color.white);
        Button button = go.AddComponent<Button>();
        button.targetGraphic = image;

        TextMeshProUGUI text = CreateText(go.transform, "Label", label, style, fontSize, FontStyles.Bold, TextAlignmentOptions.Center);
        SetStretch(text.transform, Vector2.zero, Vector2.zero);
        return button;
    }

    /// <summary>ラベル・HP バー風スライダー・数値の 1 行。</summary>
    private static (Slider slider, TextMeshProUGUI valueText) CreateVolumeRow(
        Transform panel,
        string objectName,
        string label,
        float y,
        Style style)
    {
        GameObject row = CreateChild(panel, objectName);
        SetRect(row.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, y), new Vector2(1200f, 100f));

        TextMeshProUGUI labelText = CreateText(row.transform, "Label", label, style, 48f, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
        SetRect(labelText.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(130f, 0f), new Vector2(260f, 100f));

        Slider slider = CreateGaugeSlider(row.transform, style);
        SetRect(slider.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(40f, 0f), new Vector2(760f, 56f));

        TextMeshProUGUI valueText = CreateText(row.transform, "Value", "100", style, 48f, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
        SetRect(valueText.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-70f, 0f), new Vector2(140f, 100f));
        return (slider, valueText);
    }

    /// <summary>プレイヤー HP バーと同じ平行四辺形・配色のスライダー（細い白のつまみ付き）。</summary>
    private static Slider CreateGaugeSlider(Transform parent, Style style)
    {
        GameObject go = CreateChild(parent, "Slider");
        Slider slider = go.AddComponent<Slider>();

        GameObject background = CreateStretched(go.transform, "Background");
        AddImage(background, style.Plain, GaugeBackColor);
        background.AddComponent<UISkew>().skewX = GaugeSkew;

        GameObject fillArea = CreateStretched(go.transform, "Fill Area");
        GameObject fill = CreateStretched(fillArea.transform, "Fill");
        Image fillImage = AddImage(fill, style.Plain, GaugeFillColor);
        fill.AddComponent<UISkew>().skewX = GaugeSkew;

        GameObject handleArea = CreateStretched(go.transform, "Handle Slide Area");
        GameObject handle = CreateChild(handleArea.transform, "Handle");
        RectTransform handleRect = (RectTransform)handle.transform;
        handleRect.anchorMin = new Vector2(1f, 0f);
        handleRect.anchorMax = new Vector2(1f, 1f);
        handleRect.sizeDelta = new Vector2(16f, 24f);
        Image handleImage = AddImage(handle, style.Plain, Color.white);
        handle.AddComponent<UISkew>().skewX = GaugeSkew;

        slider.fillRect = (RectTransform)fill.transform;
        slider.handleRect = handleRect;
        slider.targetGraphic = handleImage;
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.value = 1f;
        fillImage.raycastTarget = false;
        return slider;
    }
}
#endif
