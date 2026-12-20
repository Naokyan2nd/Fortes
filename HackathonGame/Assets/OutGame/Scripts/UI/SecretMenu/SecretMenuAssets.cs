using TMPro;
using UnityEngine;

/// <summary>
/// 隠しメニューの画面（<see cref="SecretMenuView"/>）の見た目に使う絵とフォント。アウトゲームの画面と同じものを参照する。
/// Resources に置き、どのシーンからでも読み込めるようにする。
/// </summary>
[CreateAssetMenu(menuName = "OutGame/Secret Menu Assets", fileName = "SecretMenuAssets")]
public sealed class SecretMenuAssets : ScriptableObject
{
    public const string ResourcePath = "SecretMenuAssets";

    [SerializeField]
    private TMP_FontAsset _font;

    [SerializeField]
    [Tooltip("白い角丸枠のカード（9 スライス）。")]
    private Sprite _card;

    [SerializeField]
    [Tooltip("紺の平行四辺形ボタン（9 スライス）。")]
    private Sprite _button;

    [SerializeField]
    private Sprite _closeButton;

    [SerializeField]
    [Tooltip("左上の戻るボタン（ノイズ図鑑などと同じ）。")]
    private Sprite _backButton;

    public TMP_FontAsset Font => _font;
    public Sprite Card => _card;
    public Sprite Button => _button;
    public Sprite CloseButton => _closeButton;
    public Sprite BackButton => _backButton;
}
