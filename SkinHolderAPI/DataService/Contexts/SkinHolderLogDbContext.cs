using Microsoft.EntityFrameworkCore;
using SkinHolderAPI.Models.Logs;

namespace SkinHolderAPI.DataService.Contexts;

public partial class SkinHolderLogDbContext : DbContext
{
    public SkinHolderLogDbContext(DbContextOptions<SkinHolderLogDbContext> options)
        : base(options)
    {
    }

    public virtual DbSet<Logger> Loggers { get; set; }

    public virtual DbSet<Logplace> Logplaces { get; set; }

    public virtual DbSet<Logtype> Logtypes { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Logger>(entity =>
        {
            entity.HasKey(e => e.LoggerId).HasName("logger_pkey");

            entity.ToTable("logger");

            entity.HasIndex(e => e.LogPlaceId, "fk_logplaceid_logplace");

            entity.HasIndex(e => e.LogTypeId, "fk_logtypeid_logtype");

            entity.Property(e => e.LoggerId).HasColumnName("loggerid");
            entity.Property(e => e.LogDateTime)
                .HasColumnType("timestamp(0) without time zone")
                .HasColumnName("logdatetime");
            entity.Property(e => e.LogDescription)
                .HasMaxLength(5000)
                .HasColumnName("logdescription");
            entity.Property(e => e.LogPlaceId).HasColumnName("logplaceid");
            entity.Property(e => e.LogTypeId).HasColumnName("logtypeid");
            entity.Property(e => e.UserId).HasColumnName("userid");

            entity.HasOne(d => d.LogPlace).WithMany(p => p.Loggers)
                .HasForeignKey(d => d.LogPlaceId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("fk_logplaceid_logplace");

            entity.HasOne(d => d.LogType).WithMany(p => p.Loggers)
                .HasForeignKey(d => d.LogTypeId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("fk_logtypeid_logtype");
        });

        modelBuilder.Entity<Logplace>(entity =>
        {
            entity.HasKey(e => e.LogPlaceId).HasName("logplace_pkey");

            entity.ToTable("logplace");

            entity.Property(e => e.LogPlaceId).HasColumnName("logplaceid");
            entity.Property(e => e.PlaceName)
                .HasMaxLength(7)
                .HasColumnName("placename");
        });

        modelBuilder.Entity<Logtype>(entity =>
        {
            entity.HasKey(e => e.LogTypeId).HasName("logtype_pkey");

            entity.ToTable("logtype");

            entity.Property(e => e.LogTypeId).HasColumnName("logtypeid");
            entity.Property(e => e.TypeName)
                .HasMaxLength(7)
                .HasColumnName("typename");
        });

        OnModelCreatingPartial(modelBuilder);
    }

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder);
}
