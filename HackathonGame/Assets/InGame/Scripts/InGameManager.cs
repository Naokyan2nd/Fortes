using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using R3;
using UnityEngine;

/// <summary>
/// インゲームバトル全体のステートマシンとオーケストレーション。
/// </summary>
public sealed partial class InGameManager : MonoBehaviour
{
    private const int EnemySlotCount = 3;

    [SerializeField]
    private BattleSettingsSO _battleSettings;

    [SerializeField]
    private StageConfigSO _fallbackStage;

    [SerializeField]
    [Tooltip("Normal / Rare / SuperRare など StageId で参照する全ステージ。")]
    private StageConfigSO[] _battleStages;

    [SerializeField]
    private SkillDataSO[] _skillSlots;

    [SerializeField]
    private Transform[] _enemySpawnPoints;

    [SerializeField]
    private TargetSelectView _targetSelectView;

    [SerializeField]
    private BattleCameraController _battleCamera;

    [SerializeField]
    private CommandPanelView _commandPanelView;

    [SerializeField]
    private HudView _hudView;

    [SerializeField]
    private WavePanelView _wavePanelView;

    [SerializeField]
    private PlayerView _playerView;

    [SerializeField]
    private ResultView _resultView;

    [SerializeField]
    private QtePresenter _qtePresenter;

    [SerializeField]
    private BattleHudSlideView _battleHudSlide;

    [SerializeField]
    private float _bgmFadeSeconds = 0.4f;

    [SerializeField]
    [Range(0f, 1f)]
    [Tooltip("QTE中のBGM音量。フェード前の音量に対する倍率（0.5で半分、1で変化なし）。")]
    private float _bgmVolumeDuringQte = 0.5f;

    [Header("Result Presentation")]
    [SerializeField]
    private float _resultBgmFadeSeconds = 0.9f;

    [SerializeField]
    [Tooltip("BGMフェード開始後、リザルト SE を鳴らすまでの待ち（秒）。0 で即時。")]
    private float _resultSeDelayAfterFadeStart = 0.15f;

    [SerializeField]
    private InGameLogManager _log;

    [SerializeField]
    private CombatFloatingTextPresenter _floatingText;

    [SerializeField]
    private CameraGlitchManager _cameraGlitchManager;

    [SerializeField]
    private WaveTransitionPresenter _waveTransition;

    [Header("Tutorial")]
    [SerializeField]
    private BattleTutorialPresenter _battleTutorial;

    [SerializeField]
    [Tooltip("InGameTutorial シーンでは true。BattleStageSession を無視し Fallback Stage のみ使用。")]
    private bool _tutorialRun;

    private bool _tutorialAttackFocusPending;
    private bool _tutorialAttackOnlyActive;
    /// <summary>チュートリアルでスポットライトを当て、唯一選択可能にするスキル枠。</summary>
    private int _tutorialFocusSlot = CommandPanelView.AttackSlotIndex;
    private bool _allTargetSkillReadyTutorialShown;
    private bool _secondRoundTutorialShown;
    /// <summary>狂暴化の紹介はバトル中 1 回だけ（スタックごとに出さない）。</summary>
    private bool _enrageTutorialShown;
    private bool _tutorialCapPlayerDamageUntilEnrageGuide;

    [Header("Command Input")]
    [SerializeField]
    [Tooltip("TwoStep: 攻撃は選択→確定→ターゲット操作。QuickConfirm: 攻撃ボタン1回で最左の生存敵へ即確定。")]
    private AttackCommandInputMode _attackCommandInputMode = AttackCommandInputMode.TwoStep;

    [Header("Enemy Batch Attack")]
    [SerializeField]
    private bool _useEnemyBatchAttack = true;

    [SerializeField]
    private float _enemyBatchHopStaggerSeconds = 0.05f;

    [SerializeField]
    [Min(0f)]
    [Tooltip("まとめ攻撃の被ダメージを1体ずつ表示する間隔（秒）。")]
    private float _enemyBatchDamageStaggerSeconds = 0.12f;

    [SerializeField]
    [Tooltip("まとめ攻撃のダメージ数字を重ならないようずらす量（ワールド座標 / 1体ごと）。")]
    private Vector2 _enemyBatchDamageTextStep = new Vector2(0.45f, 0.25f);

