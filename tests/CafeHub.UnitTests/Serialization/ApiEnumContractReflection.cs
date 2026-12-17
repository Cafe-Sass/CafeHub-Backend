using System.Reflection;
using CafeHub.WebApi.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace CafeHub.UnitTests.Serialization
{
    internal static class ApiEnumContractReflection
    {
        public static IReadOnlyList<Type> CollectReachableEnums()
        {
            var controllerTypes = typeof(TenantOrdersController).Assembly
                .GetTypes()
                .Where(type => type.IsClass
                    && !type.IsAbstract
                    && typeof(ControllerBase).IsAssignableFrom(type));
            var enums = new HashSet<Type>();
            var visited = new HashSet<Type>();

            foreach (var controller in controllerTypes)
            {
                var actions = controller.GetMethods(
                    BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                foreach (var action in actions)
                {
                    if (action.IsSpecialName
                        || action.IsDefined(typeof(NonActionAttribute), inherit: true))
                    {
                        continue;
                    }

                    foreach (var parameter in action.GetParameters())
                    {
                        Visit(parameter.ParameterType, enums, visited);
                    }

                    Visit(action.ReturnType, enums, visited);
                }
            }

            return enums
                .OrderBy(type => type.FullName, StringComparer.Ordinal)
                .ToList();
        }

        private static void Visit(Type? type, HashSet<Type> enums, HashSet<Type> visited)
        {
            if (type is null || type.IsGenericParameter || type.IsPointer)
            {
                return;
            }

            if (type.HasElementType)
            {
                Visit(type.GetElementType(), enums, visited);
                return;
            }

            var underlying = Nullable.GetUnderlyingType(type);
            if (underlying is not null)
            {
                Visit(underlying, enums, visited);
                return;
            }

            if (type.IsEnum)
            {
                enums.Add(type);
                return;
            }

            if (type.IsGenericType)
            {
                foreach (var argument in type.GetGenericArguments())
                {
                    Visit(argument, enums, visited);
                }
            }

            if (!IsApplicationType(type) || !visited.Add(type))
            {
                return;
            }

            const BindingFlags members = BindingFlags.Public | BindingFlags.Instance;
            foreach (var property in type.GetProperties(members))
            {
                if (property.GetIndexParameters().Length == 0)
                {
                    Visit(property.PropertyType, enums, visited);
                }
            }

            foreach (var field in type.GetFields(members))
            {
                Visit(field.FieldType, enums, visited);
            }

            Visit(type.BaseType, enums, visited);
        }

        private static bool IsApplicationType(Type type) =>
            type.Assembly.GetName().Name is "CafeHub.Application" or "CafeHub.Domain" or "CafeHub.WebApi";
    }
}
