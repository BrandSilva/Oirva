using Microsoft.Data.Sqlite;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Oirva;

record Entry(long Id, string Text)
{
    public override string ToString() => Text;
}

sealed class Journal : IDisposable
{
    static Journal() => SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_winsqlite3());
    readonly SqliteConnection db;
    public const int Size = 50;

    public Journal(Profile profile)
    {
        Directory.CreateDirectory(Profile.Home);
        db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Profile.Media("detecciones.db"), Pooling = false }.ToString());
        db.Open();
        using var setup = Command("PRAGMA secure_delete=ON; CREATE TABLE IF NOT EXISTS history(id INTEGER PRIMARY KEY AUTOINCREMENT, payload BLOB NOT NULL);");
        setup.ExecuteNonQuery();
        using var version = Command("PRAGMA user_version");
        if (Convert.ToInt32(version.ExecuteScalar()) == 0)
        {
            using var tx = db.BeginTransaction();
            foreach (string line in profile.History.AsEnumerable().Reverse()) Add(line, tx);
            using var mark = Command("PRAGMA user_version=1");
            mark.Transaction = tx;
            mark.ExecuteNonQuery();
            tx.Commit();
        }
        if (profile.History.Count > 0) { profile.History.Clear(); profile.Save(); }
    }

    SqliteCommand Command(string sql)
    {
        var command = db.CreateCommand();
        command.CommandText = sql;
        return command;
    }
    public long Add(string line, SqliteTransaction? tx = null)
    {
        using var cmd = Command("INSERT INTO history(payload) VALUES($data)");
        cmd.Transaction = tx;
        cmd.Parameters.AddWithValue("$data", ProtectedData.Protect(Encoding.UTF8.GetBytes(line), null, DataProtectionScope.CurrentUser));
        cmd.ExecuteNonQuery();
        using var identity = Command("SELECT last_insert_rowid()");
        identity.Transaction = tx;
        return Convert.ToInt64(identity.ExecuteScalar());
    }
    public void Revise(long id, string text)
    {
        using var cmd = Command("UPDATE history SET payload=$data WHERE id=$id");
        cmd.Parameters.AddWithValue("$data", ProtectedData.Protect(Encoding.UTF8.GetBytes(text), null, DataProtectionScope.CurrentUser));
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }
    public int Count()
    {
        using var cmd = Command("SELECT COUNT(*) FROM history");
        return Convert.ToInt32(cmd.ExecuteScalar());
    }
    public List<Entry> Read(int page, int size = Size)
    {
        using var cmd = Command("SELECT id,payload FROM history ORDER BY id DESC LIMIT $n OFFSET $offset");
        cmd.Parameters.AddWithValue("$n", size);
        cmd.Parameters.AddWithValue("$offset", page * Size);
        using var reader = cmd.ExecuteReader();
        var list = new List<Entry>();
        while (reader.Read())
        {
            string text = Encoding.UTF8.GetString(ProtectedData.Unprotect((byte[])reader[1], null, DataProtectionScope.CurrentUser));
            list.Add(new(reader.GetInt64(0), text));
        }
        return list;
    }
    public void Delete(long? id = null)
    {
        using var cmd = Command(id.HasValue ? "DELETE FROM history WHERE id=$id" : "DELETE FROM history");
        if (id.HasValue) cmd.Parameters.AddWithValue("$id", id.Value);
        cmd.ExecuteNonQuery();
    }
    public void Dispose() => db.Dispose();
}
