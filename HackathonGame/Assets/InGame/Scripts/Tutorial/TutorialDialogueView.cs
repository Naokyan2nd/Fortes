using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using R3;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// チュートリアルの会話表示（案内役「レコ」（レコードプレーヤー）と主人公の掛け合い）。
/// 左下に表情の変わるスマホ、右下に主人公のバストアップ、下部に台詞枠、必要なら上部に説明イラスト。
/// 画面タップで台詞送り（文字送り中のタップは全文表示）。
/// </summary>
public sealed class TutorialDialogueView : MonoBehaviour
{
    [Serializable]
    private sealed class StepIllustration
    {
        public string StepId;
        public Sprite Sprite;
    }

    [SerializeField]
    private GameObject _root;

    [SerializeField]
    private CanvasGroup _canvasGroup;

    [SerializeField]
    [Tooltip("全画面のタップ受け。台詞送りに使う。")]
    private PopupDismissArea _advanceArea;

    [Header("Guide（スマホ）")]
    [SerializeField]
    private RectTransform _guideRoot;

    [SerializeField]
    private Image _guideFace;

    [SerializeField]
    [Tooltip("GuideExpression の並び（Normal, Happy, Surprised, Worried, Serious, Wink）。")]
    private Sprite[] _faceSprites;

    [SerializeField]
    private Sprite _blinkSprite;

    [SerializeField]
    [Tooltip("イヤホンの左腕（付け根を軸に回す）。")]
    private RectTransform _leftArm;

    [SerializeField]
    private RectTransform _rightArm;

    [SerializeField]
    private string _guideName = "レコ";

    [Header("Heroine")]
    [SerializeField]
    [Tooltip("主人公。動く立ち絵が作れないときの一枚絵を兼ねる。")]
    private Image _heroineImage;

    [SerializeField]
    [Tooltip("Home と同じ動く立ち絵（今の装いに合わせる）を使う。")]
    private bool _useLiveHeroine = true;

    [SerializeField]
    [Tooltip("空なら主人公の台詞では名前札を出さない。")]
    private string _heroineName = "";

    [Header("Message")]
    [SerializeField]
    private GameObject _namePlate;

    [SerializeField]
    private TextMeshProUGUI _nameText;

    [SerializeField]
    private TextMeshProUGUI _bodyText;

    [SerializeField]
    private GameObject _nextIndicator;

    [Header("Illustration")]
    [SerializeField]
    private GameObject _illustrationRoot;

    [SerializeField]
    private Image _illustrationImage;

    [SerializeField]
    private StepIllustration[] _stepIllustrations;

    [Header("Timing")]
    [SerializeField]
    private float _charactersPerSecond = 32f;

    [SerializeField]
    private float _fadeSeconds = 0.2f;

    [SerializeField]
    [Range(0.1f, 1f)]
    [Tooltip("話していない側を暗くする明るさ。")]
    private float _listenerBrightness = 0.45f;

    [Header("Guide Motion")]
    [SerializeField]
    private float _bobPixels = 10f;

    [SerializeField]
    private float _bobPeriodSeconds = 2.4f;

    [SerializeField]
    private float _expressionPopScale = 1.08f;

    [SerializeField]
    private Vector2 _blinkIntervalRange = new Vector2(2.5f, 4.5f);

    [SerializeField]
    private float _blinkSeconds = 0.12f;

    [SerializeField]
    [Tooltip("腕がポーズへ向かう速さ（大きいほど素早い）。")]
    private float _armFollowSpeed = 10f;

    [SerializeField]
    private float _armSwayDegrees = 3f;

    [SerializeField]
    [Tooltip("スマホ起動演出で画面がちらつく秒数。")]
    private float _bootFlickerSeconds = 0.9f;

    [Header("Turntable（任意）")]
    [SerializeField]
    [Tooltip("回るレコード。顔はこの子にして一緒に回す。")]
    private RectTransform _record;

    [SerializeField]
    private float _recordDegreesPerSecond = 40f;

    [SerializeField]
    [Tooltip("マイク型トーンアーム（付け根を軸に回す。0 度が休み位置）。")]
    private RectTransform _tonearm;

