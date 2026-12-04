// Adaptador de PRUEBA sobre libsqlite3 nativo (solo Linux/macOS). NO forma parte del producto.
using System.Runtime.InteropServices;
using System.Text;

namespace Microsoft.Data.Sqlite;

internal static class N
{
    const string L = "libsqlite3.so.0";
    [DllImport(L)] public static extern int sqlite3_open_v2(byte[] file, out IntPtr db, int flags, IntPtr vfs);
    [DllImport(L)] public static extern int sqlite3_close_v2(IntPtr db);
    [DllImport(L)] public static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int n, out IntPtr stmt, IntPtr tail);
    [DllImport(L)] public static extern int sqlite3_step(IntPtr stmt);
    [DllImport(L)] public static extern int sqlite3_finalize(IntPtr stmt);
    [DllImport(L)] public static extern int sqlite3_bind_parameter_index(IntPtr stmt, byte[] name);
    [DllImport(L)] public static extern int sqlite3_bind_null(IntPtr stmt, int i);
    [DllImport(L)] public static extern int sqlite3_bind_int64(IntPtr stmt, int i, long v);
    [DllImport(L)] public static extern int sqlite3_bind_double(IntPtr stmt, int i, double v);
    [DllImport(L)] public static extern int sqlite3_bind_text(IntPtr stmt, int i, byte[] v, int n, IntPtr destructor);
    [DllImport(L)] public static extern int sqlite3_column_type(IntPtr stmt, int i);
    [DllImport(L)] public static extern long sqlite3_column_int64(IntPtr stmt, int i);
    [DllImport(L)] public static extern double sqlite3_column_double(IntPtr stmt, int i);
    [DllImport(L)] public static extern IntPtr sqlite3_column_text(IntPtr stmt, int i);
    [DllImport(L)] public static extern int sqlite3_column_bytes(IntPtr stmt, int i);
    [DllImport(L)] public static extern IntPtr sqlite3_errmsg(IntPtr db);
    public static byte[] Z(string s) => Encoding.UTF8.GetBytes(s + "\0");
}

public class SqliteException : Exception { public SqliteException(string m) : base(m) { } }

public sealed class SqliteTransaction : IDisposable
{
    private readonly SqliteConnection _c; private bool _done;
    internal SqliteTransaction(SqliteConnection c) { _c = c; _c.Raw("BEGIN"); }
    public void Commit() { _c.Raw("COMMIT"); _done = true; }
    public void Dispose() { if (!_done) { try { _c.Raw("ROLLBACK"); } catch { } _done = true; } }
}

public sealed class SqliteConnection : IDisposable
{
    internal IntPtr Db; private readonly string _cs;
    public SqliteConnection(string cs) { _cs = cs; }
    public void Open()
    {
        var path = _cs.Substring("Data Source=".Length);
        if (N.sqlite3_open_v2(N.Z(path), out Db, 0x2 | 0x4 | 0x10000, IntPtr.Zero) != 0) throw new SqliteException("open failed");
    }
    public SqliteCommand CreateCommand() => new(this);
    public SqliteTransaction BeginTransaction() => new(this);
    internal void Raw(string sql) { using var c = CreateCommand(); c.CommandText = sql; c.ExecuteNonQuery(); }
    internal string Err() => Marshal.PtrToStringUTF8(N.sqlite3_errmsg(Db)) ?? "";
    public void Dispose() { if (Db != IntPtr.Zero) { N.sqlite3_close_v2(Db); Db = IntPtr.Zero; } }
}

public sealed class SqliteParameterCollection
{
    internal readonly List<(string, object?)> Items = new();
    public void AddWithValue(string name, object? value) => Items.Add((name, value));
}

public sealed class SqliteCommand : IDisposable
{
    private readonly SqliteConnection _c;
    public SqliteTransaction? Transaction { get; set; }
    public string CommandText { get; set; } = "";
    public SqliteParameterCollection Parameters { get; } = new();
    internal SqliteCommand(SqliteConnection c) { _c = c; }

    private IntPtr Prepare()
    {
        if (N.sqlite3_prepare_v2(_c.Db, N.Z(CommandText), -1, out var st, IntPtr.Zero) != 0) throw new SqliteException(_c.Err() + " :: " + CommandText);
        foreach (var (name, v) in Parameters.Items)
        {
            int i = N.sqlite3_bind_parameter_index(st, N.Z(name));
            if (i == 0) throw new SqliteException("parámetro desconocido " + name);
            switch (v)
            {
                case null or DBNull: N.sqlite3_bind_null(st, i); break;
                case string s: { var b = Encoding.UTF8.GetBytes(s); N.sqlite3_bind_text(st, i, b, b.Length, new IntPtr(-1)); break; }
                case double d: N.sqlite3_bind_double(st, i, d); break;
                case bool bo: N.sqlite3_bind_int64(st, i, bo ? 1 : 0); break;
                case int or long or short or byte: N.sqlite3_bind_int64(st, i, Convert.ToInt64(v)); break;
                default: throw new SqliteException("tipo no soportado " + v.GetType());
            }
        }
        return st;
    }
    public int ExecuteNonQuery() { var st = Prepare(); try { int rc = N.sqlite3_step(st); if (rc != 100 && rc != 101) throw new SqliteException(_c.Err() + " :: " + CommandText); return 0; } finally { N.sqlite3_finalize(st); } }
    public object? ExecuteScalar()
    {
        var st = Prepare();
        try
        {
            int rc = N.sqlite3_step(st); if (rc == 101) return null; if (rc != 100) throw new SqliteException(_c.Err());
            return SqliteDataReader.Get(st, 0);
        }
        finally { N.sqlite3_finalize(st); }
    }
    public SqliteDataReader ExecuteReader() => new(Prepare(), _c);
    public void Dispose() { }
}

public sealed class SqliteDataReader : IDisposable
{
    private IntPtr _st; private readonly SqliteConnection _c;
    internal SqliteDataReader(IntPtr st, SqliteConnection c) { _st = st; _c = c; }
    public bool Read() { int rc = N.sqlite3_step(_st); if (rc == 100) return true; if (rc == 101) return false; throw new SqliteException(_c.Err()); }
    public bool IsDBNull(int i) => N.sqlite3_column_type(_st, i) == 5;
    public long GetInt64(int i) => N.sqlite3_column_int64(_st, i);
    public int GetInt32(int i) => (int)N.sqlite3_column_int64(_st, i);
    public double GetDouble(int i) => N.sqlite3_column_double(_st, i);
    public string GetString(int i) => Marshal.PtrToStringUTF8(N.sqlite3_column_text(_st, i), N.sqlite3_column_bytes(_st, i)) ?? "";
    internal static object? Get(IntPtr st, int i) => N.sqlite3_column_type(st, i) switch
    {
        1 => N.sqlite3_column_int64(st, i), 2 => N.sqlite3_column_double(st, i),
        3 => Marshal.PtrToStringUTF8(N.sqlite3_column_text(st, i), N.sqlite3_column_bytes(st, i)), 5 => DBNull.Value, _ => null,
    };
    public void Dispose() { if (_st != IntPtr.Zero) { N.sqlite3_finalize(_st); _st = IntPtr.Zero; } }
}
