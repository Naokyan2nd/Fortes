using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using R3;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 初回の Home で、主人公とレコの会話でゲームの仕組み（歩いた距離 → ノイズ発見 → バトル）と
/// 初回プレゼントの距離を説明する。紹介ポップアップと初回の「今日の距離」ポップアップの代わり。
/// 台詞はチュートリアルと同じ <see cref="TutorialDialogueView"/> で表示する。
/// </summary>
public sealed class HomeIntroDialogueView : MonoBehaviour
{
    private const string Pink = "<color=#FF6BEA>";
    private const string Cyan = "<color=#5FE6E6>";
    private const string End = "</color>";

    [SerializeField]
    private TutorialDialogueView _dialogue;

    [SerializeField]
    private Button _skipButton;

    private void Awake()
    {
        if (_dialogue == null)
        {
            Debug.LogError("[HomeIntroDialogueView] TutorialDialogueView の参照がありません。", this);
        }

        if (_skipButton != null)
        {
            _skipButton.gameObject.SetActive(false);
        }
    }

    /// <summary>
    /// 会話を最後まで（またはスキップされるまで）再生する。
    /// </summary>
    /// <param name="givenMeters">初回プレゼントの距離（m）。</param>
    /// <param name="metersPerNoise">ノイズ 1 体を見つけるのに必要な距離（m）。</param>
    /// <param name="token">キャンセル。</param>
    /// <returns>会話が終わるまで待つ UniTask。</returns>
    public async UniTask PlayAsync(float givenMeters, float metersPerNoise, CancellationToken token)
    {
        if (_dialogue == null)
        {
            return;
        }

        using CancellationTokenSource skip = CancellationTokenSource.CreateLinkedTokenSource(token);
        bool completed = false;
        IDisposable skipSubscription = null;
        if (_skipButton != null)
        {
            _skipButton.gameObject.SetActive(true);
            _skipButton.interactable = true;
            // スキップは確認のポップアップを出してから（ポップアップの左上を 10 回タップで隠しメニュー）
            skipSubscription = _skipButton.OnClickAsObservable().Subscribe(_ => ConfirmPopup.ShowSkip(() =>
            {
                // 確認している間に会話が終わっていたら何もしない
                if (!skip.IsCancellationRequested && !completed)
                {
                    skip.Cancel();
                }
            }));
        }

        try
        {
            await PlaySequenceAsync(givenMeters, metersPerNoise, skip.Token);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            // スキップ
        }
        finally
        {
            completed = true;
            ConfirmPopup.Dismiss();
            skipSubscription?.Dispose();
            _dialogue.Close();
            if (_skipButton != null)
            {
                _skipButton.gameObject.SetActive(false);
            }
        }
    }

    private async UniTask PlaySequenceAsync(float givenMeters, float metersPerNoise, CancellationToken token)
    {
        string given = $"{Mathf.RoundToInt(givenMeters):N0}";
        string perNoise = $"{Mathf.RoundToInt(metersPerNoise):N0}";
        int noiseCount = metersPerNoise > 0f ? Mathf.FloorToInt(givenMeters / metersPerNoise) : 0;

        _dialogue.SetGuideName("レコ");
        _dialogue.SetGuideVisible(true);
        _dialogue.Open(null);

        await Say(TutorialSpeaker.Guide, GuideExpression.Happy, "おかえり！ ここがボクたちの拠点だよ。", token);
        await Say(TutorialSpeaker.Heroine, GuideExpression.Normal, "……で、ノイズはどうやって探すの。", token);

        // 仕組み：歩いた距離 → 光 → ノイズ発見
        await Say(TutorialSpeaker.Guide, GuideExpression.Serious,
            $"カギは、キミが{Cyan}現実で歩いた距離{End}。歩いた軌跡が、裏東京では{Cyan}「光」{End}になるんだ。", token);
        await Say(TutorialSpeaker.Guide, GuideExpression.Normal,
            $"光が{Cyan}{perNoise}メートル{End}分たまるごとに、隠れている{Pink}ノイズ{End}を1体見つけ出せるよ。", token);
        await Say(TutorialSpeaker.Guide, GuideExpression.Normal,
            "スマホを持って歩いた距離はボクが記録して、毎日決まった時間にまとめて、ここへ光として届けるね。", token);
        await Say(TutorialSpeaker.Heroine, GuideExpression.Worried, "……つまり、毎日歩かないと戦えない。", token);
        await Say(TutorialSpeaker.Guide, GuideExpression.Wink, "そういうこと！ たくさん歩いた日は、そのぶんたくさん戦えるよ。", token);

        // 初回プレゼント（今日の距離ポップアップの代わり）
        await Say(TutorialSpeaker.Guide, GuideExpression.Happy,
            $"でも今日は初日だから……ボクから{Cyan}{given}メートル{End}分の光をプレゼント！", token);
        if (noiseCount > 0)
        {
            await Say(TutorialSpeaker.Guide, GuideExpression.Happy,
                $"これで{Pink}ノイズ{noiseCount}体{End}ぶん。見つけたノイズの数は、{Cyan}「バトル」ボタンの横{End}に出てるよ。", token);
        }

        await Say(TutorialSpeaker.Heroine, GuideExpression.Surprised, "……そんなに歩いた覚え、ないけど。", token);
        await Say(TutorialSpeaker.Guide, GuideExpression.Wink, "初回サービスだよ。明日からは、キミの足で稼いでね。", token);

        // バトルへの流れ
        await Say(TutorialSpeaker.Guide, GuideExpression.Normal,
            $"{Pink}「バトル」{End}を押すと、光を使って周りをスキャンして、見つけたノイズと戦えるんだ。", token);
        await Say(TutorialSpeaker.Guide, GuideExpression.Serious,
            "ノイズを1体浄化するたびに、光をそのぶん使う。光が尽きたら、また歩いて集めよう。", token);
        await Say(TutorialSpeaker.Heroine, GuideExpression.Normal, "……わかった。歩いて、見つけて、祓う。", token);
        await Say(TutorialSpeaker.Guide, GuideExpression.Happy, "その調子！ さっそく行ってみよう！", token);

        _dialogue.Close();
        await UniTask.Delay(TimeSpan.FromSeconds(0.25f), DelayType.UnscaledDeltaTime, cancellationToken: token);
    }

    private UniTask Say(TutorialSpeaker speaker, GuideExpression expression, string text, CancellationToken token)
    {
        return _dialogue.ShowLineAsync(TutorialDialogueLine.Create(speaker, expression, text), token);
    }
}
