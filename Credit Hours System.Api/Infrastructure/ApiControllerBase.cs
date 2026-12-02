using CHS.BLL.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CHS.Api.Infrastructure
{
    /// <summary>Base for the v1 controllers: authenticated by default, JSON in and out, and Result → HTTP mapping.</summary>
    [ApiController]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public abstract class ApiControllerBase : ControllerBase
    {
        /// <summary>200 with the value, or the ProblemDetails for the failure.</summary>
        protected ActionResult<T> FromResult<T>(Result<T> result) =>
            result.Status switch
            {
                ResultStatus.Success => Ok(result.Value),
                ResultStatus.Created => StatusCode(StatusCodes.Status201Created, result.Value),
                _ => Failure(result.Status, result.Message)
            };

        /// <summary>201 with a Location header pointing at the new resource.</summary>
        protected ActionResult<T> CreatedResult<T>(Result<T> result, string actionName, Func<T, object> routeValues) =>
            result.Succeeded
                ? CreatedAtAction(actionName, routeValues(result.Value!), result.Value)
                : Failure(result.Status, result.Message);

        /// <summary>204 on success, or the ProblemDetails for the failure.</summary>
        protected IActionResult FromResult(Result result) =>
            result.Succeeded ? NoContent() : Failure(result.Status, result.Message);

        protected ObjectResult Failure(ResultStatus status, string? message)
        {
            var code = status switch
            {
                ResultStatus.NotFound => StatusCodes.Status404NotFound,
                ResultStatus.Conflict => StatusCodes.Status409Conflict,
                ResultStatus.Forbidden => StatusCodes.Status403Forbidden,
                _ => StatusCodes.Status400BadRequest
            };
            return Problem(detail: message, statusCode: code);
        }

        /// <summary>Checks a resource-based policy (e.g. "is this the student's own record").</summary>
        protected async Task<bool> CanAsync(object resource, string policy)
        {
            var authorization = HttpContext.RequestServices.GetRequiredService<IAuthorizationService>();
            return (await authorization.AuthorizeAsync(User, resource, policy)).Succeeded;
        }

        protected ObjectResult ForbiddenProblem(string message = "You do not have access to this resource.") =>
            Problem(detail: message, statusCode: StatusCodes.Status403Forbidden);
    }
}
