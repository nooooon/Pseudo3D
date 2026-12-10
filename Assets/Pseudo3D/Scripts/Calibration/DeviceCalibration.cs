using UnityEngine;

namespace Pseudo3D.Calibration
{
    /// <summary>
    /// 機種ごとの実測キャリブレーション値（Screen.dpi は信用しない）。
    /// 端末内に保存した上書き値は将来 CalibrationStore で読み込む（M1 残作業）。
    /// </summary>
    [CreateAssetMenu(menuName = "Pseudo3D/Device Calibration", fileName = "DeviceCalibration")]
    public class DeviceCalibration : ScriptableObject
    {
        [Tooltip("機種名（表示用）")]
        public string deviceName = "Lenovo Tab K11 Plus";

        [Header("表示領域の実寸（横向き, m）— ノギスで実測して置き換えること")]
        [Tooltip("11.45インチ 5:3 からの計算値 0.2494m。要実測")]
        public float screenWidthM = 0.2494f;
        [Tooltip("11.45インチ 5:3 からの計算値 0.1496m。要実測")]
        public float screenHeightM = 0.1496f;

        [Header("インカメラ")]
        [Tooltip("画面中心から見たレンズ位置（画面座標系, m, 横向き時）。要実測")]
        public Vector3 cameraOffsetM = new Vector3(0f, 0.085f, 0f);
        [Tooltip("インカメラの画角（度）。MediaPipe 使用時に必須")]
        public float cameraFovDeg = 78f;
        [Tooltip("距離推定の補正係数（メジャーで実測した距離と合わせる）")]
        public float depthScale = 1f;
        [Tooltip("トラッカーの X を反転する（インカメラは鏡像になりやすい）。頭を右へ動かして x が増えるように合わせる")]
        public bool mirrorX = true;
        [Tooltip("トラッカーの Y を反転する。頭を上げて y が増えるように合わせる")]
        public bool mirrorY;

        [Header("既定視点")]
        [Tooltip("未検出時の既定視点（画面座標系, m）")]
        public Vector3 defaultEyePosM = new Vector3(0f, 0f, 0.7f);

        public Vector2 ScreenSizeM => new Vector2(screenWidthM, screenHeightM);
    }
}
