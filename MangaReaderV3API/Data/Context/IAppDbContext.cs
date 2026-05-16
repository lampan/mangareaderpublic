using MangaReaderAPI.Data.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace MangaReaderAPI.Data.Context
{
    public interface IAppDbContext
    {
        DbSet<Manga> Mangas { get; set; }
        DbSet<User> Users { get; set; }
        DbSet<Tag> Tags { get; set; }
        DbSet<MangaTag> MangaTags { get; set; }
        DbSet<FavoriteCategory> FavoriteCategories { get; set; }
        DbSet<Favorite> Favorites { get; set; }
        DbSet<Category> Categories { get; set; }
        DbSet<Settings> Settings { get; set; }
        DbSet<MangaPage> MangaPages { get; set; }
        DbSet<Author> Authors { get; set; }
        DbSet<Series> Series { get; set; }
        DbSet<MangaAuthor> MangaAuthors { get; set; }
        DbSet<MangaSeries> MangaSeries { get; set; }

        Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
        int SaveChanges();

        EntityEntry Entry(object entity);
        ValueTask DisposeAsync();

        DatabaseFacade Database { get; }
        ChangeTracker ChangeTracker { get; }
    }

}