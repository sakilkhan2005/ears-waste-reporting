using System.Text.Json;
using Ears.Application.Abstractions;
using Ears.Domain.Companies;
using Ears.Domain.Processing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Ears.Infrastructure.Persistence;

/// <summary>
/// EARS database. Every company-owned table carries CompanyCode, and two layers keep companies apart:
/// 1. EF Core query filters (below) – work on every provider, including SQLite on a developer PC;
/// 2. SQL Server row-level security (migration AddRowLevelSecurity) – enforced by Azure SQL itself, so even a
///    hand-written query or a reporting tool connected as the app cannot read another company's rows.
/// </summary>
public sealed class EarsDbContext(DbContextOptions<EarsDbContext> options, ICompanyAccess access) : DbContext(options)
{
    public ICompanyAccess Access { get; } = access;

    public DbSet<Company> Companies => Set<Company>();
    public DbSet<VendorAccount> VendorAccounts => Set<VendorAccount>();
    public DbSet<SourceDocument> Documents => Set<SourceDocument>();
    public DbSet<ProcessingJob> Jobs => Set<ProcessingJob>();
    public DbSet<InvoiceRecord> Invoices => Set<InvoiceRecord>();
    public DbSet<InvoiceLineRecord> InvoiceLines => Set<InvoiceLineRecord>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<EnvironmentalActivity> Activities => Set<EnvironmentalActivity>();
    public DbSet<ReportingPeriod> Periods => Set<ReportingPeriod>();
    public DbSet<ReportSnapshot> Snapshots => Set<ReportSnapshot>();

    // Evaluated per query, so one model serves every user.
    private bool AllCompanies => Access.AllCompanies;
    private IReadOnlyCollection<string> AllowedCompanies => Access.Companies;

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Company>(e =>
        {
            e.HasKey(c => c.Code);
            e.Property(c => c.Code).HasMaxLength(20);
            e.Property(c => c.LegalName).HasMaxLength(200);
            e.Property(c => c.Abn).HasMaxLength(20);
            e.Property(c => c.Aliases).HasConversion(ListConverter, ListComparer).HasMaxLength(1000);
        });

        b.Entity<VendorAccount>(e =>
        {
            e.Property<int>("Id");
            e.HasKey("Id");
            e.Property(v => v.VendorName).HasMaxLength(200);
            e.Property(v => v.AccountNumber).HasMaxLength(50);
            e.Property(v => v.CompanyCode).HasMaxLength(20);
            e.HasIndex(v => new { v.VendorName, v.AccountNumber }).IsUnique();
        });

        b.Entity<SourceDocument>(e =>
        {
            e.ToTable("Documents");
            e.Property(d => d.CompanyCode).HasMaxLength(20);
            e.Property(d => d.FileName).HasMaxLength(260);
            e.Property(d => d.ContentHash).HasMaxLength(64);
            e.Property(d => d.BlobPath).HasMaxLength(400);
            e.Property(d => d.UploadedBy).HasMaxLength(200);
            e.Property(d => d.Status).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(d => d.ContentHash).IsUnique();
            e.HasQueryFilter(d => AllCompanies || (d.CompanyCode != null && AllowedCompanies.Contains(d.CompanyCode)));
        });

