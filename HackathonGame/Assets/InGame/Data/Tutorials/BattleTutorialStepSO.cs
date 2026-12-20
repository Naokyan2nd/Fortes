using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;

/// <summary>
/// バトルチュートリアル1ステップ分の表示内容。
/// </summary>
[CreateAssetMenu(fileName = "BattleTutorialStep", menuName = "InGame/Battle Tutorial Step")]
public sealed class BattleTutorialStepSO : ScriptableObject
{
    [SerializeField]
    private string _stepId;

    [SerializeField]
    private WaveTutorialMoment _moment;

    [SerializeField]
    private string _title;

    [SerializeField]
    [TextArea(4, 12)]
    private string _body;

    [Header("Media")]
    [SerializeField]
    private BattleTutorialIllustrationKind _illustrationKind = BattleTutorialIllustrationKind.Illustration;

    [SerializeField]
    private VideoClip _loopVideo;

    [Header("Dialogue")]
    [Tooltip("会話形式の説明（案内役スマホと主人公の掛け合い）。空なら従来のポップアップで Title / Body を出す。")]
    [SerializeField]
    private TutorialDialogueLine[] _dialogue;

    public string StepId => _stepId;

    public WaveTutorialMoment Moment => _moment;

    public string Title => _title;

    public string Body => _body;

    public BattleTutorialIllustrationKind IllustrationKind => _illustrationKind;

    public VideoClip LoopVideo => _loopVideo;

    public IReadOnlyList<TutorialDialogueLine> Dialogue => _dialogue ?? Array.Empty<TutorialDialogueLine>();

    public bool HasDialogue => _dialogue != null && _dialogue.Length > 0;

    public bool UsesIllustration => _illustrationKind == BattleTutorialIllustrationKind.Illustration;

    public bool UsesVideo => _illustrationKind == BattleTutorialIllustrationKind.Video;

    /// <summary>実行時に表示するだけのステップ（リトライ確認など）を作る。</summary>
    public static BattleTutorialStepSO CreateRuntime(string stepId, string title, string body)
    {
        var step = CreateInstance<BattleTutorialStepSO>();
        step._stepId = stepId;
        step._title = title;
        step._body = body;
        step._illustrationKind = BattleTutorialIllustrationKind.None;
        return step;
    }
}
