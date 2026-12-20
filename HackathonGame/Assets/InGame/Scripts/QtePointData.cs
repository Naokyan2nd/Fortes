using System;
using UnityEngine;

/// <summary>QTE ノーツの種類（すべて指 1 本で操作する）。</summary>
public enum QteNoteKind
{
    /// <summary>タップ（HoldDurationSeconds &gt; 0 なら押し続けるロングノーツ）。</summary>
    Tap,

    /// <summary>判定ラインで押して、そのまま払う（方向は問わない）。</summary>
    Flick,

    /// <summary>押し続けて、終端で離さずに払う。</summary>
    HoldFlick,

    /// <summary>押し続けたまま、表示される矢印の向きへ順に払う（技術ノーツ）。</summary>
    Technical,
}

/// <summary>払う向き。</summary>
public enum QteSwipeDirection
{
    Up,
    Down,
    Left,
    Right,
}

/// <summary>
/// 1ヒット分の Taiko QTE タイミング（ジングル開始から判定ライン中央到達までの秒数）。
/// </summary>
[Serializable]
public sealed class QtePointData
{
    [SerializeField]
    [Tooltip("ジングル clip 先頭（t=0）から音符が判定ライン中央に到達する秒数（MIDI 秒）。")]
    private float _timingInSeconds;

    [SerializeField]
    [Min(0f)]
    [Tooltip("ロングノーツの長さ（秒）。0 なら通常のタップノーツ。押した後この秒数だけ押し続けると成功。")]
    private float _holdDurationSeconds;

    [SerializeField]
    [Range(0, 1)]
    [Tooltip("レーン（0 = 上、1 = 下）。どれかのノーツが 1 なら 2 レーン表示になり、二本指で操作する。")]
    private int _lane;

    [SerializeField]
    [Tooltip("ノーツの種類。HoldFlick / Technical は HoldDurationSeconds が押し続ける長さ（Technical は矢印を払い切る制限時間）。")]
    private QteNoteKind _kind;

    [SerializeField]
    [Tooltip("Technical のみ：押したまま順に払う向き。")]
    private QteSwipeDirection[] _swipeDirections;

    /// <summary>
    /// ジングル再生開始から判定ライン中央到達までの秒数。
    /// </summary>
    public float TimingInSeconds => _timingInSeconds;

    /// <summary>ロングノーツの長さ（秒）。0 以下ならタップノーツ。</summary>
    public float HoldDurationSeconds => _holdDurationSeconds;

    public bool IsHold => _holdDurationSeconds > 0f;

    public int Lane => Mathf.Clamp(_lane, 0, 1);

    public QteNoteKind Kind => _kind;

    /// <summary>Technical で払う向きの並び（無ければ空）。</summary>
    public QteSwipeDirection[] SwipeDirections => _swipeDirections ?? Array.Empty<QteSwipeDirection>();

    /// <summary>押し続けるノーツか（ロング / ホールド払い / 技術）。</summary>
    public bool IsHeldKind => _kind == QteNoteKind.HoldFlick || _kind == QteNoteKind.Technical || _holdDurationSeconds > 0f;
}
