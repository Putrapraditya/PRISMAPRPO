using Microsoft.AspNetCore.Mvc.Rendering;
using PRPO.Core.Entities;


namespace PRPO.Repositories.Interfaces
{
    public interface IInfrastrukturRepository
    {
        Task<List<SelectListItem>> GetGroupsAsync();
        Task<List<SelectListItem>> GetUnitsAsync();
        Task<List<SelectListItem>> GetTipeAsync();
        Task<List<SelectListItem>> GetMerkAsync();

        Task<string> GenerateNextKodeBarangAsync();
        Task<bool> CreateBarangAsync(MSInfrastruktur barang, IFormFile gambarFile, string wwwRootPath, string user);
        Task<MSInfrastruktur?> GetBarangByKodeAsync(string kode);
        Task<bool> UpdateBarangAsync(MSInfrastruktur model, IFormFile? gambarFile, string wwwRootPath, string user);
        Task<(bool Success, string Message)> UpdateStatusBarangAsync(Guid id, bool isActive);
        Task<object> GetAllBarangDetailsAsync();



    }



}