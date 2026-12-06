using CHS.Api.Infrastructure;
using CHS.BLL.Dtos;
using CHS.DAL;
using CHS.DAL.Entities;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CHS.Tests
{
    /// <summary>The whole API (auth, policies, middleware, controllers) over in-memory SQLite with demo data.</summary>
    public sealed class ApiFactory : WebApplicationFactory<Program>
    {
        public const string Password = "Demo-Passw0rd!";
        public const string LogsKey = "test-logs-key";
        private readonly SqliteConnection connection = new("DataSource=:memory:");

        public ApiFactory() => connection.Open();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Database:EnsureCreated", "true");
            builder.UseSetting("Seed:DemoData", "true");
            builder.UseSetting("Seed:DemoPassword", Password);
            builder.UseSetting("SeedAdmin:UserName", "admin");
            builder.UseSetting("SeedAdmin:Email", "admin@example.edu");
            builder.UseSetting("SeedAdmin:Password", Password);
            builder.UseSetting("Academic:RequireAdvisorApproval", "false");
            builder.UseSetting("Outbox:Enabled", "false");
            builder.UseSetting("Jobs:ExpireIncompletes", "false");
            builder.UseSetting("Https:Redirect", "false");
            builder.UseSetting("Swagger:Enabled", "true");
            builder.UseSetting("Logs:ApiKey", LogsKey);
            builder.UseSetting("RateLimits:AuthPerMinute", "1000");

            builder.ConfigureTestServices(services =>
                services.AddScoped<AppDbContext>(sp => new SqliteAppDbContext(SqliteAppDbContext.Options(connection, sp))));
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
                connection.Dispose();
        }
    }

    public class ApiTests : IClassFixture<ApiFactory>
    {
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
        private readonly ApiFactory factory;

        public ApiTests(ApiFactory factory) => this.factory = factory;

        private async Task<(HttpClient Client, TokenResponse Tokens)> SignInAsync(string user)
        {
            var client = factory.CreateClient();
            var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { userName = user, password = ApiFactory.Password });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var tokens = (await response.Content.ReadFromJsonAsync<TokenResponse>(Json))!;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
            return (client, tokens);
        }

        private async Task<int> StudentIdAsync(string number)
        {
            using var scope = factory.Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Students.Where(s => s.StudentNumber == number).Select(s => s.Id).SingleAsync();
        }

        [Fact]
        public async Task Health_Live_And_Ready()
        {
            var client = factory.CreateClient();
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);
        }

        [Fact]
        public async Task Swagger_DescribesV1()
        {
            var json = await factory.CreateClient().GetStringAsync("/swagger/v1/swagger.json");
            Assert.Contains("/api/v1/students/{id}/enrollments", json);
        }

        [Fact]
        public async Task Anonymous_Gets401_WithSecurityHeaders()
        {
            var response = await factory.CreateClient().GetAsync("/api/v1/students");
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        }

        [Fact]
        public async Task WrongPassword_Is400()
        {
            var response = await factory.CreateClient().PostAsJsonAsync("/api/v1/auth/login", new { userName = "admin", password = "wrong-password" });
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        [Fact]
        public async Task Admin_Me_HasAdminRole()
        {
            var (client, _) = await SignInAsync("admin");
            var me = await client.GetFromJsonAsync<UserInfoDto>("/api/v1/auth/me", Json);
            Assert.Contains("Admin", me!.Roles);
        }

        [Fact]
        public async Task RefreshToken_Rotates_AndReuseIsRejected()
        {
            var (client, tokens) = await SignInAsync("registrar");

            var first = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = tokens.RefreshToken });
            Assert.Equal(HttpStatusCode.OK, first.StatusCode);
            var rotated = (await first.Content.ReadFromJsonAsync<TokenResponse>(Json))!;

            var reuse = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = tokens.RefreshToken });
            Assert.Equal(HttpStatusCode.BadRequest, reuse.StatusCode);

            // Reuse ends every session, including the rotated one.
            var afterReuse = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = rotated.RefreshToken });
            Assert.Equal(HttpStatusCode.BadRequest, afterReuse.StatusCode);
        }

        [Fact]
        public async Task Student_CanReadOwnRecord_ButNotAnother()
        {
            var (client, tokens) = await SignInAsync("20260001");
            var own = tokens.User.StudentId!.Value;
            var other = await StudentIdAsync("20260002");

            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/students/{own}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/v1/students/{other}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/students")).StatusCode);
        }

        [Fact]
        public async Task Advisor_CanReadAdvisee()
        {
            var (client, _) = await SignInAsync("lecturer");
            var advisee = await StudentIdAsync("20260003");
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/students/{advisee}/transcript")).StatusCode);
        }

        [Fact]
        public async Task Student_EnrollsThroughTheApi()
        {
            var (client, tokens) = await SignInAsync("20260002");
            var studentId = tokens.User.StudentId!.Value;
            var semester = await client.GetFromJsonAsync<SemesterDto>("/api/v1/semesters/current", Json);
            var available = await client.GetFromJsonAsync<List<AvailableSectionDto>>($"/api/v1/students/{studentId}/available-sections/{semester!.Id}", Json);
            var math = available!.Single(a => a.Section.CourseCode == "MTH101");
            Assert.True(math.CanEnroll, string.Join(" ", math.Reasons));

            var response = await client.PostAsJsonAsync($"/api/v1/students/{studentId}/enrollments", new { sectionId = math.Section.Id });
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);

            var again = await client.PostAsJsonAsync($"/api/v1/students/{studentId}/enrollments", new { sectionId = math.Section.Id });
            Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
            Assert.Equal("application/problem+json", again.Content.Headers.ContentType!.MediaType);
        }

        [Fact]
        public async Task ValidationErrors_Are400ProblemDetails()
        {
            var (client, _) = await SignInAsync("registrar");
            var response = await client.PostAsJsonAsync("/api/v1/courses", new { code = "", title = "", creditHours = 99, departmentId = 0 });
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains("errors", await response.Content.ReadAsStringAsync());
        }

        [Fact]
        public async Task Student_CannotPublishGrades()
        {
            var (client, _) = await SignInAsync("20260001");
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync("/api/v1/sections/1/grades/publish", null)).StatusCode);
        }

        [Fact]
        public async Task TeachingAssistant_CannotSubmitGrades_ButLecturerCan()
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var lecturer = await db.Instructors.SingleAsync(i => i.Email == "lecturer@example.edu");
            var sectionId = await db.SectionMeetings.Where(m => m.InstructorId == lecturer.Id).Select(m => m.SectionId).FirstAsync();
            var (client, _) = await SignInAsync("lecturer");

            // A lecturer passes the permission check; the grades aren't a draft yet, so the workflow refuses with 409.
            Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/api/v1/sections/{sectionId}/grades/submit", null)).StatusCode);

            var rank = lecturer.Rank;
            lecturer.Rank = InstructorRank.TeachingAssistant;
            await db.SaveChangesAsync();
            try
            {
                Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync($"/api/v1/sections/{sectionId}/grades/submit", null)).StatusCode);
                // Teaching assistants still take attendance and see the grade sheet.
                Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/sections/{sectionId}/attendance")).StatusCode);
                Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/sections/{sectionId}/grades")).StatusCode);
            }
            finally
            {
                lecturer.Rank = rank;
                await db.SaveChangesAsync();
            }
        }

        [Fact]
        public async Task TranscriptPdf_IsServed()
        {
            var (client, tokens) = await SignInAsync("20260001");
            var response = await client.GetAsync($"/api/v1/students/{tokens.User.StudentId}/transcript.pdf");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("application/pdf", response.Content.Headers.ContentType!.MediaType);
        }

        [Fact]
        public async Task ODataLogs_NeedApiKey()
        {
            var client = factory.CreateClient();
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/odata/Logs")).StatusCode);

            using var request = new HttpRequestMessage(HttpMethod.Get, "/odata/Logs?$top=5");
            request.Headers.Add("X-Api-Key", ApiFactory.LogsKey);
            Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(request)).StatusCode);
        }

        [Fact]
        public async Task Requests_AreLoggedWithoutPasswords()
        {
            await factory.CreateClient().PostAsJsonAsync("/api/v1/auth/login", new { userName = "admin", password = "secret-should-not-appear" });

            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            CHS.DAL.Entities.RequestLog? log = null;
            for (var i = 0; i < 50 && log == null; i++)
            {
                log = await db.RequestLogs.AsNoTracking().FirstOrDefaultAsync(l => l.RequestBody != null && l.RequestBody.Contains("userName"));
                if (log == null) await Task.Delay(100);
            }

            Assert.NotNull(log);
            Assert.DoesNotContain("secret-should-not-appear", log!.RequestBody);
            Assert.Contains(SensitiveDataRedactor.Mask, log.RequestBody);
        }
    }
}
