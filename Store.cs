using Microsoft.Data.Sqlite;

namespace ContractCheck;

public record Run(long Id, string CreatedAt, string Start, string End, string Folder, int People, string Note);

public class Store
{
    public string DbPath { get; }
    readonly string _cs;

    /// Beside the exe. AppContext.BaseDirectory would be the temp folder a single-file exe unpacks to.
    public static string DefaultPath => Path.Combine(Path.GetDirectoryName(Environment.ProcessPath)!, "contracts.db");

    public Store(string? path = null)
    {
        DbPath = path ?? DefaultPath;
        _cs = $"Data Source={DbPath};Foreign Keys=True";
        using var c = Open();
        Exec(c, """
            create table if not exists runs(id integer primary key, created_at text not null, start text not null, end text not null, folder text not null, people integer not null);
            create table if not exists contracts(id integer primary key, run_id integer not null references runs on delete cascade, path text not null, pages text not null,
                file_id text, doc_id text, name text not null, hire_date text, start text, end text, expected_start text not null, expected_end text not null,
                id_ok integer not null, period_ok integer not null, signed integer not null, note text not null);
            create index if not exists contracts_run on contracts(run_id);
            create table if not exists unsigned(run_id integer not null references runs on delete cascade, national_id text not null, name text not null, hire_date text, state text not null);
            create index if not exists unsigned_run on unsigned(run_id);
            create table if not exists renames(id integer primary key, batch integer not null, old_path text not null, new_path text not null);
            """);
        // databases made before 1.2 have no note
        if (Query(c, "select count(*) from pragma_table_info('runs') where name='note'", r => r.GetInt32(0))[0] == 0)
            Exec(c, "alter table runs add column note text not null default ''");
    }

    SqliteConnection Open()
    {
        var c = new SqliteConnection(_cs);
        c.Open();
        return c;
    }

    static SqliteCommand Cmd(SqliteConnection c, string sql, params object?[] args)
    {
        var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        for (int i = 0; i < args.Length; i++) cmd.Parameters.AddWithValue($"${i + 1}", args[i] ?? DBNull.Value);
        return cmd;
    }

    static void Exec(SqliteConnection c, string sql, params object?[] args)
    {
        using var cmd = Cmd(c, sql, args);
        cmd.ExecuteNonQuery();
    }

    static List<T> Query<T>(SqliteConnection c, string sql, Func<SqliteDataReader, T> map, params object?[] args)
    {
        using var cmd = Cmd(c, sql, args);
        using var r = cmd.ExecuteReader();
        var res = new List<T>();
        while (r.Read()) res.Add(map(r));
        return res;
    }

    static string? Str(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);

    public long Save(string start, string end, string folder, int people, string note, List<ContractRow> rows, List<Unsigned> unsigned)
    {
        using var c = Open();
        using var tx = c.BeginTransaction();
        var now = DateTime.Now;
        long id = Query(c, "insert into runs(created_at,start,end,folder,people,note) values($1,$2,$3,$4,$5,$6) returning id", r => r.GetInt64(0),
            $"{PersianText.FromGregorian(now)} {now:HH:mm}", start, end, folder, people, note)[0];
        foreach (var r in rows)
            Exec(c, "insert into contracts(run_id,path,pages,file_id,doc_id,name,hire_date,start,end,expected_start,expected_end,id_ok,period_ok,signed,note) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13,$14,$15)",
                id, r.Path, r.Pages, r.FileId, r.DocId, r.Name, r.HireDate, r.Start, r.End, r.ExpectedStart, r.ExpectedEnd, r.IdOk, r.PeriodOk, r.Signed, r.Note);
        foreach (var u in unsigned)
            Exec(c, "insert into unsigned values($1,$2,$3,$4,$5)", id, u.NationalId, u.Name, u.HireDate, u.State);
        tx.Commit();
        return id;
    }

    public List<Run> Runs()
    {
        using var c = Open();
        return Query(c, "select id,created_at,start,end,folder,people,note from runs order by id desc",
            r => new Run(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetInt32(5), r.GetString(6)));
    }

    /// Deletes the check with its contract and unsigned rows (on delete cascade).
    public void Delete(long runId)
    {
        using var c = Open();
        Exec(c, "delete from runs where id=$1", runId);
    }

    public List<ContractRow> Contracts(long runId)
    {
        using var c = Open();
        return Query(c, "select id,path,pages,file_id,doc_id,name,hire_date,start,end,expected_start,expected_end,id_ok,period_ok,signed,note from contracts where run_id=$1 order by id",
            r => new ContractRow
            {
                Id = r.GetInt64(0), Path = r.GetString(1), Pages = r.GetString(2), FileId = Str(r, 3), DocId = Str(r, 4), Name = r.GetString(5), HireDate = Str(r, 6),
                Start = Str(r, 7), End = Str(r, 8), ExpectedStart = r.GetString(9), ExpectedEnd = r.GetString(10),
                IdOk = r.GetBoolean(11), PeriodOk = r.GetBoolean(12), Signed = r.GetBoolean(13), Note = r.GetString(14)
            }, runId);
    }

    public List<Unsigned> Unsigned(long runId)
    {
        using var c = Open();
        return Query(c, "select national_id,name,hire_date,state from unsigned where run_id=$1 order by rowid",
            r => new Unsigned(r.GetString(0), r.GetString(1), Str(r, 2), r.GetString(3)), runId);
    }

    /// Renames a file, keeps the old name for undo and points saved checks at the new one; all or nothing.
    public void Rename(long batch, string from, string to)
    {
        using var c = Open();
        using var tx = c.BeginTransaction();
        Exec(c, "insert into renames(batch,old_path,new_path) values($1,$2,$3)", batch, from, to);
        Exec(c, "update contracts set path=$2 where path=$1", from, to);
        File.Move(from, to);                                    // throws when the target exists
        tx.Commit();
    }

    /// The newest batch that has not been put back.
    public List<(long Id, string From, string To)> LastRenames()
    {
        using var c = Open();
        return Query(c, "select id,old_path,new_path from renames where batch=(select max(batch) from renames) order by id desc",
            r => (r.GetInt64(0), r.GetString(1), r.GetString(2)));
    }

    /// False when the renamed file is gone from its folder; the record is dropped then too.
    public bool UndoRename(long id, string from, string to)
    {
        using var c = Open();
        using var tx = c.BeginTransaction();
        Exec(c, "delete from renames where id=$1", id);
        bool gone = !File.Exists(to) && Directory.Exists(Path.GetDirectoryName(to));
        if (!gone)
        {
            Exec(c, "update contracts set path=$2 where path=$1", to, from);
            File.Move(to, from);
        }
        tx.Commit();
        return !gone;
    }

    public string? ContractPath(long id)
    {
        using var c = Open();
        return Query(c, "select path from contracts where id=$1", r => r.GetString(0), id).FirstOrDefault();
    }
}
