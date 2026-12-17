using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CafeHub.WebApi.Serialization
{
    internal sealed class StrictEnumModelBinderProvider : IModelBinderProvider
    {
        public IModelBinder? GetBinder(ModelBinderProviderContext context)
        {
            ArgumentNullException.ThrowIfNull(context);

            var modelType = Nullable.GetUnderlyingType(context.Metadata.ModelType)
                ?? context.Metadata.ModelType;
            return modelType.IsEnum ? new StrictEnumModelBinder(modelType) : null;
        }
    }

    internal sealed class StrictEnumModelBinder(Type enumType) : IModelBinder
    {
        public Task BindModelAsync(ModelBindingContext bindingContext)
        {
            ArgumentNullException.ThrowIfNull(bindingContext);

            var valueProviderResult = bindingContext.ValueProvider.GetValue(bindingContext.ModelName);
            if (valueProviderResult == ValueProviderResult.None)
            {
                return Task.CompletedTask;
            }

            bindingContext.ModelState.SetModelValue(bindingContext.ModelName, valueProviderResult);
            var value = valueProviderResult.FirstValue;
            if (string.IsNullOrWhiteSpace(value))
            {
                return Task.CompletedTask;
            }

            var name = Enum.GetNames(enumType)
                .FirstOrDefault(candidate => string.Equals(candidate, value, StringComparison.OrdinalIgnoreCase));
            if (name is null)
            {
                bindingContext.ModelState.TryAddModelError(
                    bindingContext.ModelName,
                    $"The value '{value}' is not valid for {bindingContext.ModelMetadata.GetDisplayName()}.");
                bindingContext.Result = ModelBindingResult.Failed();
                return Task.CompletedTask;
            }

            bindingContext.Result = ModelBindingResult.Success(Enum.Parse(enumType, name, ignoreCase: false));
            return Task.CompletedTask;
        }
    }
}
