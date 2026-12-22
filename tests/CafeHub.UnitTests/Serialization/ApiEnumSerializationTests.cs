using System.Text;
using System.Text.Json;
using CafeHub.Application.Menu.DTOs;
using CafeHub.Application.Notifications;
using CafeHub.Application.Notifications.Queries;
using CafeHub.Application.Onboarding;
using CafeHub.Application.Onboarding.DTOs;
using CafeHub.Application.Onboarding.PaymentGateway;
using CafeHub.Application.Provisioning;
using CafeHub.Application.Seeding;
using CafeHub.Application.Wifi.DTOs;
using CafeHub.Domain.Notifications;
using CafeHub.Domain.Onboarding;
using CafeHub.Domain.Subscriptions;
using CafeHub.Domain.Tenants;
using CafeHub.WebApi;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace CafeHub.UnitTests.Serialization
{
    public sealed class ApiEnumSerializationTests
    {
        [Fact]
        public void OwnerRegistrationResponse_State_UsesMemberNameStrings()
        {
            var options = CreateControllerJsonOptions();
            var response = new OwnerRegistrationResponse(
                Guid.NewGuid(),
                Guid.NewGuid(),
                OnboardingRequestStatus.PaidAwaitingReview,
                false);

            var json = JsonSerializer.Serialize(response, options);

            using (var document = JsonDocument.Parse(json))
            {
                Assert.Equal("PaidAwaitingReview", document.RootElement.GetProperty("state").GetString());
            }

            Assert.Equal(response, JsonSerializer.Deserialize<OwnerRegistrationResponse>(json, options));
            AssertStrictEnumProperty(
                json,
                "\"state\":\"PaidAwaitingReview\"",
                "\"state\":2",
                "\"state\":\"Unknown\"",
                value => JsonSerializer.Deserialize<OwnerRegistrationResponse>(value, options));
        }

        [Fact]
        public void PaymentOutcomeResponse_StateAndPaymentStatus_UseMemberNameStrings()
        {
            var options = CreateControllerJsonOptions();
            var response = new PaymentOutcomeResponse(
                Guid.NewGuid(),
                OnboardingRequestStatus.PaidAwaitingReview,
                PlatformPaymentTransactionStatus.Succeeded);

            var json = JsonSerializer.Serialize(response, options);

            using (var document = JsonDocument.Parse(json))
            {
                Assert.Equal("PaidAwaitingReview", document.RootElement.GetProperty("state").GetString());
                Assert.Equal("Succeeded", document.RootElement.GetProperty("paymentStatus").GetString());
            }

            Assert.Equal(response, JsonSerializer.Deserialize<PaymentOutcomeResponse>(json, options));
            AssertStrictEnumProperty(
                json,
                "\"state\":\"PaidAwaitingReview\"",
                "\"state\":2",
                "\"state\":\"Unknown\"",
                value => JsonSerializer.Deserialize<PaymentOutcomeResponse>(value, options));
            AssertStrictEnumProperty(
                json,
                "\"paymentStatus\":\"Succeeded\"",
                "\"paymentStatus\":1",
                "\"paymentStatus\":\"Unknown\"",
                value => JsonSerializer.Deserialize<PaymentOutcomeResponse>(value, options));
        }

        [Fact]
        public void WifiSettingsResponse_Policy_UsesMemberNameStrings()
        {
            var options = CreateControllerJsonOptions();
            var response = new WifiSettingsResponse(WifiPolicy.Paid, "token", []);

            var json = JsonSerializer.Serialize(response, options);

            using (var document = JsonDocument.Parse(json))
            {
                Assert.Equal("Paid", document.RootElement.GetProperty("policy").GetString());
            }

            Assert.Equal(response.Policy, JsonSerializer.Deserialize<WifiSettingsResponse>(json, options)!.Policy);
            AssertStrictEnumProperty(
                json,
                "\"policy\":\"Paid\"",
                "\"policy\":1",
                "\"policy\":\"Unknown\"",
                value => JsonSerializer.Deserialize<WifiSettingsResponse>(value, options));
        }

        [Fact]
        public void NotificationAttemptListItem_State_UsesMemberNameStrings()
        {
            var options = CreateControllerJsonOptions();
            var response = new NotificationAttemptListItem(
                Guid.NewGuid(),
                "TenantReady",
                Guid.NewGuid(),
                "TenantReady:subject",
                NotificationAttemptState.Abandoned,
                3,
                "Notifications.SendFailed",
                null,
                null,
                DateTimeOffset.UnixEpoch,
                DateTimeOffset.UnixEpoch);

            var json = JsonSerializer.Serialize(response, options);

            using (var document = JsonDocument.Parse(json))
            {
                Assert.Equal("Abandoned", document.RootElement.GetProperty("state").GetString());
            }

            Assert.Equal(response, JsonSerializer.Deserialize<NotificationAttemptListItem>(json, options));
            AssertStrictEnumProperty(
                json,
                "\"state\":\"Abandoned\"",
                "\"state\":3",
                "\"state\":\"Unknown\"",
                value => JsonSerializer.Deserialize<NotificationAttemptListItem>(value, options));
        }

        [Fact]
        public void SeedStepReport_Status_UsesMemberNameStrings()
        {
            var options = CreateControllerJsonOptions();
            var response = new SeedStepReport("foundation", SeedStepStatus.Skipped, "Already seeded.");

            var json = JsonSerializer.Serialize(response, options);

            using (var document = JsonDocument.Parse(json))
            {
                Assert.Equal("Skipped", document.RootElement.GetProperty("status").GetString());
            }

            Assert.Equal(response, JsonSerializer.Deserialize<SeedStepReport>(json, options));
            AssertStrictEnumProperty(
                json,
                "\"status\":\"Skipped\"",
                "\"status\":2",
                "\"status\":\"Unknown\"",
                value => JsonSerializer.Deserialize<SeedStepReport>(value, options));
        }

        [Fact]
        public void ProductRoutingState_OutputAndInputRemainUnchanged()
        {
            var options = CreateControllerJsonOptions();
            var response = new ProductStationAssignmentResponse(
                Guid.NewGuid(),
                Guid.NewGuid(),
                null,
                ProductRoutingState.StationInactive,
                "token");

            var json = JsonSerializer.Serialize(response, options);

            using (var document = JsonDocument.Parse(json))
            {
                Assert.Equal("StationInactive", document.RootElement.GetProperty("routingState").GetString());
            }

            Assert.Equal(
                ProductRoutingState.StationInactive,
                JsonSerializer.Deserialize<ProductStationAssignmentResponse>(json, options)!.RoutingState);
            Assert.Throws<JsonException>(() =>
                JsonSerializer.Deserialize<ProductRoutingState>("2", options));
            Assert.Throws<JsonException>(() =>
                JsonSerializer.Deserialize<ProductRoutingState>("\"2\"", options));
            Assert.Throws<JsonException>(() =>
                JsonSerializer.Deserialize<ProductRoutingState>("\"Unknown\"", options));
        }

        [Fact]
        public void OnboardingStatusResponse_KeepsPublicStatusVocabulary()
        {
            var options = CreateControllerJsonOptions();
            var response = new OnboardingStatusResponse(OnboardingStatusValues.AwaitingReview);

            var json = JsonSerializer.Serialize(response, options);

            Assert.Equal("{\"status\":\"awaiting_review\"}", json);
            Assert.Equal(
                response,
                JsonSerializer.Deserialize<OnboardingStatusResponse>(json, options));
        }

        [Fact]
        public void MinimalApiJsonOptions_UseStrictStringEnumConverter()
        {
            using var provider = CreateServices();
            var options = provider
                .GetRequiredService<IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>>()
                .Value.SerializerOptions;

            Assert.Equal("\"Paid\"", JsonSerializer.Serialize(WifiPolicy.Paid, options));
            Assert.Equal(WifiPolicy.Paid, JsonSerializer.Deserialize<WifiPolicy>("\"Paid\"", options));
            Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<WifiPolicy>("1", options));
            Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<WifiPolicy>("\"Unknown\"", options));
        }

        [Fact]
        public async Task QueryScalarEnum_RejectsIntegersWithValidationProblem()
        {
            await using var app = CreateApp();
            var pipeline = ((IApplicationBuilder)app).Build();

            var rejected = await SendGetAsync(app, pipeline, "/api/test/enums/scalar?stage=0");
            AssertValidationProblem(rejected);

            var accepted = await SendGetAsync(app, pipeline, "/api/test/enums/scalar?stage=Latest");
            Assert.Equal(StatusCodes.Status200OK, accepted.StatusCode);
            Assert.Equal("\"Latest\"", accepted.Body);
        }

        [Fact]
        public async Task QueryObjectEnum_RejectsIntegersWithValidationProblem()
        {
            await using var app = CreateApp();
            var pipeline = ((IApplicationBuilder)app).Build();

            var rejected = await SendGetAsync(app, pipeline, "/api/test/enums/query?state=0");
            AssertValidationProblem(rejected);

            var accepted = await SendGetAsync(app, pipeline, "/api/test/enums/query?state=Pending");
            Assert.Equal(StatusCodes.Status200OK, accepted.StatusCode);
            Assert.Equal("\"Pending\"", accepted.Body);
        }

        private static void AssertStrictEnumProperty(
            string validJson,
            string nameProperty,
            string numericProperty,
            string unknownProperty,
            Func<string, object?> deserialize)
        {
            Assert.Contains(nameProperty, validJson, StringComparison.Ordinal);
            Assert.NotNull(deserialize(validJson));
            Assert.Throws<JsonException>(() =>
                deserialize(validJson.Replace(nameProperty, numericProperty, StringComparison.Ordinal)));
            Assert.Throws<JsonException>(() =>
                deserialize(validJson.Replace(nameProperty, unknownProperty, StringComparison.Ordinal)));
        }

        private static void AssertValidationProblem(Response response)
        {
            Assert.Equal(StatusCodes.Status400BadRequest, response.StatusCode);
            Assert.StartsWith("application/problem+json", response.ContentType, StringComparison.Ordinal);
            using var problem = JsonDocument.Parse(response.Body);
            Assert.Equal(StatusCodes.Status400BadRequest, problem.RootElement.GetProperty("status").GetInt32());
            Assert.NotEmpty(problem.RootElement.GetProperty("errors").EnumerateObject());
        }

        private static WebApplication CreateApp()
        {
            var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions
            {
                EnvironmentName = Environments.Development,
            });
            builder.Services.AddLogging();
            builder.Services.AddSingleton<IServer, NoNetworkServer>();
            builder.Services.AddControllers()
                .AddApplicationPart(typeof(StrictEnumProbeController).Assembly)
                .AddApiSerialization();
            builder.Services.AddProblemDetails();

            var app = builder.Build();
            app.UseRouting();
            app.MapControllers();
            ((IApplicationBuilder)app).UseEndpoints(_ => { });
            return app;
        }

        private static async Task<Response> SendGetAsync(
            WebApplication app,
            RequestDelegate pipeline,
            string path)
        {
            using var scope = app.Services.CreateScope();
            var context = new DefaultHttpContext
            {
                TraceIdentifier = "trace-enum-test",
                RequestServices = scope.ServiceProvider,
            };
            context.Request.Method = HttpMethods.Get;
            context.Request.Scheme = "https";
            var queryIndex = path.IndexOf('?', StringComparison.Ordinal);
            context.Request.Path = queryIndex < 0 ? path : path[..queryIndex];
            context.Request.QueryString = queryIndex < 0 ? QueryString.Empty : new QueryString(path[queryIndex..]);
            context.Response.Body = new MemoryStream();

            await pipeline(context);

            context.Response.Body.Position = 0;
            using var reader = new StreamReader(context.Response.Body, Encoding.UTF8, leaveOpen: true);
            return new Response(
                context.Response.StatusCode,
                context.Response.ContentType,
                await reader.ReadToEndAsync());
        }

        private static JsonSerializerOptions CreateControllerJsonOptions()
        {
            using var provider = CreateServices();
            return provider.GetRequiredService<IOptions<JsonOptions>>().Value.JsonSerializerOptions;
        }

        private static ServiceProvider CreateServices()
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddControllers().AddApiSerialization();
            return services.BuildServiceProvider();
        }

        private sealed record Response(int StatusCode, string? ContentType, string Body);

        private sealed class NoNetworkServer : IServer
        {
            public IFeatureCollection Features { get; } = new FeatureCollection();

            public Task StartAsync<TContext>(
                IHttpApplication<TContext> application,
                CancellationToken cancellationToken)
                where TContext : notnull => throw new NotSupportedException();

            public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

            public void Dispose()
            {
            }
        }
    }

    [ApiController]
    [Route("api/test/enums")]
    public sealed class StrictEnumProbeController : ControllerBase
    {
        [HttpGet("scalar")]
        public ActionResult<TenantMigrationStage> Scalar(
            [FromQuery] TenantMigrationStage stage = TenantMigrationStage.Routine)
        {
            return stage;
        }

        [HttpGet("query")]
        public ActionResult<NotificationAttemptState?> Query(
            [FromQuery] ListNotificationAttemptsQuery query)
        {
            return query.State;
        }
    }
}
