using CafeHub.Application.Abstractions.Behaviors;
using CafeHub.Application.Abstractions.Persistence;
using CafeHub.Application.Database;
using CafeHub.Application.Discovery;
using CafeHub.Application.Insights;
using CafeHub.Application.Inventory.Alerts;
using CafeHub.Application.Notifications;
using CafeHub.Application.Orders;
using CafeHub.Application.Orders.Contracts;
using CafeHub.Application.Pagination;
using CafeHub.Application.PushNotifications;
using CafeHub.Application.PushNotifications.Contracts;
using CafeHub.Application.Seeding;
using CafeHub.Application.Subscriptions;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace CafeHub.Application
{
    public static class DependencyInjection
    {
        public static IServiceCollection AddApplication(this IServiceCollection services, IConfiguration? configuration = null)
        {
            services.AddSingleton(PaginationOptionsBinder.Bind(configuration));
            services.AddSingleton(OrdersOptionsBinder.Bind(configuration));
            services.AddSingleton(WebPushOptionsBinder.Bind(configuration));
            services.AddSingleton(SubscriptionOptionsBinder.Bind(configuration));
            services.AddSingleton(SeedOptionsBinder.Bind(configuration));
            services.AddSingleton(MasterMigrationOptionsBinder.Bind(configuration));
            services.AddScoped<IMasterMigrationApplier, MasterMigrationApplier>();
            services.AddSingleton<SeedSummaryStore>();
            services.AddScoped<SeedRunState>();
            services.AddSingleton<SeedTenantSession>();
            services.AddScoped<SeedRunner>();
            services.AddScoped<SeedTenantSchemaGuard>();
            services.AddScoped<ISeedScopeFactory, SeedScopeFactory>();
            services.AddScoped<ISeedCafeSessionFactory, SeedCafeSessionFactory>();
            services.AddScoped<ISeedProvisioningWaiter, SeedProvisioningWaiter>();
            services.AddScoped<ISeedStep, SeedPlansStep>();
            services.AddScoped<ISeedStep, SeedOnboardingRequestsStep>();
            services.AddScoped<ISeedCafeStep, SeedCafeFoundationStep>();
            services.AddScoped<ISeedCafeStep, SeedStationsAndTablesStep>();
            services.AddScoped<ISeedCafeStep, SeedCafeSettingsStep>();
            services.AddScoped<ISeedCafeStep, SeedMenuStep>();
            services.AddScoped<ISeedCafeStep, SeedInventoryStep>();
            services.AddScoped<ISeedCafeStep, SeedBannersStep>();
            services.AddScoped<ISeedCafeStep, SeedOrdersHistoryStep>();
            services.AddScoped<ISeedCafeStep, SeedOperationsHistoryStep>();
            services.AddScoped<InventoryAlertNotifier>();
            services.AddScoped<INotificationDispatcher, NotificationDispatcher>();
            services.AddScoped<NotificationRetryRunner>();
            services.AddScoped<BusinessInsightGenerator>();
            services.AddScoped<ProductDiscoveryGenerator>();
            services.AddScoped<IOrderChangeQueue, OrderChangeQueue>();
            services.AddScoped<IOrderPushQueue, OrderPushQueue>();
            services.AddScoped<CafeHub.Application.Insights.Contracts.IInsightChangeQueue, Insights.InsightChangeQueue>();
            services.AddSingleton<IOrderPushDispatcher, OrderPushDispatcher>();

            var applicationAssembly = typeof(DependencyInjection).Assembly;

            services.AddMediatR(configuration =>
            {
                configuration.RegisterServicesFromAssembly(applicationAssembly);
                AddPipelineBehaviors(services, configuration);
            });
            services.AddValidatorsFromAssembly(
                applicationAssembly,
                filter: result => result.ValidatorType != typeof(SortRequestValidator),
                includeInternalTypes: true);

            return services;
        }

        /// <summary>
        /// Registers every request pipeline behavior in the fixed order: Logging, then Validation, then Transaction, then the handler.
        /// In containers without logging infrastructure, the logger falls back to a no-op implementation so requests still dispatch.
        /// </summary>
        private static void AddPipelineBehaviors(IServiceCollection services, MediatRServiceConfiguration configuration)
        {
            services.TryAddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
            services.TryAddScoped<IMasterUnitOfWork, MissingMasterUnitOfWork>();
            services.TryAddScoped<ITenantUnitOfWork, MissingTenantUnitOfWork>();
            configuration.AddOpenBehavior(typeof(LoggingBehavior<,>));
            configuration.AddOpenBehavior(typeof(ValidationBehavior<,>));
            configuration.AddOpenBehavior(typeof(MasterTransactionBehavior<,>));
            configuration.AddOpenBehavior(typeof(TenantTransactionBehavior<,>));
        }
    }
}
