using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Data.Sqlite;
using SkiaSharp;

namespace WhoShot.Core.Storage;

public class HistoryRecord
{
    public long Id { get; set; }
    public string FilePath { get; set; } = "";
    public string Timestamp { get; set; } = "";
    public int Width { get; set; }
    public int Height { get; set; }
    public string? OcrText { get; set; }
    public string? CloudUrl { get; set; }
    public bool IsFavorite { get; set; }
    public string Tags { get; set; } = "";
}

public class LocalVault
{
    private readonly string _dbPath;

    public LocalVault(string? dbPath = null)
    {
        if (string.IsNullOrEmpty(dbPath))
        {
            string appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WhoShot");
            Directory.CreateDirectory(appData);
            _dbPath = Path.Combine(appData, "history.db");
        }
        else
        {
            _dbPath = dbPath;
            Directory.CreateDirectory(Path.GetDirectoryName(_dbPath)!);
        }

        InitializeDatabase();
    }

    private SqliteConnection CreateOpenConnection()
    {
        var conn = new SqliteConnection($"Data Source={_dbPath};Cache=Shared;Mode=ReadWriteCreate;");
        conn.Open();
        try
        {
            using var pragmaCmd = conn.CreateCommand();
            pragmaCmd.CommandText = "PRAGMA journal_mode = WAL; PRAGMA synchronous = NORMAL; PRAGMA temp_store = MEMORY; PRAGMA cache_size = -2000;";
            pragmaCmd.ExecuteNonQuery();
        }
        catch { }
        return conn;
    }

    private void InitializeDatabase()
    {
        using var conn = CreateOpenConnection();
        string sql = @"
            CREATE TABLE IF NOT EXISTS Screenshots (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                FilePath TEXT NOT NULL,
                Timestamp TEXT NOT NULL,
                Width INTEGER,
                Height INTEGER,
                OcrText TEXT,
                CloudUrl TEXT,
                IsFavorite INTEGER DEFAULT 0,
                Tags TEXT DEFAULT ''
            );
            CREATE INDEX IF NOT EXISTS idx_timestamp ON Screenshots (Timestamp);
        ";
        using var cmd = new SqliteCommand(sql, conn);
        cmd.ExecuteNonQuery();

        // Mevcut veritabanları için güvenli şema göçü (IsFavorite, Tags)
        try { using var m1 = new SqliteCommand("ALTER TABLE Screenshots ADD COLUMN IsFavorite INTEGER DEFAULT 0;", conn); m1.ExecuteNonQuery(); } catch { }
        try { using var m2 = new SqliteCommand("ALTER TABLE Screenshots ADD COLUMN Tags TEXT DEFAULT '';", conn); m2.ExecuteNonQuery(); } catch { }

        // FTS5 Full-Text Search tablosunu dene
        try
        {
            string ftsSql = @"
                CREATE VIRTUAL TABLE IF NOT EXISTS Screenshots_Fts USING fts5(
                    FilePath,
                    OcrText,
                    content='Screenshots',
                    content_rowid='Id'
                );
                CREATE TRIGGER IF NOT EXISTS trg_screenshots_ai AFTER INSERT ON Screenshots BEGIN
                    INSERT INTO Screenshots_Fts(rowid, FilePath, OcrText) VALUES (new.Id, new.FilePath, new.OcrText);
                END;
                CREATE TRIGGER IF NOT EXISTS trg_screenshots_ad AFTER DELETE ON Screenshots BEGIN
                    INSERT INTO Screenshots_Fts(Screenshots_Fts, rowid, FilePath, OcrText) VALUES('delete', old.Id, old.FilePath, old.OcrText);
                END;
            ";
            using var ftsCmd = new SqliteCommand(ftsSql, conn);
            ftsCmd.ExecuteNonQuery();
        }
        catch { }
    }

