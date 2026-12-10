using UnityEngine;

namespace Pseudo3D.Content
{
    /// <summary>
    /// テスト用コンテンツの切り替え。一度に 1 つだけ有効にする（デバッグ画面のボタンから切り替え）。
    /// 各コンテンツのルートに ContentEnvironment を付けておくと、切り替え時にフォグや光も切り替わる。
    /// </summary>
    public class ContentSwitcher : MonoBehaviour
    {
        [SerializeField] GameObject[] contents;
        [SerializeField] int defaultIndex;

        int current = -1;

        public int Count => contents != null ? contents.Length : 0;
        public int CurrentIndex => current;
        public string NameOf(int i) => contents[i] != null ? contents[i].name : "(none)";

        void Start()
        {
            Select(Mathf.Clamp(defaultIndex, 0, Mathf.Max(0, Count - 1)));
        }

        public void Select(int index)
        {
            if (index < 0 || index >= Count) return;
            // 先に全部消してから 1 つ有効にする（OnEnable で環境を上書きするため順序が大事）
            for (int i = 0; i < Count; i++)
                if (contents[i] != null && i != index) contents[i].SetActive(false);
            if (contents[index] != null) contents[index].SetActive(true);
            current = index;
        }
    }
}
