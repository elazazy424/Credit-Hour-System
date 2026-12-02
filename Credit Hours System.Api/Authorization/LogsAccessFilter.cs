using CHS.BLL.Common;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using System.Security.Cryptography;
using System.Text;

namespace Credit_Hours_System.Api.Authorization
{
    /// <summary>
    /// Allows the logs feed to admins (JWT), or to a reporting tool such as Power BI that sends the
    /// "X-Api-Key" header matching the "Logs:ApiKey" setting. If that setting is empty, only admins get in.
    /// </summary>
    public sealed class LogsAccessFilter : IAuthorizationFilter
    {
        public const string HeaderName = "X-Api-Key";
        private readonly IConfiguration configuration;

        public LogsAccessFilter(IConfiguration configuration)
        {
            this.configuration = configuration;
        }

        public void OnAuthorization(AuthorizationFilterContext context)
        {
            var user = context.HttpContext.User;
            if (user.Identity?.IsAuthenticated == true && user.IsInRole(AppRoles.Admin))
                return;

            var configuredKey = configuration["Logs:ApiKey"];
            var providedKey = context.HttpContext.Request.Headers[HeaderName].ToString();
            if (!string.IsNullOrEmpty(configuredKey) && !string.IsNullOrEmpty(providedKey) &&
                CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(configuredKey), Encoding.UTF8.GetBytes(providedKey)))
                return;

            context.Result = user.Identity?.IsAuthenticated == true ? new ForbidResult() : new UnauthorizedResult();
        }
    }
}
