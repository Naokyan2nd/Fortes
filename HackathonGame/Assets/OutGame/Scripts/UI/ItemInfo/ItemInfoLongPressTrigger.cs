using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// アイコンの長押しでアイテム情報ポップアップを出す。
/// 長押しが成立したときは、そのタップの通常クリック（装備変更など）を発火させない。
/// </summary>
[RequireComponent(typeof(Image))]
public sealed class ItemInfoLongPressTrigger : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    public enum SourceKind
    {
        /// <summary>衣装・CD アイコン（オブジェクト名で装備を特定）。</summary>
        OutfitIcon,

        /// <summary>リザルトの報酬素材アイコン（スプライト名でレア度を判定）。</summary>
        RewardMaterial,
    }

    [SerializeField]
    private ItemInfoPopupPresenter _presenter;

    [SerializeField]
    private SourceKind _sourceKind;

    [SerializeField]
    [Min(0.1f)]
    private float _holdSeconds = 0.45f;

    [SerializeField]
    [Min(1f)]
    [Tooltip("押している間にこれ以上指が動いたら長押しを取り消す（EventSystem のドラッグ閾値に対する倍率）。")]
    private float _cancelMoveThresholdScale = 2f;

    private Image _icon;
    private PointerEventData _pressEvent;
    private Vector2 _pressPosition;
    private float _pressStartTime;
    private bool _fired;

    private void Awake()
    {
        _icon = GetComponent<Image>();
        if (_presenter == null)
        {
            Debug.LogError("[ItemInfoLongPressTrigger] _presenter が未設定です。", this);
        }
    }

    private void OnDisable()
    {
        _pressEvent = null;
    }

    private void Update()
    {
        if (_pressEvent == null || _fired)
        {
            return;
        }

        // タッチでは押下直後に PointerExit が来ることがあるため、離脱判定は実際の移動量で行う
        if (HasMovedBeyondThreshold())
        {
            _pressEvent = null;
            return;
        }

        if (Time.unscaledTime - _pressStartTime < _holdSeconds)
        {
            return;
        }

        _fired = true;
        // 指を離したときの onClick を抑止する
        _pressEvent.eligibleForClick = false;
        Show();
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        _pressEvent = eventData;
        _pressPosition = eventData.position;
        _pressStartTime = Time.unscaledTime;
        _fired = false;
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        _pressEvent = null;
    }

    private bool HasMovedBeyondThreshold()
    {
        EventSystem eventSystem = EventSystem.current;
        float threshold = (eventSystem != null ? eventSystem.pixelDragThreshold : 10f) * _cancelMoveThresholdScale;
        return (_pressEvent.position - _pressPosition).sqrMagnitude > threshold * threshold;
    }

    private void Show()
    {
        if (_presenter == null)
        {
            return;
        }

        if (_sourceKind == SourceKind.RewardMaterial)
        {
            _presenter.ShowRewardMaterial(_icon);
        }
        else
        {
            _presenter.ShowOutfitIcon(_icon);
        }
    }
}
