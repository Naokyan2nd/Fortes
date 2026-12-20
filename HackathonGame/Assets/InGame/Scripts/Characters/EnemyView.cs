using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using R3;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// 敵1体分のスプライト・タップ通知・選択マーカー・HPスライダー同期（プレハブ用）。
/// </summary>
[RequireComponent(typeof(BoxCollider2D))]
[RequireComponent(typeof(SpriteRenderer))]
public sealed class EnemyView : MonoBehaviour, IPointerDownHandler
{
    private const int BaseLayer = 0;

    [Header("Character animation")]
    [SerializeField]
    private Animator _animator;

    [SerializeField]
    [Min(0f)]
    [Tooltip("isAttacking 発火から Trail 発射までの秒数。")]
    private float _attackTrailDelaySeconds = 0.28f;

    [SerializeField]
    [Tooltip("被弾アニメ再生時は横パンチ DOTween をスキップする。")]
    private bool _suppressHitPunchWhenAnimated = true;

    [Header("Floating text")]
    [SerializeField]
    [Tooltip("未設定時は SpriteRenderer.bounds の上端中央。")]
    private Transform _floatingTextAnchor;

    [Header("Turn approach (DQ-style hop)")]
    [SerializeField]
    private float _turnJumpHeight = 0.35f;

    [SerializeField]
    [Tooltip("1段（上がりまたは下り）の秒数。2回ジャンプなら合計 4 区間分かかります。")]
    private float _turnJumpHalfDuration = 0.12f;

    [SerializeField]
    [Min(1)]
    private int _turnJumpCount = 2;

    [Header("Hit (player attack)")]
    [SerializeField]
    private float _hitPunchStrength = 0.18f;

    [SerializeField]
    private float _hitPunchDuration = 0.35f;

    [SerializeField]
    [Min(0)]
    private int _hitPunchVibrato = 10;

    [SerializeField]
    [Range(0f, 1f)]
    private float _hitPunchElasticity = 0.45f;

    [SerializeField]
    private SpriteRenderer _spriteRenderer;

    [SerializeField]
    private GameObject _targetMarker;

    [SerializeField]
    private HpReactiveSliderBinder _hpSliderBinder;

    [Header("Player attack hit point")]
    [SerializeField]
    [Tooltip("プレイヤー攻撃 Trail の着弾点（子 CombatHitPoint 推奨）。未設定時は子名検索、なければ bounds 中心相当。")]
    private Transform _enemyCombatHitPoint;

    [Header("Attack trail (dark orb)")]
    [SerializeField]
    [Tooltip("闇の球の出現位置。未設定時はスプライト bounds 中心。")]
    private Transform _attackTrailEmitPoint;

    [SerializeField]
    private GameObject _attackTrailPrefab;

    [SerializeField]
    [Min(0.1f)]
    private float _attackTrailSpeed = 6f;

    [SerializeField]
    [Min(0f)]
    private float _attackTrailDurationMin = 0.2f;

    [SerializeField]
    [Min(0f)]
    private float _attackTrailDurationMax = 1.5f;

    [SerializeField]
    private Ease _attackTrailArrivalEase = Ease.Linear;

    [SerializeField]
    [Min(0f)]
    private float _attackTrailDestroyDelay = 0.15f;

    [Header("Defeat")]
    [SerializeField]
    [Min(0f)]
    private float _defeatPopDuration = 0.08f;

    [SerializeField]
    private float _defeatPopScale = 1.12f;

    [SerializeField]
    [Min(0f)]
    private float _defeatFadeDuration = 0.45f;

    [SerializeField]
    private float _defeatSinkDistance = 0.3f;

    [Header("Sprite glitch desync")]
    [SerializeField]
    [Tooltip("スロットごとに _GlitchPahse へ加算する時間オフセット。")]
    private float _glitchPhasePerSlot = 2.17f;

    private static readonly int GlitchPhaseId = Shader.PropertyToID("_GlitchPahse");

    private EnemyModel _model;
    private MaterialPropertyBlock _materialPropertyBlock;
    private GameObject _activeAttackTrailInstance;
    private SpriteRenderer _displaySpriteRenderer;
    private bool _staticSprite;
    private IDisposable _selectionSubscription;
    private readonly Subject<int> _tapped = new Subject<int>();

