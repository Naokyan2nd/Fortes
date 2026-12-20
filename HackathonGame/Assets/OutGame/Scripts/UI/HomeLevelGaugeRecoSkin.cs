using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// HomeScene 左上の経験値メーター（LevelGauge）を、レコ（ターンテーブル）風の見た目にする。
/// 元の画像・オブジェクトは残したまま、実行時に Image の絵だけを Resources/LevelGaugeReco の絵へ差し替える
/// （スロットはテンプレートから複製されるので、複製より前に呼ぶこと）。
/// タップするとレベル・経験値の文字が消えてレコの表情が出て、しばらくすると元の表示に戻る。
/// </summary>
public sealed class HomeLevelGaugeRecoSkin : MonoBehaviour, IPointerClickHandler
{
    private const string ResourceDir = "LevelGaugeReco/";
    // 表情はレベル・経験値の文字があった辺り（黒いレコード面の上）に出す
    private static readonly Vector2 FaceCenter = new Vector2(-10f, 140f);
    private static readonly Vector2 FaceSize = new Vector2(330f, 231f);
    private const float FaceShowSeconds = 3f;
    private const float FadeSeconds = 0.18f;

    private CanvasGroup[] _infoGroups;
    private CanvasGroup _faceGroup;
    private Image _faceMain;
    private Image _faceEcho;
    private Sprite _normal;
    private Sprite _blink;
    private Sprite[] _moods;
    private Sprite _currentMood;
    private bool _showing;
    private float _hideAt;
    private float _nextBlink;
    private float _blinkUntil;
    private Coroutine _fade;

    public static HomeLevelGaugeRecoSkin Apply(
        RectTransform levelGauge,
        RectTransform emptySlotTemplate,
        RectTransform filledSlotTemplate,
        RectTransform expBarPivot,
        params Component[] infoTexts)
    {
        if (levelGauge == null || levelGauge.GetComponent<HomeLevelGaugeRecoSkin>() != null)
        {
            return null;
        }

        SetSprite(levelGauge, "gauge_reco_base");
        SetSprite(emptySlotTemplate, "gauge_reco_slot_empty");
        SetSprite(filledSlotTemplate, "gauge_reco_slot_filled");
        SetSprite(expBarPivot != null ? expBarPivot.Find("Bar") : null, "gauge_reco_bar");

        HomeLevelGaugeRecoSkin skin = levelGauge.gameObject.AddComponent<HomeLevelGaugeRecoSkin>();
        skin.BuildFace(levelGauge, infoTexts);
        return skin;
    }

    private void BuildFace(RectTransform levelGauge, Component[] infoTexts)
    {
        _infoGroups = new CanvasGroup[infoTexts.Length];
        for (int i = 0; i < infoTexts.Length; i++)
        {
            if (infoTexts[i] == null)
            {
                continue;
            }

            GameObject go = infoTexts[i].gameObject;
            _infoGroups[i] = go.TryGetComponent(out CanvasGroup group) ? group : go.AddComponent<CanvasGroup>();
        }

        _normal = Load("ReadyBanner/face_normal");
        _blink = Load("ReadyBanner/face_blink");
        _moods = new[] { Load("ReadyBanner/face_happy"), Load("ReadyBanner/face_wink"), _normal };

        var root = new GameObject("RecoFace", typeof(RectTransform));
        var rect = (RectTransform)root.transform;
        rect.SetParent(levelGauge, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = FaceCenter;
        rect.sizeDelta = FaceSize;
        _faceGroup = root.AddComponent<CanvasGroup>();
        _faceGroup.alpha = 0f;
        _faceGroup.blocksRaycasts = false;
        _faceGroup.interactable = false;

        _faceEcho = AddFaceImage(rect, "Echo");
        _faceEcho.color = new Color(0.35f, 0.95f, 1f, 0.45f);
        _faceEcho.rectTransform.anchoredPosition = new Vector2(5f, -2f);
        _faceMain = AddFaceImage(rect, "Face");
        root.SetActive(false);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        // 表示中にもう一度タップしたら表情を替える
        _currentMood = _showing || Random.value < 0.5f
            ? _moods[Random.Range(0, _moods.Length)]
            : _normal;
        _hideAt = Time.unscaledTime + FaceShowSeconds;
        _nextBlink = Time.unscaledTime + Random.Range(0.6f, 1.6f);
        if (!_showing)
        {
            _showing = true;
            _faceGroup.gameObject.SetActive(true);
            StartFade(true);
        }
    }

    private void Update()
    {
        if (_faceGroup == null || !_faceGroup.gameObject.activeSelf)
        {
            return;
        }

        float now = Time.unscaledTime;
        if (_showing && now >= _hideAt)
        {
            _showing = false;
            StartFade(false);
        }

        if (now >= _nextBlink)
        {
            _blinkUntil = now + 0.12f;
            _nextBlink = now + Random.Range(1.8f, 3.2f);
        }

        Sprite sprite = now < _blinkUntil && _currentMood == _normal && _blink != null ? _blink : _currentMood;
        _faceMain.sprite = _faceEcho.sprite = sprite != null ? sprite : _normal;
    }

    private void OnDisable()
    {
        if (_fade != null)
        {
            StopCoroutine(_fade);
            _fade = null;
        }

        _showing = false;
        SetFaceAmount(0f);
        if (_faceGroup != null)
        {
            _faceGroup.gameObject.SetActive(false);
        }
    }

    private void StartFade(bool toFace)
    {
        if (_fade != null)
        {
            StopCoroutine(_fade);
        }

        _fade = StartCoroutine(Fade(toFace));
    }

    private IEnumerator Fade(bool toFace)
    {
        float from = _faceGroup.alpha;
        float to = toFace ? 1f : 0f;
        float t = 0f;
        while (t < FadeSeconds)
        {
            t += Time.unscaledDeltaTime;
            SetFaceAmount(Mathf.Lerp(from, to, t / FadeSeconds));
            yield return null;
        }

        SetFaceAmount(to);
        if (!toFace)
        {
            _faceGroup.gameObject.SetActive(false);
        }

        _fade = null;
    }

    // 表情と文字を入れ替える（0 = 文字だけ、1 = 表情だけ）
    private void SetFaceAmount(float amount)
    {
        if (_faceGroup != null)
        {
            _faceGroup.alpha = amount;
        }

        if (_infoGroups == null)
        {
            return;
        }

        foreach (CanvasGroup group in _infoGroups)
        {
            if (group != null)
            {
                group.alpha = 1f - amount;
            }
        }
    }

    private Image AddFaceImage(RectTransform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        Image image = go.AddComponent<Image>();
        image.sprite = _normal;
        image.raycastTarget = false;
        image.preserveAspect = true;
        return image;
    }

    private static void SetSprite(Component target, string file)
    {
        Image image = target != null ? target.GetComponent<Image>() : null;
        Sprite sprite = Load(ResourceDir + file);
        if (image != null && sprite != null)
        {
            image.sprite = sprite;
        }
    }

    private static Sprite Load(string path)
    {
        Texture2D texture = Resources.Load<Texture2D>(path);
        return texture != null
            ? Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f)
            : null;
    }
}