    [SerializeField]
    [Tooltip("話している間、マイクをレコードに下ろす角度。")]
    private float _tonearmPlayDegrees = -28f;

    [SerializeField]
    private float _tonearmFollowSpeed = 6f;

    [Header("Hologram（任意）")]
    [SerializeField]
    [Tooltip("レコードの上に浮かぶ全息の顔（顔とスキャンラインの親）。回転しない。")]
    private RectTransform _hologram;

    [SerializeField]
    private CanvasGroup _hologramGroup;

    [SerializeField]
    [Tooltip("顔の後ろの円形の表示面（明滅に合わせて透明度が変わり、ゆっくり回る）。")]
    private Image _hologramBeam;

    [SerializeField]
    private float _hologramFloatPixels = 5f;

    [SerializeField]
    [Range(0.3f, 1f)]
    private float _hologramAlpha = 0.85f;

    [SerializeField]
    [Tooltip("ノイズが走って一瞬かすれる間隔（秒）。")]
    private Vector2 _hologramGlitchIntervalRange = new Vector2(1.2f, 3.2f);

    [SerializeField]
    [Tooltip("顔と同じ表情を出す残像（[0] 外側の光、[1] マゼンタ、[2] シアン）。")]
    private Image[] _hologramEchoes;

    [SerializeField]
    [Tooltip("色ずれの幅（ノイズ中は大きくなる）。")]
    private float _hologramFringePixels = 2.5f;

    [SerializeField]
    private RectTransform _hologramScanlines;

    [SerializeField]
    private float _scanlinePeriodPixels = 5f;

    [SerializeField]
    [Tooltip("スキャンラインが流れる速さ（周期/秒）。")]
    private float _scanlineCyclesPerSecond = 3f;

    private Vector2 _guideRestPosition;
    private Vector3 _guideRestScale = Vector3.one;
    private GuideExpression _expression;
    private float _nextBlinkTime;
    private float _blinkUntil;
    private UniTaskCompletionSource _tapCompletion;
    private bool _guideSpeaking;
    private Vector2 _hologramRestPosition;
    private float _nextHologramGlitch;
    private float _hologramGlitchUntil;
    private float _recordSpin = 1f;
    private HomeCharacterLiveRig _heroineRig;

    /// <summary>
    /// 文字の大きさは配置どおりに揃え、台詞枠に収まらない分は次のページ（タップで送る）に回す。
    /// </summary>
    private void SetupBodyTextPaging()
    {
        if (_bodyText == null)
        {
            return;
        }

        _bodyText.enableAutoSizing = false;
        _bodyText.textWrappingMode = TextWrappingModes.Normal;
        _bodyText.overflowMode = TextOverflowModes.Page;
    }

    // レコの上のタップでも台詞を送る（レコの絵が手前にあって、下の送り領域に届かないため）。
    // 当たり判定だけで何も描かない部品にする（話し手の強調でレコの子の色が変わっても見えないように）
    private void BuildGuideTapArea()
    {
        if (_guideRoot == null)
        {
            return;
        }

        // Graphic の当たり判定には CanvasRenderer が要る（無いと EventSystem が毎回例外を出して、画面全体のタップが効かなくなる）
        var go = new GameObject("GuideTapArea", typeof(RectTransform), typeof(CanvasRenderer));
        var rect = (RectTransform)go.transform;
        rect.SetParent(_guideRoot, false);
        rect.SetAsLastSibling();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        go.AddComponent<TutorialGuideHitArea>().raycastTarget = true;
        go.AddComponent<PopupDismissArea>().OnClicked.Subscribe(_ => _tapCompletion?.TrySetResult()).AddTo(this);
    }

