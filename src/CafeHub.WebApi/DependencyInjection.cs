using System.Text.Json;
using System.Text.Json.Serialization;
using CafeHub.Application.Abstractions.Correlation;
using CafeHub.Application.Identity;
using CafeHub.Application.Orders.Contracts;
using CafeHub.Domain.Identity;
using CafeHub.Infrastructure.Authentication;
using CafeHub.WebApi.Authentication;
using CafeHub.WebApi.Authorization;
using CafeHub.WebApi.Correlation;
using CafeHub.WebApi.Database;
using CafeHub.WebApi.Documentation;
using CafeHub.WebApi.Hubs;
using CafeHub.WebApi.RateLimiting;
using CafeHub.WebApi.Seeding;
using CafeHub.WebApi.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Swashbuckle.AspNetCore.SwaggerUI;

namespace CafeHub.WebApi
{
    public static class DependencyInjection
    {
        public static IServiceCollection AddMasterMigrationStartup(this IServiceCollection services)
        {
            if (services is null)
            {
                throw new ArgumentNullException(nameof(services));
            }

            services.AddHostedService<MasterMigrationStartupHostedService>();

            return services;
        }

        public static IMvcBuilder AddApiSerialization(this IMvcBuilder builder)
        {
            if (builder is null)
            {
                throw new ArgumentNullException(nameof(builder));
            }

            var enumConverter = new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false);
            builder.Services.Configure<MvcOptions>(options =>
                options.ModelBinderProviders.Insert(0, new StrictEnumModelBinderProvider()));
            builder.Services.ConfigureHttpJsonOptions(options =>
                options.SerializerOptions.Converters.Add(enumConverter));

            return builder.AddJsonOptions(options =>
                options.JsonSerializerOptions.Converters.Add(enumConverter));
        }

        public static IServiceCollection AddCorrelationId(this IServiceCollection services)
        {
            if (services is null)
            {
                throw new ArgumentNullException(nameof(services));
            }

            services.AddHttpContextAccessor();
            services.AddSingleton<ICorrelationIdAccessor, HttpContextCorrelationIdAccessor>();
            services.AddSingleton<ICorrelationIdGenerator, GuidCorrelationIdGenerator>();

            return services;
        }

        public static IServiceCollection AddAuthRateLimiting(this IServiceCollection services, IConfiguration configuration)
        {
            if (services is null)
            {
                throw new ArgumentNullException(nameof(services));
            }

            if (configuration is null)
            {
                throw new ArgumentNullException(nameof(configuration));
            }

            var options = AuthRateLimitOptionsBinder.Bind(configuration);
            services.AddSingleton(options);
            services.AddSingleton<OnboardingRegistrationRateLimiter>();
            services.AddRateLimiter(rateLimiterOptions =>
            {
                rateLimiterOptions.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                rateLimiterOptions.OnRejected = AuthRateLimitRejectionWriter.WriteAsync;
                rateLimiterOptions.AddPolicy(
                    AuthRateLimiting.PolicyName,
                    httpContext => AuthRateLimitPolicy.CreatePartition(httpContext, options));
            });

            return services;
        }

        public static IServiceCollection AddConnectorRateLimiting(this IServiceCollection services)
        {
            if (services is null)
            {
                throw new ArgumentNullException(nameof(services));
            }

            services.AddSingleton<ConnectorRateLimiter>();
            services.AddScoped<ConnectorKeyAuthorizationFilter>();
            services.AddScoped<AttendanceDeviceKeyAuthorizationFilter>();
            services.AddSingleton<AiRateLimiter>();
            services.AddScoped<AiServiceKeyAuthorizationFilter>();

            return services;
        }

        public static IServiceCollection AddGlobalRateLimiting(this IServiceCollection services, IConfiguration configuration)
        {
            if (services is null)
            {
                throw new ArgumentNullException(nameof(services));
            }

            if (configuration is null)
            {
                throw new ArgumentNullException(nameof(configuration));
            }

            var options = GlobalRateLimitOptionsBinder.Bind(configuration);
            services.AddSingleton(options);
            services.AddRateLimiter(rateLimiterOptions =>
            {
                rateLimiterOptions.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                rateLimiterOptions.AddPolicy(
                    GlobalRateLimiting.PolicyName,
                    httpContext => GlobalRateLimitPolicy.CreatePartition(httpContext, options));
                rateLimiterOptions.AddPolicy(
                    DiscoveryRateLimiting.PolicyName,
                    httpContext => DiscoveryRateLimiting.CreatePartition(httpContext, options));
                rateLimiterOptions.OnRejected = RateLimitRejectionDispatcher.WriteAsync;
            });

            return services;
        }

