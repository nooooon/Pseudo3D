# CLAUDE.md — フェイストラッキング擬似裸眼立体視デモ（Android / Unity）

このファイルはプロジェクトの仕様と前提をまとめたもの。実装・提案の際は必ずこの内容に従うこと。
仕様を変更した場合はこのファイルも更新する。

---

## 1. プロジェクト概要

- **目的**: Androidタブレットのインカメラで鑑賞者の頭（目）の位置を追跡し、Off-axis projection（非対称視錐台）で描画することで、画面の奥に空間があるように見せる展示用デモを作る。
- **方式**: 運動視差のみによる擬似立体視。両眼視差はない（普通のタブレットでできる範囲に限定）。
- **利用シーン**: 展示での体験。一般の来場者が予備知識なしで体験する。
- **インタラクション**: なし。見るだけ（頭を動かして見え方の変化を楽しむ）。

## 2. 決定事項

| 項目 | 決定内容 | 理由 |
|---|---|---|
| 鑑賞方式 | **A案：枠・覗き穴なしで、60〜100cm離れて普通に見る** | 覗き穴は顔がカメラに映らず、頭も動かせないためトラッキングと両立しない |
| 鑑賞人数 | 1人（追跡対象は1人に固定） | Off-axisの正しい視点は1つしかない |
| 対象端末 | **Lenovo Tab K11 Plus**（第一候補） | ARCore対応リストに掲載、11.45インチ・90Hz、性能が2候補中で上 |
| 予備端末 | 京セラ KC-T305CN | ARCore掲載は「KC-T305」名義でCNは未確認。法人向けで長期供給・堅牢 |
| エンジン | Unity 6（LTS）＋ URP | コンテンツ制作のしやすさ |
| 画面の向き | 横向き固定 | |
| 目標フレームレート | 90fps（K11 Plus は 90Hz 固定で、60fps 指定では割り切れず 45fps になる） | 実機で 90fps を確認（レンダースケール 0.7、13章） |

### 端末スペックの要点
- **Lenovo Tab K11 Plus**: Snapdragon 680 / Adreno 610、11.45インチ 2000×1200 IPS 90Hz、インカメラ 8MP 固定焦点
- **京セラ KC-T305CN**: MediaTek MT8788、約10.1インチ 1920×1200、インカメラ 約5MP AF、RAM 4GB

## 3. 未決事項

- [x] K11 PlusでARCore Augmented Faces（インカメラ）が実際に動くか → 動いた（13章の M0）
- [ ] トラッキング方式の最終決定（ARCore / MediaPipe）。ARCore（Unity プラグイン）は**同時に 1 顔しか追えない**ので、4.4 の「一番近い人を選ぶ」をするなら MediaPipe が必要
- [ ] コンテンツのテーマ・シーン内容（「箱の中を覗く」構図が前提）
- [ ] 設置方法（スタンド・高さ・角度、盗難防止）
- [ ] 展示会場の照明条件
- [ ] 立ち位置マークや案内サインの文言

---

## 4. システム構成

```
[インカメラ] → [IHeadTracker（差し替え可能）] → [EyePoseFilter（平滑化・予測）]
                                                        ↓
                                              [ViewerSelector（1人に固定）]
                                                        ↓
[Calibration（画面寸法・カメラ位置）] → [OffAxisCamera（投影行列の計算）] → [描画]
                                                        ↓
                                              [FallbackController（未検出時の挙動）]
```

### 4.1 トラッキング層（差し替え可能にすること）

```csharp
public interface IHeadTracker
{
    bool IsTracking { get; }
    // 画面中心を原点とした目の位置。単位はメートル。
    // +X: 画面右、+Y: 画面上、+Z: 画面から鑑賞者側
    Vector3 EyePositionScreenSpace { get; }
    double TimestampSec { get; }   // そのカメラフレームの撮影時刻
    float Confidence { get; }
}
```

実装候補:
1. **ArCoreFaceTracker**（第一候補）: AR Foundation＋ARCore XR Plug-in、ARFaceManager。
   - メッシュ頂点から左右の目の位置を求め、中点を使う。
   - ARCoreのカメラ座標系から画面座標系への変換を行う（カメラのオフセットはキャリブレーション値を使う）。
