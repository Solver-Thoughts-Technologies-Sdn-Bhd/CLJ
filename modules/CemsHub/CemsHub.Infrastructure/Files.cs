using System.Buffers.Binary;
using System.IO.Compression;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace CemsHub.Infrastructure;

public static class Xlsx
{
    public const long MaxBytes = 50 * 1024 * 1024;
    public const string Mime = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private static readonly string[] Banned = ["vbaproject", "activex", "embeddings/", "oleobject", "externallinks/", ".exe", ".dll", ".js", ".vbs", ".bat", ".ps1"];

    public static string CleanName(string name)
    {
        var safe = new string(Path.GetFileName(name.Replace('\\', '/'))
            .Where(c => char.IsLetterOrDigit(c) || c is ' ' or '.' or '_' or '-').Take(100).ToArray());
        return safe.Length == 0 ? "upload.xlsx" : safe;
    }

    public static string? Inspect(byte[] bytes, string name, string contentType)
    {
        if (bytes.Length is 0 || bytes.Length > MaxBytes) return "The file must be between 1 byte and 50 MB.";
        if (!name.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)) return "Only .xlsx files are accepted.";
        if (!bytes.AsSpan().StartsWith("PK\u0003\u0004"u8)) return "The file content is not an .xlsx package.";
        try
        {
            using var zip = new ZipArchive(new MemoryStream(bytes));
            if (zip.Entries.Count > 500 || zip.Entries.Sum(e => e.Length) > 200 * 1024 * 1024)
                return "The package is too large when expanded.";
            if (zip.GetEntry("[Content_Types].xml") is null || zip.GetEntry("xl/workbook.xml") is null)
                return "The workbook structure is invalid.";
            var head = new byte[2];
            foreach (var e in zip.Entries)
            {
                if (Banned.Any(b => e.FullName.Contains(b, StringComparison.OrdinalIgnoreCase)))
                    return "Macros, embedded objects and external links are not allowed.";
                using var s = e.Open();
                if (s.ReadAtLeast(head, 2, false) == 2 && head[0] == 'M' && head[1] == 'Z')
                    return "The file contains an embedded executable.";
            }
            return null;
        }
        catch (InvalidDataException) { return "The file is corrupted."; }
    }

    private static XDocument Load(ZipArchiveEntry entry)
    {
        using var s = entry.Open();
        using var r = XmlReader.Create(s, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 50_000_000 });
        return XDocument.Load(r);
    }

    public static List<Dictionary<string, string>> Read(byte[] bytes)
    {
        using var zip = new ZipArchive(new MemoryStream(bytes));
        XNamespace n = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        var shared = zip.GetEntry("xl/sharedStrings.xml") is { } st
            ? Load(st).Descendants(n + "si").Select(x => string.Concat(x.Descendants(n + "t").Select(t => t.Value))).ToList()
            : [];
        var sheet = zip.GetEntry("xl/worksheets/sheet1.xml") ?? throw new InvalidDataException("No worksheet.");
        var rows = Load(sheet).Descendants(n + "row").Take(10_001).Select(row => row.Elements(n + "c").ToDictionary(
            c => new string(((string?)c.Attribute("r") ?? "").TakeWhile(char.IsLetter).ToArray()),
            c => (string?)c.Attribute("t") switch
            {
                "s" => shared[int.Parse(c.Element(n + "v")!.Value)],
                "inlineStr" => string.Concat(c.Descendants(n + "t").Select(t => t.Value)),
                _ => c.Element(n + "v")?.Value ?? ""
            })).ToList();
        if (rows.Count < 2) return [];
        return rows.Skip(1).Select(r => rows[0].ToDictionary(
            h => h.Value.Trim().ToLowerInvariant(),
            h => r.GetValueOrDefault(h.Key, "").Trim())).ToList();
    }
}

public static class ClamAv
{
    public static async Task<bool> IsCleanAsync(byte[] bytes, string host, int port, CancellationToken ct)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(host, port, ct);
        await using var s = client.GetStream();
        await s.WriteAsync("zINSTREAM\0"u8.ToArray(), ct);
        var size = new byte[4];
        foreach (var chunk in bytes.Chunk(64 * 1024))
        {
            BinaryPrimitives.WriteInt32BigEndian(size, chunk.Length);
            await s.WriteAsync(size, ct);
            await s.WriteAsync(chunk, ct);
        }
        await s.WriteAsync(new byte[4], ct);
        using var reader = new StreamReader(s, Encoding.ASCII);
        return (await reader.ReadToEndAsync(ct)).TrimEnd('\0', '\n').EndsWith("OK", StringComparison.Ordinal);
    }
}

public class FileVault
{
    private readonly byte[] _key;
    private readonly string _root;

    public FileVault(string root, string? base64Key)
    {
        _root = Path.GetFullPath(root);
        _key = string.IsNullOrWhiteSpace(base64Key)
            ? RandomNumberGenerator.GetBytes(32)
            : Convert.FromBase64String(base64Key);
        if (_key.Length != 32)
            throw new InvalidOperationException("Features:CemsHub:Storage:Key must be 32 bytes, base64 encoded.");
    }

    private string Resolve(string relative)
    {
        var full = Path.GetFullPath(Path.Combine(_root, relative));
        return full.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? full
            : throw new UnauthorizedAccessException();
    }

    public async Task<string> SaveAsync(string user, Guid job, byte[] plain)
    {
        var folder = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(user)))[..16];
        var relative = Path.Combine(folder, job.ToString("N"), $"{Guid.NewGuid():N}.bin");
        var output = new byte[28 + plain.Length];
        RandomNumberGenerator.Fill(output.AsSpan(0, 12));
        using var aes = new AesGcm(_key, 16);
        aes.Encrypt(output.AsSpan(0, 12), plain, output.AsSpan(28), output.AsSpan(12, 16));
        Directory.CreateDirectory(Path.GetDirectoryName(Resolve(relative))!);
        await File.WriteAllBytesAsync(Resolve(relative), output);
        return relative;
    }

    public async Task<byte[]> ReadAsync(string relative)
    {
        var data = await File.ReadAllBytesAsync(Resolve(relative));
        var plain = new byte[data.Length - 28];
        using var aes = new AesGcm(_key, 16);
        aes.Decrypt(data.AsSpan(0, 12), data.AsSpan(28), data.AsSpan(12, 16), plain);
        return plain;
    }
}