    [Header("Enemy Enrage")]
    [SerializeField]
    [Tooltip("ラウンド3,5,7…（3以上の奇数）開始時に加算する火力倍率（最大3段まで）。")]
    private float _enrageMultiplierStep = 0.2f;

    [SerializeField]
    [Min(1)]
    private int _maxEnrageBuffStacks = 3;

    [SerializeField]
    private CombatHitStopPresenter _hitStop;

    private PlayerModel _player;
    private readonly EnemyModel[] _enemySlots = new EnemyModel[EnemySlotCount];
    private readonly EnemyView[] _spawnedEnemyViews = new EnemyView[EnemySlotCount];
    private readonly IDisposable[] _enemyDeathSubscriptions = new IDisposable[EnemySlotCount];
    private readonly Queue<ActionUnit> _actionQueue = new Queue<ActionUnit>();
    private int _waveIndex;
    private bool _battleEnded;
    private bool _pendingWaveAdvance;
    private bool _waveEnemiesReadyFromTransition;
    private bool _battleInputBlocked;
    private int _lastTargetSlot = -1;
    private int[] _skillCooldownRemaining;
    private int[] _skillChargeProgress;
    private bool _deferEnemyRemoval;
    private readonly List<int> _pendingEnemyRemovalSlots = new List<int>();
    private StageConfigSO _activeStage;
    private int _currentRoundCount;
    private float _enrageMultiplier = 1f;
    private int _enrageBuffStackCount;
    private bool _hasPlayedBeforeFirstQteTutorial;
    private bool _enrageAppliedLastRoundStart;

    private int WaveCount => _activeStage != null ? _activeStage.WaveCount : 0;

    private readonly struct ActionUnit
    {
        public readonly bool IsPlayer;
        public readonly int EnemySlot;

        private ActionUnit(bool isPlayer, int enemySlot)
        {
            IsPlayer = isPlayer;
            EnemySlot = enemySlot;
        }

        public static ActionUnit ForPlayer()
        {
            return new ActionUnit(true, -1);
        }

        public static ActionUnit ForEnemy(int slot)
        {
            return new ActionUnit(false, slot);
        }
    }

    private StageConfigSO ResolveActiveStage(out string noiseChildName, out string requestedStageId)
    {
        noiseChildName = null;
        requestedStageId = null;
        if (_tutorialRun)
        {
            requestedStageId = TutorialStageIds.TutorialStage;
            return _fallbackStage;
        }

        if (BattleStageSession.TryConsume(out string stageId))
        {
            requestedStageId = stageId;
            noiseChildName = BattleStageSession.ConsumePendingNoiseChildName();
            StageConfigSO resolved = FindStageConfigById(stageId);
            if (resolved != null)
            {
                return resolved;
            }

            Debug.LogWarning(
                $"[InGameManager] 未登録のステージ ID '{stageId}'。Fallback Stage を使用します。",
                this);
        }

        return _fallbackStage;
    }

    private StageConfigSO FindStageConfigById(string stageId)
    {
        if (string.IsNullOrEmpty(stageId))
        {
            return null;
        }

        if (_battleStages != null)
        {
            for (int i = 0; i < _battleStages.Length; i++)
            {
                StageConfigSO stage = _battleStages[i];
                if (stage != null && stage.StageId == stageId)
                {
                    return stage;
                }
            }
        }

        if (_fallbackStage != null && _fallbackStage.StageId == stageId)
        {
            return _fallbackStage;
        }

        return null;
    }

