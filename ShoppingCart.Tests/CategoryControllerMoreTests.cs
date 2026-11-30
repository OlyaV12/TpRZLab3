using Moq;
using ShoppingCart.DataAccess.Repositories;
using ShoppingCart.DataAccess.ViewModels;
using ShoppingCart.Models;
using ShoppingCart.Tests.Datasets;
using ShoppingCart.Web.Areas.Admin.Controllers;
using System.Linq.Expressions;
using Xunit;

namespace ShoppingCart.Tests
{
    public class CategoryControllerMoreTests
    {
        private readonly Mock<ICategoryRepository> _repo = new();
        private readonly Mock<IUnitOfWork> _uow = new();
        private readonly CategoryController _controller;

        public CategoryControllerMoreTests()
        {
            _uow.Setup(u => u.Category).Returns(_repo.Object);
            _controller = new CategoryController(_uow.Object);
        }

        // GetT застосовує переданий контролером предикат до тестових даних
        private void SetupGetT()
        {
            _repo.Setup(r => r.GetT(It.IsAny<Expression<Func<Category, bool>>>(), It.IsAny<string>()))
                .Returns((Expression<Func<Category, bool>> p, string _) =>
                    CategoryDataset.Categories.FirstOrDefault(p.Compile())!);
        }

        [Theory]
        [InlineData(1, "Test1")]
        [InlineData(4, "Test4")]
        public void Get_ExistingId_ReturnsCategory(int id, string name)
        {
            SetupGetT();

            var result = _controller.Get(id);

            Assert.Equal(name, result.Category.Name);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        [InlineData(999)]
        public void Get_UnknownId_ReturnsNullCategory(int id)
        {
            SetupGetT();

            var result = _controller.Get(id);

            Assert.Null(result.Category);
        }

        [Fact]
        public void CreateUpdate_NewCategory_AddsAndSaves()
        {
            var vm = new CategoryVM { Category = new Category { Id = 0, Name = "New" } };

            _controller.CreateUpdate(vm);

            _repo.Verify(r => r.Add(vm.Category), Times.Once);
            _repo.Verify(r => r.Update(It.IsAny<Category>()), Times.Never);
            _uow.Verify(u => u.Save(), Times.Once);
        }

        [Fact]
        public void CreateUpdate_ExistingCategory_UpdatesAndSaves()
        {
            var vm = new CategoryVM { Category = new Category { Id = 2, Name = "Edited" } };

            _controller.CreateUpdate(vm);

            _repo.Verify(r => r.Update(vm.Category), Times.Once);
            _repo.Verify(r => r.Add(It.IsAny<Category>()), Times.Never);
            _uow.Verify(u => u.Save(), Times.Once);
        }

        [Fact]
        public void CreateUpdate_InvalidModel_ThrowsAndDoesNotSave()
        {
            _controller.ModelState.AddModelError("Name", "Required");

            var ex = Assert.Throws<Exception>(() => _controller.CreateUpdate(new CategoryVM()));

            Assert.Equal("Model is invalid", ex.Message);
            _repo.Verify(r => r.Add(It.IsAny<Category>()), Times.Never);
            _repo.Verify(r => r.Update(It.IsAny<Category>()), Times.Never);
            _uow.Verify(u => u.Save(), Times.Never);
        }

        [Fact]
        public void DeleteData_ExistingId_DeletesAndSaves()
        {
            SetupGetT();

            _controller.DeleteData(3);

            _repo.Verify(r => r.Delete(It.Is<Category>(c => c.Id == 3)), Times.Once);
            _uow.Verify(u => u.Save(), Times.Once);
        }

        [Theory]
        [InlineData(null)]
        [InlineData(999)]
        public void DeleteData_UnknownId_ThrowsAndDoesNotDelete(int? id)
        {
            SetupGetT();

            var ex = Assert.Throws<Exception>(() => _controller.DeleteData(id));

            Assert.Equal("Category not found", ex.Message);
            _repo.Verify(r => r.Delete(It.IsAny<Category>()), Times.Never);
            _uow.Verify(u => u.Save(), Times.Never);
        }
    }
}