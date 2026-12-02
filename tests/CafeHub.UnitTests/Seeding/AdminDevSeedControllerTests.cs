using System.Reflection;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Seeding;
using CafeHub.Infrastructure;
using CafeHub.WebApi.Authorization;
using CafeHub.WebApi.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace CafeHub.UnitTests.Seeding
{
    public sealed class AdminDevSeedControllerTests
    {
        private const string TraceIdentifier = "trace-dev-seed";
        private const string ValidPassword = "Str0ng!DemoPassword";

        private static SeedOptions CreateOptions(
            bool enabled = true,
            bool allowInProduction = false)
        {
            return new SeedOptions
            {
                Enabled = enabled,
                AllowInProduction = allowInProduction,
                DemoPassword = ValidPassword,
                AllowedDatabaseHosts = new[] { "localhost" },
            };
        }

        private static IConfiguration CreateConfiguration(string? connectionString = "Host=localhost;Database=cafehub")
        {
            return new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [ConfigurationKeys.MasterConnectionString] = connectionString,
                })
                .Build();
        }

        private static AdminDevSeedController CreateController(
            SeedOptions options,
            SeedSummaryStore? summaries = null,
            IEnumerable<ISeedStep>? steps = null,
            string environmentName = "Development",
            string? connectionString = "Host=localhost;Database=cafehub")
        {
            summaries ??= new SeedSummaryStore();
            var runner = new SeedRunner(
                steps ?? Array.Empty<ISeedStep>(),
                Array.Empty<ISeedCafeStep>(),
                new FakeCafeSessionFactory(new FakeSeedSender(new FakeOnboardingStore())),
                new FakeProvisioningWaiter(),
                options,
                new SeedClock(),
                summaries,
                new SeedRunState(),
                NullLogger<SeedRunner>.Instance);

            return new AdminDevSeedController(
                runner,
                summaries,
                options,
                new FakeEnvironment(environmentName),
                CreateConfiguration(connectionString))
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext { TraceIdentifier = TraceIdentifier },
                },
            };
        }

        private static MethodInfo Action(string name)
        {
            return typeof(AdminDevSeedController).GetMethod(name, BindingFlags.Public | BindingFlags.Instance)
                ?? throw new InvalidOperationException($"The AdminDevSeedController.{name} action was not found.");
        }

        private static MethodInfo[] ActionMethods()
        {
            return typeof(AdminDevSeedController)
                .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(method =>
                    method.GetCustomAttribute<HttpGetAttribute>() is not null
                    || method.GetCustomAttribute<HttpPostAttribute>() is not null)
                .ToArray();
        }

        [Fact]
        public void AdminDevSeedController_IsAnApiControllerOnTheDocumentedRoute()
        {
            Assert.True(typeof(ControllerBase).IsAssignableFrom(typeof(AdminDevSeedController)));
            Assert.NotNull(typeof(AdminDevSeedController).GetCustomAttribute<ApiControllerAttribute>());
            var route = typeof(AdminDevSeedController).GetCustomAttribute<RouteAttribute>();
            Assert.NotNull(route);
            Assert.Equal("api/v1/admin/dev/seed", route!.Template);
        }

        [Fact]
        public void Actions_AreDeclaredOnTheDocumentedVerbsAndTemplates()
        {
            var run = Action(nameof(AdminDevSeedController.Run));
            Assert.NotNull(run.GetCustomAttribute<HttpPostAttribute>());

            var summary = Action(nameof(AdminDevSeedController.GetSummary));
            var summaryGet = summary.GetCustomAttribute<HttpGetAttribute>();
            Assert.NotNull(summaryGet);
            Assert.Equal("summary", summaryGet!.Template);
        }

        [Fact]
        public void EveryAction_RequiresTheSuperAdminPolicyAndNoActionIsAnonymous()
        {
            var actions = ActionMethods();

            Assert.Equal(2, actions.Length);
            foreach (var action in actions)
            {
                var authorize = action.GetCustomAttribute<AuthorizeAttribute>();
                Assert.NotNull(authorize);
                Assert.Equal(PlatformAuthorizationPolicies.SuperAdmin, authorize!.Policy);
                Assert.Null(action.GetCustomAttribute<AllowAnonymousAttribute>());
            }
        }

        [Fact]
        public async Task Run_WhenSeedingIsDisabled_ReturnsNotFound()
        {
            var controller = CreateController(CreateOptions(enabled: false));

            var result = await controller.Run(CancellationToken.None);

            Assert.IsType<NotFoundResult>(result.Result);
        }

        [Fact]
        public void GetSummary_WhenSeedingIsDisabled_ReturnsNotFound()
        {
            var controller = CreateController(CreateOptions(enabled: false));

            var result = controller.GetSummary();

            Assert.IsType<NotFoundResult>(result.Result);
        }

        [Fact]
        public void GetSummary_WithoutACompletedRun_ReturnsNotFound()
        {
            var controller = CreateController(CreateOptions());

            var result = controller.GetSummary();

            Assert.IsType<NotFoundResult>(result.Result);
        }

        [Fact]
        public async Task Run_ReturnsTheSummaryAndTheSummaryIsReadableAfterwards()
        {
            var step = new CreatedStep();
            var controller = CreateController(CreateOptions(), steps: new ISeedStep[] { step });

            var runResult = await controller.Run(CancellationToken.None);

            var ok = Assert.IsType<OkObjectResult>(runResult.Result);
            var response = Assert.IsType<SeedRunResponse>(ok.Value);
            var summary = response.Summary;
            Assert.Equal(ValidPassword, response.DemoPassword);
            Assert.Equal(SeedStepStatus.Created, Assert.Single(summary.Steps).Status);

            var summaryResult = controller.GetSummary();

            var summaryOk = Assert.IsType<OkObjectResult>(summaryResult.Result);
            Assert.Same(summary, summaryOk.Value);
        }

        [Fact]
        public async Task Run_InProduction_MapsTheConflictProblemDetails()
        {
            var controller = CreateController(
                CreateOptions(),
                environmentName: SeedConfigurationKeys.ProductionEnvironmentName);

            var result = await controller.Run(CancellationToken.None);

            var objectResult = Assert.IsType<ObjectResult>(result.Result);
            Assert.Equal(StatusCodes.Status409Conflict, objectResult.StatusCode);
            var problemDetails = Assert.IsType<ProblemDetails>(objectResult.Value);
            Assert.Equal(SeedErrors.ProductionNotAllowedCode, problemDetails.Extensions["code"]);
            Assert.Equal(TraceIdentifier, problemDetails.Extensions["traceId"]);
        }

        [Fact]
        public async Task Run_InProductionWithTheOverride_MapsTheConflictProblemDetailsWhenTheHostIsNotAllowed()
        {
            var controller = CreateController(
                CreateOptions(allowInProduction: true),
                environmentName: SeedConfigurationKeys.ProductionEnvironmentName,
                connectionString: "Host=db.production.example;Database=cafehub");

            var result = await controller.Run(CancellationToken.None);

            var objectResult = Assert.IsType<ObjectResult>(result.Result);
            Assert.Equal(StatusCodes.Status409Conflict, objectResult.StatusCode);
            var problemDetails = Assert.IsType<ProblemDetails>(objectResult.Value);
            Assert.Equal(SeedErrors.DatabaseHostNotAllowedCode, problemDetails.Extensions["code"]);
        }

        [Fact]
        public async Task Run_InProductionWithTheOverrideAndAnAllowedHost_Succeeds()
        {
            var controller = CreateController(
                CreateOptions(allowInProduction: true),
                environmentName: SeedConfigurationKeys.ProductionEnvironmentName);

            var result = await controller.Run(CancellationToken.None);

            Assert.IsType<OkObjectResult>(result.Result);
        }

        [Fact]
        public async Task Run_WithAnUnlistedHost_MapsTheConflictProblemDetailsWithoutTheHost()
        {
            const string Host = "db.production.example";
            var controller = CreateController(
                CreateOptions(),
                connectionString: $"Host={Host};Database=cafehub");

            var result = await controller.Run(CancellationToken.None);

            var objectResult = Assert.IsType<ObjectResult>(result.Result);
            Assert.Equal(StatusCodes.Status409Conflict, objectResult.StatusCode);
            var problemDetails = Assert.IsType<ProblemDetails>(objectResult.Value);
            Assert.Equal(SeedErrors.DatabaseHostNotAllowedCode, problemDetails.Extensions["code"]);
            Assert.DoesNotContain(Host, problemDetails.Detail, StringComparison.OrdinalIgnoreCase);
        }

        private sealed class CreatedStep : ISeedStep
        {
            public string Name => "created";

            public Task<Result<SeedStepOutcome>> ExecuteAsync(CancellationToken cancellationToken)
            {
                return Task.FromResult(Result.Success(SeedStepOutcome.Created()));
            }
        }

        private sealed class FakeEnvironment(string environmentName) : IHostEnvironment
        {
            public string EnvironmentName { get; set; } = environmentName;

            public string ApplicationName { get; set; } = "CafeHub.UnitTests";

            public string ContentRootPath { get; set; } = Directory.GetCurrentDirectory();

            public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        }
    }
}
