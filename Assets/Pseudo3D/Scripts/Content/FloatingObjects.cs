using System.Collections.Generic;
using Pseudo3D.Calibration;
using UnityEngine;
using UnityEngine.Rendering;

namespace Pseudo3D.Content
{
    /// <summary>
    /// テスト用シーン「暗い空間に浮かぶ物体」を実行時に生成する。
    /// 奥行きの手がかり: 陰影（リアルタイムのキーライト 1 灯）、床に落ちる影、奥ほど暗くなるフォグ（ContentEnvironment）、
    /// 空間に散らばる細かい塵（運動視差がよく分かる）、画面の平面付近から 1m 近く奥までの物体の対比。
    ///
    /// この GameObject は OffAxisCamera の窓と同じ位置・向きに置くこと（ローカル +Z が奥）。
    /// 物体の位置の x, y は窓の半幅・半高さに対する割合、z はメートル（画面の平面から奥）。
    /// </summary>
    public class FloatingObjects : MonoBehaviour
    {
        public enum Shape { Sphere, Cube, Capsule, Cylinder, Torus, Icosahedron, Octahedron }

        [System.Serializable]
        public struct Item
        {
            public string name;
            public Shape shape;
            [Tooltip("x: 窓の半幅に対する割合, y: 窓の半高さに対する割合, z: 画面の平面からの奥行き（m, 負で手前）")]
            public Vector3 position;
            [Tooltip("大きさ（m）。外形のおおよその直径")]
            public float sizeM;
            public Color color;
            [Range(0f, 1f)] public float smoothness;
            [Tooltip("自転の速さ（度/秒）")]
            public float spinDegPerSec;
        }

        [SerializeField] DeviceCalibration calibration;
        [Tooltip("URP/Lit のマテリアル（物体と床）")]
        [SerializeField] Material litMaterial;
        [Tooltip("URP/Unlit のマテリアル（塵）")]
        [SerializeField] Material unlitMaterial;

        [Header("物体")]
        [SerializeField] Item[] items = DefaultItems();
        [Tooltip("物体どうし・自分自身の影を受けるか。OFF だと影は床だけ（ギザギザが出にくく軽い）")]
        [SerializeField] bool receiveShadowsOnObjects;
        [Tooltip("上下にゆっくり揺れる幅（m）")]
        [SerializeField] float bobAmplitudeM = 0.004f;

        [Header("床（影を受ける）")]
        [SerializeField] bool showFloor = true;
        [SerializeField] float floorDepthM = 1.5f;
        [SerializeField] float floorCellM = 0.03f;
        [SerializeField] Color floorLineColor = new Color(0.22f, 0.24f, 0.28f);
        [SerializeField] Color floorBackgroundColor = new Color(0.03f, 0.03f, 0.035f);

        [Header("塵")]
        [SerializeField] int dustCount = 300;
        [SerializeField] float dustMaxDepthM = 1.0f;
        [SerializeField] Vector2 dustRadiusRangeM = new Vector2(0.0006f, 0.0012f);
        [SerializeField] Color dustColor = new Color(0.65f, 0.7f, 0.8f);
        [Tooltip("配置の基準にする目と画面の距離（m）。この位置から見える範囲に塵をまく")]
        [SerializeField] float referenceEyeDistanceM = 0.7f;
        [SerializeField] int randomSeed = 12345;

        struct Animated
        {
            public Transform transform;
            public Vector3 basePosition;
            public Vector3 spinAxis;
            public float spinDegPerSec;
            public float bobPhase;
            public float bobFrequencyHz;
        }

        readonly List<Animated> animated = new List<Animated>();
        readonly List<Object> createdAssets = new List<Object>();
        Transform generatedRoot;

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

        void Update()
        {
            float t = Time.time;
            float dt = Time.deltaTime;
            foreach (var a in animated)
            {
                if (a.transform == null) continue;
                a.transform.localPosition = a.basePosition + Vector3.up * (bobAmplitudeM * Mathf.Sin(2f * Mathf.PI * a.bobFrequencyHz * t + a.bobPhase));
                a.transform.Rotate(a.spinAxis, a.spinDegPerSec * dt, Space.Self);
            }
        }

        [ContextMenu("Rebuild")]
        public void Build()
        {
            if (calibration == null)
            {
                Debug.LogError("FloatingObjects: DeviceCalibration が未設定です", this);
                return;
            }

            if (generatedRoot != null) Destroy(generatedRoot.gameObject);
            DestroyCreatedAssets();
            animated.Clear();
            generatedRoot = new GameObject("Generated").transform;
            generatedRoot.SetParent(transform, false);

            var rng = new System.Random(randomSeed);
            float halfW = calibration.screenWidthM * 0.5f;
            float halfH = calibration.screenHeightM * 0.5f;

            foreach (var item in items) CreateItem(item, halfW, halfH, rng);
            if (showFloor) CreateFloor(halfH);
            if (dustCount > 0) CreateDust(halfW, halfH, rng);
        }