        b.Entity<ProcessingJob>(e =>
        {
            e.ToTable("Jobs");
            e.Property(j => j.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(j => j.LockedBy).HasMaxLength(100);
            e.Property(j => j.ConcurrencyStamp).IsConcurrencyToken();
            e.HasIndex(j => new { j.Status, j.AvailableAt });
            e.HasOne<SourceDocument>().WithMany().HasForeignKey(j => j.DocumentId);
        });

        b.Entity<InvoiceRecord>(e =>
        {
            e.ToTable("Invoices");
            e.Property(i => i.CompanyCode).HasMaxLength(20);
            e.Property(i => i.CompanyMatchMethod).HasConversion<string>().HasMaxLength(20);
            e.Property(i => i.CompanyMatchReason).HasMaxLength(500);
            e.Property(i => i.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(i => i.Engine).HasMaxLength(100);
            e.Property(i => i.Tier).HasMaxLength(20);
            e.Property(i => i.AdapterKey).HasMaxLength(50);
            e.Property(i => i.VendorName).HasMaxLength(200);
            e.Property(i => i.VendorAbn).HasMaxLength(20);
            e.Property(i => i.VendorAccountNumber).HasMaxLength(50);
            e.Property(i => i.BillToName).HasMaxLength(300);
            e.Property(i => i.BillToAbn).HasMaxLength(20);
            e.Property(i => i.SiteAddress).HasMaxLength(500);
            e.Property(i => i.InvoiceNumber).HasMaxLength(100);
            e.Property(i => i.PoNumber).HasMaxLength(100);
            e.Property(i => i.Currency).HasMaxLength(3);
            e.Property(i => i.ReviewedBy).HasMaxLength(200);
            e.Property(i => i.ReviewNote).HasMaxLength(1000);
            e.Property(i => i.ReviewReasons).HasConversion(ListConverter, ListComparer);
            e.Property(i => i.Issues).HasConversion(ListConverter, ListComparer);
            foreach (var p in new[] { nameof(InvoiceRecord.SubtotalExGst), nameof(InvoiceRecord.Gst), nameof(InvoiceRecord.TotalIncGst) })
                e.Property(p).HasPrecision(18, 2);
            e.HasIndex(i => new { i.CompanyCode, i.Status });
            e.HasIndex(i => new { i.VendorName, i.InvoiceNumber });
            e.HasOne<SourceDocument>().WithMany().HasForeignKey(i => i.DocumentId);
            e.HasMany(i => i.Lines).WithOne().HasForeignKey(l => l.InvoiceId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(i => AllCompanies || (i.CompanyCode != null && AllowedCompanies.Contains(i.CompanyCode)));
        });

        b.Entity<InvoiceLineRecord>(e =>
        {
            e.ToTable("InvoiceLines");
            e.Property(l => l.CompanyCode).HasMaxLength(20);
            e.Property(l => l.ItemCode).HasMaxLength(50);
            e.Property(l => l.Description).HasMaxLength(500);
            e.Property(l => l.CustomerRef).HasMaxLength(100);
            e.Property(l => l.SalesOrder).HasMaxLength(100);
            e.Property(l => l.Uom).HasMaxLength(20);
            e.Property(l => l.BinSize).HasMaxLength(20);
            e.Property(l => l.LineType).HasMaxLength(20);
            foreach (var p in new[] { nameof(InvoiceLineRecord.Quantity), nameof(InvoiceLineRecord.WeightKg), nameof(InvoiceLineRecord.UnitPrice) })
                e.Property(p).HasPrecision(18, 4);
            foreach (var p in new[] { nameof(InvoiceLineRecord.AmountExGst), nameof(InvoiceLineRecord.Gst), nameof(InvoiceLineRecord.AmountIncGst) })
                e.Property(p).HasPrecision(18, 2);
            e.HasQueryFilter(l => AllCompanies || (l.CompanyCode != null && AllowedCompanies.Contains(l.CompanyCode)));
        });

        b.Entity<EnvironmentalActivity>(e =>
        {
            e.ToTable("EnvironmentalActivities");
            e.Property(a => a.CompanyCode).HasMaxLength(20);
            e.Property(a => a.ActivityType).HasMaxLength(20);
            e.Property(a => a.Period).HasMaxLength(7);
            e.Property(a => a.WasteStreamId).HasMaxLength(50);
            e.Property(a => a.WasteStream).HasMaxLength(100);
            e.Property(a => a.Treatment).HasMaxLength(50);
            e.Property(a => a.QuantityKg).HasPrecision(18, 3);
            e.Property(a => a.Unit).HasMaxLength(10);
            e.Property(a => a.Method).HasMaxLength(10);
            e.Property(a => a.Basis).HasMaxLength(300);
            e.Property(a => a.RulesVersion).HasMaxLength(50);
            e.Property(a => a.Problem).HasMaxLength(500);
            e.Property(a => a.Factor).HasPrecision(18, 4);
            e.HasIndex(a => new { a.CompanyCode, a.Period });
            e.HasOne<ReportSnapshot>().WithMany().HasForeignKey(a => a.ReportSnapshotId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<InvoiceRecord>().WithMany().HasForeignKey(a => a.InvoiceId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<InvoiceLineRecord>().WithMany().HasForeignKey(a => a.InvoiceLineId).OnDelete(DeleteBehavior.NoAction);
            e.HasQueryFilter(a => AllCompanies || (a.CompanyCode != null && AllowedCompanies.Contains(a.CompanyCode)));
        });

        b.Entity<ReportingPeriod>(e =>
        {
            e.ToTable("ReportingPeriods");
            e.Property(p => p.CompanyCode).HasMaxLength(20);
            e.Property(p => p.Period).HasMaxLength(7);
            e.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(p => p.ClosedBy).HasMaxLength(200);
            e.Property(p => p.ReopenedBy).HasMaxLength(200);
            e.Property(p => p.ReopenReason).HasMaxLength(1000);
            e.Property(p => p.ConcurrencyStamp).IsConcurrencyToken();
            e.HasIndex(p => new { p.CompanyCode, p.Period }).IsUnique();
            e.HasOne<Company>().WithMany().HasForeignKey(p => p.CompanyCode).OnDelete(DeleteBehavior.NoAction);
            e.HasQueryFilter(p => AllCompanies || AllowedCompanies.Contains(p.CompanyCode));
        });

        b.Entity<ReportSnapshot>(e =>
        {
            e.ToTable("ReportSnapshots");
            e.Property(s => s.CompanyCode).HasMaxLength(20);
            e.Property(s => s.Period).HasMaxLength(7);
            e.Property(s => s.FileName).HasMaxLength(200);
            e.Property(s => s.BlobPath).HasMaxLength(400);
            e.Property(s => s.Sha256).HasMaxLength(64);
            e.Property(s => s.TotalKg).HasPrecision(18, 3);
            e.Property(s => s.RulesVersion).HasMaxLength(50);
            e.Property(s => s.CreatedBy).HasMaxLength(200);
            e.Property(s => s.Note).HasMaxLength(1000);
            e.HasIndex(s => new { s.CompanyCode, s.Period, s.Version }).IsUnique();
            e.HasOne<ReportingPeriod>().WithMany().HasForeignKey(s => s.ReportingPeriodId).OnDelete(DeleteBehavior.NoAction);
            e.HasQueryFilter(s => AllCompanies || AllowedCompanies.Contains(s.CompanyCode));
        });

        b.Entity<AuditEvent>(e =>
        {
            e.ToTable("AuditEvents");
            e.Property(a => a.User).HasMaxLength(200);
            e.Property(a => a.Action).HasMaxLength(50);
            e.Property(a => a.EntityType).HasMaxLength(50);
            e.Property(a => a.CompanyCode).HasMaxLength(20);
            e.Property(a => a.Details).HasMaxLength(2000);
            e.HasIndex(a => new { a.EntityType, a.EntityId });
        });

        // SQLite cannot sort or compare DateTimeOffset; store it as UTC ticks there. SQL Server keeps datetimeoffset.
        if (Database.IsSqlite())
        {
            foreach (var entity in b.Model.GetEntityTypes())
            foreach (var property in entity.GetProperties().Where(p => p.ClrType == typeof(DateTimeOffset) || p.ClrType == typeof(DateTimeOffset?)))
                property.SetValueConverter(property.ClrType == typeof(DateTimeOffset) ? DateConverter : NullableDateConverter);
        }
    }

    private static readonly JsonSerializerOptions Json = new();

    private static readonly Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<List<string>, string> ListConverter =
        new(v => JsonSerializer.Serialize(v, Json), v => JsonSerializer.Deserialize<List<string>>(v, Json) ?? new List<string>());

    private static readonly ValueComparer<List<string>> ListComparer =
        new((a, b) => (a ?? new List<string>()).SequenceEqual(b ?? new List<string>()), v => v.Aggregate(0, (h, s) => HashCode.Combine(h, s.GetHashCode())), v => v.ToList());

    private static readonly Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTimeOffset, long> DateConverter =
        new(v => v.UtcTicks, v => new DateTimeOffset(v, TimeSpan.Zero));

    private static readonly Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTimeOffset?, long?> NullableDateConverter =
        new(v => v.HasValue ? v.Value.UtcTicks : null, v => v.HasValue ? new DateTimeOffset(v.Value, TimeSpan.Zero) : null);
}
