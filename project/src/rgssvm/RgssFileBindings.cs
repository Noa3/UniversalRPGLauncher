using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UniversalRPG.RubyVm;

namespace UniversalRPG.RgssVm;

/// <summary>Restricted File/Dir/FileTest/IO classes. Everything goes through <see cref="IRgssFiles"/>; there is no way to reach the host disk.</summary>
public static class RgssFileBindings
{
    private sealed class Handle
    {
        public string Path = "";
        
        public byte[] Data = Array.Empty<byte>();
        public int Pos;
        public bool Writable, Closed, Dirty, Append;
    }

    public static void Install(Interp it, RgssWorld w)
    {
        var files = w.Files;
        var fileC = it.DefineClass("File", it.ObjectClass);
        var dirC = it.DefineClass("Dir", it.ObjectClass);
        var testM = it.DefineModule("FileTest");
        fileC.Consts["SEPARATOR"] = new RString("/");
        fileC.Allocator = c => new RObject(c) { Data = new Handle() };

        string P(object? o) => it.RStr(o).Value.Replace('\\', '/');
        RubyError Enoent(string p) => it.MakeError(it.ENOENTClass, "No such file or directory @ rb_sysopen - " + p);
        Handle H(object? self) { var h = (Handle)((RObject)self!).Data!; if (h.Closed) throw it.MakeError(it.IOErrorClass, "closed stream"); return h; }

        void Flush(Handle h)
        {
            if (!h.Writable || !h.Dirty) return;
            try { files.Write(h.Path, h.Data); } catch (UnauthorizedAccessException e) { throw it.MakeError(it.SecurityErrorClass, e.Message); } catch (System.IO.IOException e) { throw it.MakeError(it.IOErrorClass, e.Message); }
            h.Dirty = false;
        }
        Handle Open(string path, string mode)
        {
            var h = new Handle { Path = path };
            var m = mode.Replace("b", "").Replace("t", "");
            if (m.StartsWith("r"))
            {
                var d = files.Read(path) ?? throw Enoent(path);
                h.Data = d; h.Writable = m.Contains('+');
            }
            else if (m.StartsWith("w")) { h.Writable = true; h.Dirty = true; }
            else if (m.StartsWith("a")) { h.Writable = true; h.Append = true; h.Data = files.Read(path) ?? Array.Empty<byte>(); h.Pos = h.Data.Length; h.Dirty = true; }
            else throw it.ArgError("invalid access mode " + mode);
            return h;
        }
        void Put(Handle h, byte[] bytes)
        {
            if (!h.Writable) throw it.MakeError(it.IOErrorClass, "not opened for writing");
            if (h.Append) h.Pos = h.Data.Length;
            var end = h.Pos + bytes.Length;
            if (end > RgssFileSystem.MaxWriteBytes) throw it.MakeError(it.IOErrorClass, "file too large");
            if (end > h.Data.Length) Array.Resize(ref h.Data, end);
            Array.Copy(bytes, 0, h.Data, h.Pos, bytes.Length); h.Pos = end; h.Dirty = true;
        }
        byte[] Bytes(object? o) => o is RString s ? s.ToBytes() : Encoding.UTF8.GetBytes(it.ToStr(o));
        RString Str(byte[] b, bool bin) => RString.FromBytes(b, bin);

        it.Def(fileC, "initialize", -1, (i, self, a, b) => { ((RObject)self!).Data = Open(P(a[0]), a.Length > 1 && a[1] is RString m ? m.Value : "r"); return null; });
        it.DefS(fileC, "open", -1, (i, self, a, b) =>
        {
            var h = Open(P(a[0]), a.Length > 1 && a[1] is RString m ? m.Value : "r");
            var o = new RObject((RClass)self!) { Data = h };
            if (b == null) return o;
            try { return i.CallProcFull(b, new object?[] { o }, null); }
            finally { Flush(h); h.Closed = true; }
        });
        it.DefS(fileC, "new", -1, (i, self, a, b) => new RObject((RClass)self!) { Data = Open(P(a[0]), a.Length > 1 && a[1] is RString m ? m.Value : "r") });
        it.DefS(fileC, "read", -1, (i, self, a, b) => Str(files.Read(P(a[0])) ?? throw Enoent(P(a[0])), false));
        it.DefS(fileC, "binread", -1, (i, self, a, b) => Str(files.Read(P(a[0])) ?? throw Enoent(P(a[0])), true));
        it.DefS(fileC, "readlines", -1, (i, self, a, b) => new RArray((Encoding.UTF8.GetString(files.Read(P(a[0])) ?? throw Enoent(P(a[0]))).Split('\n')).Select(l => (object?)new RString(l)).ToList()));
        it.DefS(fileC, "write", -1, (i, self, a, b) => { var d = Bytes(a[1]); try { files.Write(P(a[0]), d); } catch (UnauthorizedAccessException e) { throw i.MakeError(i.SecurityErrorClass, e.Message); } return (long)d.Length; });
        it.DefS(fileC, "delete", -1, (i, self, a, b) => { foreach (var x in a) if (!files.Delete(P(x))) throw Enoent(P(x)); return (long)a.Length; });
        it.Alias(it.SingletonOf(fileC), "unlink", "delete");
        foreach (var target in new[] { fileC, dirC })
        {
            // exist? is available on File, FileTest and Dir
        }
        it.DefS(fileC, "exist?", 1, (i, self, a, b) => B(files.FileExists(P(a[0])) || files.DirectoryExists(P(a[0]))));
        it.DefS(fileC, "file?", 1, (i, self, a, b) => B(files.FileExists(P(a[0]))));
        it.DefS(fileC, "directory?", 1, (i, self, a, b) => B(files.DirectoryExists(P(a[0]))));
        it.DefS(fileC, "readable?", 1, (i, self, a, b) => B(files.FileExists(P(a[0]))));
        it.DefS(fileC, "writable?", 1, (i, self, a, b) => Interp.True);
        it.DefS(fileC, "size", 1, (i, self, a, b) => (long)(files.Read(P(a[0]))?.Length ?? throw Enoent(P(a[0]))));
        it.DefS(fileC, "zero?", 1, (i, self, a, b) => B((files.Read(P(a[0]))?.Length ?? 1) == 0));
        it.DefS(fileC, "basename", -1, (i, self, a, b) =>
        {
            var p = P(a[0]).TrimEnd('/'); var n = p.Substring(p.LastIndexOf('/') + 1);
            if (a.Length > 1) { var ext = it.RStr(a[1]).Value; if (ext == ".*") { var d = n.LastIndexOf('.'); if (d > 0) n = n.Substring(0, d); } else if (n.EndsWith(ext, StringComparison.Ordinal) && n.Length > ext.Length) n = n.Substring(0, n.Length - ext.Length); }
            return new RString(n);
        });
        it.DefS(fileC, "dirname", 1, (i, self, a, b) => { var p = P(a[0]); var ix = p.LastIndexOf('/'); return new RString(ix < 0 ? "." : ix == 0 ? "/" : p.Substring(0, ix)); });
        it.DefS(fileC, "extname", 1, (i, self, a, b) => { var n = P(a[0]); n = n.Substring(n.LastIndexOf('/') + 1); var d = n.LastIndexOf('.'); return new RString(d > 0 ? n.Substring(d) : ""); });
        it.DefS(fileC, "join", -1, (i, self, a, b) => new RString(string.Join("/", a.Select(x => P(x).Trim('/'))).Replace("//", "/")));
        it.DefS(fileC, "expand_path", -1, (i, self, a, b) => new RString(P(a[0])));

        it.Def(fileC, "read", -1, (i, self, a, b) =>
        {
            var h = H(self); var n = a.Length > 0 && a[0] != null ? Math.Min(I(a[0]), h.Data.Length - h.Pos) : h.Data.Length - h.Pos;
            if (n <= 0 && a.Length > 0 && a[0] != null) return null;
            var r = new byte[Math.Max(0, n)]; Array.Copy(h.Data, h.Pos, r, 0, r.Length); h.Pos += r.Length; return Str(r, a.Length > 0 && a[0] != null);
        });
        it.Def(fileC, "gets", -1, (i, self, a, b) =>
        {
            var h = H(self); if (h.Pos >= h.Data.Length) return null;
            var e = Array.IndexOf(h.Data, (byte)'\n', h.Pos); var end = e < 0 ? h.Data.Length : e + 1;
            var r = new byte[end - h.Pos]; Array.Copy(h.Data, h.Pos, r, 0, r.Length); h.Pos = end; return Str(r, false);
        });
        it.Def(fileC, "each_line", -1, (i, self, a, b) =>
        {
            var h = H(self);
            while (h.Pos < h.Data.Length) { var line = i.Send(self, "gets"); i.CallProcFull(b!, new[] { line }, null); }
            return self;
        });
        it.Def(fileC, "readlines", -1, (i, self, a, b) => { var l = new List<object?>(); object? x; while ((x = i.Send(self, "gets")) != null) l.Add(x); return new RArray(l); });
        it.Def(fileC, "getc", 0, (i, self, a, b) => { var h = H(self); if (h.Pos >= h.Data.Length) return null; return Str(new[] { h.Data[h.Pos++] }, false); });
        it.Def(fileC, "getbyte", 0, (i, self, a, b) => { var h = H(self); return h.Pos >= h.Data.Length ? null : (object)(long)h.Data[h.Pos++]; });
        it.Def(fileC, "eof?", 0, (i, self, a, b) => B(H(self).Pos >= H(self).Data.Length)); it.Alias(fileC, "eof", "eof?");
        it.Def(fileC, "rewind", 0, (i, self, a, b) => { H(self).Pos = 0; return 0L; });
        it.Def(fileC, "pos", 0, (i, self, a, b) => (long)H(self).Pos);
        it.Def(fileC, "seek", -1, (i, self, a, b) => { var h = H(self); h.Pos = Math.Clamp(I(a[0]), 0, h.Data.Length); return 0L; });
        it.Def(fileC, "size", 0, (i, self, a, b) => (long)H(self).Data.Length);
        // Save screens sort and mark files by modification time; the container keeps no times, so a file is "just now".
        it.Def(fileC, "mtime", 0, (i, self, a, b) => i.Send(i.ObjectClass.Consts["Time"], "now"));
        it.DefS(fileC, "mtime", 1, (i, self, a, b) => files.FileExists(P(a[0])) ? i.Send(i.ObjectClass.Consts["Time"], "now") : throw Enoent(P(a[0])));
        it.Def(fileC, "binmode", 0, (i, self, a, b) => self);
        it.Def(fileC, "sync=", 1, (i, self, a, b) => a[0]);
        it.Def(fileC, "path", 0, (i, self, a, b) => new RString(H(self).Path));
        it.Def(fileC, "write", -1, (i, self, a, b) => { var h = H(self); long n = 0; foreach (var x in a) { var d = Bytes(x); Put(h, d); n += d.Length; } return n; });
        it.Def(fileC, "<<", 1, (i, self, a, b) => { Put(H(self), Bytes(a[0])); return self; });
        it.Def(fileC, "print", -1, (i, self, a, b) => { foreach (var x in a) Put(H(self), Bytes(x)); return null; });
        it.Def(fileC, "puts", -1, (i, self, a, b) =>
        {
            var h = H(self); if (a.Length == 0) Put(h, new[] { (byte)'\n' });
            foreach (var x in a) { var s = Bytes(x); Put(h, s); if (s.Length == 0 || s[^1] != (byte)'\n') Put(h, new[] { (byte)'\n' }); }
            return null;
        });
        it.Def(fileC, "flush", 0, (i, self, a, b) => { Flush(H(self)); return self; });
        it.Def(fileC, "close", 0, (i, self, a, b) => { var h = (Handle)((RObject)self!).Data!; if (!h.Closed) { Flush(h); h.Closed = true; } return null; });
        it.Def(fileC, "closed?", 0, (i, self, a, b) => B(((Handle)((RObject)self!).Data!).Closed));

        // Marshal.dump(obj, io) and Marshal.load(io) route through write/read of these handles
        foreach (var m in new[] { testM })
        {
            it.DefS(m, "exist?", 1, (i, self, a, b) => B(files.FileExists(P(a[0])) || files.DirectoryExists(P(a[0]))));
            it.DefS(m, "file?", 1, (i, self, a, b) => B(files.FileExists(P(a[0]))));
            it.DefS(m, "directory?", 1, (i, self, a, b) => B(files.DirectoryExists(P(a[0]))));
            it.DefS(m, "size", 1, (i, self, a, b) => (long)(files.Read(P(a[0]))?.Length ?? 0));
        }

        List<string> Entries(string p) => files.List(p).ToList();
        it.DefS(dirC, "exist?", 1, (i, self, a, b) => B(files.DirectoryExists(P(a[0]))));
        it.DefS(dirC, "entries", 1, (i, self, a, b) => { var l = new List<object?> { new RString("."), new RString("..") }; l.AddRange(Entries(P(a[0])).Select(x => (object?)new RString(x))); return new RArray(l); });
        it.DefS(dirC, "foreach", 1, (i, self, a, b) => { foreach (var e in Entries(P(a[0]))) i.CallProcFull(b!, new object?[] { new RString(e) }, null); return null; });
        it.DefS(dirC, "mkdir", -1, (i, self, a, b) => 0L);
        it.DefS(dirC, "pwd", 0, (i, self, a, b) => new RString("."));
        it.DefS(dirC, "glob", -1, (i, self, a, b) =>
        {
            var pat = P(a[0]); var ix = pat.LastIndexOf('/'); var dir = ix < 0 ? "" : pat.Substring(0, ix); var fp = pat.Substring(ix + 1);
            var rx = new System.Text.RegularExpressions.Regex("^" + System.Text.RegularExpressions.Regex.Escape(fp).Replace("\\*", ".*").Replace("\\?", ".") + "$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            var res = Entries(dir.Length == 0 ? "." : dir).Where(e => rx.IsMatch(e)).Select(e => (object?)new RString(dir.Length > 0 ? dir + "/" + e : e)).ToList();
            if (b != null) { foreach (var r in res) i.CallProcFull(b, new[] { r }, null); return null; }
            return new RArray(res);
        });
        it.Alias(it.SingletonOf(dirC), "[]", "glob");
    }

    private static object B(bool v) => v ? Interp.True : Interp.False;
    private static int I(object? o) => o is long l ? (int)Math.Clamp(l, int.MinValue, int.MaxValue) : o is double d ? (int)d : throw new InvalidCastException();
}
