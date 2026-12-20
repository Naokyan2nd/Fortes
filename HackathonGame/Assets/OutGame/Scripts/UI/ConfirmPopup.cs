using System;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 「本当に〜しますか？」の確認ポップアップ（はい / いいえ）。実行時にどの画面の上にも出せる。
/// 見た目はアウトゲームのメニューと同じ（白枠カード・紺の平行四辺形ボタン）。
/// secretCorner を有効にすると、カードの左上を素早く 10 回タップしたときに隠しメニューの画面へ移る。
/// </summary>
public sealed class ConfirmPopup : MonoBehaviour
{
    private const int CanvasSortingOrder = 950;
    private static readonly Vector2 ReferenceResolution = new Vector2(2256f, 1179f);
    private static readonly Color DimColor = new Color(0f, 0f, 0f, 0.6f);
    private static readonly Vector2 CardSize = new Vector2(940f, 560f);
    private static readonly Vector2 ButtonSize = new Vector2(380f, 112f);
    private static readonly Vector2 SecretCornerSize = new Vector2(200f, 200f);
    private static readonly Color ConfirmLabelColor = new Color(1f, 0.6f, 0.88f, 1f);
    private static readonly Color CancelLabelColor = new Color(0.78f, 0.84f, 1f, 1f);
    private static readonly Color MessageColor = new Color(0.9f, 0.92f, 1f, 1f);
    private const int SecretTapCount = 10;
    private const float SecretTapWindowSeconds = 2f;

    private static ConfirmPopup s_instance;

    private CanvasGroup _group;
    private RectTransform _card;
    private Action _onConfirm;
    private Action _onCancel;
    private bool _closing;
    private int _secretTaps;
    private float _secretTapWindowStart = -1f;

    /// <summary>今ポップアップが出ているか。</summary>
    public static bool IsOpen => s_instance != null;

