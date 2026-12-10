using UnityEngine;

namespace Pseudo3D.Rendering
{
    /// <summary>
    /// 見え方の調整用パラメータ（演出）。実行中にデバッグ画面から変更できる。
    /// </summary>
    [CreateAssetMenu(menuName = "Pseudo3D/View Settings", fileName = "ViewSettings")]
    public class ViewSettings : ScriptableObject
    {
        [Tooltip("運動視差の強調係数。目の左右・上下の移動量をこの倍率で拡大して投影する。" +
                 "1 で幾何的に正しい値。大きくすると奥行きが誇張されて見えるが、画面の平面にある物も少し動いて見える")]
        [Range(1f, 2.5f)]
        public float parallaxGain = 1f;
    }
}
