using System;
using UnityEngine;

/// <summary>チュートリアル会話の話し手。</summary>
public enum TutorialSpeaker
{
    /// <summary>案内役のレコードプレーヤー（レコ）。</summary>
    Guide,

    /// <summary>主人公。</summary>
    Heroine,
}

/// <summary>案内役スマホの画面に出す表情。</summary>
public enum GuideExpression
{
    Normal,
    Happy,
    Surprised,
    Worried,
    Serious,
    Wink,
}

/// <summary>
/// チュートリアル会話の 1 行（話し手・案内役の表情・台詞）。
/// </summary>
[Serializable]
public sealed class TutorialDialogueLine
{
    [SerializeField]
    private TutorialSpeaker _speaker;

    [SerializeField]
    [Tooltip("案内役の表情（主人公の台詞中も、案内役の画面はこの表情になる）。")]
    private GuideExpression _expression;

    [SerializeField]
    [TextArea(2, 4)]
    private string _text;

    [SerializeField]
    [Tooltip("この台詞で上に出す説明図（1 枚に 1 つの要素）。無ければ説明図を隠す。")]
    private Sprite _illustration;

    public TutorialSpeaker Speaker => _speaker;

    public GuideExpression Expression => _expression;

    public string Text => _text;

    public Sprite Illustration => _illustration;

    /// <summary>
    /// 実行時に台詞を作る（リトライ確認など、アセットを持たない会話用）。
    /// </summary>
    /// <param name="speaker">話し手。</param>
    /// <param name="expression">案内役の表情。</param>
    /// <param name="text">台詞。</param>
    /// <returns>台詞 1 行。</returns>
    public static TutorialDialogueLine Create(TutorialSpeaker speaker, GuideExpression expression, string text)
    {
        return new TutorialDialogueLine
        {
            _speaker = speaker,
            _expression = expression,
            _text = text,
        };
    }
}