2. **MediaPipeFaceTracker**（代替）: homuler/MediaPipeUnityPlugin の Face Landmarker。
   - 2Dランドマークから距離を推定する（虹彩の直径 ≒ 11.7mm、または両目の間隔 ≒ 63mm と、カメラの画角から求める）。
   - トラッキング用の入力解像度は低めでよい（例: 640×480）。
3. **MockTracker**: エディタ用。マウスやキー入力で目の位置を動かす。**最初に実装する。**

### 4.2 目の位置
- A案（両目で見る）なので、**既定は両目の中点**。
- デバッグ用に「左目／右目／中点」を切り替えられるようにしておく。

### 4.3 フィルタ（EyePoseFilter）
- **One Euro Filter** で平滑化する（パラメータ minCutoff, beta, dCutoff は実行中に調整可能にする）。
- カメラ（約30fps）と描画（60fps）の差を埋めるため、速度から **数十ms先を予測**する（予測量も調整可能に）。
- 外れ値の除去: 1フレームで急に大きく跳んだ値は捨てる。

### 4.4 視聴者の選択（ViewerSelector）
- 複数の顔を検出した場合は **一番大きい顔（一番近い人）** を選ぶ。
- 一度選んだ顔は、一定時間見失うまで維持する（ヒステリシスを持たせ、別の人に頻繁に切り替わらないようにする）。
- 実装（ViewerLock, EyePoseFilter の前段）: 追跡中の鑑賞者に**ロック**し、ロック中の位置から `viewerSwitchDistanceM`（0.15m）以上離れた顔は別の人として無視する。鑑賞者を `viewerSwitchDelaySec`（2 秒）見なければロックを外して乗り換える（交代できるように）。`maxViewerDistanceM`（1.3m）より遠い顔は常に無視する。別の人のサンプルの間は「見失い」になり、FallbackController がその場で視点を保持する。
- 注意: ARCore（Unity プラグイン）は同時に 1 顔しか返さないので、ARCore では誰を追うかは ARCore 任せになる（ArCoreFaceTracker は候補が複数あれば一番近い顔を選ぶ実装にしてある）。複数人から選ぶには MediaPipe（num_faces）が必要。

### 4.5 Off-axis投影（OffAxisCamera）
- Robert Kooimaの「Generalized Perspective Projection」に基づく。
- **画面＝窓の平面**。Unity上でも 1 unit = 1 m の実寸で画面の矩形を置く。
- 毎フレーム、目の位置からカメラ位置と `projectionMatrix` を計算する。
- 参考: Michel de Brisis「Off-axis projection in Unity」、cfazilleau/OffAxisCamera（Package ManagerにGit URLで導入可能）。
- URPでカスタム投影行列が正しく効くか（影・カリング・ポストエフェクト）をM0で確認すること。

### 4.6 フェイルセーフ（FallbackController）
- 顔を見失ったら、0.5〜1秒かけて **正面の既定視点（例: 画面中心から 0.7m）** へゆっくり戻す。
- 誰もいない状態がしばらく続いたら、**アトラクトモード**（仮想の視点がゆっくり左右に揺れて、立体感を見せる演出）に入る。
- 再び顔を検出したら、急に跳ばずに補間しながら追跡に戻る。

---

## 5. キャリブレーション

`Screen.dpi` は信用しない。**機種ごとに実測値のプリセットを持つ**（ScriptableObject）。

| パラメータ | 内容 |
|---|---|
| screenWidthM / screenHeightM | 表示領域の実寸（メートル、ノギスで実測） |
| cameraOffsetM | 画面中心から見たインカメラのレンズ位置（横向き時） |
| cameraFovDeg | インカメラの画角（MediaPipe使用時に必須） |
| depthScale | 距離推定の補正係数（メジャーで実測した距離と合わせる） |
| defaultEyePosM | 未検出時の既定視点 |

- キャリブレーションとデバッグの画面は **隠し操作**（例: 四隅の長押し、または3本指タップ）で開く。
- 値は端末内に保存し、起動時に読み込む（実装: `TuningStore`。デバッグ画面の Save / Reset）。

