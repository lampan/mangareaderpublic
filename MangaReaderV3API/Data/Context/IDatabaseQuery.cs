using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Storage;

namespace MangaReaderAPI.Data.Context
{
    public interface IDatabaseQuery<T> where T : class
    {
        Task<T?> FirstOrDefaultAsync(IQueryable<T> source, Expression<Func<T, bool>> predicate);
        Task<List<T>> ToListAsync(IQueryable<T> query);
        Task<List<string?>> ToListAsync(IQueryable<string?> query);
        Task<List<TResult>> ToListAsync<TResult>(IQueryable<TResult> query);
        IIncludableQueryable<T, TProperty> IncludeAndThenInclude<TPreviousProperty, TProperty>(
            IQueryable<T> source,
            Expression<Func<T, IEnumerable<TPreviousProperty>>> includeExpression,
            Expression<Func<TPreviousProperty, TProperty>> thenIncludeExpression);
        Task AddAsync(T entity);
        Task<T> UpdateAsync(T entity);
        Task RemoveAsync(T entity);
        Task AddRangeAsync(IEnumerable<T> entities);
        Task UpdateRangeAsync(IEnumerable<T> entities, bool saveChanges = true);
        Task<bool> AnyAsync(Expression<Func<T, bool>> predicate);
        Task<int> CountAsync(Expression<Func<T, bool>>? predicate = null);
        Task<IQueryable<T>> QueryAsync();
        Task<IQueryable<TResult>> QueryAsAsync<TResult>() where TResult : class;
        Task<IQueryable<T>> FromSqlRawAsync(string sql, params object[] parameters);
        Task<IQueryable<TResult>> FromSqlRawAsync<TResult>(string sql, params object[] parameters) where TResult : class;
        Task<TResult> ExecuteSqlRawAsync<TResult>(string sql, params object[] parameters);
        Task<IDbContextTransaction> BeginTransactionAsync();
        Task CommitTransactionAsync(IDbContextTransaction transaction);
        Task RollbackTransactionAsync(IDbContextTransaction transaction);
        Task<AppDbContext> CreateContextAsync();
    }
}