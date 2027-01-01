using CafeHub.Application.Abstractions.Correlation;
using CafeHub.Application.Abstractions.Results;
using CafeHub.WebApi.Errors;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;

namespace CafeHub.WebApi.Filters
{
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = false)]
    public sealed class MaximumRequestBytesAttribute(long maximumBytes) : Attribute, IResourceFilter
    {
        public void OnResourceExecuting(ResourceExecutingContext context)
        {
            ArgumentNullException.ThrowIfNull(context);

            if (context.HttpContext.Request.ContentLength is { } length && length > maximumBytes)
            {
                var error = ValidationError.Create(
                    [new FieldError("body", $"The request body cannot exceed {maximumBytes} bytes.")]);
                context.Result = Result.Failure(error).ToProblemResult(
                    context.HttpContext,
                    context.HttpContext.RequestServices.GetService<ICorrelationIdAccessor>());
            }
        }

        public void OnResourceExecuted(ResourceExecutedContext context)
        {
        }
    }
}
