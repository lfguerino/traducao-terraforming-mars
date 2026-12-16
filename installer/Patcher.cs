// Aplica a tradução ao data.unity3d do Terraforming Mars (Unity 6, bundle UnityFS).
// Só o trecho final do bundle (a partir do bloco onde começa o resources.assets) é
// regravado, sem compressão; os blocos anteriores são copiados byte a byte.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;

static class Patcher
{
    // ---------------- tradução embutida ----------------
    public static Dictionary<string, string> LoadTranslation()
    {
        Dictionary<string, string> d = new Dictionary<string, string>();
        using (Stream rs = Assembly.GetExecutingAssembly().GetManifestResourceStream("traducao.bin.gz"))
        {
            if (rs == null) throw new Exception("Recurso interno ausente: traducao.bin.gz");
            using (GZipStream gz = new GZipStream(rs, CompressionMode.Decompress))
            using (BinaryReader br = new BinaryReader(gz, Encoding.UTF8))
            {
                if (new string(br.ReadChars(4)) != "TMPT") throw new Exception("Tradução embutida inválida.");
                int n = br.ReadInt32();
                for (int i = 0; i < n; i++)
                {
                    string k = Encoding.UTF8.GetString(br.ReadBytes(br.ReadInt32()));
                    string v = Encoding.UTF8.GetString(br.ReadBytes(br.ReadInt32()));
                    d[k] = v;
                }
            }
        }
        return d;
    }

    // ---------------- utilidades big-endian ----------------
    static uint BEu32(byte[] b, int p) { return (uint)(b[p] << 24 | b[p + 1] << 16 | b[p + 2] << 8 | b[p + 3]); }
    static long BEi64(byte[] b, int p) { return ((long)BEu32(b, p) << 32) | BEu32(b, p + 4); }
    static ushort BEu16(byte[] b, int p) { return (ushort)(b[p] << 8 | b[p + 1]); }
    static void W32(Stream s, uint v) { s.WriteByte((byte)(v >> 24)); s.WriteByte((byte)(v >> 16)); s.WriteByte((byte)(v >> 8)); s.WriteByte((byte)v); }
    static void W64(Stream s, long v) { W32(s, (uint)(v >> 32)); W32(s, (uint)v); }
    static void W16(Stream s, ushort v) { s.WriteByte((byte)(v >> 8)); s.WriteByte((byte)v); }
    static void WStr(Stream s, string t) { byte[] b = Encoding.UTF8.GetBytes(t); s.Write(b, 0, b.Length); s.WriteByte(0); }
    static void Pad(Stream s, int a) { while (s.Position % a != 0) s.WriteByte(0); }

    static string ReadCStr(Stream s)
    {
        List<byte> l = new List<byte>();
        int c;
        while ((c = s.ReadByte()) > 0) l.Add((byte)c);
        return Encoding.UTF8.GetString(l.ToArray());
    }

    static byte[] ReadExact(Stream s, int n)
    {
        byte[] b = new byte[n];
        int o = 0;
        while (o < n)
        {
            int r = s.Read(b, o, n - o);
            if (r <= 0) throw new EndOfStreamException();
            o += r;
        }
        return b;
    }

    // ---------------- LZ4 (formato de bloco) ----------------
    public static byte[] Lz4Decode(byte[] src, int uncompressed)
    {
        byte[] dst = new byte[uncompressed];
        int sp = 0, dp = 0;
        while (sp < src.Length)
        {
            int token = src[sp++];
            int lit = token >> 4;
            if (lit == 15) { int b; do { b = src[sp++]; lit += b; } while (b == 255); }
            Buffer.BlockCopy(src, sp, dst, dp, lit);
            sp += lit; dp += lit;
            if (sp >= src.Length) break;
            int off = src[sp] | src[sp + 1] << 8;
            sp += 2;
            int ml = token & 15;
            if (ml == 15) { int b; do { b = src[sp++]; ml += b; } while (b == 255); }
            ml += 4;
            int mp = dp - off;
            if (off <= 0 || mp < 0) throw new Exception("LZ4 corrompido.");
            for (int i = 0; i < ml; i++) dst[dp++] = dst[mp++];
        }
        if (dp != uncompressed) throw new Exception("LZ4: tamanho inesperado.");
        return dst;
    }

    static byte[] Decompress(byte[] data, int usize, int flags)
    {
        int c = flags & 0x3F;
        if (c == 0) return data;
        if (c == 2 || c == 3) return Lz4Decode(data, usize);
        throw new Exception("Compressão não suportada no bundle (tipo " + c + ").");
    }