        void CreateItem(Item item, float halfW, float halfH, System.Random rng)
        {
            GameObject go = CreateShape(item.shape, item.sizeM, string.IsNullOrEmpty(item.name) ? item.shape.ToString() : item.name);
            var pos = new Vector3(item.position.x * halfW, item.position.y * halfH, item.position.z);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler((float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 360f, 0f);

            var mat = NewMaterial(litMaterial, "Universal Render Pipeline/Lit", item.color);
            mat.SetFloat("_Smoothness", item.smoothness);
            var r = go.GetComponentInChildren<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.On;
            // 影を受けるのは床だけにする。物体どうし・自分自身への影は、斜めから当たる面で階段状のギザギザになりやすい。
            // 陰影はライトの向き（N・L）で十分に出る。影の計算も減って軽くなる
            r.receiveShadows = receiveShadowsOnObjects;

            animated.Add(new Animated
            {
                transform = go.transform,
                basePosition = pos,
                spinAxis = new Vector3((float)rng.NextDouble() - 0.5f, 1f, (float)rng.NextDouble() - 0.5f).normalized,
                spinDegPerSec = item.spinDegPerSec,
                bobPhase = (float)rng.NextDouble() * Mathf.PI * 2f,
                bobFrequencyHz = 0.15f + (float)rng.NextDouble() * 0.15f,
            });
        }

        GameObject CreateShape(Shape shape, float sizeM, string objName)
        {
            GameObject go;
            switch (shape)
            {
                case Shape.Torus:
                {
                    // 外径 = sizeM、太さ = 外径の 0.28
                    float minor = sizeM * 0.14f;
                    float major = sizeM * 0.5f - minor;
                    go = ContentMeshes.CreateWithMesh(Track(ContentMeshes.Torus(major, minor)), objName, generatedRoot, Vector3.one);
                    break;
                }
                case Shape.Icosahedron:
                    go = ContentMeshes.CreateWithMesh(Track(ContentMeshes.Icosahedron(sizeM * 0.5f)), objName, generatedRoot, Vector3.one);
                    break;
                case Shape.Octahedron:
                    go = ContentMeshes.CreateWithMesh(Track(ContentMeshes.Octahedron(sizeM * 0.5f)), objName, generatedRoot, Vector3.one);
                    break;
                case Shape.Capsule:
                case Shape.Cylinder:
                    // 高さ = sizeM、直径 = sizeM の 0.4
                    go = ContentMeshes.CreateBuiltin(shape == Shape.Capsule ? PrimitiveType.Capsule : PrimitiveType.Cylinder, objName, generatedRoot);
                    go.transform.GetChild(0).localScale = Vector3.Scale(go.transform.GetChild(0).localScale,
                        new Vector3(sizeM * 0.4f, sizeM * 0.5f, sizeM * 0.4f));
                    break;
                case Shape.Cube:
                    go = ContentMeshes.CreateBuiltin(PrimitiveType.Cube, objName, generatedRoot);
                    go.transform.GetChild(0).localScale *= sizeM * 0.75f;
                    break;
                default:
                    go = ContentMeshes.CreateBuiltin(PrimitiveType.Sphere, objName, generatedRoot);
                    go.transform.GetChild(0).localScale *= sizeM;
                    break;
            }
            return go;
        }

        void CreateFloor(float halfH)
        {
            float widthM = 1.0f;
            var go = ContentMeshes.CreateBuiltin(PrimitiveType.Quad, "Floor", generatedRoot);
            go.transform.localPosition = new Vector3(0f, -halfH, floorDepthM * 0.5f);
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = new Vector3(widthM, floorDepthM, 1f);

            var mat = NewMaterial(litMaterial, "Universal Render Pipeline/Lit", Color.white);
            mat.mainTexture = Track(CreateGridTexture(floorLineColor, floorBackgroundColor));
            mat.mainTextureScale = new Vector2(widthM / floorCellM, floorDepthM / floorCellM);
            mat.SetFloat("_Smoothness", 0.1f);
            var r = go.GetComponentInChildren<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = true;
        }

        void CreateDust(float halfW, float halfH, System.Random rng)
        {
            var positions = new List<Vector3>(dustCount);
            var sizes = new List<float>(dustCount);
            float e = Mathf.Max(0.1f, referenceEyeDistanceM);
            for (int i = 0; i < dustCount; i++)
            {
                // 奥ほど見える範囲が広がるので、奥行きは一様、x, y は見える範囲（少し広め）に一様
                float z = Mathf.Lerp(0.01f, dustMaxDepthM, (float)rng.NextDouble());
                float spread = (e + z) / e * 1.15f;
                float x = ((float)rng.NextDouble() * 2f - 1f) * halfW * spread;
                float yMin = -halfH + 0.005f;
                float yMax = halfH * spread;
                float y = Mathf.Lerp(yMin, yMax, (float)rng.NextDouble());
                positions.Add(new Vector3(x, y, z));
                sizes.Add(Mathf.Lerp(dustRadiusRangeM.x, dustRadiusRangeM.y, (float)rng.NextDouble()));
            }

            var go = ContentMeshes.CreateWithMesh(Track(ContentMeshes.Particles(positions, sizes)), "Dust", generatedRoot, Vector3.one);
            var r = go.GetComponentInChildren<MeshRenderer>();
            r.sharedMaterial = NewMaterial(unlitMaterial, "Universal Render Pipeline/Unlit", dustColor);
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        Material NewMaterial(Material baseMat, string fallbackShader, Color color)
        {
            var mat = baseMat != null ? new Material(baseMat) : new Material(Shader.Find(fallbackShader));
            mat.color = color;
            return Track(mat);
        }

        T Track<T>(T asset) where T : Object
        {
            createdAssets.Add(asset);
            return asset;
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
                name = "FloatingObjects_Floor",
            };
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                px[y * size + x] = (x < lineWidth || y < lineWidth) ? line : bg;
            tex.SetPixels(px);
            tex.Apply(true, true);
            return tex;
        }

        static Item[] DefaultItems() => new[]
        {
            // 画面の平面付近（窓のすぐ奥）
            new Item { name = "NearCube", shape = Shape.Cube, position = new Vector3(-0.55f, -0.35f, 0.03f), sizeM = 0.03f, color = new Color(0.9f, 0.3f, 0.25f), smoothness = 0.5f, spinDegPerSec = 20f },
            new Item { name = "NearIco", shape = Shape.Icosahedron, position = new Vector3(0.6f, 0.35f, 0.06f), sizeM = 0.04f, color = new Color(0.25f, 0.8f, 0.85f), smoothness = 0.4f, spinDegPerSec = 15f },
            // 中ほど
            new Item { name = "Torus", shape = Shape.Torus, position = new Vector3(0.0f, 0.1f, 0.12f), sizeM = 0.065f, color = new Color(0.95f, 0.75f, 0.3f), smoothness = 0.75f, spinDegPerSec = 25f },
            new Item { name = "Sphere", shape = Shape.Sphere, position = new Vector3(-0.5f, 0.45f, 0.2f), sizeM = 0.035f, color = new Color(0.35f, 0.5f, 1f), smoothness = 0.85f, spinDegPerSec = 0f },
            new Item { name = "Capsule", shape = Shape.Capsule, position = new Vector3(0.5f, -0.4f, 0.24f), sizeM = 0.05f, color = new Color(0.4f, 0.9f, 0.45f), smoothness = 0.5f, spinDegPerSec = 18f },
            new Item { name = "Cylinder", shape = Shape.Cylinder, position = new Vector3(-0.15f, -0.55f, 0.32f), sizeM = 0.05f, color = new Color(0.85f, 0.85f, 0.9f), smoothness = 0.3f, spinDegPerSec = 12f },
            // 奥
            new Item { name = "FarOcta", shape = Shape.Octahedron, position = new Vector3(-0.95f, 0.0f, 0.42f), sizeM = 0.06f, color = new Color(0.9f, 0.4f, 0.85f), smoothness = 0.4f, spinDegPerSec = 10f },
            new Item { name = "FarTorus", shape = Shape.Torus, position = new Vector3(0.8f, 0.25f, 0.58f), sizeM = 0.11f, color = new Color(1f, 0.55f, 0.25f), smoothness = 0.7f, spinDegPerSec = 8f },
            new Item { name = "FarSphere", shape = Shape.Sphere, position = new Vector3(-0.3f, 0.1f, 0.85f), sizeM = 0.09f, color = new Color(0.6f, 0.45f, 1f), smoothness = 0.8f, spinDegPerSec = 0f },
            // 手前に少しだけ飛び出す小物（画面中央・小さく）
            new Item { name = "PopOut", shape = Shape.Octahedron, position = new Vector3(0.15f, -0.25f, -0.015f), sizeM = 0.016f, color = new Color(1f, 0.95f, 0.85f), smoothness = 0.6f, spinDegPerSec = 40f },
        };
    }
}
