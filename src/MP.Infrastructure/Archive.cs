using Microsoft.EntityFrameworkCore;
using MP.Application;
using MP.Domain;

namespace MP.Infrastructure;

// Неизменные варианты хранятся отдельно. Для статистики на бой приходится
// только одна ссылка, поэтому замена результата не складывает расходы дважды.
public sealed class Archive : DbContext, IArchive
{
    private sealed class Variant
    {
        public long Id { get; set; }
        public required string Battle { get; set; }
        public int Seed { get; set; }
        public long TimeMs { get; set; }
        public required string Data { get; set; }
    }

    private sealed class Choice
    {
        public required string Battle { get; set; }
        public long VariantId { get; set; }
    }

    private DbSet<Variant> Runs => Set<Variant>();
    private DbSet<Choice> Choices => Set<Choice>();

    public Archive(string path) : base(new DbContextOptionsBuilder<Archive>()
        .UseSqlite(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
        {
            DataSource = path, ForeignKeys = true, Pooling = false
        }.ToString()).Options)
    {
        Database.EnsureCreated();
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.Entity<Variant>().HasKey(x => x.Id);
        builder.Entity<Choice>().HasKey(x => x.Battle);
        builder.Entity<Choice>().HasOne<Variant>().WithMany().HasForeignKey(x => x.VariantId);
    }

    public long Save(RunRecord record)
    {
        var variant = new Variant { Battle = record.Report.Battle, Seed = record.Report.Seed,
            TimeMs = record.Report.TimeMs, Data = Files.Write(record) };
        Runs.Add(variant);
        SaveChanges();
        Entry(variant).State = EntityState.Detached;
        return variant.Id;
    }

    public RunRecord Get(long id)
    {
        string? text = Runs.Where(x => x.Id == id).Select(x => x.Data).SingleOrDefault();
        return Files.Read<RunRecord>(text ?? throw Missing(id));
    }

    public IReadOnlyList<RunInfo> List() => Runs.OrderBy(r => r.Id)
        .Select(r => new RunInfo(r.Id, r.Battle, r.Seed, r.TimeMs,
            Choices.Any(c => c.VariantId == r.Id))).ToArray();

    public void Select(long id)
    {
        using var tx = Database.BeginTransaction();
        SelectInTransaction(id);
        tx.Commit();
    }

    internal void SelectInTransaction(long id)
    {
        var battle = Runs.Where(r => r.Id == id).Select(r => r.Battle).SingleOrDefault() ?? throw Missing(id);
        var existing = Choices.SingleOrDefault(x => x.Battle == battle);
        if (existing == null) Choices.Add(new() { Battle = battle, VariantId = id });
        else existing.VariantId = id;
        SaveChanges();
        ChangeTracker.Clear();
    }

    internal void ClearForRestore()
    {
        Choices.ExecuteDelete();
        Runs.ExecuteDelete();
        Database.ExecuteSqlRaw("DELETE FROM WorkspaceDocuments");
        ChangeTracker.Clear();
    }

    internal void RestoreVariant(long id, RunRecord record)
    {
        Runs.Add(new Variant { Id = id, Battle = record.Report.Battle, Seed = record.Report.Seed,
            TimeMs = record.Report.TimeMs, Data = Files.Write(record) });
        SaveChanges();
        ChangeTracker.Clear();
    }

    public IReadOnlyList<RunRecord> Selected() => Runs.Where(r => Choices.Any(c => c.VariantId == r.Id))
        .OrderBy(x => x.Id).Select(x => x.Data).AsEnumerable().Select(Files.Read<RunRecord>).ToArray();

    private static ArgumentException Missing(long id) => new($"Вариант №{id} отсутствует в архиве.");
}
