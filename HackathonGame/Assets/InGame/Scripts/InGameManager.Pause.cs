using System.Threading;
using Cysharp.Threading.Tasks;
using R3;

/// <summary>
/// ポーズメニュー連携。QTE はオーディオ DSP 時刻に同期しているため、
/// 時間を止めても安全なコマンド選択待ちの間だけポーズを許可する。
/// </summary>
public sealed partial class InGameManager
{
    private readonly ReactiveProperty<bool> _canOpenPauseMenu = new ReactiveProperty<bool>(false);
    private bool _inputBlockedBeforePause;

    /// <summary>ポーズメニューを開ける状態か（コマンド選択待ち中のみ true）。</summary>
    public ReadOnlyReactiveProperty<bool> CanOpenPauseMenu => _canOpenPauseMenu;

    /// <summary>
    /// ポーズから「バトルをやめる」で抜けてよいか。
    /// 初回チュートリアルは完了フラグ前提の導線があるため離脱させない。
    /// </summary>
    public bool CanQuitBattleFromPause => !_tutorialRun || BattleTutorialProgress.IsCompleted;

    /// <summary>ポーズ開始時にバトル入力を止める（タップでのコマンド解除なども含む）。</summary>
    public void EnterPause()
    {
        _inputBlockedBeforePause = _battleInputBlocked;
        SetBattleInputBlocked(true);
    }

    /// <summary>ポーズ解除時にポーズ前の入力ブロック状態へ戻す。</summary>
    public void ExitPause()
    {
        SetBattleInputBlocked(_inputBlockedBeforePause);
    }

    /// <summary>
    /// コマンド選択を、ポーズ可能フラグを立てた状態で実行する。
    /// </summary>
    /// <param name="token">破棄時キャンセル。</param>
    /// <returns>選択されたスキル枠とターゲット枠。</returns>
    private async UniTask<(int skillSlot, int targetSlot)> RunCommandSelectionPausableAsync(CancellationToken token)
    {
        _canOpenPauseMenu.Value = true;
        try
        {
            return await RunCommandAndTargetSelectionAsync(token);
        }
        finally
        {
            // キャンセル時は破棄中（OnDestroy で Dispose 済みの可能性）なので触らない。
            if (!token.IsCancellationRequested)
            {
                _canOpenPauseMenu.Value = false;
            }
        }
    }
}
