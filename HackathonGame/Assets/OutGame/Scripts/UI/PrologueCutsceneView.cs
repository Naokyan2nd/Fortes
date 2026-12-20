using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using R3;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 初回起動時のプロローグ：静かな裏東京が突然赤く染まり、ノイズが現れる。
/// 立ちすくむ主人公のレコードプレーヤーが案内役「レコ」として起動し、世界観を説明して戦いへ送り出す。
/// 台詞はチュートリアルと同じ <see cref="TutorialDialogueView"/> で表示する。
/// </summary>
public sealed class PrologueCutsceneView : MonoBehaviour
{
    private const string Pink = "<color=#FF6BEA>";
    private const string Cyan = "<color=#5FE6E6>";
    private const string End = "</color>";

    [SerializeField]
    private GameObject _root;

    [SerializeField]
    private CanvasGroup _canvasGroup;

    [SerializeField]
    [Tooltip("揺れの対象（背景・ノイズ・エフェクトの親）。")]
    private RectTransform _stage;

    [Header("Background")]
    [SerializeField]
    private RectTransform _background;

    [SerializeField]
    private Image _errorBackground;

    [SerializeField]
    private Image _redFlash;

    [SerializeField]
    private CyberDustGraphic _dust;

    [SerializeField]
    private GlitchBarsGraphic _glitch;

    [Header("Noise")]
    [SerializeField]
    private RectTransform[] _noises;

    [SerializeField]
    private float _noiseBobPixels = 14f;

    [Header("Dialogue")]
    [SerializeField]
    private TutorialDialogueView _dialogue;

    [SerializeField]
    private Button _skipButton;

    [Header("Sound")]
    [SerializeField]
    [Tooltip("赤く染まる瞬間の SE（任意）。")]
    private AudioClip _glitchSe;

    [SerializeField]
    [Range(0.3f, 1f)]
    [Tooltip("赤い世界の間、BGM のピッチをここまで下げて不穏にする。")]
    private float _errorBgmPitch = 0.78f;

    private float _error;
    private float _glitchAmount;
    private float _nextBlip;
    private Vector2[] _noiseRestPositions;

    private void Awake()
    {
        if (_root == null || _canvasGroup == null || _stage == null || _background == null || _errorBackground == null)
        {
            Debug.LogError("[PrologueCutsceneView] 背景まわりの参照が不足しています。", this);
        }

        if (_dialogue == null || _skipButton == null || _noises == null || _noises.Length == 0)
        {
            Debug.LogError("[PrologueCutsceneView] 会話 / スキップ / ノイズの参照が不足しています。", this);
        }

        _noiseRestPositions = new Vector2[_noises?.Length ?? 0];
        for (int i = 0; i < _noiseRestPositions.Length; i++)
        {
            _noiseRestPositions[i] = _noises[i].anchoredPosition;
        }

        _dust?.Configure(70, new Vector2(3f, 12f), 0.7f);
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

        float t = Time.unscaledTime;

        // 赤い世界の間は、ときどき画面がブレる
        if (_error > 0.5f && t >= _nextBlip)
        {
            _nextBlip = t + UnityEngine.Random.Range(0.9f, 2.2f);
            DOTween.To(() => _glitchAmount, v => _glitchAmount = v, 0f, 0.18f).From(0.45f).SetTarget(this);
        }

        _background.localScale = Vector3.one * (1.03f + Mathf.Sin(t * 0.08f) * 0.015f);
        _stage.anchoredPosition = _glitchAmount > 0.01f
            ? new Vector2(UnityEngine.Random.Range(-1f, 1f) * 16f, UnityEngine.Random.Range(-1f, 1f) * 6f) * _glitchAmount
            : Vector2.zero;
        _errorBackground.color = new Color(1f, 1f, 1f, _error);
        if (_dust != null)
        {
            _dust.Error = _error;
        }

        if (_glitch != null)
        {
            _glitch.Intensity = _glitchAmount;
            _glitch.ErrorPalette = _error > 0.5f;
            _glitch.Scanlines = _error * 0.5f + _glitchAmount * 0.4f;
        }

        for (int i = 0; i < _noiseRestPositions.Length; i++)
        {
            float phase = t * 1.3f + i * 2.1f;
            _noises[i].anchoredPosition = _noiseRestPositions[i] + new Vector2(Mathf.Sin(phase * 0.6f) * 6f, Mathf.Sin(phase) * _noiseBobPixels);
        }
    }

