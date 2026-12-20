using R3;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// ポップアップ表示中に画面のどこか（ポップアップ外）をタップしたら閉じるための受け皿。
/// Button にすると押下フィードバックの自動付与で色が変わってしまうため、クリックだけを拾う。
/// </summary>
[RequireComponent(typeof(Graphic))]
public sealed class PopupDismissArea : MonoBehaviour, IPointerClickHandler
{
    private readonly Subject<Unit> _clicked = new Subject<Unit>();

    /// <summary>タップされた。</summary>
    public Observable<Unit> OnClicked => _clicked;

    public void OnPointerClick(PointerEventData eventData)
    {
        _clicked.OnNext(Unit.Default);
    }

    private void OnDestroy()
    {
        _clicked.Dispose();
    }
}
