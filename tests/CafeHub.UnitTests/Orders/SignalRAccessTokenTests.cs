using CafeHub.WebApi.Authentication;
using CafeHub.WebApi.Hubs;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;

namespace CafeHub.UnitTests.Orders
{
    public sealed class SignalRAccessTokenTests
    {
        [Fact]
        public async Task AHubRequestReadsTheAccessTokenFromTheQueryString()
        {
            var context = CreateContext("?access_token=hub-token", isHub: true);

            await new TenantJwtBearerEvents().MessageReceived(context);

            Assert.Equal("hub-token", context.Token);
        }

        [Theory]
        [InlineData("?access_token=hub-token", false)]
        [InlineData("", true)]
        [InlineData("?access_token=", true)]
        public async Task AQueryTokenIsIgnoredOutsideHubRequestsOrWhenEmpty(string query, bool isHub)
        {
            var context = CreateContext(query, isHub);

            await new TenantJwtBearerEvents().MessageReceived(context);

            Assert.Null(context.Token);
        }

        private static MessageReceivedContext CreateContext(string query, bool isHub)
        {
            var httpContext = new DefaultHttpContext();
            httpContext.Request.QueryString = new QueryString(query);
            if (isHub)
            {
                httpContext.SetEndpoint(new Endpoint(
                    requestDelegate: null,
                    new EndpointMetadataCollection(new HubMetadata(typeof(OrderHub))),
                    "hub"));
            }

            return new MessageReceivedContext(
                httpContext,
                new AuthenticationScheme("Bearer", null, typeof(JwtBearerHandler)),
                new JwtBearerOptions());
        }
    }
}