---

## 6. コンテンツ制作ガイドライン

- **基本構図は「箱の中を覗く」**: 画面の縁を額縁とし、その奥に部屋や空間が広がる構図にする。
- **手前に飛び出す物は最小限にする**:
  - 画面の縁で切れると錯覚が崩れる。
  - 両目で見ると飛び出しは特に「平ら」に見えやすい。
  - 飛び出させる場合は画面中央付近の小さな物に限る。
- **奥行きの手がかりを入れる**:
  - グリッドや格子状の壁・床（遠近感が分かりやすい）
  - 接地影
  - 画面の平面付近に置いた物と、深い奥にある物の対比
  - 奥へ向かうフォグや暗さ
- **背景は暗め**にし、画面の縁の外（ベゼル）との境界を目立たせない。
- **スケールは実寸**: 11インチの窓の奥に何があるかを、実寸で考える。

### 性能の予算（Snapdragon 680 / Adreno 610 想定）
- ライトはベイクする。リアルタイムライトは1灯まで、リアルタイムの影は最小限。
- ポストエフェクトは原則使わない（使っても軽いBloom程度）。
- ドローコールは目安で100以下、ポリゴンは目安で10〜20万以下。
- MSAAは2xまでで検証する。
- テクスチャはASTC圧縮。
- 描画とトラッキングを合わせて、60fpsを長時間維持できること（発熱で落ちないこと）を確認する。

---

## 7. 展示運用の要件

- **キオスク化**: 画面固定（Lock Task Mode）で、アプリから抜けられないようにする。スリープしない設定（`Screen.sleepTimeout = SleepTimeout.NeverSleep`）。
- **自動起動**: 端末の起動後や、アプリがクラッシュした後に自動で復帰する仕組みを検討する。
- **長時間稼働**: 給電しながら8時間以上連続で動かす試験を行い、発熱とフレームレートの低下を確認する。
- **照明**: 鑑賞者の顔が逆光にならない配置にする。暗い会場では顔を照らす補助照明を検討する。
- **プライバシー掲示**: 「カメラ映像は顔の位置の検出にのみ使い、保存・送信しません」と掲示する。実装上も映像を保存・送信しないこと。
- **体験の誘導**: 立ち位置の床マーク（画面から60〜100cm）と、「左右にゆっくり動いてみてください」という案内を置く。「片目で見るともっと立体的に見えます」は補足として添える。
- **設置**: 目の高さに合わせたスタンド、盗難防止のワイヤー、ケーブルの養生。

---

## 8. デバッグ機能（隠し画面）

- カメラ映像と、検出した顔・目の位置の重ね表示
- 推定した目の位置（x, y, z）の数値
- FPS、トラッキングの処理時間、カメラから描画までの遅延の推定値
- フィルタと予測のパラメータを調整するスライダー
- トラッキング方式の切り替え（ARCore / MediaPipe / Mock）
- テスト用シーン（グリッドの箱）への切り替え

---

## 9. マイルストーン

| # | 内容 | 完了条件 |
|---|---|---|
| M0 | **技術検証（1〜2日）** | K11 Plus実機で ①AR Foundationの顔サンプルがインカメラで動くか ②グリッドの箱のOff-axisシーンの遅延と精度 を確認し、トラッキング方式を決める |
| M1 | 基盤 | IHeadTracker（Mock＋本命1つ）、OffAxisCamera、フィルタ、キャリブレーション、デバッグ画面 |
| M2 | 展示品質化 | ViewerSelector、フェイルセーフ、アトラクトモード、キオスク化、長時間稼働の試験 |
| M3 | コンテンツ | 本番シーン1〜2個、性能の調整 |
| M4 | 現地調整 | 会場の照明・設置高さでの最終キャリブレーション、リハーサル |

---

## 10. 実装上の約束事

