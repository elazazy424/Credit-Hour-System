using CHS.BLL.Common;
using Microsoft.AspNetCore.Mvc;

namespace Credit_Hours_System.Api.Infrastructure
{
    public static class OperationResultExtensions
    {
        /// <summary>
        /// Maps a business result to an HTTP response: 200 with the message on success,
        /// otherwise a ProblemDetails body with 400/403/404/409.
        /// </summary>
        public static ActionResult ToActionResult(this OperationResult result, ControllerBase controller)
        {
            return result.Status switch
            {
                OperationStatus.Success => controller.Ok(result.Message),
                OperationStatus.NotFound => controller.Problem(result.Message, statusCode: StatusCodes.Status404NotFound),
                OperationStatus.Conflict => controller.Problem(result.Message, statusCode: StatusCodes.Status409Conflict),
                OperationStatus.Forbidden => controller.Problem(result.Message, statusCode: StatusCodes.Status403Forbidden),
                _ => controller.Problem(result.Message, statusCode: StatusCodes.Status400BadRequest),
            };
        }
    }
}
