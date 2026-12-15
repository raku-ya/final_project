using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using FinalProject.Models;
using FinalProject.Models.Enums;

namespace FinalProject.Data
{
    public class ApplicationDbContext : IdentityDbContext<Account>
    {
        public ApplicationDbContext(
            DbContextOptions<ApplicationDbContext> options): base(options)
        {
        }

        public DbSet<Customer> Customers => Set<Customer>();

        public DbSet<Store> Stores => Set<Store>();

        public DbSet<Category> Categories => Set<Category>();

        public DbSet<StoreCategory> StoreCategories => Set<StoreCategory>();

        public DbSet<Item> Items => Set<Item>();

        public DbSet<StoreHour> StoreHours => Set<StoreHour>();

        public DbSet<StoreRating> StoreRatings => Set<StoreRating>();

        public DbSet<StoreReview> StoreReviews => Set<StoreReview>();

        public DbSet<FileMetadata> FileMetadata => Set<FileMetadata>();

        protected override void OnModelCreating(
            ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            builder.Entity<Account>(entity =>
            {
                entity.Property(a => a.CreatedAt)
                    .HasDefaultValueSql("SYSUTCDATETIME()");

                entity.HasIndex(a => a.NormalizedEmail)
                    .IsUnique()
                    .HasFilter("[NormalizedEmail] IS NOT NULL")
                    .HasDatabaseName("IX_AspNetUsers_NormalizedEmail");
            });

            builder.Entity<Customer>(entity =>
            {
                entity.HasKey(c => c.AccountId);

                entity.Property(c => c.DisplayName)
                    .HasMaxLength(100)
                    .IsRequired();

                entity.HasOne(c => c.Account)
                    .WithOne(a => a.Customer)
                    .HasForeignKey<Customer>(c => c.AccountId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<Store>(entity =>
            {
                entity.HasKey(s => s.AccountId);

                entity.Property(s => s.Name)
                    .HasMaxLength(150)
                    .IsRequired();

                entity.Property(s => s.Description)
                    .HasColumnType("nvarchar(max)");

                entity.Property(s => s.ApprovalStatus)
                    .HasConversion<int>()
                    .HasDefaultValue(StoreApprovalStatus.Pending);

                entity.Property(s => s.RejectionReason)
                    .HasMaxLength(500);

                entity.HasOne(s => s.Account)
                    .WithOne(a => a.Store)
                    .HasForeignKey<Store>(s => s.AccountId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(s => s.ReviewedBy)
                    .WithMany()
                    .HasForeignKey(s => s.ReviewedByAccountId)
                    .OnDelete(DeleteBehavior.NoAction);

                entity.HasOne(s => s.CoverImageFile)
                    .WithMany()
                    .HasForeignKey(s => s.CoverImageFileId)
                    .OnDelete(DeleteBehavior.NoAction);
            });

            builder.Entity<Category>(entity =>
            {
                entity.HasKey(c => c.Id);

                entity.Property(c => c.Name)
                    .HasMaxLength(100)
                    .IsRequired();

                entity.HasIndex(c => c.Name)
                    .IsUnique();
            });

            builder.Entity<StoreCategory>(entity =>
            {
                entity.HasKey(sc => new { sc.StoreId, sc.CategoryId });

                entity.HasOne(sc => sc.Store)
                    .WithMany(s => s.StoreCategories)
                    .HasForeignKey(sc => sc.StoreId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(sc => sc.Category)
                    .WithMany(c => c.StoreCategories)
                    .HasForeignKey(sc => sc.CategoryId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasIndex(sc => sc.CategoryId);
            });

            builder.Entity<Item>(entity =>
            {
                entity.HasKey(i => i.Id);

                entity.Property(i => i.Name)
                    .HasMaxLength(150)
                    .IsRequired();

                entity.Property(i => i.Description)
                    .HasColumnType("nvarchar(max)");

                entity.Property(i => i.Price)
                    .HasPrecision(8, 2)
                    .IsRequired();

                entity.Property(i => i.IsAvailable)
                    .HasDefaultValue(true);

                entity.HasOne(i => i.Store)
                    .WithMany(s => s.Items)
                    .HasForeignKey(i => i.StoreId)
                    .IsRequired()
                    .OnDelete(DeleteBehavior.Cascade);

                entity.ToTable(table =>
                    table.HasCheckConstraint(
                        "CK_Items_Price_NonNegative",
                        "[Price] >= 0"
                    ));

                entity.HasIndex(i => i.StoreId);

                entity.HasOne(i => i.ImageFile)
                    .WithMany()
                    .HasForeignKey(i => i.ImageFileId)
                    .OnDelete(DeleteBehavior.NoAction);
            });

            builder.Entity<StoreHour>(entity =>
            {
                entity.HasKey(sh => new { sh.StoreId, sh.DayOfWeek });

                entity.HasOne(sh => sh.Store)
                    .WithMany(s => s.StoreHours)
                    .HasForeignKey(sh => sh.StoreId)
                    .IsRequired()
                    .OnDelete(DeleteBehavior.Cascade);

                entity.Property(sh => sh.DayOfWeek)
                    .HasConversion<int>();

                entity.Property(sh => sh.OpenTime)
                    .HasColumnType("time");

                entity.Property(sh => sh.CloseTime)
                    .HasColumnType("time");

                entity.ToTable(table =>
                {
                    table.HasCheckConstraint(
                        "CK_StoreHours_ValidHours",
                        """
                        (
                            [IsClosed] = 1
                            AND [OpenTime] IS NULL
                            AND [CloseTime] IS NULL
                        )
                        OR
                        (
                            [IsClosed] = 0
                            AND [OpenTime] IS NOT NULL
                            AND [CloseTime] IS NOT NULL
                            AND [CloseTime] > [OpenTime]
                        )
                        """
                    );

                    table.HasCheckConstraint(
                        "CK_StoreHours_DayOfWeek",
                        "[DayOfWeek] >= 0 AND [DayOfWeek] <= 6"
                    );
                });
            });
        
            builder.Entity<StoreRating>(entity =>
            {
                entity.HasKey(r => r.Id);

                entity.Property(r => r.Score)
                    .IsRequired();

                entity.Property(r => r.Comment)
                    .HasMaxLength(1000);

                entity.Property(r => r.CreatedAt)
                    .HasDefaultValueSql("SYSUTCDATETIME()");

                entity.HasOne(r => r.Store)
                    .WithMany(s => s.Ratings)
                    .HasForeignKey(r => r.StoreId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(r => r.Customer)
                    .WithMany(c => c.Ratings)
                    .HasForeignKey(r => r.CustomerId)
                    .OnDelete(DeleteBehavior.NoAction);

                entity.HasIndex(r => new { r.StoreId, r.CustomerId })
                    .IsUnique();

                entity.ToTable(table =>
                    table.HasCheckConstraint(
                        "CK_StoreRatings_Score_Range",
                        "[Score] >= 1 AND [Score] <= 5"
                    ));
            });

            builder.Entity<StoreReview>(entity =>
            {
                entity.HasKey(r => r.Id);

                entity.Property(r => r.Reason)
                    .HasMaxLength(1000);

                entity.HasOne(r => r.Store)
                    .WithMany(s => s.Reviews)
                    .HasForeignKey(r => r.StoreId)
                    .OnDelete(DeleteBehavior.NoAction);

                entity.HasOne(r => r.Admin)
                    .WithMany()
                    .HasForeignKey(r => r.AdminAccountId)
                    .OnDelete(DeleteBehavior.NoAction);

                entity.HasIndex(r => new { r.StoreId, r.CreatedAt });
            });

            builder.Entity<FileMetadata>(entity =>
            {
                entity.HasKey(file => file.Id);

                entity.Property(file => file.OwnerStoreAccountId)
                    .HasMaxLength(450)
                    .IsRequired();

                entity.Property(file => file.BlobName)
                    .HasMaxLength(200)
                    .IsRequired();

                entity.Property(file => file.ContentType)
                    .HasMaxLength(100)
                    .IsRequired();

                entity.Property(file => file.Status)
                    .HasConversion<int>();

                entity.Property(file => file.CreatedAtUtc)
                    .HasDefaultValueSql("SYSUTCDATETIME()");

                entity.HasIndex(file => file.BlobName)
                    .IsUnique();

                entity.HasIndex(file => new { file.Status, file.CreatedAtUtc });

                entity.HasIndex(file => file.OwnerStoreAccountId);

                entity.ToTable(table =>
                    {
                        table.HasCheckConstraint(
                            "CK_FileMetadata_SizeBytes_Range",
                            "[SizeBytes] > 0 AND [SizeBytes] <= 5242880");

                        table.HasCheckConstraint(
                            "CK_FileMetadata_Status_Range",
                            "[Status] >= 0 AND [Status] <= 2");

                        table.HasCheckConstraint(
                            "CK_FileMetadata_ContentType_Webp",
                            "[ContentType] = N'image/webp'");
                    });
            });
        }
    }
}