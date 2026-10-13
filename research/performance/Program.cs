using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using GameShield;

if (!OperatingSystem.IsMacOS()) throw new PlatformNotSupportedException("This profile exercises the macOS native debugger bridge.");
string library = Environment.GetEnvironmentVariable("GAMESHIELD_NATIVE_LIBRARY") ?? throw new Exception("Set GAMESHIELD_NATIVE_LIBRARY.");
if (!File.Exists(library)) throw new FileNotFoundException("Native plugin missing", library);
NativeLibrary.SetDllImportResolver(typeof(AntiDebugCheck).Assembly, (name, assembly, path) => name == "gameshield_native" ? NativeLibrary.Load(library) : IntPtr.Zero);
if (AntiDebugCheck.Evaluate().Status != CheckStatus.Clean) throw new Exception("Native debugger bridge must return Clean before benchmarking");
const int samples = 31, warmups = 3;
var rows = new List<object>();
var process = Process.GetCurrentProcess();
string root = Path.Combine(Path.GetTempPath(), "gameshield-perf-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
byte[] encryption = RandomNumberGenerator.GetBytes(32), authentication = RandomNumberGenerator.GetBytes(32);
using var rsa = RSA.Create(3072);
var pub = rsa.ExportParameters(false);
var started = DateTimeOffset.UtcNow;
var order = new Random(20261012);
void Require(bool ok) { if (!ok) throw new Exception("Benchmark correctness check failed"); }
(object row, double median) Summarize(string operation, int size, List<(double wall, double cpu, long allocated)> measurements, int batch = 1)
{
    var walls = measurements.Select(x => x.wall / batch).Order().ToArray();
    var cpus = measurements.Select(x => x.cpu / batch).Order().ToArray();
    var allocations = measurements.Select(x => (double)x.allocated / batch).Order().ToArray();
    var row = new { operation, payload_bytes = size, batch, median_ms = walls[samples / 2], p95_ms = walls[(int)Math.Ceiling(samples * .95) - 1], median_cpu_ms = cpus[samples / 2], median_allocated_bytes = allocations[samples / 2], samples = measurements.Select(x => new { wall_ms = x.wall / batch, cpu_ms = x.cpu / batch, allocated_bytes = (double)x.allocated / batch }).ToArray() };
    rows.Add(row); Console.Error.WriteLine($"{operation} {size}: {row.median_ms:F3} ms median, {row.p95_ms:F3} ms p95");
    return (row, row.median_ms);
}
(double wall, double cpu, long allocated) Measure(Action action)
{
    // Collection outside the timed region standardizes garbage from preceding operations.
    GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
    var cpu = process.TotalProcessorTime; long allocated = GC.GetAllocatedBytesForCurrentThread();
    long start = Stopwatch.GetTimestamp(); action();
    double elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    long bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
    return (elapsed, (process.TotalProcessorTime - cpu).TotalMilliseconds, bytes);
}
void Single(string name, int size, Action action, int batch = 1)
{
    for (int i = 0; i < warmups; ++i) action();
    var measurements = new List<(double, double, long)>();
    for (int i = 0; i < samples; ++i) measurements.Add(Measure(action));
    Summarize(name, size, measurements, batch);
}
void Pair(string baseline, string protectedName, int size, Action plain, Action secure)
{
    for (int i = 0; i < warmups; ++i) { plain(); secure(); }
    var a = new List<(double, double, long)>(); var b = new List<(double, double, long)>();
    var deltas = new List<double>();
    for (int i = 0; i < samples; ++i)
    {
        (double wall, double cpu, long allocated) av, bv;
        if (order.Next(2) == 0) { av = Measure(plain); bv = Measure(secure); }
        else { bv = Measure(secure); av = Measure(plain); }
        a.Add(av); b.Add(bv); deltas.Add(bv.wall - av.wall);
    }
    Summarize(baseline, size, a); Summarize(protectedName, size, b);
    deltas.Sort(); rows.Add(new { operation = protectedName + "_paired_added_time", payload_bytes = size, median_ms = deltas[samples / 2], p95_ms = deltas[(int)Math.Ceiling(samples * .95) - 1], samples_ms = deltas });
}
try
{
    foreach (int mib in new[] { 1, 16, 64 })
    {
        int size = mib * 1024 * 1024;
        byte[] payload = RandomNumberGenerator.GetBytes(size);
        string file = Path.Combine(root, "payload.bin"), envelope = Path.Combine(root, "payload.gsb");
        File.WriteAllBytes(file, payload); File.WriteAllBytes(envelope, AuthenticatedBundle.CreateEnvelope(payload, encryption, authentication));
        Require(AuthenticatedBundle.ReadFile(envelope, encryption, authentication).SequenceEqual(payload));
        Pair("plain_read", "authenticated_read", size,
            () => GC.KeepAlive(File.ReadAllBytes(file)),
            () => GC.KeepAlive(AuthenticatedBundle.ReadFile(envelope, encryption, authentication)));
        byte[] manifest = JsonSerializer.SerializeToUtf8Bytes(new { version = 1, files = new[] { new { fileName = "payload.bin", sha256Base64 = Convert.ToBase64String(SHA256.HashData(payload)) } } });
        string manifestPath = Path.Combine(root, "manifest.json");
        File.WriteAllBytes(manifestPath, manifest); File.WriteAllBytes(manifestPath + ".sig", rsa.SignData(manifest, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        Require(IntegrityCheck.LoadBaselineFromManifest(manifestPath, manifestPath + ".sig", Convert.ToBase64String(pub.Modulus), Convert.ToBase64String(pub.Exponent)));
        if (mib == 1) Single("manifest_load_rsa3072_one_entry", size, () => Require(IntegrityCheck.LoadBaselineFromManifest(manifestPath, manifestPath + ".sig", Convert.ToBase64String(pub.Modulus), Convert.ToBase64String(pub.Exponent))));
        Single("integrity_scan", size, () => Require(IntegrityCheck.Evaluate(root, new[] { "payload.bin" }).Status == CheckStatus.Clean));
    }
    byte[] save = RandomNumberGenerator.GetBytes(1024 * 1024); string plainSave = Path.Combine(root, "plain-save"), signedSave = Path.Combine(root, "signed-save");
    // Both writers use the same flushed temporary file and atomic replacement policy.
    Pair("atomic_plain_save_write", "signed_save_write", save.Length,
        () => RuntimeFiles.WriteAtomic(plainSave, stream => stream.Write(save)),
        () => SecureSave.WriteSignedFile(signedSave, save, authentication));
    Require(SecureSave.TryReadVerifiedFile(signedSave, authentication, out var recovered) && recovered.SequenceEqual(save));
    Pair("plain_save_read", "verified_save_read", save.Length,
        () => GC.KeepAlive(File.ReadAllBytes(plainSave)),
        () => Require(SecureSave.TryReadVerifiedFile(signedSave, authentication, out var bytes) && bytes.Length == save.Length));
    Single("native_debugger_check", 0, () => { for (int i = 0; i < 1000; ++i) Require(AntiDebugCheck.Evaluate().Status == CheckStatus.Clean); }, 1000);
    string output = args.Length == 1 ? args[0] : "results.json";
    var report = new { started_utc = started, completed_utc = DateTimeOffset.UtcNow, source_commit = Environment.GetEnvironmentVariable("GAMESHIELD_SOURCE_COMMIT"), os = RuntimeInformation.OSDescription, architecture = RuntimeInformation.ProcessArchitecture.ToString(), framework = RuntimeInformation.FrameworkDescription, logical_processors = Environment.ProcessorCount, samples, warmups, random_seed = 20261012, cache = "warm OS cache; no purge; generated incompressible payloads", gc = "forced full collection outside every timed observation; collections within operations included", cpu = "process CPU time; quantized, especially for short operations", allocations = "current-thread managed allocations; excludes native allocations, engine buffers, and peak RSS", rows };
    File.WriteAllText(output, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
}
finally { Directory.Delete(root, true); }
