using CafeHub.WebApi.Cors;
using CafeHub.WebApi.Errors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CafeHub.UnitTests.Cors
{
    public sealed class CorsMiddlewareTests
    {
        private const string AllowedOrigin = "https://cafehub-eight.vercel.app";
        private const string DisallowedOrigin = "https://evil.example.com";

        private static Dictionary<string, string?> CreateSettings() =>
            new()
            {
                [$"{CorsConfigurationKeys.AllowedOriginsPath}:0"] = AllowedOrigin,
            };

        private static async Task<DefaultHttpContext> SendAsync(
            Dictionary<string, string?> settings,
            Action<DefaultHttpContext> configureRequest,
            RequestDelegate terminal,
            bool useExceptionHandler = false)
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddMetrics();
            services.AddProblemDetails();
            if (useExceptionHandler)
            {
                services.AddSingleton(new System.Diagnostics.DiagnosticListener("CafeHub.Tests"));
                services.AddExceptionHandler<GlobalExceptionHandler>();
            }

            services.AddConfiguredCors(
                new ConfigurationBuilder().AddInMemoryCollection(settings).Build());

            await using var provider = services.BuildServiceProvider();
            var app = new ApplicationBuilder(provider);
            app.UseConfiguredCors();
            if (useExceptionHandler)
            {
                app.UseExceptionHandler();
            }

            app.Run(terminal);
            var pipeline = app.Build();

            var context = new DefaultHttpContext { RequestServices = provider };
            context.Request.Method = HttpMethods.Get;
            context.Request.Scheme = "https";
            context.Request.Path = "/api/v1/test";
            context.Request.Host = new HostString("api.example.test");
            configureRequest(context);
            var response = new StartingResponseFeature();
            context.Features.Set<IHttpResponseFeature>(response);
            context.Response.Body = new MemoryStream();

            await pipeline(context);
            await response.RunOnStartingAsync();
            return context;
        }

        [Fact]
        public async Task ActualRequest_AllowedOrigin_AddsExactOriginVaryExposedHeadersAndNoCredentials()
        {
            var context = await SendAsync(
                CreateSettings(),
                request => request.Request.Headers.Origin = AllowedOrigin,
                response =>
                {
                    response.Response.StatusCode = StatusCodes.Status200OK;
                    return Task.CompletedTask;
                });

            Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
            Assert.Equal(AllowedOrigin, context.Response.Headers.AccessControlAllowOrigin.ToString());
            Assert.NotEqual("*", context.Response.Headers.AccessControlAllowOrigin.ToString());
            Assert.Contains("Origin", context.Response.Headers.Vary.ToString(), StringComparison.OrdinalIgnoreCase);
            var exposedHeaders = context.Response.Headers.AccessControlExposeHeaders.ToString();
            Assert.Contains("Location", exposedHeaders, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Retry-After", exposedHeaders, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("X-Correlation-Id", exposedHeaders, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Content-Disposition", exposedHeaders, StringComparison.OrdinalIgnoreCase);
            Assert.False(context.Response.Headers.ContainsKey("Access-Control-Allow-Credentials"));
        }

        [Fact]
        public async Task ActualRequest_DisallowedOrigin_AddsNoCorsHeaders()
        {
            var context = await SendAsync(
                CreateSettings(),
                request => request.Request.Headers.Origin = DisallowedOrigin,
                response =>
                {
                    response.Response.StatusCode = StatusCodes.Status200OK;
                    return Task.CompletedTask;
                });

            Assert.DoesNotContain(
                context.Response.Headers.Keys,
                key => key.StartsWith("Access-Control-", StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public async Task Preflight_AllowedOrigin_AllowsMethodsAndHeadersAndCachesFor600Seconds()
        {
            var terminalCalled = false;
            var context = await SendAsync(
                CreateSettings(),
                request =>
                {
                    request.Request.Method = HttpMethods.Options;
                    request.Request.Headers.Origin = AllowedOrigin;
                    request.Request.Headers.AccessControlRequestMethod = "PATCH";
                    request.Request.Headers.AccessControlRequestHeaders =
                        "Authorization, Content-Type, Idempotency-Key, X-Guest-Device, X-Correlation-Id";
                },
                _ =>
                {
                    terminalCalled = true;
                    return Task.CompletedTask;
                });

            Assert.False(terminalCalled);
            Assert.Equal(StatusCodes.Status204NoContent, context.Response.StatusCode);
            Assert.Equal(AllowedOrigin, context.Response.Headers.AccessControlAllowOrigin.ToString());
            Assert.Contains("PATCH", context.Response.Headers.AccessControlAllowMethods.ToString(), StringComparison.OrdinalIgnoreCase);
            var allowedHeaders = context.Response.Headers.AccessControlAllowHeaders.ToString();
            Assert.Contains("Authorization", allowedHeaders, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Content-Type", allowedHeaders, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Idempotency-Key", allowedHeaders, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("X-Guest-Device", allowedHeaders, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("X-Correlation-Id", allowedHeaders, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("600", context.Response.Headers.AccessControlMaxAge.ToString());
            Assert.Contains("Origin", context.Response.Headers.Vary.ToString(), StringComparison.OrdinalIgnoreCase);
            Assert.False(context.Response.Headers.ContainsKey("Access-Control-Allow-Credentials"));
        }

        [Fact]
        public async Task Preflight_DisallowedOrigin_AddsNoCorsHeaders()
        {
            var context = await SendAsync(
                CreateSettings(),
                request =>
                {
                    request.Request.Method = HttpMethods.Options;
                    request.Request.Headers.Origin = DisallowedOrigin;
                    request.Request.Headers.AccessControlRequestMethod = "GET";
                },
                _ => Task.CompletedTask);

            Assert.DoesNotContain(
                context.Response.Headers.Keys,
                key => key.StartsWith("Access-Control-", StringComparison.OrdinalIgnoreCase));
        }

        [Theory]
        [InlineData(StatusCodes.Status401Unauthorized)]
        [InlineData(StatusCodes.Status403Forbidden)]
        [InlineData(StatusCodes.Status404NotFound)]
        [InlineData(StatusCodes.Status409Conflict)]
        [InlineData(StatusCodes.Status413RequestEntityTooLarge)]
        [InlineData(StatusCodes.Status429TooManyRequests)]
        [InlineData(StatusCodes.Status500InternalServerError)]
        public async Task ErrorResponses_RetainCorsHeadersForAllowedOrigin(int statusCode)
        {
            var context = await SendAsync(
                CreateSettings(),
                request => request.Request.Headers.Origin = AllowedOrigin,
                response =>
                {
                    response.Response.StatusCode = statusCode;
                    return Task.CompletedTask;
                });

            Assert.Equal(statusCode, context.Response.StatusCode);
            Assert.Equal(AllowedOrigin, context.Response.Headers.AccessControlAllowOrigin.ToString());
            Assert.Contains("Origin", context.Response.Headers.Vary.ToString(), StringComparison.OrdinalIgnoreCase);
            Assert.Contains(
                "Retry-After",
                context.Response.Headers.AccessControlExposeHeaders.ToString(),
                StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task ExceptionResponse_RetainsCorsHeadersForAllowedOrigin()
        {
            var context = await SendAsync(
                CreateSettings(),
                request => request.Request.Headers.Origin = AllowedOrigin,
                _ => throw new InvalidOperationException("Handled by the exception handler."),
                useExceptionHandler: true);

            Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);
            Assert.Equal(AllowedOrigin, context.Response.Headers.AccessControlAllowOrigin.ToString());
            Assert.Contains("Origin", context.Response.Headers.Vary.ToString(), StringComparison.OrdinalIgnoreCase);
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
