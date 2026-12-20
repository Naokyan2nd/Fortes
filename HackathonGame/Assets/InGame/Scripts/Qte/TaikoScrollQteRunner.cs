using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using R3;
using UnityEngine;

/// <summary>
/// 太鼓風・五線譜スクロール QTE。
/// 各音符は QtePointData.TimingInSeconds（中心到達）と NoteScrollDurationSeconds で配置し、
/// 速度は「画面外スポーン → 中心到達」の共通秒数から自動計算する。
/// タイムラインは再生 clip の AudioSource.time（＋バリアント別オフセット）を実時間で平滑化して使う。
/// 判定は Perfect / Good 帯とノート中心の位置関係（空間ゾーン）。タップ時刻での位置で判定する。
/// ロングノーツ（QtePointData.HoldDurationSeconds &gt; 0）は押した時点の判定を保持し、
/// 終端まで押し続ければその判定、途中で離すと 1 段階下げた判定になる。
/// 払いノーツ（QteNoteKind）: Flick は押してすぐ払う、HoldFlick は押し続けて終端で払う、
/// Technical は押したまま表示された矢印の向きへ順に払う。いずれも押した時点の判定を基準にし、
/// 払いそびれ・離し・向き違いで判定を下げる（指 1 本で操作する）。
/// </summary>
public sealed class TaikoScrollQteRunner : MonoBehaviour
{
    private sealed class NoteSchedule
    {
        public int Index;
        public float SpawnSec;
        public float PerfectSec;
        public float HoldSec;
        public int Lane;
        public QteNoteKind Kind;
        public QteSwipeDirection[] Directions;
        public float ScrollSpeed;
        public bool Spawned;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public bool LoggedPerfectCrossing;
#endif
    }

    private sealed class ActiveNote
    {
        public int Index;
        public QteTaikoNoteView View;
        public float SpawnSec;
        public float PerfectSec;
        public float HoldSec;
        public int Lane;
        public float LaneY;
        public float ScrollSpeed;
        public float CenterOffsetX;
        public bool Holding;
        public QteJudgment HeadJudgment = QteJudgment.Miss;
        public float NextHoldEffectSec;
        public QteNoteKind Kind;
        public QteSwipeDirection[] Directions;
        public bool AwaitingFlick;
        public float FlickDeadlineSec;
        public int TechnicalStep;
        public int TechnicalMistakes;
        public QteTechnicalPrompt Prompt;
        public bool Resolved;
        public bool FadingOut;
        public bool ReturnedToPool;
        public QteJudgment Judgment = QteJudgment.Miss;
    }

    [SerializeField]
    private QteTaikoView _view;

    [SerializeField]
    private QteTaikoSettingsSO _settings;

    [SerializeField]
    private InGameLogManager _log;

    [SerializeField]
    private QteTaikoJudgmentDisplay _judgmentDisplay;

    [SerializeField]
    private QteTaikoJudgmentZones _judgmentZones;

    [SerializeField]
    private QteTaikoHitEffectDisplay _hitEffectDisplay;

    [SerializeField]
    private QteTaikoLayerIntroView _layerIntro;

    [SerializeField]
    private QteLiveMultiplierView _liveMultiplier;

    [Header("Hold Notes")]
    [SerializeField]
    private Color _holdTailColor = new Color(1f, 0.72f, 0.5f, 0.75f);

    [SerializeField]
    [Range(0.1f, 1f)]
    private float _holdTailHeightRatio = 0.42f;

    [SerializeField]
    [Tooltip("押し続けている間、ヒットエフェクトを出す間隔（秒）。")]
    private float _holdEffectIntervalSeconds = 0.12f;

    [SerializeField]
    [Tooltip("終端のこの秒数前以内に離したら、押し切った扱いにする（離すタイミングの猶予）。")]
    private float _holdReleaseToleranceSeconds = 0.15f;

    [Header("Swipe Notes")]
    [SerializeField]
    [Tooltip("Flick: 押してからこの秒数以内に払えば成功（過ぎたら 1 段階下げる）。")]
    private float _flickWindowSeconds = 0.3f;

    [SerializeField]
    [Tooltip("HoldFlick: 終端のこの秒数前から払いを受け付ける。")]
    private float _holdFlickEarlySeconds = 0.2f;

    [SerializeField]
    [Tooltip("HoldFlick / Technical: 終端からこの秒数まで払いを待つ。")]
    private float _swipeLateSeconds = 0.3f;

    [SerializeField]
    private Color _flickMarkerColor = new Color(0.37f, 0.9f, 0.9f, 1f);

    [SerializeField]
    private Color _holdFlickTailColor = new Color(0.37f, 0.9f, 0.9f, 0.7f);

    [SerializeField]
    private Color _technicalTailColor = new Color(1f, 0.49f, 0.98f, 0.75f);

    [SerializeField]
    [Tooltip("技術ノーツの矢印の大きさ（NoteParent ローカル）。")]
    private float _technicalArrowSize = 120f;

    [SerializeField]
    [Tooltip("技術ノーツは帯を付けず、大きく色付きで出す（ロングノーツと見分けるため）。")]
    private float _technicalNoteScale = 1.35f;

    [SerializeField]
    private Color _technicalNoteColor = new Color(1f, 0.6f, 0.98f, 1f);

    [Header("Scroll Direction")]
    [SerializeField]
    [Tooltip("オンならノーツは左から右へ流れる（オフで従来どおり右から左）。")]
    private bool _notesMoveLeftToRight = true;

    [Header("Two Lanes")]
    [SerializeField]
    [Tooltip("2 レーン時のレーン中心間の距離（NoteParent ローカル）。")]
    private float _laneSpacing = 270f;