    private void Awake()
    {
        if (_root == null || _canvasGroup == null || _advanceArea == null)
        {
            Debug.LogError("[TutorialDialogueView] Root / CanvasGroup / AdvanceArea の参照が不足しています。", this);
        }

        if (_guideRoot == null || _guideFace == null || _heroineImage == null || _nameText == null || _bodyText == null)
        {
            Debug.LogError("[TutorialDialogueView] 案内役・主人公・台詞枠の参照が不足しています。", this);
        }

        if (_faceSprites == null || _faceSprites.Length < Enum.GetValues(typeof(GuideExpression)).Length)
        {
            Debug.LogError("[TutorialDialogueView] 表情スプライトが不足しています。", this);
        }

        if (_guideRoot != null)
        {
            _guideRestPosition = _guideRoot.anchoredPosition;
            _guideRestScale = _guideRoot.localScale;
        }

        if (_hologram != null)
        {
            _hologramRestPosition = _hologram.anchoredPosition;
        }

        SetupBodyTextPaging();

        _advanceArea?.OnClicked.Subscribe(_ => _tapCompletion?.TrySetResult()).AddTo(this);
        BuildGuideTapArea();
        if (_useLiveHeroine && _heroineImage != null)
        {
            // 立ち絵はオブジェクト名のフォルダ（装いの組み合わせ）から作られる。表示されたときに組み立てる
            _heroineImage.gameObject.name = OutfitItemVisualHelper.GetHomeCharacterVariantNameFromLoadout();
            _heroineRig = _heroineImage.gameObject.AddComponent<HomeCharacterLiveRig>();
            // 会話では立ち絵を大きく映すので、胸の揺れは止める（ずっと小刻みに揺れて見えるため）
            _heroineRig.DisableChestPhysics();
        }

        if (_root != null)
        {
            _root.SetActive(false);
        }
    }

    private void OnDestroy()
    {
        DOTween.Kill(this);
    }

    private void Update()
    {
        if (_root == null || !_root.activeSelf)
        {
            return;
        }

        // ふわふわ浮く
        float phase = Time.unscaledTime / Mathf.Max(0.1f, _bobPeriodSeconds) * Mathf.PI * 2f;
        _guideRoot.anchoredPosition = _guideRestPosition + new Vector2(0f, Mathf.Sin(phase) * _bobPixels);

        UpdateBlink();
        UpdateArms();
        UpdateTurntable();
        UpdateHologram();
    }

    // 残像に今の表情を写し、マゼンタとシアンを左右にずらして色収差のように見せる
    private void UpdateHologramEchoes(float t, bool glitching)
    {
        if (_hologramEchoes == null || _guideFace == null)
        {
            return;
        }

        float fringe = _hologramFringePixels * (glitching ? 4f : 1f + Mathf.Sin(t * 2.3f) * 0.3f);
        for (int i = 0; i < _hologramEchoes.Length; i++)
        {
            Image echo = _hologramEchoes[i];
            if (echo == null)
            {
                continue;
            }

            echo.sprite = _guideFace.sprite;
            echo.enabled = _guideFace.enabled;
            float shift = i == 1 ? -fringe : i == 2 ? fringe : 0f;
            echo.rectTransform.anchoredPosition = new Vector2(shift, 0f);
        }
    }

    // 全息の顔：ふわふわ浮き、明滅し、ときどきノイズでかすれて横にずれる
    private void UpdateHologram()
    {
        if (_hologram == null)
        {
            return;
        }

        float t = Time.unscaledTime;
        if (t >= _nextHologramGlitch)
        {
            _hologramGlitchUntil = t + UnityEngine.Random.Range(0.05f, 0.12f);
            _nextHologramGlitch = t + UnityEngine.Random.Range(_hologramGlitchIntervalRange.x, _hologramGlitchIntervalRange.y);
        }

        bool glitching = t < _hologramGlitchUntil;
        float jitter = glitching ? UnityEngine.Random.Range(-1f, 1f) * 7f : 0f;
        UpdateHologramEchoes(t, glitching);
        if (_hologramScanlines != null && _scanlinePeriodPixels > 0f)
        {
            // スキャンラインを上へ流す
            float offset = Mathf.Repeat(t * _scanlineCyclesPerSecond, 1f) * _scanlinePeriodPixels;
            _hologramScanlines.anchoredPosition = new Vector2(0f, offset);
        }

        _hologram.anchoredPosition = _hologramRestPosition + new Vector2(jitter, Mathf.Sin(t * 1.6f) * _hologramFloatPixels);
        float alpha = _hologramAlpha + Mathf.Sin(t * 5.3f) * 0.05f;
        if (glitching)
        {
            alpha *= 0.45f;
        }

        if (_hologramGroup != null)
        {
            _hologramGroup.alpha = alpha;
        }

        if (_hologramBeam != null)
        {
            Color c = _hologramBeam.color;
            c.a = Mathf.Clamp01(alpha * (0.95f + Mathf.Sin(t * 3.1f) * 0.08f) + 0.1f);
            _hologramBeam.color = c;
            _hologramBeam.rectTransform.localRotation *= Quaternion.Euler(0f, 0f, 10f * Time.unscaledDeltaTime);
        }
    }