        public static IServiceCollection AddSuperAdminSeeding(this IServiceCollection services)
        {
            if (services is null)
            {
                throw new ArgumentNullException(nameof(services));
            }

            services.AddHostedService<SuperAdminSeedingHostedService>();

            return services;
        }

        public static IServiceCollection AddPlatformAuthentication(this IServiceCollection services)
        {
            if (services is null)
            {
                throw new ArgumentNullException(nameof(services));
            }

            services
                .AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
                })
                .AddJwtBearer();

            services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
                .Configure<JwtOptions>((jwtBearerOptions, jwtOptions) =>
                {
                    jwtBearerOptions.MapInboundClaims = false;
                    jwtBearerOptions.TokenValidationParameters = PlatformTokenValidationParameters.Create(jwtOptions);
                    jwtBearerOptions.Events = new ProblemDetailsJwtBearerEvents();
                });

            return services;
        }

        public static IServiceCollection AddTenantAuthentication(this IServiceCollection services)
        {
            if (services is null)
            {
                throw new ArgumentNullException(nameof(services));
            }

            services.AddAuthentication()
                .AddJwtBearer(TenantAuthenticationSchemes.Bearer);

            services.AddOptions<JwtBearerOptions>(TenantAuthenticationSchemes.Bearer)
                .Configure<JwtOptions, TenantJwtOptions>((jwtBearerOptions, jwtOptions, tenantJwtOptions) =>
                {
                    jwtBearerOptions.MapInboundClaims = false;
                    jwtBearerOptions.TokenValidationParameters = TenantTokenValidationParameters.Create(jwtOptions, tenantJwtOptions);
                    jwtBearerOptions.Events = new TenantJwtBearerEvents();
                });

            return services;
        }

        public static IServiceCollection AddPlatformAuthorization(this IServiceCollection services)
        {
            if (services is null)
            {
                throw new ArgumentNullException(nameof(services));
            }

            services.AddAuthorizationBuilder()
                .AddPolicy(PlatformAuthorizationPolicies.PlatformAdmin, policy =>
                {
                    policy.RequireAuthenticatedUser();
                    policy.RequireRole(PlatformAdminRoles.SuperAdmin);
                })
                .AddPolicy(PlatformAuthorizationPolicies.SuperAdmin, policy =>
                {
                    policy.RequireRole(PlatformAdminRoles.SuperAdmin);
                });

            services.AddHttpContextAccessor();
            services.AddScoped<ICurrentUser, HttpContextCurrentUser>();

            return services;
        }

        public static IServiceCollection AddTenantAuthorization(this IServiceCollection services)
        {
            if (services is null)
            {
                throw new ArgumentNullException(nameof(services));
            }

            var authorization = services.AddAuthorizationBuilder();
            authorization
                .AddPolicy(TenantPolicies.TenantUser, policy =>
                {
                    policy.AddAuthenticationSchemes(TenantAuthenticationSchemes.Bearer);
                    policy.RequireAuthenticatedUser();
                    policy.AddRequirements(new TenantBoundRequirement());
                })
                .AddPolicy(TenantPolicies.TenantOwner, policy =>
                {
                    policy.AddAuthenticationSchemes(TenantAuthenticationSchemes.Bearer);
                    policy.RequireAuthenticatedUser();
                    policy.AddRequirements(new TenantBoundRequirement());
                    policy.RequireAssertion(context => context.Resource is HttpContext httpContext
                        && httpContext.Items[typeof(TenantAccountAccess)] is TenantAccountAccess { IsStaff: false });
                })
                .AddPolicy(TenantPolicies.WifiIssuedRead, policy =>
                {
                    policy.AddAuthenticationSchemes(TenantAuthenticationSchemes.Bearer);
                    policy.RequireAuthenticatedUser();
                    policy.AddRequirements(
                        new TenantBoundRequirement(),
                        new TenantAnyPermissionRequirement(
                            [TenantPermissions.CafeWifiManage, TenantPermissions.WifiManage, TenantPermissions.WifiLookup]));
                });

            foreach (var permission in TenantPermissions.All)
            {
                authorization.AddPolicy(permission, policy =>
                {
                    policy.AddAuthenticationSchemes(TenantAuthenticationSchemes.Bearer);
                    policy.RequireAuthenticatedUser();
                    policy.AddRequirements(new TenantBoundRequirement(), new TenantPermissionRequirement(permission, TenantPermissions.ScopeOf(permission)));
                });
            }

            services.AddHttpContextAccessor();
            services.AddScoped<HttpContextCurrentTenantUser>();
            services.AddScoped<ICurrentTenantUser, SeedAwareCurrentTenantUser>();
            services.AddScoped<IAuthorizationHandler, TenantBoundAuthorizationHandler>();
            services.AddScoped<IAuthorizationHandler, TenantPermissionAuthorizationHandler>();
            services.AddScoped<IAuthorizationHandler, TenantAnyPermissionAuthorizationHandler>();

            return services;
        }

        public static IApplicationBuilder UseCorrelationId(this IApplicationBuilder applicationBuilder)
        {
            if (applicationBuilder is null)
            {
                throw new ArgumentNullException(nameof(applicationBuilder));
            }

            return applicationBuilder.UseMiddleware<CorrelationIdMiddleware>();
        }

        public static IServiceCollection AddOrderHub(this IServiceCollection services)
        {
            if (services is null)
            {
                throw new ArgumentNullException(nameof(services));
            }

            services.AddSignalR().AddJsonProtocol(options =>
                options.PayloadSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase);
            services.AddScoped<IOrderChangePublisher, SignalROrderChangePublisher>();

            return services;
        }

        public static IServiceCollection AddInsightsHub(this IServiceCollection services)
        {
            if (services is null)
            {
                throw new ArgumentNullException(nameof(services));
            }

            services.AddScoped<
                CafeHub.Application.Insights.Contracts.IInsightChangePublisher,
                SignalRInsightChangePublisher>();

            return services;
        }

        public static IServiceCollection AddApiDocumentation(this IServiceCollection services)
        {
            if (services is null)
            {
                throw new ArgumentNullException(nameof(services));
            }

            services.AddSingleton<OpenApiExposurePolicy>();
            var bearerSecurityTransformer = new BearerSecurityTransformer();
            var guestDisplayNameTransformer = new GuestDisplayNameRequestTransformer();
            services.AddOpenApi(options =>
            {
                options.AddDocumentTransformer(new ProblemDetailsDocumentTransformer());
                options.AddDocumentTransformer(bearerSecurityTransformer);
                options.AddSchemaTransformer(new ProductItemIdSchemaTransformer());
                options.AddSchemaTransformer(new CloseBillRequestSchemaTransformer());
                options.AddSchemaTransformer(new SetBranchWifiNetworkRequestSchemaTransformer());
                options.AddSchemaTransformer(new SetBranchProductAvailabilityRequestSchemaTransformer());
                options.AddSchemaTransformer(guestDisplayNameTransformer);
                options.AddSchemaTransformer(new EnumSchemaTransformer());
                options.AddSchemaTransformer(new OnboardingStatusSchemaTransformer());
                options.AddOperationTransformer(bearerSecurityTransformer);
                options.AddOperationTransformer(guestDisplayNameTransformer);
                options.AddOperationTransformer(new RequiredQueryParameterTransformer());
                options.AddOperationTransformer(new RequiredIdempotencyKeyHeaderTransformer());
                options.AddOperationTransformer(new UploadLimitsOperationTransformer());
            });
            services.AddOpenApi(AiOpenApiDocumentTransformer.DocumentName, options =>
            {
                options.AddDocumentTransformer(new AiOpenApiDocumentTransformer());
                options.AddOperationTransformer(new AiOpenApiOperationTransformer());
            });

            return services;
        }

        public static void MapApiDocumentation(this IEndpointRouteBuilder endpointRouteBuilder)
        {
            if (endpointRouteBuilder is null)
            {
                throw new ArgumentNullException(nameof(endpointRouteBuilder));
            }

            var exposurePolicy = endpointRouteBuilder.ServiceProvider.GetRequiredService<OpenApiExposurePolicy>();
            if (exposurePolicy.IsExposed())
            {
                endpointRouteBuilder.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
                endpointRouteBuilder.MapOpenApi();
                endpointRouteBuilder.MapSwaggerUI(
                    "swagger",
                    options => options.SwaggerEndpoint("/openapi/v1.json", "CafeHub API v1"));
            }
        }
    }
}
