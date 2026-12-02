using Asp.Versioning.ApiExplorer;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace CHS.Api.Infrastructure
{
    public static class RateLimitPolicies
    {
        /// <summary>Login, refresh and password reset: per client IP.</summary>
        public const string Auth = "auth";

        /// <summary>Chatbot: per user.</summary>
        public const string ChatBot = "chatbot";

        /// <summary>Enroll requests: per user, so registration day stays fair.</summary>
        public const string Registration = "registration";
    }

    public static class AuthSchemes
    {
        /// <summary>Tokens issued by this API (local login).</summary>
        public const string Local = "Bearer";

        /// <summary>Tokens from the university identity provider (Entra ID / any OIDC provider), only for /auth/sso/exchange.</summary>
        public const string Sso = "Sso";
    }

    /// <summary>One Swagger document per API version, with the XML comments of the API and business layer.</summary>
    public sealed class ConfigureSwaggerOptions : IConfigureOptions<SwaggerGenOptions>
    {
        private readonly IApiVersionDescriptionProvider versions;
        public ConfigureSwaggerOptions(IApiVersionDescriptionProvider versions) => this.versions = versions;

        public void Configure(SwaggerGenOptions options)
        {
            foreach (var description in versions.ApiVersionDescriptions)
            {
                options.SwaggerDoc(description.GroupName, new OpenApiInfo
                {
                    Title = "Credit Hours System API",
                    Version = description.ApiVersion.ToString(),
                    Description = "University registration: catalog, scheduling, registration, grading, academic records." +
                                  (description.IsDeprecated ? " This version is deprecated." : "")
                });
            }

            foreach (var xml in new[] { "CreditHoursSystem.Api.xml", "CHS.BLL.xml" })
            {
                var path = Path.Combine(AppContext.BaseDirectory, xml);
                if (File.Exists(path))
                    options.IncludeXmlComments(path);
            }

            options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                Description = "Access token from POST /api/v1/auth/login"
            });
            options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference("Bearer", document)] = new List<string>()
            });
        }
    }
}
