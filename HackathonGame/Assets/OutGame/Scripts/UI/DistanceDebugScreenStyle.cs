using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 移動距離・計測の画面（DistanceDebugScene）を、隠しメニューと同じアウトゲームの見た目にする。
/// シーンの部品（白い背景・計測テキスト・Back / Reset / Refresh ボタン）は消さずに、読み込まれたときに絵と配置を変える。
/// ・上の帯に見出し、左上に戻るボタン
/// ・左のカード：今のプレイ距離を大きく表示（毎フレーム更新）と、更新・リセットのボタン（リセットは確認してから）
/// ・右のカード：計測の詳しい情報（<see cref="LocationManager"/> が書くテキスト）
/// </summary>
public sealed class DistanceDebugScreenStyle : MonoBehaviour
{
    private const string BackgroundResource = "SecretMenu/SECRET_bg";
    private static readonly Vector2 ReferenceResolution = new Vector2(2256f, 1179f);
    private static readonly Vector2 LeftCardSize = new Vector2(760f, 720f);
    private static readonly Vector2 RightCardSize = new Vector2(1120f, 720f);
    private static readonly Vector2 ButtonSize = new Vector2(330f, 112f);
    private static readonly Color HeaderColor = new Color(0.92f, 0.93f, 0.97f, 1f);
    private static readonly Color HeaderTextColor = new Color(0.07f, 0.1f, 0.22f, 1f);
    private static readonly Color DistanceColor = new Color(1f, 0.85f, 0.35f, 1f);
    private static readonly Color SubColor = new Color(0.5f, 0.88f, 1f, 1f);
    private static readonly Color ButtonLabelColor = new Color(0.78f, 0.84f, 1f, 1f);
    private static readonly Color ResetLabelColor = new Color(1f, 0.6f, 0.88f, 1f);

