using System.Reflection;
using System.Text.RegularExpressions;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Wifi.DTOs;
using CafeHub.WebApi.Controllers;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace CafeHub.UnitTests.Wifi
{
    public sealed class TenantWifiPackagesControllerTests
    {
        [Fact]
        public async Task Create_ProvidesEveryRouteValueTheCreatedLocationNeeds()
        {
            var sender = new RecordingSender
            {
                Response = Result.Success(new WifiPackageResponse(
                    Guid.CreateVersion7(),
                    "ZZ_TEST_60",
                    60,
                    5m,
                    "Unlimited",
                    null,
                    10m,
                    900,
                    "Active",
                    "1")),
            };
            var controller = new TenantWifiPackagesController(sender);

            var result = await controller.Create(
                "demo-qamar",
                new CreateWifiPackageRequest("ZZ_TEST_60", 60, 5m, "Unlimited", null, 10m, 900),
                CancellationToken.None);

            var created = Assert.IsType<CreatedAtActionResult>(result.Result);
            var templateParameters = RouteParameters(
                typeof(TenantWifiPackagesController).GetCustomAttribute<RouteAttribute>()!.Template!,
                typeof(TenantWifiPackagesController)
                    .GetMethod(nameof(TenantWifiPackagesController.Get))!
                    .GetCustomAttribute<HttpGetAttribute>()!.Template!);

            Assert.Contains("slug", templateParameters);
            Assert.Contains("packageId", templateParameters);
            foreach (var parameter in templateParameters)
            {
                Assert.True(
                    created.RouteValues!.TryGetValue(parameter, out var value),
                    $"The created response is missing the '{parameter}' route value.");
                Assert.NotNull(value);
            }
        }

        private static string[] RouteParameters(params string[] templates) =>
            Regex.Matches(string.Join('/', templates), @"\{([^}:]+)")
                .Select(match => match.Groups[1].Value)
                .Distinct(StringComparer.Ordinal)
                .ToArray();

        private sealed class RecordingSender : ISender
        {
            public object? Response { get; set; }

            public Task<TResponse> Send<TResponse>(
                IRequest<TResponse> request, CancellationToken cancellationToken = default) =>
                Task.FromResult((TResponse)Response!);

            public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default)
                where TRequest : IRequest =>
                throw new NotSupportedException("The controller must send a request with a response.");

            public Task<object?> Send(object request, CancellationToken cancellationToken = default) =>
                throw new NotSupportedException("The controller must send a typed request.");

            public IAsyncEnumerable<TResponse> CreateStream<TResponse>(
                IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) =>
                throw new NotSupportedException("The controller does not create streams.");

            public IAsyncEnumerable<object?> CreateStream(
                object request, CancellationToken cancellationToken = default) =>
                throw new NotSupportedException("The controller does not create streams.");
        }
    }
}
