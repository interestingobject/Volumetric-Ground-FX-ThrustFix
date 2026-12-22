// Doubles des seules API Unity dont le banc « pas de tir » a besoin : le calcul vectoriel est exact, le rendu est muet.
// ComputeShader garde ce que RenderCore envoie au GPU : les tests lisent là les bouffées réellement dessinées.
// Ce fichier ne fait jamais partie du mod livré.
using System;
using System.Collections.Generic;

namespace UnityEngine
{
    public static class Mathf
    {
        public const float PI = 3.14159274f;
        public const float Deg2Rad = PI / 180f;
        public const float Rad2Deg = 180f / PI;

        public static float Abs(float v) => Math.Abs(v);
        public static float Max(float a, float b) => a > b ? a : b;
        public static int Max(int a, int b) => a > b ? a : b;
        public static float Min(float a, float b) => a < b ? a : b;
        public static int Min(int a, int b) => a < b ? a : b;
        public static float Clamp(float v, float a, float b) => v < a ? a : (v > b ? b : v);
        public static int Clamp(int v, int a, int b) => v < a ? a : (v > b ? b : v);
        public static float Clamp01(float v) => Clamp(v, 0f, 1f);
        public static float Sqrt(float v) => (float)Math.Sqrt(v);
        public static float Pow(float v, float p) => (float)Math.Pow(v, p);
        public static float Exp(float v) => (float)Math.Exp(v);
        public static float Sin(float v) => (float)Math.Sin(v);
        public static float Cos(float v) => (float)Math.Cos(v);
        public static float Tan(float v) => (float)Math.Tan(v);
        public static float Asin(float v) => (float)Math.Asin(v);
        public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        public static float InverseLerp(float a, float b, float v) => a != b ? Clamp01((v - a) / (b - a)) : 0f;
        public static float Repeat(float t, float length) => Clamp(t - (float)Math.Floor(t / length) * length, 0f, length);

        public static float SmoothStep(float a, float b, float t)
        {
            t = Clamp01(t);
            t = t * t * (3f - 2f * t);
            return b * t + a * (1f - t);
        }
    }

    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero => new Vector2(0f, 0f);
        public float sqrMagnitude => x * x + y * y;
        public float magnitude => Mathf.Sqrt(sqrMagnitude);
        public Vector2 normalized { get { Vector2 v = this; v.Normalize(); return v; } }
        public void Normalize() { float m = magnitude; if (m > 1e-5f) { x /= m; y /= m; } else { x = y = 0f; } }
        public static Vector2 operator +(Vector2 a, Vector2 b) => new Vector2(a.x + b.x, a.y + b.y);
        public static Vector2 operator -(Vector2 a, Vector2 b) => new Vector2(a.x - b.x, a.y - b.y);
        public static Vector2 operator *(Vector2 a, float k) => new Vector2(a.x * k, a.y * k);
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero => new Vector3(0f, 0f, 0f);
        public static Vector3 up => new Vector3(0f, 1f, 0f);
        public static Vector3 down => new Vector3(0f, -1f, 0f);
        public static Vector3 right => new Vector3(1f, 0f, 0f);
        public static Vector3 forward => new Vector3(0f, 0f, 1f);
        public float sqrMagnitude => x * x + y * y + z * z;
        public float magnitude => Mathf.Sqrt(sqrMagnitude);
        public Vector3 normalized { get { Vector3 v = this; v.Normalize(); return v; } }
        public void Normalize() { float m = magnitude; if (m > 1e-5f) { x /= m; y /= m; z /= m; } else { x = y = z = 0f; } }
        public static float Dot(Vector3 a, Vector3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        public static Vector3 Cross(Vector3 a, Vector3 b) => new Vector3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
        public static float Distance(Vector3 a, Vector3 b) => (a - b).magnitude;
        public static Vector3 Lerp(Vector3 a, Vector3 b, float t) => a + (b - a) * Mathf.Clamp01(t);
        public static Vector3 ProjectOnPlane(Vector3 v, Vector3 n)
        {
            float nn = Dot(n, n);
            return nn < 1e-15f ? v : v - n * (Dot(v, n) / nn);
        }
        public static Vector3 operator +(Vector3 a, Vector3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new Vector3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static Vector3 operator -(Vector3 a) => new Vector3(-a.x, -a.y, -a.z);
        public static Vector3 operator *(Vector3 a, float k) => new Vector3(a.x * k, a.y * k, a.z * k);
        public static Vector3 operator *(float k, Vector3 a) => a * k;
    }

    public struct Vector4
    {
        public float x, y, z, w;
        public Vector4(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
        public static Vector4 zero => new Vector4(0f, 0f, 0f, 0f);
        public float sqrMagnitude => x * x + y * y + z * z + w * w;
        public static implicit operator Vector4(Vector3 v) => new Vector4(v.x, v.y, v.z, 0f);
        public static implicit operator Vector3(Vector4 v) => new Vector3(v.x, v.y, v.z);
    }

    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b) : this(r, g, b, 1f) { }
        public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static Color white => new Color(1f, 1f, 1f);
        public static Color clear => new Color(0f, 0f, 0f, 0f);
        public static Color Lerp(Color a, Color b, float t) => a + (b + a * -1f) * Mathf.Clamp01(t);
        public static Color operator +(Color a, Color b) => new Color(a.r + b.r, a.g + b.g, a.b + b.b, a.a + b.a);
        public static Color operator *(Color a, Color b) => new Color(a.r * b.r, a.g * b.g, a.b * b.b, a.a * b.a);
        public static Color operator *(Color a, float k) => new Color(a.r * k, a.g * k, a.b * k, a.a * k);
    }

