using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GameShield;

if (args.Length == 4 && args[0] == "decrypt")
{
    using var keys = JsonDocument.Parse(File.ReadAllBytes(args[2]));
    byte[] encryption = Convert.FromBase64String(keys.RootElement.GetProperty("encryptionKeyBase64").GetString());
    byte[] authentication = Convert.FromBase64String(keys.RootElement.GetProperty("authenticationKeyBase64").GetString());
    byte[] plain = AuthenticatedBundle.ReadFile(args[1], encryption, authentication);
    File.WriteAllBytes(args[3], plain);
    Console.WriteLine(JsonSerializer.Serialize(new { operation = "decrypt", bytes = plain.Length, sha256 = Convert.ToHexString(SHA256.HashData(plain)).ToLowerInvariant() }));
    return;
}
if (args.Length != 2) throw new ArgumentException("Usage: <input> <export-directory>, or decrypt <input> <key-file> <output>");
Directory.CreateDirectory(args[1]);
var manager = new AssetStudio.AssetsManager();
manager.LoadFiles(args[0]);
var exports = new List<object>();
int meshes = 0, textures = 0, objects = 0;
foreach (var file in manager.assetsFileList)
{
    foreach (var obj in file.Objects)
    {
        objects++;
        if (obj is AssetStudio.Mesh mesh && mesh.m_Vertices != null && mesh.m_Vertices.Length > 0)
        {
            var text = new StringBuilder();
            for (int i = 0; i + 2 < mesh.m_Vertices.Length; i += 3)
                text.AppendFormat(CultureInfo.InvariantCulture, "v {0} {1} {2}\n", mesh.m_Vertices[i], mesh.m_Vertices[i + 1], mesh.m_Vertices[i + 2]);
            for (int i = 0; i + 2 < mesh.m_Indices.Count; i += 3)
                text.AppendFormat(CultureInfo.InvariantCulture, "f {0} {1} {2}\n", mesh.m_Indices[i] + 1, mesh.m_Indices[i + 1] + 1, mesh.m_Indices[i + 2] + 1);
            string path = Path.Combine(args[1], "mesh-" + meshes++ + ".obj");
            File.WriteAllText(path, text.ToString());
            exports.Add(new { type = "Mesh", vertices = mesh.m_VertexCount, indices = mesh.m_Indices.Count, bytes = new FileInfo(path).Length });
        }
        if (obj is AssetStudio.Texture2D texture)
        {
            byte[] data = texture.image_data.GetData();
            if (data.Length == 0) continue;
            File.WriteAllBytes(Path.Combine(args[1], "texture-" + textures++ + ".raw"), data);
            exports.Add(new { type = "Texture2D", width = texture.m_Width, height = texture.m_Height, bytes = data.Length });
        }
    }
}
Console.WriteLine(JsonSerializer.Serialize(new { files = manager.assetsFileList.Count, objects, meshes, textures, exports }));
manager.Clear();
