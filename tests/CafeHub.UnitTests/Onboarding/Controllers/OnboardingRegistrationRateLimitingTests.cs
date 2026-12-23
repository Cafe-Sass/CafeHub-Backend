using System.Net;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Onboarding;
using CafeHub.Application.Onboarding.Commands;
using CafeHub.Domain.Onboarding;
using CafeHub.WebApi.Controllers;
using CafeHub.WebApi.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace CafeHub.UnitTests.Onboarding.Controllers
{
    public sealed class OnboardingRegistrationRateLimitingTests
    {
        [Fact]
        public void GetPartitionKey_IsCaseInsensitiveAndHidesTheEmail()
        {
            var first = OnboardingRegistrationRateLimiting.GetPartitionKey("Owner@Example.com");
            var second = OnboardingRegistrationRateLimiting.GetPartitionKey(" owner@example.com ");

            Assert.Equal(first, second);
            Assert.DoesNotContain("owner", first, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void GetPartitionKey_DifferentEmails_Differ()
        {
            var first = OnboardingRegistrationRateLimiting.GetPartitionKey("owner@example.com");
            var second = OnboardingRegistrationRateLimiting.GetPartitionKey("other@example.com");

            Assert.NotEqual(first, second);
        }

        [Fact]
        public void GetPartitionKey_WithoutEmail_ReturnsTheFailClosedUnknownKey()
        {
            Assert.Equal(OnboardingRegistrationRateLimiting.UnknownPartitionKey, OnboardingRegistrationRateLimiting.GetPartitionKey(null));
            Assert.Equal(OnboardingRegistrationRateLimiting.UnknownPartitionKey, OnboardingRegistrationRateLimiting.GetPartitionKey(" "));
        }

        [Fact]
        public void Limiter_AllowsTheConfiguredPermitCount_ThenRejectsPerEmail()
        {
            using var limiter = new OnboardingRegistrationRateLimiter(new AuthRateLimitOptions { PermitLimit = 2, WindowSeconds = 60 });
            var key = OnboardingRegistrationRateLimiting.GetPartitionKey("owner@example.com");

            using var first = limiter.AcquireEmail(key);
            using var second = limiter.AcquireEmail(key);
            using var rejected = limiter.AcquireEmail(key);

            Assert.True(first.IsAcquired);
            Assert.True(second.IsAcquired);
            Assert.False(rejected.IsAcquired);
        }

        [Fact]
        public void Limiter_DifferentEmails_HaveIndependentWindows()
        {
            using var limiter = new OnboardingRegistrationRateLimiter(new AuthRateLimitOptions { PermitLimit = 1, WindowSeconds = 60 });

            using var first = limiter.AcquireEmail(OnboardingRegistrationRateLimiting.GetPartitionKey("owner@example.com"));
            using var second = limiter.AcquireEmail(OnboardingRegistrationRateLimiting.GetPartitionKey("other@example.com"));

            Assert.True(first.IsAcquired);
            Assert.True(second.IsAcquired);
        }

        [Fact]
        public void Limiter_IpAndEmailLimitsAreTrackedSeparately()
        {
            using var limiter = new OnboardingRegistrationRateLimiter(new AuthRateLimitOptions { PermitLimit = 1, WindowSeconds = 60 });

            using var ipFirst = limiter.AcquireIp("198.51.100.1");
            using var emailFirst = limiter.AcquireEmail("owner@example.com");
            using var ipSecond = limiter.AcquireIp("198.51.100.1");

            Assert.True(ipFirst.IsAcquired);
            Assert.True(emailFirst.IsAcquired);
            Assert.False(ipSecond.IsAcquired);
        }

        [Fact]
        public async Task Post_AfterTheEmailLimit_ReturnsTheRateLimitRejectionWithoutSendingTheCommand()
        {
            using var limiter = new OnboardingRegistrationRateLimiter(new AuthRateLimitOptions { PermitLimit = 1, WindowSeconds = 60 });
            var sender = new RecordingSender
            {
                Response = Result.Success(new OwnerRegistrationResponse(
                    Guid.CreateVersion7(), Guid.CreateVersion7(), OnboardingRequestStatus.AwaitingPayment, false)),
            };
            var controller = CreateController(sender, limiter);
            var command = new RegisterOwnerCommand(
                "owner@example.com", "Owner Name", null, "Cafe Name", "Str0ngP@ssw0rd!", "my-cafe", Guid.CreateVersion7());

            var first = await controller.Post(command, CancellationToken.None);
            controller.HttpContext.Connection.RemoteIpAddress = IPAddress.Parse("198.51.100.2");
            var second = await controller.Post(command with { OwnerEmail = "OWNER@EXAMPLE.COM" }, CancellationToken.None);

            Assert.IsType<CreatedResult>(first.Result);
            var rejection = Assert.IsType<ObjectResult>(second.Result);
            Assert.Equal(StatusCodes.Status429TooManyRequests, rejection.StatusCode);
            var problem = Assert.IsType<ProblemDetails>(rejection.Value);
            Assert.Equal(AuthRateLimiting.ErrorCode, problem.Extensions["code"]);
            Assert.Equal(1, sender.CallCount);
        }

        [Fact]
        public async Task Post_AfterTheIpLimit_ReturnsTheRateLimitRejectionWithoutSendingTheCommand()
        {
            using var limiter = new OnboardingRegistrationRateLimiter(new AuthRateLimitOptions { PermitLimit = 1, WindowSeconds = 60 });
            var sender = new RecordingSender
            {
                Response = Result.Success(new OwnerRegistrationResponse(
                    Guid.CreateVersion7(), Guid.CreateVersion7(), OnboardingRequestStatus.AwaitingPayment, false)),
            };
            var controller = CreateController(sender, limiter);
            controller.HttpContext.Connection.RemoteIpAddress = IPAddress.Parse("198.51.100.1");
            var command = new RegisterOwnerCommand(
                "owner@example.com", "Owner Name", null, "Cafe Name", "Str0ngP@ssw0rd!", "my-cafe", Guid.CreateVersion7());

            var first = await controller.Post(command, CancellationToken.None);
            var second = await controller.Post(command with { OwnerEmail = "other@example.com" }, CancellationToken.None);

            Assert.IsType<CreatedResult>(first.Result);
            var rejection = Assert.IsType<ObjectResult>(second.Result);
            Assert.Equal(StatusCodes.Status429TooManyRequests, rejection.StatusCode);
            Assert.Equal(1, sender.CallCount);
        }

        private static OnboardingRequestsController CreateController(RecordingSender sender, OnboardingRegistrationRateLimiter limiter)
        {
            return new OnboardingRequestsController(sender, limiter)
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext
                    {
                        RequestServices = new ServiceCollection().BuildServiceProvider(),
                    },
                },
            };
        }
    }
}
