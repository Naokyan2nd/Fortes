using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 隠しメニューの画面（SecretMenuScene）。通常モードで再起動 / 移動距離と計測の確認。
/// 左に今のモードを大きく出す。見た目はノイズ図鑑などのアウトゲームの画面と同じ（上の帯の見出し・左上の戻るボタン）。
/// 画面の中身は実行時に作る（シーンにはこのコンポーネントとカメラ・EventSystem だけを置く）。
/// どこからでも <see cref="Show"/> でこの画面へ移れる。再起動は確認のポップアップを出してから行う。
/// </summary>
public sealed class SecretMenuView : MonoBehaviour
{
    private const int CanvasSortingOrder = 0;
    private const string BackgroundResource = "SecretMenu/SECRET_bg";
    private static readonly Vector2 ReferenceResolution = new Vector2(2256f, 1179f);
    private static readonly Vector2 ButtonSize = new Vector2(860f, 132f);
    private static readonly Vector2 ModeCardSize = new Vector2(820f, 640f);
    // 右の操作ボタンは左のカードと上下の中心をそろえ、等間隔に並べる
    private const float ButtonColumnX = 420f;
    private const float ButtonColumnCenterY = -60f;
    private const float ButtonSpacing = 150f;
    private static readonly Color ButtonLabelColor = new Color(0.78f, 0.84f, 1f, 1f);
    private static readonly Color HeaderColor = new Color(0.92f, 0.93f, 0.97f, 1f);
    private static readonly Color HeaderTextColor = new Color(0.07f, 0.1f, 0.22f, 1f);
    private static readonly Color ModeColor = new Color(0.37f, 0.9f, 0.9f, 1f);
    private static readonly Color DescriptionColor = new Color(0.86f, 0.88f, 0.96f, 1f);
    private bool _busy;

    /// <summary>隠しメニューの画面へ移る（すでにその画面なら何もしない）。</summary>
    public static void Show()
    {
        if (SceneManager.GetActiveScene().name == SceneNames.SecretMenu)
        {
            return;
        }

        if (SceneTransferManager.Instance != null)
        {
            SceneTransferManager.Instance.LoadNewScene(SceneNames.SecretMenu);
        }
        else
        {
            SceneManager.LoadScene(SceneNames.SecretMenu);
        }
    }

    private void Awake()
    {
        SecretMenuAssets assets = Resources.Load<SecretMenuAssets>(SecretMenuAssets.ResourcePath);
        if (assets == null)
        {
            Debug.LogError($"[SecretMenuView] Resources/{SecretMenuAssets.ResourcePath} が見つかりません。", this);
            return;
        }

        Build(assets);
    }

    private void OnDestroy()
    {
        DOTween.Kill(this);
    }

    private void Build(SecretMenuAssets assets)
    {
        var canvasObject = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasObject.transform.SetParent(transform, false);
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = CanvasSortingOrder;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = ReferenceResolution;
        scaler.matchWidthOrHeight = 1f;
        var root = (RectTransform)canvasObject.transform;

        // 背景（ノイズ図鑑と同じ、上に黒い帯のある画面）
        Image background = CreateImage(root, "Background", LoadSprite(BackgroundResource), new Color(0.12f, 0.12f, 0.2f, 1f));
        Stretch(background.rectTransform);
        if (background.sprite != null)
        {
            background.color = Color.white;
        }

        // 上の帯の見出し
        TextMeshProUGUI title = CreateText(root, "Title", "シークレットメニュー", assets.Font, 92f, Color.white,
            new Vector2(-120f, 450f), new Vector2(1200f, 140f));
        title.alignment = TextAlignmentOptions.Left;
        title.fontStyle = FontStyles.Bold;
        title.outlineWidth = 0.12f;
        title.outlineColor = new Color32(196, 60, 214, 255);

        // 左上の戻るボタン
        Image back = CreateImage(root, "BackButton", assets.BackButton, Color.white);
        back.preserveAspect = true;
        Place(back.rectTransform, new Vector2(-1000f, 450f), new Vector2(173f, 143f));
        AddButton(back, GoBack);

        // 左：今のモード
        RectTransform modeCard = BuildModeCard(root, assets);

        // 右：操作
        var buttons = new RectTransform[2];
        buttons[0] = CreateButton(root, assets, "NormalRestart", "通常モードで再起動", ButtonPosition(0, buttons.Length),
            () => ConfirmRestart(GameLaunchModeKind.Normal), out _);
        buttons[1] = CreateButton(root, assets, "DistanceDebug", "移動距離・計測を見る", ButtonPosition(1, buttons.Length),
            OpenDistanceDebug, out _);
        // 注意書きは一番下のボタンの下
        float noteY = ButtonPosition(buttons.Length - 1, buttons.Length).y - ButtonSize.y * 0.5f - 75f;
        TextMeshProUGUI note = CreateText(root, "Note",
            "※ 再起動するとデータを消して、タイトルから最初にやり直します（音量の設定は残ります）。",
            assets.Font, 30f, DescriptionColor, new Vector2(ButtonColumnX, noteY), new Vector2(980f, 110f));
        note.textWrappingMode = TextWrappingModes.Normal;

        PlayEntry(modeCard, buttons, note);
    }