    public struct Ray { public Vector3 direction; }
    public struct Matrix4x4 { public static Matrix4x4 identity => default; }

    public enum HideFlags { DontSave }
    public enum FilterMode { Point, Bilinear, Trilinear }
    public enum TextureWrapMode { Clamp }
    public enum TextureFormat { RFloat }
    public enum RenderTextureFormat { ARGBHalf, RHalf, RGFloat }
    public enum ComputeBufferType { IndirectArguments }
    public enum MeshTopology { Triangles }
    public enum QueryTriggerInteraction { UseGlobal, Ignore }

    // --- Objets de scène ---

    public class Object
    {
        public string name = "";
        public HideFlags hideFlags;
        public static void DestroyImmediate(Object o) { }
    }

    public class GameObject : Object { }

    public class Component : Object
    {
        public GameObject gameObject = new GameObject();
        public Transform transform;
    }

    /// <summary>Position seule : le banc n'a pas besoin de faire tourner les pièces.</summary>
    public class Transform : Component
    {
        public Vector3 position;
        public Vector3 forward = Vector3.forward;
        public Vector3 up = Vector3.up;
        public Vector3 right = Vector3.right;
        public Vector3 TransformPoint(Vector3 local) => position + local;
        public Vector3 InverseTransformPoint(Vector3 world) => world - position;
        public Vector3 TransformDirection(Vector3 local) => local;
        public Vector3 InverseTransformDirection(Vector3 world) => world;
    }

    public class Collider : Component { }
    public class Renderer : Component { }

    public class Camera : Component
    {
        public float fieldOfView = 60f;
        public Camera() { transform = new Transform(); }
        public Ray ViewportPointToRay(Vector3 point) => new Ray { direction = transform.forward };
    }

    // --- Physique : une scène fournie par le banc ---

    public struct RaycastHit
    {
        public Collider collider;
        public float distance;
        public Vector3 point, normal;
    }

    public static class Physics
    {
        public delegate bool SceneRaycast(Vector3 origin, Vector3 direction, float maxDistance, int mask, out RaycastHit hit);
        public static SceneRaycast Scene;

        public static bool Raycast(Vector3 origin, Vector3 direction, out RaycastHit hit, float maxDistance, int mask, QueryTriggerInteraction triggers)
        {
            return Scene(origin, direction, maxDistance, mask, out hit);
        }

        public static int RaycastNonAlloc(Vector3 origin, Vector3 direction, RaycastHit[] hits, float maxDistance, int mask, QueryTriggerInteraction triggers) => 0;
    }

    public struct RaycastCommand
    {
        /// <summary>Panne simulée : les rayons partis de ces points reviennent vides alors que la scène est intacte.</summary>
        public static Func<Vector3, bool> ComesBackEmpty;

        public Vector3 from, direction;
        public float distance;
        public int layerMask;

        public RaycastCommand(Vector3 from, Vector3 direction, float distance, int layerMask, int maxHits)
        {
            this.from = from; this.direction = direction; this.distance = distance; this.layerMask = layerMask;
        }

        public static Unity.Jobs.JobHandle ScheduleBatch(Unity.Collections.NativeArray<RaycastCommand> commands,
                                                         Unity.Collections.NativeArray<RaycastHit> results, int perJob)
        {
            for (int i = 0; i < commands.Length; i++)
            {
                RaycastCommand c = commands[i];
                RaycastHit hit = default;
                bool empty = c.distance <= 0f || (ComesBackEmpty != null && ComesBackEmpty(c.from));
                if (!empty) Physics.Scene(c.from, c.direction, c.distance, c.layerMask, out hit);
                results[i] = hit;
            }
            return default;
        }
    }

    public static class LayerMask
    {
        public static int NameToLayer(string name) => name == "Local Scenery" ? 15 : (name == "TerrainColliders" ? 28 : -1);
        public static string LayerToName(int layer) => "";
    }

    // --- Rendu muet ---

    public static class Time { public static float time; }
    public static class Debug { public static void Log(object message) { } public static void LogError(object message) { } }
    public static class SystemInfo { public static bool supportsComputeShaders => true; }
    public static class GL { public static void Clear(bool depth, bool color, Color background) { } }

    public class Shader : Object
    {
        public bool isSupported => true;
        public static int PropertyToID(string name) => name.GetHashCode();
    }

    public class Texture : Object
    {
        public FilterMode filterMode;
        public TextureWrapMode wrapMode;
    }

    public class Texture3D : Texture { }