    public void AddEntry(string filePath, int width, int height, string? ocrText = null, string? cloudUrl = null)
    {
        using var conn = CreateOpenConnection();
        string sql = "INSERT INTO Screenshots (FilePath, Timestamp, Width, Height, OcrText, CloudUrl) VALUES (@p1, @p2, @p3, @p4, @p5, @p6)";
        using var cmd = new SqliteCommand(sql, conn);
        cmd.Parameters.AddWithValue("@p1", filePath);
        cmd.Parameters.AddWithValue("@p2", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        cmd.Parameters.AddWithValue("@p3", width);
        cmd.Parameters.AddWithValue("@p4", height);
        cmd.Parameters.AddWithValue("@p5", (object?)ocrText ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@p6", (object?)cloudUrl ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    public List<HistoryRecord> GetRecent(int limit = 50)
    {
        var list = new List<HistoryRecord>();
        using var conn = CreateOpenConnection();
        string sql = "SELECT Id, FilePath, Timestamp, Width, Height, OcrText, CloudUrl, COALESCE(IsFavorite, 0), COALESCE(Tags, '') FROM Screenshots ORDER BY Id DESC LIMIT @limit";
        using var cmd = new SqliteCommand(sql, conn);
        cmd.Parameters.AddWithValue("@limit", limit);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(ReadRecord(reader));
        }
        return list;
    }

    private static HistoryRecord ReadRecord(SqliteDataReader reader) => new()
    {
        Id = reader.GetInt64(0),
        FilePath = reader.GetString(1),
        Timestamp = reader.GetString(2),
        Width = reader.GetInt32(3),
        Height = reader.GetInt32(4),
        OcrText = reader.IsDBNull(5) ? null : reader.GetString(5),
        CloudUrl = reader.IsDBNull(6) ? null : reader.GetString(6),
        IsFavorite = !reader.IsDBNull(7) && reader.GetInt32(7) == 1,
        Tags = reader.IsDBNull(8) ? "" : reader.GetString(8)
    };

    public List<HistoryRecord> Search(string query, int limit = 50)
    {
        var list = new List<HistoryRecord>();
        using var conn = CreateOpenConnection();

        // 1. Önce FTS5 Full-Text Search dene (Işık hızında semantik eşleşme)
        bool ftsSucceeded = false;
        try
        {
            string ftsSql = @"
                SELECT s.Id, s.FilePath, s.Timestamp, s.Width, s.Height, s.OcrText, s.CloudUrl, COALESCE(s.IsFavorite, 0), COALESCE(s.Tags, '')
                FROM Screenshots s
                JOIN Screenshots_Fts f ON s.Id = f.rowid
                WHERE Screenshots_Fts MATCH @q
                ORDER BY s.Id DESC
                LIMIT @limit
            ";
            using var ftsCmd = new SqliteCommand(ftsSql, conn);
            ftsCmd.Parameters.AddWithValue("@q", $"{query}*");
            ftsCmd.Parameters.AddWithValue("@limit", limit);
            using var reader = ftsCmd.ExecuteReader();
            while (reader.Read())
            {
                list.Add(ReadRecord(reader));
            }
            ftsSucceeded = true;
        }
        catch { }

        if (ftsSucceeded && list.Count > 0) return list;

        // 2. Fallback: Standart LIKE sorgusu (Dosya adı, OCR metni ve Etiketler)
        string sql = "SELECT Id, FilePath, Timestamp, Width, Height, OcrText, CloudUrl, COALESCE(IsFavorite, 0), COALESCE(Tags, '') FROM Screenshots WHERE FilePath LIKE @q OR OcrText LIKE @q OR Tags LIKE @q ORDER BY Id DESC LIMIT @limit";
        using var cmd = new SqliteCommand(sql, conn);
        cmd.Parameters.AddWithValue("@q", $"%{query}%");
        cmd.Parameters.AddWithValue("@limit", limit);
        using var fallbackReader = cmd.ExecuteReader();
        while (fallbackReader.Read())
        {
            list.Add(ReadRecord(fallbackReader));
        }
        return list;
    }

    public void SetFavorite(long id, bool isFavorite)
    {
        if (id <= 0) return;
        using var conn = CreateOpenConnection();
        using var cmd = new SqliteCommand("UPDATE Screenshots SET IsFavorite = @fav WHERE Id = @id", conn);
        cmd.Parameters.AddWithValue("@fav", isFavorite ? 1 : 0);
        cmd.Parameters.AddWithValue("@id", id);
        cmd.ExecuteNonQuery();
    }

    public void SetTags(long id, string tags)
    {
        if (id <= 0) return;
        using var conn = CreateOpenConnection();
        using var cmd = new SqliteCommand("UPDATE Screenshots SET Tags = @tags WHERE Id = @id", conn);
        cmd.Parameters.AddWithValue("@tags", tags ?? "");
        cmd.Parameters.AddWithValue("@id", id);
        cmd.ExecuteNonQuery();
    }

    public void PruneOldRecords(int retentionDays)
    {
        if (retentionDays <= 0) return;
        try
        {
            using var conn = CreateOpenConnection();
            var cutoff = DateTime.Now.AddDays(-retentionDays).ToString("yyyy-MM-dd HH:mm:ss");
            string sql = "DELETE FROM Screenshots WHERE Timestamp < @cutoff";
            using var cmd = new SqliteCommand(sql, conn);
            cmd.Parameters.AddWithValue("@cutoff", cutoff);
            cmd.ExecuteNonQuery();
        }
        catch { }
    }

    public void DeleteEntry(long id)
    {
        using var conn = CreateOpenConnection();
        string sql = "DELETE FROM Screenshots WHERE Id = @id";
        using var cmd = new SqliteCommand(sql, conn);
        cmd.Parameters.AddWithValue("@id", id);
        cmd.ExecuteNonQuery();
    }
}
