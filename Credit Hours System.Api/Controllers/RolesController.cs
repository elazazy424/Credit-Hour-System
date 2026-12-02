using CHS.BLL.Common;
using CHS.DAL;
using CHS.DAL.Entites.Identity;
using Credit_Hours_System.Api.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Credit_Hours_System.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Roles = AppRoles.Admin)]
    public class RolesController : ControllerBase
    {
        private readonly RoleManager<IdentityRole> roleManager;
        private readonly UserManager<AppUser> userManager;
        private readonly CreditHoursSystemContext context;

        public RolesController(RoleManager<IdentityRole> roleManager, UserManager<AppUser> userManager, CreditHoursSystemContext context)
        {
            this.roleManager = roleManager;
            this.userManager = userManager;
            this.context = context;
        }

        #region AddRoles and getRoles
        [HttpGet("GetRules")]
        public async Task<IActionResult> GetRoles()
        {
            var roles = await roleManager.Roles.Select(r => new { r.Id, r.Name }).ToListAsync();
            return Ok(roles);
        }

        [HttpPost("AddRole")]
        public async Task<IActionResult> AddRole(RolesDto role)
        {
            var identityRole = new IdentityRole { Name = role.RoleName };
            var result = await roleManager.CreateAsync(identityRole);
            if (result.Succeeded)
            {
                return Ok(new { identityRole.Id, identityRole.Name });
            }
            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(error.Code, error.Description);
            }
            return ValidationProblem(ModelState);
        }
        #endregion

        #region UpdateRole
        [HttpPut("UpdateRole")]
        public async Task<IActionResult> UpdateRole(string id, RolesDto role)
        {
            var appRole = await roleManager.FindByIdAsync(id);
            if (appRole is null)
            {
                return Problem("Role not found.", statusCode: StatusCodes.Status404NotFound);
            }
            if (AppRoles.All.Contains(appRole.Name))
            {
                return Problem("Built-in roles cannot be renamed.", statusCode: StatusCodes.Status400BadRequest);
            }

            appRole.Name = role.RoleName;
            var result = await roleManager.UpdateAsync(appRole);
            if (!result.Succeeded)
            {
                foreach (var error in result.Errors)
                    ModelState.AddModelError(error.Code, error.Description);
                return ValidationProblem(ModelState);
            }
            return Ok(new { appRole.Id, appRole.Name });
        }
        #endregion

        #region DeleteRole
        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteRole(string id)
        {
            var appRole = await roleManager.FindByIdAsync(id);
            if (appRole is null)
            {
                return Problem("Role not found.", statusCode: StatusCodes.Status404NotFound);
            }
            if (AppRoles.All.Contains(appRole.Name))
            {
                return Problem("Built-in roles cannot be deleted.", statusCode: StatusCodes.Status400BadRequest);
            }

            var result = await roleManager.DeleteAsync(appRole);
            if (!result.Succeeded)
            {
                foreach (var error in result.Errors)
                    ModelState.AddModelError(error.Code, error.Description);
                return ValidationProblem(ModelState);
            }
            return NoContent();
        }
        #endregion

        #region Assign a user to a role and link them to a student or instructor
        /// <summary>
        /// Gives a login account a role. Student accounts must be linked to a StudentId and instructor
        /// accounts to an InstructorId; that id is put in the user's token and decides whose data they can see.
        /// The user must log in again to get a token with the new role.
        /// </summary>
        [HttpPost("assign")]
        public async Task<IActionResult> AssignUser(AssignUserDto dto)
        {
            var user = await userManager.FindByNameAsync(dto.UserName);
            if (user is null)
            {
                return Problem("User not found.", statusCode: StatusCodes.Status404NotFound);
            }
            if (!await roleManager.RoleExistsAsync(dto.Role))
            {
                return Problem("Role not found.", statusCode: StatusCodes.Status404NotFound);
            }

            if (dto.Role == AppRoles.Student)
            {
                if (dto.StudentId is null)
                    return Problem("StudentId is required for the Student role.", statusCode: StatusCodes.Status400BadRequest);
                if (!await context.Students.AnyAsync(s => s.Id == dto.StudentId))
                    return Problem("Student not found.", statusCode: StatusCodes.Status404NotFound);
                if (await userManager.Users.AnyAsync(u => u.StudentId == dto.StudentId && u.Id != user.Id))
                    return Problem("Another account is already linked to this student.", statusCode: StatusCodes.Status409Conflict);
                user.StudentId = dto.StudentId;
            }

            if (dto.Role == AppRoles.Instructor)
            {
                if (dto.InstructorId is null)
                    return Problem("InstructorId is required for the Instructor role.", statusCode: StatusCodes.Status400BadRequest);
                if (!await context.Instructors.AnyAsync(i => i.Id == dto.InstructorId))
                    return Problem("Instructor not found.", statusCode: StatusCodes.Status404NotFound);
                if (await userManager.Users.AnyAsync(u => u.InstructorId == dto.InstructorId && u.Id != user.Id))
                    return Problem("Another account is already linked to this instructor.", statusCode: StatusCodes.Status409Conflict);
                user.InstructorId = dto.InstructorId;
            }

            var update = await userManager.UpdateAsync(user);
            if (!update.Succeeded)
            {
                foreach (var error in update.Errors)
                    ModelState.AddModelError(error.Code, error.Description);
                return ValidationProblem(ModelState);
            }

            if (!await userManager.IsInRoleAsync(user, dto.Role))
            {
                var addRole = await userManager.AddToRoleAsync(user, dto.Role);
                if (!addRole.Succeeded)
                {
                    foreach (var error in addRole.Errors)
                        ModelState.AddModelError(error.Code, error.Description);
                    return ValidationProblem(ModelState);
                }
            }

            return Ok(new
            {
                user.UserName,
                Roles = await userManager.GetRolesAsync(user),
                user.StudentId,
                user.InstructorId
            });
        }
        #endregion
    }
}