    /// <summary>
    /// 確認ポップアップを出す（すでに出ていれば何もしない）。
    /// </summary>
    /// <param name="title">見出し。</param>
    /// <param name="message">本文。</param>
    /// <param name="confirmLabel">決定ボタンの文字。</param>
    /// <param name="cancelLabel">取り消しボタンの文字。</param>
    /// <param name="onConfirm">決定したとき。</param>
    /// <param name="onCancel">取り消したとき（任意）。</param>
    /// <param name="secretCorner">カードの左上 10 回タップで隠しメニューへ移れるようにするか。</param>
    public static void Show(string title, string message, string confirmLabel, string cancelLabel,
        Action onConfirm, Action onCancel = null, bool secretCorner = false)
    {
        if (s_instance != null)
        {
            return;
        }

        SecretMenuAssets assets = Resources.Load<SecretMenuAssets>(SecretMenuAssets.ResourcePath);
        if (assets == null)
        {
            Debug.LogError($"[ConfirmPopup] Resources/{SecretMenuAssets.ResourcePath} が見つかりません。");
            return;
        }

        var canvasObject = new GameObject("ConfirmPopup", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = CanvasSortingOrder;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = ReferenceResolution;
        scaler.matchWidthOrHeight = 1f;
        s_instance = canvasObject.AddComponent<ConfirmPopup>();
        s_instance._onConfirm = onConfirm;
        s_instance._onCancel = onCancel;
        s_instance.Build(assets, title, message, confirmLabel, cancelLabel, secretCorner);
    }

    /// <summary>
    /// 会話のスキップの確認（「スキップする」で onSkip）。カードの左上 10 回タップで隠しメニューへ移れる。
    /// </summary>
    public static void ShowSkip(Action onSkip)
    {
        Show("スキップしますか？", "会話をとばして先へ進みます。", "スキップする", "もどる", onSkip, secretCorner: true);
    }

    /// <summary>出ているポップアップを、どちらも選ばずに閉じる（会話が終わったときなど）。</summary>
    public static void Dismiss()
    {
        if (s_instance != null)
        {
            Destroy(s_instance.gameObject);
            s_instance = null;
        }
    }

    private void OnDestroy()
    {
        DOTween.Kill(this);
        if (s_instance == this)
        {
            s_instance = null;
        }
    }

    private void Build(SecretMenuAssets assets, string title, string message, string confirmLabel, string cancelLabel, bool secretCorner)
    {
        var root = (RectTransform)transform;
        _group = gameObject.AddComponent<CanvasGroup>();

        Image dim = CreateImage(root, "Dim", null, DimColor);
        Stretch(dim.rectTransform);
        dim.raycastTarget = true;
        dim.gameObject.AddComponent<ConfirmPopupTapArea>().Bind(Cancel);

        Image card = CreateImage(root, "Card", assets.Card, Color.white);
        card.type = Image.Type.Sliced;
        card.raycastTarget = true;
        _card = card.rectTransform;
        Place(_card, Vector2.zero, CardSize);

        TextMeshProUGUI titleText = CreateText(_card, "Title", title, assets.Font, 56f, Color.white,
            new Vector2(0f, 175f), new Vector2(800f, 90f));
        titleText.fontStyle = FontStyles.Bold;
        TextMeshProUGUI messageText = CreateText(_card, "Message", message, assets.Font, 38f, MessageColor,
            new Vector2(0f, 30f), new Vector2(800f, 180f));
        messageText.textWrappingMode = TextWrappingModes.Normal;

        CreateButton(_card, assets, "Cancel", cancelLabel, CancelLabelColor, new Vector2(-210f, -170f), Cancel);
        CreateButton(_card, assets, "Confirm", confirmLabel, ConfirmLabelColor, new Vector2(210f, -170f), Confirm);

        if (secretCorner)
        {
            // カードの左上の見えないタップ領域（押してもポップアップは閉じない）
            Image corner = CreateImage(_card, "SecretCorner", null, new Color(0f, 0f, 0f, 0f));
            RectTransform cornerRect = corner.rectTransform;
            cornerRect.anchorMin = cornerRect.anchorMax = new Vector2(0f, 1f);
            cornerRect.pivot = new Vector2(0f, 1f);
            cornerRect.anchoredPosition = Vector2.zero;
            cornerRect.sizeDelta = SecretCornerSize;
            corner.raycastTarget = true;
            corner.gameObject.AddComponent<ConfirmPopupTapArea>().Bind(RegisterSecretTap);
        }

        _group.alpha = 0f;
        _card.localScale = Vector3.one * 0.9f;
        _group.DOFade(1f, 0.18f).SetUpdate(true).SetTarget(this);
        _card.DOScale(1f, 0.18f).SetEase(Ease.OutBack).SetUpdate(true).SetTarget(this);
    }

    private void RegisterSecretTap()
    {
        float now = Time.unscaledTime;
        if (_secretTapWindowStart < 0f || now - _secretTapWindowStart > SecretTapWindowSeconds)
        {
            _secretTapWindowStart = now;
            _secretTaps = 0;
        }

        _secretTaps++;
        if (_secretTaps < SecretTapCount || _closing)
        {
            return;
        }

        _closing = true;
        Destroy(gameObject);
        SecretMenuView.Show();
    }

    private void Confirm()
    {
        Close(_onConfirm);
    }

    private void Cancel()
    {
        Close(_onCancel);
    }

    private void Close(Action then)
    {
        if (_closing)
        {
            return;
        }

        _closing = true;
        _group.blocksRaycasts = false;
        DOTween.Kill(this);
        _group.DOFade(0f, 0.12f).SetUpdate(true).SetTarget(this).OnComplete(() =>
        {
            Destroy(gameObject);
            then?.Invoke();
        });
    }

    // ---------------------------------------------------------------- 部品

    private static void CreateButton(RectTransform parent, SecretMenuAssets assets, string name, string label, Color labelColor,
        Vector2 position, Action onClick)
    {
        Image image = CreateImage(parent, name, assets.Button, Color.white);
        image.type = Image.Type.Sliced;
        Place(image.rectTransform, position, ButtonSize);
        image.raycastTarget = true;
        Button button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(() =>
        {
            OutGameUiButtonClickSound.Play();
            onClick();
        });
        UIHologramButton.TryAttach(button);
        TextMeshProUGUI text = CreateText(image.rectTransform, "Label", label, assets.Font, 40f, labelColor,
            new Vector2(-8f, 0f), new Vector2(ButtonSize.x - 70f, ButtonSize.y));
        text.fontStyle = FontStyles.Bold;
        text.enableAutoSizing = true;
        text.fontSizeMin = 24f;
        text.fontSizeMax = 40f;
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

/// <summary>確認ポップアップの背景・隠し領域のタップ。</summary>
sealed class ConfirmPopupTapArea : MonoBehaviour, IPointerClickHandler
{
    Action _onTapped;

    public void Bind(Action onTapped)
    {
        _onTapped = onTapped;
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        _onTapped?.Invoke();
    }
}
