using Microsoft.EntityFrameworkCore;
using SkinHolderAPI.Models;

namespace SkinHolderAPI.DataService.Contexts;

public partial class SkinHolderDbContext : DbContext
{
    public SkinHolderDbContext(DbContextOptions<SkinHolderDbContext> options)
        : base(options)
    {
    }

    public virtual DbSet<Item> Items { get; set; }

    public virtual DbSet<Itemprecio> Itemprecios { get; set; }

    public virtual DbSet<Loginlockout> Loginlockouts { get; set; }

    public virtual DbSet<Registro> Registros { get; set; }

    public virtual DbSet<Session> Sessions { get; set; }

    public virtual DbSet<User> Users { get; set; }

    public virtual DbSet<Useritem> Useritems { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasCollation("ci_ai", locale: "und-u-ks-level1", provider: "icu", deterministic: false);

        modelBuilder.Entity<Item>(entity =>
        {
            entity.HasKey(e => e.Itemid).HasName("items_pkey");

            entity.ToTable("items");

            entity.HasIndex(e => e.Markethashname, "ux_items_markethashname").IsUnique();

            entity.Property(e => e.Itemid).HasColumnName("itemid");
            entity.Property(e => e.Markethashname)
                .HasMaxLength(300)
                .UseCollation("C")
                .HasColumnName("markethashname");
        });

        modelBuilder.Entity<Itemprecio>(entity =>
        {
            entity.HasKey(e => e.Itemprecioid).HasName("itemprecio_pkey");

            entity.ToTable("itemprecio", tb => tb.HasCheckConstraint("ck_itemprecio_cantidad", "cantidad > 0"));

            entity.HasIndex(e => new { e.Itemid, e.Registroid }, "ix_itemprecio_itemid_registroid");

            entity.HasIndex(e => new { e.Registroid, e.Itemid }, "ux_itemprecio_registroid_itemid").IsUnique();

            entity.Property(e => e.Itemprecioid).HasColumnName("itemprecioid");
            entity.Property(e => e.Registroid).HasColumnName("registroid");
            entity.Property(e => e.Itemid).HasColumnName("itemid");
            entity.Property(e => e.Cantidad).HasColumnName("cantidad");
            entity.Property(e => e.Preciomediocompra)
                .HasPrecision(10, 2)
                .HasColumnName("preciomediocompra");
            entity.Property(e => e.Preciosteam)
                .HasPrecision(10, 2)
                .HasColumnName("preciosteam");
            entity.Property(e => e.Preciocsfloat)
                .HasPrecision(10, 2)
                .HasColumnName("preciocsfloat");
            entity.Property(e => e.Preciobuff)
                .HasPrecision(10, 2)
                .HasColumnName("preciobuff");

            entity.HasOne(d => d.Item).WithMany(p => p.Itemprecios)
                .HasForeignKey(d => d.Itemid)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("fk_itemid_itemprecio");

            entity.HasOne(d => d.Registro).WithMany(p => p.Itemprecios)
                .HasForeignKey(d => d.Registroid)
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("fk_registroid_itemprecio");
        });

        modelBuilder.Entity<Loginlockout>(entity =>
        {
            entity.HasKey(e => e.Username).HasName("loginlockouts_pkey");

            entity.ToTable("loginlockouts");

            entity.Property(e => e.Username)
                .HasMaxLength(30)
                .UseCollation("ci_ai")
                .HasColumnName("username");
            entity.Property(e => e.Failedattempts).HasColumnName("failedattempts");
            entity.Property(e => e.Lockeduntil)
                .HasColumnType("timestamp(0) with time zone")
                .HasColumnName("lockeduntil");
            entity.Property(e => e.Lastfailureat)
                .HasColumnType("timestamp(0) with time zone")
                .HasColumnName("lastfailureat");
        });

        modelBuilder.Entity<Registro>(entity =>
        {
            entity.HasKey(e => e.Registroid).HasName("registros_pkey");

            entity.ToTable("registros");

            entity.HasIndex(e => new { e.Userid, e.Fechahora, e.Registroid }, "ix_registros_userid_fechahora_registroid");

            entity.Property(e => e.Registroid).HasColumnName("registroid");
            entity.Property(e => e.Userid).HasColumnName("userid");
            entity.Property(e => e.Fechahora)
                .HasColumnType("timestamp(0) without time zone")
                .HasColumnName("fechahora");
            entity.Property(e => e.Totalsteam)
                .HasPrecision(14, 2)
                .HasColumnName("totalsteam");
            entity.Property(e => e.Totalcsfloat)
                .HasPrecision(14, 2)
                .HasColumnName("totalcsfloat");
            entity.Property(e => e.Totalbuff)
                .HasPrecision(14, 2)
                .HasColumnName("totalbuff");

            entity.HasOne(d => d.User).WithMany(p => p.Registros)
                .HasForeignKey(d => d.Userid)
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("fk_userid_registros");
        });

        modelBuilder.Entity<Session>(entity =>
        {
            entity.HasKey(e => e.Sessionid).HasName("sessions_pkey");

            entity.ToTable("sessions", tb => tb.HasCheckConstraint("ck_sessions_refreshtokenhash", "octet_length(refreshtokenhash) = 32"));

            entity.HasIndex(e => e.Publicid, "ux_sessions_publicid").IsUnique();

            entity.HasIndex(e => new { e.Userid, e.Revokedat, e.Expiresat }, "ix_sessions_userid_revokedat_expiresat");

            entity.Property(e => e.Sessionid).HasColumnName("sessionid");
            entity.Property(e => e.Publicid).HasColumnName("publicid");
            entity.Property(e => e.Userid).HasColumnName("userid");
            entity.Property(e => e.Client)
                .HasMaxLength(10)
                .HasColumnName("client");
            entity.Property(e => e.Devicename)
                .HasMaxLength(100)
                .HasColumnName("devicename");
            entity.Property(e => e.Ipaddress)
                .HasMaxLength(45)
                .HasColumnName("ipaddress");
            entity.Property(e => e.Useragent)
                .HasMaxLength(512)
                .HasColumnName("useragent");
            entity.Property(e => e.Refreshtokenhash).HasColumnName("refreshtokenhash");
            entity.Property(e => e.Createdat)
                .HasColumnType("timestamp(0) with time zone")
                .HasColumnName("createdat");
            entity.Property(e => e.Lastusedat)
                .HasColumnType("timestamp(0) with time zone")
                .HasColumnName("lastusedat");
            entity.Property(e => e.Expiresat)
                .HasColumnType("timestamp(0) with time zone")
                .HasColumnName("expiresat");
            entity.Property(e => e.Absoluteexpiresat)
                .HasColumnType("timestamp(0) with time zone")
                .HasColumnName("absoluteexpiresat");
            entity.Property(e => e.Revokedat)
                .HasColumnType("timestamp(0) with time zone")
                .HasColumnName("revokedat");
            entity.Property(e => e.Revokereason)
                .HasMaxLength(20)
                .HasColumnName("revokereason");

            entity.HasOne(d => d.User).WithMany(p => p.Sessions)
                .HasForeignKey(d => d.Userid)
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("fk_userid_sessions");
        });

        modelBuilder.Entity<User>(entity =>
        {
            entity.HasKey(e => e.Userid).HasName("users_pkey");

            entity.ToTable("users");

            entity.HasIndex(e => e.Username, "ux_users_username").IsUnique();

            entity.Property(e => e.Userid).HasColumnName("userid");
            entity.Property(e => e.Createdat)
                .HasDefaultValueSql("(now() AT TIME ZONE 'Europe/Madrid')")
                .HasColumnType("timestamp(0) without time zone")
                .HasColumnName("createdat");
            entity.Property(e => e.Isactive)
                .IsRequired()
                .HasDefaultValue(true)
                .HasColumnName("isactive");
            entity.Property(e => e.Isbanned).HasColumnName("isbanned");
            entity.Property(e => e.Passwordhash)
                .HasMaxLength(128)
                .HasColumnName("passwordhash");
            entity.Property(e => e.Username)
                .HasMaxLength(30)
                .UseCollation("ci_ai")
                .HasColumnName("username");
        });

        modelBuilder.Entity<Useritem>(entity =>
        {
            entity.HasKey(e => e.Useritemid).HasName("useritems_pkey");

            entity.ToTable("useritems", tb =>
            {
                tb.HasCheckConstraint("ck_useritems_cantidad", "cantidad > 0");
                tb.HasCheckConstraint("ck_useritems_preciomediocompra", "preciomediocompra IS NULL OR preciomediocompra >= 0");
            });

            entity.HasIndex(e => e.Itemid, "fk_itemid_useritems");

            entity.HasIndex(e => new { e.Userid, e.Itemid }, "ux_useritems_userid_itemid").IsUnique();

            entity.Property(e => e.Useritemid)
                .ValueGeneratedOnAdd()
                .HasColumnName("useritemid");
            entity.Property(e => e.Userid).HasColumnName("userid");
            entity.Property(e => e.Itemid).HasColumnName("itemid");
            entity.Property(e => e.Cantidad).HasColumnName("cantidad");
            entity.Property(e => e.Preciomediocompra)
                .HasPrecision(10, 2)
                .HasColumnName("preciomediocompra");

            entity.HasOne(d => d.Item).WithMany(p => p.Useritems)
                .HasForeignKey(d => d.Itemid)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("fk_itemid_useritems");

            entity.HasOne(d => d.User).WithMany(p => p.Useritems)
                .HasForeignKey(d => d.Userid)
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("fk_userid_useritems");
        });

        OnModelCreatingPartial(modelBuilder);
    }

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder);
}
