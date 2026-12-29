using System.Net;
using System.Reflection;
using System.Text.Json;
using CafeHub.Application.Abstractions.Correlation;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Media;
using CafeHub.Application.Media.Queries;
using CafeHub.Application.Promotions.DTOs;
using CafeHub.Application.Promotions.Queries;
using CafeHub.Application.Tables;
using CafeHub.Application.Tenancy;
using CafeHub.Infrastructure.Tenancy;
using CafeHub.WebApi;
using CafeHub.WebApi.Controllers;
using CafeHub.WebApi.Errors;
using CafeHub.WebApi.RateLimiting;
using CafeHub.WebApi.Security;
using CafeHub.WebApi.Tenancy;
using CafeHub.WebApi.Transport;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace CafeHub.UnitTests.Promotions
{
    public sealed class GuestBannerMediaEndpointTests
    {
        private const string Code = "Abcdefghijklmnopqrstuv";
        private const string MediaKeyValue = "tenants/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/0123456789abcdef0123456789abcdef";

        [Fact]
        public void Banners_IsAnAnonymousGuestQrGetOnTheBannersRouteWithoutTenantAuthorization()
        {
            var action = Method(typeof(TenantGuestQrController), nameof(TenantGuestQrController.Banners));

            Assert.Equal("{code}/banners", action.GetCustomAttribute<HttpGetAttribute>()?.Template);
            Assert.NotNull(action.GetCustomAttribute<AllowAnonymousAttribute>());
            Assert.True(action.GetCustomAttribute<TableQrEndpointAttribute>()!.IsGuest);
            Assert.Null(action.GetCustomAttribute<CafeHub.WebApi.Authorization.TenantAuthorizeAttribute>());
        }

        [Fact]
        public async Task Banners_SendsTheRouteCodeAndReturnsOnlyThePublicFieldsWithTheMediaPath()
        {
            var sender = new RecordingSender
            {
                Response = Result.Success<IReadOnlyList<GuestBannerItem>>(
                    [new GuestBannerItem("Offer", "Half price", MediaKeyValue)]),
            };
            var controller = CreateQrController(sender);

            var result = await controller.Banners("test-cafe", Code, default);

            var body = Assert.IsType<GuestBannerResponse[]>(Assert.IsType<OkObjectResult>(result.Result).Value);
            var banner = Assert.Single(body);
            Assert.Equal("Offer", banner.Title);
            Assert.Equal("Half price", banner.Text);
            Assert.Equal($"/t/test-cafe/api/v1/guest/media/{MediaKeyValue}", banner.ImagePath);
            Assert.Equal(Code, Assert.IsType<GetGuestBannersQuery>(sender.LastRequest).Code);
            var json = JsonSerializer.Serialize(banner, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            Assert.DoesNotContain("imageMediaKey", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("status", json, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task Banners_AnInvalidCodeReturnsTheUniformNotFoundWithoutTheCode()
        {
            var context = new DefaultHttpContext { TraceIdentifier = "trace-banners" };
            context.Response.Body = new MemoryStream();
            var controller = CreateQrController(
                new RecordingSender
                {
                    Response = Result.Failure<IReadOnlyList<GuestBannerItem>>(GuestQrErrors.NotFound()),
                },
                context);

            var result = await controller.Banners("test-cafe", Code, default);

            Assert.IsType<EmptyResult>(result.Result);
            Assert.Equal(StatusCodes.Status404NotFound, context.Response.StatusCode);
            var body = ReadBody(context);
            Assert.Contains(GuestQrErrors.NotFoundCode, body, StringComparison.Ordinal);
            Assert.DoesNotContain(Code, body, StringComparison.Ordinal);
        }

        [Fact]
        public void Media_IsAnAnonymousGuestQrGetOnTheCatchAllMediaRoute()
        {
            var controller = typeof(TenantGuestMediaController);
            var action = Method(typeof(TenantGuestMediaController), nameof(TenantGuestMediaController.Get));

            Assert.Equal("t/{slug}/api/v1/guest/media", controller.GetCustomAttribute<RouteAttribute>()?.Template);
            Assert.Equal("{**key}", action.GetCustomAttribute<HttpGetAttribute>()?.Template);
            Assert.NotNull(action.GetCustomAttribute<AllowAnonymousAttribute>());
            Assert.True(action.GetCustomAttribute<TableQrEndpointAttribute>()!.IsGuest);
            Assert.Null(action.GetCustomAttribute<CafeHub.WebApi.Authorization.TenantAuthorizeAttribute>());
        }

        [Fact]
        public async Task Media_ServesTheImageWithNosniffAndAShortPublicCache()
        {
            var context = new DefaultHttpContext();
            using var content = new MemoryStream([0x89, 0x50, 0x4E, 0x47]);
            var sender = new RecordingSender
            {
                Response = Result.Success(new GuestMediaFile(content, "image/png")),
            };
            var controller = CreateMediaController(sender, context);

            var result = await controller.Get(MediaKeyValue, default);

            var file = Assert.IsType<FileStreamResult>(result);
            Assert.Equal("image/png", file.ContentType);
            Assert.Equal(SecurityHeaderValues.XContentTypeOptionsValue, context.Response.Headers.XContentTypeOptions.ToString());
            Assert.Equal("public, max-age=300", context.Response.Headers.CacheControl.ToString());
            Assert.Equal(MediaKeyValue, Assert.IsType<GetGuestMediaQuery>(sender.LastRequest).Key);
        }

        [Fact]
        public async Task Media_AnUnknownOrForeignKeyReturnsTheUniformNotFoundWithoutACachePolicy()
        {
            var context = new DefaultHttpContext { TraceIdentifier = "trace-media" };
            context.Response.Body = new MemoryStream();
            var controller = CreateMediaController(
                new RecordingSender { Response = Result.Failure<GuestMediaFile>(GuestQrErrors.NotFound()) },
                context);

            var result = await controller.Get(MediaKeyValue, default);

            Assert.IsType<EmptyResult>(result);
            Assert.Equal(StatusCodes.Status404NotFound, context.Response.StatusCode);
            Assert.Contains(GuestQrErrors.NotFoundCode, ReadBody(context), StringComparison.Ordinal);
            Assert.True(string.IsNullOrEmpty(context.Response.Headers.CacheControl.ToString()));
        }

        [Fact]
        public async Task BothEndpoints_AreAnonymouslyRateLimitedByTheGlobalPolicyAndKeepTheirCachePolicy()
        {
            var sender = new PipelineSender(
                Result.Success<IReadOnlyList<GuestBannerItem>>([new GuestBannerItem("Offer", "Half price", MediaKeyValue)]));
            await using var app = CreateApp(sender);
            var pipeline = ((IApplicationBuilder)app).Build();

            var banners = await SendAsync(app, pipeline, $"/t/test-cafe/api/v1/guest/qr/{Code}/banners", sender);
            Assert.Equal(StatusCodes.Status200OK, banners.Response.StatusCode);
            Assert.Equal(SecurityHeaderValues.CacheControlValue, banners.Response.Headers.CacheControl.ToString());

            sender.Response = Result.Success(new GuestMediaFile(new MemoryStream([0x89, 0x50, 0x4E, 0x47]), "image/png"));
            var media = await SendAsync(
                app,
                pipeline,
                $"/t/test-cafe/api/v1/guest/media/{MediaKeyValue}",
                sender);
            Assert.Equal(StatusCodes.Status200OK, media.Response.StatusCode);
            Assert.Equal("image/png", media.Response.ContentType);
            Assert.Equal("public, max-age=300", media.Response.Headers.CacheControl.ToString());
            Assert.Equal(SecurityHeaderValues.XContentTypeOptionsValue, media.Response.Headers.XContentTypeOptions.ToString());
            Assert.Equal(2, sender.Calls);
        }

        private static MethodInfo Method(Type controller, string name) =>
            controller.GetMethod(name)!;

        private static TenantGuestQrController CreateQrController(
            ISender sender, HttpContext? context = null) =>
            new(sender, new FixedCorrelationIdAccessor(null))
            {
                ControllerContext = new ControllerContext { HttpContext = context ?? new DefaultHttpContext() },
            };

        private static TenantGuestMediaController CreateMediaController(ISender sender, HttpContext context) =>
            new(sender, new FixedCorrelationIdAccessor(null))
            {
                ControllerContext = new ControllerContext { HttpContext = context },
            };

        private static string ReadBody(HttpContext context)
        {
            context.Response.Body.Position = 0;
            using var reader = new StreamReader(context.Response.Body, leaveOpen: true);
            return reader.ReadToEnd();
        }

        private static WebApplication CreateApp(ISender sender)
        {
            var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions
            {
                EnvironmentName = Environments.Development,
            });
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                [GlobalRateLimitConfigurationKeys.PermitLimitPath] = "10",
                [GlobalRateLimitConfigurationKeys.WindowSecondsPath] = "60",
            });
            builder.Services.AddLogging();
            builder.Services.AddMetrics();
            builder.Services.AddSingleton<IServer, NoNetworkServer>();
            builder.Services.AddControllers().AddApplicationPart(typeof(TenantGuestMediaController).Assembly);
            builder.Services.AddAuthentication();
            builder.Services.AddAuthorization();
            builder.Services.AddProblemDetails();
            builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
            builder.Services.AddTransportSecurity(builder.Configuration);
            builder.Services.AddGlobalRateLimiting(builder.Configuration);
            builder.Services.AddSignalR();
            builder.Services.AddSingleton<ITenantResolver>(new ActiveTenantResolver());
            builder.Services.AddSingleton<ITenantStateGuard, TenantStateGuard>();
            builder.Services.AddScoped<ITenantContextSetter, TenantContextAccessor>();
            builder.Services.AddSingleton<ICorrelationIdAccessor>(new FixedCorrelationIdAccessor(null));
            builder.Services.AddSingleton(sender);

            var app = builder.Build();
            app.ConfigureTenantApi();
            ((IApplicationBuilder)app).UseEndpoints(_ => { });
            return app;
        }

        private static async Task<DefaultHttpContext> SendAsync(
            WebApplication app, RequestDelegate pipeline, string path, PipelineSender sender)
        {
            using var scope = app.Services.CreateScope();
            var context = new DefaultHttpContext { TraceIdentifier = "trace-guest-media", RequestServices = scope.ServiceProvider };
            context.Connection.RemoteIpAddress = IPAddress.Loopback;
            context.Request.Method = HttpMethods.Get;
            context.Request.Scheme = "https";
            context.Request.Path = path;
            var response = new StartingResponseFeature();
            context.Features.Set<IHttpResponseFeature>(response);
            context.Response.Body = new MemoryStream();
            await pipeline(context);
            await response.RunOnStartingAsync();
            var endpoint = Assert.IsType<RouteEndpoint>(context.GetEndpoint());
            var policy = Assert.Single(endpoint.Metadata.GetOrderedMetadata<EnableRateLimitingAttribute>());
            Assert.Equal(GlobalRateLimiting.PolicyName, policy.PolicyName);
            Assert.NotNull(endpoint.Metadata.GetMetadata<IAllowAnonymous>());
            Assert.NotNull(endpoint.Metadata.GetMetadata<TableQrEndpointAttribute>());
            sender.Calls++;
            return context;
        }

        private sealed class FixedCorrelationIdAccessor(string? correlationId) : ICorrelationIdAccessor
        {
            public string? CorrelationId => correlationId;
        }

        private sealed class RecordingSender : ISender
        {
            public object? Response { get; set; }

            public object? LastRequest { get; private set; }

            public Task<TResponse> Send<TResponse>(
                IRequest<TResponse> request, CancellationToken cancellationToken = default)
            {
                LastRequest = request;
                return Task.FromResult((TResponse)Response!);
            }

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

        private sealed class PipelineSender(object response) : ISender
        {
            public object Response { get; set; } = response;

            public int Calls { get; set; }

            public Task<TResponse> Send<TResponse>(
                IRequest<TResponse> request, CancellationToken cancellationToken = default) =>
                Task.FromResult((TResponse)Response);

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

        private sealed class ActiveTenantResolver : ITenantResolver
        {
            public Task<Result<ResolvedTenant>> ResolveAsync(
                string rawSlug, CancellationToken cancellationToken) =>
                Task.FromResult(Result.Success(
                    new ResolvedTenant(Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"), rawSlug, CafeHub.Domain.Tenants.TenantLifecycleStatus.Active, "test-reference")));
        }

        private sealed class NoNetworkServer : IServer
        {
            public IFeatureCollection Features { get; } = new FeatureCollection();

            public Task StartAsync<TContext>(
                IHttpApplication<TContext> application, CancellationToken cancellationToken)
                where TContext : notnull => throw new NotSupportedException();

            public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

            public void Dispose()
            {
            }
        }

        private sealed class StartingResponseFeature : HttpResponseFeature
        {
            private readonly Stack<(Func<object, Task> Callback, object State)> callbacks = new();

            public override void OnStarting(Func<object, Task> callback, object state) =>
                callbacks.Push((callback, state));

            public async Task RunOnStartingAsync()
            {
                foreach (var (callback, state) in callbacks)
                {
                    await callback(state);
                }
            }
        }
    }
}