    private void Awake()
    {
        _activeStage = ResolveActiveStage(out string noiseChildName, out string requestedStageId);
        if (_activeStage != null)
        {
            if (string.IsNullOrEmpty(noiseChildName))
            {
                noiseChildName = BattleStageSession.CommittedBattleNoiseChildName;
            }

            string playedStageId = !string.IsNullOrEmpty(requestedStageId)
                ? requestedStageId
                : _activeStage.StageId;
            BattleStageSession.RecordPlayedBattle(playedStageId, noiseChildName);
        }

        if (_battleSettings == null)
        {
            Debug.LogError("[InGameManager] BattleSettingsSO が未設定です。", this);
        }

        if (_activeStage == null || WaveCount == 0)
        {
            Debug.LogError("[InGameManager] Stage が未設定です（Fallback Stage を Inspector に指定してください）。", this);
        }

        if (_skillSlots == null || _skillSlots.Length < 2 || _skillSlots.Length > 3)
        {
            Debug.LogError("[InGameManager] スキルは2〜3枠（攻撃・回復・残響）で指定してください。", this);
        }

        if (_enemySpawnPoints == null || _enemySpawnPoints.Length != EnemySlotCount)
        {
            Debug.LogError("[InGameManager] 敵スポーン点が未設定、または数が一致しません（3箇所）。", this);
        }

        ValidateWaveEnemyViewPrefabs();

        if (_playerView == null)
        {
            _playerView = FindFirstObjectByType<PlayerView>();
        }

        if (_targetSelectView == null || _commandPanelView == null || _hudView == null || _playerView == null || _resultView == null || _qtePresenter == null)
        {
            Debug.LogError("[InGameManager] View / Presenter 参照が不足しています。", this);
        }

        if (_cameraGlitchManager == null)
        {
            _cameraGlitchManager = FindFirstObjectByType<CameraGlitchManager>();
        }

        if (_waveTransition == null)
        {
            _waveTransition = FindFirstObjectByType<WaveTransitionPresenter>();
        }

        if (_battleTutorial == null)
        {
            _battleTutorial = FindFirstObjectByType<BattleTutorialPresenter>();
        }

        if (_battleTutorial == null && _tutorialRun)
        {
            var presenterGo = new GameObject("BattleTutorialPresenter");
            presenterGo.transform.SetParent(transform.parent != null ? transform.parent : transform);
            _battleTutorial = presenterGo.AddComponent<BattleTutorialPresenter>();
        }
    }

    private void ValidateWaveEnemyViewPrefabs()
    {
        if (_activeStage == null || _activeStage.Waves == null)
        {
            return;
        }

        IReadOnlyList<WaveConfigSO> waves = _activeStage.Waves;
        for (int w = 0; w < waves.Count; w++)
        {
            WaveConfigSO wave = waves[w];
            if (wave == null || wave.Enemies == null)
            {
                continue;
            }

            for (int e = 0; e < wave.Enemies.Length; e++)
            {
                EnemyDataSO enemyData = wave.Enemies[e];
                if (enemyData == null || enemyData.ViewPrefab != null)
                {
                    continue;
                }

                Debug.LogError(
                    $"[InGameManager] Wave[{w}] Enemies[{e}] ({enemyData.name}) の ViewPrefab が未設定です。",
                    this);
            }
        }
    }

    private void OnDestroy()
    {
        if (_tutorialAttackOnlyActive || _tutorialAttackFocusPending)
        {
            _battleTutorial?.HideAttackCommandFocus();
            _commandPanelView?.SetAttackArrowVisible(false);
        }

        _canOpenPauseMenu.Dispose();
        DespawnAllEnemyInstances();
        ClearEnemySlots();
        if (_player != null)
        {
            _player.Dispose();
            _player = null;
        }
    }

    private void Start()
    {
        CancellationToken token = this.GetCancellationTokenOnDestroy();
        RunBattleRoutine(token).Forget();
    }