    private readonly QteTaikoLaneVisuals _laneVisuals = new QteTaikoLaneVisuals();
    private float[] _activeLaneYs;

    private float _playbackEndSongTime;
    private float _playbackTimelineOffset;
    private double _playbackJingleStartDsp;
    private AudioSource _playbackJingleSource;
    private int _perfectStreak;

    private readonly List<QteTaikoSpatialJudgment.NoteHandle> _tapNoteHandles =
        new List<QteTaikoSpatialJudgment.NoteHandle>();

    /// <summary>
    /// Taiko QTE を実行する。
    /// </summary>
    public async UniTask<IReadOnlyList<QteJudgment>> RunAsync(
        SkillQtePlaybackContext playbackContext,
        BattleSettingsSO battleSettings,
        AudioSource jingleSource,
        double jingleStartDsp,
        CancellationToken token)
    {
        _perfectStreak = 0;

        QtePresenter.EnsureQteCanvasScale(transform);
        Canvas.ForceUpdateCanvases();

        if (_view == null || _settings == null || playbackContext?.Skill == null || playbackContext.Variant == null)
        {
            Debug.LogError("[TaikoScrollQteRunner] 参照または QTE 再生コンテキストが null です。", this);
            return FillMiss(playbackContext);
        }

        if (_judgmentZones == null)
        {
            Debug.LogError("[TaikoScrollQteRunner] QteTaikoJudgmentZones が未設定です。", this);
            return FillMiss(playbackContext);
        }

        // 移動方向（+1 = 左→右、-1 = 右→左）。スポーンは移動方向の反対側の画面外。
        float scrollDir = _notesMoveLeftToRight ? 1f : -1f;
        float spawnX = -scrollDir * _view.GetOffScreenSpawnX();
        float judgmentX = _settings.JudgmentLineX;
        float travelDistance = (judgmentX - spawnX) * scrollDir;
        if (travelDistance <= 0f)
        {
            Debug.LogError(
                "[TaikoScrollQteRunner] 画面外スポーン X が JudgmentLineX 以下です。NoteParent の Rect を確認してください。",
                this);
            return FillMiss(playbackContext);
        }

        QtePointData[] points = playbackContext.QteTimings;
        if (points == null || points.Length == 0)
        {
            Debug.LogError("[TaikoScrollQteRunner] QteTimings が空です。", this);
            return FillMiss(playbackContext);
        }

        int noteCount = points.Length;

        float scrollDuration = playbackContext.NoteScrollDurationSeconds;
        if (!QteTaikoTimingValidator.TryValidate(
                points,
                scrollDuration,
                _judgmentZones,
                judgmentX,
                out string validationError))
        {
            Debug.LogError(validationError, this);
            return FillMiss(playbackContext);
        }

        float timelineOffset = playbackContext.JingleTimelineOffsetSeconds;
        var schedules = new NoteSchedule[noteCount];
        float maxPerfectSec = 0f;
        for (int i = 0; i < noteCount; i++)
        {
            QtePointData point = points[i];
            float perfectSec = point.TimingInSeconds;
            float holdSec = Mathf.Max(0f, point.HoldDurationSeconds);
            if (point.Kind == QteNoteKind.Flick)
            {
                holdSec = 0f;
            }

            float spawnSec = perfectSec - scrollDuration;
            schedules[i] = new NoteSchedule
            {
                Index = i,
                SpawnSec = spawnSec,
                PerfectSec = perfectSec,
                HoldSec = holdSec,
                Lane = point.Lane,
                Kind = point.Kind,
                Directions = point.SwipeDirections,
                ScrollSpeed = travelDistance / scrollDuration,
            };

            if (perfectSec + holdSec > maxPerfectSec)
            {
                maxPerfectSec = perfectSec + holdSec;
            }
        }

        float laneY = _settings.NoteLaneY;
        // 通常は QtePresenter が入場演出の前に BeginLaneLayout 済み（ここでは未設定時の保険）。
        float[] laneYs = BeginLaneLayout(playbackContext);
        Sprite noteSprite = _settings.GetNoteSprite(playbackContext.Category);
        Sprite hitEffectSprite = _settings.GetHitEffectSprite(playbackContext.Category);
        _view.TryGetPlayViewportXBounds(out float playViewportXMin, out float playViewportXMax);
        var activeNotes = new List<ActiveNote>(noteCount);
        var results = new QteJudgment[noteCount];
        for (int i = 0; i < noteCount; i++)
        {
            results[i] = QteJudgment.Miss;
        }

        if (_layerIntro != null)
        {
            await _layerIntro.WaitUntilIntroCompleteAsync(token);
            _layerIntro.EnsureStaffScaleForPlay();
        }

        QtePresenter.EnsureQteCanvasScale(transform);
        Canvas.ForceUpdateCanvases();

        if (jingleSource != null && jingleSource.clip != null && jingleStartDsp > 0d)
        {
            double playbackWaitDeadlineDsp = jingleStartDsp + 0.25;
            await UniTask.WaitUntil(
                () => jingleSource.isPlaying || AudioSettings.dspTime >= playbackWaitDeadlineDsp,
                cancellationToken: token,
                timing: PlayerLoopTiming.Update);
        }

        IDisposable tapSub = null;
        IDisposable swipeSub = null;
        Queue<QteTapInput> tapQueue = new Queue<QteTapInput>();
        Queue<QteSwipeInput> swipeQueue = new Queue<QteSwipeInput>();
        var noteResolved = new bool[noteCount];
        int resolvedCount = 0;

        try
        {
            if (_liveMultiplier != null)
            {
                _liveMultiplier.PrewarmAbsorbIconPool(noteCount);
            }

            tapSub = _view.OnTap.Subscribe(tap => tapQueue.Enqueue(tap));
            swipeSub = _view.OnSwipe.Subscribe(swipe => swipeQueue.Enqueue(swipe));

            // ノーツの判定を確定して片付ける（押した判定を保持していた払い・ロング系の確定に使う）
            void FinishNote(ActiveNote note, QteJudgment judgment, float x)
            {
                note.Holding = false;
                note.AwaitingFlick = false;
                note.Resolved = true;
                note.Judgment = judgment;
                results[note.Index] = judgment;
                noteResolved[note.Index] = true;
                NotifyLiveMultiplier(note, noteSprite, results, noteResolved, battleSettings, token);
                if (judgment != QteJudgment.Miss)
                {
                    _hitEffectDisplay?.Show(new Vector2(x, note.LaneY), hitEffectSprite);
                }

                note.Prompt?.Dismiss(judgment != QteJudgment.Miss);
                note.Prompt = null;
                ShowJudgmentAtNote(note, x, note.LaneY, judgment, token, includeTapSound: judgment != QteJudgment.Miss);
                ReturnActiveNote(note, spawnX, laneY);
                resolvedCount++;
                LogHit(playbackContext, note.Index, judgment, x);
            }

            var songClock = new SmoothedSongClock();
            while (resolvedCount < noteCount)
            {
                token.ThrowIfCancellationRequested();
                float songTime = songClock.Sample(GetSongTime(jingleSource, jingleStartDsp, timelineOffset));

                for (int i = 0; i < noteCount; i++)
                {
                    NoteSchedule schedule = schedules[i];
                    if (schedule.Spawned || songTime < schedule.SpawnSec)
                    {
                        continue;
                    }

                    schedule.Spawned = true;
                    float noteY = laneYs[Mathf.Clamp(schedule.Lane, 0, laneYs.Length - 1)];
                    QteTaikoNoteView noteView = _view.RentNote(spawnX, noteY);
                    noteView.ApplySprite(noteSprite);
                    noteView.ActivateAt(spawnX, noteY);
                    float centerOffsetX = noteView.GetCenterAnchoredOffsetX();
                    activeNotes.Add(new ActiveNote
                    {
                        Index = schedule.Index,
                        View = noteView,
                        SpawnSec = schedule.SpawnSec,
                        PerfectSec = schedule.PerfectSec,
                        HoldSec = schedule.HoldSec,
                        Lane = schedule.Lane,
                        LaneY = noteY,
                        ScrollSpeed = schedule.ScrollSpeed,
                        CenterOffsetX = centerOffsetX,
                        Kind = schedule.Kind,
                        Directions = schedule.Directions,
                    });
                    ActiveNote spawned = activeNotes[activeNotes.Count - 1];
                    if (schedule.Kind == QteNoteKind.Flick || schedule.Kind == QteNoteKind.HoldFlick)
                    {
                        noteView.SetSwipeMarker(QteArrowSprite.Get(), schedule.Kind == QteNoteKind.HoldFlick, _flickMarkerColor);
                    }
                    else if (schedule.Kind == QteNoteKind.Technical && schedule.Directions.Length > 0)
                    {
                        noteView.SetEmphasis(_technicalNoteScale, _technicalNoteColor);
                        // 矢印列は判定ラインの上に先に出しておき、流れてくる間に読めるようにする
                        float promptY = noteY + noteView.RectTransform.rect.height * 1.05f;
                        spawned.Prompt = new QteTechnicalPrompt(
                            _view.NoteParent,
                            schedule.Directions,
                            new Vector2(judgmentX, promptY),
                            _technicalArrowSize);
                    }

                    if (schedule.HoldSec > 0f && schedule.Kind != QteNoteKind.Technical)
                    {
                        noteView.SetHoldTail(-scrollDir * schedule.HoldSec * schedule.ScrollSpeed, TailColorOf(schedule.Kind), _holdTailHeightRatio);
                    }
                }

                while (tapQueue.Count > 0)
                {
                    QteTapInput tap = tapQueue.Dequeue();
                    float tapSongTime = Mathf.Min(songClock.TimeAt(tap.Realtime), songTime);
                    PlaceUnresolvedNotesAt(activeNotes, tapSongTime, spawnX, scrollDir);
                    if (!TrySelectNoteForTap(activeNotes, tap.Lane, playViewportXMin, playViewportXMax, out ActiveNote matched))
                    {
                        continue;
                    }

                    QteJudgment judgment = _judgmentZones.JudgeByCenter(matched.View.RectTransform);
                    if (matched.Kind == QteNoteKind.Flick && judgment != QteJudgment.Miss)
                    {
                        // 払いノーツ: 押した判定を保持し、続く払いで確定する。
                        matched.Resolved = true;
                        matched.AwaitingFlick = true;
                        matched.HeadJudgment = judgment;
                        matched.FlickDeadlineSec = tapSongTime + _flickWindowSeconds;
                        continue;
                    }

                    if (matched.HoldSec > 0f && judgment != QteJudgment.Miss)
                    {
                        // ロングノーツ: 押した判定を保持し、離す／終端到達で確定する。
                        matched.Resolved = true;
                        matched.Holding = true;
                        matched.HeadJudgment = judgment;
                        if (matched.Kind == QteNoteKind.Technical)
                        {
                            // 帯の代わりに、ノーツの周りの輪（残り時間）と、今払う向きの大きな矢印で案内する
                            matched.TechnicalStep = 0;
                            float noteSize = matched.View.RectTransform.rect.height * _technicalNoteScale;
                            matched.Prompt?.BeginInput(new Vector2(judgmentX, matched.LaneY), noteSize);
                            matched.Prompt?.SetCurrent(0);
                        }

                        matched.NextHoldEffectSec = tapSongTime + _holdEffectIntervalSeconds;
                        float holdStartX = matched.View.GetCenterAnchoredPosition().x;
                        _hitEffectDisplay?.Show(new Vector2(holdStartX, matched.LaneY), hitEffectSprite);
                        ShowJudgmentAtNote(matched, holdStartX, matched.LaneY, judgment, token, includeTapSound: true);
                        continue;
                    }

                    ResolveNote(matched, judgment);
                    results[matched.Index] = matched.Judgment;
                    noteResolved[matched.Index] = true;
                    NotifyLiveMultiplier(matched, noteSprite, results, noteResolved, battleSettings, token);
                    float matchedX = matched.View.GetCenterAnchoredPosition().x;
                    _hitEffectDisplay?.Show(new Vector2(matchedX, matched.LaneY), hitEffectSprite);
                    ShowJudgmentAtNote(matched, matchedX, matched.LaneY, matched.Judgment, token, includeTapSound: true);
                    ReturnActiveNote(matched, spawnX, laneY);
                    resolvedCount++;
                    LogHit(playbackContext, matched.Index, matched.Judgment, matchedX);
                }

                while (swipeQueue.Count > 0)
                {
                    QteSwipeInput swipe = swipeQueue.Dequeue();
                    float swipeSongTime = Mathf.Min(songClock.TimeAt(swipe.Realtime), songTime);
                    ActiveNote target = FindSwipeTarget(activeNotes);
                    if (target == null)
                    {
                        continue;
                    }

                    float targetX = target.View.GetCenterAnchoredPosition().x;
                    if (target.AwaitingFlick)
                    {
                        FinishNote(target, target.HeadJudgment, targetX);
                        continue;
                    }

                    float holdEndSec = target.PerfectSec + target.HoldSec;
                    if (target.Kind == QteNoteKind.HoldFlick)
                    {
                        // 終端の少し前からの払いだけ受け付ける（途中の指のぶれは無視）
                        if (swipeSongTime >= holdEndSec - _holdFlickEarlySeconds)
                        {
                            FinishNote(target, target.HeadJudgment, targetX);
                        }

                        continue;
                    }

                    // Technical: 矢印の向きどおりに払えたら次へ、違えばミスを数える
                    if (swipe.Direction == target.Directions[target.TechnicalStep])
                    {
                        target.TechnicalStep++;
                        target.Prompt?.SetCurrent(target.TechnicalStep);
                        _hitEffectDisplay?.Show(new Vector2(targetX, target.LaneY), hitEffectSprite);
                        PlayQteInputSe(QteJudgment.Perfect, includeTapSound: true);
                        if (target.TechnicalStep >= target.Directions.Length)
                        {
                            QteJudgment final = target.TechnicalMistakes > 0
                                ? DowngradeJudgment(target.HeadJudgment)
                                : target.HeadJudgment;
                            FinishNote(target, final, targetX);
                        }
                    }
                    else
                    {
                        // 向きを間違えても減点しない（やさしめ）。光らせて、正しい向きで払い直してもらう
                        target.Prompt?.FlashWrong();
                    }
                }

                for (int i = 0; i < activeNotes.Count; i++)
                {
                    ActiveNote note = activeNotes[i];
                    if (note.ReturnedToPool)
                    {
                        continue;
                    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    LogPerfectCrossingIfNeeded(
                        playbackContext,
                        schedules[note.Index],
                        songTime,
                        jingleSource,
                        judgmentX,
                        note.View,
                        note.CenterOffsetX);
#endif

                    float elapsed = songTime - note.SpawnSec;
                    float centerX = spawnX + scrollDir * elapsed * note.ScrollSpeed;
                    if (note.Holding)
                    {
                        // 押している間は頭を判定ラインに留め、帯だけが流れ込んでくる。
                        centerX = scrollDir > 0f ? Mathf.Min(centerX, judgmentX) : Mathf.Max(centerX, judgmentX);
                    }

                    float anchorX = centerX - note.CenterOffsetX;
                    note.View.SetAnchoredPosition(anchorX, note.LaneY);
                    if (note.HoldSec > 0f && note.Kind != QteNoteKind.Technical)
                    {
                        float tailEndCenterX = spawnX + scrollDir * (elapsed - note.HoldSec) * note.ScrollSpeed;
                        note.View.SetHoldTail(tailEndCenterX - centerX, TailColorOf(note.Kind), _holdTailHeightRatio);
                    }

                    if (note.AwaitingFlick)
                    {
                        // 押してから払うまでのあいだも、ノーツはそのまま流し続ける（その場で止めない）。
                        // 押したまま払わなかった払いノーツは 1 段階下げて確定
                        if (songTime >= note.FlickDeadlineSec)
                        {
                            FinishNote(note, DowngradeJudgment(note.HeadJudgment), centerX);
                        }

                        continue;
                    }

                    if (note.FadingOut)
                    {
                        continue;
                    }

                    if (note.Holding && note.Kind != QteNoteKind.Tap)
                    {
                        // 払い系のロング: 払うまで確定しない。離したら払い損ね、終端を過ぎても払わなければ時間切れ
                        float swipeEndSec = note.PerfectSec + note.HoldSec;
                        bool releasedEarly = !_view.IsHeld(note.Lane);
                        bool timedOut = songTime >= swipeEndSec + _swipeLateSeconds;
                        if (note.Kind == QteNoteKind.Technical)
                        {
                            float limit = Mathf.Max(0.01f, note.HoldSec + _swipeLateSeconds);
                            note.Prompt?.SetTimer(1f - (songTime - note.PerfectSec) / limit);
                        }
                        if (releasedEarly || timedOut)
                        {
                            // 技術ノーツも、払い切れなかったら 1 段階下げるだけにする（ミスにはしない）
                            QteJudgment failed = DowngradeJudgment(note.HeadJudgment);
                            FinishNote(note, failed, centerX);
                        }
                        else if (songTime >= note.NextHoldEffectSec)
                        {
                            note.NextHoldEffectSec = songTime + Mathf.Max(0.02f, _holdEffectIntervalSeconds);
                            _hitEffectDisplay?.Show(new Vector2(centerX, note.LaneY), hitEffectSprite);
                        }

                        continue;
                    }

                    if (note.Holding)
                    {
                        float holdEndSec = note.PerfectSec + note.HoldSec;
                        bool reachedEnd = songTime >= holdEndSec;
                        bool released = !_view.IsHeld(note.Lane);
                        if (reachedEnd || released)
                        {
                            // 終端直前で離した場合は押し切った扱い（指を離すタイミングの猶予）。
                            bool completed = reachedEnd || songTime >= holdEndSec - _holdReleaseToleranceSeconds;
                            QteJudgment finalJudgment = completed
                                ? note.HeadJudgment
                                : DowngradeJudgment(note.HeadJudgment);
                            note.Holding = false;
                            note.Judgment = finalJudgment;
                            results[note.Index] = finalJudgment;
                            noteResolved[note.Index] = true;
                            NotifyLiveMultiplier(note, noteSprite, results, noteResolved, battleSettings, token);
                            if (finalJudgment != QteJudgment.Miss)
                            {
                                _hitEffectDisplay?.Show(new Vector2(centerX, note.LaneY), hitEffectSprite);
                            }

                            // 離した／押し切ったときもタップ音を鳴らす（Miss のみ判定音だけ）。
                            ShowJudgmentAtNote(note, centerX, note.LaneY, finalJudgment, token, includeTapSound: finalJudgment != QteJudgment.Miss);
                            ReturnActiveNote(note, spawnX, laneY);
                            resolvedCount++;
                            LogHit(playbackContext, note.Index, finalJudgment, centerX);
                        }
                        else if (songTime >= note.NextHoldEffectSec)
                        {
                            note.NextHoldEffectSec = songTime + Mathf.Max(0.02f, _holdEffectIntervalSeconds);
                            _hitEffectDisplay?.Show(new Vector2(centerX, note.LaneY), hitEffectSprite);
                        }

                        continue;
                    }

                    if (note.Resolved)
                    {
                        continue;
                    }

                    if (TryHandlePassMiss(
                            note,
                            anchorX,
                            note.LaneY,
                            spawnX,
                            noteSprite,
                            playbackContext,
                            battleSettings,
                            results,
                            noteResolved,
                            token,
                            ref resolvedCount))
                    {
                        continue;
                    }

                    if (TryHandleLeftViewportMiss(
                            note,
                            anchorX,
                            note.LaneY,
                            spawnX,
                            playViewportXMin,
                            playViewportXMax,
                            noteSprite,
                            playbackContext,
                            battleSettings,
                            results,
                            noteResolved,
                            token,
                            ref resolvedCount))
                    {
                        continue;
                    }
                }

                if (resolvedCount < noteCount)
                {
                    await UniTask.Yield(token);
                }
            }

            _view.SetInputEnabled(false);

            if (_liveMultiplier != null)
            {
                await _liveMultiplier.WaitAllAbsorbVisualsAsync(token);
            }

            _playbackEndSongTime = maxPerfectSec + _settings.PostRollSeconds;
            _playbackTimelineOffset = timelineOffset;
            _playbackJingleStartDsp = jingleStartDsp;
            _playbackJingleSource = jingleSource;

            return results;
        }
        finally
        {
            tapSub?.Dispose();
            swipeSub?.Dispose();
            _view.SetInputEnabled(false);
            for (int i = 0; i < activeNotes.Count; i++)
            {
                ReturnActiveNote(activeNotes[i], spawnX, laneY);
            }

            _judgmentDisplay?.ClearAll();
            _hitEffectDisplay?.ClearAll();
        }
    }

    /// <summary>
    /// レーン配置（1 or 2 レーン）を確定し、2 レーンなら五線譜・判定帯をレーン分に複製する。
    /// 入場演出の前に呼ぶと、演出中から 2 レーン表示になる。終了は <see cref="EndLaneLayout"/>。
    /// </summary>
    public float[] BeginLaneLayout(SkillQtePlaybackContext playbackContext)
    {
        if (_activeLaneYs != null)
        {
            return _activeLaneYs;
        }

        int laneCount = 1;
        QtePointData[] points = playbackContext?.QteTimings;
        for (int i = 0; points != null && i < points.Length; i++)
        {
            if (points[i] != null && points[i].Lane + 1 > laneCount)
            {
                laneCount = points[i].Lane + 1;
            }
        }

        float laneY = _settings != null ? _settings.NoteLaneY : 0f;
        _activeLaneYs = laneCount <= 1
            ? new[] { laneY }
            : new[] { laneY + _laneSpacing * 0.5f, laneY - _laneSpacing * 0.5f };
        _view?.SetLaneLayout(_activeLaneYs);
        if (laneCount > 1)
        {
            _laneVisuals.Apply(_view, _judgmentZones, new[] { _activeLaneYs[0] - laneY, _activeLaneYs[1] - laneY });
        }

        return _activeLaneYs;
    }

    /// <summary>レーン表示を 1 レーンへ戻す（QTE レイヤーを閉じた後に呼ぶ）。</summary>
    public void EndLaneLayout()
    {
        _laneVisuals.Restore();
        _view?.SetLaneLayout(null);
        _activeLaneYs = null;
    }

    /// <summary>タップ時刻での位置に未判定ノートを置き直す（フレーム落ちしても判定がずれないように）。</summary>
    private static void PlaceUnresolvedNotesAt(List<ActiveNote> activeNotes, float songTime, float spawnX, float scrollDir)
    {
        for (int i = 0; i < activeNotes.Count; i++)
        {
            ActiveNote note = activeNotes[i];
            if (note.ReturnedToPool || note.Resolved || note.FadingOut)
            {
                continue;
            }

            float centerX = spawnX + scrollDir * (songTime - note.SpawnSec) * note.ScrollSpeed;
            note.View.SetAnchoredPosition(centerX - note.CenterOffsetX, note.LaneY);
        }
    }

    /// <summary>
    /// AudioSource.time はオーディオバッファ単位で段階的に進むため、実時間で補間しつつ緩やかに追従させる。
    /// </summary>
    private sealed class SmoothedSongClock
    {
        private const double ResyncThresholdSeconds = 0.1;
        private const double DriftCorrectionRate = 0.1;

        private bool _initialized;
        private double _offsetToRealtime;
        private float _lastSample = float.NegativeInfinity;

        public float Sample(float rawSongTime)
        {
            double now = Time.realtimeSinceStartupAsDouble;
            double predicted = now + _offsetToRealtime;
            double error = rawSongTime - predicted;
            if (!_initialized || Math.Abs(error) > ResyncThresholdSeconds)
            {
                _initialized = true;
                _offsetToRealtime = rawSongTime - now;
            }
            else
            {
                _offsetToRealtime += error * DriftCorrectionRate;
            }

            _lastSample = Mathf.Max(_lastSample, (float)(now + _offsetToRealtime));
            return _lastSample;
        }

        public float TimeAt(double realtime)
        {
            return (float)(realtime + _offsetToRealtime);
        }
    }

    private static float GetSongTime(AudioSource jingleSource, double jingleStartDsp, float timelineOffset)
    {
        if (jingleSource != null && jingleSource.clip != null && jingleSource.isPlaying)
        {
            return jingleSource.time + timelineOffset;
        }

        if (jingleStartDsp > 0d)
        {
            return (float)(AudioSettings.dspTime - jingleStartDsp) + timelineOffset;
        }

        return timelineOffset;
    }

    private static bool HasPlaybackClipEnded(AudioSource source)
    {
        if (source == null || source.clip == null)
        {
            return false;
        }

        return !source.isPlaying && source.time >= source.clip.length - 0.02f;
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    private void LogPerfectCrossingIfNeeded(
        SkillQtePlaybackContext playbackContext,
        NoteSchedule schedule,
        float songTime,
        AudioSource jingleSource,
        float judgmentX,
        QteTaikoNoteView noteView,
        float centerOffsetX)
    {
        if (schedule.LoggedPerfectCrossing || songTime < schedule.PerfectSec)
        {
            return;
        }

        schedule.LoggedPerfectCrossing = true;
        float audioTime = jingleSource != null ? jingleSource.time : -1f;
        float centerX = noteView.GetCenterAnchoredPosition().x;
        string skillId = playbackContext != null ? playbackContext.SkillId : "?";
        Debug.Log(
            $"[QteSync] skill={skillId} note={schedule.Index} " +
            $"songTime={songTime:F3} audioTime={audioTime:F3} perfectSec={schedule.PerfectSec:F3} " +
            $"centerX={centerX:F2} judgmentX={judgmentX:F2} centerOffsetX={centerOffsetX:F2}",
            this);
    }
#endif

    /// <summary>案A: 全ノート判定後に clip 終端まで待つ（UI 退場と並行）。</summary>
    public async UniTask WaitForPlaybackEndAsync(CancellationToken token)
    {
        AudioSource jingleSource = _playbackJingleSource;
        if (jingleSource == null)
        {
            return;
        }

        await UniTask.WaitUntil(
            () => GetSongTime(jingleSource, _playbackJingleStartDsp, _playbackTimelineOffset) >= _playbackEndSongTime
                || HasPlaybackClipEnded(jingleSource),
            cancellationToken: token,
            timing: PlayerLoopTiming.Update);
    }

    private bool TryHandlePassMiss(
        ActiveNote note,
        float x,
        float laneY,
        float spawnX,
        Sprite noteSprite,
        SkillQtePlaybackContext playbackContext,
        BattleSettingsSO battleSettings,
        QteJudgment[] results,
        bool[] noteResolved,
        CancellationToken token,
        ref int resolvedCount)
    {
        if (!_judgmentZones.HasPassedGoodZone(note.View.RectTransform, _notesMoveLeftToRight))
        {
            return false;
        }

        ResolveNote(note, QteJudgment.Miss);
        results[note.Index] = note.Judgment;
        noteResolved[note.Index] = true;
        NotifyLiveMultiplier(note, noteSprite, results, noteResolved, battleSettings, token);
        ShowJudgmentAtNote(note, x, laneY, note.Judgment, token);
        resolvedCount++;
        LogHit(playbackContext, note.Index, note.Judgment, note.View.GetCenterAnchoredPosition().x);

        note.FadingOut = true;
        note.View.PlayPassMissFadeOut(_settings.MissFadeOutSeconds, () =>
        {
            note.FadingOut = false;
            ReturnActiveNote(note, spawnX, laneY);
        });
        return true;
    }

    private bool TryHandleLeftViewportMiss(
        ActiveNote note,
        float x,
        float laneY,
        float spawnX,
        float playViewportXMin,
        float playViewportXMax,
        Sprite noteSprite,
        SkillQtePlaybackContext playbackContext,
        BattleSettingsSO battleSettings,
        QteJudgment[] results,
        bool[] noteResolved,
        CancellationToken token,
        ref int resolvedCount)
    {
        bool leftViewport = _notesMoveLeftToRight ? x > playViewportXMax : x < playViewportXMin;
        if (!leftViewport)
        {
            return false;
        }

        ResolveNote(note, QteJudgment.Miss);
        results[note.Index] = note.Judgment;
        noteResolved[note.Index] = true;
        NotifyLiveMultiplier(note, noteSprite, results, noteResolved, battleSettings, token);
        ShowJudgmentAtNote(note, x, laneY, note.Judgment, token);
        ReturnActiveNote(note, spawnX, laneY);
        resolvedCount++;
        LogHit(playbackContext, note.Index, note.Judgment, note.View.GetCenterAnchoredPosition().x);
        return true;
    }

    private void NotifyLiveMultiplier(
        ActiveNote note,
        Sprite noteSprite,
        QteJudgment[] results,
        bool[] noteResolved,
        BattleSettingsSO battleSettings,
        CancellationToken token)
    {
        if (_liveMultiplier == null || note?.View == null || battleSettings == null)
        {
            return;
        }

        if (note.Judgment == QteJudgment.Miss)
        {
            _liveMultiplier.OnMissJudgmentResolved(results, noteResolved, battleSettings);
            return;
        }

        if (noteSprite == null)
        {
            return;
        }

        RectTransform rt = note.View.RectTransform;
        QtePresenter.EnsureQteCanvasScale(rt);
        Vector3 world = rt.TransformPoint(rt.rect.center);
        bool hasAnchors = _liveMultiplier.TryComputeAbsorbAnchors(
            rt,
            world,
            out Vector2 anchoredStart,
            out Vector2 anchoredEnd);

        float product = QteOutcomeCalculator.ComputeProductMultiplier(results, battleSettings, noteResolved);
        var snapshot = new QteAbsorbFlightSnapshot(
            note.Index,
            note.Judgment,
            noteSprite,
            world,
            hasAnchors,
            anchoredStart,
            anchoredEnd);

        _liveMultiplier.LaunchAbsorbVisual(snapshot, product, token);
    }

    private void ReturnActiveNote(ActiveNote note, float spawnX, float laneY)
    {
        if (note == null || note.ReturnedToPool || note.View == null)
        {
            return;
        }

        // 押されずに流れた技術ノーツの矢印列も片付ける
        note.Prompt?.Dismiss(false);
        note.Prompt = null;
        note.View.KillFade();
        _view.ReturnNote(note.View, spawnX, laneY);
        note.ReturnedToPool = true;
    }

    private bool TrySelectNoteForTap(
        List<ActiveNote> activeNotes,
        int lane,
        float playViewportXMin,
        float playViewportXMax,
        out ActiveNote selected)
    {
        selected = null;
        BuildTapHandles(activeNotes, lane);
        if (!QteTaikoSpatialJudgment.TrySelectNoteForTap(
                _tapNoteHandles,
                _judgmentZones,
                playViewportXMin,
                playViewportXMax,
                out QteTaikoSpatialJudgment.NoteHandle handle))
        {
            return false;
        }

        for (int i = 0; i < activeNotes.Count; i++)
        {
            ActiveNote note = activeNotes[i];
            if (note.Index == handle.Index && note.View == handle.View)
            {
                selected = note;
                return true;
            }
        }

        return false;
    }

    private void BuildTapHandles(List<ActiveNote> activeNotes, int lane)
    {
        _tapNoteHandles.Clear();
        for (int i = 0; i < activeNotes.Count; i++)
        {
            ActiveNote note = activeNotes[i];
            if (note.Lane != lane)
            {
                continue;
            }

            _tapNoteHandles.Add(new QteTaikoSpatialJudgment.NoteHandle(
                note.Index,
                note.SpawnSec,
                note.View,
                note.Resolved));
        }
    }

    private void ShowJudgmentAtNote(
        ActiveNote note,
        float anchoredX,
        float laneY,
        QteJudgment judgment,
        CancellationToken token,
        bool includeTapSound = false)
    {
        PlayQteInputSe(judgment, includeTapSound);

        if (_judgmentDisplay == null || note == null)
        {
            return;
        }

        _judgmentDisplay.Show(judgment, new Vector2(anchoredX, laneY), token);
    }

    private void PlayQteInputSe(QteJudgment judgment, bool includeTapSound)
    {
        if (judgment == QteJudgment.Perfect)
        {
            _perfectStreak++;
            if (includeTapSound)
            {
                if (!InGameSe.TryGetPlaybackPitch(InGameSeKey.QteTap, out float catalogBasePitch))
                {
                    catalogBasePitch = 1f;
                }

                float pitch = _settings.GetPerfectJudgmentPitch(_perfectStreak, catalogBasePitch);
                InGameSe.Play(InGameSeKey.QteTap, 1f, pitch);
            }

            return;
        }

        _perfectStreak = 0;
        if (includeTapSound)
        {
            if (!InGameSe.TryGetPlaybackPitch(InGameSeKey.QteTap, out float tapBasePitch))
            {
                tapBasePitch = 1f;
            }

            InGameSe.Play(InGameSeKey.QteTap, 1f, tapBasePitch);
        }

        InGameSe.Play(InGameSeKey.FromQteJudgment(judgment));
    }

    /// <summary>
    /// 払いの宛先：払い待ちの Flick を最優先し、次に押し続けている HoldFlick / Technical（指 1 本なので同時に 1 つ）。
    /// </summary>
    private static ActiveNote FindSwipeTarget(List<ActiveNote> activeNotes)
    {
        ActiveNote held = null;
        for (int i = 0; i < activeNotes.Count; i++)
        {
            ActiveNote note = activeNotes[i];
            if (note.ReturnedToPool)
            {
                continue;
            }

            if (note.AwaitingFlick)
            {
                return note;
            }

            if (held == null && note.Holding && note.Kind != QteNoteKind.Tap
                && (note.Kind != QteNoteKind.Technical || note.TechnicalStep < note.Directions.Length))
            {
                held = note;
            }
        }

        return held;
    }

    private Color TailColorOf(QteNoteKind kind)
    {
        switch (kind)
        {
            case QteNoteKind.HoldFlick:
                return _holdFlickTailColor;
            case QteNoteKind.Technical:
                return _technicalTailColor;
            default:
                return _holdTailColor;
        }
    }

    /// <summary>ロングノーツを途中で離したときの判定（1 段階下げる）。</summary>
    private static QteJudgment DowngradeJudgment(QteJudgment judgment)
    {
        return judgment == QteJudgment.Perfect ? QteJudgment.Good : QteJudgment.Miss;
    }

    private static void ResolveNote(ActiveNote note, QteJudgment judgment)
    {
        note.Resolved = true;
        note.Judgment = judgment;
    }

    /// <summary>
    /// 検証失敗時などに全 Miss のリストを作る。
    /// </summary>
    public static List<QteJudgment> CreateAllMiss(SkillQtePlaybackContext playbackContext)
    {
        return FillMiss(playbackContext);
    }

    private static List<QteJudgment> FillMiss(SkillQtePlaybackContext playbackContext)
    {
        List<QteJudgment> list = new List<QteJudgment>();
        QtePointData[] timings = playbackContext?.QteTimings;
        if (timings == null)
        {
            return list;
        }

        for (int i = 0; i < timings.Length; i++)
        {
            list.Add(QteJudgment.Miss);
        }

        return list;
    }

    private void LogHit(SkillQtePlaybackContext playbackContext, int noteIndex, QteJudgment j, float noteCenterX)
    {
        if (_log == null || !_log.IsEnabled(InGameLogCategory.Qte))
        {
            return;
        }

        string skillId = playbackContext != null ? playbackContext.SkillId : "?";
        _log.Log(
            InGameLogCategory.Qte,
            $"system=TaikoScroll skill={skillId} note={noteIndex} judgment={j} centerX={noteCenterX:F2}");
    }
}

/// <summary>
/// 2 レーン時の見た目: 五線譜・判定帯・判定枠の画像をレーンごとに複製し、元の画像は非表示にする（終了時に戻す）。
/// </summary>
public sealed class QteTaikoLaneVisuals
{
    private readonly List<UnityEngine.UI.Image> _hiddenSources = new List<UnityEngine.UI.Image>();
    private readonly List<GameObject> _clones = new List<GameObject>();

    public void Apply(QteTaikoView view, QteTaikoJudgmentZones zones, float[] laneOffsetsY)
    {
        Restore();
        var sources = new List<UnityEngine.UI.Image>();
        RectTransform noteParent = view != null ? view.NoteParent : null;
        AddSource(sources, noteParent != null ? noteParent.parent : null);
        if (zones != null)
        {
            AddSource(sources, zones.GoodZone);
            AddSource(sources, zones.PerfectZone);
            AddSource(sources, zones.transform.Find("JudgeFrame"));
        }

        for (int i = 0; i < sources.Count; i++)
        {
            UnityEngine.UI.Image source = sources[i];
            for (int lane = 0; lane < laneOffsetsY.Length; lane++)
            {
                _clones.Add(CreateClone(source, laneOffsetsY[lane], lane));
            }

            source.enabled = false;
            _hiddenSources.Add(source);
        }
    }

    public void Restore()
    {
        for (int i = 0; i < _clones.Count; i++)
        {
            if (_clones[i] != null)
            {
                UnityEngine.Object.Destroy(_clones[i]);
            }
        }

        _clones.Clear();
        for (int i = 0; i < _hiddenSources.Count; i++)
        {
            if (_hiddenSources[i] != null)
            {
                _hiddenSources[i].enabled = true;
            }
        }

        _hiddenSources.Clear();
    }

    private static void AddSource(List<UnityEngine.UI.Image> sources, Transform transform)
    {
        UnityEngine.UI.Image image = transform != null ? transform.GetComponent<UnityEngine.UI.Image>() : null;
        if (image != null && image.enabled)
        {
            sources.Add(image);
        }
    }

    private static GameObject CreateClone(UnityEngine.UI.Image source, float offsetY, int lane)
    {
        RectTransform sourceRect = source.rectTransform;
        var cloneObject = new GameObject(
            $"{source.name}_Lane{lane}",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(UnityEngine.UI.Image));
        RectTransform rect = (RectTransform)cloneObject.transform;
        rect.SetParent(sourceRect.parent, false);
        rect.SetSiblingIndex(sourceRect.GetSiblingIndex());
        rect.anchorMin = sourceRect.anchorMin;
        rect.anchorMax = sourceRect.anchorMax;
        rect.pivot = sourceRect.pivot;
        rect.sizeDelta = sourceRect.sizeDelta;
        rect.localScale = sourceRect.localScale;
        rect.localRotation = sourceRect.localRotation;
        rect.anchoredPosition = sourceRect.anchoredPosition + new Vector2(0f, offsetY);

        UnityEngine.UI.Image image = cloneObject.GetComponent<UnityEngine.UI.Image>();
        image.sprite = source.sprite;
        image.color = source.color;
        image.material = source.material;
        image.type = source.type;
        image.preserveAspect = source.preserveAspect;
        image.raycastTarget = false;
        return cloneObject;
    }
}