    private void Awake()
    {
        if (_spriteRenderer == null)
        {
            _spriteRenderer = GetComponent<SpriteRenderer>();
        }

        BoxCollider2D boxCollider2D = GetComponent<BoxCollider2D>();
        if (_spriteRenderer == null || boxCollider2D == null)
        {
            Debug.LogError("[EnemyView] SpriteRenderer / BoxCollider2D が不正です。", this);
        }

        if (_targetMarker != null)
        {
            _targetMarker.SetActive(false);
            DisableRaycastOnMarkerHierarchy(_targetMarker);
        }

        if (_enemyCombatHitPoint == null)
        {
            _enemyCombatHitPoint = transform.Find("CombatHitPoint");
        }

        ResolveCharacterAnimator();
        EnsureCharacterVisualBindings();
    }

    private void OnDestroy()
    {
        KillVisualTweens();
        DestroyActiveAttackTrailImmediate();
        ClearSelectionBind();
        if (_hpSliderBinder != null)
        {
            _hpSliderBinder.Unbind();
        }

        _tapped.Dispose();
    }

    /// <summary>スロット番号（モデルから取得）。</summary>
    public int SlotIndex => _model != null ? _model.SlotIndex : -1;

    /// <summary>FloatingText 用ワールドアンカー。</summary>
    public Transform FloatingTextAnchor => _floatingTextAnchor != null ? _floatingTextAnchor : transform;

    /// <summary>プレイヤー攻撃 Trail の着弾 Transform。</summary>
    public Transform EnemyCombatHitPoint => ResolveEnemyCombatHitPoint();

    /// <summary>FloatingText スポーン位置（ワールド）。</summary>
    public Vector3 GetFloatingTextWorldPosition()
    {
        if (_floatingTextAnchor != null)
        {
            return _floatingTextAnchor.position;
        }

        SpriteRenderer boundsSource = ResolveBoundsSpriteRenderer();
        if (boundsSource == null)
        {
            return transform.position;
        }

        Bounds bounds = boundsSource.bounds;
        return new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
    }

    /// <summary>敵がタップされた通知（生存時のみ）。</summary>
    public Observable<int> OnTapped => _tapped;

    /// <summary>
    /// モデルを差し替える（nullで非表示）。
    /// </summary>
    /// <param name="model">敵モデル。</param>
    public void Setup(EnemyModel model)
    {
        KillVisualTweens();
        ClearSelectionBind();
        if (_hpSliderBinder != null)
        {
            _hpSliderBinder.Unbind();
        }

        _model = model;
        if (model == null)
        {
            gameObject.SetActive(false);
            return;
        }

        EnemyDataSO data = model.Data;
        if (data != null && data.Sprite != null && data.StaticSpriteHeight > 0f)
        {
            UseStaticSprite(data.Sprite, data.StaticSpriteHeight);
        }

        ResolveCharacterAnimator();
        EnsureCharacterVisualBindings();
        RefreshAnimatorPlayback();

        gameObject.SetActive(true);
        if (data != null && data.Sprite != null && !HasAnimator && !_staticSprite)
        {
            _spriteRenderer.sprite = data.Sprite;
        }

        ApplyPerEnemyGlitchPhase(model);

        if (_hpSliderBinder != null)
        {
            _hpSliderBinder.Bind(model.CurrentHp, model.MaxHp);
        }

        _selectionSubscription = model.IsSelected.Subscribe(OnSelectedChanged);
        OnSelectedChanged(model.IsSelected.Value);
    }

    /// <summary>
    /// 共有マテリアルでもグリッチのタイミングが揃わないよう、敵ごとに時間オフセットを渡す。
    /// </summary>
    private void ApplyPerEnemyGlitchPhase(EnemyModel model)
    {
        float phase = model.SlotIndex * _glitchPhasePerSlot;
        string enemyId = model.Data != null ? model.Data.EnemyId : null;
        if (!string.IsNullOrEmpty(enemyId))
        {
            phase += (enemyId.GetHashCode() & 0xFFFF) * 0.0001f;
        }

        _materialPropertyBlock ??= new MaterialPropertyBlock();
        SpriteRenderer[] targets = ResolveGlitchSpriteRenderers();
        for (int i = 0; i < targets.Length; i++)
        {
            SpriteRenderer target = targets[i];
            if (target == null)
            {
                continue;
            }

            target.GetPropertyBlock(_materialPropertyBlock);
            _materialPropertyBlock.SetFloat(GlitchPhaseId, phase);
            target.SetPropertyBlock(_materialPropertyBlock);
        }
    }