    private RectTransform BuildModeCard(RectTransform root, SecretMenuAssets assets)
    {
        Image card = CreateImage(root, "ModeCard", assets.Card, Color.white);
        card.type = Image.Type.Sliced;
        RectTransform rect = card.rectTransform;
        Place(rect, new Vector2(-560f, -60f), ModeCardSize);

        CreateHeader(rect, assets, "現在のモード", new Vector2(0f, 220f));
        GameLaunchModeKind mode = GameLaunchMode.Current;
        TextMeshProUGUI modeText = CreateText(rect, "Mode", GameLaunchMode.DisplayName(mode), assets.Font, 120f,
            ModeColor, new Vector2(0f, 40f), new Vector2(720f, 160f));
        modeText.fontStyle = FontStyles.Bold;
        CreateText(rect, "ModeSuffix", "モード", assets.Font, 46f, Color.white, new Vector2(0f, -70f), new Vector2(720f, 70f));
        string description = "データを引き継いで遊びます。";
        TextMeshProUGUI descriptionText = CreateText(rect, "Description", description, assets.Font, 34f, DescriptionColor,
            new Vector2(0f, -190f), new Vector2(700f, 130f));
        descriptionText.textWrappingMode = TextWrappingModes.Normal;
        return rect;
    }

    private void PlayEntry(RectTransform modeCard, RectTransform[] buttons, TextMeshProUGUI note)
    {
        Vector2 cardRest = modeCard.anchoredPosition;
        modeCard.anchoredPosition = cardRest + new Vector2(-120f, 0f);
        modeCard.DOAnchorPos(cardRest, 0.4f).SetEase(Ease.OutCubic).SetUpdate(true).SetTarget(this);
        for (int i = 0; i < buttons.Length; i++)
        {
            Vector2 rest = buttons[i].anchoredPosition;
            buttons[i].anchoredPosition = rest + new Vector2(160f, 0f);
            buttons[i].DOAnchorPos(rest, 0.35f).SetDelay(0.06f * i).SetEase(Ease.OutCubic).SetUpdate(true).SetTarget(this);
        }

        note.alpha = 0f;
        note.DOFade(1f, 0.4f).SetDelay(0.25f).SetUpdate(true).SetTarget(this);
    }

    // 再起動の前に確認のポップアップを出す
    private void ConfirmRestart(GameLaunchModeKind mode)
    {
        if (_busy)
        {
            return;
        }

        string message = "セーブデータを消して、\n通常モードでタイトルからやり直します。";
        ConfirmPopup.Show($"{GameLaunchMode.DisplayName(mode)} モードで再起動", message, "再起動する", "やめる",
            () => Restart(mode));
    }

    private void Restart(GameLaunchModeKind mode)
    {
        if (_busy)
        {
            return;
        }

        _busy = true;
        SceneTransferManager.Instance?.ClearHistory();
        GameLaunchMode.Restart(mode);
    }

    private void OpenDistanceDebug()
    {
        if (_busy)
        {
            return;
        }

        _busy = true;
        if (SceneTransferManager.Instance != null)
        {
            SceneTransferManager.Instance.LoadNewScene(SceneNames.DistanceDebug);
        }
        else
        {
            SceneManager.LoadScene(SceneNames.DistanceDebug);
        }
    }

    // 開く前の画面へ戻る（履歴が無ければ Home）
    private void GoBack()
    {
        if (_busy)
        {
            return;
        }

        _busy = true;
        if (SceneTransferManager.Instance != null)
        {
            SceneTransferManager.Instance.GoBack();
        }
        else
        {
            SceneManager.LoadScene(SceneNames.Home);
        }
    }

    // ---------------------------------------------------------------- 部品

    private static Sprite LoadSprite(string path)
    {
        Texture2D texture = Resources.Load<Texture2D>(path);
        return texture != null
            ? Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f)
            : null;
    }

    private static Vector2 ButtonPosition(int index, int count)
    {
        float top = ButtonColumnCenterY + ButtonSpacing * (count - 1) * 0.5f;
        return new Vector2(ButtonColumnX, top - ButtonSpacing * index);
    }

    private static RectTransform CreateButton(RectTransform parent, SecretMenuAssets assets, string name, string label,
        Vector2 position, System.Action onClick, out TextMeshProUGUI text)
    {
        Image image = CreateImage(parent, name, assets.Button, Color.white);
        image.type = Image.Type.Sliced;
        Place(image.rectTransform, position, ButtonSize);
        AddButton(image, onClick);
        text = CreateText(image.rectTransform, "Label", label, assets.Font, 46f, ButtonLabelColor,
            new Vector2(-10f, 0f), new Vector2(ButtonSize.x - 100f, ButtonSize.y));
        text.fontStyle = FontStyles.Bold;
        text.enableAutoSizing = true;
        text.fontSizeMin = 28f;
        text.fontSizeMax = 46f;
        return image.rectTransform;
    }

    private static void CreateHeader(RectTransform parent, SecretMenuAssets assets, string label, Vector2 position)
    {
        var go = new GameObject("Header", typeof(RectTransform));
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        Place(rect, position, new Vector2(640f, 60f));
        Image line = CreateImage(rect, "Line", null, HeaderColor);
        Place(line.rectTransform, new Vector2(0f, -28f), new Vector2(640f, 3f));
        Image tab = CreateImage(rect, "Tab", null, HeaderColor);
        Place(tab.rectTransform, new Vector2(-190f, 0f), new Vector2(260f, 58f));
        TextMeshProUGUI text = CreateText(tab.rectTransform, "Label", label, assets.Font, 34f, HeaderTextColor, Vector2.zero, new Vector2(260f, 58f));
        text.fontStyle = FontStyles.Bold;
    }

    private static void AddButton(Image image, System.Action onClick)
    {
        image.raycastTarget = true;
        Button button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(() =>
        {
            OutGameUiButtonClickSound.Play();
            onClick();
        });
        // ほかの画面のボタンと同じ全息影像の見た目にする
        UIHologramButton.TryAttach(button);
    }

    private static Image CreateImage(RectTransform parent, string name, Sprite sprite, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        Image image = go.GetComponent<Image>();
        image.sprite = sprite;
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
