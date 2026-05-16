using MangaReaderAPI.Data.Models;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;


namespace MangaReaderAPI.Data.Context
{
    public class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<User>(options), IAppDbContext
    {
        public DbSet<Manga> Mangas { get; set; } = null!;
        public new DbSet<User> Users { get; set; } = null!;
        public DbSet<PendingJob> PendingJobs { get; set; } = null!;
        public DbSet<Tag> Tags { get; set; } = null!;
        public DbSet<MangaTag> MangaTags { get; set; } = null!;
        public DbSet<FavoriteCategory> FavoriteCategories { get; set; } = null!;
        public DbSet<Favorite> Favorites { get; set; } = null!;
        public DbSet<Category> Categories { get; set; } = null!;
        public DbSet<Settings> Settings { get; set; } = null!;
        public DbSet<MangaPage> MangaPages { get; set; } = null!;
        public DbSet<Author> Authors { get; set; } = null!;
        public DbSet<Series> Series { get; set; } = null!;
        public DbSet<MangaAuthor> MangaAuthors { get; set; } = null!;
        public DbSet<MangaSeries> MangaSeries { get; set; } = null!;
        public DbSet<Artist> Artists { get; set; } = null!;
        public DbSet<Group> Groups { get; set; } = null!;
        public DbSet<Event> Events { get; set; } = null!;
        public DbSet<Magazine> Magazines { get; set; } = null!;
        public DbSet<MangaArtist> MangaArtists { get; set; } = null!;
        public DbSet<MangaGroup> MangaGroups { get; set; } = null!;
        public DbSet<MangaEvent> MangaEvents { get; set; } = null!;
        public DbSet<MangaMagazine> MangaMagazines { get; set; } = null!;
        public DbSet<Character> Characters { get; set; } = null!;
        public DbSet<MangaCharacter> MangaCharacters { get; set; } = null!;
        public DbSet<UserMangaRating> UserMangaRatings { get; set; } = null!;
        public DbSet<JobHistory> JobHistory { get; set; } = null!;

        // New tables for reading progress, sessions, sources, and chapter groups
        public DbSet<UserReadingProgress> UserReadingProgress { get; set; } = null!;
        public DbSet<UserReadingSession> UserReadingSessions { get; set; } = null!;
        public DbSet<MangaSource> MangaSources { get; set; } = null!;
        public DbSet<MangaChapterGroup> MangaChapterGroups { get; set; } = null!;
        public DbSet<MangaChapterLink> MangaChapterLinks { get; set; } = null!;
        public DbSet<SystemConfig> SystemConfigs { get; set; } = null!;
        public DbSet<SystemConfigAudit> SystemConfigAudits { get; set; } = null!;

        public new EntityEntry Entry(object entity) => base.Entry(entity);
        public new DatabaseFacade Database => base.Database;

        public new Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
            base.SaveChangesAsync(cancellationToken);

