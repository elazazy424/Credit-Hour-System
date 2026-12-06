using CHS.BLL.Common;
using CHS.BLL.Services;
using CHS.DAL;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CHS.BLL
{
    public static class ServiceCollectionExtensions
    {
        /// <summary>Registers the business services and binds the "Academic" and "Account" config sections.</summary>
        public static IServiceCollection AddBusinessServices(this IServiceCollection services, IConfiguration configuration)
        {
            services.AddOptions<AcademicOptions>().Bind(configuration.GetSection("Academic"))
                .Validate(o => o.TeachingWeeks > 0 && o.AbsenceBarPercent is > 0 and <= 100, "Academic options are out of range.")
                .Validate(o => { try { TimeZoneInfo.FindSystemTimeZoneById(o.TimeZoneId); return true; } catch { return false; } },
                    "Academic:TimeZoneId is not a known time zone.")
                .ValidateOnStart();
            services.AddOptions<AccountOptions>().Bind(configuration.GetSection("Account"));

            services.AddSingleton(TimeProvider.System);
            services.AddScoped<AuditContext>();
            services.AddScoped<IOutbox, Outbox>();
            services.AddScoped<INotificationService, NotificationService>();
            services.AddScoped<ICatalogService, CatalogService>();
            services.AddScoped<ISchedulingService, SchedulingService>();
            services.AddScoped<IPeopleService, PeopleService>();
            services.AddScoped<IRegistrationService, RegistrationService>();
            services.AddScoped<IAcademicRecordService, AcademicRecordService>();
            services.AddScoped<IGradingService, GradingService>();
            services.AddScoped<IAcademicActionsService, AcademicActionsService>();
            services.AddScoped<IRegistrarService, RegistrarService>();
            services.AddScoped<IImportService, ImportService>();
            services.AddScoped<IDocumentService, DocumentService>();
            services.AddScoped<IAccountService, AccountService>();
            return services;
        }
    }
}
