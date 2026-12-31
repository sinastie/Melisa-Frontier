using System.Collections.Concurrent;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Robust.Shared.ContentPack;
using Robust.Shared.Network;

namespace Content.Server._Technovoid.Tattoo;

public sealed partial class TattooVaultSystem : EntitySystem
{
    [Dependency] private IResourceManager _res = default!;

    private const string FileName = "tattoos.db";
    private const string Memory = ":memory:";

    private static readonly TimeSpan Farewell = TimeSpan.FromSeconds(10);

    private readonly object _turn = new();
    private readonly ConcurrentDictionary<NetUserId, DateTime> _closed = new();
    private SqliteConnection? _db;
    private Task _last = Task.CompletedTask;

    public override void Initialize()
    {
        base.Initialize();
        var path = _res.UserData.RootDir is { } root ? Path.Combine(root, FileName) : Memory;
        try
        {
            _db = new SqliteConnection($"Data Source={path}");
            _db.Open();
            Execute("CREATE TABLE IF NOT EXISTS ink (player_guid TEXT NOT NULL, slot INTEGER NOT NULL, ink TEXT NOT NULL, PRIMARY KEY (player_guid, slot));");
            Execute("CREATE TABLE IF NOT EXISTS ban (player_guid TEXT PRIMARY KEY, until INTEGER NOT NULL, author TEXT NOT NULL);");
            ReadBans();
        }
        catch (Exception e)
        {
            Log.Error($"Tattoo storage did not open: {e}");
        }
    }

    public override void Shutdown()
    {
        base.Shutdown();
        Task last;
        lock (_turn)
        {
            last = _last;
        }
        if (!last.Wait(Farewell))
            Log.Error("Tattoo storage did not finish writing");
        _db?.Dispose();
        _db = null;
    }

    public Task<Dictionary<int, string>> Load(NetUserId user)
    {
        return Queue(() => Read(user), new Dictionary<int, string>());
    }

    public Task Save(NetUserId user, int slot, string ink)
    {
        return Queue(() => ink.Length == 0
            ? Execute("DELETE FROM ink WHERE player_guid = @g AND slot = @s;", ("@g", user.ToString()), ("@s", slot))
            : Execute("INSERT INTO ink (player_guid, slot, ink) VALUES (@g, @s, @i) ON CONFLICT(player_guid, slot) DO UPDATE SET ink = @i;",
                ("@g", user.ToString()), ("@s", slot), ("@i", ink)), 0);
    }

    public Task Wipe(NetUserId user)
    {
        return Queue(() => Execute("DELETE FROM ink WHERE player_guid = @g;", ("@g", user.ToString())), 0);
    }

    public Task Close(NetUserId user, DateTime until, string author)
    {
        _closed[user] = until;
        return Queue(() => Execute("INSERT INTO ban (player_guid, until, author) VALUES (@g, @u, @a) ON CONFLICT(player_guid) DO UPDATE SET until = @u, author = @a;",
            ("@g", user.ToString()), ("@u", new DateTimeOffset(until, TimeSpan.Zero).ToUnixTimeSeconds()), ("@a", author)), 0);
    }

    public bool Open(NetUserId user)
    {
        var open = ClosedUntil(user) != null;
        _closed.TryRemove(user, out _);
        Queue(() => Execute("DELETE FROM ban WHERE player_guid = @g;", ("@g", user.ToString())), 0);
        return open;
    }

    public DateTime? ClosedUntil(NetUserId user)
    {
        return _closed.TryGetValue(user, out var until) && until > DateTime.UtcNow ? until : null;
    }

    private Task<T> Queue<T>(Func<T> work, T failed)
    {
        lock (_turn)
        {
            var next = _last.ContinueWith(_ =>
            {
                try
                {
                    return _db == null ? failed : work();
                }
                catch (Exception e)
                {
                    Log.Error($"Tattoo storage query failed: {e}");
                    return failed;
                }
            }, TaskScheduler.Default);
            _last = next;
            return next;
        }
    }

    private Dictionary<int, string> Read(NetUserId user)
    {
        var inks = new Dictionary<int, string>();
        using var cmd = _db!.CreateCommand();
        cmd.CommandText = "SELECT slot, ink FROM ink WHERE player_guid = @g;";
        cmd.Parameters.AddWithValue("@g", user.ToString());
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            inks[reader.GetInt32(0)] = reader.GetString(1);
        return inks;
    }

    private void ReadBans()
    {
        using var cmd = _db!.CreateCommand();
        cmd.CommandText = "SELECT player_guid, until FROM ban;";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            if (Guid.TryParse(reader.GetString(0), out var guid))
                _closed[new NetUserId(guid)] = DateTimeOffset.FromUnixTimeSeconds(reader.GetInt64(1)).UtcDateTime;
        }
    }

    private int Execute(string sql, params (string Name, object Value)[] args)
    {
        using var cmd = _db!.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (name, value) in args)
            cmd.Parameters.AddWithValue(name, value);
        return cmd.ExecuteNonQuery();
    }
}