    /// <summary>
    /// バトルメインループ。
    /// </summary>
    /// <param name="token">破棄時キャンセル。</param>
    /// <returns>完了までのUniTask。</returns>
    private async UniTaskVoid RunBattleRoutine(CancellationToken token)
    {
        try
        {
            _log?.LogState("RunBattleRoutine", "開始");
            await InitializeBattleAsync(token);
            if (ShouldDelayInitialBgmForTutorialOpening())
            {
                await _battleTutorial.PlayOpeningWarningAsync(token);
                TryStartInitialBgm();
            }

            while (!_battleEnded)
            {
                if (!_waveEnemiesReadyFromTransition)
                {
                    await WaveStartAsync(token);
                }
                else
                {
                    _waveEnemiesReadyFromTransition = false;
                }

                if (_battleEnded)
                {
                    break;
                }

                await RunRoundLoopAsync(token);
                if (_battleEnded)
                {
                    break;
                }

                if (_pendingWaveAdvance)
                {
                    if (_waveTransition != null)
                    {
                        await _waveTransition.PlayTransitionAsync(_waveIndex, token);
                    }
                    else
                    {
                        SetBattleInputBlocked(true);
                        FlushPendingEnemyRemovalsForTransition();
                        SpawnWaveEnemiesForTransition();
                        await WaveStartPostSpawnAsync(playWaveStartSe: true, token);
                        MarkWaveReadyFromTransition();
                        SetBattleInputBlocked(false);
                    }

                    _pendingWaveAdvance = false;
                }
            }

            _log?.LogState("RunBattleRoutine", "終了");
        }
        catch (OperationCanceledException)
        {
            // 破棄時の正常キャンセル
        }
        catch (Exception ex)
        {
            Debug.LogException(ex, this);
            SetBattleInputBlocked(false);
        }
    }

    private async UniTask InitializeBattleAsync(CancellationToken token)
    {
        _log?.LogState("InitializeBattle", "開始");
        if (ShouldDelayInitialBgmForTutorialOpening())
        {
            TryStopInitialBgm();
        }

        if (_resultView == null)
        {
            Debug.LogError("[InGameManager] ResultView が未設定です。", this);
            return;
        }

        _resultView.Hide();
        BattleResultSession.ClearPending();
        PlayerCombatStats playerStats = PlayerCombatStatsResolver.ResolveCurrent();
        _player = new PlayerModel(
            playerStats.MaxHp,
            _battleSettings.PlayerSpeed);
        if (_hudView == null)
        {
            Debug.LogError("[InGameManager] HudView が未設定です。", this);
            return;
        }

        _hudView.Bind(_player);
        _waveIndex = 0;
        _battleEnded = false;
        _pendingWaveAdvance = false;
        _waveEnemiesReadyFromTransition = false;
        _battleInputBlocked = false;
        _tutorialAttackFocusPending = _tutorialRun && IsActiveTutorialStage();
        _tutorialAttackOnlyActive = false;
        _tutorialFocusSlot = CommandPanelView.AttackSlotIndex;
        _allTargetSkillReadyTutorialShown = false;
        _secondRoundTutorialShown = false;
        _enrageTutorialShown = false;
        _tutorialCapPlayerDamageUntilEnrageGuide = IsActiveTutorialStage();
        _hasPlayedBeforeFirstQteTutorial = false;
        ResetSkillQteVariantHistories();
        ResetSkillCooldowns();
        if (_waveTransition != null)
        {
            SetBattleInputBlocked(true);
            _wavePanelView?.SetVisible(false);
        }

        await UniTask.Yield(token);
        if (!ShouldDelayInitialBgmForTutorialOpening())
        {
            TryStartInitialBgm();
        }

        _log?.LogState("InitializeBattle", "完了");
    }

    private bool ShouldDelayInitialBgmForTutorialOpening()
    {
        return _tutorialRun && IsActiveTutorialStage() && _battleTutorial != null;
    }

    private static void TryStartInitialBgm()
    {
        SoundManager soundManager = SoundManager.EnsureInstance();
        if (soundManager == null)
        {
            return;
        }

        soundManager.EnsureInitialBgmPlaying();
    }

    private static void TryStopInitialBgm()
    {
        SoundManager soundManager = SoundManager.EnsureInstance();
        if (soundManager == null)
        {
            return;
        }

        soundManager.StopInitialBgmImmediate();
    }

    private void ResetSkillCooldowns()
    {
        _skillCooldownRemaining = new int[_skillSlots != null ? _skillSlots.Length : 0];
        _skillChargeProgress = new int[_skillCooldownRemaining.Length];
    }

    private int GetSkillChargeRequired(int slotIndex)
    {
        return _skillSlots != null && slotIndex >= 0 && slotIndex < _skillSlots.Length && _skillSlots[slotIndex] != null
            ? _skillSlots[slotIndex].ChargeActionsRequired
            : 0;
    }