    /// <summary>
    /// 撃破演出（ポーズ停止 → 一瞬膨らむ → 沈みながらフェード）後に自身を Destroy する。
    /// </summary>
    public void PlayDefeatAndDestroy()
    {
        KillVisualTweens();
        DestroyActiveAttackTrailImmediate();
        ClearSelectionBind();

        if (_targetMarker != null)
        {
            _targetMarker.SetActive(false);
        }

        if (_hpSliderBinder != null)
        {
            _hpSliderBinder.Unbind();
            if (_hpSliderBinder.transform.IsChildOf(transform))
            {
                _hpSliderBinder.gameObject.SetActive(false);
            }
        }

        BoxCollider2D boxCollider2D = GetComponent<BoxCollider2D>();
        if (boxCollider2D != null)
        {
            boxCollider2D.enabled = false;
        }

        if (_animator != null)
        {
            _animator.speed = 0f;
        }

        Vector3 baseScale = transform.localScale;
        Sequence defeat = DOTween.Sequence().SetLink(gameObject);
        defeat.Append(transform.DOScale(baseScale * _defeatPopScale, _defeatPopDuration).SetEase(Ease.OutQuad));
        defeat.Append(transform.DOScale(baseScale * 0.85f, _defeatFadeDuration).SetEase(Ease.InQuad));
        defeat.Join(transform.DOLocalMoveY(transform.localPosition.y - _defeatSinkDistance, _defeatFadeDuration)
            .SetEase(Ease.InQuad));

        SpriteRenderer[] renderers = ResolveGlitchSpriteRenderers();
        for (int i = 0; i < renderers.Length; i++)
        {
            SpriteRenderer target = renderers[i];
            if (target == null)
            {
                continue;
            }

            Color startColor = target.color;
            defeat.Join(DOTween.To(
                    () => target.color.a,
                    alpha => target.color = new Color(startColor.r, startColor.g, startColor.b, alpha),
                    0f,
                    _defeatFadeDuration)
                .SetEase(Ease.InQuad));
        }

        defeat.OnComplete(() => Destroy(gameObject));
    }

    /// <summary>
    /// ターン開始時の近づき（Y方向に複数回ジャンプ）→ 攻撃モーション（isAttacking）→ Trail 遅延まで。
    /// </summary>
    public async UniTask PlayAttackFxAsync(CancellationToken token)
    {
        KillVisualTweens();
        Vector3 baseLocal = transform.localPosition;
        Sequence hop = DOTween.Sequence();
        for (int j = 0; j < _turnJumpCount; j++)
        {
            hop.Append(transform.DOLocalMoveY(baseLocal.y + _turnJumpHeight, _turnJumpHalfDuration).SetEase(Ease.OutQuad));
            hop.Append(transform.DOLocalMoveY(baseLocal.y, _turnJumpHalfDuration).SetEase(Ease.InQuad));
        }

        await WaitTweenAsync(hop, token);
        transform.localPosition = baseLocal;
        await PlayAttackWindupAsync(token);
    }

    /// <summary>攻撃モーション（isAttacking）開始から Trail 遅延まで。</summary>
    public async UniTask PlayAttackWindupAsync(CancellationToken token)
    {
        if (!HasAnimator)
        {
            if (_staticSprite)
            {
                // 静止画だけの敵は前へ踏み込んで戻る
                Vector3 baseLocal = transform.localPosition;
                Sequence lunge = DOTween.Sequence();
                lunge.Append(transform.DOLocalMoveX(baseLocal.x + 0.25f, 0.12f).SetEase(Ease.OutQuad));
                lunge.Append(transform.DOLocalMoveX(baseLocal.x - 0.6f, 0.12f).SetEase(Ease.InQuad));
                lunge.Append(transform.DOLocalMoveX(baseLocal.x, 0.25f).SetEase(Ease.OutQuad));
                await WaitTweenAsync(lunge, token);
            }

            return;
        }

        FireTrigger(EnemyAnimatorTriggers.Attacking);
        if (_attackTrailDelaySeconds > 0f)
        {
            await UniTask.Delay(TimeSpan.FromSeconds(_attackTrailDelaySeconds), cancellationToken: token);
        }
    }