    public class Texture2D : Texture
    {
        public Texture2D(int width, int height, TextureFormat format, bool mipChain, bool linear) { }
        public void SetPixels(int x, int y, int width, int height, Color[] colors) { }
        public void Apply(bool updateMipmaps) { }
    }

    public class RenderTexture : Texture
    {
        public static RenderTexture active;
        public Rendering.TextureDimension dimension;
        public int volumeDepth;
        public bool enableRandomWrite, useMipMap, autoGenerateMips;
        public RenderTexture(int width, int height, int depth, RenderTextureFormat format) { }
        public bool Create() => true;
        public void Release() { }
    }

    public class Material : Object
    {
        public readonly Dictionary<int, float> Floats = new Dictionary<int, float>();
        public Material(Shader shader) { }
        public void SetTexture(string name, Texture value) { }
        public void SetInt(string name, int value) { }
        public void SetInt(int id, int value) { }
        public void SetFloat(string name, float value) { Floats[Shader.PropertyToID(name)] = value; }
        public void SetVector(string name, Vector4 value) { }
        public void SetColor(string name, Color value) { }
        public void SetVectorArray(string name, Vector4[] values) { }
        public void SetBuffer(string name, ComputeBuffer value) { }
    }

    public class ComputeBuffer
    {
        public Array Data;
        public ComputeBuffer(int count, int stride) { }
        public ComputeBuffer(int count, int stride, ComputeBufferType type) { }
        public void SetData(Array data) { Data = data; }
        public void Release() { }
    }

    public class ComputeShader : Object
    {
        public readonly Dictionary<string, ComputeBuffer> Buffers = new Dictionary<string, ComputeBuffer>();
        public readonly Dictionary<string, Vector4[]> Vectors = new Dictionary<string, Vector4[]>();
        public int FindKernel(string name) => 0;
        public void SetInt(string name, int value) { }
        public void SetFloat(string name, float value) { }
        public void SetVector(string name, Vector4 value) { }
        public void SetVectorArray(string name, Vector4[] values) { Vectors[name] = values; }
        public void SetTexture(int kernel, string name, Texture value) { }
        public void SetBuffer(int kernel, string name, ComputeBuffer value) { Buffers[name] = value; }
        public void Dispatch(int kernel, int x, int y, int z) { }
    }

    public class AssetBundle : Object
    {
        public readonly ComputeShader Compute = new ComputeShader();
        public T LoadAsset<T>(string path) where T : Object
        {
            if (typeof(T) == typeof(ComputeShader)) return (T)(Object)Compute;
            return (T)Activator.CreateInstance(typeof(T));
        }
    }
}

namespace UnityEngine.Rendering
{
    public enum CameraEvent { BeforeForwardAlpha }
    public enum BuiltinRenderTextureType { CameraTarget }
    public enum TextureDimension { Tex3D }

    public struct RenderTargetIdentifier
    {
        public static implicit operator RenderTargetIdentifier(BuiltinRenderTextureType type) => default;
        public static implicit operator RenderTargetIdentifier(int nameId) => default;
        public static implicit operator RenderTargetIdentifier(Texture texture) => default;
    }

    /// <summary>Retient les valeurs globales en vigueur au moment de chaque passe.</summary>
    public class CommandBuffer
    {
        private readonly Dictionary<int, float> _globals = new Dictionary<int, float>();
        private readonly Dictionary<int, Dictionary<int, float>> _globalsOfPass = new Dictionary<int, Dictionary<int, float>>();
        private Material _material;

        /// <summary>Valeur que lirait le shader dans cette passe : celle du matériau si elle existe, sinon la globale.</summary>
        public float Seen(int pass, string name)
        {
            int id = Shader.PropertyToID(name);
            return _material.Floats.TryGetValue(id, out float own) ? own : _globalsOfPass[pass][id];
        }

        public void Clear() { _globals.Clear(); _globalsOfPass.Clear(); }
        public void SetGlobalInt(int id, int value) { }
        public void SetGlobalFloat(int id, float value) { _globals[id] = value; }
        public void SetGlobalTexture(int id, RenderTargetIdentifier value) { }
        public void GetTemporaryRT(int id, int width, int height, int depth, FilterMode filter, RenderTextureFormat format) { }
        public void ReleaseTemporaryRT(int id) { }
        public void Blit(RenderTargetIdentifier source, RenderTargetIdentifier target) { }
        public void Blit(RenderTargetIdentifier source, RenderTargetIdentifier target, Material material, int pass)
        {
            _material = material;
            _globalsOfPass[pass] = new Dictionary<int, float>(_globals);
        }
        public void DrawProceduralIndirect(Matrix4x4 matrix, Material material, int pass, MeshTopology topology, ComputeBuffer args) { }
    }
}

namespace Unity.Collections
{
    public enum Allocator { Persistent }

    public struct NativeArray<T> where T : struct
    {
        private T[] _items;
        public NativeArray(int length, Allocator allocator) { _items = new T[length]; }
        public int Length => _items.Length;
        public bool IsCreated => _items != null;
        public T this[int index] { get => _items[index]; set => _items[index] = value; }
        public void Dispose() { _items = null; }
    }
}

namespace Unity.Jobs
{
    public struct JobHandle { public void Complete() { } }
}