    private int GetSkillChargeProgress(int slotIndex)
    {
        return _skillChargeProgress != null && slotIndex >= 0 && slotIndex < _skillChargeProgress.Length
            ? _skillChargeProgress[slotIndex]
            : 0;
    }

    /// <summary>チャージ不足またはクールダウン中で、まだ使えないスキル枠か。</summary>
    private bool IsSkillSlotRecharging(int slotIndex)
    {
        return IsSkillSlotOnCooldown(slotIndex)
            || GetSkillChargeProgress(slotIndex) < GetSkillChargeRequired(slotIndex);
    }

    private bool IsSkillSlotOnCooldown(int slotIndex)
    {
        return _skillCooldownRemaining != null
            && slotIndex >= 0
            && slotIndex < _skillCooldownRemaining.Length
            && _skillCooldownRemaining[slotIndex] > 0;
    }

    /// <summary>プレイヤーがスキルを使うたびに他スロットの残りターンを減らし、使ったスロットにクールダウンを設定する。</summary>
    private void AdvanceSkillCooldowns(int usedSlot)
    {
        if (_skillCooldownRemaining == null)
        {
            return;
        }

        for (int i = 0; i < _skillCooldownRemaining.Length; i++)
        {
            if (_skillCooldownRemaining[i] > 0)
            {
                _skillCooldownRemaining[i]--;
            }
        }

        if (usedSlot >= 0 && usedSlot < _skillCooldownRemaining.Length && _skillSlots[usedSlot] != null)
        {
            _skillCooldownRemaining[usedSlot] = _skillSlots[usedSlot].CooldownTurns;
        }

        // チャージ式スキル（残響）: 攻撃・回復など他スキルを使うたびにたまり、自分を使うとリセット。
        bool usedChargeSkill = GetSkillChargeRequired(usedSlot) > 0;
        for (int i = 0; _skillChargeProgress != null && i < _skillChargeProgress.Length; i++)
        {
            int required = GetSkillChargeRequired(i);
            if (required <= 0)
            {
                continue;
            }

            if (i == usedSlot)
            {
                _skillChargeProgress[i] = 0;
            }
            else if (!usedChargeSkill)
            {
                _skillChargeProgress[i] = Mathf.Min(required, _skillChargeProgress[i] + 1);
            }
        }
    }

    private void ResetSkillQteVariantHistories()
    {
        if (_skillSlots == null)
        {
            return;
        }

        for (int i = 0; i < _skillSlots.Length; i++)
        {
            _skillSlots[i]?.ResetQteVariantHistory();
        }
    }

    private async UniTask WaveStartAsync(CancellationToken token)
    {
        if (_waveIndex < 0 || _waveIndex >= WaveCount)
        {
            Debug.LogError("[InGameManager] WaveIndex が範囲外です。", this);
            _battleEnded = true;
            return;
        }

        WaveConfigSO wave = _activeStage.GetWave(_waveIndex);
        if (wave == null || wave.Enemies == null)
        {
            Debug.LogError("[InGameManager] WaveConfig が不正です。", this);
            return;
        }

        string stageId = _activeStage.StageId ?? "?";
        _log?.Log(InGameLogCategory.Wave, $"WaveStart stageId={stageId} waveIndex={_waveIndex}");
        if (_waveIndex == 0 && _waveTransition != null)
        {
            await _waveTransition.PlayBattleStartAsync(_waveIndex, token);
            return;
        }

        SpawnWaveEnemiesForTransition();
        await WaveStartPostSpawnAsync(playWaveStartSe: true, token);
    }