    /// <summary>
    /// 闇の球 Trail をプレイヤー着弾点へ直進させ、到達まで待機する。
    /// </summary>
    public async UniTask PlayAttackTrailToPlayerAsync(Transform playerCombatHitPoint, CancellationToken token)
    {
        if (_attackTrailPrefab == null)
        {
            Debug.LogWarning("[EnemyView] Attack Trail Prefab が未設定のためスキップします。", this);
            return;
        }

        Vector3 startWorld = GetAttackTrailEmitWorldPosition();
        Vector3 endWorld = playerCombatHitPoint != null
            ? playerCombatHitPoint.position
            : startWorld;
        float distance = Vector3.Distance(startWorld, endWorld);
        if (distance < 0.001f)
        {
            return;
        }

        float duration = distance / _attackTrailSpeed;
        if (_attackTrailDurationMax > 0f)
        {
            duration = Mathf.Min(duration, _attackTrailDurationMax);
        }

        if (_attackTrailDurationMin > 0f)
        {
            duration = Mathf.Max(duration, _attackTrailDurationMin);
        }

        DestroyActiveAttackTrailImmediate();
        GameObject trailInstance = AttackTrailPool.Rent(
            _attackTrailPrefab,
            startWorld,
            Quaternion.identity);
        if (trailInstance == null)
        {
            return;
        }

        _activeAttackTrailInstance = trailInstance;
        ApplyTrailFacing2D(trailInstance.transform, endWorld - startWorld);

        Tweener moveTween = trailInstance.transform
            .DOMove(endWorld, duration)
            .SetEase(_attackTrailArrivalEase);

        bool cancelled = false;
        try
        {
            await WaitTweenAsync(moveTween, token);
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
        }
        finally
        {
            if (trailInstance != null)
            {
                trailInstance.transform.DOKill(false);
            }
        }

        if (cancelled || token.IsCancellationRequested)
        {
            DestroyActiveAttackTrailImmediate();
            return;
        }

        if (_activeAttackTrailInstance == trailInstance)
        {
            _activeAttackTrailInstance = null;
        }

        FadeOutAndDestroyTrailAsync(trailInstance, destroyCancellationToken: CancellationToken.None).Forget();
    }

    /// <summary>
    /// プレイヤー攻撃の着弾 VFX（SkillData のプレハブを CombatHitPoint の子に生成。Play On Awake 任せ）。
    /// </summary>
    /// <summary>プレイヤーの攻撃が当たる点（ワールド座標）。</summary>
    public Vector3 GetCombatHitWorldPosition()
    {
        return ResolveEnemyCombatHitPoint().position;
    }

    public void SpawnAttackHitVfx(GameObject prefab, float destroyDelay)
    {
        if (prefab == null)
        {
            return;
        }

        Transform anchor = ResolveEnemyCombatHitPoint();
        GameObject instance = Instantiate(prefab, anchor);
        instance.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        DestroyAttackHitVfxAfterDelayAsync(instance, destroyDelay, CancellationToken.None).Forget();
    }

    /// <summary>
    /// プレイヤー攻撃ヒット時の被弾モーション（isReceivingDamage）または横パンチ。
    /// </summary>
    public async UniTask PlayHitFxAsync(CancellationToken token)
    {
        if (!IsViewAliveForFx())
        {
            return;
        }

        bool useAnimator = HasAnimator;
        if (useAnimator)
        {
            FireTrigger(EnemyAnimatorTriggers.ReceivingDamage);
        }

        bool suppressPunch = useAnimator && _suppressHitPunchWhenAnimated;
        if (suppressPunch)
        {
            await WaitForStateCompleteAsync(BaseLayer, EnemyAnimatorStateNames.ReceiveDamage, token);
            return;
        }

        KillVisualTweens();
        if (!IsViewAliveForFx())
        {
            return;
        }

        Tweener punch = transform.DOPunchPosition(
            new Vector3(_hitPunchStrength, 0f, 0f),
            _hitPunchDuration,
            _hitPunchVibrato,
            _hitPunchElasticity);
        await WaitTweenAsync(punch, token);
    }

    private bool IsViewAliveForFx()
    {
        return this != null && ResolveBoundsSpriteRenderer() != null;
    }

