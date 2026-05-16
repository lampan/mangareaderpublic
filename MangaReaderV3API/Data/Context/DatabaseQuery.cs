using System;
using System.Data;
using System.Linq.Expressions;
using System.Threading;
using MangaReaderAPI.Data.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Storage;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.Extensions.Logging;

namespace MangaReaderAPI.Data.Context
{
    public class CustomDataException : Exception
    {
        public CustomDataException(string message, Exception innerException) : base(message, innerException)
        {
        }
    }

    public class DatabaseQuery<T> : IDatabaseQuery<T>, IDisposable where T : class
    {
        private readonly IDbContextFactory<AppDbContext> _contextFactory;
        private readonly ILogger<DatabaseQuery<T>> _logger;
        private readonly IPerformanceMetricsService? _metricsService;
        private readonly AsyncLocal<AppDbContext?> _currentContext = new AsyncLocal<AppDbContext?>();

        public DatabaseQuery(IDbContextFactory<AppDbContext> contextFactory, ILogger<DatabaseQuery<T>> logger, IPerformanceMetricsService? metricsService = null)
        {
            _contextFactory = contextFactory;
            _logger = logger;
            _metricsService = metricsService;
        }

        public async Task<AppDbContext> CreateContextAsync()
        {
            // Reuse context within the same async flow if it exists and is still usable.
            // Some repository methods wrap CreateContextAsync() in `using`, which can dispose
            // the ambient context before the next call in the same async flow.
            if (IsContextUsable(_currentContext.Value))
            {
                return _currentContext.Value!;
            }

            _currentContext.Value = null;

            var context = await _contextFactory.CreateDbContextAsync();
            _currentContext.Value = context;
            return context;
        }

        private static bool IsContextUsable(AppDbContext? context)
        {
            if (context == null)
            {
                return false;
            }

            try
            {
                // Accessing ChangeTracker on a disposed DbContext throws ObjectDisposedException.
                _ = context.ChangeTracker.AutoDetectChangesEnabled;
                return true;
            }
            catch (ObjectDisposedException)
            {
                return false;
            }
        }

        public async Task<IDbContextTransaction> BeginTransactionAsync()
        {
            var context = await CreateContextAsync();
            return await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        }

        public async Task<int> CountAsync(Expression<Func<T, bool>>? predicate = null)
        {
            try
            {
                var context = await CreateContextAsync();
                var dbSet = context.Set<T>();
                using var _ = _metricsService?.MeasureOperation($"Database_CountAsync_{typeof(T).Name}");
                if (predicate == null)
                {
                    return await dbSet.CountAsync();
                }
                return await dbSet.CountAsync(predicate);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred during CountAsync execution.");
                throw;
            }
        }

        public async Task CommitTransactionAsync(IDbContextTransaction transaction)
        {
            await transaction.CommitAsync();
            await transaction.DisposeAsync();
        }

        public async Task RollbackTransactionAsync(IDbContextTransaction transaction)
        {
            await transaction.RollbackAsync();
            await transaction.DisposeAsync();
        }

        public async Task<T?> FirstOrDefaultAsync(IQueryable<T> source, Expression<Func<T, bool>> predicate)
        {
            try
            {
                // Use the provided source queryable instead of creating a new context
                return await source.FirstOrDefaultAsync(predicate);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred during FirstOrDefaultAsync execution.");
                throw;
            }
        }

        public async Task<List<T>> ToListAsync(IQueryable<T> query)
        {
            try
            {
                var context = await CreateContextAsync();

                // Set NoTracking for read-only queries to improve performance
                if (!context.ChangeTracker.Entries<T>().Any())
                {
                    query = query.AsNoTracking();
                }

                using var _ = _metricsService?.MeasureOperation($"Database_ToListAsync_{typeof(T).Name}");
                return await query.ToListAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error executing ToListAsync query");
                throw new CustomDataException($"Error executing ToListAsync query: {ex.Message}", ex);
            }
        }

        public async Task AddRangeAsync(IEnumerable<T> entities)
        {
            try
            {
                var context = await CreateContextAsync();
                var dbSet = context.Set<T>();
                await dbSet.AddRangeAsync(entities);
                using var _ = _metricsService?.MeasureOperation($"Database_AddRangeAsync_{typeof(T).Name}");
                await context.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred during AddRangeAsync execution.");
                throw;
            }
        }

