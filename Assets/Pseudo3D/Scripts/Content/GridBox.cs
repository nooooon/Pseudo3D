using System.Collections.Generic;
using Pseudo3D.Calibration;
using UnityEngine;

namespace Pseudo3D.Content
{
    /// <summary>
    /// テスト用シーン「グリッドの箱」を実行時に生成する。
    /// 画面＝窓の奥に、窓と同じ開口の箱（奥・床・天井・左右の5面）を置き、
    /// 奥行きの違う位置に目印の柱と球を並べる。
    ///
    /// この GameObject は OffAxisCamera の窓と同じ位置・向きに置くこと（ローカル +Z が奥）。
    /// </summary>
    public class GridBox : MonoBehaviour
    {
        [SerializeField] DeviceCalibration calibration;
        [Tooltip("URP/Unlit を使ったマテリアル。未指定なら実行時に作る（エディタのみ確実）")]
        [SerializeField] Material baseMaterial;

        [Header("箱（m）")]
        [SerializeField] float depthM = 0.4f;
        [SerializeField] float gridCellM = 0.02f;
        [SerializeField] Color backgroundColor = new Color(0.02f, 0.03f, 0.05f);
        [SerializeField] Color lineColor = new Color(0.2f, 0.9f, 1f);
        [Tooltip("奥ほど暗くする（フォグの代わり）。0 で無効")]
        [SerializeField, Range(0f, 1f)] float backWallDim = 0.5f;

        [Header("目印")]
        [SerializeField] bool spawnMarkers = true;
        [SerializeField] float markerRadiusM = 0.012f;
        [Tooltip("手前に飛び出す目印（画面中央の小物のみ）の z（m, 負で手前）")]
        [SerializeField] float popOutMarkerZM = -0.03f;

        Transform generatedRoot;
        // 実行時に作ったマテリアル・テクスチャ（作り直し時と破棄時に解放する）
        readonly List<Object> createdAssets = new List<Object>();

        void Start()
        {
            Build();
        }

        void OnDestroy() => DestroyCreatedAssets();

        void DestroyCreatedAssets()
        {
            foreach (var o in createdAssets) if (o != null) Destroy(o);
            createdAssets.Clear();
        }

        [ContextMenu("Rebuild")]
        public void Build()
        {
            if (calibration == null)
            {
                Debug.LogError("GridBox: DeviceCalibration が未設定です", this);
                return;
            }

            if (generatedRoot != null) Destroy(generatedRoot.gameObject);
            DestroyCreatedAssets();
            generatedRoot = new GameObject("Generated").transform;
            generatedRoot.SetParent(transform, false);

            float w = calibration.screenWidthM;
            float h = calibration.screenHeightM;
            float d = depthM;

            Texture2D gridTex = CreateGridTexture(lineColor, backgroundColor);
            createdAssets.Add(gridTex);

            // 奥
            CreateFace("Back", new Vector3(0, 0, d), Quaternion.identity, new Vector2(w, h), gridTex, 1f - backWallDim);
            // 床・天井（法線を内側に）
            CreateFace("Floor", new Vector3(0, -h / 2, d / 2), Quaternion.Euler(90, 0, 0), new Vector2(w, d), gridTex, 1f);
            CreateFace("Ceiling", new Vector3(0, h / 2, d / 2), Quaternion.Euler(-90, 0, 0), new Vector2(w, d), gridTex, 1f);
            // 左右
            CreateFace("Left", new Vector3(-w / 2, 0, d / 2), Quaternion.Euler(0, -90, 0), new Vector2(d, h), gridTex, 1f);
            CreateFace("Right", new Vector3(w / 2, 0, d / 2), Quaternion.Euler(0, 90, 0), new Vector2(d, h), gridTex, 1f);

            if (spawnMarkers) CreateMarkers(w, h, d);
        }

        void CreateFace(string faceName, Vector3 localPos, Quaternion localRot, Vector2 sizeM, Texture2D tex, float brightness)
        {
            var go = CreateMeshObject(PrimitiveType.Quad, faceName);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = new Vector3(sizeM.x, sizeM.y, 1f);

            var mat = NewMaterial(Color.white * brightness);
            mat.mainTexture = tex;
            mat.mainTextureScale = new Vector2(sizeM.x / gridCellM, sizeM.y / gridCellM);
            go.GetComponentInChildren<MeshRenderer>().sharedMaterial = mat;
        }

        void CreateMarkers(float w, float h, float d)
        {
            // 奥行きの違う柱（床から立てる）と、その上の球
            float[] zs = { 0.05f, 0.15f, 0.25f, 0.35f };
            float[] xs = { -0.35f, 0.35f };
            Color[] colors = { new Color(1f, 0.35f, 0.3f), new Color(1f, 0.8f, 0.2f), new Color(0.4f, 1f, 0.4f), new Color(0.5f, 0.6f, 1f) };

            for (int i = 0; i < zs.Length; i++)
            {
                if (zs[i] >= d) continue;
                foreach (float xr in xs)
                {
                    // 奥ほど少し内側へずらして、手前の柱と重ならないようにする
                    float x = xr * w * (1f - i * 0.15f);
                    float poleH = h * 0.45f;
                    var pole = CreatePrimitive(PrimitiveType.Cylinder, $"Pole_{i}_{xr}", colors[i] * 0.6f);
                    pole.localPosition = new Vector3(x, -h / 2 + poleH / 2, zs[i]);
                    pole.localScale = new Vector3(0.004f, poleH / 2, 0.004f);

                    var ball = CreatePrimitive(PrimitiveType.Sphere, $"Ball_{i}_{xr}", colors[i]);
                    ball.localPosition = new Vector3(x, -h / 2 + poleH + markerRadiusM, zs[i]);
                    ball.localScale = Vector3.one * markerRadiusM * 2f;
                }
            }

            // 画面の平面上の小物（窓の位置の基準）
            var onPlane = CreatePrimitive(PrimitiveType.Cube, "OnScreenPlane", Color.white);
            onPlane.localPosition = new Vector3(0f, -h / 2 + 0.01f, 0.01f);
            onPlane.localScale = Vector3.one * 0.02f;

            // 手前に少しだけ飛び出す小物（画面中央）
            var pop = CreatePrimitive(PrimitiveType.Sphere, "PopOut", new Color(1f, 0.4f, 1f));
            pop.localPosition = new Vector3(0f, 0f, popOutMarkerZM);
            pop.localScale = Vector3.one * 0.015f;
        }

        Transform CreatePrimitive(PrimitiveType type, string objName, Color color)
        {
            var go = CreateMeshObject(type, objName);
            go.GetComponentInChildren<MeshRenderer>().sharedMaterial = NewMaterial(color);
            return go.transform;
        }

        GameObject CreateMeshObject(PrimitiveType type, string objName) =>
            ContentMeshes.CreateBuiltin(type, objName, generatedRoot);

        Material NewMaterial(Color color)
        {
            Material mat;
            if (baseMaterial != null)
            {
                mat = new Material(baseMaterial);
            }
            else
            {
                var shader = Shader.Find("Universal Render Pipeline/Unlit");
                mat = new Material(shader);
            }
            mat.color = color;
            createdAssets.Add(mat);
            return mat;
        }

        static Texture2D CreateGridTexture(Color line, Color bg)
        {
            const int size = 64;
            const int lineWidth = 2;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4,
                name = "GridBox_Grid",
            };
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                bool isLine = x < lineWidth || y < lineWidth;
                px[y * size + x] = isLine ? line : bg;
            }
            tex.SetPixels(px);
            tex.Apply(true, true);
            return tex;
        }
    }
}
