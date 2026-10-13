// Only the host API is substituted. The linked GameShield runtime sources are compiled unchanged.
// This harness cannot establish Unity serialization, scheduling, IL2CPP, or native Windows API behavior.
using System.Collections;
using System.Text.Json;

namespace UnityEngine
{
    public class Object { public static void DontDestroyOnLoad(Object value) { } }
    public class ScriptableObject : Object { }
    public class MonoBehaviour : Object
    {
        public IEnumerator Routine;
        public object StartCoroutine(IEnumerator routine) { Routine = routine; return routine; }
    }
    public class GameObject : Object
    {
        public GameObject(string name) { }
        public T AddComponent<T>() where T : new() => new T();
    }
    public enum RuntimePlatform { WindowsPlayer, OSXPlayer, OSXEditor }
    public static class Application
    {
        public static string dataPath;
        public static bool isEditor;
        public static RuntimePlatform platform;
        public static int QuitCount;
        public static void Quit() { QuitCount++; }
    }
    public static class Resources { public static T Load<T>(string name) => default; }
    public static class Debug
    {
        public static List<string> Messages = new List<string>();
        public static void LogWarning(string message) => Messages.Add(message);
        public static void LogError(string message) => Messages.Add(message);
    }
    public static class Random { public static float Range(float min, float max) => min; }
    public class WaitForSecondsRealtime { public float Seconds; public WaitForSecondsRealtime(float seconds) { Seconds = seconds; } }
    public static class JsonUtility
    {
        public static T FromJson<T>(string json)
        {
            try { return JsonSerializer.Deserialize<T>(json, new JsonSerializerOptions { IncludeFields = true }); }
            catch (JsonException e) { throw new ArgumentException("Invalid JSON", e); }
        }
    }
    public class AssetBundle
    {
        public static AssetBundle LoadFromMemory(byte[] bytes) => new AssetBundle();
        public static AssetBundle LoadFromFile(string path) => new AssetBundle();
        public static AssetBundleCreateRequest LoadFromMemoryAsync(byte[] bytes) => new AssetBundleCreateRequest();
    }
    public class AssetBundleCreateRequest { public bool isDone => true; public AssetBundle assetBundle => new AssetBundle(); }
    public enum RuntimeInitializeLoadType { SubsystemRegistration, BeforeSceneLoad }
    [AttributeUsage(AttributeTargets.Method)] public class RuntimeInitializeOnLoadMethodAttribute : Attribute { public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType type) { } }
    [AttributeUsage(AttributeTargets.Class)] public class CreateAssetMenuAttribute : Attribute { public string fileName; public string menuName; public int order; }
    [AttributeUsage(AttributeTargets.Field)] public class HeaderAttribute : Attribute { public HeaderAttribute(string text) { } }
    [AttributeUsage(AttributeTargets.Field)] public class TooltipAttribute : Attribute { public TooltipAttribute(string text) { } }
}
