using System;
using UnityEngine;

namespace Pseudo3D.Calibration
{
    /// <summary>
    /// 機種ごとの実測キャリブレーション値（Screen.dpi は信用しない）。
    /// デバッグ画面で調整する値（mirrorX / mirrorY / depthScale）は TuningStore で端末内に保存・読み込みする。
    /// 寸法などの機種の値は保存しない（アセットの値を使う）。
    /// </summary>
    [CreateAssetMenu(menuName = "Pseudo3D/Device Calibration", fileName = "DeviceCalibration")]
    public class DeviceCalibration : ScriptableObject
    {
        [Tooltip("機種名（表示用）")]
        public string deviceName = "Lenovo Tab K11 Plus";

        [Header("表示領域の実寸（横向き, m）")]
        [Tooltip("K11 Plus: 11.45インチ 5:3 からの計算値 0.2494m。端末が報告する画素密度（約 203〜205dpi × 2000px）とも ±1mm で一致")]
        public float screenWidthM = 0.2494f;
        [Tooltip("K11 Plus: 11.45インチ 5:3 からの計算値 0.1496m。画素密度（× 1200px）とも ±1mm で一致")]
        public float screenHeightM = 0.1496f;

        [Header("インカメラ")]
        [Tooltip("画面中心から見たレンズ位置（画面座標系, m, 横向き時）。" +
                 "K11 Plus: 横向きで上側の長辺の中央にある前提で、画面の高さの半分 74.8mm ＋ 上ベゼルの半分 約4.8mm（本体 168.96mm − 画面 149.6mm の半分の半分）")]
        public Vector3 cameraOffsetM = new Vector3(0f, 0.080f, 0f);
        [Tooltip("インカメラの水平画角（度, 長辺方向）。MediaPipe 使用時に必須。" +
                 "K11 Plus: 焦点距離 2.759mm・センサー 3.656×2.742mm（Camera2 の値）から水平 67.0°（垂直 52.8°, 対角 79.3°）")]
        public float cameraFovDeg = 67f;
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

        /// <summary>端末内に保存する値（デバッグ画面で調整するものだけ）。</summary>
        [Serializable]
        struct TunableValues
        {
            public bool mirrorX;
            public bool mirrorY;
            public float depthScale;
        }

        /// <summary>TuningStore 用。調整する値だけの JSON（読み込みは FromJsonOverwrite でこのフィールドだけ上書き）。</summary>
        public string ToTuningJson() =>
            JsonUtility.ToJson(new TunableValues { mirrorX = mirrorX, mirrorY = mirrorY, depthScale = depthScale });
    }
}