    private TextMeshProUGUI _distanceText;
    private TextMeshProUGUI _subText;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneHook()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != SceneNames.DistanceDebug)
        {
            return;
        }

        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name == "Canvas" && root.TryGetComponent(out Canvas canvas) && !root.TryGetComponent(out DistanceDebugScreenStyle _))
            {
                root.AddComponent<DistanceDebugScreenStyle>().Apply(canvas);
                return;
            }
        }
    }

    private void Update()
    {
        if (_distanceText == null)
        {
            return;
        }

        _distanceText.text = $"{LocationManager.GetTotalDistanceMeters():F1}<size=50%> m</size>";
        _subText.text = HomeDailyDistanceSchedule.IsEnabled
            ? $"今日のバックグラウンド GPS：{LocationManager.GetBackgroundAccumulatedMeters():F1} m"
            : "毎日の距離のまとめ：OFF";
    }

    private void Apply(Canvas canvas)
    {
        SecretMenuAssets assets = Resources.Load<SecretMenuAssets>(SecretMenuAssets.ResourcePath);
        if (assets == null)
        {
            Debug.LogError($"[DistanceDebugScreenStyle] Resources/{SecretMenuAssets.ResourcePath} が見つかりません。", this);
            return;
        }

        if (canvas.TryGetComponent(out CanvasScaler scaler))
        {
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = ReferenceResolution;
            scaler.matchWidthOrHeight = 1f;
        }

        var root = (RectTransform)canvas.transform;

        // 背景（白い板 → 隠しメニューと同じ背景）
        Transform backgroundTransform = root.Find("Image");
        if (backgroundTransform != null && backgroundTransform.TryGetComponent(out Image background))
        {
            Texture2D texture = Resources.Load<Texture2D>(BackgroundResource);
            if (texture != null)
            {
                background.sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f);
                background.color = Color.white;
            }

            background.raycastTarget = false;
            Stretch(background.rectTransform);
            background.rectTransform.SetAsFirstSibling();
        }

        TextMeshProUGUI title = CreateText(root, "Title", "移動距離・計測", assets.Font, 92f, Color.white,
            new Vector2(-120f, 450f), new Vector2(1200f, 140f));
        title.alignment = TextAlignmentOptions.Left;
        title.fontStyle = FontStyles.Bold;
        title.outlineWidth = 0.12f;
        title.outlineColor = new Color32(196, 60, 214, 255);

        // 戻るボタン（左上）
        StyleSceneButton(root.Find("ToHome"), assets.BackButton, new Vector2(-1000f, 450f), new Vector2(173f, 143f), null, assets, Color.white);

        // 左のカード：プレイ距離
        RectTransform leftCard = CreateCard(root, assets, "DistanceCard", new Vector2(-640f, -70f), LeftCardSize);
        CreateHeader(leftCard, assets, "プレイ距離", new Vector2(0f, 290f));
        _distanceText = CreateText(leftCard, "Distance", string.Empty, assets.Font, 130f, DistanceColor,
            new Vector2(0f, 120f), new Vector2(680f, 180f));
        _distanceText.fontStyle = FontStyles.Bold;
        _subText = CreateText(leftCard, "Sub", string.Empty, assets.Font, 34f, SubColor,
            new Vector2(0f, -20f), new Vector2(680f, 70f));
        CreateText(leftCard, "Note", "ゲージに使う距離。毎日決まった時間に、歩いた距離がまとめて足されます。",
            assets.Font, 26f, new Color(0.8f, 0.82f, 0.9f, 1f), new Vector2(0f, -100f), new Vector2(640f, 90f))
            .textWrappingMode = TextWrappingModes.Normal;

        StyleSceneButton(root.Find("Refresh"), assets.Button, new Vector2(-820f, -320f), ButtonSize, "更新", assets, ButtonLabelColor);
        Button resetButton = StyleSceneButton(root.Find("Reset"), assets.Button, new Vector2(-460f, -320f), ButtonSize, "リセット",
            assets, ResetLabelColor);
        if (resetButton != null)
        {
            // 計測データを消すので、確認してから
            resetButton.onClick = new Button.ButtonClickedEvent();
            resetButton.onClick.AddListener(() => ConfirmPopup.Show(
                "計測をリセット", "移動距離と計測の記録をすべて消します。\nよろしいですか？", "リセットする", "やめる",
                () => LocationManager.Instance?.ResetAllTrackingData()));
        }

        // 右のカード：計測の詳しい情報
        RectTransform rightCard = CreateCard(root, assets, "DetailCard", new Vector2(390f, -70f), RightCardSize);
        CreateHeader(rightCard, assets, "計測の状態", new Vector2(0f, 290f));
        Transform debugTextTransform = root.Find("Debug Text");
        if (debugTextTransform != null && debugTextTransform.TryGetComponent(out TextMeshProUGUI debugText))
        {
            var rect = (RectTransform)debugTextTransform;
            rect.SetParent(rightCard, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(70f, 50f);
            rect.offsetMax = new Vector2(-70f, -110f);
            if (assets.Font != null)
            {
                debugText.font = assets.Font;
            }

            debugText.color = Color.white;
            debugText.alignment = TextAlignmentOptions.TopLeft;
            debugText.textWrappingMode = TextWrappingModes.Normal;
            debugText.enableAutoSizing = true;
            debugText.fontSizeMin = 18f;
            debugText.fontSizeMax = 30f;
            debugText.lineSpacing = 8f;
            debugText.raycastTarget = false;
        }
    }

    private static Button StyleSceneButton(Transform target, Sprite sprite, Vector2 position, Vector2 size, string label,
        SecretMenuAssets assets, Color labelColor)
    {
        if (target == null || !target.TryGetComponent(out Button button))
        {
            return null;
        }

        var rect = (RectTransform)target;
        Place(rect, position, size);
        if (target.TryGetComponent(out Image image))
        {
            image.sprite = sprite;
            image.color = Color.white;
            image.type = label != null ? Image.Type.Sliced : Image.Type.Simple;
            image.preserveAspect = label == null;
        }

        TextMeshProUGUI text = target.GetComponentInChildren<TextMeshProUGUI>(true);
        if (text != null)
        {
            text.gameObject.SetActive(label != null);
            if (label != null)
            {
                text.text = label;
                text.font = assets.Font != null ? assets.Font : text.font;
                text.fontSize = 40f;
                text.fontStyle = FontStyles.Bold;
                text.color = labelColor;
                text.alignment = TextAlignmentOptions.Center;
            }
        }

        UIHologramButton.TryAttach(button);
        return button;
    }

    private static RectTransform CreateCard(RectTransform parent, SecretMenuAssets assets, string name, Vector2 position, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        go.transform.SetSiblingIndex(1);
        Image image = go.GetComponent<Image>();
        image.sprite = assets.Card;
        image.type = Image.Type.Sliced;
        image.raycastTarget = false;
        var rect = (RectTransform)go.transform;
        Place(rect, position, size);
        return rect;
    }

    private static void CreateHeader(RectTransform parent, SecretMenuAssets assets, string label, Vector2 position)
    {
        float width = parent.sizeDelta.x - 120f;
        var go = new GameObject("Header", typeof(RectTransform));
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        Place(rect, position, new Vector2(width, 60f));
        Image line = CreateImage(rect, "Line", HeaderColor);
        Place(line.rectTransform, new Vector2(0f, -28f), new Vector2(width, 3f));
        Image tab = CreateImage(rect, "Tab", HeaderColor);
        Place(tab.rectTransform, new Vector2(-width * 0.5f + 130f, 0f), new Vector2(260f, 58f));
        TextMeshProUGUI text = CreateText(tab.rectTransform, "Label", label, assets.Font, 34f, HeaderTextColor, Vector2.zero, new Vector2(260f, 58f));
        text.fontStyle = FontStyles.Bold;
    }

    private static Image CreateImage(RectTransform parent, string name, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        Image image = go.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static TextMeshProUGUI CreateText(RectTransform parent, string name, string text, TMP_FontAsset font, float size,
        Color color, Vector2 position, Vector2 boxSize)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        Place((RectTransform)go.transform, position, boxSize);
        TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
        if (font != null)
        {
            tmp.font = font;
        }

        tmp.text = text;
        tmp.fontSize = size;
        tmp.color = color;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static void Place(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }
}