    /// <summary>
    /// プレハブのアニメーション（PSB）を隠し、根元の SpriteRenderer に静止画を出す。
    /// 絵は指定の高さに合わせ（ほかの敵と同じく中心が基準）、当たり判定も絵に合わせる。
    /// </summary>
    private void UseStaticSprite(Sprite source, float worldHeight)
    {
        _staticSprite = true;
        Animator[] animators = GetComponentsInChildren<Animator>(true);
        for (int i = 0; i < animators.Length; i++)
        {
            if (animators[i] != null && (_targetMarker == null || !animators[i].transform.IsChildOf(_targetMarker.transform)))
            {
                animators[i].gameObject.SetActive(false);
            }
        }

        _animator = null;
        // 根元の SpriteRenderer はプレハブでマテリアルが空（そのままだと真っ紫になる）なので、
        // 隠すアニメーションの絵が使っているマテリアル（グリッチなど）を引き継ぐ
        Material material = null;
        SpriteRenderer[] renderers = GetComponentsInChildren<SpriteRenderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            SpriteRenderer r = renderers[i];
            if (r != _spriteRenderer && (_targetMarker == null || !r.transform.IsChildOf(_targetMarker.transform)))
            {
                if (material == null && r.sharedMaterial != null)
                {
                    material = r.sharedMaterial;
                }

                r.enabled = false;
            }
        }

        if (_spriteRenderer.sharedMaterial == null)
        {
            _spriteRenderer.sharedMaterial = material != null ? material : new Material(Shader.Find("Sprites/Default"));
        }

        // 高さを合わせた絵を作り直す
        Texture2D texture = source.texture;
        float pixelsPerUnit = source.rect.height / Mathf.Max(0.1f, worldHeight);
        Sprite sprite = Sprite.Create(texture, source.rect, new Vector2(0.5f, 0.5f), pixelsPerUnit);
        _spriteRenderer.drawMode = SpriteDrawMode.Simple;
        _spriteRenderer.sprite = sprite;
        _spriteRenderer.enabled = true;
        _spriteRenderer.color = Color.white;

        if (TryGetComponent(out BoxCollider2D box))
        {
            Bounds bounds = sprite.bounds;
            box.offset = bounds.center;
            box.size = bounds.size * 0.8f;
        }

