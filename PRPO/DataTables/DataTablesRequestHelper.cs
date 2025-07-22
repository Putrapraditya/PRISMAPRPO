using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.AspNetCore.Http;

namespace PRPO.Helpers
{
    public class DataTablesRequest
    {
        public int Draw { get; set; }
        public int Start { get; set; }
        public int Length { get; set; }
        public DTSearch Search { get; set; }
        public List<DTColumn> Columns { get; set; }
        public List<DTOrder> Order { get; set; }

        public class DTColumn
        {
            public string Data { get; set; }
            public string Name { get; set; }
            public bool Searchable { get; set; }
            public bool Orderable { get; set; }
            public DTSearch Search { get; set; }
        }

        public class DTOrder
        {
            public int Column { get; set; }
            public string Dir { get; set; }
        }

        public class DTSearch
        {
            public string Value { get; set; }
            public bool Regex { get; set; }
        }

        public static DataTablesRequest GetRequest(HttpRequest request)
        {
            try
            {
                var dtRequest = new DataTablesRequest
                {
                    Draw = Convert.ToInt32(request.Form["draw"].FirstOrDefault()),
                    Start = Convert.ToInt32(request.Form["start"].FirstOrDefault()),
                    Length = Convert.ToInt32(request.Form["length"].FirstOrDefault()),
                    Search = new DTSearch
                    {
                        Value = request.Form["search[value]"].FirstOrDefault(),
                        Regex = Convert.ToBoolean(request.Form["search[regex]"].FirstOrDefault())
                    },
                    Order = new List<DTOrder>(),
                    Columns = new List<DTColumn>()
                };

                // Get columns
                var index = 0;
                while (true)
                {
                    var colData = request.Form[$"columns[{index}][data]"].FirstOrDefault();
                    if (string.IsNullOrEmpty(colData)) break;

                    dtRequest.Columns.Add(new DTColumn
                    {
                        Data = colData,
                        Name = request.Form[$"columns[{index}][name]"].FirstOrDefault(),
                        Searchable = Convert.ToBoolean(request.Form[$"columns[{index}][searchable]"].FirstOrDefault()),
                        Orderable = Convert.ToBoolean(request.Form[$"columns[{index}][orderable]"].FirstOrDefault()),
                        Search = new DTSearch
                        {
                            Value = request.Form[$"columns[{index}][search][value]"].FirstOrDefault(),
                            Regex = Convert.ToBoolean(request.Form[$"columns[{index}][search][regex]"].FirstOrDefault())
                        }
                    });
                    index++;
                }

                // Get order
                index = 0;
                while (true)
                {
                    var orderColumn = request.Form[$"order[{index}][column]"].FirstOrDefault();
                    if (string.IsNullOrEmpty(orderColumn)) break;

                    dtRequest.Order.Add(new DTOrder
                    {
                        Column = Convert.ToInt32(orderColumn),
                        Dir = request.Form[$"order[{index}][dir]"].FirstOrDefault()
                    });
                    index++;
                }

                return dtRequest;
            }
            catch (Exception ex)
            {
                throw new ArgumentException("Invalid DataTables request", ex);
            }
        }
    }

    public class DataTablesResponse<T>
    {
        public int Draw { get; set; }
        public int RecordsTotal { get; set; }
        public int RecordsFiltered { get; set; }
        public List<T> Data { get; set; }
        public string Error { get; set; }

        public static DataTablesResponse<T> CreateError(int draw, string errorMessage)
        {
            return new DataTablesResponse<T>
            {
                Draw = draw,
                Error = errorMessage
            };
        }
    }
}