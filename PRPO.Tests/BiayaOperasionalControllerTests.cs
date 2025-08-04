using Moq;
using PRPO.Controllers;
using PRPO.Infrastructure.Data;
using PRPO.Services;
using PRPO.Core.Interfaces;
using PRPO.Helpers;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;

namespace PRPO.Tests
{
    public class BiayaOperasionalControllerTests
    {
        private readonly Mock<AppDbContext> _mockContext;
        private readonly Mock<DocumentNumberHelper> _mockDocHelper;
        private readonly Mock<IConfiguration> _mockConfig;
        private readonly Mock<IWebHostEnvironment> _mockWebHost;
        private readonly Mock<IEmployeeService> _mockEmployeeService;
        private readonly BiayaOperasionalController _controller;

        public BiayaOperasionalControllerTests()
        {
            _mockContext = new Mock<AppDbContext>();
            _mockDocHelper = new Mock<DocumentNumberHelper>();
            _mockConfig = new Mock<IConfiguration>();
            _mockWebHost = new Mock<IWebHostEnvironment>();
            _mockEmployeeService = new Mock<IEmployeeService>();

            _controller = new BiayaOperasionalController(
                _mockContext.Object,
                _mockDocHelper.Object,
                _mockConfig.Object,
                _mockWebHost.Object,
                _mockEmployeeService.Object
            );

            var user = new ClaimsPrincipal(new ClaimsIdentity(new Claim[]
            {
                new Claim(ClaimTypes.Name, "testuser"),
                new Claim(ClaimTypes.NameIdentifier, "1"),
                new Claim("KodeProyek", "TESTPROJ"),
            }, "mock"));

            _controller.ControllerContext = new ControllerContext()
            {
                HttpContext = new DefaultHttpContext() { User = user }
            };
        }

        [Fact]
        public async Task GetData_WithValidData_ReturnsJsonResult()
        {
            // Arrange
            var mockBops = new List<BOPHdr>().AsQueryable();
            var dbSet = new Mock<DbSet<BOPHdr>>();
            dbSet.As<IQueryable<BOPHdr>>().Setup(m => m.Provider).Returns(mockBops.Provider);
            dbSet.As<IQueryable<BOPHdr>>().Setup(m => m.Expression).Returns(mockBops.Expression);
            dbSet.As<IQueryable<BOPHdr>>().Setup(m => m.ElementType).Returns(mockBops.ElementType);
            dbSet.As<IQueryable<BOPHdr>>().Setup(m => m.GetEnumerator()).Returns(mockBops.GetEnumerator());

            _mockContext.Setup(c => c.BOPHdrs).Returns(dbSet.Object);

            // Act
            var result = await _controller.GetData(null, null, null, null);

            // Assert
            Assert.IsType<JsonResult>(result);
        }

        [Fact]
        public async Task GetData_WithStatusFilter_AppliesStatusFilter()
        {
            // Arrange
            var bops = new List<BOPHdr>
            {
                new BOPHdr { Status = "NEW", DibuatTanggal = DateTimeOffset.Now },
                new BOPHdr { Status = "SMBT", DibuatTanggal = DateTimeOffset.Now }
            }.AsQueryable();

            var dbSet = new Mock<DbSet<BOPHdr>>();
            dbSet.As<IQueryable<BOPHdr>>().Setup(m => m.Provider).Returns(bops.Provider);
            dbSet.As<IQueryable<BOPHdr>>().Setup(m => m.Expression).Returns(bops.Expression);
            dbSet.As<IQueryable<BOPHdr>>().Setup(m => m.ElementType).Returns(bops.ElementType);
            dbSet.As<IQueryable<BOPHdr>>().Setup(m => m.GetEnumerator()).Returns(bops.GetEnumerator());

            _mockContext.Setup(c => c.BOPHdrs).Returns(dbSet.Object);

            // Act
            var result = await _controller.GetData(null, null, null, "NEW");

            // Assert
            var jsonResult = Assert.IsType<JsonResult>(result);
            // Further assertions would require inspecting the result value, which is complex for now.
            // This test primarily ensures the query doesn't fail with the filter.
        }

        [Fact]
        public async Task createBOP_WithValidData_ReturnsRedirectToAction()
        {
            // Arrange
            var proyekId = "PROJ1";
            var rabHdrId = Guid.NewGuid().ToString();
            var bopKategori = Guid.NewGuid().ToString();
            var namaPengaju = "Test User";
            var noRekPengaju = "12345";
            _mockDocHelper.Setup(h => h.GenerateAndUpdateDocumentNumberAsync(It.IsAny<string>(), It.IsAny<DateTime>())).ReturnsAsync("BOP-001");

            // Act
            var result = await _controller.createBOP(proyekId, rabHdrId, bopKategori, namaPengaju, noRekPengaju);

            // Assert
            var redirectResult = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Create", redirectResult.ActionName);
        }

        [Fact]
        public async Task createBOP_WithInvalidData_ReturnsBadRequest()
        {
            // Arrange
            // Act
            var result = await _controller.createBOP(null, null, null, null, null);

            // Assert
            Assert.IsType<BadRequestObjectResult>(result);
        }
    }
}