        public new int SaveChanges() => base.SaveChanges();
        public new ValueTask DisposeAsync() => base.DisposeAsync();
        public new ChangeTracker ChangeTracker => base.ChangeTracker;

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {

        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // MangaPage indexes
            modelBuilder.Entity<MangaPage>()
                .HasIndex(m => m.MangaId);
            modelBuilder.Entity<MangaPage>()
                .HasIndex(m => m.MangaPageId);

            // Manga indexes - optimize for common queries
            // GIN indexes will be created by SQL script

            modelBuilder.Entity<Manga>()
                .HasIndex(m => m.FileHash);

            // FilePath unique index - prevents duplicate manga entries for the same file
            modelBuilder.Entity<Manga>()
                .HasIndex(m => m.FilePath)
                .IsUnique()
                .HasFilter("\"FilePath\" IS NOT NULL");

            // Add indexes for frequently searched fields
            // GIN indexes will be created by SQL script

            modelBuilder.Entity<Manga>()
                .HasIndex(m => m.Status);

            modelBuilder.Entity<Manga>()
                .HasIndex(m => m.Language);

            // Add composite indexes for common query patterns
            modelBuilder.Entity<Manga>()
                .HasIndex(m => new { m.Status, m.Language });

            modelBuilder.Entity<Manga>()
                .HasIndex(m => m.ViewCount);

            modelBuilder.Entity<Manga>()
                .HasIndex(m => m.SearchCount);

            modelBuilder.Entity<Manga>()
                .HasIndex(m => m.DateAdded);

            modelBuilder.Entity<Manga>()
                .HasIndex(m => m.LastViewed);

            // Default values for Manga dates
            modelBuilder.Entity<Manga>()
                .Property(m => m.DateAdded)
                .HasDefaultValueSql("CURRENT_TIMESTAMP");

            modelBuilder.Entity<Manga>()
                .Property(m => m.DateUpdated)
                .HasDefaultValueSql("CURRENT_TIMESTAMP");

            // Tag configuration
            modelBuilder.Entity<Tag>(entity =>
            {
                entity.HasKey(t => t.TagId);
                entity.Property(t => t.TagId).ValueGeneratedOnAdd();
                entity.Property(t => t.TagName).IsRequired();
                entity.Property(t => t.Prefix).IsRequired(false);
                entity.HasIndex(t => t.TagId);
                entity.HasIndex(t => new { t.TagName, t.Prefix }).IsUnique();

                // GIN indexes will be created by SQL script
            });

            // MangaTag configuration
            modelBuilder.Entity<MangaTag>(entity =>
            {
                entity.HasKey(mt => mt.MangaTagId);
                entity.HasIndex(mt => mt.MangaId);
                entity.HasIndex(mt => mt.TagId);
                entity.HasIndex(mt => new { mt.MangaId, mt.TagId }).IsUnique();
                entity.HasOne(mt => mt.Manga)
                    .WithMany(m => m.MangaTags)
                    .HasForeignKey(mt => mt.MangaId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(mt => mt.Tag)
                    .WithMany(t => t.MangaTags)
                    .HasForeignKey(mt => mt.TagId);
            });

            // Author configuration
            modelBuilder.Entity<Author>(entity =>
            {
                entity.HasKey(a => a.AuthorId);
                entity.Property(a => a.AuthorId).ValueGeneratedOnAdd();
                entity.Property(a => a.Name).IsRequired();

                // Only define the unique B-tree index in the model
                entity.HasIndex(a => a.Name)
                    .HasDatabaseName("IX_Authors_Name_Unique")
                    .IsUnique();

                // GIN indexes will be created by SQL script
            });

            // Series configuration
            modelBuilder.Entity<Series>(entity =>
            {
                entity.HasKey(s => s.SeriesId);
                entity.Property(s => s.SeriesId).ValueGeneratedOnAdd();
                entity.Property(s => s.Name).IsRequired();

                // Only define the unique B-tree index in the model
                entity.HasIndex(s => s.Name)
                    .HasDatabaseName("IX_Series_Name_Unique")
                    .IsUnique();

                // GIN indexes will be created by SQL script
            });

            // Artist configuration
            modelBuilder.Entity<Artist>(entity =>
            {
                entity.HasKey(a => a.ArtistId);
                entity.Property(a => a.ArtistId).ValueGeneratedOnAdd();
                entity.Property(a => a.Name).IsRequired();

                // Only define the unique B-tree index in the model
                entity.HasIndex(a => a.Name)
                    .HasDatabaseName("IX_Artists_Name_Unique")
                    .IsUnique();

                // GIN indexes will be created by SQL script
            });

            // MangaAuthor configuration
            modelBuilder.Entity<MangaAuthor>(entity =>
            {
                entity.HasKey(ma => new { ma.MangaId, ma.AuthorId });
                entity.HasIndex(ma => ma.MangaId);
                entity.HasIndex(ma => ma.AuthorId);
                entity.HasOne(ma => ma.Manga)
                    .WithMany(m => m.MangaAuthors)
                    .HasForeignKey(ma => ma.MangaId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(ma => ma.Author)
                    .WithMany(a => a.MangaAuthors)
                    .HasForeignKey(ma => ma.AuthorId);
                // Add unique index for better performance
                entity.HasIndex(ma => new { ma.MangaId, ma.AuthorId }).IsUnique();
            });

            // MangaArtist configuration
            modelBuilder.Entity<MangaArtist>(entity =>
            {
                entity.HasKey(ma => new { ma.MangaId, ma.ArtistId });
                entity.HasIndex(ma => ma.MangaId);
                entity.HasIndex(ma => ma.ArtistId);
                entity.HasOne(ma => ma.Manga)
                    .WithMany(m => m.MangaArtists)
                    .HasForeignKey(ma => ma.MangaId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(ma => ma.Artist)
                    .WithMany(a => a.MangaArtists)
                    .HasForeignKey(ma => ma.ArtistId);
                // Add unique index for better performance
                entity.HasIndex(ma => new { ma.MangaId, ma.ArtistId }).IsUnique();
            });

            // MangaSeries configuration
            modelBuilder.Entity<MangaSeries>(entity =>
            {
                entity.HasKey(ms => new { ms.MangaId, ms.SeriesId });
                entity.HasIndex(ms => ms.MangaId);
                entity.HasIndex(ms => ms.SeriesId);
                entity.HasOne(ms => ms.Manga)
                    .WithMany(m => m.MangaSeries)
                    .HasForeignKey(ms => ms.MangaId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(ms => ms.Series)
                    .WithMany(s => s.MangaSeries)
                    .HasForeignKey(ms => ms.SeriesId);
                // Add unique index for better performance
                entity.HasIndex(ms => new { ms.MangaId, ms.SeriesId }).IsUnique();
            });

            // Event configuration
            modelBuilder.Entity<Event>(entity =>
            {
                entity.HasKey(e => e.EventId);
                entity.Property(e => e.EventId).ValueGeneratedOnAdd();
                entity.Property(e => e.Name).IsRequired();

                // Only define the unique B-tree index in the model
                entity.HasIndex(e => e.Name)
                    .HasDatabaseName("IX_Events_Name_Unique")
                    .IsUnique();

                // GIN indexes will be created by SQL script
            });

            // MangaEvent configuration
            modelBuilder.Entity<MangaEvent>(entity =>
            {
                entity.HasKey(me => new { me.MangaId, me.EventId });
                entity.HasIndex(me => me.MangaId);
                entity.HasIndex(me => me.EventId);
                entity.HasOne(me => me.Manga)
                    .WithMany(m => m.MangaEvents)
                    .HasForeignKey(me => me.MangaId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(me => me.Event)
                    .WithMany(e => e.MangaEvents)
                    .HasForeignKey(me => me.EventId);
            });

            // Group configuration
            modelBuilder.Entity<Group>(entity =>
            {
                entity.HasKey(g => g.Id);
                entity.Property(g => g.Id).ValueGeneratedOnAdd();
                entity.Property(g => g.Name).IsRequired();

                // Only define the unique B-tree index in the model
                entity.HasIndex(g => g.Name)
                    .HasDatabaseName("IX_Groups_Name_Unique")
                    .IsUnique();

                // GIN indexes will be created by SQL script
            });

            // MangaGroup configuration
            modelBuilder.Entity<MangaGroup>(entity =>
            {
                entity.HasKey(mg => new { mg.MangaId, mg.GroupId });
                entity.HasIndex(mg => mg.MangaId);
                entity.HasIndex(mg => mg.GroupId);
                entity.HasOne(mg => mg.Manga)
                    .WithMany(m => m.MangaGroups)
                    .HasForeignKey(mg => mg.MangaId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(mg => mg.Group)
                    .WithMany(g => g.MangaGroups)
                    .HasForeignKey(mg => mg.GroupId);
            });

            // Magazine configuration
            modelBuilder.Entity<Magazine>(entity =>
            {
                entity.HasKey(m => m.MagazineId);
                entity.Property(m => m.MagazineId).ValueGeneratedOnAdd();
                entity.Property(m => m.Name).IsRequired();

                // Only define the unique B-tree index in the model
                entity.HasIndex(m => m.Name)
                    .HasDatabaseName("IX_Magazines_Name_Unique")
                    .IsUnique();

                // GIN indexes will be created by SQL script
            });

            // MangaMagazine configuration
            modelBuilder.Entity<MangaMagazine>(entity =>
            {
                entity.HasKey(mm => new { mm.MangaId, mm.MagazineId });
                entity.HasIndex(mm => mm.MangaId);
                entity.HasIndex(mm => mm.MagazineId);
                entity.HasOne(mm => mm.Manga)
                    .WithMany(m => m.MangaMagazines)
                    .HasForeignKey(mm => mm.MangaId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(mm => mm.Magazine)
                    .WithMany(m => m.MangaMagazines)
                    .HasForeignKey(mm => mm.MagazineId);
            });

            // Character configuration
            modelBuilder.Entity<Character>(entity =>
            {
                entity.HasKey(c => c.CharacterId);
                entity.Property(c => c.CharacterId).ValueGeneratedOnAdd();
                entity.Property(c => c.Name).IsRequired();

                // Only define the unique B-tree index in the model
                entity.HasIndex(c => c.Name)
                    .HasDatabaseName("IX_Characters_Name_Unique")
                    .IsUnique();
            });

            // MangaCharacter configuration
            modelBuilder.Entity<MangaCharacter>(entity =>
            {
                entity.HasKey(mc => new { mc.MangaId, mc.CharacterId });
                entity.HasIndex(mc => mc.MangaId);
                entity.HasIndex(mc => mc.CharacterId);
                entity.HasOne(mc => mc.Manga)
                    .WithMany(m => m.MangaCharacters)
                    .HasForeignKey(mc => mc.MangaId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(mc => mc.Character)
                    .WithMany(c => c.MangaCharacters)
                    .HasForeignKey(mc => mc.CharacterId);
            });

            // Existing Category configuration
            modelBuilder.Entity<Category>(entity =>
            {
                entity.HasKey(c => c.CategoryId);
                entity.Property(c => c.CategoryId).ValueGeneratedOnAdd();
                entity.Property(c => c.CategoryName).IsRequired().HasMaxLength(100);
                entity.Property(c => c.Description).HasMaxLength(500);

                // Timestamp properties for sorting categories
                entity.Property(c => c.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
                entity.Property(c => c.LastModified).HasDefaultValueSql("CURRENT_TIMESTAMP");
                entity.HasIndex(c => c.LastModified);

                // Self-referencing relationship for subcategories
                entity.HasOne(c => c.ParentCategory)
                    .WithMany(pc => pc.SubCategories)
                    .HasForeignKey(c => c.ParentCategoryId)
                    .OnDelete(DeleteBehavior.Restrict);

                // Relationship with Manga
                entity.HasMany(c => c.Mangas)
                    .WithOne(m => m.Category)
                    .HasForeignKey(m => m.CategoryId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // FavoriteCategory configuration
            modelBuilder.Entity<FavoriteCategory>(entity =>
            {
                entity.HasKey(fc => fc.FavoriteCategoryId);
                entity.Property(fc => fc.FavoriteCategoryId).ValueGeneratedOnAdd();
                entity.Property(fc => fc.Name).IsRequired().HasMaxLength(100);

                // Relationship with User
                entity.HasOne(fc => fc.User)
                    .WithMany(u => u.FavoriteCategories)
                    .HasForeignKey(fc => fc.UserId)
                    .OnDelete(DeleteBehavior.Restrict);

                // Unique category name per user
                entity.HasIndex(fc => new { fc.UserId, fc.Name }).IsUnique();
            });

            // Favorite configuration
            modelBuilder.Entity<Favorite>(entity =>
            {
                entity.HasKey(f => f.FavoriteId);
                entity.Property(f => f.FavoriteId).ValueGeneratedOnAdd();

                // Relationship with FavoriteCategory
                entity.HasOne(f => f.FavoriteCategory)
                    .WithMany(fc => fc.Favorites)
                    .HasForeignKey(f => f.FavoriteCategoryId)
                    .OnDelete(DeleteBehavior.Restrict);

                // Relationship with User
                entity.HasOne(f => f.User)
                    .WithMany(u => u.Favorites)
                    .HasForeignKey(f => f.UserId)
                    .OnDelete(DeleteBehavior.Restrict);

                // Relationship with Manga
                entity.HasOne(f => f.Manga)
                    .WithMany()  // Assuming Manga doesn't have a navigation property back to Favorite
                    .HasForeignKey(f => f.MangaId)
                    .OnDelete(DeleteBehavior.Cascade);

                // Unique constraint: one favorite per manga per category per user
                entity.HasIndex(f => new { f.MangaId, f.FavoriteCategoryId, f.UserId }).IsUnique();

                entity.HasIndex(f => new { f.UserId, f.FavoriteCategoryId });
            });

            // Existing MangaPage configuration
            modelBuilder.Entity<MangaPage>(entity =>
            {
                entity.HasKey(mp => mp.MangaPageId);
                entity.HasIndex(mp => mp.MangaId);
                entity.HasIndex(mp => mp.MangaPageId);
            });

            modelBuilder.Entity<User>()
                .HasIndex(u => u.Email)
                .IsUnique();

            // Relationships
            modelBuilder.Entity<Manga>()
                .HasMany(m => m.MangaTags)
                .WithOne(mt => mt.Manga)
                .HasForeignKey(mt => mt.MangaId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<Manga>()
                .HasMany(m => m.MangaPages)
                .WithOne(mp => mp.Manga)
                .HasForeignKey(mp => mp.MangaId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<MangaTag>()
            .HasOne(mt => mt.Tag)
            .WithMany(t => t.MangaTags)
            .HasForeignKey(mt => mt.TagId);

            modelBuilder.Entity<UserMangaRating>()
                .HasIndex(r => new { r.UserId, r.MangaId })
                .IsUnique();

            // JobHistory configuration
            modelBuilder.Entity<JobHistory>(entity =>
            {
                entity.HasKey(j => j.Id);
                entity.Property(j => j.Id).ValueGeneratedOnAdd();
                entity.HasIndex(j => j.JobName);
                entity.HasIndex(j => j.StartedAt);
                entity.HasIndex(j => j.Status);
                entity.HasIndex(j => new { j.JobType, j.StartedAt }).IsDescending(false, true);
                entity.Property(j => j.StartedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
            });

            modelBuilder.Entity<Manga>()
                .HasOne(m => m.Category)
                .WithMany(c => c.Mangas)
                .HasForeignKey(m => m.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);

            // UserReadingProgress configuration
            modelBuilder.Entity<UserReadingProgress>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).ValueGeneratedOnAdd();
                entity.HasIndex(e => new { e.UserId, e.MangaId }).IsUnique();
                entity.HasIndex(e => e.LastReadAt);
                entity.HasIndex(e => e.IsCompleted);

                entity.HasOne(e => e.User)
                    .WithMany(u => u.ReadingProgress)
                    .HasForeignKey(e => e.UserId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.Manga)
                    .WithMany(m => m.UserProgress)
                    .HasForeignKey(e => e.MangaId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // UserReadingSession configuration
            modelBuilder.Entity<UserReadingSession>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).ValueGeneratedOnAdd();
                entity.HasIndex(e => new { e.UserId, e.StartedAt });
                entity.HasIndex(e => new { e.MangaId, e.StartedAt });
                // Index for finding active sessions (EndedAt is null) for a user+manga
                entity.HasIndex(e => new { e.UserId, e.MangaId, e.EndedAt });

                // Partial unique index: only one active session per user per manga
                entity.HasIndex(e => new { e.UserId, e.MangaId })
                    .IsUnique()
                    .HasFilter("\"EndedAt\" IS NULL")
                    .HasDatabaseName("IX_UserReadingSessions_ActiveSession");

                entity.Property(e => e.Version)
                    .HasColumnName("xmin")
                    .HasColumnType("xid")
                    .ValueGeneratedOnAddOrUpdate()
                    .IsConcurrencyToken();

                entity.HasOne(e => e.User)
                    .WithMany(u => u.ReadingSessions)
                    .HasForeignKey(e => e.UserId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.Manga)
                    .WithMany()
                    .HasForeignKey(e => e.MangaId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // MangaSource configuration
            modelBuilder.Entity<MangaSource>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).ValueGeneratedOnAdd();
                entity.HasIndex(e => new { e.MangaId, e.SourceName }).IsUnique();
                entity.Property(e => e.SourceName).IsRequired().HasMaxLength(100);
                entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");

                entity.HasOne(e => e.Manga)
                    .WithMany(m => m.Sources)
                    .HasForeignKey(e => e.MangaId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // MangaChapterGroup configuration
            modelBuilder.Entity<MangaChapterGroup>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).ValueGeneratedOnAdd();
                entity.Property(e => e.Title).IsRequired().HasMaxLength(255);
                entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
            });

            // MangaChapterLink configuration
            modelBuilder.Entity<MangaChapterLink>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).ValueGeneratedOnAdd();
                entity.HasIndex(e => new { e.ChapterGroupId, e.MangaId }).IsUnique();
                entity.HasIndex(e => new { e.ChapterGroupId, e.ChapterNumber }).IsUnique();

                entity.HasOne(e => e.ChapterGroup)
                    .WithMany(g => g.Chapters)
                    .HasForeignKey(e => e.ChapterGroupId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(e => e.Manga)
                    .WithMany(m => m.ChapterLinks)
                    .HasForeignKey(e => e.MangaId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // SystemConfig configuration
            modelBuilder.Entity<SystemConfig>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).ValueGeneratedOnAdd();
                entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
                entity.Property(e => e.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
            });

            // SystemConfigAudit configuration
            modelBuilder.Entity<SystemConfigAudit>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).ValueGeneratedOnAdd();
                entity.Property(e => e.ChangedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
            });

            // PendingJob configuration
            modelBuilder.Entity<PendingJob>(entity =>
            {
                entity.Property(e => e.Version)
                    .HasColumnName("xmin")
                    .HasColumnType("xid")
                    .ValueGeneratedOnAddOrUpdate()
                    .IsConcurrencyToken();
            });

            foreach (var entityType in modelBuilder.Model.GetEntityTypes())
            {
                foreach (var property in entityType.GetProperties())
                {
                    // Only set default for non-nullable DateTimeOffset properties
                    // Nullable DateTimeOffset? should default to null, not CURRENT_TIMESTAMP
                    if (property.ClrType == typeof(DateTimeOffset) && !property.IsNullable)
                    {
                        property.SetDefaultValueSql("CURRENT_TIMESTAMP");
                    }
                }
            }
        }
    }
    // User indexes
}