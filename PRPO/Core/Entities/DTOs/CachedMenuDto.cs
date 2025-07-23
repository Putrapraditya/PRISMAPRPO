namespace PRPO.Core.Entities.DTOs
{
    public class CachedMenuDto
    {
        public string KodeMenu { get; set; }
        public string JudulMenu { get; set; }
        public string ParentMenu { get; set; }
        public bool bHeader { get; set; }
        public int? UrutanMenu { get; set; }
        public string NamaAssembly { get; set; }
        public List<CachedMenuDto> SubMenus { get; set; } = new List<CachedMenuDto>();
    }
}
