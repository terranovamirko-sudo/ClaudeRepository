using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace JwSync
{
    public sealed class SqliteException : Exception
    {
        public readonly int Code;
        public SqliteException(int code, string message) : base(message + " (SQLite " + code + ")") { Code = code; }
        /// <summary>Another program is using the database right now.</summary>
        public bool Busy { get { return (Code & 0xff) == 5 || (Code & 0xff) == 6; } }
    }

    /// <summary>A database opened with the SQLite library that is part of Windows (winsqlite3.dll).</summary>
    public sealed class Db : IDisposable
    {
        const string Lib = "winsqlite3";
        [DllImport(Lib)] static extern int sqlite3_open_v2(byte[] file, out IntPtr db, int flags, IntPtr vfs);
        [DllImport(Lib)] static extern int sqlite3_close_v2(IntPtr db);
        [DllImport(Lib)] static extern int sqlite3_busy_timeout(IntPtr db, int ms);
        [DllImport(Lib)] static extern IntPtr sqlite3_errmsg16(IntPtr db);
        [DllImport(Lib)] static extern int sqlite3_extended_errcode(IntPtr db);
        [DllImport(Lib)] static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int bytes, out IntPtr statement, IntPtr tail);
        [DllImport(Lib)] static extern int sqlite3_step(IntPtr statement);
        [DllImport(Lib)] static extern int sqlite3_finalize(IntPtr statement);
        [DllImport(Lib)] static extern int sqlite3_column_count(IntPtr statement);
        [DllImport(Lib)] static extern int sqlite3_column_type(IntPtr statement, int column);
        [DllImport(Lib)] static extern long sqlite3_column_int64(IntPtr statement, int column);
        [DllImport(Lib)] static extern double sqlite3_column_double(IntPtr statement, int column);
        [DllImport(Lib)] static extern IntPtr sqlite3_column_text16(IntPtr statement, int column);
        [DllImport(Lib)] static extern int sqlite3_column_bytes16(IntPtr statement, int column);
        [DllImport(Lib)] static extern int sqlite3_bind_int64(IntPtr statement, int index, long value);
        [DllImport(Lib)] static extern int sqlite3_bind_null(IntPtr statement, int index);
        [DllImport(Lib, CharSet = CharSet.Unicode)] static extern int sqlite3_bind_text16(IntPtr statement, int index, string value, int bytes, IntPtr destructor);
        [DllImport(Lib)] static extern int sqlite3_changes(IntPtr db);
        [DllImport(Lib)] static extern long sqlite3_last_insert_rowid(IntPtr db);
        [DllImport(Lib)] static extern IntPtr sqlite3_backup_init(IntPtr target, byte[] targetName, IntPtr source, byte[] sourceName);
        [DllImport(Lib)] static extern int sqlite3_backup_step(IntPtr backup, int pages);
        [DllImport(Lib)] static extern int sqlite3_backup_finish(IntPtr backup);

        const int Ok = 0, Row = 100, Done = 101, ReadWrite = 2, Create = 4;
        static readonly IntPtr Transient = new IntPtr(-1);
        IntPtr handle;

        public Db(string path, bool create = false)
        {
            int code = sqlite3_open_v2(Utf8(path), out handle, ReadWrite | (create ? Create : 0), IntPtr.Zero);
            if (code != Ok) { SqliteException e = Error(); Dispose(); throw e; }
            sqlite3_busy_timeout(handle, 5000);
        }

        /// <summary>Runs one statement and returns its rows. Values are long, double, string or null.</summary>
        public List<object[]> Query(string sql, params object[] values)
        {
            List<object[]> rows = new List<object[]>();
            IntPtr statement = Prepare(sql, values);
            try
            {
                for (int code; (code = sqlite3_step(statement)) != Done;)
                {
                    if (code != Row) throw Error();
                    object[] row = new object[sqlite3_column_count(statement)];
                    for (int i = 0; i < row.Length; i++) row[i] = Read(statement, i);
                    rows.Add(row);
                }
            }
            finally { sqlite3_finalize(statement); }
            return rows;
        }

        /// <summary>Runs one statement and returns how many rows it changed.</summary>
        public int Run(string sql, params object[] values)
        {
            Query(sql, values);
            return sqlite3_changes(handle);
        }

        public long Insert(string sql, params object[] values)
        {
            Query(sql, values);
            return sqlite3_last_insert_rowid(handle);
        }

        public object Value(string sql, params object[] values)
        {
            List<object[]> rows = Query(sql, values);
            return rows.Count == 0 ? null : rows[0][0];
        }

        public HashSet<string> Columns(string table)
        {
            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (object[] row in Query("PRAGMA table_info(" + table + ")")) names.Add((string)row[1]);
            return names;
        }

        /// <summary>Copies everything into a new file, including changes that the owner has not yet moved out of its log.</summary>
        public void CopyTo(string path)
        {
            using (Db target = new Db(path, true))
            {
                IntPtr backup = sqlite3_backup_init(target.handle, Utf8("main"), handle, Utf8("main"));
                if (backup == IntPtr.Zero) throw target.Error();
                int code;
                for (int tries = 0; (code = sqlite3_backup_step(backup, -1)) != Done && tries < 50; tries++) System.Threading.Thread.Sleep(100);
                int end = sqlite3_backup_finish(backup);
                if (code != Done || end != Ok) throw target.Error();
                target.Query("PRAGMA journal_mode=DELETE");
            }
        }

        IntPtr Prepare(string sql, object[] values)
        {
            byte[] text = Utf8(sql);
            IntPtr statement;
            if (sqlite3_prepare_v2(handle, text, text.Length, out statement, IntPtr.Zero) != Ok) throw Error();
            for (int i = 0; i < values.Length; i++)
            {
                object v = values[i];
                int code = v == null ? sqlite3_bind_null(statement, i + 1)
                    : v is string ? sqlite3_bind_text16(statement, i + 1, (string)v, ((string)v).Length * 2, Transient)
                    : sqlite3_bind_int64(statement, i + 1, Convert.ToInt64(v));
                if (code != Ok) { SqliteException e = Error(); sqlite3_finalize(statement); throw e; }
            }
            return statement;
        }

        static object Read(IntPtr statement, int column)
        {
            switch (sqlite3_column_type(statement, column))
            {
                case 1: return sqlite3_column_int64(statement, column);
                case 2: return sqlite3_column_double(statement, column);
                case 5: return null;
                default:
                    IntPtr text = sqlite3_column_text16(statement, column);
                    return Marshal.PtrToStringUni(text, sqlite3_column_bytes16(statement, column) / 2);
            }
        }

        SqliteException Error()
        {
            IntPtr text = sqlite3_errmsg16(handle);
            return new SqliteException(sqlite3_extended_errcode(handle), text == IntPtr.Zero ? "Errore" : Marshal.PtrToStringUni(text));
        }

        static byte[] Utf8(string s) { return Encoding.UTF8.GetBytes(s + "\0"); }

        public void Dispose()
        {
            if (handle != IntPtr.Zero) sqlite3_close_v2(handle);
            handle = IntPtr.Zero;
        }
    }
}