    /// <summary>ウェーブ遷移のグリッチピーク中に次ウェーブ敵を生成する。</summary>
    public void SpawnWaveEnemiesForTransition()
    {
        if (_waveIndex < 0 || _waveIndex >= WaveCount)
        {
            Debug.LogError("[InGameManager] WaveIndex が範囲外です。", this);
            _battleEnded = true;
            return;
        }

        WaveConfigSO wave = _activeStage.GetWave(_waveIndex);
        if (wave == null || wave.Enemies == null)
        {
            Debug.LogError("[InGameManager] WaveConfig が不正です。", this);
            return;
        }

        ResetEnrageForNewWave();
        DespawnAllEnemyInstances();
        ClearEnemySlots();

        for (int i = 0; i < wave.Enemies.Length && i < EnemySlotCount; i++)
        {
            EnemyDataSO enemyData = wave.Enemies[i];
            if (enemyData == null)
            {
                continue;
            }

            if (_enemySpawnPoints[i] == null)
            {
                Debug.LogError($"[InGameManager] スポーン点 index {i} が null です。", this);
                continue;
            }

            EnemyView prefab = enemyData.ViewPrefab;
            if (prefab == null)
            {
                Debug.LogError(
                    $"[InGameManager] EnemyDataSO '{enemyData.name}' (enemyId={enemyData.EnemyId}) の ViewPrefab が未設定です。",
                    this);
                continue;
            }

            EnemyModel model = new EnemyModel(i, enemyData);
            _enemySlots[i] = model;
            RecordNoiseBookEncounter(enemyData);
            EnemyView view = Instantiate(prefab, _enemySpawnPoints[i], false);
            view.transform.localPosition = Vector3.zero;
            view.transform.localRotation = Quaternion.identity;
            _spawnedEnemyViews[i] = view;
            view.Setup(model);
            BindEnemyDeathWatcher(i, model);
            string enemyId = enemyData.EnemyId ?? "?";
            _log?.Log(
                InGameLogCategory.Wave,
                $"スポーン slot={i} enemyId={enemyId} hp={model.CurrentHp.Value}/{model.MaxHp.Value} speed={model.Speed.Value}");
        }
    }

    /// <summary>敵スポーン後のカメラ・UI・SE セットアップ。</summary>
    /// <param name="playWaveStartSe">false のとき BattleWaveStart は再生しない（WaveMark 表示時に既に鳴らした場合）。</param>
    public async UniTask WaveStartPostSpawnAsync(bool playWaveStartSe, CancellationToken token)
    {
        if (_tutorialRun)
        {
            Canvas hostCanvas = _commandPanelView != null
                ? _commandPanelView.GetComponentInParent<Canvas>(true)?.rootCanvas
                : null;
            BattleTutorialUiFactory.EnsureHostCanvasVisible(hostCanvas);
        }

        BindBattleCameraEnemyTargets();
        if (_targetSelectView != null)
        {
            await _targetSelectView.ResetStageAsync(token);
        }

        if (playWaveStartSe)
        {
            InGameSe.Play(InGameSeKey.BattleWaveStart);
        }

        _log?.LogState("WaveStart", $"waveIndex={_waveIndex} ターゲットUIリセット完了");
        RefreshWavePanel();
        await TryPlayWaveTutorialAsync(WaveTutorialMoment.AfterWaveStart, token);
        PrewarmUpcomingTutorialVideos(token);
    }

    private void PrewarmUpcomingTutorialVideos(CancellationToken token)
    {
        if (_battleTutorial == null || _activeStage == null)
        {
            return;
        }

        WaveConfigSO wave = _activeStage.GetWave(_waveIndex);
        if (wave == null)
        {
            return;
        }

        _battleTutorial.PrewarmWaveVideos(wave, token);
    }

    private void RefreshWavePanel()
    {
        if (_wavePanelView == null || _activeStage == null)
        {
            return;
        }

        _wavePanelView.Refresh(_waveIndex, WaveCount);
        _wavePanelView.SetVisible(true);
    }

    /// <summary>ウェーブ遷移で敵が既に配置済みであることを示す。</summary>
    public void MarkWaveReadyFromTransition()
    {
        _waveEnemiesReadyFromTransition = true;
    }

    /// <summary>遷移開始前に遅延撃破 Destroy を反映する。</summary>
    public void FlushPendingEnemyRemovalsForTransition()
    {
        FlushPendingEnemyRemovals();
    }

    /// <summary>コマンド入力の一括ブロック（ウェーブ遷移中など）。</summary>
    public void SetBattleInputBlocked(bool blocked)
    {
        _battleInputBlocked = blocked;
        if (_commandPanelView != null)
        {
            if (blocked)
            {
                _commandPanelView.SetAllInteractable(false);
            }
            else
            {
                RefreshCommandInteractable();
            }
        }
    }
}