    /// <summary>
    /// ステップの会話を最後まで再生する（タップで送る）。
    /// </summary>
    /// <param name="step">会話を持つチュートリアルステップ。</param>
    /// <param name="token">キャンセル。</param>
    /// <returns>最後の台詞を送るまで待つ UniTask。</returns>
    public UniTask PlayStepAsync(BattleTutorialStepSO step, CancellationToken token)
    {
        return PlayAsync(step.Dialogue, ResolveIllustration(step), token);
    }

    /// <summary>
    /// 台詞の並びを最後まで再生する（タップで送る）。
    /// </summary>
    /// <param name="lines">台詞。</param>
    /// <param name="illustration">上部に出す説明イラスト。無ければ null。</param>
    /// <param name="token">キャンセル。</param>
    /// <returns>最後の台詞を送るまで待つ UniTask。</returns>
    public async UniTask PlayAsync(IReadOnlyList<TutorialDialogueLine> lines, Sprite illustration, CancellationToken token)
    {
        if (lines == null || lines.Count == 0)
        {
            return;
        }

        // 台詞ごとに説明図を持つ会話は、台詞に合わせて図を切り替える（持たない台詞では図を隠す）
        bool perLineIllustration = false;
        for (int i = 0; i < lines.Count; i++)
        {
            perLineIllustration |= lines[i]?.Illustration != null;
        }

        Open(perLineIllustration ? null : illustration);
        try
        {
            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i] == null)
                {
                    continue;
                }

                if (perLineIllustration)
                {
                    ShowIllustration(lines[i].Illustration);
                }

