using Microsoft.EntityFrameworkCore;
using PRPO.Core.Entities;

namespace PRPO.Infrastructure.Data
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }
        //  Utility
        public DbSet<UtilUser> UtilUsers { get; set; }

        //Master
        public DbSet<MsDokumen> MsDokumens { get; set; }
        public DbSet<MsDokumenDetail> MsDokumenDetails { get; set; }
        public DbSet<MsSupplier> MsSuppliers { get; set; }
        public DbSet<LookupDetail> LookupDetails { get; set; }
        public DbSet<LookupHeader> LookupHeaders { get; set; }
        public DbSet<MSVendor> MSVendors { get; set; }

        public DbSet<FileAttachment> FileAttachments { get; set; }

        public DbSet<MsProyek> MsProyeks { get; set; }
        public DbSet<MsUpah> MsUpahs { get; set; }
        public DbSet<MsSewa> MsSewas { get; set; }
        public DbSet<MSInfrastruktur> MSInfrastrukturs { get; set; }
        public DbSet<MSInfrastruktursaldo> MSInfrastruktursaldos { get; set; }
        public DbSet<MsTerminHdr> MsTerminHdrs { get; set; }
        public DbSet<MsTerminDtl> MsTerminDtls { get; set; }

        public DbSet<Rab> Rabs { get; set; }
        public DbSet<RabDetail> RabDetails { get; set; }
        public DbSet<RabDetailHistory> RabDetailHistories { get; set; }
        public DbSet<RabDetailHistoryItem> RabDetailHistoryItems { get; set; }

        public DbSet<TrRAB_BAHdr> TrRAB_BAHdrs { get; set; }
        public DbSet<TrRAB_BADtl> TrRAB_BADtls { get; set; }


        public DbSet<BOPHdr> BOPHdrs { get; set; }
        public DbSet<BOPDtl> BOPDtls { get; set; }


        public DbSet<trPRHdr> trPRHdrs { get; set; }
        public DbSet<trPRDtl> trPRDtls { get; set; }


        public DbSet<TrPOHdr> TrPOHdrs { get; set; }
        public DbSet<TrPODtl> TrPODtls { get; set; }


        public DbSet<TrTTBHdr> TrTTBHdrs{ get; set; }
        public DbSet<TrTTBDtl> TrTTBDtls { get; set; }



        public DbSet<TrPOPayment> TrPOPayments { get; set; }


        public DbSet<MsJadwalHdr> MsJadwalHdrs { get; set; }
        public DbSet<MsJadwalDtl> MsJadwalDtls { get; set; }


        public DbSet<TrStockOpnameHdr> TrStockOpnameHdrs { get; set; }
        public DbSet<TrStockOpnameDtl> TrStockOpnameDtls { get; set; }

        public DbSet<TrPemakaianBarangHdr> TrPemakaianBarangHdrs { get; set; }
        public DbSet<TrPemakaianBarangDtl> TrPemakaianBarangDtls { get; set; }

        public DbSet<SpkHdr> SpkHdrs { get; set; }
        public DbSet<TrSpkDtl> TrSpkDtls { get; set; }
        public DbSet<SpkDailyReport> SpkDailyReports { get; set; }

        public DbSet<SpkDailyReview> SpkDailyReviews { get; set; }

        public DbSet<TrxSendMessage> TrxSendMessages { get; set; }


        //utility
        public DbSet<UtilGroupMenu> UtilGroupMenus { get; set; }
        public DbSet<UtilMenu> UtilMenus { get; set; }
        public DbSet<UtilGroupUser> UtilGroupUsers { get; set; }
        public DbSet<UtilMenuControl> UtilMenuControls { get; set; }
        public DbSet<UtilButton> UtilButtons { get; set; }
        public DbSet<UtilGroupButtonPermission> UtilGroupButtonPermissions { get; set; }

        public DbSet<NotificationOutbox> NotificationOutboxes => Set<NotificationOutbox>();
        public DbSet<Notification> Notifications => Set<Notification>();






        //InteractiveMap
        public DbSet<SvgMapHdr> SvgMaps => Set<SvgMapHdr>();
        public DbSet<SvgSectorData> SvgSectorDatas => Set<SvgSectorData>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {

            modelBuilder.Entity<NotificationOutbox>(b =>
            {
                b.ToTable("NotificationOutbox");
                b.HasKey(x => x.Id);
                b.Property(x => x.Type).HasMaxLength(100).IsRequired();
                b.HasIndex(x => new { x.Status, x.CreatedAtUtc });

                // ⬇️ Pastikan EF tahu ini rowversion (store-generated, computed)
                b.Property(x => x.RowVersion)
                 .IsRowVersion()
                 .IsConcurrencyToken()
                 .ValueGeneratedOnAddOrUpdate();
            });

            modelBuilder.Entity<Notification>(b =>
            {
                b.ToTable("Notifications");
                b.HasKey(x => x.Id);
                b.Property(x => x.Title).HasMaxLength(200).IsRequired();
                b.Property(x => x.Url).HasMaxLength(500);
                b.Property(x => x.Severity).HasDefaultValue((byte)0);
                b.Property(x => x.CreatedAtUtc).HasDefaultValueSql("SYSUTCDATETIME()");
                b.HasIndex(x => new { x.UserId, x.IsRead, x.CreatedAtUtc });

                // ⬇️ Sama di sini
                b.Property(x => x.RowVersion)
                 .IsRowVersion()
                 .IsConcurrencyToken()
                 .ValueGeneratedOnAddOrUpdate();
            });



            modelBuilder.Entity<UtilGroupMenu>()
                .HasKey(UGM => new { UGM.KodeGroup, UGM.KodeMenu });

            modelBuilder.Entity<MsDokumenDetail>()
                .HasKey(MDD => new { MDD.KodePerusahaan, MDD.KodeCabang, MDD.KodeDivisi,MDD.KodeDokumen, MDD.Periode });

            modelBuilder.Entity<UtilMenu>()
        .HasOne(m => m.MenuControl)
        .WithOne(mc => mc.Menu)
        .HasForeignKey<UtilMenuControl>(mc => mc.KodeMenu);

            modelBuilder.Entity<MsJadwalHdr>()
          .HasIndex(h => h.NomorJadwal)
          .IsUnique();

            modelBuilder.Entity<MsJadwalDtl>()
                .HasOne(d => d.JadwalHdr)
                .WithMany(h => h.Details)
                .HasForeignKey(d => d.JadwalHdrId)
                .OnDelete(DeleteBehavior.Cascade);


            //InteractiveMap

            modelBuilder.Entity<SvgMapHdr>(e =>
            {
                e.ToTable("SvgMapHdr");          // <- penting
                e.HasKey(x => x.Id);
                e.Property(x => x.Name).HasMaxLength(200).IsRequired();
                e.Property(x => x.StoredFileName).HasMaxLength(260).IsRequired();
                e.Property(x => x.OriginalFileName).HasMaxLength(260).IsRequired();
                e.Property(x => x.UploadPath).HasMaxLength(260).IsRequired();
            });

            modelBuilder.Entity<SvgSectorData>(e =>
            {
                e.ToTable("SvgSectorData");      // <- penting
                e.HasKey(x => x.Id);
                e.Property(x => x.ElementId).HasMaxLength(200).IsRequired();
                e.HasIndex(x => new { x.MapId, x.ElementId }).IsUnique();

                e.HasOne(x => x.Map)
                 .WithMany(m => m.Sectors)
                 .HasForeignKey(x => x.MapId)
                 .OnDelete(DeleteBehavior.Cascade);
            });


            base.OnModelCreating(modelBuilder);
        }
    }
}