- 座標・寸法の単位は **メートル**、角度は **度**。変数名にもその旨が分かる接尾辞を付ける（例: `widthM`, `fovDeg`）。
- 画面座標系: 原点＝画面中心、+X右、+Y上、+Z鑑賞者側。トラッカーの出力は必ずこの座標系に変換してから渡す。
- トラッキングと描画は疎結合にする。描画側は `IHeadTracker` 以外に依存しない。
- 調整用のパラメータは ScriptableObject にまとめ、ハードコードしない。
- エディタ上ではMockTrackerで動作確認できる状態を常に保つ。

## 11. 参考

- TheParallaxView（iPhone / ARKit / Unity、ソース公開）: https://github.com/algomystic/TheParallaxView
- DepthIllusionWithARCore（Unity＋ARCore、Android）: https://github.com/kocosman/DepthIllusionWithARCore
- Off-axis projection in Unity（Michel de Brisis）: https://medium.com/try-creative-tech/off-axis-projection-in-unity-1572d826541e
- OffAxisCamera パッケージ: https://github.com/cfazilleau/OffAxisCamera
- MediaPipe Unity Plugin: https://github.com/homuler/MediaPipeUnityPlugin
- AR Foundation 顔トラッキング: https://docs.unity3d.com/Packages/com.unity.xr.arfoundation@6.3/manual/features/face-tracking/platform-support.html
- ARCore 対応端末: https://developers.google.com/ar/devices

---

## 12. 開発環境と運用