        public async Task UpdateRangeAsync(IEnumerable<T> entities, bool saveChanges = true)
        {
            try
            {
                var context = await CreateContextAsync();
                var dbSet = context.Set<T>();

                // Use batch update when possible
                context.ChangeTracker.AutoDetectChangesEnabled = false;
                foreach (var entity in entities)
                {
                    dbSet.Update(entity);
                }
                context.ChangeTracker.AutoDetectChangesEnabled = true;

                if (saveChanges)
                {
                    await context.SaveChangesAsync();
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred during UpdateRangeAsync execution.");
                throw;
            }
        }

        public IIncludableQueryable<T, TProperty> IncludeAndThenInclude<TPreviousProperty, TProperty>(
            IQueryable<T> source,
            Expression<Func<T, IEnumerable<TPreviousProperty>>> includeExpression,
            Expression<Func<TPreviousProperty, TProperty>> thenIncludeExpression)
        {
            return source.Include(includeExpression).ThenInclude(thenIncludeExpression);
        }

        public async Task AddAsync(T entity)
        {
            var context = await CreateContextAsync();
            var dbSet = context.Set<T>();
            await dbSet.AddAsync(entity);
            using var _ = _metricsService?.MeasureOperation($"Database_AddAsync_{typeof(T).Name}");
            await context.SaveChangesAsync();
        }

        public async Task<T> UpdateAsync(T entity)
        {
            var context = await CreateContextAsync();
            var dbSet = context.Set<T>();

            // Attach and mark as Modified
            dbSet.Update(entity);

            // Debug: Log entity state before save
            var entry = context.Entry(entity);
            _logger.LogInformation("UpdateAsync: Entity state is {State} before SaveChanges", entry.State);

            // Log modified properties
            foreach (var prop in entry.Properties.Where(p => p.IsModified))
            {
                _logger.LogDebug("UpdateAsync: Modified property {Name} = {Value}", prop.Metadata.Name, prop.CurrentValue);
            }

            var rowsAffected = await context.SaveChangesAsync();
            _logger.LogInformation("UpdateAsync: SaveChangesAsync affected {RowsAffected} rows", rowsAffected);

            return entity;
        }

        public async Task RemoveAsync(T entity)
        {
            var context = await CreateContextAsync();
            var dbSet = context.Set<T>();
            dbSet.Remove(entity);
            await context.SaveChangesAsync();
        }

        public async Task<int> SaveChangesAsync()
        {
            using var _ = _metricsService?.MeasureOperation($"Database_SaveChangesAsync_{typeof(T).Name}");
            var context = await CreateContextAsync();
            return await context.SaveChangesAsync();
        }

        public async Task<bool> AnyAsync(Expression<Func<T, bool>> predicate)
        {
            var context = await CreateContextAsync();
            var dbSet = context.Set<T>();
            using var _ = _metricsService?.MeasureOperation($"Database_AnyAsync_{typeof(T).Name}");
            return await dbSet.AnyAsync(predicate);
        }

        public async Task<List<string?>> ToListAsync(IQueryable<string?> query)
        {
            return await query.ToListAsync();
        }

        public async Task<List<TResult>> ToListAsync<TResult>(IQueryable<TResult> query)
        {
            return await query.ToListAsync();
        }

        public async Task<IQueryable<T>> QueryAsync()
        {
            return await QueryAsync(CancellationToken.None);
        }

        public async Task<IQueryable<T>> QueryAsync(CancellationToken cancellationToken = default)
        {
            var context = await CreateContextAsync();
            return context.Set<T>().AsNoTracking().AsQueryable();
        }

        public async Task<IQueryable<TResult>> QueryAsAsync<TResult>() where TResult : class
        {
            var context = await CreateContextAsync();
            return context.Set<TResult>().AsNoTracking().AsQueryable();
        }

        public async Task<IQueryable<T>> FromSqlRawAsync(string sql, params object[] parameters)
        {
            try
            {
                var context = await CreateContextAsync();
                return context.Set<T>().FromSqlRaw(sql, parameters);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred during FromSqlRaw execution for type {EntityType}.", typeof(T).Name);
                throw;
            }
        }

        public async Task<IQueryable<TResult>> FromSqlRawAsync<TResult>(string sql, params object[] parameters) where TResult : class
        {
            try
            {
                var context = await CreateContextAsync();
                return context.Set<TResult>().FromSqlRaw(sql, parameters);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred during FromSqlRaw execution for type {EntityType}.", typeof(TResult).Name);
                throw;
            }
        }

        public async Task<TResult> ExecuteSqlRawAsync<TResult>(string sql, params object[] parameters)
        {
            try
            {
                var context = await CreateContextAsync();
                using var _ = _metricsService?.MeasureOperation($"Database_ExecuteSqlRawAsync_{typeof(T).Name}");
                var result = await context.Database.ExecuteSqlRawAsync(sql, parameters);
                return (TResult)Convert.ChangeType(result, typeof(TResult), System.Globalization.CultureInfo.InvariantCulture);
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(ex, "Database update error");
                throw new CustomDataException("Database update failed", ex);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred during ExecuteSqlRaw execution.");
                throw new CustomDataException("Database operation failed", ex);
            }
        }

        public async Task ExecuteSqlRawAsync(string sql, params object[] parameters)
        {
            if (string.IsNullOrWhiteSpace(sql))
                throw new ArgumentException("SQL cannot be empty");

            var trimmedSql = sql.TrimStart();
            if (!trimmedSql.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Only SELECT statements are allowed");

            using var context = await CreateContextAsync();
            await context.Database.ExecuteSqlRawAsync(sql, parameters);
        }

        public async Task<(List<T> Items, int TotalCount)> GetPagedAsync(
            IQueryable<T> query,
            int pageNumber,
            int pageSize)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(pageNumber, 1);
            if (pageSize < 1 || pageSize > 100)
                throw new ArgumentOutOfRangeException(nameof(pageSize), "Page size must be between 1-100");

            var total = await query.CountAsync();
            var items = await query.Skip((pageNumber - 1) * pageSize)
                                  .Take(pageSize)
                                  .ToListAsync();
            return (items, total);
        }

        public async Task BulkInsertAsync(IEnumerable<T> entities)
        {
            if (!entities.Any()) return;

            try
            {
                var context = await CreateContextAsync();

                // Process in batches of 1000 to avoid memory issues
                const int batchSize = 1000;
                var entityList = entities.ToList();

                for (int i = 0; i < entityList.Count; i += batchSize)
                {
                    var batch = entityList.Skip(i).Take(batchSize).ToList();
                    await context.Set<T>().AddRangeAsync(batch);
                    using var _ = _metricsService?.MeasureOperation($"Database_BulkInsertBatch_{typeof(T).Name}");
                    await context.SaveChangesAsync();
                }

                _logger.LogInformation("Bulk inserted {Count} entities of type {Type}", entityList.Count, typeof(T).Name);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during bulk insert of {Type}", typeof(T).Name);
                throw new CustomDataException($"Error during bulk insert: {ex.Message}", ex);
            }
        }

        public async Task BulkUpdateAsync(IEnumerable<T> entities)
        {
            if (!entities.Any()) return;

            try
            {
                var context = await CreateContextAsync();

                // Process in batches of 500 to avoid memory issues
                const int batchSize = 500;
                var entityList = entities.ToList();

                for (int i = 0; i < entityList.Count; i += batchSize)
                {
                    var batch = entityList.Skip(i).Take(batchSize).ToList();
                    context.Set<T>().UpdateRange(batch);
                    using var _ = _metricsService?.MeasureOperation($"Database_BulkUpdateBatch_{typeof(T).Name}");
                    await context.SaveChangesAsync();

                    // Detach entities to free memory
                    foreach (var entity in batch)
                    {
                        context.Entry(entity).State = EntityState.Detached;
                    }
                }

                _logger.LogInformation("Bulk updated {Count} entities of type {Type}", entityList.Count, typeof(T).Name);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during bulk update of {Type}", typeof(T).Name);
                throw new CustomDataException($"Error during bulk update: {ex.Message}", ex);
            }
        }


        public void Dispose()
        {
            if (_currentContext.Value != null)
            {
                try
                {
                    _currentContext.Value.Dispose();
                }
                catch (ObjectDisposedException)
                {
                    // Already disposed by a consumer; safe to ignore.
                }
                _currentContext.Value = null;
            }
            GC.SuppressFinalize(this);
        }
    }
}
