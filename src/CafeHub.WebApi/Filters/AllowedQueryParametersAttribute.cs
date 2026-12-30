using CafeHub.Application.Abstractions.Correlation;
using CafeHub.Application.Abstractions.Results;
using CafeHub.WebApi.Errors;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;

namespace CafeHub.WebApi.Filters
{
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = false)]
    public sealed class AllowedQueryParametersAttribute : ActionFilterAttribute
    {
        private readonly HashSet<string> allowed;

        public AllowedQueryParametersAttribute(params string[] allowed)
        {
            this.allowed = new HashSet<string>(allowed ?? [], StringComparer.OrdinalIgnoreCase);
        }

        public override void OnActionExecuting(ActionExecutingContext context)
        {
            ArgumentNullException.ThrowIfNull(context);

            foreach (var key in context.HttpContext.Request.Query.Keys)
            {
                if (allowed.Contains(key))
                {
                    continue;
                }

                var error = ValidationError.Create(
                    [new FieldError(key, $"The query parameter '{key}' is not supported.")]);
                context.Result = Result.Failure(error).ToProblemResult(
                    context.HttpContext,
                    context.HttpContext.RequestServices.GetService<ICorrelationIdAccessor>());
                return;
            }
        }
    }
}
