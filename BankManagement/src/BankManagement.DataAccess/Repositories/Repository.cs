using System.Linq.Expressions;
using BankManagement.DataAccess.Context;
using BankManagement.Entities;
using Microsoft.EntityFrameworkCore;

namespace BankManagement.DataAccess.Repositories;

public class Repository<T> : IRepository<T> where T : BaseEntity
{
    protected readonly BankDbContext Context;
    protected readonly DbSet<T> Set;

    public Repository(BankDbContext context)
    {
        Context = context;
        Set = context.Set<T>();
    }

    public virtual T? GetById(long id) => Set.Find(id);

    public virtual IReadOnlyList<T> GetAll() => Set.OrderBy(e => e.Id).ToList();

    public IReadOnlyList<T> Find(Expression<Func<T, bool>> predicate) => Set.Where(predicate).ToList();

    public bool Any(Expression<Func<T, bool>> predicate) => Set.Any(predicate);

    public void Add(T entity) => Set.Add(entity);

    public void Update(T entity)
    {
        // Zaten izlenen varlıkta değişiklikler otomatik algılanır; yalnızca bağlantısız varlığı ekleriz.
        if (Context.Entry(entity).State == EntityState.Detached)
            Set.Update(entity);
    }

    public void Remove(T entity) => Set.Remove(entity);

    public IQueryable<T> Query() => Set;

    /// <summary>ILIKE için '%' ve '_' karakterlerini kaçışlar.</summary>
    protected static string LikePattern(string text) =>
        "%" + text.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
}