        BringTargetMarkerToFront();
    }

    // 部品に分けた絵は根元より大きい描画順で重なるので、選択マーカーをそのさらに手前へ出す（ほかの敵と同じく体の前に見せる）
    private void BringTargetMarkerToFront()
    {
        if (_targetMarker == null)
        {
            return;
        }

        int bodyLayer = _spriteRenderer.sortingLayerID;
        int bodyLayerValue = SortingLayer.GetLayerValueFromID(bodyLayer);
        int bodyFront = _spriteRenderer.sortingOrder;
        foreach (SpriteRenderer r in GetComponentsInChildren<SpriteRenderer>(true))
        {
            if (!r.transform.IsChildOf(_targetMarker.transform) && r.sortingLayerID == bodyLayer)
            {
                bodyFront = Mathf.Max(bodyFront, r.sortingOrder);
            }
        }

        // 体より手前の描画レイヤーにあるものはそのまま。同じか奥のレイヤーのものだけ体の手前へ寄せる（並び順は保つ）
        var renderers = new List<Renderer>();
        foreach (Renderer r in _targetMarker.GetComponentsInChildren<Renderer>(true))
        {
            if (SortingLayer.GetLayerValueFromID(r.sortingLayerID) <= bodyLayerValue)
            {
                renderers.Add(r);
            }
        }

        var canvases = new List<Canvas>();
        foreach (Canvas c in _targetMarker.GetComponentsInChildren<Canvas>(true))
        {
            if (c.renderMode == RenderMode.WorldSpace && SortingLayer.GetLayerValueFromID(c.sortingLayerID) <= bodyLayerValue)
            {
                canvases.Add(c);
            }
        }

        int markerBack = int.MaxValue;
        foreach (Renderer r in renderers)
        {
            markerBack = Mathf.Min(markerBack, r.sortingLayerID == bodyLayer ? r.sortingOrder : int.MinValue);
        }

        foreach (Canvas c in canvases)
        {
            markerBack = Mathf.Min(markerBack, c.sortingLayerID == bodyLayer ? c.sortingOrder : int.MinValue);
        }

        if (markerBack == int.MaxValue || markerBack > bodyFront)
        {
            return;
        }

        int baseOrder = markerBack == int.MinValue ? 0 : markerBack;
        foreach (Renderer r in renderers)
        {
            int relative = r.sortingLayerID == bodyLayer ? r.sortingOrder - baseOrder : 0;
            r.sortingLayerID = bodyLayer;
            r.sortingOrder = bodyFront + 1 + Mathf.Max(0, relative);
        }

        foreach (Canvas c in canvases)
        {
            int relative = c.sortingLayerID == bodyLayer ? c.sortingOrder - baseOrder : 0;
            c.overrideSorting = true;
            c.sortingLayerID = bodyLayer;
            c.sortingOrder = bodyFront + 1 + Mathf.Max(0, relative);
        }
    }

    private bool HasAnimator => _animator != null && _animator.isActiveAndEnabled;

    /// <summary>
    /// PSB 差し替え後に Animator / 表示スプライトを再接続する。
    /// </summary>
    private void EnsureCharacterVisualBindings()
    {
        if (_animator != null)
        {
            _displaySpriteRenderer = FindPrimarySpriteRenderer(_animator.gameObject);
        }
        else
        {
            _displaySpriteRenderer = null;
            if (_spriteRenderer != null && _spriteRenderer.enabled)
            {
                _displaySpriteRenderer = _spriteRenderer;
            }
            else
            {
                _displaySpriteRenderer = FindPrimarySpriteRenderer(gameObject);
            }
        }
    }

    private void RefreshAnimatorPlayback()
    {
        if (_animator == null)
        {
            return;
        }

        _animator.enabled = true;
        _animator.Rebind();
        _animator.Update(0f);
    }

    private SpriteRenderer ResolveBoundsSpriteRenderer()
    {
        if (_displaySpriteRenderer != null)
        {
            return _displaySpriteRenderer;
        }

        return _spriteRenderer;
    }

    private SpriteRenderer[] ResolveGlitchSpriteRenderers()
    {
        if (_animator != null)
        {
            return _animator.GetComponentsInChildren<SpriteRenderer>(true);
        }

        return _spriteRenderer != null ? new[] { _spriteRenderer } : Array.Empty<SpriteRenderer>();
    }

    private static SpriteRenderer FindPrimarySpriteRenderer(GameObject visualRoot)
    {
        if (visualRoot == null)
        {
            return null;
        }

        SpriteRenderer onRoot = visualRoot.GetComponent<SpriteRenderer>();
        if (onRoot != null && onRoot.enabled && onRoot.sprite != null)
        {
            return onRoot;
        }

        SpriteRenderer[] renderers = visualRoot.GetComponentsInChildren<SpriteRenderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            SpriteRenderer candidate = renderers[i];
            if (candidate != null && candidate.enabled && candidate.sprite != null)
            {
                return candidate;
            }
        }

        return renderers.Length > 0 ? renderers[0] : null;
    }

    /// <summary>
    /// 攻撃クリップ用 Animator を解決する（PSB 子オブジェクト上の Enemy.controller / Elite.controller 等）。
    /// ルートの TargetMarker 用 Animator は isAttacking を持たないため除外する。
    /// </summary>
    private void ResolveCharacterAnimator()
    {
        if (_staticSprite)
        {
            _animator = null;
            return;
        }

        if (_animator != null && EnemyAnimatorTriggers.HasAttackTrigger(_animator))
        {
            return;
        }

        Animator[] animators = GetComponentsInChildren<Animator>(true);
        for (int i = 0; i < animators.Length; i++)
        {
            Animator candidate = animators[i];
            if (candidate != null && EnemyAnimatorTriggers.HasAttackTrigger(candidate))
            {
                _animator = candidate;
                return;
            }
        }

        if (_animator != null && !EnemyAnimatorTriggers.HasAttackTrigger(_animator))
        {
            _animator = null;
        }
    }

    private void FireTrigger(string triggerName)
    {
        if (_animator == null)
        {
            return;
        }

        _animator.ResetTrigger(triggerName);
        _animator.SetTrigger(triggerName);
    }

    private UniTask WaitForStateCompleteAsync(int layer, string stateName, CancellationToken token)
    {
        return HasAnimator
            ? AnimatorStateWait.WaitForStateCompleteAsync(_animator, layer, stateName, token)
            : UniTask.CompletedTask;
    }

    private async UniTask DestroyAttackHitVfxAfterDelayAsync(
        GameObject instance,
        float destroyDelay,
        CancellationToken token)
    {
        if (instance == null)
        {
            return;
        }

        if (destroyDelay > 0f)
        {
            await UniTask.Delay(TimeSpan.FromSeconds(destroyDelay), cancellationToken: token);
        }

        if (instance == null)
        {
            return;
        }

        ParticleSystem[] particleSystems = instance.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < particleSystems.Length; i++)
        {
            particleSystems[i].Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        Destroy(instance);
    }

    /// <inheritdoc />
    public void OnPointerDown(PointerEventData eventData)
    {
        if (_model == null || !_model.IsAlive())
        {
            return;
        }

        _tapped.OnNext(_model.SlotIndex);
    }

    private Transform ResolveEnemyCombatHitPoint()
    {
        if (_enemyCombatHitPoint != null)
        {
            return _enemyCombatHitPoint;
        }

        Transform found = transform.Find("CombatHitPoint");
        if (found != null)
        {
            return found;
        }

        return transform;
    }

    private Vector3 GetAttackTrailEmitWorldPosition()
    {
        if (_attackTrailEmitPoint != null)
        {
            return _attackTrailEmitPoint.position;
        }

        SpriteRenderer boundsSource = ResolveBoundsSpriteRenderer();
        if (boundsSource != null)
        {
            return boundsSource.bounds.center;
        }

        return transform.position;
    }

    private static void ApplyTrailFacing2D(Transform trailTransform, Vector3 direction)
    {
        if (direction.sqrMagnitude < 0.0001f)
        {
            return;
        }

        float angleZ = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        trailTransform.rotation = Quaternion.Euler(0f, 0f, angleZ);
    }

    private async UniTask FadeOutAndDestroyTrailAsync(GameObject trailInstance, CancellationToken destroyCancellationToken)
    {
        if (trailInstance == null)
        {
            return;
        }

        ParticleSystem[] particleSystems = trailInstance.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < particleSystems.Length; i++)
        {
            particleSystems[i].Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        if (_attackTrailDestroyDelay > 0f)
        {
            try
            {
                await UniTask.Delay(
                    TimeSpan.FromSeconds(_attackTrailDestroyDelay),
                    cancellationToken: destroyCancellationToken);
            }
            catch (OperationCanceledException)
            {
                AttackTrailPool.Return(trailInstance);
                throw;
            }
        }

        AttackTrailPool.Return(trailInstance);
    }

    private void DestroyActiveAttackTrailImmediate()
    {
        if (_activeAttackTrailInstance == null)
        {
            return;
        }

        GameObject trail = _activeAttackTrailInstance;
        _activeAttackTrailInstance = null;
        AttackTrailPool.Return(trail);
    }

    private void KillVisualTweens()
    {
        transform.DOKill(false);
        if (_animator != null)
        {
            _animator.transform.DOKill(false);
        }

        if (_spriteRenderer != null)
        {
            _spriteRenderer.DOKill(false);
        }

        if (_displaySpriteRenderer != null && _displaySpriteRenderer != _spriteRenderer)
        {
            _displaySpriteRenderer.DOKill(false);
        }
    }

    private static async UniTask WaitTweenAsync(Tween tween, CancellationToken token)
    {
        if (tween == null)
        {
            return;
        }

        UniTaskCompletionSource utcs = new UniTaskCompletionSource();
        tween.OnComplete(() => utcs.TrySetResult());
        tween.OnKill(() => utcs.TrySetResult());
        await utcs.Task.AttachExternalCancellation(token);
    }

    private void OnSelectedChanged(bool selected)
    {
        if (_targetMarker != null)
        {
            _targetMarker.SetActive(selected);
        }
    }

    /// <summary>
    /// マーカーが敵本体の当たり判定を遮らないようにする。
    /// </summary>
    private static void DisableRaycastOnMarkerHierarchy(GameObject markerRoot)
    {
        Collider2D[] colliders = markerRoot.GetComponentsInChildren<Collider2D>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            colliders[i].enabled = false;
        }
    }

    private void ClearSelectionBind()
    {
        if (_selectionSubscription != null)
        {
            _selectionSubscription.Dispose();
            _selectionSubscription = null;
        }
    }
}
