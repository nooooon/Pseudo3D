using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Pseudo3D.Calibration
{
    /// <summary>
    /// デバッグ画面で変えた調整値（ScriptableObject）を端末内（persistentDataPath/tuning.json）に保存・読み込みする。
    ///
    /// - 起動時に Load() で、保存した値をアセットの値に上書きする（保存したキーだけ。無いものはアセットの値のまま）。
    /// - ResetToDefaults() でアセットの値に戻し、保存ファイルを消す。
    /// - RestoreOriginals() で起動時の値に戻す（エディタの Play 中の変更がアセットに残らないように、終了時に呼ぶ）。
    ///
    /// 保存後にアセット側の既定値を変えても、保存ファイルがある端末では保存した値が優先される（Reset で解除）。
    /// </summary>
    public sealed class TuningStore
    {
        [Serializable]
        class Entry
        {
            public string key;
            public string json;
        }

        [Serializable]
        class Data
        {
            public int version = 1;
            public string savedAt;
            public List<Entry> entries = new List<Entry>();
        }

        class Target
        {
            public string key;
            public ScriptableObject asset;
            public Func<string> toJson;   // 保存する内容（一部のフィールドだけにもできる）
            public string originalJson;   // 起動時（アセット）の値
        }

        readonly List<Target> targets = new List<Target>();

        public static string FilePath => Path.Combine(Application.persistentDataPath, "tuning.json");
        public bool HasSavedFile => File.Exists(FilePath);
        /// <summary>直近の保存・読み込みの結果（デバッグ画面に出す）。</summary>
        public string Status { get; private set; } = "";

        /// <summary>
        /// 保存対象を登録する。toJson を省略するとアセットの全フィールドを保存する。
        /// 一部だけ保存したいときは、そのフィールドだけを持つ型を JsonUtility.ToJson した文字列を返す
        /// （読み込みは FromJsonOverwrite なので、JSON にあるフィールドだけが上書きされる）。
        /// </summary>
        public void Register(string key, ScriptableObject asset, Func<string> toJson = null)
        {
            if (asset == null || string.IsNullOrEmpty(key)) return;
            targets.Add(new Target
            {
                key = key,
                asset = asset,
                toJson = toJson ?? (() => JsonUtility.ToJson(asset)),
                originalJson = JsonUtility.ToJson(asset),
            });
        }

        public bool Load()
        {
            if (!HasSavedFile)
            {
                Status = "no saved values";
                return false;
            }
            try
            {
                var data = JsonUtility.FromJson<Data>(File.ReadAllText(FilePath));
                int applied = 0;
                foreach (var e in data.entries)
                {
                    var t = targets.Find(x => x.key == e.key);
                    if (t == null || string.IsNullOrEmpty(e.json)) continue;
                    JsonUtility.FromJsonOverwrite(e.json, t.asset);
                    applied++;
                }
                Status = $"loaded {applied} ({data.savedAt})";
                Debug.Log($"[TuningStore] loaded {applied} entries from {FilePath} (saved {data.savedAt})");
                return true;
            }
            catch (Exception ex)
            {
                Status = "load failed";
                Debug.LogWarning($"[TuningStore] load failed: {ex.Message}");
                return false;
            }
        }

        public bool Save()
        {
            try
            {
                var data = new Data { savedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") };
                foreach (var t in targets)
                    data.entries.Add(new Entry { key = t.key, json = t.toJson() });

                // 書き込み途中で落ちても壊れたファイルが残らないよう、一時ファイルに書いてから置き換える
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(data, true));
                if (File.Exists(FilePath)) File.Delete(FilePath);
                File.Move(tmp, FilePath);

                Status = $"saved {data.savedAt}";
                Debug.Log($"[TuningStore] saved {data.entries.Count} entries to {FilePath}");
                return true;
            }
            catch (Exception ex)
            {
                Status = "save failed";
                Debug.LogWarning($"[TuningStore] save failed: {ex.Message}");
                return false;
            }
        }

        /// <summary>アセットの値（起動時の値）に戻し、保存ファイルを消す。</summary>
        public void ResetToDefaults()
        {
            RestoreOriginals();
            try
            {
                if (HasSavedFile) File.Delete(FilePath);
                Status = "reset to defaults";
                Debug.Log("[TuningStore] reset to defaults");
            }
            catch (Exception ex)
            {
                Status = "reset failed";
                Debug.LogWarning($"[TuningStore] reset failed: {ex.Message}");
            }
        }

        /// <summary>登録時（アセット）の値に戻す。保存ファイルはそのまま。</summary>
        public void RestoreOriginals()
        {
            foreach (var t in targets)
                if (t.asset != null) JsonUtility.FromJsonOverwrite(t.originalJson, t.asset);
        }
    }
}
