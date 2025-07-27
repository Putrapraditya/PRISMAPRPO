using System.Linq.Expressions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

public class DataTableRequest
{
    public int Draw { get; set; }
    public int Start { get; set; }
    public int Length { get; set; }
    public string SortColumn { get; set; }
    public string SortDirection { get; set; }
    public string SearchValue { get; set; }
}

public class DataTableResponse<T>
{
    public int Draw { get; set; }
    public int RecordsTotal { get; set; }
    public int RecordsFiltered { get; set; }
    public List<T> Data { get; set; }
}

public static class DataTableHelper
{
    public static DataTableRequest ParseRequest(HttpRequest request)
    {
        var sortColumnIndex = request.Query["order[0][column]"].FirstOrDefault();
        var sortColumn = request.Query[$"columns[{sortColumnIndex}][data]"].FirstOrDefault();

        return new DataTableRequest
        {
            Draw = Convert.ToInt32(request.Query["draw"].FirstOrDefault()),
            Start = Convert.ToInt32(request.Query["start"].FirstOrDefault()),
            Length = Convert.ToInt32(request.Query["length"].FirstOrDefault()),
            SearchValue = request.Query["search[value]"].FirstOrDefault(),
            SortColumn = sortColumn,
            SortDirection = request.Query["order[0][dir]"].FirstOrDefault()
        };
    }

    public static async Task<DataTableResponse<T>> FilterAsync<T>(
        IQueryable<T> query,
        DataTableRequest request,
        Func<IQueryable<T>, string, IQueryable<T>>? searchFunc = null)
    {
        var recordsTotal = await query.CountAsync();

        if (searchFunc != null && !string.IsNullOrEmpty(request.SearchValue))
        {
            query = searchFunc(query, request.SearchValue);
        }

        var recordsFiltered = await query.CountAsync();

        if (!string.IsNullOrEmpty(request.SortColumn))
        {
            query = query.OrderByDynamic(request.SortColumn, request.SortDirection == "asc");
        }

        var data = await query.Skip(request.Start).Take(request.Length).ToListAsync();

        return new DataTableResponse<T>
        {
            Draw = request.Draw,
            RecordsTotal = recordsTotal,
            RecordsFiltered = recordsFiltered,
            Data = data
        };
    }

    public static IQueryable<T> OrderByDynamic<T>(this IQueryable<T> source, string orderByProperty, bool asc)
    {
        var entityType = typeof(T);
        var property = entityType.GetProperty(orderByProperty);
        if (property == null) return source;

        var parameter = Expression.Parameter(entityType, "x");
        var selector = Expression.Property(parameter, property);
        var method = asc ? "OrderBy" : "OrderByDescending";

        var expression = Expression.Lambda(selector, parameter);
        var resultExpression = Expression.Call(typeof(Queryable), method,
            new Type[] { entityType, property.PropertyType },
            source.Expression, Expression.Quote(expression));

        return source.Provider.CreateQuery<T>(resultExpression);
    }
}
