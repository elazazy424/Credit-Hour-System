### Credit-Hour System: Graduation Project Overview

**Project Description:**

Credit-Hour System is a sophisticated web application developed using .NET Core, designed to streamline academic management processes for educational institutions. The system provides a robust API, adhering to SOLID principles and structured using a three-tier architecture, ensuring high maintainability, scalability, and performance. The application caters to both instructors and students, offering distinct modules for each user group to efficiently manage their academic activities.

**Key Features:**

1. **Instructor Module:**
   - **Get Instructor Timetable:** Instructors can view their scheduled classes and commitments for the semester, ensuring efficient time management.
   - **Post Grades to Students:** Instructors can submit grades for their students, maintaining academic records and facilitating performance tracking.
   - **Post Absence:** Instructors can mark student absences, providing an accurate attendance record for each class.
   - **Get Evaluation Sheet:** Instructors can access evaluation sheets, offering a comprehensive overview of student performance and feedback.

2. **Student Module:**
   - **Get Timetable:** Students can view their class schedules, ensuring they are aware of their commitments and can manage their time effectively.
   - **Enroll in a Course:** Students can enroll in courses, provided they have completed the prerequisite courses, supporting academic progression.
   - **Withdraw Course:** Students can withdraw from courses, offering flexibility in managing their course load.
   - **Show Results in Courses:** Students can view their grades and performance in enrolled courses, enabling them to track their academic progress.
   - **Show Finished and Unfinished Courses and Their Hours:** Students can see a detailed breakdown of completed and pending courses, along with their respective credit hours, aiding in academic planning.
   - **Enroll in Course if Grade is Unsatisfactory:** Students dissatisfied with their grades can re-enroll in courses, providing an opportunity for grade improvement.

**Architecture:**

- **SOLID Principles:**
  - The application strictly follows SOLID principles, ensuring a clean, maintainable, and extensible codebase. This approach enhances the quality of the code and facilitates future development and maintenance.

- **Three-Tier Architecture:**
  - The project is divided into three main layers:
    - **Presentation Layer:** Exposes APIs for user interactions and data retrieval, implemented using .NET Core.
    - **Business Logic Layer (BLL):** Contains business rules and logic, implemented with C# services and managers.
    - **Data Access Layer (DAL):** Manages data storage and retrieval, implemented using Entity Framework and repositories.

**Technology Stack:**

- **Backend:**
  - ASP.NET Core (.NET 10) for API development, JWT authentication with roles
  - C# for business logic implementation
  - Entity Framework Core 10 for data access
  - xUnit tests (`CHS.Tests`)

- **Database:**
  - SQL Server for storing academic data and user information

**Development Tools:**

- Visual Studio for development and debugging
- Git for version control
- SQL Server Management Studio for database management

**How to Run:**

Requirements: .NET 10 SDK and SQL Server.

1. Clone the repository and open `Credit Hours System.Api.sln`.
2. Set the connection strings in `Credit Hours System.Api/appsettings.json` (`DefaultConnection`, `IdentityConnection`).
3. Keep secrets out of the repository with user secrets, run from the `Credit Hours System.Api` folder:
   ```
   dotnet user-secrets set "Jwt:Key" "<at least 32 random characters>"
   dotnet user-secrets set "SeedAdmin:UserName" "admin"
   dotnet user-secrets set "SeedAdmin:Email" "admin@example.com"
   dotnet user-secrets set "SeedAdmin:Password" "<strong password>"
   dotnet user-secrets set "OpenAI:ApiKey" "<your OpenAI key>"        # optional, for the chatbot
   dotnet user-secrets set "Logs:ApiKey" "<random key for Power BI>"   # optional, for the logs feed
   ```
4. Apply the database migrations from the solution folder:
   ```
   dotnet tool restore
   dotnet ef database update --project CHS.DAL --startup-project "Credit Hours System.Api" --context CreditHoursSystemContext
   dotnet ef database update --project CHS.DAL --startup-project "Credit Hours System.Api" --context CreditHoursSystemIdentityDbContext
   ```
5. Run the API: `dotnet run --project "Credit Hours System.Api"`. Swagger is at `/swagger` in Development.
6. Run the tests: `dotnet test`.

**Accounts and roles:**

- On startup the API creates the `Admin`, `Student` and `Instructor` roles, and the admin account from `SeedAdmin`.
- Anyone can register with `POST /api/Account/register`, but a new account has no access until an admin calls
  `POST /api/Roles/assign` with the user name, the role and the `studentId` or `instructorId` it belongs to.
  The user then logs in again to get a token with that role.
- Students can only read and change their own data. Instructors can only see their own timetable and manage
  grades and absences for the course groups they teach. Admins can do everything.
- Password reset links are sent by email (configure the `Smtp` section). In Development without SMTP, the link is written to the log.

**Other settings (`appsettings.json`):**

- `Jwt:DurationInHours`: how long a login token lasts (default 8).
- `Cors:AllowedOrigins`: the front-end URLs allowed to call the API. Empty means any origin in Development and none in Production.
- `App:PasswordResetUrl`: the front-end page that receives `token` and `username` for password resets.
- `Swagger:Enabled`: turn Swagger on outside Development.
- `Logs:ApiKey`: if set, Power BI can read `/odata/Logs` by sending the `X-Api-Key` header. Admins can always read it.

**Swagger Screenshots:**

![image](https://github.com/elazazy424/Credit-Hour-System/assets/73352569/1f056f8c-cfd4-458d-b1ea-2db7b7544fe9)
![image](https://github.com/elazazy424/Credit-Hour-System/assets/73352569/b2b2949e-3851-463a-b8d0-833bd40d7911)
![image](https://github.com/elazazy424/Credit-Hour-System/assets/73352569/ba9e67c1-fb32-4236-9278-ea21a7e92a5d)

**Conclusion:**

Credit-Hour System exemplifies a robust academic management solution, offering essential functionalities for both instructors and students. By adhering to SOLID principles and utilizing a three-tier architecture, the application ensures high maintainability, scalability, and performance. It serves as an excellent foundation for further enhancements and can be extended to include additional features such as automated notifications, analytics, and reporting tools, further enriching the academic management experience.
