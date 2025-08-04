using System.Collections.Generic;
using System.Threading.Tasks;
using PRPO.Core.Entities.ViewModel;

namespace PRPO.Services
{
    public interface IEmployeeService
    {
        Task<Dictionary<string, string>> GetEmployeeNamesByCodesAsync(IEnumerable<string> employeeCodes);
        Task<EmployeeViewModel> GetEmployeeByCodeAsync(string employeeCode);
        Task<bool> ValidatePinAsync(string nik, string pin);
    }
}
