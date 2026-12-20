using R3;
using UnityEngine;

/// <summary>
/// ノイズ図鑑画面の Presenter。収集記録から Model を作り、カード選択と詳細表示をつなぐ。
/// </summary>
public sealed class NoiseBookPresenter : MonoBehaviour
{
    [SerializeField]
    private NoiseBookCatalogSO _catalog;

    [SerializeField]
    private NoiseBookView _view;

    [Header("Back Button Slide-In（合成所と同じ演出）")]
    [SerializeField]
    private float _backSlideInOffsetX = 600f;

    [SerializeField]
    private float _backSlideInDuration = 0.45f;

    [SerializeField]
    [Range(1f, 6f)]
    private float _backSlideInEaseOutPower = 3f;

    private NoiseBookModel _model;
    private UIButtonSlideInEntryAnimator _backSlideIn;

    private void Awake()
    {
        if (_catalog == null)
        {
            Debug.LogError("[NoiseBookPresenter] _catalog が未設定です。", this);
        }

        if (_view == null)
        {
            Debug.LogError("[NoiseBookPresenter] _view が未設定です。", this);
        }
    }

    private void Start()
    {
        if (_view == null)
        {
            return;
        }

        // 戻るボタンは図鑑データが無くても必ず使えるようにする
        _view.OnBackClicked.Subscribe(_ => SceneTransferManager.Instance.GoBack()).AddTo(this);
        if (_catalog == null)
        {
            return;
        }

        PrepareBackButtonSlideIn();

        _model = new NoiseBookModel(_catalog);
        if (_model.Entries.Count > _view.CardCount)
        {
            Debug.LogWarning(
                $"[NoiseBookPresenter] 図鑑 {_model.Entries.Count} 件に対しカードが {_view.CardCount} 枚しかありません。",
                this);
        }

        // カードが足りなければ増やす
        _view.EnsureCardCount(_model.Entries.Count);
        _view.ShowEntries(_model.Entries);
        _view.SetProgress(_model.DiscoveredCount, _model.DefeatedCount, _model.Entries.Count);

        // 選択変更 → カード強調と詳細欄（初回は演出なし）
        bool firstSelection = true;
        _model.SelectedIndex
            .Subscribe(index =>
            {
                _view.SetSelected(index, animate: !firstSelection);
                if (index < _model.Entries.Count)
                {
                    _view.ShowDetail(_model.Entries[index]);
                }

                firstSelection = false;
            })
            .AddTo(this);

        _view.OnCardClicked().Subscribe(_model.Select).AddTo(this);

        _view.PlayEntryAnimation();
        if (_backSlideIn != null)
        {
            StartCoroutine(_backSlideIn.PlaySlideIn());
        }
    }

    private void OnDestroy()
    {
        _model?.Dispose();
    }

    private void PrepareBackButtonSlideIn()
    {
        if (_view.BackButton == null)
        {
            return;
        }

        if (!_view.BackButton.TryGetComponent(out _backSlideIn))
        {
            _backSlideIn = _view.BackButton.gameObject.AddComponent<UIButtonSlideInEntryAnimator>();
        }

        _backSlideIn.SetTarget(_view.BackButton);
        _backSlideIn.ConfigureSlideFromLeft(_backSlideInOffsetX, _backSlideInDuration, _backSlideInEaseOutPower, fromLeft: true);
        _backSlideIn.PrepareOffScreenLeft();
    }
}
