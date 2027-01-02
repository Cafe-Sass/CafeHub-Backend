using CafeHub.WebApi.Security;

namespace CafeHub.UnitTests.Security
{
    public sealed class UploadRequestLimitPolicyTests
    {
        [Theory]
        [InlineData("PUT", "/t/cafe-one/api/v1/cafe-profile/logo")]
        [InlineData("POST", "/t/cafe-one/api/v1/promotions/banners")]
        [InlineData("POST", "/t/cafe-one/api/v1/guest/bills/BILL-REF/payment-proofs")]
        [InlineData("POST", "/t/cafe-one/api/v1/guest/bills/BILL-REF/refund-requests")]
        [InlineData("POST", "/t/cafe-one/api/v1/menu/imports")]
        [InlineData("PUT", "/t/cafe-one/api/v1/media/uploads/0199f3b0-0000-7000-8000-000000000001/content")]
        [InlineData("post", "/T/CAFE-ONE/API/V1/MENU/IMPORTS/")]
        public void UsesUploadBodyLimit_ForUploadEndpoints_ReturnsTrue(string method, string path)
        {
            Assert.True(UploadRequestLimitPolicy.UsesUploadBodyLimit(method, path));
        }

        [Theory]
        [InlineData("GET", "/t/cafe-one/api/v1/menu/imports")]
        [InlineData("GET", "/t/cafe-one/api/v1/cafe-profile/logo")]
        [InlineData("PUT", "/t/cafe-one/api/v1/cafe-profile")]
        [InlineData("POST", "/t/cafe-one/api/v1/promotions/banners/banner-id/deactivate")]
        [InlineData("POST", "/t/cafe-one/api/v1/menu/imports/session-id/apply")]
        [InlineData("POST", "/t/cafe-one/api/v1/guest/bills/BILL-REF/payments")]
        [InlineData("POST", "/t/cafe-one/api/v1/orders/assisted")]
        [InlineData("PUT", "/t/cafe-one/api/v1/menu/imports/session-id/items/item-id")]
        [InlineData("POST", "/api/v1/tenants")]
        [InlineData("", "/t/cafe-one/api/v1/menu/imports")]
        [InlineData("POST", "")]
        public void UsesUploadBodyLimit_ForOtherEndpointsOrMissingRequestData_ReturnsFalse(string method, string path)
        {
            Assert.False(UploadRequestLimitPolicy.UsesUploadBodyLimit(method, path));
        }

        [Fact]
        public void UsesUploadBodyLimit_WithNullValues_ReturnsFalse()
        {
            Assert.False(UploadRequestLimitPolicy.UsesUploadBodyLimit(null, "/t/cafe-one/api/v1/menu/imports"));
            Assert.False(UploadRequestLimitPolicy.UsesUploadBodyLimit("POST", null));
        }
    }
}
