using Pseudo3D.Filtering;
using UnityEngine;

namespace Pseudo3D.Tracking
{
    /// <summary>
    /// EyePoseFilter の入力元（トラッキング方式）を切り替える。
    /// 起動時は、エディタでは editorDefaultIndex、実機では deviceDefaultIndex の方式を使う。
    /// 選んでいないトラッカーのコンポーネントは無効にする（ARCore はインカメラを止める）。
    /// </summary>
    public class TrackerSwitcher : MonoBehaviour
    {
        [SerializeField] EyePoseFilter eyeFilter;
        [Tooltip("IHeadTracker を実装した MonoBehaviour")]
        [SerializeField] MonoBehaviour[] trackers;
        [SerializeField] int editorDefaultIndex;
        [SerializeField] int deviceDefaultIndex = 1;

        public int Count => trackers != null ? trackers.Length : 0;
        public int CurrentIndex { get; private set; } = -1;

        public string NameOf(int i)
        {
            var t = trackers[i];
            if (t == null) return "(none)";
            return t is ITrackerDiagnostics d ? d.DisplayName : t.GetType().Name;
        }

        public MonoBehaviour Current => CurrentIndex >= 0 && CurrentIndex < Count ? trackers[CurrentIndex] : null;

        void Start()
        {
            int index = Application.isEditor ? editorDefaultIndex : deviceDefaultIndex;
            Select(Mathf.Clamp(index, 0, Mathf.Max(0, Count - 1)));
        }

        public void Select(int index)
        {
            if (eyeFilter == null || index < 0 || index >= Count || trackers[index] == null) return;
            CurrentIndex = index;
            for (int i = 0; i < trackers.Length; i++)
            {
                if (trackers[i] != null && i != index) trackers[i].enabled = false;
            }
            trackers[index].enabled = true;
            eyeFilter.SetSource(trackers[index]);
        }
    }
}
