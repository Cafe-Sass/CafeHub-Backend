using System.Text.Json;
using CafeHub.WebApi;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CafeHub.UnitTests.Serialization
{
    public sealed class ApiEnumContractGuardTests
    {
        [Fact]
        public void ControllerReachableEnums_WriteMemberNameStringsAndReadMemberNamesBack()
        {
            using var provider = CreateServices();
            var options = provider
                .GetRequiredService<IOptions<JsonOptions>>()
                .Value.JsonSerializerOptions;
            var enumTypes = ApiEnumContractReflection.CollectReachableEnums();

            Assert.NotEmpty(enumTypes);
            foreach (var enumType in enumTypes)
            {
                var names = Enum.GetNames(enumType);
                Assert.NotEmpty(names);
                foreach (var name in names)
                {
                    var value = Enum.Parse(enumType, name);
                    var json = JsonSerializer.Serialize(value, enumType, options);

                    Assert.Equal($"\"{name}\"", json);
                    var roundTripped = JsonSerializer.Deserialize(json, enumType, options);
                    Assert.Equal(value, roundTripped);
                }

                Assert.Throws<JsonException>(() =>
                    JsonSerializer.Deserialize("0", enumType, options));
            }
        }

        private static ServiceProvider CreateServices()
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddControllers().AddApiSerialization();
            return services.BuildServiceProvider();
        }
    }
}
