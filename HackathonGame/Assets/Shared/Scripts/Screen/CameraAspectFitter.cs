using UnityEngine;

/// <summary>
/// 画面が想定より縦長（横幅が狭い）端末でも、左右が切れないように視野を広げる。
/// 透視投影なら縦の視野角、平行投影ならサイズを、想定アスペクト比での横の見え幅が保たれるよう調整する。
/// 想定より横長の端末では元の値のまま（左右に余白が見えるだけ）。
/// </summary>
[RequireComponent(typeof(Camera))]
public sealed class CameraAspectFitter : MonoBehaviour
{
    [SerializeField]
    [Tooltip("レイアウトを組んだときの横 / 縦。iPhone SE など、これより狭い画面で視野を広げる。")]
    private float _designAspect = 2256f / 1179f;

    private Camera _camera;
    private float _baseFieldOfView;
    private float _baseOrthographicSize;
    private float _appliedAspect = -1f;

    private void Awake()
    {
        _camera = GetComponent<Camera>();
        _baseFieldOfView = _camera.fieldOfView;
        _baseOrthographicSize = _camera.orthographicSize;
        Apply();
    }

    private void LateUpdate()
    {
        if (!Mathf.Approximately(_camera.aspect, _appliedAspect))
        {
            Apply();
        }
    }

    private void Apply()
    {
        float aspect = _camera.aspect;
        _appliedAspect = aspect;
        float widen = aspect > 0f && aspect < _designAspect ? _designAspect / aspect : 1f;
        if (_camera.orthographic)
        {
            _camera.orthographicSize = _baseOrthographicSize * widen;
            return;
        }

        float halfRad = _baseFieldOfView * 0.5f * Mathf.Deg2Rad;
        _camera.fieldOfView = 2f * Mathf.Atan(Mathf.Tan(halfRad) * widen) * Mathf.Rad2Deg;
    }
}
