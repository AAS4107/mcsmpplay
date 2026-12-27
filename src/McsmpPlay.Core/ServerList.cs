using System.Buffers.Binary;
using System.Text;

namespace McsmpPlay.Core;

/// <summary>Adds the server to Minecraft's servers.dat (uncompressed NBT) without losing other entries.</summary>
public static class ServerList
{
    public sealed record Tag(byte Type, object Value);
    public sealed record TagList(byte ElementType, List<object> Items);
    public sealed class Compound : List<KeyValuePair<string, Tag>>
    {
        public Tag? Find(string name) => this.FirstOrDefault(p => p.Key == name).Value;
    }

    public static void EnsureServer(string path, string name, string address, params string[] replaced)
    {
        var root = File.Exists(path) && new FileInfo(path).Length > 0 ? Read(path) : new Compound();
        if (root.Find("servers") is not { Value: TagList list } || (list.ElementType != 10 && list.Items.Count > 0))
        {
            root.RemoveAll(p => p.Key == "servers");
            list = new TagList(10, new List<object>());
            root.Add(new("servers", new Tag(9, list)));
        }
        else if (list.ElementType != 10)
        {
            // An empty list is stored with element type 0.
            list = new TagList(10, new List<object>());
            root.RemoveAll(p => p.Key == "servers");
            root.Add(new("servers", new Tag(9, list)));
        }

        var removed = list.Items.RemoveAll(item => item is Compound c && c.Find("ip")?.Value is string old
            && replaced.Contains(old, StringComparer.OrdinalIgnoreCase));

        bool exists = list.Items.OfType<Compound>().Any(c =>
            c.Find("ip")?.Value is string ip && ip.Equals(address, StringComparison.OrdinalIgnoreCase));
        if (!exists)
            list.Items.Insert(0, new Compound
            {
                new("name", new Tag(8, name)),
                new("ip", new Tag(8, address)),
            });
        if (!exists || removed > 0) Write(path, root);
    }

    public static Compound Read(string path)
    {
        using var reader = new BinaryReader(File.OpenRead(path));
        if (reader.ReadByte() != 10) throw new InvalidDataException("servers.dat bozuk");
        ReadString(reader);
        return (Compound)ReadValue(reader, 10, 0);
    }

    public static void Write(string path, Compound root)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var tmp = path + ".tmp";
        using (var writer = new BinaryWriter(File.Create(tmp)))
        {
            writer.Write((byte)10);
            WriteString(writer, "");
            WriteValue(writer, 10, root);
        }
        if (File.Exists(path)) File.Copy(path, path + ".bak", true);
        File.Move(tmp, path, true);
    }

    static byte[] Bytes(BinaryReader r, int n)
    {
        if (n < 0 || n > 16_000_000) throw new InvalidDataException("NBT uzunluğu geçersiz");
        var b = r.ReadBytes(n);
        return b.Length == n ? b : throw new EndOfStreamException();
    }

    static int Int(BinaryReader r) => BinaryPrimitives.ReadInt32BigEndian(Bytes(r, 4));

    // Strings are kept as raw bytes mapped 1:1 when they are not valid UTF-8 (Java's modified UTF-8).
    static readonly UTF8Encoding Utf8 = new(false, true);

    static object ReadString(BinaryReader r)
    {
        var bytes = Bytes(r, BinaryPrimitives.ReadUInt16BigEndian(Bytes(r, 2)));
        try { return Utf8.GetString(bytes); }
        catch (DecoderFallbackException) { return bytes; }
    }

    static void WriteString(BinaryWriter w, object value)
    {
        var bytes = value as byte[] ?? Utf8.GetBytes((string)value);
        Span<byte> len = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(len, checked((ushort)bytes.Length));
        w.Write(len);
        w.Write(bytes);
    }

    static object ReadValue(BinaryReader r, byte type, int depth)
    {
        if (depth > 64) throw new InvalidDataException("NBT çok derin");
        switch (type)
        {
            case 1: return Bytes(r, 1);
            case 2: return Bytes(r, 2);
            case 3: case 5: return Bytes(r, 4);
            case 4: case 6: return Bytes(r, 8);
            case 7: { var n = Int(r); return (n, Bytes(r, n)); }
            case 8: return ReadString(r);
            case 9:
            {
                var element = r.ReadByte();
                var count = Int(r);
                var items = new List<object>();
                for (var i = 0; i < count; i++) items.Add(ReadValue(r, element, depth + 1));
                return new TagList(element, items);
            }
            case 10:
            {
                var compound = new Compound();
                for (var t = r.ReadByte(); t != 0; t = r.ReadByte())
                {
                    var name = ReadString(r) as string ?? throw new InvalidDataException("NBT adı bozuk");
                    compound.Add(new(name, new Tag(t, ReadValue(r, t, depth + 1))));
                }
                return compound;
            }
            case 11: { var n = Int(r); return (n, Bytes(r, checked(n * 4))); }
            case 12: { var n = Int(r); return (n, Bytes(r, checked(n * 8))); }
            default: throw new InvalidDataException($"Bilinmeyen NBT türü {type}");
        }
    }

    static void WriteInt(BinaryWriter w, int v)
    {
        Span<byte> b = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(b, v);
        w.Write(b);
    }

    static void WriteValue(BinaryWriter w, byte type, object value)
    {
        switch (type)
        {
            case 7: case 11: case 12:
            {
                var (n, data) = ((int, byte[]))value;
                WriteInt(w, n);
                w.Write(data);
                break;
            }
            case 8: WriteString(w, value); break;
            case 9:
            {
                var list = (TagList)value;
                w.Write(list.ElementType);
                WriteInt(w, list.Items.Count);
                foreach (var item in list.Items) WriteValue(w, list.ElementType, item);
                break;
            }
            case 10:
                foreach (var (name, tag) in (Compound)value)
                {
                    w.Write(tag.Type);
                    WriteString(w, name);
                    WriteValue(w, tag.Type, tag.Value);
                }
                w.Write((byte)0);
                break;
            default: w.Write((byte[])value); break;
        }
    }
}