                await ShowLineAsync(lines[i], token);
            }
        }
        finally
        {
            Close();
        }
    }

    /// <summary>
    /// 会話の表示を始める（台詞は <see cref="ShowLineAsync"/> で 1 行ずつ出す）。
    /// </summary>
    /// <param name="illustration">上部に出す説明イラスト。無ければ null。</param>
    // 説明図を差し替える。新しく出る・絵が変わるときは軽く弾ませる
    private void ShowIllustration(Sprite sprite)
    {
        if (_illustrationRoot == null || _illustrationImage == null)
        {
            return;
        }

        if (sprite == null)
        {
            _illustrationRoot.SetActive(false);
            return;
        }

        bool changed = !_illustrationRoot.activeSelf || _illustrationImage.sprite != sprite;
        _illustrationRoot.SetActive(true);
        _illustrationImage.sprite = sprite;
        if (changed)
        {
            Transform panel = _illustrationRoot.transform;
            panel.localScale = Vector3.one * 0.9f;
            panel.DOScale(1f, 0.2f).SetEase(Ease.OutBack).SetUpdate(true).SetTarget(this);
        }
    }

    public void Open(Sprite illustration)
    {
        DOTween.Kill(this);
        _root.SetActive(true);
        _canvasGroup.alpha = 0f;
        _canvasGroup.blocksRaycasts = true;
        _canvasGroup.DOFade(1f, _fadeSeconds).SetTarget(this);

        bool hasIllustration = illustration != null && _illustrationRoot != null;
        if (_illustrationRoot != null)
        {
            _illustrationRoot.SetActive(hasIllustration);
        }

        if (hasIllustration)
        {
            _illustrationImage.sprite = illustration;
        }

        _nextBlinkTime = Time.unscaledTime + UnityEngine.Random.Range(_blinkIntervalRange.x, _blinkIntervalRange.y);
    }

    /// <summary>会話の表示を閉じる。</summary>
    public void Close()
    {
        if (_root == null || !_root.activeSelf)
        {
            return;
        }

        _guideSpeaking = false;
        _canvasGroup.blocksRaycasts = false;
        _canvasGroup.DOFade(0f, _fadeSeconds).SetTarget(this).OnComplete(() => _root.SetActive(false));
    }

    /// <summary>
    /// 台詞を 1 行出し、全文表示後のタップまで待つ（文字送り中のタップは全文表示）。
    /// </summary>
    /// <param name="line">台詞。</param>
    /// <param name="token">キャンセル。</param>
    /// <returns>台詞を送るまで待つ UniTask。</returns>
    public async UniTask ShowLineAsync(TutorialDialogueLine line, CancellationToken token)
    {
        bool guideSpeaks = line.Speaker == TutorialSpeaker.Guide;
        _guideSpeaking = guideSpeaks;
        SetExpression(line.Expression);
        SetSpeakerHighlight(guideSpeaks);
        string speakerName = guideSpeaks ? _guideName : _heroineName;
        _nameText.text = speakerName;
        if (_namePlate != null)
        {
            _namePlate.SetActive(!string.IsNullOrEmpty(speakerName));
        }
        if (_nextIndicator != null)
        {
            _nextIndicator.SetActive(false);
        }

        // 台詞枠に収まらない分はページに分け、ページごとに文字送り → タップで次へ
        _bodyText.text = line.Text;
        _bodyText.pageToDisplay = 1;
        _bodyText.maxVisibleCharacters = 0;
        _bodyText.ForceMeshUpdate();
        TMP_TextInfo textInfo = _bodyText.textInfo;
        int total = textInfo.characterCount;
        int pageCount = Mathf.Max(1, textInfo.pageCount);
        for (int page = 0; page < pageCount; page++)
        {
            int pageStart = 0;
            int pageEnd = total;
            if (page < textInfo.pageInfo.Length && textInfo.pageCount > 0)
            {
                pageStart = textInfo.pageInfo[page].firstCharacterIndex;
                pageEnd = Mathf.Min(total, textInfo.pageInfo[page].lastCharacterIndex + 1);
            }

            _bodyText.pageToDisplay = page + 1;
            await TypePageAsync(pageStart, pageEnd, guideSpeaks, token);

            if (_nextIndicator != null)
            {
                _nextIndicator.SetActive(true);
            }

            // ページが全部出てから次のタップを待つ（送ったら音を鳴らす。プロローグ・ホームの会話もここを通る）
            _tapCompletion = new UniTaskCompletionSource();
            await _tapCompletion.Task.AttachExternalCancellation(token);
            DialogueNextSound.Play();
            if (_nextIndicator != null)
            {
                _nextIndicator.SetActive(false);
            }
        }
    }

    // 1 ページ分の文字送り。途中のタップでそのページを全部表示する
    private async UniTask TypePageAsync(int pageStart, int pageEnd, bool guideSpeaks, CancellationToken token)
    {
        _bodyText.maxVisibleCharacters = pageStart;
        _tapCompletion = new UniTaskCompletionSource();
        float elapsed = 0f;
        while (_bodyText.maxVisibleCharacters < pageEnd)
        {
            if (_tapCompletion.Task.Status != UniTaskStatus.Pending)
            {
                break;
            }

            elapsed += Time.unscaledDeltaTime;
            _bodyText.maxVisibleCharacters = Mathf.Min(pageEnd, pageStart + Mathf.FloorToInt(elapsed * _charactersPerSecond));
            if (!guideSpeaks && _heroineRig != null)
            {
                // 文字が出ている間だけ口をぱくぱくさせる
                _heroineRig.SetMouthOpenness(Mathf.Abs(Mathf.Sin(elapsed * 17f)));
            }

            await UniTask.Yield(PlayerLoopTiming.Update, token);
        }

        _heroineRig?.SetMouthOpenness(0f);
        _bodyText.maxVisibleCharacters = pageEnd;
    }

    /// <summary>案内役スマホの表示を切り替える（登場前の場面では隠しておく）。</summary>
    /// <param name="visible">表示するなら true。</param>
    public void SetGuideVisible(bool visible)
    {
        _guideRoot.gameObject.SetActive(visible);
    }

    /// <summary>案内役の名前札の表示名を変える（名乗る前は「？？？」など）。</summary>
    /// <param name="guideName">表示名。</param>
    public void SetGuideName(string guideName)
    {
        _guideName = guideName;
    }

    /// <summary>
    /// 主人公のスマホが案内役として起動する演出（砂嵐のように画面がちらついてから、顔が映る）。
    /// </summary>
    /// <param name="token">キャンセル。</param>
    /// <returns>顔が映るまで待つ UniTask。</returns>
    public async UniTask PlayGuideBootAsync(CancellationToken token)
    {
        SetGuideVisible(true);
        // レコードは止まった状態から回り始める
        _recordSpin = 0f;
        DOTween.To(() => _recordSpin, v => _recordSpin = v, 1f, _bootFlickerSeconds + 0.4f).SetEase(Ease.InQuad).SetTarget(this);
        RectTransform guide = _guideRoot;
        guide.localScale = _guideRestScale * 0.6f;
        guide.DOScale(_guideRestScale, 0.35f).SetEase(Ease.OutBack).SetTarget(this);
        guide.DOShakeRotation(_bootFlickerSeconds, new Vector3(0f, 0f, 8f), 24, 90f, true).SetTarget(this);

        float until = Time.unscaledTime + _bootFlickerSeconds;
        while (Time.unscaledTime < until)
        {
            // 起動中のちらつき：顔の欠片が一瞬だけ映っては消える
            _guideFace.enabled = UnityEngine.Random.value < 0.35f;
            _guideFace.sprite = _faceSprites[UnityEngine.Random.Range(0, _faceSprites.Length)];
            await UniTask.Delay(TimeSpan.FromSeconds(0.05f), DelayType.UnscaledDeltaTime, cancellationToken: token);
        }

        _guideFace.enabled = true;
        guide.localRotation = Quaternion.identity;
        SetExpression(GuideExpression.Surprised);
    }

    private void SetExpression(GuideExpression expression)
    {
        bool changed = expression != _expression || _guideFace.sprite == null;
        _expression = expression;
        _blinkUntil = 0f;
        _guideFace.sprite = ResolveFace(expression);
        if (changed)
        {
            // 表情が変わったときだけ、画面の顔を軽く弾ませる
            _guideFace.rectTransform.localScale = Vector3.one;
            _guideFace.rectTransform.DOPunchScale(Vector3.one * (_expressionPopScale - 1f), 0.25f, 6, 0.6f).SetTarget(this);
        }
    }

    private void SetSpeakerHighlight(bool guideSpeaks)
    {
        Color listener = new Color(_listenerBrightness, _listenerBrightness, _listenerBrightness, 1f);
        foreach (Graphic graphic in _heroineImage.GetComponentsInChildren<Graphic>(true))
        {
            // 頬染めは立ち絵側が色を管理しているので触らない
            if (graphic.gameObject.name != "blush")
            {
                graphic.DOColor(guideSpeaks ? listener : Color.white, _fadeSeconds).SetTarget(this);
            }
        }

        foreach (Graphic graphic in _guideRoot.GetComponentsInChildren<Graphic>(true))
        {
            // 投影光の透明度と残像の色は全息の演出が決めるので触らない
            if (graphic != _hologramBeam && !(graphic is TutorialGuideHitArea)
                && (_hologramEchoes == null || Array.IndexOf(_hologramEchoes, graphic) < 0))
            {
                graphic.DOColor(guideSpeaks ? Color.white : listener, _fadeSeconds).SetTarget(this);
            }
        }
    }

    // レコードを回し（顔も一緒に回る）、レコが話している間はマイク型アームをレコードに下ろす
    private void UpdateTurntable()
    {
        float dt = Time.unscaledDeltaTime;
        if (_record != null)
        {
            _record.localRotation *= Quaternion.Euler(0f, 0f, -_recordDegreesPerSecond * _recordSpin * dt);
        }

        if (_tonearm == null)
        {
            return;
        }

        float t = Time.unscaledTime;
        float target = 0f;
        if (_guideSpeaking)
        {
            // 話している間は小さく揺らす。喜んでいるときは弾むように
            float wobble = _expression == GuideExpression.Happy ? Mathf.Sin(t * 9f) * 3f : Mathf.Sin(t * 4f) * 1.2f;
            target = _tonearmPlayDegrees + wobble;
        }

        if (_expression == GuideExpression.Surprised)
        {
            // 驚くとアームが跳ね上がる
            target = 8f;
        }

        float k = 1f - Mathf.Exp(-_tonearmFollowSpeed * dt);
        float current = Mathf.DeltaAngle(0f, _tonearm.localEulerAngles.z);
        _tonearm.localRotation = Quaternion.Euler(0f, 0f, Mathf.LerpAngle(current, target, k));
    }

    // 表情に合わせて腕（イヤホン）のポーズを変える。角度は左腕基準（負で持ち上がる）、右腕は左右反転
    private void UpdateArms()
    {
        if (_leftArm == null || _rightArm == null)
        {
            return;
        }

        float t = Time.unscaledTime;
        float sway = Mathf.Sin(t * 1.7f) * _armSwayDegrees;
        float left;
        float right;
        switch (_expression)
        {
            case GuideExpression.Happy:
                // 両手を上げて小さく揺らす
                left = -45f + Mathf.Sin(t * 7f) * 6f;
                right = -45f + Mathf.Sin(t * 7f + Mathf.PI) * 6f;
                break;
            case GuideExpression.Surprised:
                left = right = -62f;
                break;
            case GuideExpression.Worried:
                left = right = 6f + sway * 0.5f;
                break;
            case GuideExpression.Serious:
                // 右手で指し示す
                left = sway;
                right = -30f;
                break;
            case GuideExpression.Wink:
                // 右手を振る
                left = sway;
                right = -55f + Mathf.Sin(t * 9f) * 14f;
                break;
            default:
                left = sway;
                right = -sway;
                break;
        }

        float k = 1f - Mathf.Exp(-_armFollowSpeed * Time.unscaledDeltaTime);
        RotateArm(_leftArm, left, k);
        // 右腕（リモコン付き）は長いので、同じ角度だと振りが大きすぎる
        RotateArm(_rightArm, -right * 0.7f, k);
    }

    private static void RotateArm(RectTransform arm, float targetDegrees, float k)
    {
        float current = Mathf.DeltaAngle(0f, arm.localEulerAngles.z);
        arm.localRotation = Quaternion.Euler(0f, 0f, Mathf.LerpAngle(current, targetDegrees, k));
    }

    // 通常・真面目の表情のときだけ、ときどき瞬きする
    private void UpdateBlink()
    {
        if (_blinkSprite == null || (_expression != GuideExpression.Normal && _expression != GuideExpression.Serious))
        {
            return;
        }

        float now = Time.unscaledTime;
        if (_blinkUntil > 0f && now >= _blinkUntil)
        {
            _blinkUntil = 0f;
            _guideFace.sprite = ResolveFace(_expression);
            _nextBlinkTime = now + UnityEngine.Random.Range(_blinkIntervalRange.x, _blinkIntervalRange.y);
        }
        else if (_blinkUntil <= 0f && now >= _nextBlinkTime)
        {
            _blinkUntil = now + _blinkSeconds;
            _guideFace.sprite = _blinkSprite;
        }
    }

    private Sprite ResolveFace(GuideExpression expression)
    {
        int index = (int)expression;
        return _faceSprites != null && index < _faceSprites.Length ? _faceSprites[index] : null;
    }

    private Sprite ResolveIllustration(BattleTutorialStepSO step)
    {
        if (step == null || _stepIllustrations == null || !step.UsesIllustration)
        {
            return null;
        }

        for (int i = 0; i < _stepIllustrations.Length; i++)
        {
            if (_stepIllustrations[i] != null && _stepIllustrations[i].StepId == step.StepId)
            {
                return _stepIllustrations[i].Sprite;
            }
        }

        return null;
    }
}

/// <summary>当たり判定だけを持ち、何も描かない UI 部品（色を変えられても見えない）。</summary>
sealed class TutorialGuideHitArea : Graphic
{
    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
    }
}
