using System.Linq.Expressions;

namespace PRPO.Helpers
{
    public static class IQueryableExtensions
    {
        public static IQueryable<T> OrderByDynamic<T>(this IQueryable<T> source, string propertyName, bool ascending)
        {
            var parameter = Expression.Parameter(typeof(T), "p");
            var property = Expression.Property(parameter, propertyName);
            var lambda = Expression.Lambda(property, parameter);

            string methodName = ascending ? "OrderBy" : "OrderByDescending";

            var result = Expression.Call(typeof(Queryable), methodName,
                new Type[] { typeof(T), property.Type },
                source.Expression, Expression.Quote(lambda));

            return source.Provider.CreateQuery<T>(result);
        }
    }
}