    class Block { public uint U, C; public ushort F; }
    class Node { public long Off, Size; public uint F; public string Name; }

    // ---------------- bundle ----------------
    // Lê src e grava dst traduzido. Retorna quantos textos foram trocados.
    public static int PatchBundle(string src, string dst, Dictionary<string, string> pt, Action<int, string> progress)
    {
        using (FileStream fs = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20))
        {
            string sig = ReadCStr(fs);
            if (sig != "UnityFS") throw new Exception("O data.unity3d não está no formato esperado (UnityFS).");
            byte[] h = ReadExact(fs, 4);
            uint ver = BEu32(h, 0);
            string uver = ReadCStr(fs), urev = ReadCStr(fs);
            byte[] h2 = ReadExact(fs, 20);
            uint csz = BEu32(h2, 8), usz = BEu32(h2, 12), flags = BEu32(h2, 16);
            if ((flags & 0x80) != 0) throw new Exception("Layout de bundle não suportado (informações no final).");
            if (ver >= 7) fs.Position = (fs.Position + 15) & ~15L;
            byte[] info = Decompress(ReadExact(fs, (int)csz), (int)usz, (int)flags);
            if ((flags & 0x200) != 0) fs.Position = (fs.Position + 15) & ~15L;
            long dataStart = fs.Position;

            int p = 16;
            int nb = (int)BEu32(info, p); p += 4;
            List<Block> blocks = new List<Block>();
            for (int i = 0; i < nb; i++) { blocks.Add(new Block { U = BEu32(info, p), C = BEu32(info, p + 4), F = BEu16(info, p + 8) }); p += 10; }
            int nn = (int)BEu32(info, p); p += 4;
            List<Node> nodes = new List<Node>();
            for (int i = 0; i < nn; i++)
            {
                Node n = new Node { Off = BEi64(info, p), Size = BEi64(info, p + 8), F = BEu32(info, p + 16) };
                p += 20;
                int e = Array.IndexOf(info, (byte)0, p);
                n.Name = Encoding.UTF8.GetString(info, p, e - p);
                p = e + 1;
                nodes.Add(n);
            }

            Node target = nodes.Find(delegate(Node n) { return n.Name == "resources.assets"; });
            if (target == null) throw new Exception("resources.assets não encontrado no bundle.");

            // bloco onde começa o resources.assets
            long uPos = 0, cPos = 0;
            int k = 0;
            for (; k < blocks.Count; k++)
            {
                if (uPos + blocks[k].U > target.Off) break;
                uPos += blocks[k].U; cPos += blocks[k].C;
            }
            long tailU = uPos, prefixC = cPos;

            progress(20, "Lendo os textos do jogo...");
            fs.Position = dataStart + prefixC;
            MemoryStream tail = new MemoryStream();
            for (int i = k; i < blocks.Count; i++)
            {
                byte[] raw = ReadExact(fs, (int)blocks[i].C);
                byte[] dec = Decompress(raw, (int)blocks[i].U, blocks[i].F);
                tail.Write(dec, 0, dec.Length);
            }
            byte[] t = tail.ToArray();

            int rel = (int)(target.Off - tailU);
            byte[] assets = new byte[target.Size];
            Buffer.BlockCopy(t, rel, assets, 0, assets.Length);

            progress(35, "Aplicando a tradução...");
            int changed;
            byte[] newAssets = PatchSerialized(assets, pt, out changed);
            long delta = newAssets.Length - assets.Length;

            byte[] newTail = new byte[t.Length + delta];
            Buffer.BlockCopy(t, 0, newTail, 0, rel);
            Buffer.BlockCopy(newAssets, 0, newTail, rel, newAssets.Length);
            Buffer.BlockCopy(t, rel + assets.Length, newTail, rel + newAssets.Length, t.Length - rel - assets.Length);
            foreach (Node n in nodes) if (n.Off > target.Off) n.Off += delta;
            target.Size = newAssets.Length;

            List<Block> nbks = blocks.GetRange(0, k);
            const int CH = 131072;
            for (int o = 0; o < newTail.Length; o += CH)
            {
                uint len = (uint)Math.Min(CH, newTail.Length - o);
                nbks.Add(new Block { U = len, C = len, F = 0 });
            }

            MemoryStream ni = new MemoryStream();
            ni.Write(info, 0, 16);
            W32(ni, (uint)nbks.Count);
            foreach (Block b in nbks) { W32(ni, b.U); W32(ni, b.C); W16(ni, b.F); }
            W32(ni, (uint)nodes.Count);
            foreach (Node n in nodes) { W64(ni, n.Off); W64(ni, n.Size); W32(ni, n.F); WStr(ni, n.Name); }
            byte[] infoOut = ni.ToArray();

            progress(45, "Gravando o arquivo traduzido...");
            using (FileStream os = new FileStream(dst, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1 << 20))
            {
                WStr(os, sig); W32(os, ver); WStr(os, uver); WStr(os, urev);
                long sizePos = os.Position;
                W64(os, 0);
                W32(os, (uint)infoOut.Length); W32(os, (uint)infoOut.Length);
                W32(os, flags & ~0x3Fu);
                if (ver >= 7) Pad(os, 16);
                os.Write(infoOut, 0, infoOut.Length);
                if ((flags & 0x200) != 0) Pad(os, 16);

                fs.Position = dataStart;
                byte[] buf = new byte[1 << 20];
                long left = prefixC, total = prefixC;
                while (left > 0)
                {
                    int r = fs.Read(buf, 0, (int)Math.Min(buf.Length, left));
                    if (r <= 0) throw new EndOfStreamException();
                    os.Write(buf, 0, r);
                    left -= r;
                    progress(45 + (int)(45 * (total - left) / Math.Max(1, total)), null);
                }
                os.Write(newTail, 0, newTail.Length);
                long size = os.Length;
                os.Position = sizePos;
                W64(os, size);
            }
            return changed;
        }
    }

    // ---------------- SerializedFile (resources.assets) ----------------
    class Rd
    {
        public byte[] B; public int P; public bool BE;
        public Rd(byte[] b, int p, bool be) { B = b; P = p; BE = be; }
        public int I32() { int v = BE ? (int)BEu32(B, P) : BitConverter.ToInt32(B, P); P += 4; return v; }
        public short I16() { short v = BE ? (short)BEu16(B, P) : BitConverter.ToInt16(B, P); P += 2; return v; }
        public long I64() { long v = BE ? BEi64(B, P) : BitConverter.ToInt64(B, P); P += 8; return v; }
        public byte U8() { return B[P++]; }
        public string CStr() { int e = Array.IndexOf(B, (byte)0, P); string s = Encoding.UTF8.GetString(B, P, e - P); P = e + 1; return s; }
        public void Align4() { P = (P + 3) & ~3; }
    }

    static byte[] PatchSerialized(byte[] a, Dictionary<string, string> pt, out int changed)
    {
        uint version = BEu32(a, 8);
        if (version < 22) throw new Exception("Versão de arquivo Unity não suportada (" + version + ").");
        bool be = a[16] != 0;
        long dataOffset = BEi64(a, 32);
        Rd r = new Rd(a, 48, be);
        r.CStr();          // versão do Unity
        r.I32();           // plataforma
        bool typeTree = r.U8() != 0;
        if (typeTree) throw new Exception("Formato com typetree não suportado por este instalador.");
        int nt = r.I32();
        List<int> classIds = new List<int>();
        for (int i = 0; i < nt; i++)
        {
            int cid = r.I32();
            r.U8();                 // isStrippedType
            r.I16();                // scriptTypeIndex
            if (cid == 114) r.P += 16; // scriptID
            r.P += 16;              // oldTypeHash
            classIds.Add(cid);
        }
        int no = r.I32();
        long[] starts = new long[no]; uint[] sizes = new uint[no]; int[] startPos = new int[no]; int[] sizePos = new int[no]; int[] tids = new int[no];
        for (int i = 0; i < no; i++)
        {
            r.Align4();
            r.I64();                // pathID
            startPos[i] = r.P; starts[i] = r.I64();
            sizePos[i] = r.P; sizes[i] = (uint)r.I32();
            tids[i] = r.I32();
        }

        int idx = -1;
        for (int i = 0; i < no && idx < 0; i++)
        {
            if (classIds[tids[i]] != 114 || sizes[i] < 100000) continue;
            int s = (int)(dataOffset + starts[i]);
            int lim = Math.Min(64, (int)sizes[i]);
            string head = Encoding.ASCII.GetString(a, s, lim);
            if (head.Contains("I2Languages")) idx = i;
        }
        if (idx < 0) throw new Exception("Tabela de textos (I2Languages) não encontrada.");

        int st = (int)(dataOffset + starts[idx]);
        byte[] obj = new byte[sizes[idx]];
        Buffer.BlockCopy(a, st, obj, 0, obj.Length);
        byte[] nobj = PatchI2(obj, pt, out changed);

        long oldEnd = Align8(starts[idx] + obj.Length), newEnd = Align8(starts[idx] + nobj.Length);
        long shift = newEnd - oldEnd;
        int restFrom = (int)Math.Min(a.Length, dataOffset + oldEnd);
        int newLen = (int)(dataOffset + newEnd) + (a.Length - restFrom);
        if (restFrom == a.Length) newLen = (int)(dataOffset + starts[idx] + nobj.Length);
        byte[] o = new byte[newLen];
        Buffer.BlockCopy(a, 0, o, 0, st);
        Buffer.BlockCopy(nobj, 0, o, st, nobj.Length);
        if (restFrom < a.Length) Buffer.BlockCopy(a, restFrom, o, (int)(dataOffset + newEnd), a.Length - restFrom);

        for (int i = 0; i < no; i++)
            if (starts[i] > starts[idx]) PutI64(o, startPos[i], starts[i] + shift, be);
        PutI32(o, sizePos[idx], nobj.Length, be);
        // tamanho do arquivo no cabeçalho (big-endian, v22+)
        long fsz = o.Length;
        for (int i = 0; i < 8; i++) o[24 + i] = (byte)(fsz >> (56 - 8 * i));
        return o;
    }

    static long Align8(long v) { return (v + 7) & ~7L; }
    static void PutI32(byte[] b, int p, int v, bool be)
    {
        if (be) { b[p] = (byte)(v >> 24); b[p + 1] = (byte)(v >> 16); b[p + 2] = (byte)(v >> 8); b[p + 3] = (byte)v; }
        else Buffer.BlockCopy(BitConverter.GetBytes(v), 0, b, p, 4);
    }
    static void PutI64(byte[] b, int p, long v, bool be)
    {
        if (be) for (int i = 0; i < 8; i++) b[p + i] = (byte)(v >> (56 - 8 * i));
        else Buffer.BlockCopy(BitConverter.GetBytes(v), 0, b, p, 8);
    }

    // ---------------- I2 LanguageSourceAsset ----------------
    static string RStr(byte[] b, ref int p)
    {
        int n = BitConverter.ToInt32(b, p); p += 4;
        string s = Encoding.UTF8.GetString(b, p, n);
        p = (p + n + 3) & ~3;
        return s;
    }
    static void WS(MemoryStream m, string s)
    {
        byte[] d = Encoding.UTF8.GetBytes(s);
        m.Write(BitConverter.GetBytes(d.Length), 0, 4);
        m.Write(d, 0, d.Length);
        while (m.Position % 4 != 0) m.WriteByte(0);
    }

    static byte[] PatchI2(byte[] b, Dictionary<string, string> pt, out int changed)
    {
        changed = 0;
        int p = 28;
        RStr(b, ref p);       // m_Name
        p += 12;
        MemoryStream m = new MemoryStream(b.Length + (b.Length >> 2));
        m.Write(b, 0, p);
        int count = BitConverter.ToInt32(b, p); p += 4;
        m.Write(BitConverter.GetBytes(count), 0, 4);
        for (int i = 0; i < count; i++)
        {
            string key = RStr(b, ref p);
            WS(m, key);
            m.Write(b, p, 4); p += 4;                        // TermType
            int nl = BitConverter.ToInt32(b, p); p += 4;
            m.Write(BitConverter.GetBytes(nl), 0, 4);
            for (int j = 0; j < nl; j++)
            {
                string s = RStr(b, ref p);
                string tr;
                if (j == 0 && pt.TryGetValue(key, out tr) && tr != s) { s = tr; changed++; }
                WS(m, s);
            }
            int fl = BitConverter.ToInt32(b, p);             // Flags (byte[])
            int flLen = 4 + ((fl + 3) & ~3);
            m.Write(b, p, flLen); p += flLen;
            int nt = BitConverter.ToInt32(b, p); p += 4;     // Languages_Touch
            m.Write(BitConverter.GetBytes(nt), 0, 4);
            for (int j = 0; j < nt; j++) WS(m, RStr(b, ref p));
        }
        m.Write(b, p, b.Length - p);
        return m.ToArray();
    }
}