    /// <summary>
    /// プロローグを最後まで再生する。スキップボタンで途中終了しても正常に完了扱いで返る。
    /// </summary>
    /// <param name="bgm">ピッチを揺らす BGM（無ければ null）。</param>
    /// <param name="token">キャンセル（シーン破棄など）。</param>
    /// <returns>再生が終わるまで待つ UniTask。</returns>
    public async UniTask PlayAsync(AudioSource bgm, CancellationToken token)
    {
        using CancellationTokenSource skip = CancellationTokenSource.CreateLinkedTokenSource(token);
        bool completed = false;
        // スキップは確認のポップアップを出してから（ポップアップの左上を 10 回タップで隠しメニュー）
        IDisposable skipSubscription = _skipButton.OnClickAsObservable().Subscribe(_ => ConfirmPopup.ShowSkip(() =>
        {
            // 確認している間に会話が終わっていたら何もしない
            if (!skip.IsCancellationRequested && !completed)
            {
                skip.Cancel();
            }
        }));
        float bgmPitch = bgm != null ? bgm.pitch : 1f;
        try
        {
            await PlaySequenceAsync(bgm, skip.Token);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            // スキップ
        }
        finally
        {
            completed = true;
            ConfirmPopup.Dismiss();
            skipSubscription.Dispose();
            DOTween.Kill(this);
            if (bgm != null)
            {
                bgm.pitch = bgmPitch;
            }

            // 途中で画面を離れた（隠しメニューへ移ったなど）ときは、もう部品が無い
            if (_dialogue != null)
            {
                _dialogue.Close();
            }

            if (_skipButton != null)
            {
                _skipButton.interactable = false;
            }
        }
    }

    private async UniTask PlaySequenceAsync(AudioSource bgm, CancellationToken token)
    {
        // 静かな夜の裏東京
        _error = 0f;
        _glitchAmount = 0f;
        _redFlash.color = new Color(1f, 0.1f, 0.15f, 0f);
        foreach (RectTransform noise in _noises)
        {
            noise.gameObject.SetActive(false);
        }

        _root.SetActive(true);
        _canvasGroup.alpha = 0f;
        _canvasGroup.DOFade(1f, 1.2f).SetTarget(this);
        _dialogue.SetGuideVisible(false);
        await Wait(1.2f, token);

        _dialogue.Open(null);
        await Say(TutorialSpeaker.Heroine, GuideExpression.Normal, "……静かな夜。いつもの曲でも、聴こう。", token);

        // 世界が赤く染まる
        await GlitchToRedAsync(bgm, token);
        await ShowNoisesAsync(token);
        await Say(TutorialSpeaker.Heroine, GuideExpression.Normal, "……なに、あれ。", token);
        await Say(TutorialSpeaker.Heroine, GuideExpression.Normal, "体が……動かない……。", token);

        // プレーヤーがレコとして起動する
        _dialogue.SetGuideName("？？？");
        await _dialogue.PlayGuideBootAsync(token);
        await Say(TutorialSpeaker.Guide, GuideExpression.Surprised, "——再生開始！ ねえ、聞こえる！？", token);
        await Say(TutorialSpeaker.Heroine, GuideExpression.Surprised, "……私のプレーヤーが、しゃべった。", token);
        _dialogue.SetGuideName("レコ");
        await Say(TutorialSpeaker.Guide, GuideExpression.Happy, "ボクは「レコ」。いつもキミの音楽を流してる、あのレコードプレーヤーだよ。", token);
        await Say(TutorialSpeaker.Guide, GuideExpression.Wink, "キミが毎日聴いてきた音楽が、ボクに声をくれたんだ。", token);
        await Say(TutorialSpeaker.Guide, GuideExpression.Serious,
            $"あれは{Cyan}「ノイズ」{End}。光に群がって、輝きを奪っていく敵なんだ。", token);

        // 世界観
        await Say(TutorialSpeaker.Guide, GuideExpression.Normal,
            $"ここは{Cyan}「裏東京」{End}。現実の裏側にある、もうひとつの街。", token);
        await Say(TutorialSpeaker.Guide, GuideExpression.Worried,
            $"皆を輝かせていた{Pink}アイドル{End}たちも、輝きすぎたせいでノイズに飲み込まれてしまった。", token);
        await Say(TutorialSpeaker.Guide, GuideExpression.Serious,
            $"でも、キミが現実で頑張った{Cyan}軌跡{End}は、ここでは{Cyan}「光」{End}になる。", token);
        await Say(TutorialSpeaker.Guide, GuideExpression.Normal,
            $"その光と{Pink}素敵な装い{End}をまとって、ボクの音楽でノイズを祓えるのは……キミだけなんだ。", token);
        await Say(TutorialSpeaker.Heroine, GuideExpression.Worried, "……面倒。でも、放っておけない。", token);
        await Say(TutorialSpeaker.Guide, GuideExpression.Wink, "決まりだね！ ボクを再生して、いくよ！", token);
        _dialogue.Close();
        await Wait(0.25f, token);
    }

