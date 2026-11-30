using Moq;
using ShoppingCart.DataAccess.Repositories;
using ShoppingCart.DataAccess.ViewModels;
using ShoppingCart.Models;
using ShoppingCart.Utility;
using ShoppingCart.Web.Areas.Admin.Controllers;
using Stripe;
using System.Linq.Expressions;
using Xunit;

namespace ShoppingCart.Tests
{
    public class OrderControllerTests
    {
        private readonly Mock<IOrderHeaderRepository> _headers = new();
        private readonly Mock<IOrderDetailRepository> _details = new();
        private readonly Mock<IUnitOfWork> _uow = new();
        private readonly OrderController _controller;

        public OrderControllerTests()
        {
            _uow.Setup(u => u.OrderHeader).Returns(_headers.Object);
            _uow.Setup(u => u.OrderDetail).Returns(_details.Object);
            _controller = new OrderController(_uow.Object);
        }

        private void SetupHeaders(params OrderHeader[] data)
        {
            _headers.Setup(r => r.GetT(It.IsAny<Expression<Func<OrderHeader, bool>>>(), It.IsAny<string>()))
                .Returns((Expression<Func<OrderHeader, bool>> p, string _) => data.FirstOrDefault(p.Compile())!);
        }

        private static OrderVM Vm(int id) => new() { OrderHeader = new OrderHeader { Id = id } };

        [Fact]
        public void OrderDetails_ExistingId_ReturnsHeaderAndOnlyItsDetails()
        {
            var header = new OrderHeader { Id = 1 };
            SetupHeaders(header, new OrderHeader { Id = 2 });
            _details.Setup(r => r.GetAll("Product")).Returns(new[]
            {
                new OrderDetail { Id = 10, OrderHeaderId = 1 },
                new OrderDetail { Id = 11, OrderHeaderId = 2 },
                new OrderDetail { Id = 12, OrderHeaderId = 1 }
            });

            var result = _controller.OrderDetails(1);

            Assert.Same(header, result.OrderHeader);
            Assert.Equal(new[] { 10, 12 }, result.OrderDetails.Select(d => d.Id));
            _headers.Verify(r => r.GetT(It.IsAny<Expression<Func<OrderHeader, bool>>>(), "ApplicationUser"), Times.Once);
        }

        [Fact]
        public void OrderDetails_UnknownId_ReturnsNullHeaderAndNoDetails()
        {
            SetupHeaders();
            _details.Setup(r => r.GetAll("Product")).Returns(new List<OrderDetail>());

            var result = _controller.OrderDetails(999);

            Assert.Null(result.OrderHeader);
            Assert.Empty(result.OrderDetails);
        }

        [Fact]
        public void SetToInProcess_UpdatesStatusAndSaves()
        {
            _controller.SetToInProcess(Vm(5));

            _headers.Verify(r => r.UpdateStatus(5, OrderStatus.StatusInProcess, null), Times.Once);
            _uow.Verify(u => u.Save(), Times.Once);
        }

        [Fact]
        public void SetToShipped_ExistingOrder_SetsShippingDataAndSaves()
        {
            var stored = new OrderHeader { Id = 5 };
            SetupHeaders(stored);
            var vm = Vm(5);
            vm.OrderHeader.Carrier = "Nova Poshta";
            vm.OrderHeader.TrackingNumber = "TTN-123";
            var before = DateTime.Now;

            _controller.SetToShipped(vm);

            Assert.Equal("Nova Poshta", stored.Carrier);
            Assert.Equal("TTN-123", stored.TrackingNumber);
            Assert.Equal(OrderStatus.StatusShipped, stored.OrderStatus);
            Assert.InRange(stored.DateOfShipping, before, DateTime.Now);
            _headers.Verify(r => r.Update(stored), Times.Once);
            _uow.Verify(u => u.Save(), Times.Once);
        }

        [Fact]
        public void SetToShipped_UnknownOrder_ThrowsAndDoesNotSave()
        {
            SetupHeaders();

            Assert.Throws<NullReferenceException>(() => _controller.SetToShipped(Vm(999)));

            _uow.Verify(u => u.Save(), Times.Never);
        }

        [Theory]
        [InlineData(PaymentStatus.StatusPending)]
        [InlineData(PaymentStatus.StatusRejected)]
        [InlineData(PaymentStatus.StatusPaymentDelayed)]
        [InlineData(null)]
        public void SetToCancelOrder_NotApprovedPayment_CancelsWithoutRefund(string? paymentStatus)
        {
            SetupHeaders(new OrderHeader { Id = 5, PaymentStatus = paymentStatus });

            _controller.SetToCancelOrder(Vm(5));

            _headers.Verify(r => r.UpdateStatus(5, OrderStatus.StatusCancelled, null), Times.Once);
            _uow.Verify(u => u.Save(), Times.Once);
        }

        // Ключ Stripe не заданий, тому повернення коштів завершується помилкою
        [Fact]
        public void SetToCancelOrder_RefundFails_ThrowsAndKeepsStatus()
        {
            StripeConfiguration.ApiKey = null;
            SetupHeaders(new OrderHeader
            {
                Id = 5,
                PaymentStatus = PaymentStatus.StatusApproved,
                PaymentIntentId = "pi_test"
            });

            Assert.Throws<StripeException>(() => _controller.SetToCancelOrder(Vm(5)));

            _headers.Verify(r => r.UpdateStatus(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
            _uow.Verify(u => u.Save(), Times.Never);
        }

        [Fact]
        public void SetToCancelOrder_UnknownOrder_ThrowsAndDoesNotSave()
        {
            SetupHeaders();

            Assert.Throws<NullReferenceException>(() => _controller.SetToCancelOrder(Vm(999)));

            _uow.Verify(u => u.Save(), Times.Never);
        }
    }
}