- **Unity**: 6000.4.3f1（URP、Input System のみ有効）
- **Git**: リモートは https://github.com/nooooon/Pseudo3D.git（`main`）。**コミット・プッシュなどの Git 操作はユーザーが Sourcetree で行う。** Claude はファイルの変更までに留め、明示的に頼まれたとき以外はコミットやプッシュをしない。
- **Unity MCP**: [MCP for Unity（CoplayDev/unity-mcp）](https://github.com/CoplayDev/unity-mcp) を使う。
  - パッケージ: `Packages/manifest.json` の `com.coplaydev.unity-mcp`（タグ固定。更新時はタグを書き換える）
  - Claude Code 側の設定: プロジェクト直下の `.mcp.json`（HTTP, `http://localhost:8080/mcp`）
  - 使い方: Unity で **Window → MCP for Unity** を開き **Start Server** → Claude Code を起動（初回は `.mcp.json` のサーバーを承認）
  - 前提: `uv`（Homebrew で導入済み）
- **Android ビルド**: Unity エディタを閉じた状態で次を実行すると `Builds/Android/Pseudo3D.apk`（Development）ができる。エディタからはメニュー **Pseudo3D → Build Android (Development)** / **(Release)**。
  ```
  /Applications/Unity/Hub/Editor/6000.4.3f1/Unity.app/Contents/MacOS/Unity -batchmode -quit -projectPath . -buildTarget Android -executeMethod Pseudo3D.EditorTools.AndroidBuilder.BuildDevelopment -logFile Logs/android_build.log
  ```
  インストール: `adb install -r Builds/Android/Pseudo3D.apk`（アプリID `com.nooooon.pseudo3d`）
- **社内ネットワーク（Cato Networks）の通信検査**: Unity 同梱 JDK が Cato の証明書を信頼せず Gradle が失敗するため、`~/.gradle/gradle.properties` で `~/.gradle/cacerts-with-cato.jks`（同梱 JDK の cacerts＋Cato Networks Root CA）を使うよう設定している（この Mac のユーザー設定。リポジトリには含まれない）。

## 13. 実装状況

コードは `Assets/Pseudo3D/Scripts/`（asmdef: `Pseudo3D.Runtime`）。

| ファイル | 内容 | 状態 |
|---|---|---|
| Tracking/IHeadTracker.cs | トラッカーの interface、EyeSelection | 済 |
| Tracking/MockTracker.cs | マウス・キー操作。サンプリング周期・遅延・ノイズを模擬 | 済 |
| Filtering/OneEuroFilter.cs | One Euro Filter（Vector3） | 済 |
| Filtering/ViewerLock.cs | 鑑賞者のロック（4.4）。後ろから覗いた人などの顔に乗り換えない。デバッグ画面に無視した回数（other / far）と、Filter 欄にしきい値のスライダー。Mock の「Intruder」で別の人の顔を混ぜて確認できる | 済（実機で Mock により確認。実際に 2 人での確認は未） |
| Filtering/EyePoseFilter.cs (+Settings) | 鑑賞者のロック → 外れ値除去 → 平滑化 → 予測。自身も IHeadTracker。外れ値が続いて作り直したときは `ITrackDiscontinuity` で知らせ、FallbackController が補間する | 済 |
| Calibration/DeviceCalibration.cs | 機種ごとの値（ScriptableObject）。K11 Plus の値は下の「K11 Plus の寸法」 | 済 |
| Calibration/TuningStore.cs | 調整値の端末内保存（`persistentDataPath/tuning.json`）。対象: キャリブレーションの mirrorX/mirrorY/depthScale、ViewSettings、EyePoseFilterSettings、FallbackSettings。起動時に読み込み、デバッグ画面の Save で保存・Reset でアセットの値に戻す。エディタでは終了時にアセットの値へ戻す（Play 中の変更がアセットに残らない） | 済（実機で確認） |
| Rendering/OffAxisCamera.cs | 窓に揃えたカメラ＋非対称視錐台 | 済 |
| Content/GridBox.cs | テスト用「グリッドの箱」を実行時に生成（作ったマテリアル・テクスチャは作り直し時と破棄時に解放） | 済 |
| ARCore/ArCoreFaceTracker.cs | AR Foundation（ARCore Augmented Faces, インカメラ）。顔メッシュの目の頂点（33/133, 362/263）から目の中点を求めて画面座標系へ変換。無効にすると AR Session も止める（インカメラを使わない）。同時に追えるのは 1 顔（プラグインの `supportedFaceCount` が 1） | 済（実機で確認） |
| Tracking/TrackerSwitcher.cs | トラッキング方式の切り替え（エディタ=Mock, 実機=ARCore）。デバッグ画面のボタンからも切り替え。選んでいないトラッカーは無効にする | 済 |
| Editor/ArCoreSetup.cs | XR Plug-in Management で ARCore を有効化（Optional）し、OffAxisTest に AR Session / XR Origin（AR カメラは描画しない）を組み込む | 済 |
| Fallback/FallbackController.cs (+Settings) | 見失い時の挙動（4.6）。惰性で減速 → その場で保持（1.5 秒）→ 既定視点へなめらかに戻す → 一定時間（5 秒）でアトラクトモード（8 の字に揺らす）→ 再検出で距離に応じた時間（0.08〜0.6 秒）で追跡へ。EyePoseFilter と OffAxisCamera の間に入る IHeadTracker | 済（実機で確認） |
| Content/FloatingObjects.cs | テスト用「暗い空間に浮かぶ物体」を実行時に生成（陰影のある物体、床の影、塵）。既定のコンテンツ | 済（実機で描画を確認） |
| Content/ContentEnvironment.cs | コンテンツごとのフォグ（画面の平面からの奥行きで掛かるよう毎フレーム距離を調整）・環境光・キーライト | 済 |
| Content/ContentSwitcher.cs | テスト用コンテンツの切り替え（デバッグ画面の Scene ボタン） | 済 |
| Content/ContentMeshes.cs | 組み込みメッシュ（コライダーなし）、トーラス・多面体・塵のメッシュ生成 | 済 |
| Rendering/ViewSettings.cs | 見え方の調整（運動視差の強調係数 parallaxGain）。デバッグ画面のスライダー | 済 |
| Editor/ContentSetup.cs | マテリアル・ViewSettings・FallbackSettings の作成、URP の設定（影: ソフト・2048・距離 2m、Mobile: MSAA なし・レンダースケール 0.7・HDR なし）、シーンへのライト（仰角 60° のソフトシャドウ）・フォグ・コンテンツの組み込み（メニュー Pseudo3D → Setup Content）。再実行すると手で変えた値は上書きされる | 済 |
| AppBootstrap.cs | 起動時設定。targetFrameRate（60以上でリフレッシュレートを割り切れる値）、スリープ無効 | 済 |
| Editor/AndroidBuilder.cs | APK ビルド（メニュー／コマンドライン） | 済 |
| Debug/DebugHud.cs | 暫定の IMGUI デバッグ画面（F1 / 3本指タップ） | 済（カメラ映像の重ね表示などは未） |
| Scenes/OffAxisTest.unity | テストシーン（ScreenWindow＋OffAxisCamera、Main Camera、Trackers＝Mock＋Filter、GridBox、DebugHud）。Build Settings の先頭 | 済（エディタで箱の開口と画面枠の一致、視点移動を確認） |
| Settings/ | `DeviceCalibration_K11Plus.asset`、`EyePoseFilterSettings.asset`、`ViewSettings.asset`、`FallbackSettings.asset`、`GridBoxBase.mat`・`FloatingUnlit.mat`（URP/Unlit）、`FloatingLit.mat`（URP/Lit） | 済 |

- 実機（K11 Plus, TB352FU, Android 15）: 画面は 90Hz のモードのみ。60fps 指定は割り切れず 45fps になる。
  - Android 15 の「ゲームの既定フレームレート」（GameManagerService が appCategory=game のアプリに 60 の上限を掛ける）で、90Hz 画面では 45fps に落ちていた。
    - 対策: **Player Settings でアプリを「ゲーム」として宣言しない**（`AndroidIsGame: 0`、`useAndroidAppCategory: 0`）。Optimized Frame Pacing（`androidUseSwappy`）も ON のままにしておく（Vulkan のときはこれだけでも解除できた）。
    - この上限は **UID に残る**。一度ゲームとして入れた端末では、上書きインストールでは消えないので `adb uninstall` してから入れ直す。
- 描画 API は **OpenGL ES 3 を先頭**、Vulkan を次にしている。Vulkan だと ARCore が毎フレーム `The texture buffer handle is null` を出し、カメラフレームの時刻も取れなかった。
- ビルドでは物理モジュールが削られるので、実行時に `GameObject.CreatePrimitive` を使わない（コライダー追加でエラーになる）。
- 実行順: トラッカー（Update）→ EyePoseFilter（LateUpdate, order -100）→ FallbackController（LateUpdate, order -50）→ OffAxisCamera（LateUpdate, order +100）→ ContentEnvironment（+110）
- `IHeadTracker.TimestampSec` の時計は `Time.realtimeSinceStartupAsDouble` に揃える（ARCore 等の実装側で変換）。
- Unity 上の窓の座標: ローカル +Z が画面の奥。画面座標系（+Z が鑑賞者側）から z の符号を反転して使う。

### M0（ARCore 顔トラッキング）の途中経過 — 2026-12-10
- K11 Plus は Google の ARCore 対応端末一覧に掲載。**Google Play Services for AR（ARCore）が未インストールだった**ので Play ストアから入れた（1.58）。入れた後は Google アカウントをサインアウトしても動く想定（自動更新はされない）。
- インカメラで顔を検出できた。顔の更新は **約 20Hz**（室内照明でカメラが 30fps 出ていない可能性）。
- カメラの撮影から Unity で受け取るまで **約 180〜220ms**（ARCore のフレーム時刻と `elapsedRealtimeNanos` の差）。運動視差には大きいので要検討（MediaPipe との比較材料）。
- `ARSession` の **Match Frame Rate は OFF**（ON だとカメラの新フレームまで毎フレーム待ち、描画が 20fps に落ちる）。`ArCoreSetup` で設定している。
- 描画は ARCore 動作中で 75fps 前後（90Hz 目標）。
- 実機で確認済み: 左右・上下の向きは既定値（`mirrorX = true`, `mirrorY = false`）で正しい。距離（z）も実測に近い（`depthScale = 1`）。遅れは体感ではあまり気にならない。
- 課題: **奥行きがあまり感じられない**（2026-12-10 の所感、グリッドの箱）。→ 下の「浮かぶ物体」のシーンで改善した。
- 奥行き感の対策として「暗い空間に浮かぶ物体」のテストシーンを追加（2026-12-10）。陰影・床の影・奥へのフォグ・塵・運動視差の強調（parallaxGain）を入れた。体感の評価はこれから。
  - シーンのフォグは Linear を有効にしておく（ビルドでフォグのシェーダーが削られないように）。距離は実行中に ContentEnvironment が決める。
  - 実機の所感: 前より立体的に見える。
- カクつきの対策（2026-12-10）:
  - **EyePoseFilter の外挿が止まっていた**: 撮影からの経過（ARCore は約 0.2 秒）が外挿の上限（0.15 秒）に掛かり、サンプルの間で出力が静止して約 20Hz の段差になっていた。
    先読み量を「取り戻す遅れ（上限 `maxLatencyCompensationSec`）＋受け取ってからの経過＋`predictionSec`」に変え、描画フレームごとの指数平滑（`outputSmoothingSec`）を追加した。
  - **描画のフレーム間隔が 11ms と 22ms で混ざっていた**（GPU 律速で 90fps に届かず）。90Hz 画面では一定の間隔で出すことが大事。
    Mobile_RPAsset を **MSAA なし・レンダースケール 0.7・HDR なし** にして、影ありで 90fps（間隔 11.1ms で一定、GPU 約 15ms）になった。
  - **デバッグ画面（IMGUI）を表示すると GPU が約 13ms 増える**。既定は非表示にした（3本指タップ / F1 で表示）。性能は 5 秒ごとに `[Perf]` としてログに出る（`adb logcat -s Unity`）。
  - デバッグ画面に、目標 fps（45/60/90）・MSAA・レンダースケール・影の切り替えと、CPU/GPU の処理時間を追加した（Player Settings の Frame Timing Stats を有効化）。
- 見失ったときに視点がピタッと止まって固まって見える → FallbackController を追加（2026-12-10）。デバッグ画面の Fallback 欄で状態と時間を調整できる。
  - 一瞬外れただけで既定視点へ戻り始め、追跡への復帰も遅かった → 戻る前に「保持」を入れ、再検出時の移行時間を距離に比例させた（短い見失いならほぼすぐ復帰）。実機で改善を確認。
- エディタのセットアップスクリプトの注意: `EditorSceneManager.OpenScene` で未参照のアセットがアンロードされ、直前に作ったアセットの参照が null になる。シーンを開いた後に `LoadAssetAtPath` で読み直すこと（ContentSetup で ViewSettings が未設定になっていた）。
- アトラクトモードで視点が横に動くと GPU が 19〜23ms になり、ときどき 22ms のフレームが混ざる（正面では約 15ms）。気になるなら影の解像度やレンダースケールを下げる。
- 影のギザギザ対策（2026-12-10）: **ソフトシャドウ・シャドウマップ 2048・影の距離 2m・ライトを高め（仰角 60°）**、物体は影を受けない（床だけが受ける。物体の自己影が階段状になっていた）。
  - 実機の測定では、ソフトシャドウや 2048 にしても fps はほぼ変わらない。重さを決めているのは**レンダースケール**（画素数）。
  - アトラクトで視点が横に動いたとき: スケール 0.7 で 82〜88fps（ときどき 22ms）、**0.6 なら 90fps で一定**（GPU 約 9〜12ms）。
  - 決定: **レンダースケールは 0.7 のまま**（画質を優先。視点が大きく横に振れたときのわずかなコマ落ちは許容）。

### K11 Plus の寸法（2026-12-10、ノギスでの実測ではなく仕様と端末の報告値から）
- 画面の表示領域: **249.4 × 149.6 mm**（11.45 インチ 5:3 からの計算）。端末が報告する画素密度（xDpi 204.6 / yDpi 203.2 × 2000 / 1200px）とも ±1mm で一致。
- 本体: 268.7 × 168.96 × 7.15 mm（Lenovo PSREF）。ベゼルは上下左右とも約 9.7mm。
- インカメラ: 横向きで上側の長辺の中央にある前提で、画面中心から **y = +80mm**（画面の高さの半分 74.8mm ＋ ベゼルの半分 約 4.8mm）。位置の前提は目視で確認すること。
- インカメラの画角: 焦点距離 2.759mm・センサー 3.656 × 2.742mm（Camera2 の値）から**水平 67°**（垂直 52.8°、対角 79.3°）。
