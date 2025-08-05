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

namespace PRPO.Tests
{
    public class RABControllerTests
    {
        private readonly Mock<AppDbContext> _mockContext;
        private readonly Mock<IEmployeeService> _mockEmployeeService;
        private readonly Mock<IPermissionService> _mockPermissionService;
        private readonly Mock<DocumentNumberHelper> _mockDocHelper;
        private readonly Mock<IConfiguration> _mockConfig;
        private readonly Mock<ErrorHandlerMiddleware> _mockErrorHandler;
        private readonly RABController _controller;

        public RABControllerTests()
        {
            _mockContext = new Mock<AppDbContext>();
            _mockEmployeeService = new Mock<IEmployeeService>();
            _mockPermissionService = new Mock<IPermissionService>();
            _mockDocHelper = new Mock<DocumentNumberHelper>();
            _mockConfig = new Mock<IConfiguration>();
            _mockErrorHandler = new Mock<ErrorHandlerMiddleware>();

            _controller = new RABController(
                _mockContext.Object,
                _mockPermissionService.Object,
                _mockErrorHandler.Object,
                _mockConfig.Object,
                _mockDocHelper.Object,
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
        public async Task GetRAB_WithNoProyekClaim_ReturnsUnauthorized()
        {
            // Arrange
            var user = new ClaimsPrincipal(new ClaimsIdentity()); // No claims
            _controller.ControllerContext = new ControllerContext()
            {
                HttpContext = new DefaultHttpContext() { User = user }
            };

            // Act
            var result = await _controller.GetRAB(null, null, null);

            // Assert
            Assert.IsType<UnauthorizedObjectResult>(result);
        }

        [Fact]
        public async Task GetRAB_WithValidData_ReturnsJsonResult()
        {
            // Arrange
            var mockRabs = new List<Rab>
            {
                new Rab { Id = Guid.NewGuid(), KodeProyek = "TESTPROJ", DibuatTanggal = DateTime.Now }
            }.AsQueryable();

            var dbSet = new Mock<DbSet<Rab>>();
            dbSet.As<IQueryable<Rab>>().Setup(m => m.Provider).Returns(mockRabs.Provider);
            dbSet.As<IQueryable<Rab>>().Setup(m => m.Expression).Returns(mockRabs.Expression);
            dbSet.As<IQueryable<Rab>>().Setup(m => m.ElementType).Returns(mockRabs.ElementType);
            dbSet.As<IQueryable<Rab>>().Setup(m => m.GetEnumerator()).Returns(mockRabs.GetEnumerator());

            _mockContext.Setup(c => c.Rabs).Returns(dbSet.Object);
            _mockEmployeeService.Setup(s => s.GetEmployeeNamesByCodesAsync(It.IsAny<IEnumerable<string>>())).ReturnsAsync(new Dictionary<string, string>());

            // Act
            var result = await _controller.GetRAB(null, null, null);

            // Assert
            Assert.IsType<JsonResult>(result);
        }

        [Fact]
        public async Task CreateRab_WithValidModel_ReturnsRedirectToAction()
        {
            // Arrange
            var rab = new Rab { Tipe = "1", Kategori = "1", Tahap = 1 };
            _mockDocHelper.Setup(h => h.GenerateAndUpdateDocumentNumberAsync(It.IsAny<string>(), It.IsAny<DateTime>())).ReturnsAsync("RAB-001");

            // Act
            var result = await _controller.CreateRab(rab);

            // Assert
            var redirectResult = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Index", redirectResult.ActionName);
        }

        [Fact]
        public async Task CreateRab_WithInvalidModel_ReturnsViewResult()
        {
            // Arrange
            _controller.ModelState.AddModelError("error", "some error");
            var rab = new Rab();

            // Act
            var result = await _controller.CreateRab(rab);

            // Assert
            var viewResult = Assert.IsType<ViewResult>(result);
            Assert.Equal("Index", viewResult.ViewName);
        }

        [Fact]
        public async Task ValidatePin_WithInvalidPin_ReturnsJsonError()
        {
            // Arrange
            var model = new PinViewModel { PIN = "wrong" };
            _mockEmployeeService.Setup(s => s.ValidatePinAsync(It.IsAny<string>(), "wrong")).ReturnsAsync(false);

            // Act
            var result = await _controller.ValidatePin(model);

            // Assert
            var jsonResult = Assert.IsType<JsonResult>(result);
            dynamic value = jsonResult.Value;
            Assert.False(value.success);
            Assert.Equal("PIN salah.", value.message);
        }

        [Fact]
        public async Task ValidatePin_WithValidPinAndCorrectStatus_ReturnsJsonSuccess()
        {
            // Arrange
            var rabId = Guid.NewGuid();
            var model = new PinViewModel { RabId = rabId, PIN = "correct", NewStatus = "APPR" };
            var rab = new Rab { Id = rabId, Status = "SMBT" };
            var rabs = new List<Rab> { rab }.AsQueryable();

            var dbSet = new Mock<DbSet<Rab>>();
            dbSet.As<IQueryable<Rab>>().Setup(m => m.Provider).Returns(rabs.Provider);
            dbSet.As<IQueryable<Rab>>().Setup(m => m.Expression).Returns(rabs.Expression);
            dbSet.As<IQueryable<Rab>>().Setup(m => m.ElementType).Returns(rabs.ElementType);
            dbSet.As<IQueryable<Rab>>().Setup(m => m.GetEnumerator()).Returns(rabs.GetEnumerator());

            _mockContext.Setup(c => c.Rabs).Returns(dbSet.Object);
            _mockEmployeeService.Setup(s => s.ValidatePinAsync(It.IsAny<string>(), "correct")).ReturnsAsync(true);

            // Act
            var result = await _controller.ValidatePin(model);

            // Assert
            var jsonResult = Assert.IsType<JsonResult>(result);
            dynamic value = jsonResult.Value;
            Assert.True(value.success);
        }
    }
}