    private async UniTask GlitchToRedAsync(AudioSource bgm, CancellationToken token)
    {
        if (_glitchSe != null)
        {
            AudioSource se = gameObject.AddComponent<AudioSource>();
            se.playOnAwake = false;
            se.spatialBlend = 0f;
            se.PlayOneShot(_glitchSe, GameAudioSettings.SeVolume.CurrentValue);
        }

        // 通常と赤を激しく行き来してから、赤に固定
        float duration = 0.6f;
        float start = Time.unscaledTime;
        while (Time.unscaledTime - start < duration)
        {
            float k = (Time.unscaledTime - start) / duration;
            _glitchAmount = Mathf.Sin(k * Mathf.PI) * 0.9f + 0.1f;
            _error = UnityEngine.Random.value < 0.25f + k * 0.6f ? 1f : 0f;
            await UniTask.Yield(PlayerLoopTiming.Update, token);
        }

        _error = 1f;
        _glitchAmount = 0f;
        _nextBlip = Time.unscaledTime + 1.2f;
        _redFlash.DOFade(0.55f, 0.06f).SetTarget(this).OnComplete(() => _redFlash.DOFade(0f, 0.7f).SetTarget(this));
        if (bgm != null)
        {
            bgm.DOPitch(_errorBgmPitch, 1.2f).SetTarget(this);
        }

        await Wait(0.8f, token);
    }

    private async UniTask ShowNoisesAsync(CancellationToken token)
    {
        foreach (RectTransform noise in _noises)
        {
            noise.gameObject.SetActive(true);
            noise.localScale = Vector3.zero;
            noise.DOScale(1f, 0.45f).SetEase(Ease.OutBack).SetTarget(this);
            DOTween.To(() => _glitchAmount, v => _glitchAmount = v, 0f, 0.2f).From(0.6f).SetTarget(this);
            await Wait(0.35f, token);
        }

        await Wait(0.5f, token);
    }

    private UniTask Say(TutorialSpeaker speaker, GuideExpression expression, string text, CancellationToken token)
    {
        return _dialogue.ShowLineAsync(TutorialDialogueLine.Create(speaker, expression, text), token);
    }

    private static UniTask Wait(float seconds, CancellationToken token)
    {
        return UniTask.Delay(TimeSpan.FromSeconds(seconds), DelayType.UnscaledDeltaTime, cancellationToken: token);
    }
}
