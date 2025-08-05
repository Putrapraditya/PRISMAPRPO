using Microsoft.Extensions.Configuration;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using PRPO.Core.Entities.ViewModel;

namespace PRPO.Services
{
    public class EmployeeService : IEmployeeService
    {
        private readonly string _connectionString;

        public EmployeeService(IConfiguration configuration)
        {
            _connectionString = configuration.GetConnectionString("PrismaConnection");
        }

        public async Task<EmployeeViewModel> GetEmployeeByCodeAsync(string employeeCode)
        {
            if (string.IsNullOrEmpty(employeeCode))
                return null;

            EmployeeViewModel employee = null;
            const string query = "SELECT EmployeeCode, AccountName, AccountNumber FROM DA..HRD_Employee WHERE EmployeeCode = @EmployeeCode";

            using (var connection = new SqlConnection(_connectionString))
            {
                using (var command = new SqlCommand(query, connection))
                {
                    command.Parameters.AddWithValue("@EmployeeCode", employeeCode);
                    await connection.OpenAsync();
                    using (var reader = await command.ExecuteReaderAsync())
                    {
                        if (await reader.ReadAsync())
                        {
                            employee = new EmployeeViewModel
                            {
                                EmployeeCode = reader["EmployeeCode"].ToString(),
                                AccountName = reader["AccountName"].ToString(),
                                AccountNumber = reader["AccountNumber"].ToString()
                            };
                        }
                    }
                }
            }
            return employee;
        }

        public async Task<Dictionary<string, string>> GetEmployeeNamesByCodesAsync(IEnumerable<string> employeeCodes)
        {
            var employeeNames = new Dictionary<string, string>();
            var distinctCodes = employeeCodes.Where(c => !string.IsNullOrEmpty(c)).Distinct().ToList();

            if (!distinctCodes.Any())
            {
                return employeeNames;
            }

            var parameters = new List<string>();
            var sqlParameters = new List<SqlParameter>();
            for (int i = 0; i < distinctCodes.Count; i++)
            {
                var paramName = $"@p{i}";
                parameters.Add(paramName);
                sqlParameters.Add(new SqlParameter(paramName, distinctCodes[i]));
            }

            var query = $"SELECT EmployeeCode, AccountName FROM DA..HRD_Employee WHERE EmployeeCode IN ({string.Join(",", parameters)})";

            using (var connection = new SqlConnection(_connectionString))
            {
                using (var command = new SqlCommand(query, connection))
                {
                    command.Parameters.AddRange(sqlParameters.ToArray());
                    await connection.OpenAsync();
                    using (var reader = await command.ExecuteReaderAsync())
                    {
                        while (await reader.ReadAsync())
                        {
                            var code = reader["EmployeeCode"].ToString();
                            var name = reader["AccountName"].ToString();
                            if (!employeeNames.ContainsKey(code))
                            {
                                employeeNames.Add(code, name);
                            }
                        }
                    }
                }
            }

            return employeeNames;
        }

        public async Task<bool> ValidatePinAsync(string nik, string pin)
        {
            if (string.IsNullOrEmpty(nik) || string.IsNullOrEmpty(pin))
                return false;

            string query = @"
        SELECT TOP 1 1
        FROM UM_DB..UM_Employee a
        WHERE a.NIK = @NIK
          AND UM_DB.dbo.FnDecrypt(
            'ADV' + ISNULL(LEFT(a.ID_Employee, 4), '0') + '8',
            CONVERT(VARBINARY(MAX), a.PINDCTWEB, 1)
          ) = @PIN";

            using (var connection = new SqlConnection(_connectionString))
            {
                using (var command = new SqlCommand(query, connection))
                {
                    command.Parameters.Add(new SqlParameter("@NIK", SqlDbType.VarChar) { Value = nik });
                    command.Parameters.Add(new SqlParameter("@PIN", SqlDbType.VarChar) { Value = pin });

                    try
                    {
                        await connection.OpenAsync();
                        var result = await command.ExecuteScalarAsync();
                        return result != null && result is int && (int)result == 1;
                    }
                    catch
                    {
                        // Log exception here
                        return false;
                    }
                }
            }
        }
    }
}
